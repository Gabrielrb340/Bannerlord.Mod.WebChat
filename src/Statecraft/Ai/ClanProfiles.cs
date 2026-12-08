using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using Statecraft.Api;
using Statecraft.Config;
using Statecraft.Engine;
using Statecraft.Infrastructure;
using Statecraft.Integration;
using Statecraft.State;
using P = Statecraft.Config.StatecraftConfig.AiProfiles;

namespace Statecraft.Ai
{
    /// <summary>
    /// Political profile of each clan (used later by the council/tribunal votes). Regenerated every
    /// AiProfiles.IntervalDays (reference 84-day year), or when the clan leader changes.
    ///
    /// The profile blends ALL adult members, weighted: leader = AiProfiles.LeaderWeight, others = MemberWeight.
    /// With the external AI: one request per batch of clans (Ai.BatchSize, same kingdom), with traits, a short
    /// biography (ChatAi's biography.txt → game encyclopedia → traits only) and the clan's recent deeds.
    /// Without AI, or if it fails (Ai.AutoFallback): a rules profile from the same weighted traits.
    /// Stored in our save JSON (StatecraftState.ClanProfiles): removable with the mod.
    /// </summary>
    public static class ClanProfiles
    {
        public const string PromptSystem = "clan_profile.system.txt";
        public const string PromptUser = "clan_profile.user.txt";
        public const string PromptSchema = "clan_profile.schema.json";

        private static readonly string[] TraitIds = { "Calculating", "Generosity", "Valor", "Mercy", "Honor" };
        private static readonly HashSet<string> Pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static int _requestDay = -1;
        private static int _requestsToday;

        internal static void Reset()
        {
            Pending.Clear();
            _requestDay = -1;
            _requestsToday = 0;
        }

        public static int PendingCount => Pending.Count;

        public static ClanProfile Get(Clan clan)
        {
            var state = StatecraftStateBehavior.Current;
            return clan == null || state == null ? null : state.ClanProfiles.TryGetValue(clan.StringId, out var p) ? p : null;
        }

        // ── Scheduling ──

        /// <summary>Daily (and at session start). Rules profiles are immediate; AI batches respect the budgets.</summary>
        public static void Tick()
        {
            var state = StatecraftStateBehavior.Current;
            if (state == null || !StatecraftConfig.IsLoaded || !StatecraftConfig.General.Enabled || !P.Enabled) return;

            var due = DueClans(state).Where(c => !Pending.Contains(c.StringId)).ToList();
            if (due.Count == 0) return;

            // Detailed tier (player's kingdom, or all with AiProfiles.AiOnlyPlayerKingdom off) goes to the AI when available;
            // everyone else gets a rules profile right away (no tokens), from the leader only if AiProfiles.OthersLeaderOnly.
            var useAi = P.UseAi && AiClient.IsConnected;
            var rules = due.Where(c => !useAi || !IsDetailed(c)).ToList();
            foreach (var clan in rules) Store(state, RulesProfile(clan));
            if (rules.Count > 0)
                ModLog.Info($"Clan profiles: {rules.Count} rules profile(s) generated ({rules.Count(c => !IsDetailed(c))} from the leader only).");
            due = due.Except(rules).ToList();
            if (due.Count == 0) return;

            var today = (int)Math.Floor(GameAccess.Today);
            if (_requestDay != today) { _requestDay = today; _requestsToday = 0; }
            var batchSize = Math.Max(1, StatecraftConfig.ExternalAi.BatchSize);

            // Same-kingdom batches: the model sees the clans that will vote together.
            foreach (var group in due.GroupBy(c => c.Kingdom?.StringId ?? "-"))
            {
                foreach (var batch in group.Select((c, i) => (c, i)).GroupBy(x => x.i / batchSize, x => x.c))
                {
                    if (_requestsToday >= Math.Max(1, P.RequestsPerDay)) return;
                    if (!AiClient.TryReserve(today, out var why))
                    {
                        ModLog.Debug($"Clan profiles: AI request postponed ({why}).");
                        return;
                    }
                    _requestsToday++;
                    StartRequest(batch.ToList());
                }
            }
        }

