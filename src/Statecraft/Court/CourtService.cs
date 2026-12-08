using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Election;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Library;
using Statecraft.Ai;
using Statecraft.Config;
using Statecraft.Engine;
using Statecraft.Infrastructure;
using Statecraft.Integration;
using Statecraft.State;
using C = Statecraft.Config.StatecraftConfig.Court;

namespace Statecraft.Court
{
    /// <summary>A ruling, from the AI ruler (parsed) or from the player (court screen). The mod still enforces every limit.</summary>
    public sealed class RulerDecision
    {
        public string Verdict { get; set; }
        public string Penalty { get; set; }
        public int Amount { get; set; }
        /// <summary>"ruler" / "houses" / "victim"; null = the kingdom's law (Court.FineDestination).</summary>
        public string Destination { get; set; }
        public string VictimClanId { get; set; }
        public string CompensationReason { get; set; }
        /// <summary>Penalty "fief": settlement StringId of the town/castle taken.</summary>
        public string FiefId { get; set; }
        public string Pronouncement { get; set; }
        public bool FromPlayer { get; set; }
    }

    /// <summary>
    /// Kingdom court, as a session in parts: opening (ruler) → accusation → defense → AI jurors → player juror (last) → ruler.
    /// Consecutive AI parts are written in ONE call; the session stops at the player's parts (court screen) and goes on after.
    /// Without the player it is a single call. The AI only SUGGESTS: the mod counts the jury, charges the ruler's influence to
    /// overrule it, caps every penalty and protects each lord's reserve (Treasury).
    /// </summary>
    public static class CourtService
    {
        public const string PromptSystem = "court_trial.system.txt";
        public const string PromptUser = "court_trial.user.txt";
        public const string PromptSchema = "court_trial.schema.json";

        private static readonly string[] Order = { CourtPart.Opening, CourtPart.Accusation, CourtPart.Defense, CourtPart.Jury, CourtPart.PlayerJuror, CourtPart.Ruler };
        private static readonly Random Rng = new Random();
        private static readonly HashSet<int> InFlight = new HashSet<int>();

        /// <summary>Raised on the main thread whenever a case changes (new lines, waiting for the player, resolved).</summary>
        public static event Action<CourtCase> Changed;

        internal static void Reset() => InFlight.Clear();

        public static bool IsDeliberating(CourtCase @case) => @case != null && InFlight.Contains(@case.Id);

        // ── Opening ──

        /// <summary>Validates and opens a trial. Returns a message (console) and the case, or null if refused.</summary>
        /// <param name="free">No influence cost (trials the mod opens by itself, e.g. embezzlement found after a petition).</param>
        public static CourtCase StartTrial(Hero accuser, Hero defendant, string charge, out string message, bool auto = false, List<string> grievances = null, bool free = false)
        {
            message = null;
            var state = StatecraftStateBehavior.Current;
            if (state == null) { message = "No campaign loaded."; return null; }
            var why = CheckTrial(state, accuser, defendant, out var kingdom, free);
            if (why == null && accuser == Hero.MainHero && string.IsNullOrWhiteSpace(charge)) why = "write your accusation (it is your speech in the court).";
            if (why != null) { message = "Cannot open the trial: " + why; return null; }
            if (!AiClient.TryReserve((int)Math.Floor(GameAccess.Today), out var aiWhy)) { message = "Cannot open the trial now: " + aiWhy; return null; }

            var cost = free ? 0 : Math.Max(0, C.AccuseInfluenceCost);
            if (cost > 0) ChangeClanInfluenceAction.Apply(accuser.Clan, -cost);

            var @case = new CourtCase
            {
                Id = state.NextCourtId++,
                Kind = CourtKind.Trial,
                Status = CourtStatus.Pending,
                Day = GameAccess.Today,
                KingdomId = kingdom.StringId,
                RulerId = kingdom.Leader.StringId,
                AccuserId = accuser.StringId,
                DefendantId = defendant.StringId,
                Charge = Clean(charge, 300),
                Jury = DrawJury(kingdom, accuser, defendant).Select(c => c.StringId).ToList(),
                InfluencePaid = cost,
                Auto = auto,
                Grievances = grievances ?? new List<string>(),
            };
            @case.PlayerRole = PlayerSeat(@case);
            // The player as accuser: the charge he wrote IS his speech.
            if (accuser == Hero.MainHero)
            {
                @case.Lines.Add(new CourtLine { HeroId = accuser.StringId, Role = CourtRole.Accuser, Part = CourtPart.Accusation, Text = Clean(charge, Math.Max(50, C.PlayerMaxChars)) });
                @case.Done.Add(CourtPart.Accusation);
            }
            state.Courts.Add(@case);
            Trim(state);

            var block = Clan.PlayerClan?.Kingdom == kingdom ? PlayerJuryBlock(kingdom, accuser, defendant) : null;
            ModLog.Info($"Court #{@case.Id}: {accuser.Name} accuses {defendant.Name} in {kingdom.Name}{(auto ? " (AI)" : "")}; jury {string.Join(", ", @case.Jury)}" +
                        (@case.PlayerRole != null ? $"; player seat: {@case.PlayerRole}"
                         : Clan.PlayerClan?.Kingdom == kingdom ? $"; player not in the jury: {block ?? "not drawn"}" : "") + ".");
            Advance(@case, reserved: true);
            if (@case.PlayerRole != null) CourtUi.Invite(@case);
            message = $"Court #{@case.Id} convened in {kingdom.Name}: {accuser.Name} accuses {defendant.Name}" +
                      (cost > 0 ? $" ({cost} influence paid)" : "") + $". Jury: {JuryNames(@case)}." +
                      (@case.PlayerRole != null ? $" You take part as {@case.PlayerRole}." : " The court deliberates (AI)...");
            return @case;
        }

        /// <summary>Null if the trial may be opened.</summary>
        public static string CheckTrial(StatecraftState state, Hero accuser, Hero defendant, out Kingdom kingdom, bool free = false)
        {
            kingdom = accuser?.Clan?.Kingdom;
            if (!StatecraftConfig.IsLoaded || !StatecraftConfig.General.Enabled || !C.Enabled) return "the court is disabled in the settings (7.2).";
            if (!AiClient.IsConnected) return "the court needs the external AI connected (group 7: enabled, URL and key).";
            if (accuser == null || defendant == null) return "accuser or defendant not found.";
            if (accuser == defendant) return "a lord cannot accuse himself.";
            if (!accuser.IsAlive || !defendant.IsAlive) return "both must be alive.";
            if (accuser.Clan == null || defendant.Clan == null) return "both must belong to a clan.";
            if (kingdom == null || defendant.Clan.Kingdom != kingdom) return "both must be in the same kingdom.";
            if (accuser.Clan == defendant.Clan) return "clan matters are judged by the clan leader, not the court.";
            if (kingdom.Leader == null) return "the kingdom has no ruler.";
            if (defendant == kingdom.Leader) return "the ruler cannot be tried by his own court.";
            if (defendant.Clan.IsUnderMercenaryService || accuser.Clan.IsUnderMercenaryService) return "mercenaries have no seat in the court.";
            if (defendant == Hero.MainHero && !C.PlayerCanBeAccused) return "the player cannot be accused (setting Court.PlayerCanBeAccused).";
            var kingdomId = kingdom.StringId;
            if (state.Courts.Any(c => c.Status == CourtStatus.Pending && c.KingdomId == kingdomId)) return "this kingdom's court is already in session.";
            if (state.CourtImmuneUntil.TryGetValue(defendant.StringId, out var until) && until > GameAccess.Today)
                return $"{defendant.Name} was tried recently (immune for {Math.Ceiling(until - GameAccess.Today)} more days).";
            var cost = free ? 0 : Math.Max(0, C.AccuseInfluenceCost);
            if (accuser.Clan.Influence < cost) return $"{accuser.Clan.Name} needs {cost} influence to accuse (has {accuser.Clan.Influence:0}).";
            if (!DrawJury(kingdom, accuser, defendant).Any()) return "no house is available for the jury.";
            return null;
        }

