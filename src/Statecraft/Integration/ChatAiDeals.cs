using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using Statecraft.Config;
using Statecraft.Engine;
using Statecraft.Infrastructure;
using Statecraft.LordAi;
using Statecraft.State;

namespace Statecraft.Integration
{
    /// <summary>
    /// EXPERIMENTAL "chat deals": a lord convinced in a ChatAi conversation funds a project in one of his villages.
    ///
    /// How, without patching ChatAi:
    /// 1) the lord's ChatAi sheet gets a StaticStats entry (ChatAiDossier.DealsKey) listing what he would fund now
    ///    and asking him to write "Statecraft: invest village=&lt;id&gt; project=&lt;id&gt;" in his internal_thoughts
    ///    when he commits. With ChatAi's Planning Step on, internal_thoughts is never shown to the player and ChatAi
    ///    stores it in npcs/&lt;name&gt;__&lt;heroId&gt;/thoughts.json;
    /// 2) every few game hours we read only the NEW entries of those files (read-only);
    /// 3) the AI only suggests: the deal goes through InvestmentService (owner, gold, limits, cooldowns) and,
    ///    optionally, the lord's own payback rule; then (optionally) the player confirms.
    ///
    /// Entries older than the session start are ignored: thoughts.json is per campaign, not per save, so after loading
    /// an older save it may hold conversations from an abandoned timeline.
    /// </summary>
    public static class ChatAiDeals
    {
        private static readonly Regex Marker = new Regex(
            @"(?:Statecraft|VillageInvest)\s*:\s*(?:invest|investir|fund|financiar)\w*\W+village\s*=\s*[""']?(?<v>[^\s""',;]+)[""']?[\s,;]+project\s*=\s*[""']?(?<p>[^\s""',;]+)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static DateTime _sessionStartUtc = DateTime.MaxValue;
        private static readonly Dictionary<string, DateTime> LastSeen = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> FileTimes = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static int _hours;

        private static bool On =>
            StatecraftConfig.IsLoaded && StatecraftConfig.General.Enabled && StatecraftConfig.ChatAi.Enabled && StatecraftConfig.ChatAi.Deals;

        internal static void StartSession()
        {
            _sessionStartUtc = DateTime.UtcNow;
            LastSeen.Clear();
            FileTimes.Clear();
            _hours = 0;
        }

        internal static void Reset()
        {
            _sessionStartUtc = DateTime.MaxValue;
            LastSeen.Clear();
            FileTimes.Clear();
        }

        // ── 1) The offer in the lord's sheet ──

        /// <summary>Text for ChatAiDossier.DealsKey (null = this hero gets no entry).</summary>
        public static string BuildOffer(Hero hero)
        {
            var clan = hero?.Clan;
            var state = StatecraftStateBehavior.Current;
            if (clan == null || clan.Leader != hero || clan == Clan.PlayerClan || state == null) return null;
            if (!LordInvestmentPlanner.VillagesOf(clan).Any()) return null;

            // Observed (2026-12-07): with a generic template the model wrote "I write the intent line" instead of the line.
            // So every option carries its ready-to-copy line, and the text says that only the literal line has an effect.
            const string how = "GAME MECHANIC - funding a village project with your clan's gold. A promise only becomes real in the world if the LAST line " +
                               "of internal_thoughts is the exact line of that project below, copied character by character. Describing it, paraphrasing it " +
                               "or saying you will write it does nothing. Copy it ONLY when, in this exchange, you clearly commit; never put it in the response.";

            var daysLeft = CooldownDaysLeft(state, hero);
            if (daysLeft > 0)
                return $"You funded a village project after a conversation recently; you will not commit to another for {Math.Ceiling(daysLeft):0} days.";

            var options = Options(clan).ToList();
            if (options.Count == 0)
                return "You cannot fund any village project right now (not enough gold, nothing suitable, or nothing worth it for you).";

            var list = options.Select(c =>
            {
                var cost = $"{c.Price.Gold:N0} denars" + (c.Price.Influence > 0 ? $" + {c.Price.Influence:0} influence" : "");
                var back = c.PaybackYears.HasValue ? $"pays back in ~{c.PaybackYears.Value:0.0} years" : "no gold return, helps the villagers";
                return $"- {c.Project.Name} in {c.Village.Name} ({cost}, {back}). Line: Statecraft: invest village={c.Village.Settlement.StringId} project={ShortId(c.Project.Id)}";
            });
            return how + "\nProjects you would consider now:\n" + string.Join("\n", list);
        }

        private static IEnumerable<ProjectCandidate> Options(Clan clan) =>
            LordInvestmentPlanner.Rank(clan, includeBlocked: false, randomize: false)
                .Where(c => !(StatecraftConfig.ChatAi.DealsRespectTraits && c.TooSlow))
                .Take(Math.Max(1, StatecraftConfig.ChatAi.DealsMaxOptions));

        // ── 2) Reading ChatAi's thoughts.json ──

        internal static void OnHourlyTick()
        {
            if (++_hours < Math.Max(1, StatecraftConfig.ChatAi.DealsScanIntervalHours)) return;
            _hours = 0;
            Scan();
        }

        /// <summary>Reads new thoughts and processes the deals found. Returns how many deals were found.</summary>
        public static int Scan()
        {
            if (!On || Campaign.Current == null || _sessionStartUtc == DateTime.MaxValue || !ChatAiDossier.TryResolve()) return 0;
            var found = new List<(string npcId, string village, string project)>();
            foreach (var folder in ChatAiDossier.KnownNpcFolders())
            {
                var path = Path.Combine(folder.Value, "thoughts.json");
                try
                {
                    if (!File.Exists(path)) continue;
                    var written = File.GetLastWriteTimeUtc(path);
                    if (written < _sessionStartUtc) continue;
                    if (FileTimes.TryGetValue(path, out var known) && known == written) continue;
                    FileTimes[path] = written;

                    var entries = JObject.Parse(File.ReadAllText(path))["Entries"] as JArray;
                    if (entries == null) continue;
                    LastSeen.TryGetValue(folder.Key, out var seen);
                    var after = seen > _sessionStartUtc ? seen : _sessionStartUtc;
                    foreach (var entry in entries.OfType<JObject>())
                    {
                        if (!DateTime.TryParse((string)entry["TimestampUtc"], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var ts)) continue;
                        ts = ts.ToUniversalTime();
                        if (ts <= after) continue;
                        if (ts > seen) seen = ts;
                        var match = Marker.Match((string)entry["InternalThoughts"] ?? "");
                        if (!match.Success) continue;
                        var npcId = (string)entry["NpcId"];
                        found.Add((string.IsNullOrEmpty(npcId) ? folder.Key : npcId,
                            match.Groups["v"].Value.TrimEnd('.', ')', ']'), match.Groups["p"].Value.TrimEnd('.', ')', ']')));
                    }
                    if (seen > DateTime.MinValue) LastSeen[folder.Key] = seen;
                }
                catch (Exception ex)
                {
                    ModLog.Warn($"ChatAi deals: could not read {path}: {ex.Message}");
                }
            }
            foreach (var deal in found)
            {
                try { Process(deal.npcId, deal.village, deal.project); }
                catch (Exception ex) { ModLog.Error("ChatAi deals: failed to process a deal.", ex); }
            }
            return found.Count;
        }

        // ── 3) Validation and execution ──

        private static void Process(string npcId, string villageQuery, string projectQuery)
        {
            ModLog.Info($"ChatAi deals: '{npcId}' committed to invest village={villageQuery} project={projectQuery}.");
            var state = StatecraftStateBehavior.Current;
            if (state == null || !ChatAiDossier.HeroById().TryGetValue(npcId, out var hero) || !hero.IsAlive) return;
            var clan = hero.Clan;
            if (clan == null || clan.Leader != hero || clan == Clan.PlayerClan)
            {
                Refuse(hero, null, null, "only a clan leader can spend the clan's gold");
                return;
            }
            if (CooldownDaysLeft(state, hero) > 0)
            {
                Refuse(hero, null, null, "you already funded a project after a conversation recently");
                return;
            }

            var candidates = LordInvestmentPlanner.Rank(clan, includeBlocked: true, randomize: false);
            var inVillage = candidates.Where(c => Same(c.Village.Settlement.StringId, villageQuery) || Same(c.Village.Name.ToString(), villageQuery)).ToList();
            if (inVillage.Count == 0)
            {
                Refuse(hero, null, null, $"'{villageQuery}' is not one of your villages");
                return;
            }
            var pick = inVillage.FirstOrDefault(c => Same(c.Project.Id, projectQuery) || Same(ShortId(c.Project.Id), projectQuery) || Same(c.Project.Name.ToString(), projectQuery));
            if (pick == null)
            {
                Refuse(hero, inVillage[0].Village, null, $"there is no project called '{projectQuery}'");
                return;
            }
            if (pick.Block != InvestBlockReason.None)
            {
                Refuse(hero, pick.Village, pick.Project, InvestmentService.Describe(pick.Block, pick.Project).ToString());
                return;
            }
            if (StatecraftConfig.ChatAi.DealsRespectTraits && pick.TooSlow)
            {
                Refuse(hero, pick.Village, pick.Project, "on reflection it would take too long to pay for itself");
                return;
            }

            if (!StatecraftConfig.ChatAi.DealsConfirm)
            {
                Execute(hero, pick);
                return;
            }
            var cost = $"{pick.Price.Gold:N0}" + (pick.Price.Influence > 0 ? $" + {pick.Price.Influence:0} inf." : "");
            var body = new TextObject("{=vi_deal_body}{HERO} se comprometeu na conversa a financiar {PROJECT} em {VILLAGE} ({COST} denares do clã dele/dela).\n\nExecutar o acordo?")
                .SetTextVariable("HERO", hero.Name).SetTextVariable("PROJECT", pick.Project.Name)
                .SetTextVariable("VILLAGE", pick.Village.Name).SetTextVariable("COST", cost).ToString();
            InformationManager.ShowInquiry(new InquiryData(
                new TextObject("{=vi_deal_title}Acordo pelo chat").ToString(), body, true, true,
                new TextObject("{=vi_deal_yes}Executar").ToString(),
                new TextObject("{=vi_deal_no}Ignorar").ToString(),
                () =>
                {
                    try { Execute(hero, pick); }
                    catch (Exception ex) { ModLog.Error("ChatAi deals: failed to execute.", ex); }
                },
                () => ModLog.Info($"ChatAi deals: player ignored {hero.Name}'s deal.")), true);
        }

        private static void Execute(Hero hero, ProjectCandidate pick)
        {
            var instance = InvestmentService.TryInvest(pick.Village, hero.Clan, pick.Project, out var check);
            if (instance == null)
            {
                Refuse(hero, pick.Village, pick.Project, InvestmentService.Describe(check.Reason, pick.Project).ToString());
                return;
            }
            var state = StatecraftStateBehavior.Current;
            if (state != null) state.ChatDealLastDay[hero.StringId] = GameAccess.Today;
            ModLog.Info($"ChatAi deals: {hero.Name} funded '{pick.Project.Id}' in {pick.Village.Name} (#{instance.InstanceId}).");
            GameAccess.Notify(new TextObject("{=vi_deal_done}{HERO} cumpriu o acordo: financiou {PROJECT} em {VILLAGE}.")
                .SetTextVariable("HERO", hero.Name).SetTextVariable("PROJECT", pick.Project.Name).SetTextVariable("VILLAGE", pick.Village.Name), positive: true);
            ChatAiBridge.Tell($"deal:{instance.InstanceId}", new[] { hero },
                $"You kept your word to {Hero.MainHero?.Name}: you funded a {pick.Project.Name} in {pick.Village.Name}.");
            ChatAiDossier.Refresh(); // the offer in his sheet changes now (cooldown), not tomorrow
        }

        private static void Refuse(Hero hero, TaleWorlds.CampaignSystem.Settlements.Village village, Api.IVillageProject project, string reason)
        {
            ModLog.Info($"ChatAi deals: {hero.Name}'s deal refused: {reason}.");
            var what = project == null ? "a village project" : $"a {project.Name}" + (village == null ? "" : $" in {village.Name}");
            GameAccess.Notify(new TextObject("{=vi_deal_fail}{HERO} prometeu financiar {WHAT}, mas não foi possível: {REASON}.")
                .SetTextVariable("HERO", hero.Name).SetTextVariable("WHAT", what).SetTextVariable("REASON", reason), positive: false);
            ChatAiBridge.Tell($"dealfail:{hero.StringId}:{(int)GameAccess.Today}:{project?.Id}", new[] { hero },
                $"You promised {Hero.MainHero?.Name} to fund {what}, but it could not be done: {reason}.");
        }

        private static double CooldownDaysLeft(StatecraftState state, Hero hero)
        {
            var cooldown = StatecraftConfig.ChatAi.DealsCooldownDays;
            if (cooldown <= 0 || !state.ChatDealLastDay.TryGetValue(hero.StringId, out var last)) return 0;
            return last + TimeScale.Days(cooldown) - GameAccess.Today;
        }

        private static bool Same(string a, string b) => !string.IsNullOrEmpty(a) && string.Equals(a.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

        private static string ShortId(string id)
        {
            var dot = id.LastIndexOf('.');
            return dot >= 0 ? id.Substring(dot + 1) : id;
        }

        public static string Status() =>
            !StatecraftConfig.ChatAi.Deals ? "ChatAi deals: disabled in settings (experimental)." :
            !ChatAiDossier.TryResolve() ? "ChatAi deals: inactive (ChatAi not loaded or its API changed)." :
            $"ChatAi deals: active; reading thoughts.json newer than {(_sessionStartUtc == DateTime.MaxValue ? "-" : _sessionStartUtc.ToLocalTime().ToString("HH:mm:ss"))}. Needs ChatAi's NPC Planning Step on.";
    }

    public sealed class ChatAiDealsBehavior : CampaignBehaviorBase
    {
        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, _ => ChatAiDeals.StartSession());
            CampaignEvents.HourlyTickEvent.AddNonSerializedListener(this, () =>
            {
                try { ChatAiDeals.OnHourlyTick(); }
                catch (Exception ex) { ModLog.Error("ChatAi deals: hourly scan failed.", ex); }
            });
        }

        public override void SyncData(IDataStore dataStore) { }
    }
}