        /// <summary>Marks profiles as due now (console). Null = all clans.</summary>
        public static int Invalidate(Clan only)
        {
            var state = StatecraftStateBehavior.Current;
            if (state == null) return 0;
            if (only != null) return state.ClanProfiles.Remove(only.StringId) ? 1 : 0;
            var n = state.ClanProfiles.Count;
            state.ClanProfiles.Clear();
            return n;
        }

        /// <summary>Clans worth the detailed profile (all members, AI): the player's kingdom, or every clan if AiOnlyPlayerKingdom is off.</summary>
        public static bool IsDetailed(Clan clan) =>
            !P.AiOnlyPlayerKingdom || (clan?.Kingdom != null && clan.Kingdom == Clan.PlayerClan?.Kingdom);

        public static IEnumerable<Clan> EligibleClans() =>
            Clan.All.Where(c => c != null && !c.IsEliminated && !c.IsBanditFaction && c != Clan.PlayerClan &&
                                c.Leader != null && c.Leader.IsAlive &&
                                (c.Kingdom != null || (P.IncludeMinorFactions && c.IsMinorFaction)));

        private static IEnumerable<Clan> DueClans(StatecraftState state)
        {
            var interval = TimeScale.Days(Math.Max(1, P.IntervalDays));
            var now = GameAccess.Today;
            foreach (var clan in EligibleClans())
            {
                if (!state.ClanProfiles.TryGetValue(clan.StringId, out var p)) { yield return clan; continue; }
                if (now - p.Day >= interval) { yield return clan; continue; }
                if (P.RegenerateOnLeaderChange && p.LeaderId != clan.Leader.StringId) { yield return clan; continue; }
                // Changed tier (the player joined/left the kingdom), or the AI became available for a detailed clan never tried with it.
                var detailed = IsDetailed(clan);
                if (p.Detailed != detailed) { yield return clan; continue; }
                if (detailed && !p.AiTried && P.UseAi && AiClient.IsConnected) yield return clan;
            }
        }

        // ── AI request ──

        private static void StartRequest(List<Clan> batch)
        {
            var request = BuildRequest(batch);
            var ids = batch.Select(c => c.StringId).ToList();
            foreach (var id in ids) Pending.Add(id);
            var campaignId = Campaign.Current?.UniqueGameId;
            ModLog.Info($"Clan profiles: asking the AI for {ids.Count} clan(s) ({string.Join(", ", batch.Select(c => c.Name))}), ~{AiClient.EstimateTokens(request.System + request.User)} tokens.");

            Task.Run(async () =>
            {
                var result = await AiClient.SendAsync(request).ConfigureAwait(false);
                MainThread.Post(() => Apply(campaignId, ids, result));
            });
        }

        /// <summary>The full request for a batch (also used by the console preview, without sending).</summary>
        public static AiRequest BuildRequest(List<Clan> batch)
        {
            var bios = BiographySource.Create();
            var clans = new JArray(batch.Select(c => ClanInput(c, bios)));
            var values = new Dictionary<string, string>
            {
                ["LANGUAGE"] = P.Language,
                ["CLANS"] = clans.ToString(Formatting.None),
                ["SCHEMA"] = PromptLibrary.Get(PromptSchema) ?? "",
                ["MAX_SUMMARY_WORDS"] = P.SummaryMaxWords.ToString(),
                ["LEADER_WEIGHT"] = P.LeaderWeight.ToString("0.##"),
                ["MEMBER_WEIGHT"] = P.MemberWeight.ToString("0.##"),
                ["TRAIT_MIN"] = "-2",
                ["TRAIT_MAX"] = "2",
            };
            return new AiRequest
            {
                Tag = "clan_profile",
                Model = string.IsNullOrWhiteSpace(P.Model) ? null : P.Model,
                Temperature = P.Temperature,
                MaxTokens = P.MaxTokens,
                System = PromptLibrary.Render(PromptLibrary.Get(PromptSystem), values),
                User = PromptLibrary.Render(PromptLibrary.Get(PromptUser), values),
            };
        }