        /// <summary>Random houses, excluding accuser, defendant, the ruler's clan and mercenaries. The player's clan, if drawn, speaks last.</summary>
        internal static List<Clan> DrawJury(Kingdom kingdom, Hero accuser, Hero defendant)
        {
            var excluded = new HashSet<Clan> { accuser.Clan, defendant?.Clan, kingdom.Leader?.Clan };
            if (C.ExcludePlayerFromJury) excluded.Add(Clan.PlayerClan);
            return kingdom.Clans
                .Where(c => c != null && !excluded.Contains(c) && !c.IsEliminated && !c.IsUnderMercenaryService && c.Leader != null && c.Leader.IsAlive)
                .OrderBy(_ => Rng.Next())
                .Take(Math.Max(1, C.JurySize))
                .OrderBy(c => c == Clan.PlayerClan)
                .ToList();
        }

        /// <summary>Why the player's clan cannot sit in this kingdom's jury, or null if it can.</summary>
        public static string PlayerJuryBlock(Kingdom kingdom, Hero accuser = null, Hero defendant = null)
        {
            var clan = Clan.PlayerClan;
            if (clan == null || Hero.MainHero == null) return "no player clan";
            if (C.ExcludePlayerFromJury) return "setting 'Jogador fora do júri' (7.2, per save) is on";
            if (clan.Kingdom != kingdom) return $"your clan is not in {kingdom?.Name}";
            if (clan.IsUnderMercenaryService) return "your clan serves as mercenary (mercenaries have no seat in the court)";
            if (kingdom.Leader?.Clan == clan) return "you are the ruler";
            if (accuser?.Clan == clan || defendant?.Clan == clan) return "you are a party in the case";
            return null;
        }

        internal static string PlayerSeat(CourtCase @case)
        {
            var me = Hero.MainHero?.StringId;
            if (me == null) return null;
            if (@case.DefendantId == me) return CourtRole.Defendant;
            if (@case.RulerId == me) return CourtRole.Ruler;
            if (@case.Jury.Contains(Clan.PlayerClan?.StringId)) return CourtRole.Juror;
            if (@case.AccuserId == me) return CourtRole.Accuser;
            return null;
        }

        // ── Session driver ──

        internal static IEnumerable<string> Parts(CourtCase @case) =>
            Order.Where(p => (p != CourtPart.PlayerJuror || @case.Jury.Contains(Clan.PlayerClan?.StringId)) &&
                             (p != CourtPart.Defense || !IsPetition(@case))); // a petition has no defendant

        public static bool IsPetition(CourtCase @case) => @case?.Kind == CourtKind.Petition;

        /// <summary>Whether a part is the player's to write (the AI never writes the player's juror seat).</summary>
        public static bool IsPlayerPart(CourtCase @case, string part)
        {
            var me = Hero.MainHero?.StringId;
            if (me == null) return false;
            switch (part)
            {
                case CourtPart.PlayerJuror: return true;
                case CourtPart.Defense: return !@case.PlayerAbstained && @case.DefendantId == me;
                case CourtPart.Ruler: return !@case.PlayerAbstained && @case.RulerId == me;
                default: return false;
            }
        }

        /// <summary>Writes the next AI parts, waits for the player, or finishes. Main thread.</summary>
        internal static void Advance(CourtCase @case, bool reserved = false)
        {
            if (@case.Status != CourtStatus.Pending || InFlight.Contains(@case.Id)) return;
            var batch = new List<string>();
            foreach (var part in Parts(@case))
            {
                if (@case.Done.Contains(part)) continue;
                if (part == CourtPart.PlayerJuror && @case.PlayerAbstained) { @case.Done.Add(part); continue; }
                if (IsPlayerPart(@case, part))
                {
                    if (batch.Count > 0) break;
                    @case.Awaiting = part;
                    Changed?.Invoke(@case);
                    CourtUi.Invite(@case);
                    return;
                }
                batch.Add(part);
            }
            @case.Awaiting = null;
            if (batch.Count == 0) { Finish(@case, null); return; }

            // A session already under way may pass the daily limit: stopping in the middle would leave the court hanging.
            if (!reserved && !AiClient.TryReserve((int)Math.Floor(GameAccess.Today), out var why, ignoreDailyLimit: true))
            {
                ModLog.Debug($"Court #{@case.Id}: next call postponed ({why}); retried on the next hour.");
                Changed?.Invoke(@case);
                return;
            }
            var request = BuildRequest(@case, batch);
            var campaignId = Campaign.Current?.UniqueGameId;
            InFlight.Add(@case.Id);
            Changed?.Invoke(@case);
            ModLog.Info($"Court #{@case.Id}: writing {string.Join(", ", batch)} (~{AiClient.EstimateTokens(request.System + request.User)} tokens).");
            Task.Run(async () =>
            {
                var result = await AiClient.SendAsync(request).ConfigureAwait(false);
                MainThread.Post(() => OnAnswer(campaignId, @case.Id, batch, result));
            });
        }

        /// <summary>Hourly: sessions that could not call the AI (parallel limit) try again.</summary>
        public static void ResumeStalled()
        {
            var state = StatecraftStateBehavior.Current;
            if (state == null) return;
            foreach (var @case in state.Courts.Where(c => c.Status == CourtStatus.Pending && c.Awaiting == null && !InFlight.Contains(c.Id)).ToList())
                Advance(@case);
        }

        private static void OnAnswer(string campaignId, int caseId, List<string> parts, AiResult result)
        {
            InFlight.Remove(caseId);
            var state = StatecraftStateBehavior.Current;
            if (state == null || Campaign.Current?.UniqueGameId != campaignId) return;
            var @case = state.Courts.FirstOrDefault(c => c.Id == caseId);
            if (@case == null || @case.Status != CourtStatus.Pending) return;
            try
            {
                if (!PartiesAlive(@case)) Archive(@case, "a party is no longer available.");
                else if (!result.Ok) Archive(@case, "the AI did not answer: " + result.Error);
                else
                {
                    var json = AiClient.ExtractJson(result.Text, "court_trial");
                    if (json == null) Archive(@case, "the AI answer is not the expected JSON (saved to ai_last_failure.txt)" + (result.Error != null ? "; " + result.Error : "") + ".");
                    else if (Merge(@case, parts, json)) { @case.Source = "ai"; Advance(@case); return; }
                }
            }
            catch (Exception ex)
            {
                Archive(@case, "error while running the session: " + ex.Message);
                ModLog.Error($"Court #{caseId}: session failed.", ex);
            }
            Closed(@case);
        }

