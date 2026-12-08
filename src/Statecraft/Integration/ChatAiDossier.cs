using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using Statecraft.Api;
using Statecraft.Config;
using Statecraft.Engine;
using Statecraft.Infrastructure;
using Statecraft.State;

namespace Statecraft.Integration
{
    /// <summary>
    /// "Village dossier": a short English summary of the villages a hero has to do with (owned, home village of a
    /// notable, or where they did good or harm), written into that hero's ChatAi context as ONE StaticStats entry.
    /// ChatAi renders every StaticStats entry as "Key: Value" in the NPC's prompt and keeps unknown keys when it
    /// saves context.json, so the dossier survives reloads without touching anything else of ChatAi's.
    ///
    /// Safety rules:
    /// - only heroes that already have a ChatAi folder (someone already talked to them): ChatAi's own accessor
    ///   creates folders, so we check the folder read-only first and never create new NPC files;
    /// - only ChatAi's public members, through reflection (no reference to ChatAi.dll, no patches);
    /// - "statecraft.chatai clean" (and turning the setting off) removes the key from memory and from disk.
    /// </summary>
    public static class ChatAiDossier
    {
        /// <summary>The StaticStats key (also what the NPC sees before the colon).</summary>
        public const string StatKey = "Village records (Statecraft)";
        /// <summary>Second key, clan leaders only: what they could fund and how to signal a commitment (see ChatAiDeals).</summary>
        public const string DealsKey = "Village deals (Statecraft)";
        /// <summary>Keys written before the mod was renamed (VillageInvest → Statecraft): removed on the next refresh and by "clean".</summary>
        private static readonly string[] LegacyKeys = { "Village records (VillageInvest)", "Village deals (VillageInvest)" };
        private static readonly string[] AllKeys = { StatKey, DealsKey, LegacyKeys[0], LegacyKeys[1] };

        private static bool _resolved;
        private static Func<Hero, IDictionary<string, string>> _statsOf;
        private static Func<string, string> _modFolder;
        private static bool _cleanedAfterDisable;

        // ── Delivery ──

        /// <summary>Writes/updates/removes the dossier of every hero ChatAi knows. Returns how many changed.</summary>
        public static int Refresh()
        {
            if (!StatecraftConfig.IsLoaded || Campaign.Current == null) return 0;
            var baseOn = StatecraftConfig.General.Enabled && StatecraftConfig.ChatAi.Enabled;
            var dossierOn = baseOn && StatecraftConfig.ChatAi.Dossier;
            var dealsOn = baseOn && StatecraftConfig.ChatAi.Deals;
            if (!dossierOn && !dealsOn)
            {
                // Turned off → remove what we wrote, once per session (cheap afterwards).
                if (_cleanedAfterDisable) return 0;
                _cleanedAfterDisable = true;
                return Clean(out _);
            }
            _cleanedAfterDisable = false;
            if (!TryResolve()) return 0;

            var changed = 0;
            var heroes = HeroById();
            foreach (var folder in KnownNpcFolders())
            {
                if (!heroes.TryGetValue(folder.Key, out var hero) || hero == Hero.MainHero) continue;
                var stats = _statsOf(hero);
                if (stats == null) continue;
                var any = false;
                any |= Put(stats, StatKey, dossierOn ? Build(hero) : null);
                any |= Put(stats, DealsKey, dealsOn ? ChatAiDeals.BuildOffer(hero) : null);
                foreach (var legacy in LegacyKeys) any |= stats.Remove(legacy);
                if (any) changed++;
            }
            if (changed > 0) ModLog.Debug($"ChatAi dossier: {changed} NPC(s) updated.");
            return changed;
        }

        /// <summary>Sets or (empty text) removes one key; true if something changed.</summary>
        private static bool Put(IDictionary<string, string> stats, string key, string text)
        {
            if (string.IsNullOrEmpty(text)) return stats.Remove(key);
            if (stats.TryGetValue(key, out var old) && old == text) return false;
            stats[key] = text;
            return true;
        }