        private static void Apply(string campaignId, List<string> ids, AiResult result)
        {
            foreach (var id in ids) Pending.Remove(id);
            var state = StatecraftStateBehavior.Current;
            if (state == null || Campaign.Current?.UniqueGameId != campaignId) return; // another campaign was loaded meanwhile

            var parsed = new Dictionary<string, ClanProfile>(StringComparer.OrdinalIgnoreCase);
            if (result.Ok)
            {
                var json = AiClient.ExtractJson(result.Text, "clan_profile");
                if (json?["clans"] is JArray arr)
                    foreach (var item in arr.OfType<JObject>())
                    {
                        var id = (string)item["clan_id"];
                        if (id == null || !ids.Contains(id, StringComparer.OrdinalIgnoreCase)) continue;
                        var clan = Clan.All.FirstOrDefault(c => c.StringId == id);
                        if (clan?.Leader == null) continue;
                        parsed[id] = FromAi(clan, item);
                    }
                else ModLog.Warn($"Clan profiles: the AI answer is not the expected JSON (prompt files: {PromptLibrary.SourceOf(PromptUser)}). Enable Ai.LogTraffic to inspect it.");
            }

            var fallback = 0;
            foreach (var id in ids)
            {
                var clan = Clan.All.FirstOrDefault(c => c.StringId == id);
                if (clan?.Leader == null) continue;
                if (parsed.TryGetValue(id, out var profile)) { Store(state, profile); continue; }
                if (StatecraftConfig.ExternalAi.AutoFallback) { var rp = RulesProfile(clan); rp.AiTried = true; Store(state, rp); fallback++; }
                // else: stays due; retried on a later day.
            }
            ModLog.Info($"Clan profiles: {parsed.Count} from AI, {fallback} by rules (fallback).");
        }

        private static ClanProfile FromAi(Clan clan, JObject item)
        {
            var valid = new HashSet<string>(Clan.All.Where(c => !c.IsEliminated && c != clan).Select(c => c.StringId), StringComparer.OrdinalIgnoreCase);
            List<string> Ids(string key) => (item[key] as JArray)?.Values<string>().Where(x => x != null && valid.Contains(x)).Distinct().Take(5).ToList() ?? new List<string>();
            var summary = ((string)item["summary"] ?? "").Trim();
            if (summary.Length > P.SummaryMaxChars) summary = summary.Substring(0, P.SummaryMaxChars).TrimEnd() + "...";
            return new ClanProfile
            {
                ClanId = clan.StringId,
                LeaderId = clan.Leader.StringId,
                Day = GameAccess.Today,
                Source = "ai",
                Detailed = true,
                AiTried = true,
                Summary = summary,
                Values = (item["values"] as JArray)?.Values<string>().Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Take(4).ToList() ?? new List<string>(),
                Greed = Axis(item["greed"]),
                Mercy = Axis(item["mercy"]),
                Honor = Axis(item["honor"]),
                LoyaltyToRuler = Axis(item["loyalty_to_ruler"]),
                RiskAppetite = Axis(item["risk_appetite"]),
                Allies = Ids("allies"),
                Enemies = Ids("enemies"),
            };
        }

        private static int Axis(JToken token)
        {
            if (token == null) return 0;
            try { return Math.Max(-2, Math.Min(2, (int)Math.Round(token.Value<double>()))); }
            catch (FormatException) { return 0; }
            catch (InvalidCastException) { return 0; }
        }

        private static void Store(StatecraftState state, ClanProfile profile)
        {
            if (profile != null) state.ClanProfiles[profile.ClanId] = profile;
        }

        // ── Input (what the AI sees) ──