        /// <summary>Takes the AI's parts into the transcript. False (and archived) if unusable.</summary>
        private static bool Merge(CourtCase @case, List<string> parts, JObject json)
        {
            var words = Math.Max(10, C.SpeechMaxWords);
            string Speech(JToken t) => Clean((string)t, words * 9);
            void Line(string heroId, string role, string part, string text, string vote = null, int strength = 0)
            {
                if (!string.IsNullOrWhiteSpace(text))
                    @case.Lines.Add(new CourtLine { HeroId = heroId, Role = role, Part = part, Text = text, Vote = vote, Strength = strength });
            }

            if (string.IsNullOrWhiteSpace(@case.Charge)) @case.Charge = Clean((string)json["charge"], 300);
            if (string.IsNullOrWhiteSpace(@case.Charge) && !IsPetition(@case)) { Archive(@case, "the AI gave no charge."); return false; }

            foreach (var part in parts)
            {
                switch (part)
                {
                    case CourtPart.Opening: Line(@case.RulerId, CourtRole.Ruler, part, Speech(json["opening"])); break;
                    case CourtPart.Accusation: Line(@case.AccuserId, CourtRole.Accuser, part, Speech(json["accusation"] ?? json["petition"])); break;
                    case CourtPart.Defense: Line(@case.DefendantId, CourtRole.Defendant, part, Speech(json["defense"])); break;
                    case CourtPart.Jury:
                    {
                        var answers = (json["jury"] as JArray)?.OfType<JObject>().ToList() ?? new List<JObject>();
                        var spoke = 0;
                        foreach (var clanId in @case.Jury.Where(id => id != Clan.PlayerClan?.StringId))
                        {
                            var clan = Clan.All.FirstOrDefault(c => c.StringId == clanId);
                            var item = answers.FirstOrDefault(a => string.Equals((string)a["clan_id"], clanId, StringComparison.OrdinalIgnoreCase));
                            if (clan?.Leader == null || item == null) continue;
                            Line(clan.Leader.StringId, CourtRole.Juror, part, Speech(item["speech"]), NormalizeVote((string)item["vote"]),
                                 Math.Max(1, Math.Min(3, Int(item["strength"], 2))));
                            spoke++;
                        }
                        var aiJurors = @case.Jury.Count(id => id != Clan.PlayerClan?.StringId);
                        if (aiJurors > 0 && spoke == 0) { Archive(@case, "the AI gave no valid juror (check the clan_id values)."); return false; }
                        break;
                    }
                    case CourtPart.Ruler:
                        if (!(json["ruler"] is JObject ruler)) { Archive(@case, "the AI gave no ruling."); return false; }
                        @case.RulerAnswer = ruler.ToString(Formatting.None);
                        break;
                }
                if (!@case.Done.Contains(part)) @case.Done.Add(part);
            }
            ReadEffects(@case, parts, json["relation_effects"] as JArray);
            Changed?.Invoke(@case);
            return true;
        }

        /// <summary>
        /// "relation_effects": who was offended (or pleased) by whose words. Only speakers written in THIS answer count
        /// (never the player: his words are his own); each change is capped by Court.SpeechRelationMax. Applied at the verdict.
        /// </summary>
        private static void ReadEffects(CourtCase @case, List<string> parts, JArray items)
        {
            var max = Math.Max(0, C.SpeechRelationMax);
            if (items == null || max == 0) return;
            var speakers = new HashSet<string>();
            if (parts.Contains(CourtPart.Opening) || parts.Contains(CourtPart.Ruler)) speakers.Add(@case.RulerId);
            if (parts.Contains(CourtPart.Accusation)) speakers.Add(@case.AccuserId);
            if (parts.Contains(CourtPart.Defense)) speakers.Add(@case.DefendantId);
            if (parts.Contains(CourtPart.Jury))
                foreach (var id in @case.Jury) { var leader = Clan.All.FirstOrDefault(c => c.StringId == id)?.Leader; if (leader != null) speakers.Add(leader.StringId); }
            speakers.Remove(Hero.MainHero?.StringId);

            foreach (var item in items.OfType<JObject>().Take(10))
            {
                var from = Resolve(@case, (string)item["from"]);
                var to = Resolve(@case, (string)item["to"]);
                var change = Math.Max(-max, Math.Min(max, Int(item["change"], 0)));
                if (from == null || to == null || from == to || change == 0 || !speakers.Contains(from)) continue;
                if (@case.Effects.Any(e => e.FromHeroId == from && e.ToHeroId == to)) continue; // one effect per pair
                @case.Effects.Add(new CourtEffect { FromHeroId = from, ToHeroId = to, Change = change, Why = Clean((string)item["why"], 160) });
            }
        }

        /// <summary>"ruler" / "accuser" / "petitioner" / "defendant" / a jury clan_id → hero id.</summary>
        private static string Resolve(CourtCase @case, string who)
        {
            who = (who ?? "").Trim();
            switch (who.ToLowerInvariant())
            {
                case "ruler": return @case.RulerId;
                case "accuser": case "petitioner": return @case.AccuserId;
                case "defendant": return @case.DefendantId;
            }
            var clan = Clan.All.FirstOrDefault(c => c.StringId.Equals(who, StringComparison.OrdinalIgnoreCase));
            if (clan?.Leader == null) return null;
            var known = @case.Jury.Contains(clan.StringId) || clan.Leader.StringId == @case.RulerId || clan.Leader.StringId == @case.AccuserId || clan.Leader.StringId == @case.DefendantId;
            return known ? clan.Leader.StringId : null;
        }

        /// <summary>At the verdict: jurors gain/lose standing with the parties by their vote, and the words' effects apply.</summary>
        private static void ApplyRelations(CourtCase @case, List<string> notes)
        {
            var accuser = FindHero(@case.AccuserId);
            var defendant = FindHero(@case.DefendantId);
            var side = Math.Max(0, C.JurorVoteRelation);
            var other = Math.Max(0, C.JurorVoteRelationAccuser);
            foreach (var line in @case.Lines.Where(l => l.Role == CourtRole.Juror && l.Vote != null && l.Vote != CourtVote.Neutral))
            {
                var juror = FindHero(line.HeroId);
                if (juror == null) continue;
                var yes = line.Vote == CourtVote.Convict;
                if (IsPetition(@case)) Relation(juror, accuser, yes ? side : -other);
                else
                {
                    Relation(juror, defendant, yes ? -side : side);
                    Relation(juror, accuser, yes ? other : -other);
                }
            }
            foreach (var e in @case.Effects)
            {
                Relation(FindHero(e.FromHeroId), FindHero(e.ToHeroId), e.Change);
                ModLog.Info($"Court #{@case.Id}: {Name(e.FromHeroId)} -> {Name(e.ToHeroId)} relation {e.Change:+0;-0} ({e.Why})");
            }
            if (@case.Effects.Count > 0) notes.Add($"{@case.Effects.Count} relation change(s) from the speeches");
        }

        // ── Player input (court screen) ──

        public static string SubmitDefense(CourtCase @case, string text)
        {
            if (@case?.Awaiting != CourtPart.Defense) return "Not your turn.";
            text = Clean(text, Math.Max(50, C.PlayerMaxChars));
            if (text == null) return "Write your defense.";
            @case.Lines.Add(new CourtLine { HeroId = @case.DefendantId, Role = CourtRole.Defendant, Part = CourtPart.Defense, Text = text });
            @case.Done.Add(CourtPart.Defense);
            Advance(@case);
            return null;
        }

        public static string SubmitJuror(CourtCase @case, string text, string vote)
        {
            if (@case?.Awaiting != CourtPart.PlayerJuror) return "Not your turn.";
            text = Clean(text, Math.Max(50, C.PlayerMaxChars));
            if (text == null) return "Write your opinion.";
            vote = NormalizeVote(vote);
            @case.Lines.Add(new CourtLine { HeroId = Hero.MainHero.StringId, Role = CourtRole.Juror, Part = CourtPart.PlayerJuror, Text = text, Vote = vote, Strength = 2 });
            @case.Done.Add(CourtPart.PlayerJuror);
            Advance(@case);
            return null;
        }

        public static string SubmitRuling(CourtCase @case, RulerDecision decision)
        {
            if (@case?.Awaiting != CourtPart.Ruler) return "Not your turn.";
            decision.Pronouncement = Clean(decision.Pronouncement, Math.Max(50, C.PlayerMaxChars));
            if (decision.Pronouncement == null) return "Write your decision.";
            decision.FromPlayer = true;
            @case.Done.Add(CourtPart.Ruler);
            @case.Awaiting = null;
            Finish(@case, decision);
            return null;
        }