        /// <summary>Removes our keys from ChatAi's memory and from every context.json of this campaign. Returns files changed.</summary>
        public static int Clean(out int inMemory)
        {
            inMemory = 0;
            if (Campaign.Current == null || !TryResolve()) return 0;
            var heroes = HeroById();
            var files = 0;
            foreach (var folder in KnownNpcFolders())
            {
                try
                {
                    // Memory first: ChatAi would otherwise write the key back on its next save.
                    if (heroes.TryGetValue(folder.Key, out var hero))
                    {
                        var stats = _statsOf(hero);
                        if (stats != null && AllKeys.Count(k => stats.Remove(k)) > 0) inMemory++;
                    }
                    if (RemoveKeyFromFile(Path.Combine(folder.Value, "context.json"))) files++;
                }
                catch (Exception ex)
                {
                    ModLog.Error($"ChatAi dossier: could not clean {folder.Value}.", ex);
                }
            }
            ModLog.Info($"ChatAi dossier: removed from {inMemory} NPC(s) in memory and {files} file(s).");
            return files;
        }

        /// <summary>New campaign: forget per-campaign caches.</summary>
        internal static void Reset()
        {
            _heroCache = null;
            _heroCacheDay = -1;
            _cleanedAfterDisable = false;
        }

        /// <summary>Finds a hero by StringId or (part of) the name, for the console.</summary>
        public static Hero FindHero(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return null;
            var all = HeroById();
            if (all.TryGetValue(query, out var exact)) return exact;
            return all.Values.FirstOrDefault(h => h.Name != null && h.Name.ToString().Equals(query, StringComparison.OrdinalIgnoreCase))
                ?? all.Values.FirstOrDefault(h => h.IsAlive && h.Name != null && h.Name.ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public static string Status()
        {
            if (!StatecraftConfig.ChatAi.Dossier) return "ChatAi dossier: disabled in settings.";
            if (!TryResolve()) return "ChatAi dossier: inactive (ChatAi not loaded or its API changed).";
            return $"ChatAi dossier: active; {KnownNpcFolders().Count} NPC folder(s) in this campaign.";
        }

        // ── Text ──

        /// <summary>The dossier for one hero (empty = nothing to say). Public for the console preview.</summary>
        public static string Build(Hero hero)
        {
            var state = StatecraftStateBehavior.Current;
            if (hero == null || state == null) return string.Empty;
            var now = GameAccess.Today;
            var parts = new List<string>();
            var covered = new HashSet<string>();

            // 1) Villages they answer for: their clan's (if they lead it) and their home village (notables).
            var own = new List<Village>();
            if (hero.Clan != null && hero.Clan.Leader == hero)
                own.AddRange(hero.Clan.Settlements.Where(s => s.IsVillage).Select(s => s.Village));
            var home = hero.HomeSettlement?.Village;
            if (home != null && hero.IsNotable && !own.Contains(home)) own.Insert(0, home);

            foreach (var village in own
                         .Select(v => (v, r: state.Find(v.Settlement.StringId)))
                         .Where(x => x.r != null && (x.r.Log.Count > 0 || x.r.Active.Count > 0))
                         .OrderByDescending(x => x.v == home)
                         .ThenByDescending(x => x.r.Log.Count > 0 ? x.r.Log.Max(e => e.Day) : 0)
                         .Take(Math.Max(1, StatecraftConfig.ChatAi.DossierMaxVillages)))
            {
                var whose = village.v == home && hero.IsNotable ? "your home village" : "your village";
                parts.Add(DescribeVillage(village.v, village.r, whose, now));
                covered.Add(village.v.Settlement.StringId);
            }

            // 2) What other villages remember about them (good or bad).
            var maxRelations = StatecraftConfig.ChatAi.DossierMaxRelations;
            if (maxRelations > 0)
            {
                var memories = new List<(double day, string text)>();
                foreach (var pair in state.Villages)
                {
                    if (covered.Contains(pair.Key) || pair.Value?.Log == null) continue;
                    var mine = pair.Value.Log.Where(e => IsBy(e, hero)).ToList();
                    if (mine.Count == 0) continue;
                    var village = GameAccess.FindVillage(pair.Key);
                    if (village == null) continue;
                    var good = mine.Where(e => e.Kind == VillageLogKind.Invest || e.Kind == VillageLogKind.Completed).ToList();
                    var bad = mine.Where(e => e.Kind == VillageLogKind.Raid || e.Kind == VillageLogKind.Unpaid).ToList();
                    var deeds = string.Join(", ", mine.OrderByDescending(e => e.Day).Take(3).Select(e => Deed(e, now)));
                    var verdict = bad.Count > good.Count ? "a wrongdoer" : good.Count > 0 && bad.Count == 0 ? "a benefactor" : "both helper and harm-doer";
                    memories.Add((mine.Max(e => e.Day), $"{village.Name} remembers you as {verdict} ({deeds})"));
                }
                parts.AddRange(memories.OrderByDescending(m => m.day).Take(maxRelations).Select(m => m.text));
            }

            if (parts.Count == 0) return string.Empty;
            return Fit(string.Join(" | ", parts), StatecraftConfig.ChatAi.DossierMaxChars);
        }

        private static string DescribeVillage(Village village, VillageRecord record, string whose, double now)
        {
            var sb = new StringBuilder();
            sb.Append($"{village.Name} ({whose}): ");
            var facts = new List<string>();
            if (Welfare.Enabled) facts.Add($"welfare {Welfare.Get(village).Index:0}/100");
            facts.Add($"{village.Hearth:0} households");
            if (village.VillageState == Village.VillageStates.Looted) facts.Add("currently looted");

            var building = record.Active.Where(p => p.Status == ProjectStatus.Building).Select(p => ProjectName(p.ProjectId)).ToList();
            var working = record.Active.Where(p => p.Status == ProjectStatus.Operating).Select(p => ProjectName(p.ProjectId)).ToList();
            if (working.Count > 0) facts.Add("working: " + string.Join(", ", working));
            if (building.Count > 0) facts.Add("being built: " + string.Join(", ", building));

            var byNewest = record.Log.OrderByDescending(e => e.Day).ToList();
            var benefactors = Group(byNewest.Where(e => e.Kind == VillageLogKind.Invest), now);
            var wrongdoers = Group(byNewest.Where(e => e.Kind == VillageLogKind.Raid || e.Kind == VillageLogKind.Unpaid), now);
            var events = byNewest.Where(e => e.Kind == VillageLogKind.Event).Take(3).Select(e => $"{EventName(e.Subject)} {Ago(e.Day, now)}").ToList();
            if (benefactors.Count > 0) facts.Add("benefactors: " + string.Join("; ", benefactors));
            if (wrongdoers.Count > 0) facts.Add("wrongdoers: " + string.Join("; ", wrongdoers));
            if (events.Count > 0) facts.Add("recent happenings: " + string.Join(", ", events));
            sb.Append(string.Join(". ", facts));
            return sb.ToString();
        }

        /// <summary>One line per person: "Name (deed, deed)", newest first, at most 3 people.</summary>
        private static List<string> Group(IEnumerable<VillageLogEntry> entries, double now) =>
            entries.GroupBy(WhoKey)
                .Take(3)
                .Select(g => $"{WhoName(g.First())} ({string.Join(", ", g.Take(2).Select(e => Deed(e, now)))})")
                .ToList();

        private static string Deed(VillageLogEntry e, double now)
        {
            var when = Ago(e.Day, now);
            switch (e.Kind)
            {
                case VillageLogKind.Invest: return $"funded {ProjectName(e.Subject)}{(e.Gold > 0 ? $" for {e.Gold:N0} denars" : "")} {when}";
                case VillageLogKind.Completed: return $"finished {ProjectName(e.Subject)} {when}";
                case VillageLogKind.Raid: return $"raided it {when}";
                case VillageLogKind.Unpaid: return $"stopped paying the upkeep of {ProjectName(e.Subject)} {when}";
                default: return $"{e.Kind} {when}";
            }
        }

        private static string Ago(double day, double now)
        {
            var d = (int)Math.Floor(now - day);
            return d <= 0 ? "today" : d == 1 ? "yesterday" : $"{d} days ago";
        }

        private static bool IsBy(VillageLogEntry e, Hero hero) =>
            e.HeroId == hero.StringId || (hero.Clan != null && hero.Clan.Leader == hero && e.ClanId == hero.Clan.StringId);

        private static string WhoKey(VillageLogEntry e) => e.HeroId ?? e.ClanId ?? e.Name ?? "?";

        private static string WhoName(VillageLogEntry e)
        {
            var clan = GameAccess.FindClan(e.ClanId);
            var hero = e.HeroId == null ? null : HeroById().TryGetValue(e.HeroId, out var h) ? h : null;
            if (hero == Hero.MainHero && hero != null) return $"{hero.Name} (the player)";
            if (hero != null) return clan != null && !clan.IsBanditFaction ? $"{hero.Name} of {clan.Name}" : hero.Name.ToString();
            if (clan != null) return clan.Name.ToString();
            return string.IsNullOrEmpty(e.Name) ? "unknown people" : e.Name;
        }

        private static string ProjectName(string id) => VillageProjectRegistry.Get(id)?.Name?.ToString() ?? id;
        private static string EventName(string id) => VillageEventRegistry.Get(id)?.Name?.ToString() ?? id;

        private static string Fit(string text, int max)
        {
            if (max <= 0 || text.Length <= max) return text;
            var cut = text.LastIndexOf(" | ", Math.Max(0, max - 1), StringComparison.Ordinal);
            return cut > 0 ? text.Substring(0, cut) : text.Substring(0, Math.Max(0, max - 3)) + "...";
        }

        // ── ChatAi access (reflection, public members only) ──

        private static Dictionary<string, Hero> _heroCache;
        private static double _heroCacheDay = -1;

        internal static Dictionary<string, Hero> HeroById()
        {
            var today = Math.Floor(GameAccess.Today);
            if (_heroCache != null && _heroCacheDay == today) return _heroCache;
            _heroCache = new Dictionary<string, Hero>(StringComparer.OrdinalIgnoreCase);
            foreach (var h in Hero.AllAliveHeroes.Concat(Hero.DeadOrDisabledHeroes))
                if (h?.StringId != null && !_heroCache.ContainsKey(h.StringId)) _heroCache[h.StringId] = h;
            _heroCacheDay = today;
            return _heroCache;
        }

        /// <summary>heroId → folder, for NPC folders of this campaign that already have a context.json. Read-only scan.</summary>
        /// <summary>ChatAi's folder for the current campaign (save_data/&lt;UniqueGameId&gt;), or null if ChatAi is absent.</summary>
        internal static string CampaignFolder()
        {
            try
            {
                if (!TryResolve()) return null;
                var saveData = _modFolder?.Invoke("save_data");
                var campaignId = Campaign.Current?.UniqueGameId;
                if (string.IsNullOrEmpty(saveData) || string.IsNullOrEmpty(campaignId)) return null;
                var folder = Path.Combine(saveData, campaignId);
                return Directory.Exists(folder) ? folder : null;
            }
            catch (Exception ex)
            {
                ModLog.Error("ChatAi: could not find the campaign folder.", ex);
                return null;
            }
        }

        internal static Dictionary<string, string> KnownNpcFolders()
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var saveData = _modFolder?.Invoke("save_data");
                var campaignId = Campaign.Current?.UniqueGameId;
                if (string.IsNullOrEmpty(saveData) || string.IsNullOrEmpty(campaignId)) return result;
                var npcs = Path.Combine(saveData, campaignId, "npcs");
                if (!Directory.Exists(npcs)) return result;
                foreach (var dir in Directory.GetDirectories(npcs))
                {
                    if (!File.Exists(Path.Combine(dir, "context.json"))) continue;
                    var name = Path.GetFileName(dir);
                    var sep = name.LastIndexOf("__", StringComparison.Ordinal);
                    var heroId = sep >= 0 ? name.Substring(sep + 2) : name;
                    if (heroId.Length > 0) result[heroId] = dir;
                }
            }
            catch (Exception ex)
            {
                ModLog.Error("ChatAi dossier: could not list ChatAi's NPC folders.", ex);
            }
            return result;
        }