        private static JObject ClanInput(Clan clan, BiographySource bios)
        {
            var ruler = clan.Kingdom?.Leader;
            var members = Members(clan).Select(m => new JObject
            {
                ["name"] = m.hero.Name?.ToString(),
                ["role"] = m.hero == clan.Leader ? "leader" : "member",
                ["weight"] = m.weight,
                ["age"] = (int)m.hero.Age,
                ["traits"] = TraitsJson(m.hero),
                ["bio"] = bios.For(m.hero),
            });
            var input = new JObject
            {
                ["clan_id"] = clan.StringId,
                ["name"] = clan.Name?.ToString(),
                ["tier"] = clan.Tier,
                ["kingdom"] = clan.Kingdom?.Name?.ToString(),
                ["ruler"] = ruler?.Name?.ToString(),
                ["is_ruling_clan"] = clan.Kingdom != null && clan.Kingdom.RulingClan == clan,
                ["leader_gold"] = clan.Leader.Gold,
                ["fiefs"] = new JArray(clan.Fiefs.Select(f => f.Name?.ToString())),
                ["relation_to_ruler"] = ruler != null && ruler != clan.Leader ? clan.Leader.GetRelation(ruler) : (int?)null,
                ["members"] = new JArray(members),
                ["history"] = new JArray(History(clan)),
                ["relation_candidates"] = new JArray(RelationCandidates(clan).Select(x => new JObject
                {
                    ["clan_id"] = x.clan.StringId, ["name"] = x.clan.Name?.ToString(), ["relation"] = x.relation,
                })),
            };
            return input;
        }

        /// <summary>Adult lords of the clan, leader first, at most AiProfiles.MaxMembers.</summary>
        private static IEnumerable<(Hero hero, float weight)> Members(Clan clan, bool leaderOnly = false) =>
            leaderOnly ? new[] { (clan.Leader, 1f) } :
            clan.Heroes.Where(h => h != null && h.IsAlive && !h.IsChild && (h.IsLord || h == clan.Leader))
                .OrderByDescending(h => h == clan.Leader).ThenByDescending(h => h.Age)
                .Take(Math.Max(1, P.MaxMembers))
                .Select(h => (h, h == clan.Leader ? P.LeaderWeight : P.MemberWeight))
                .Where(x => x.Item2 > 0);

        internal static JObject TraitsJson(Hero hero)
        {
            var o = new JObject();
            foreach (var (id, level) in Traits(hero))
                if (level != 0) o[id.ToLowerInvariant()] = level;
            return o;
        }

        private static IEnumerable<(string id, int level)> Traits(Hero hero)
        {
            foreach (var trait in new[] { DefaultTraits.Calculating, DefaultTraits.Generosity, DefaultTraits.Valor, DefaultTraits.Mercy, DefaultTraits.Honor })
                if (trait != null) yield return (trait.StringId, hero.GetTraitLevel(trait));
        }

        internal static IEnumerable<string> History(Clan clan, int max = -1)
        {
            var state = StatecraftStateBehavior.Current;
            if (state == null || (max < 0 ? P.HistoryEntries : max) <= 0) yield break;
            var now = GameAccess.Today;
            var entries = state.Villages
                .SelectMany(v => (v.Value?.Log ?? new List<VillageLogEntry>()).Select(e => (village: v.Key, e)))
                .Where(x => x.e.ClanId == clan.StringId && x.e.Kind != VillageLogKind.Event)
                .OrderByDescending(x => x.e.Day)
                .Take(max < 0 ? P.HistoryEntries : max);
            foreach (var (villageId, e) in entries)
            {
                var village = GameAccess.FindVillage(villageId)?.Name?.ToString() ?? villageId;
                var project = VillageProjectRegistry.Get(e.Subject)?.Name?.ToString() ?? e.Subject;
                var ago = $"{Math.Max(0, (int)(now - e.Day))} days ago";
                switch (e.Kind)
                {
                    case VillageLogKind.Invest: yield return $"funded {project} in {village} ({ago})"; break;
                    case VillageLogKind.Completed: yield return $"finished {project} in {village} ({ago})"; break;
                    case VillageLogKind.Raid: yield return $"raided {village} ({ago})"; break;
                    case VillageLogKind.Unpaid: yield return $"stopped paying the upkeep of {project} in {village} ({ago})"; break;
                }
            }
        }