        /// <summary>The player declines: the AI speaks for the defendant/ruler; a juror seat stays empty.</summary>
        public static void Abstain(CourtCase @case)
        {
            if (@case == null || @case.Status != CourtStatus.Pending) return;
            @case.PlayerAbstained = true;
            ModLog.Info($"Court #{@case.Id}: the player abstained.");
            if (@case.Awaiting != null) { @case.Awaiting = null; Advance(@case); }
        }

        // ── Verdict ──

        public static (int convict, int acquit) Tally(CourtCase @case)
        {
            var jurors = @case.Lines.Where(l => l.Role == CourtRole.Juror).ToList();
            return (jurors.Where(l => l.Vote == CourtVote.Convict).Sum(l => Math.Max(1, l.Strength)),
                    jurors.Where(l => l.Vote == CourtVote.Acquit).Sum(l => Math.Max(1, l.Strength)));
        }

        /// <summary>Jury verdict; in doubt, for the defendant.</summary>
        public static string JuryVerdict(CourtCase @case)
        {
            var (convict, acquit) = Tally(@case);
            return convict > acquit ? CourtVote.Convict : CourtVote.Acquit;
        }

        private static void Finish(CourtCase @case, RulerDecision decision)
        {
            try
            {
                FinishInternal(@case, decision);
            }
            catch (Exception ex)
            {
                Archive(@case, "error while applying the verdict: " + ex.Message);
                ModLog.Error($"Court #{@case.Id}: verdict failed.", ex);
            }
            Closed(@case);
        }

        private static void FinishInternal(CourtCase @case, RulerDecision decision)
        {
            var state = StatecraftStateBehavior.Current;
            if (!PartiesAlive(@case)) { Archive(@case, "a party is no longer available."); return; }
            var ruler = FindHero(@case.RulerId);
            var accuser = FindHero(@case.AccuserId);
            var defendant = FindHero(@case.DefendantId);
            var petition = IsPetition(@case);
            if (decision == null)
            {
                decision = ParseRuling(@case.RulerAnswer);
                if (decision == null) { Archive(@case, "the AI gave no ruling."); return; }
            }

            @case.JuryVerdict = JuryVerdict(@case);
            var wanted = decision.Verdict == CourtVote.Convict || decision.Verdict == CourtVote.Acquit ? decision.Verdict : @case.JuryVerdict;
            @case.Verdict = @case.JuryVerdict;
            var notes = new List<string>();
            if (wanted != @case.JuryVerdict)
            {
                var cost = Math.Max(0, C.OverruleInfluenceCost);
                if (ruler.Clan != null && ruler.Clan.Influence >= cost)
                {
                    if (cost > 0) ChangeClanInfluenceAction.Apply(ruler.Clan, -cost);
                    @case.Verdict = wanted;
                    @case.Overruled = true;
                    notes.Add($"the ruler overruled the jury ({cost} influence)");
                }
                else notes.Add("the ruler wanted to overrule the jury but lacked influence");
            }
            if (!string.IsNullOrWhiteSpace(decision.Pronouncement))
                @case.Lines.Add(new CourtLine { HeroId = @case.RulerId, Role = CourtRole.Ruler, Part = CourtPart.Ruler, Text = decision.Pronouncement });

            if (petition)
            {
                @case.Penalty = CourtPenaltyKind.None;
                if (@case.Verdict == CourtVote.Convict) PetitionService.Grant(@case, decision, accuser, notes);
            }
            else
            {
                if (@case.Verdict == CourtVote.Convict)
                {
                    ApplyPenalty(@case, decision, ruler, accuser, defendant, notes);
                    Relation(defendant, accuser, C.ConvictRelation);
                }
                else
                {
                    @case.Penalty = CourtPenaltyKind.None;
                    Relation(defendant, accuser, C.AcquitRelation);
                }

                var immunity = TimeScale.Days(Math.Max(0, C.ImmunityDays));
                if (immunity > 0) state.CourtImmuneUntil[defendant.StringId] = GameAccess.Today + immunity;
            }
            ApplyRelations(@case, notes);
            @case.Status = CourtStatus.Resolved;
            @case.Awaiting = null;
            @case.RulerAnswer = null;
            @case.Note = notes.Count == 0 ? null : string.Join("; ", notes);
        }

        private static RulerDecision ParseRuling(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            JObject o;
            try { o = JObject.Parse(json); }
            catch (JsonException) { return null; }
            return new RulerDecision
            {
                Verdict = NormalizeVote((string)o["verdict"]),
                Penalty = ((string)o["penalty"] ?? "").Trim().ToLowerInvariant(),
                Amount = Math.Max(0, Int(o["amount"], 0)),
                Destination = ((string)o["destination"] ?? "").Trim().ToLowerInvariant(),
                VictimClanId = (string)o["victim_clan_id"],
                CompensationReason = Clean((string)o["compensation_reason"], 200),
                FiefId = (string)o["fief_id"],
                Pronouncement = Clean((string)o["pronouncement"], Math.Max(10, C.SpeechMaxWords) * 9),
            };
        }

        private static void ApplyPenalty(CourtCase @case, RulerDecision d, Hero ruler, Hero accuser, Hero defendant, List<string> notes)
        {
            var kind = d.Penalty;
            var asked = Math.Max(0, d.Amount);
            // The heaviest penalties go through the game's own kingdom decisions (or are refused by the settings).
            if (kind == CourtPenaltyKind.Fief || kind == CourtPenaltyKind.Expel)
            {
                var refused = kind == CourtPenaltyKind.Fief ? TakeFief(@case, d.FiefId, defendant, notes) : Expel(@case, defendant, notes);
                if (refused == null) { @case.Penalty = kind; return; }
                notes.Add($"{kind} refused ({refused}): relation penalty instead");
                kind = CourtPenaltyKind.Relation;
                asked = Math.Max(1, C.RelationPenaltyMax / 2);
            }
            // Convicted with no usable penalty (e.g. the ruler wanted to acquit and could not): a mid relation penalty.
            if (kind != CourtPenaltyKind.Fine && kind != CourtPenaltyKind.Relation && kind != CourtPenaltyKind.Renown)
            {
                kind = CourtPenaltyKind.Relation;
                asked = Math.Max(1, C.RelationPenaltyMax / 2);
            }
            @case.Penalty = kind;
            @case.AmountAsked = asked;

            switch (kind)
            {
                case CourtPenaltyKind.Fine:
                {
                    // Destination: the kingdom's law (Court.FineDestination). The AI picks it only with AiChoice; with
                    // Court.AllowCompensation the ruler may award a personal-offense fine to ONE injured house (with a reason).
                    // The player, as ruler, picks it on the screen (same options).
                    var law = FixedDestination();
                    var wanted = d.Destination;
                    string dest;
                    if (law == null || d.FromPlayer)
                        dest = wanted == CourtDestination.Ruler || wanted == CourtDestination.Victim ? wanted : (law ?? CourtDestination.Houses);
                    else if (law == CourtDestination.Houses && wanted == CourtDestination.Victim && C.AllowCompensation)
                    {
                        dest = d.CompensationReason != null ? CourtDestination.Victim : law;
                        if (d.CompensationReason == null) notes.Add("compensation to one house refused: no reason given");
                    }
                    else dest = law;

                    Clan victimClan = accuser.Clan;
                    if (dest == CourtDestination.Victim)
                    {
                        var named = string.IsNullOrWhiteSpace(d.VictimClanId) ? null
                            : KingdomHouses(defendant.Clan.Kingdom, defendant.Clan).FirstOrDefault(c => c.StringId.Equals(d.VictimClanId.Trim(), StringComparison.OrdinalIgnoreCase));
                        if (named != null) victimClan = named;
                        @case.VictimClanId = victimClan.StringId;
                        if (d.CompensationReason != null) notes.Add("compensation: " + d.CompensationReason);
                    }
                    @case.Destination = dest;
                    var amount = Math.Min(Math.Max(1, asked), MaxFine(defendant.Clan));
                    if (amount <= 0) { notes.Add("the defendant's clan has nothing above its reserve: no fine collected"); break; }
                    // The defendant pays first from his own spare gold, then the rest of his clan.
                    var payers = new List<(Hero hero, int amount)>();
                    var own = Math.Min(amount, Treasury.Spare(defendant));
                    if (own > 0) payers.Add((defendant, own));
                    if (amount - own > 0) payers.AddRange(Treasury.PlanClan(defendant.Clan, amount - own, except: defendant));
                    var total = payers.Sum(p => p.amount);
                    var recipients = dest == CourtDestination.Victim ? new List<Hero> { victimClan.Leader ?? accuser }
                        : dest == CourtDestination.Houses ? KingdomHouses(defendant.Clan.Kingdom, defendant.Clan).Select(c => c.Leader).ToList()
                        : new List<Hero> { ruler };
                    var moved = Treasury.Move(payers, Treasury.SplitEqually(recipients, total));
                    @case.Recipients = recipients.Count;
                    @case.AmountApplied = moved;
                    if (moved < asked) notes.Add($"fine limited to {moved:N0} (asked {asked:N0}; capped by Court.FineMax and the lords' reserve)");
                    break;
                }
                case CourtPenaltyKind.Relation:
                {
                    var n = Math.Min(Math.Max(1, asked), Math.Max(0, C.RelationPenaltyMax));
                    if (n > 0) Relation(defendant, ruler, -n);
                    @case.AmountApplied = n;
                    break;
                }
                case CourtPenaltyKind.Renown:
                {
                    var n = Math.Min(Math.Max(1, asked), Math.Max(0, C.RenownPenaltyMax));
                    var clan = defendant.Clan;
                    var before = clan.Renown;
                    clan.Renown = Math.Max(0f, clan.Renown - n); // Clan.AddRenown ignores negatives; the tier never drops in vanilla either
                    @case.AmountApplied = (int)Math.Round(before - clan.Renown);
                    break;
                }
            }
        }