        /// <summary>Atomic rewrite of one context.json without our key. Other content is kept as is.</summary>
        private static bool RemoveKeyFromFile(string path)
        {
            if (!File.Exists(path)) return false;
            var root = JObject.Parse(File.ReadAllText(path));
            if (!(root["StaticStats"] is JObject stats) || AllKeys.Count(k => stats.Remove(k)) == 0) return false;
            var tmp = path + ".vi.tmp";
            File.WriteAllText(tmp, root.ToString(Formatting.Indented), new UTF8Encoding(false));
            File.Replace(tmp, path, null);
            return true;
        }

        internal static bool TryResolve()
        {
            if (_statsOf != null) return true;
            if (_resolved) return false;
            _resolved = true;
            try
            {
                var assembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "ChatAi");
                var behaviorType = assembly?.GetType("ChatAi.ChatBehavior");
                var pathType = assembly?.GetType("ChatAi.PathHelper");
                var contextType = assembly?.GetType("ChatAi.NPCContext");
                if (behaviorType == null || pathType == null || contextType == null) { ModLog.Info("ChatAi dossier: ChatAi not loaded; inactive."); return false; }

                var instance = behaviorType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
                var getContext = behaviorType.GetMethod("GetOrCreateNPCContextForAnalysis", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(Hero) }, null);
                var statsProp = contextType.GetProperty("StaticStats", BindingFlags.Public | BindingFlags.Instance);
                var modFolder = pathType.GetMethod("GetModFolderPath", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
                if (instance == null || getContext == null || statsProp == null || modFolder == null ||
                    !typeof(IDictionary<string, string>).IsAssignableFrom(statsProp.PropertyType))
                {
                    ModLog.Warn("ChatAi dossier: ChatAi found but its context API changed; inactive.");
                    return false;
                }

                _modFolder = folder => modFolder.Invoke(null, new object[] { folder }) as string;
                _statsOf = hero =>
                {
                    var behavior = instance.GetValue(null);
                    var context = behavior == null ? null : getContext.Invoke(behavior, new object[] { hero });
                    return context == null ? null : statsProp.GetValue(context) as IDictionary<string, string>;
                };
                ModLog.Info("ChatAi dossier: active.");
                return true;
            }
            catch (Exception ex)
            {
                _statsOf = null;
                ModLog.Error("ChatAi dossier: could not resolve ChatAi's API.", ex);
                return false;
            }
        }
    }

    /// <summary>Refreshes the dossiers once a day (and when a save is loaded). Game time is paused while chatting.</summary>
    public sealed class ChatAiDossierBehavior : CampaignBehaviorBase
    {
        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, _ => Run());
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, Run);
        }

        public override void SyncData(IDataStore dataStore) { }

        private static void Run()
        {
            try { ChatAiDossier.Refresh(); }
            catch (Exception ex) { ModLog.Error("ChatAi dossier: refresh failed.", ex.InnerException ?? ex); }
        }
    }
}