        /// <summary>Clans of the same kingdom with the strongest feelings (either way) between the leaders.</summary>
        private static IEnumerable<(Clan clan, int relation)> RelationCandidates(Clan clan)
        {
            if (clan.Kingdom == null || P.RelationCandidates <= 0) return Enumerable.Empty<(Clan, int)>();
            return clan.Kingdom.Clans
                .Where(c => c != clan && !c.IsEliminated && c.Leader != null)
                .Select(c => (c, clan.Leader.GetRelation(c.Leader)))
                .OrderByDescending(x => Math.Abs(x.Item2))
                .Take(P.RelationCandidates);
        }

        // ── Rules profile (no AI) ──

        public static ClanProfile RulesProfile(Clan clan)
        {
            var detailed = IsDetailed(clan);
            var members = Members(clan, leaderOnly: !detailed && P.OthersLeaderOnly).ToList();
            var total = members.Sum(m => m.weight);
            float Avg(Func<Dictionary<string, int>, float> f) => total <= 0 ? 0 :
                members.Sum(m => m.weight * f(Traits(m.hero).ToDictionary(t => t.id, t => t.level))) / total;

            var greed = Avg(t => (Get(t, "Calculating") - Get(t, "Generosity")) / 2f);
            var mercy = Avg(t => Get(t, "Mercy"));
            var honor = Avg(t => Get(t, "Honor"));
            var risk = Avg(t => Get(t, "Valor"));
            var ruler = clan.Kingdom?.Leader;
            var loyalty = clan.Kingdom?.RulingClan == clan ? 2f
                : ruler == null ? 0f
                : clan.Leader.GetRelation(ruler) / (float)Math.Max(1, P.RelationThreshold) + Get(Traits(clan.Leader).ToDictionary(t => t.id, t => t.level), "Honor") * 0.5f;

            var candidates = RelationCandidates(clan).ToList();
            var profile = new ClanProfile
            {
                ClanId = clan.StringId,
                LeaderId = clan.Leader.StringId,
                Day = GameAccess.Today,
                Source = "rules",
                Detailed = detailed,
                Greed = Clamp(greed), Mercy = Clamp(mercy), Honor = Clamp(honor), LoyaltyToRuler = Clamp(loyalty), RiskAppetite = Clamp(risk),
                Allies = candidates.Where(x => x.relation >= P.RelationThreshold).Select(x => x.clan.StringId).Take(3).ToList(),
                Enemies = candidates.Where(x => x.relation <= -P.RelationThreshold).Select(x => x.clan.StringId).Take(3).ToList(),
            };
            profile.Values = Words(profile).Take(4).ToList();
            profile.Summary = $"{clan.Name}, led by {clan.Leader.Name}: " + (profile.Values.Count > 0 ? string.Join(", ", profile.Values) : "no strong leanings") + ".";
            return profile;
        }

        private static IEnumerable<string> Words(ClanProfile p)
        {
            if (p.Greed >= 1) yield return "greedy"; else if (p.Greed <= -1) yield return "generous";
            if (p.Mercy >= 1) yield return "merciful"; else if (p.Mercy <= -1) yield return "cruel";
            if (p.Honor >= 1) yield return "honorable"; else if (p.Honor <= -1) yield return "devious";
            if (p.LoyaltyToRuler >= 1) yield return "loyal to the ruler"; else if (p.LoyaltyToRuler <= -1) yield return "restless under the ruler";
            if (p.RiskAppetite >= 1) yield return "daring"; else if (p.RiskAppetite <= -1) yield return "cautious";
        }

        private static int Get(Dictionary<string, int> traits, string id) => traits.TryGetValue(id, out var v) ? v : 0;
        private static int Clamp(float v) => Math.Max(-2, Math.Min(2, (int)Math.Round(v)));

        // ── Console helpers ──