        /// <summary>The defendant's fiefs that the court may take (towns and castles; never the last one with Court.FiefPenaltyKeepLast).</summary>
        public static List<Settlement> TakeableFiefs(Clan clan)
        {
            if (clan == null || !C.FiefPenalty) return new List<Settlement>();
            var fiefs = clan.Fiefs.Where(t => t?.Settlement != null).Select(t => t.Settlement).ToList();
            return C.FiefPenaltyKeepLast && fiefs.Count <= 1 ? new List<Settlement>() : fiefs;
        }

        /// <summary>
        /// Penalty "fief": the game's own vote on who receives the settlement (SettlementClaimantDecision, the same one used when a
        /// lord gives up a fief), proposed by the ruling clan at no influence cost, with the defendant's clan left out.
        /// In the player's kingdom it waits in Kingdom > Decisions; in AI kingdoms it is decided at once. Null = applied.
        /// </summary>
        private static string TakeFief(CourtCase @case, string fiefId, Hero defendant, List<string> notes)
        {
            var kingdom = defendant.Clan?.Kingdom;
            if (kingdom?.RulingClan == null) return "no kingdom";
            if (!C.FiefPenalty) return "disabled in the settings";
            var fiefs = TakeableFiefs(defendant.Clan);
            if (fiefs.Count == 0) return C.FiefPenaltyKeepLast ? "the clan has no fief it can lose" : "the clan has no fief";
            // The named fief; otherwise the poorest one (the likeliest to be neglected).
            var settlement = fiefs.FirstOrDefault(f => f.StringId.Equals((fiefId ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                             ?? fiefs.OrderBy(f => f.Town?.Prosperity ?? 0f).First();
            if (kingdom.UnresolvedDecisions.OfType<SettlementClaimantDecision>().Any(x => x.Settlement == settlement))
                return $"{settlement.Name} is already being voted on";
            kingdom.AddDecision(new SettlementClaimantDecision(kingdom.RulingClan, settlement, null, defendant.Clan), true);
            @case.FiefId = settlement.StringId;
            notes.Add($"{settlement.Name} goes to the kingdom's vote on its new lord");
            return null;
        }

        /// <summary>Penalty "expel": the game's expulsion vote (Court.ExpelMode = Vote) or the court's own decision (Direct). Null = applied.</summary>
        private static string Expel(CourtCase @case, Hero defendant, List<string> notes)
        {
            var clan = defendant.Clan;
            var kingdom = clan?.Kingdom;
            if (kingdom?.RulingClan == null) return "no kingdom";
            switch (C.ExpelMode)
            {
                case CourtExpelMode.Off: return "disabled in the settings";
                case CourtExpelMode.Direct:
                    ChangeKingdomAction.ApplyByLeaveKingdom(clan);
                    notes.Add($"{clan.Name} was expelled from {kingdom.Name} by the court");
                    return null;
                default:
                    if (kingdom.UnresolvedDecisions.OfType<ExpelClanFromKingdomDecision>().Any(x => x.ClanToExpel == clan))
                        return "an expulsion vote is already open";
                    kingdom.AddDecision(new ExpelClanFromKingdomDecision(kingdom.RulingClan, clan), true);
                    notes.Add($"the kingdom votes on expelling {clan.Name}");
                    return null;
            }
        }

        /// <summary>Archived or resolved: refund if archived, notify, tell ChatAi, update the screen.</summary>
        private static void Closed(CourtCase @case)
        {
            if (@case.Status == CourtStatus.Pending) return;
            if (@case.Status == CourtStatus.Archived && @case.InfluencePaid > 0)
            {
                var accuser = FindHero(@case.AccuserId);
                if (accuser?.Clan != null) ChangeClanInfluenceAction.Apply(accuser.Clan, @case.InfluencePaid);
                @case.Note += $" (influence refunded: {@case.InfluencePaid})";
                @case.InfluencePaid = 0;
            }
            // An archived petition (AI failure...) does not count against the clan's next one.
            if (@case.Status == CourtStatus.Archived && IsPetition(@case) && @case.PetitionerClanId != null)
                StatecraftStateBehavior.Current?.PetitionCooldownUntil.Remove(@case.PetitionerClanId);
            Announce(@case);
            Changed?.Invoke(@case);
            if (WantsResultWindow(@case)) CourtUi.QueueResult(@case);
        }

        /// <summary>Court.ShowResult: the player's own cases always (unless Off); else his kingdom or every kingdom.</summary>
        private static bool WantsResultWindow(CourtCase @case)
        {
            if (@case.Status != CourtStatus.Resolved || CourtUi.IsShowing(@case)) return false;
            switch (C.ShowResult)
            {
                case CourtScope.Off: return false;
                case CourtScope.All: return true;
                default: return InvolvesPlayer(@case) || @case.KingdomId == Clan.PlayerClan?.Kingdom?.StringId;
            }
        }

        // ── Prompt ──

        public static AiRequest BuildRequest(CourtCase @case, List<string> parts)
        {
            if (IsPetition(@case)) return PetitionService.BuildRequest(@case, parts);
            var values = new Dictionary<string, string>
            {
                ["LANGUAGE"] = C.Language,
                ["CASE"] = CaseInput(@case, parts).ToString(Formatting.Indented),
                ["PARTS"] = string.Join(", ", parts.Select(p => "\"" + p + "\"")),
                ["SCHEMA"] = PromptLibrary.Get(PromptSchema) ?? "",
                ["SPEECH_MAX_WORDS"] = C.SpeechMaxWords.ToString(),
                ["JURY_SIZE"] = @case.Jury.Count.ToString(),
                ["MAX_FINE"] = MaxFine(FindHero(@case.DefendantId)?.Clan).ToString(),
                ["MAX_RELATION"] = Math.Max(0, C.RelationPenaltyMax).ToString(),
                ["MAX_RENOWN"] = Math.Max(0, C.RenownPenaltyMax).ToString(),
                ["HEAVY_PENALTIES"] = HeavyPenaltiesRule(FindHero(@case.DefendantId)?.Clan),
                ["FINE_DESTINATION_RULE"] = DestinationRule(),
                ["MAX_RELATION_EFFECT"] = Math.Max(0, C.SpeechRelationMax).ToString(),
            };
            return new AiRequest
            {
                Tag = "court_trial",
                Model = string.IsNullOrWhiteSpace(C.Model) ? null : C.Model,
                Temperature = C.Temperature,
                MaxTokens = C.MaxTokens,
                System = PromptLibrary.Render(PromptLibrary.Get(PromptSystem), values),
                User = PromptLibrary.Render(PromptLibrary.Get(PromptUser), values),
            };
        }

        private static JObject CaseInput(CourtCase @case, List<string> parts)
        {
            var bios = BiographySource.Create();
            var ruler = FindHero(@case.RulerId);
            var accuser = FindHero(@case.AccuserId);
            var defendant = FindHero(@case.DefendantId);
            var kingdom = Kingdom.All.FirstOrDefault(k => k.StringId == @case.KingdomId);
            JObject Person(Hero h, bool withBio, bool withFacts) => PersonJson(bios, h, withBio, withFacts);

            var jury = new JArray(@case.Jury.Select(id => Clan.All.FirstOrDefault(c => c.StringId == id)).Where(c => c?.Leader != null).Select(c =>
            {
                var o = Person(c.Leader, false, false);
                o.AddFirst(new JProperty("clan_id", c.StringId));
                o["relation_to_accuser"] = accuser != null ? c.Leader.GetRelation(accuser) : 0;
                o["relation_to_defendant"] = defendant != null ? c.Leader.GetRelation(defendant) : 0;
                o["relation_to_ruler"] = ruler != null ? c.Leader.GetRelation(ruler) : 0;
                if (c == Clan.PlayerClan) o["speaks_himself"] = true; // the player's own speech is in the transcript; never write it
                return o;
            }));

            var rulerJson = Person(ruler, false, false);
            rulerJson["relation_to_accuser"] = ruler.GetRelation(accuser);
            rulerJson["relation_to_defendant"] = ruler.GetRelation(defendant);
            rulerJson["ruler_can_overrule"] = ruler.Clan != null && ruler.Clan.Influence >= Math.Max(0, C.OverruleInfluenceCost);

            var accuserJson = Person(accuser, true, false);
            accuserJson["relation_to_defendant"] = accuser.GetRelation(defendant);
            var defendantJson = Person(defendant, true, true);
            var takeable = TakeableFiefs(defendant.Clan);
            if (takeable.Count > 0)
                defendantJson["fiefs"] = new JArray(takeable.Select(f => new JObject
                {
                    ["id"] = f.StringId, ["name"] = f.Name?.ToString(), ["type"] = f.IsTown ? "town" : "castle",
                    ["prosperity"] = (int)(f.Town?.Prosperity ?? 0f),
                    ["villages"] = new JArray(f.BoundVillages.Select(v => v.Name?.ToString())),
                }));
            defendantJson["relation_to_ruler"] = defendant.GetRelation(ruler);

            var input = new JObject
            {
                ["kingdom"] = kingdom?.Name?.ToString(),
                ["charge"] = @case.Charge ?? "",
                ["ruler"] = rulerJson,
                ["accuser"] = accuserJson,
                ["defendant"] = defendantJson,
                ["jury"] = jury,
            };
            if (@case.Grievances.Count > 0) input["known_grievances"] = new JArray(@case.Grievances);
            var said = Ordered(@case).ToList();
            if (said.Count > 0)
                input["transcript_so_far"] = new JArray(said.Select(l => new JObject
                {
                    ["speaker"] = FindHero(l.HeroId)?.Name?.ToString(), ["role"] = l.Role, ["text"] = l.Text,
                    ["vote"] = l.Vote, ["strength"] = l.Strength > 0 ? (JToken)l.Strength : null,
                }));
            if (parts.Contains(CourtPart.Ruler))
            {
                var (convict, acquit) = Tally(@case);
                input["jury_result"] = new JObject { ["convict_points"] = convict, ["acquit_points"] = acquit, ["verdict"] = JuryVerdict(@case) };
            }
            return input;
        }

        internal static JObject PersonJson(BiographySource bios, Hero h, bool withBio, bool withFacts)
        {
            var o = new JObject
            {
                ["name"] = h.Name?.ToString(),
                ["clan"] = h.Clan?.Name?.ToString(),
                ["age"] = (int)h.Age,
                ["traits"] = ClanProfiles.TraitsJson(h),
            };
            if (h == Hero.MainHero) o["is_player"] = true;
            var profile = ClanProfiles.Get(h.Clan);
            if (profile != null) o["clan_profile"] = ProfileJson(profile);
            if (withBio) { var bio = bios.For(h, Math.Max(0, C.BioMaxChars)); if (bio != null) o["bio"] = bio; }
            if (withFacts)
            {
                o["is_clan_leader"] = h.Clan?.Leader == h;
                o["gold"] = h.Gold;
                o["clan_fiefs"] = new JArray(h.Clan?.Fiefs.Select(f => f.Name?.ToString()) ?? Enumerable.Empty<string>());
                o["recent_deeds"] = new JArray(h.Clan == null ? Enumerable.Empty<string>() : ClanProfiles.History(h.Clan, Math.Max(0, C.HistoryEntries)));
            }
            return o;
        }

        /// <summary>What was already said, for the prompt.</summary>
        internal static JArray TranscriptJson(CourtCase @case) =>
            new JArray(Ordered(@case).Select(l => new JObject
            {
                ["speaker"] = FindHero(l.HeroId)?.Name?.ToString(), ["role"] = l.Role, ["text"] = l.Text,
                ["vote"] = l.Vote, ["strength"] = l.Strength > 0 ? (JToken)l.Strength : null,
            }));

        internal static JObject ProfileJson(ClanProfile p) => new JObject
        {
            ["summary"] = p.Summary,
            ["values"] = new JArray(p.Values),
            ["greed"] = p.Greed, ["mercy"] = p.Mercy, ["honor"] = p.Honor,
            ["loyalty_to_ruler"] = p.LoyaltyToRuler, ["risk_appetite"] = p.RiskAppetite,
        };

        /// <summary>{HEAVY_PENALTIES}: the fief and expulsion lines, only when the settings allow them.</summary>
        private static string HeavyPenaltiesRule(Clan defendantClan)
        {
            var lines = new List<string>();
            if (TakeableFiefs(defendantClan).Count > 0)
                lines.Add("\"fief\": the defendant loses one fief (give \"fief_id\" from the defendant's \"fiefs\"); the kingdom then votes on who receives it. " +
                          "ONLY for grave faults in governing that fief (abandoning it, letting its people starve, gross misrule), never for a small fault;");
            if (C.ExpelMode != CourtExpelMode.Off)
                lines.Add("\"expel\": the defendant's clan is expelled from the kingdom" + (C.ExpelMode == CourtExpelMode.Vote ? " (the kingdom then votes on it)" : "") +
                          ". ONLY for treason, betrayal of the realm or very grave, repeated crimes;");
            return lines.Count == 0 ? "" : string.Join("\n  ", lines);
        }

        /// <summary>The destination sentence for the prompt ({FINE_DESTINATION_RULE}).</summary>
        private static string DestinationRule()
        {
            if (C.FineDestination == FineDestination.AiChoice)
                return "choose \"destination\": \"ruler\" (the ruler's purse), \"houses\" (split among all houses of the kingdom) or \"victim\" " +
                       "(compensation to one injured house: give \"victim_clan_id\" and \"compensation_reason\")";
            var fixedDest = FixedDestination();
            var rule = $"by the law of the kingdom the gold goes to {DestinationText(fixedDest)} (\"destination\": \"{fixedDest}\")";
            if (fixedDest == CourtDestination.Houses && C.AllowCompensation)
                rule += ". ONLY in rare cases of a personal offense against one house (for example adultery with a lord's wife, harming a lord's relative, " +
                        "robbing that clan), the ruler may award the whole fine to the injured house instead: \"destination\": \"victim\", " +
                        "\"victim_clan_id\" (the injured clan, usually the accuser's) and \"compensation_reason\" (one sentence). " +
                        "Offenses against the kingdom, its villages or the common good always go to the houses";
            return rule;
        }

        /// <summary>Null when the AI chooses.</summary>
        public static string FixedDestination()
        {
            switch (C.FineDestination)
            {
                case FineDestination.Ruler: return CourtDestination.Ruler;
                case FineDestination.Victim: return CourtDestination.Victim;
                case FineDestination.AiChoice: return null;
                default: return CourtDestination.Houses;
            }
        }

        private static string DestinationText(string dest) =>
            dest == CourtDestination.Ruler ? "the ruler's purse" : dest == CourtDestination.Victim ? "the accuser, as compensation" : "all houses of the kingdom, in equal parts";

        /// <summary>Clans that receive a fine split among "all houses": the kingdom's non-mercenary clans, except the defendant's.</summary>
        internal static IEnumerable<Clan> KingdomHouses(Kingdom kingdom, Clan except) =>
            kingdom?.Clans.Where(c => c != null && c != except && !c.IsEliminated && !c.IsUnderMercenaryService && c.Leader != null && c.Leader.IsAlive)
            ?? Enumerable.Empty<Clan>();

        public static int MaxFine(Clan clan) => clan == null ? 0 : Math.Max(0, Math.Min(C.FineMax, Treasury.Capacity(clan)));

        // ── Output ──

        /// <summary>Lines in speaking order (parts may be written out of order).</summary>
        public static IEnumerable<CourtLine> Ordered(CourtCase @case) =>
            @case.Lines.Select((l, i) => (l, i))
                .OrderBy(x => Array.IndexOf(Order, x.l.Part ?? RolePart(x.l.Role))).ThenBy(x => x.i)
                .Select(x => x.l);

        private static string RolePart(string role) =>
            role == CourtRole.Accuser ? CourtPart.Accusation : role == CourtRole.Defendant ? CourtPart.Defense : role == CourtRole.Juror ? CourtPart.Jury : CourtPart.Opening;

        private static void Announce(CourtCase @case)
        {
            var text = Summary(@case);
            ModLog.Info($"Court #{@case.Id}:\n{Transcript(@case)}");
            var playerKingdom = Clan.PlayerClan?.Kingdom?.StringId;
            if (@case.KingdomId == playerKingdom || InvolvesPlayer(@case))
            {
                var key = CourtUi.HotkeyText();
                var hint = @case.Status == CourtStatus.Resolved && !CourtUi.IsShowing(@case) && key != null ? $" ({key} to read the session)" : "";
                InformationManager.DisplayMessage(new InformationMessage("[Court] " + text + hint, Colors.Yellow));
            }

            if (@case.Status == CourtStatus.Resolved && C.NotifyChatAi)
            {
                var heroes = new[] { @case.RulerId, @case.AccuserId, @case.DefendantId }.Concat(@case.Lines.Select(l => l.HeroId)).Select(FindHero).Where(h => h != null);
                var news = C.PublicNews == CourtNews.All || (C.PublicNews == CourtNews.Convictions && @case.Verdict == CourtVote.Convict);
                ChatAiBridge.Tell($"court_{@case.Id}", heroes, NewsText(@case), news);
            }
        }

        /// <summary>Self-contained sentence for ChatAi (participants and, optionally, public news).</summary>
        public static string NewsText(CourtCase @case)
        {
            var kingdom = Kingdom.All.FirstOrDefault(k => k.StringId == @case.KingdomId)?.Name?.ToString() ?? "the kingdom";
            if (IsPetition(@case))
                return $"At the court of {kingdom}, presided by {Name(@case.RulerId)}, {Name(@case.AccuserId)} asked the houses of the realm for " +
                       $"{@case.AmountAsked:N0} denars for {PetitionService.Target(@case)}. " +
                       (@case.Verdict == CourtVote.Convict
                           ? $"The petition was granted{(@case.Overruled ? " by the ruler, against the jury" : "")}: {@case.AmountApplied:N0} denars were collected from {@case.Recipients} houses."
                           : $"The petition was refused{(@case.Overruled ? " by the ruler, against the jury" : "")}.");
            var text = $"At the court of {kingdom}, presided by {Name(@case.RulerId)}, {Name(@case.AccuserId)} accused {Name(@case.DefendantId)} of: {@case.Charge}. ";
            if (@case.Verdict != CourtVote.Convict) return text + $"{Name(@case.DefendantId)} was acquitted.";
            text += $"{Name(@case.DefendantId)} was convicted" + (@case.Overruled ? " by the ruler, against the jury" : "") + ". ";
            switch (@case.Penalty)
            {
                case CourtPenaltyKind.Fine:
                    return text + (@case.Destination == CourtDestination.Victim ? $"{Name(@case.DefendantId)} must pay {@case.AmountApplied:N0} denars to {VictimName(@case)} as compensation."
                        : @case.Destination == CourtDestination.Ruler ? $"{Name(@case.DefendantId)} must pay {@case.AmountApplied:N0} denars to the ruler."
                        : $"{Name(@case.DefendantId)} must pay {@case.AmountApplied:N0} denars, shared among the houses of the realm.");
                case CourtPenaltyKind.Relation: return text + $"{Name(@case.DefendantId)} fell out of the ruler's favor.";
                case CourtPenaltyKind.Renown: return text + $"The name of {Name(@case.DefendantId)}'s clan was shamed.";
                case CourtPenaltyKind.Fief: return text + $"{Name(@case.DefendantId)} loses {FiefName(@case)}, and the realm will vote on its new lord.";
                case CourtPenaltyKind.Expel: return text + (C.ExpelMode == CourtExpelMode.Direct ? $"{Name(@case.DefendantId)}'s clan was expelled from the kingdom." : $"The realm will vote on expelling {Name(@case.DefendantId)}'s clan.");
                default: return text.TrimEnd();
            }
        }

        public static bool InvolvesPlayer(CourtCase @case) => PlayerSeat(@case) != null;

        public static string Summary(CourtCase @case)
        {
            var accuser = Name(@case.AccuserId);
            var defendant = IsPetition(@case) ? "the houses (petition)" : Name(@case.DefendantId);
            if (@case.Status == CourtStatus.Pending)
                return $"#{@case.Id}: {accuser} vs {defendant} - " + (@case.Awaiting != null ? $"waiting for you ({@case.Awaiting})" : "the court deliberates...");
            if (IsPetition(@case))
            {
                if (@case.Status == CourtStatus.Archived) return $"#{@case.Id}: petition of {accuser} - archived ({@case.Note}).";
                var jurors = @case.Lines.Where(l => l.Role == CourtRole.Juror).ToList();
                return $"#{@case.Id}: petition of {accuser} ({@case.AmountAsked:N0} for {PetitionService.Target(@case)}) " +
                       (@case.Verdict == CourtVote.Convict ? $"GRANTED: {@case.AmountApplied:N0} collected from {@case.Recipients} houses" : "REFUSED") +
                       $" (jury: {jurors.Count(v => v.Vote == CourtVote.Convict)} for, {jurors.Count(v => v.Vote == CourtVote.Acquit)} against)." +
                       (@case.Note != null ? $" [{@case.Note}]" : "");
            }
            if (@case.Status == CourtStatus.Archived) return $"#{@case.Id}: {accuser} vs {defendant} - archived ({@case.Note}).";
            var votes = @case.Lines.Where(l => l.Role == CourtRole.Juror).ToList();
            var tally = $"{votes.Count(v => v.Vote == CourtVote.Convict)} convict, {votes.Count(v => v.Vote == CourtVote.Acquit)} acquit, {votes.Count(v => v.Vote == CourtVote.Neutral)} neutral";
            var verdict = @case.Verdict == CourtVote.Convict ? "CONVICTED" : "ACQUITTED";
            return $"#{@case.Id}: {defendant} {verdict} of \"{@case.Charge}\" (accused by {accuser}; jury: {tally}). " +
                   (@case.Verdict == CourtVote.Convict ? PenaltyText(@case) : "") +
                   (@case.Note != null ? $" [{@case.Note}]" : "");
        }

        public static string PenaltyText(CourtCase @case)
        {
            switch (@case.Penalty)
            {
                case CourtPenaltyKind.Fine:
                    var to = @case.Destination == CourtDestination.Houses ? "split among the houses" : @case.Destination == CourtDestination.Victim ? $"to {VictimName(@case)} as compensation" : $"to {Name(@case.RulerId)}";
                    var houses = @case.Destination == CourtDestination.Houses ? $" ({@case.Recipients} houses)" : "";
                    return $"Fine: {@case.AmountApplied:N0} denars {to}{houses}.";
                case CourtPenaltyKind.Relation: return $"Penalty: -{@case.AmountApplied} relation with {Name(@case.RulerId)}.";
                case CourtPenaltyKind.Renown: return $"Penalty: -{@case.AmountApplied} clan renown.";
                case CourtPenaltyKind.Fief: return $"Penalty: loses {FiefName(@case)} (kingdom vote on its new lord).";
                case CourtPenaltyKind.Expel: return C.ExpelMode == CourtExpelMode.Direct ? "Penalty: expelled from the kingdom." : "Penalty: expulsion vote opened.";
                default: return "No penalty.";
            }
        }

        public static string Transcript(CourtCase @case)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Summary(@case));
            if (!string.IsNullOrEmpty(@case.Charge)) sb.AppendLine("Charge: " + @case.Charge);
            foreach (var line in Ordered(@case))
            {
                var vote = line.Vote == null ? "" : $" [{line.Vote}{(line.Strength > 0 ? " " + line.Strength : "")}]";
                sb.AppendLine($"- {Name(line.HeroId)} ({line.Role}){vote}: {line.Text}");
            }
            return sb.ToString().TrimEnd();
        }

        /// <summary>Writes the prompt that WOULD be sent for an all-AI session (nothing is sent, nothing is charged).</summary>
        public static string Preview(Hero accuser, Hero defendant, string charge)
        {
            var state = StatecraftStateBehavior.Current;
            if (state == null) return "No campaign loaded.";
            var kingdom = accuser?.Clan?.Kingdom;
            if (kingdom?.Leader == null || defendant?.Clan?.Kingdom != kingdom) return "Accuser and defendant must be in the same kingdom, with a ruler.";
            var why = CheckTrial(state, accuser, defendant, out _);
            var @case = new CourtCase
            {
                Id = 0, KingdomId = kingdom.StringId, RulerId = kingdom.Leader.StringId, AccuserId = accuser.StringId, DefendantId = defendant.StringId,
                Charge = Clean(charge, 300), Jury = DrawJury(kingdom, accuser, defendant).Select(c => c.StringId).ToList(),
            };
            var request = BuildRequest(@case, Parts(@case).Where(p => p != CourtPart.PlayerJuror).ToList());
            var path = Path.Combine(ModPaths.UserDataDirectory, "ai_preview.txt");
            Directory.CreateDirectory(ModPaths.UserDataDirectory);
            File.WriteAllText(path, "--- SYSTEM\n" + request.System + "\n\n--- USER\n" + request.User + "\n", new UTF8Encoding(false));
            return $"Preview (not sent): jury {JuryNames(@case)}; ~{AiClient.EstimateTokens(request.System + request.User)} input tokens, max {request.MaxTokens} output. " +
                   $"Written to {path}" + (why != null ? $"\nNote: a real trial would be refused now: {why}" : "");
        }

        // ── Helpers ──

        private static bool PartiesAlive(CourtCase @case) =>
            (IsPetition(@case) ? new[] { @case.RulerId, @case.AccuserId } : new[] { @case.RulerId, @case.AccuserId, @case.DefendantId })
                .Select(FindHero).All(h => h != null && h.IsAlive);

        internal static void Relation(Hero a, Hero b, int change)
        {
            if (a == null || b == null || a == b || change == 0) return;
            ChangeRelationAction.ApplyRelationChangeBetweenHeroes(a, b, change, a == Hero.MainHero || b == Hero.MainHero);
        }

        internal static void Archive(CourtCase @case, string why)
        {
            @case.Status = CourtStatus.Archived;
            @case.Awaiting = null;
            @case.Note = why;
            ModLog.Warn($"Court #{@case.Id} archived: {why}");
        }

        internal static void Trim(StatecraftState state)
        {
            var max = Math.Max(5, C.MaxStoredCases);
            while (state.Courts.Count > max)
            {
                // A granted petition stays until its money is accounted for.
                var oldest = state.Courts.FirstOrDefault(c => c.Status != CourtStatus.Pending && c.Grant != PetitionGrant.Waiting);
                if (oldest == null) break;
                state.Courts.Remove(oldest);
            }
        }

        internal static string FiefName(CourtCase @case) =>
            string.IsNullOrEmpty(@case.FiefId) ? "?" : Settlement.Find(@case.FiefId)?.Name?.ToString() ?? @case.FiefId;

        internal static string VictimName(CourtCase @case)
        {
            var clan = string.IsNullOrEmpty(@case.VictimClanId) ? null : Clan.All.FirstOrDefault(c => c.StringId == @case.VictimClanId);
            return clan?.Leader != null ? $"{clan.Leader.Name} ({clan.Name})" : Name(@case.AccuserId);
        }

        public static string JuryNames(CourtCase @case) =>
            string.Join(", ", @case.Jury.Select(id => Clan.All.FirstOrDefault(c => c.StringId == id)?.Name?.ToString() ?? id));

        /// <summary>Petitions reuse the same votes: approve/support = convict (yes), reject/oppose = acquit (no).</summary>
        public static string NormalizeVote(string v)
        {
            v = (v ?? "").Trim().ToLowerInvariant();
            if (v.StartsWith("convict") || v == "guilty" || v.StartsWith("approv") || v.StartsWith("support") || v == "grant" || v == "yes") return CourtVote.Convict;
            if (v.StartsWith("acquit") || v == "innocent" || v == "not guilty" || v.StartsWith("reject") || v.StartsWith("oppos") || v.StartsWith("den") || v == "no") return CourtVote.Acquit;
            return CourtVote.Neutral;
        }

        internal static int Int(JToken t, int fallback)
        {
            if (t == null) return fallback;
            try { return (int)Math.Round(t.Value<double>()); }
            catch (FormatException) { return fallback; }
            catch (InvalidCastException) { return fallback; }
        }

        internal static string Clean(string s, int max)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = string.Join(" ", s.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).Trim().Trim('"');
            if (s.Length == 0) return null;
            return s.Length <= max ? s : s.Substring(0, max).TrimEnd() + "...";
        }

        internal static Hero FindHero(string id) => string.IsNullOrEmpty(id) ? null : ChatAiDossier.FindHero(id);
        internal static string Name(string heroId) => FindHero(heroId)?.Name?.ToString() ?? heroId;
    }
}