        public static string Describe(Clan clan)
        {
            var p = Get(clan);
            if (p == null) return $"{clan.Name}: no profile yet{(Pending.Contains(clan.StringId) ? " (AI request in flight)" : "")}.";
            string Names(List<string> ids) => ids.Count == 0 ? "-" : string.Join(", ", ids.Select(id => Clan.All.FirstOrDefault(c => c.StringId == id)?.Name?.ToString() ?? id));
            var age = GameAccess.Today - p.Day;
            return $"{clan.Name} [{clan.StringId}] - {p.Source}, {(p.Detailed ? "all members" : "leader only")}, {age:0} days old\n" +
                   $"  greed {p.Greed:+0;-0;0}  mercy {p.Mercy:+0;-0;0}  honor {p.Honor:+0;-0;0}  loyalty {p.LoyaltyToRuler:+0;-0;0}  risk {p.RiskAppetite:+0;-0;0}\n" +
                   $"  values: {(p.Values.Count == 0 ? "-" : string.Join(", ", p.Values))}\n" +
                   $"  allies: {Names(p.Allies)} | enemies: {Names(p.Enemies)}\n" +
                   $"  {p.Summary}";
        }

        /// <summary>Writes the rendered prompt for a clan's batch to Configs/Statecraft/ai_preview.txt (nothing is sent).</summary>
        public static string Preview(Clan clan)
        {
            var batch = new List<Clan> { clan };
            var batchSize = Math.Max(1, StatecraftConfig.ExternalAi.BatchSize);
            if (clan.Kingdom != null)
                batch.AddRange(EligibleClans().Where(c => c != clan && c.Kingdom == clan.Kingdom).Take(batchSize - 1));
            var request = BuildRequest(batch);
            var path = Path.Combine(ModPaths.UserDataDirectory, "ai_preview.txt");
            Directory.CreateDirectory(ModPaths.UserDataDirectory);
            File.WriteAllText(path, "--- SYSTEM\n" + request.System + "\n\n--- USER\n" + request.User + "\n", new UTF8Encoding(false));
            return $"Preview of a {batch.Count}-clan request (not sent): ~{AiClient.EstimateTokens(request.System + request.User)} input tokens, " +
                   $"max {request.MaxTokens} output. Prompts: {PromptLibrary.SourceOf(PromptSystem)}/{PromptLibrary.SourceOf(PromptUser)}. Written to {path}";
        }
    }

    /// <summary>Biographies, in order: ChatAi's biography.txt (read-only) → the game's encyclopedia text → none.</summary>
    internal sealed class BiographySource
    {
        private Dictionary<string, string> _chatAiFolders;

        public static BiographySource Create()
        {
            var source = new BiographySource();
            if (P.UseChatAiBio && ChatAiDossier.TryResolve())
                source._chatAiFolders = ChatAiDossier.KnownNpcFolders();
            return source;
        }

        public string For(Hero hero, int maxChars = -1)
        {
            var max = maxChars < 0 ? P.BioMaxChars : maxChars;
            if (max <= 0 || hero == null) return null;
            string text = null;
            if (_chatAiFolders != null && _chatAiFolders.TryGetValue(hero.StringId, out var dir))
            {
                try
                {
                    var file = Path.Combine(dir, "biography.txt");
                    if (File.Exists(file)) text = File.ReadAllText(file, Encoding.UTF8);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            if (string.IsNullOrWhiteSpace(text) && P.UseEncyclopedia) text = hero.EncyclopediaText?.ToString();
            if (string.IsNullOrWhiteSpace(text)) return null;
            text = string.Join(" ", text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).Where(l => !(l.StartsWith("|") && l.EndsWith("|"))));
            if (text.Length <= max) return text;
            var cut = text.LastIndexOf(' ', max);
            return text.Substring(0, cut > max / 2 ? cut : max).TrimEnd() + "...";
        }
    }

    public sealed class ClanProfileBehavior : CampaignBehaviorBase
    {
        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, _ => Run());
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, Run);
        }

        public override void SyncData(IDataStore dataStore) { }

        private static void Run()
        {
            try { ClanProfiles.Tick(); }
            catch (Exception ex) { ModLog.Error("Clan profiles: tick failed.", ex); }
        }
    }
}
