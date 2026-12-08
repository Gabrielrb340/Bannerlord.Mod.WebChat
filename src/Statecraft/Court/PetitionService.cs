using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Library;
using Statecraft.Ai;
using Statecraft.Api;
using Statecraft.Config;
using Statecraft.Engine;
using Statecraft.Infrastructure;
using Statecraft.LordAi;
using Statecraft.Projects;
using Statecraft.State;
using C = Statecraft.Config.StatecraftConfig.Court;

namespace Statecraft.Court
{
    /// <summary>
    /// Petitions: a lord (or the player) asks the court for gold for a village or a project. The session is the same as a
    /// trial (opening â†’ petition â†’ jury â†’ player juror â†’ ruler), without a defendant; "convict" means approve.
    /// If granted, every house of the kingdom (not the petitioner's) pays an equal share, capped by what it can spare
    /// (Treasury: the unpaid rest passes to houses with room); inside each house the richest lords pay the most. The gold
    /// goes to the petitioner clan's leader, who must spend it on works in the village before Court.PetitionSpendDays.
    /// Asking more than needed is possible (the "esquema"): at the deadline, if less than (1 - EmbezzleTolerance) of the
    /// gold went into the village, someone may notice (EmbezzleDetectChance) and the house that paid the most sues.
    /// </summary>
    public static class PetitionService
    {
        public const string PromptSystem = "court_petition.system.txt";
        public const string PromptUser = "court_petition.user.txt";
        public const string PromptSchema = "court_petition.schema.json";

        /// <summary>Detected embezzlement, waiting for the kingdom's court to be free to open the trial.</summary>
        private const string Detected = "detected";

        private static readonly Random Rng = new Random();

        public sealed class Candidate
        {
            public Hero Petitioner;
            public Village Village;
            public IVillageProject Project;
            public int Amount;
            public float Score;
            public List<string> Grievances = new List<string>();
        }

        // â”€â”€ Opening â”€â”€

        /// <summary>Null if the petition may be opened.</summary>
        public static string CheckPetition(StatecraftState state, Hero petitioner, Village village, IVillageProject project, int amount, out Kingdom kingdom)
        {
            kingdom = petitioner?.Clan?.Kingdom;
            if (!StatecraftConfig.IsLoaded || !StatecraftConfig.General.Enabled || !C.Enabled) return "the court is disabled in the settings (7.2).";
            if (!C.PetitionEnabled) return "petitions are disabled (Court.PetitionEnabled).";
            if (!AiClient.IsConnected) return "the court needs the external AI connected (group 7: enabled, URL and key).";
            if (petitioner == null || !petitioner.IsAlive || petitioner.Clan == null) return "petitioner not found.";
            var clan = petitioner.Clan;
            if (kingdom == null || kingdom.Leader == null) return "the petitioner must be in a kingdom with a ruler.";
            if (clan.IsUnderMercenaryService) return "mercenaries have no seat in the court.";
            if (village == null) return "choose a village.";
            if (village.Settlement?.OwnerClan != clan) return $"{village.Name} does not belong to {clan.Name}.";
            var kingdomId = kingdom.StringId;
            if (state.Courts.Any(c => c.Status == CourtStatus.Pending && c.KingdomId == kingdomId)) return "this kingdom's court is already in session.";
            if (state.Courts.Any(c => c.PetitionerClanId == clan.StringId && (c.Grant == PetitionGrant.Waiting || c.Grant == Detected)))
                return $"{clan.Name} has not yet accounted for the gold of its last petition.";
            if (state.PetitionCooldownUntil.TryGetValue(clan.StringId, out var until) && until > GameAccess.Today)
                return $"{clan.Name} petitioned recently (wait {Math.Ceiling(until - GameAccess.Today)} more days).";
            if (amount < Math.Max(1, C.PetitionMin) || amount > Math.Max(C.PetitionMin, C.PetitionMax))
                return $"the amount must be between {C.PetitionMin:N0} and {C.PetitionMax:N0}.";
            var cost = Math.Max(0, C.PetitionInfluenceCost);
            if (clan.Influence < cost) return $"{clan.Name} needs {cost} influence to petition (has {clan.Influence:0}).";
            if (project != null)
            {
                var check = InvestmentService.Check(village, clan, project);
                if (!check.CanInvest && check.Reason != InvestBlockReason.NotEnoughGold && check.Reason != InvestBlockReason.NotEnoughInfluence)
                    return $"{project.Name} cannot be built in {village.Name}: {InvestmentService.Describe(check.Reason, project)}";
            }
            if (!CourtService.DrawJury(kingdom, petitioner, null).Any()) return "no house is available for the jury.";
            return null;
        }

        /// <param name="project">Null = works in general in the village.</param>
        /// <param name="text">The player's speech (required for him); for AI lords the AI writes it.</param>
        public static CourtCase StartPetition(Hero petitioner, Village village, IVillageProject project, int amount, string text, out string message,
                                              bool auto = false, List<string> grievances = null)
        {
            message = null;
            var state = StatecraftStateBehavior.Current;
            if (state == null) { message = "No campaign loaded."; return null; }
            var why = CheckPetition(state, petitioner, village, project, amount, out var kingdom);
            if (why == null && petitioner == Hero.MainHero && string.IsNullOrWhiteSpace(text)) why = "write your petition (it is your speech in the court).";
            if (why != null) { message = "Cannot open the petition: " + why; return null; }
            if (!AiClient.TryReserve((int)Math.Floor(GameAccess.Today), out var aiWhy)) { message = "Cannot open the petition now: " + aiWhy; return null; }

            var clan = petitioner.Clan;
            var cost = Math.Max(0, C.PetitionInfluenceCost);
            if (cost > 0) ChangeClanInfluenceAction.Apply(clan, -cost);
            var cooldown = TimeScale.Days(Math.Max(0, C.PetitionCooldownDays));
            if (cooldown > 0) state.PetitionCooldownUntil[clan.StringId] = GameAccess.Today + cooldown;

            var @case = new CourtCase
            {
                Id = state.NextCourtId++,
                Kind = CourtKind.Petition,
                Status = CourtStatus.Pending,
                Day = GameAccess.Today,
                KingdomId = kingdom.StringId,
                RulerId = kingdom.Leader.StringId,
                AccuserId = petitioner.StringId,
                PetitionerClanId = clan.StringId,
                VillageId = village.Settlement.StringId,
                ProjectId = project?.Id,
                ProjectCost = project == null ? 0 : ProjectEconomics.GetPrice(project).Gold,
                AmountAsked = amount,
                Charge = CourtService.Clean(text, 300),
                Jury = CourtService.DrawJury(kingdom, petitioner, null).Select(c => c.StringId).ToList(),
                InfluencePaid = cost,
                Auto = auto,
                Grievances = grievances ?? new List<string>(),
            };
            @case.PlayerRole = CourtService.PlayerSeat(@case);
            if (petitioner == Hero.MainHero)
            {
                @case.Lines.Add(new CourtLine { HeroId = petitioner.StringId, Role = CourtRole.Accuser, Part = CourtPart.Accusation, Text = CourtService.Clean(text, Math.Max(50, C.PlayerMaxChars)) });
                @case.Done.Add(CourtPart.Accusation);
            }
            state.Courts.Add(@case);
            CourtService.Trim(state);

            ModLog.Info($"Court #{@case.Id}: {petitioner.Name} petitions {amount:N0} for {Target(@case)} in {kingdom.Name}{(auto ? " (AI)" : "")}" +
                        (project != null ? $" (real cost {@case.ProjectCost:N0})" : "") + $"; jury {string.Join(", ", @case.Jury)}" +
                        (@case.PlayerRole != null ? $"; player seat: {@case.PlayerRole}" : "") + ".");
            CourtService.Advance(@case, reserved: true);
            if (@case.PlayerRole != null) CourtUi.Invite(@case);
            message = $"Court #{@case.Id} convened in {kingdom.Name}: {petitioner.Name} asks {amount:N0} denars for {Target(@case)}" +
                      (cost > 0 ? $" ({cost} influence paid)" : "") + $". Jury: {CourtService.JuryNames(@case)}." +
                      (@case.PlayerRole != null ? $" You take part as {@case.PlayerRole}." : " The court deliberates (AI)...");
            return @case;
        }

        /// <summary>"Moinho in Ilvia" / "works in Ilvia".</summary>
        public static string Target(CourtCase @case)
        {
            var village = GameAccess.FindVillage(@case.VillageId)?.Name?.ToString() ?? @case.VillageId;
            var project = string.IsNullOrEmpty(@case.ProjectId) ? null : VillageProjectRegistry.Get(@case.ProjectId)?.Name?.ToString() ?? @case.ProjectId;
            return project == null ? $"works in {village}" : $"{project} in {village}";
        }

        // â”€â”€ Granting â”€â”€

        /// <summary>Approved: collects from the houses and pays the petitioner's clan leader (called by CourtService.FinishInternal).</summary>
        internal static void Grant(CourtCase @case, RulerDecision decision, Hero petitioner, List<string> notes)
        {
            var clan = Clan.All.FirstOrDefault(c => c.StringId == @case.PetitionerClanId) ?? petitioner.Clan;
            var kingdom = Kingdom.All.FirstOrDefault(k => k.StringId == @case.KingdomId);
            var recipient = clan?.Leader ?? petitioner;
            var granted = decision.Amount > 0 ? Math.Min(decision.Amount, @case.AmountAsked) : @case.AmountAsked;
            granted = Math.Max(0, Math.Min(granted, Math.Max(C.PetitionMin, C.PetitionMax)));
            if (granted < @case.AmountAsked) notes.Add($"the ruler granted {granted:N0} of the {@case.AmountAsked:N0} asked");

            var houses = CourtService.KingdomHouses(kingdom, clan).Where(c => C.PetitionPlayerPays || c != Clan.PlayerClan).ToList();
            var plan = Treasury.PlanHouses(houses, granted);
            var payers = plan.SelectMany(p => Treasury.PlanClan(p.clan, p.amount)).ToList();
            var moved = Treasury.Move(payers, new List<(Hero hero, int amount)> { (recipient, payers.Sum(p => p.amount)) });
            @case.AmountApplied = moved;
            @case.Recipients = plan.Count;
            @case.PlayerContribution = plan.Where(p => p.clan == Clan.PlayerClan).Sum(p => p.amount);
            @case.TopPayerClanId = plan.Where(p => p.clan != Clan.PlayerClan).OrderByDescending(p => p.amount).Select(p => p.clan.StringId).FirstOrDefault();
            if (moved < granted) notes.Add($"only {moved:N0} could be collected (the lords' reserve is protected)");
            ModLog.Info($"Court #{@case.Id}: petition granted, {moved:N0} from {plan.Count} houses to {recipient.Name}: " +
                        string.Join(", ", plan.Select(p => $"{p.clan.Name} {p.amount:N0}")));

            if (@case.PlayerContribution > 0)
                InformationManager.DisplayMessage(new InformationMessage(
                    $"[Corte] Sua casa contribuiu com {@case.PlayerContribution:N0} denares para a petiÃ§Ã£o de {petitioner.Name} ({Target(@case)}).", Colors.Yellow));
            if (moved <= 0) return;

            @case.Grant = PetitionGrant.Waiting;
            @case.GrantDeadline = GameAccess.Today + Math.Max(1, TimeScale.Days(Math.Max(1, C.PetitionSpendDays)));
            if (clan == Clan.PlayerClan)
                InformationManager.DisplayMessage(new InformationMessage(
                    $"[Corte] VocÃª recebeu {moved:N0} denares. Gaste ao menos {MinimumSpend(@case):N0} em obras em {VillageName(@case)} em atÃ© {Math.Ceiling(@case.GrantDeadline - GameAccess.Today)} dias.", Colors.Yellow));
            else
                TrySpend(@case, clan);
        }

        private static int MinimumSpend(CourtCase @case) =>
            (int)Math.Ceiling(@case.AmountApplied * (1f - Math.Max(0f, Math.Min(1f, C.EmbezzleTolerance))));

        private static string VillageName(CourtCase @case) => GameAccess.FindVillage(@case.VillageId)?.Name?.ToString() ?? @case.VillageId;

        /// <summary>AI petitioner: start the asked project (or the best one for that village). Asked too much? He keeps the rest.</summary>
        private static void TrySpend(CourtCase @case, Clan clan)
        {
            var village = GameAccess.FindVillage(@case.VillageId);
            if (village == null || clan?.Leader == null) return;
            var project = string.IsNullOrEmpty(@case.ProjectId) ? null : VillageProjectRegistry.Get(@case.ProjectId);
            if (project == null)
                project = LordInvestmentPlanner.Rank(clan).FirstOrDefault(c => c.Village == village && c.Score > 0)?.Project;
            if (project == null) return;
            if (InvestmentService.TryInvest(village, clan, project, out var check) != null)
                ModLog.Info($"Court #{@case.Id}: {clan.Name} started {project.Id} in {village.Name} with the court's gold.");
            else
                ModLog.Debug($"Court #{@case.Id}: {clan.Name} could not start {project.Id} yet ({check.Reason}).");
        }

        /// <summary>Daily: tracks how the granted gold was spent; at the deadline, embezzlement may be found.</summary>
        public static void DailyGrants()
        {
            var state = StatecraftStateBehavior.Current;
            if (state == null) return;
            foreach (var @case in state.Courts.Where(c => c.Grant == PetitionGrant.Waiting || c.Grant == Detected).ToList())
            {
                var clan = Clan.All.FirstOrDefault(c => c.StringId == @case.PetitionerClanId);
                if (clan == null || clan.IsEliminated) { @case.Grant = PetitionGrant.Unnoticed; continue; }
                if (@case.Grant == Detected) { OpenEmbezzlementTrial(state, @case, clan); continue; }

                @case.GrantSpent = Spent(state, @case);
                if (@case.GrantSpent >= MinimumSpend(@case))
                {
                    @case.Grant = PetitionGrant.Spent;
                    ModLog.Info($"Court #{@case.Id}: {clan.Name} spent {@case.GrantSpent:N0} of the {@case.AmountApplied:N0} granted in {VillageName(@case)}.");
                    if (clan == Clan.PlayerClan)
                        InformationManager.DisplayMessage(new InformationMessage($"[Corte] O ouro da petiÃ§Ã£o foi aplicado em {VillageName(@case)}. PrestaÃ§Ã£o de contas aceita.", Colors.Green));
                    continue;
                }
                if (GameAccess.Today < @case.GrantDeadline)
                {
                    if (clan != Clan.PlayerClan) TrySpend(@case, clan);
                    continue;
                }

                var chance = Math.Max(0f, Math.Min(1f, C.EmbezzleDetectChance));
                var detected = Rng.NextDouble() < chance;
                ModLog.Info($"Court #{@case.Id}: deadline passed; {clan.Name} spent {@case.GrantSpent:N0} of {@case.AmountApplied:N0} in {VillageName(@case)}: " +
                            (detected ? "embezzlement DETECTED." : "nobody noticed."));
                if (!detected) { @case.Grant = PetitionGrant.Unnoticed; continue; }
                @case.Grant = Detected;
                OpenEmbezzlementTrial(state, @case, clan);
            }
        }

        private static int Spent(StatecraftState state, CourtCase @case)
        {
            var record = state.Find(@case.VillageId);
            if (record == null) return 0;
            return record.Active.Concat(record.Completed)
                .Where(p => p.InvestorClanId == @case.PetitionerClanId && p.StartDay >= @case.Day)
                .Sum(p => p.PaidGold);
        }

        private static void OpenEmbezzlementTrial(StatecraftState state, CourtCase @case, Clan clan)
        {
            var kingdom = clan.Kingdom;
            var defendant = clan.Leader;
            var accuser = Clan.All.FirstOrDefault(c => c.StringId == @case.TopPayerClanId && c.Kingdom == kingdom && c.Leader != null && c.Leader.IsAlive)?.Leader
                          ?? CourtService.KingdomHouses(kingdom, clan).Where(c => c != Clan.PlayerClan && c != kingdom?.Leader?.Clan)
                                 .OrderByDescending(c => ClanProfiles.Get(c)?.Honor ?? 0).Select(c => c.Leader).FirstOrDefault();
            if (kingdom == null || defendant == null || accuser == null) { Drop(@case, "no one left to bring the case"); return; }
            if (state.Courts.Any(c => c.Status == CourtStatus.Pending && c.KingdomId == kingdom.StringId)) return; // tomorrow

            var charge = $"Embezzlement: received {@case.AmountApplied:N0} denars from the court for {Target(@case)} and spent only {@case.GrantSpent:N0} there.";
            var grievances = new List<string>
            {
                $"{clan.Name} asked the court for {@case.AmountAsked:N0} denars for {Target(@case)}" + (@case.ProjectCost > 0 ? $" (the work costs about {@case.ProjectCost:N0})" : ""),
                $"the houses paid {@case.AmountApplied:N0}; by the deadline only {@case.GrantSpent:N0} went into {VillageName(@case)}",
            };
            var trial = CourtService.StartTrial(accuser, defendant, charge, out var message, auto: true, grievances: grievances, free: true);
            if (trial == null)
            {
                if (message != null && message.Contains("Cannot open the trial now")) return; // AI budget: tomorrow
                Drop(@case, message);
                return;
            }
            trial.FromPetition = @case.Id;
            @case.Grant = PetitionGrant.Embezzled;
            ModLog.Info($"Court #{@case.Id}: embezzlement trial #{trial.Id} opened by {accuser.Name}.");
        }

        private static void Drop(CourtCase @case, string why)
        {
            @case.Grant = PetitionGrant.Unnoticed;
            ModLog.Info($"Court #{@case.Id}: embezzlement detected but no trial ({why}).");
        }

        // â”€â”€ AI petitioners (scheduler) â”€â”€

        /// <summary>The best petition an AI lord of the kingdom would bring now: a work he wants but cannot pay. Null if none.</summary>
        public static Candidate BestAiPetition(StatecraftState state, Kingdom kingdom)
        {
            if (!C.PetitionEnabled || !C.AutoPetitions) return null;
            var cost = Math.Max(0, C.PetitionInfluenceCost);
            Candidate best = null;
            foreach (var clan in kingdom.Clans.Where(c => c != null && c != Clan.PlayerClan && !c.IsEliminated && !c.IsUnderMercenaryService && c.Leader != null && c.Leader.IsAlive && c.Influence >= cost))
            {
                if (state.PetitionCooldownUntil.TryGetValue(clan.StringId, out var until) && until > GameAccess.Today) continue;
                if (state.Courts.Any(c => c.PetitionerClanId == clan.StringId && (c.Grant == PetitionGrant.Waiting || c.Grant == Detected))) continue;
                var option = LordInvestmentPlanner.Rank(clan, includeBlocked: true)
                    .FirstOrDefault(o => o.Block == InvestBlockReason.NotEnoughGold && o.Score > 0 && o.Price.Gold > 0);
                if (option == null) continue;

                var need = option.Price.Gold;
                var amount = need;
                var profile = ClanProfiles.Get(clan);
                var schemer = profile != null && (profile.Greed >= 1 || profile.Honor <= -1);
                if (schemer) amount = (int)(need * (1 + Rng.NextDouble() * Math.Max(0f, C.PetitionGreedMarkup)));
                amount = (int)(Math.Ceiling(amount / 500.0) * 500);
                amount = Math.Max(C.PetitionMin, amount);
                if (amount > C.PetitionMax) continue;

                var c = new Candidate { Petitioner = clan.Leader, Village = option.Village, Project = option.Project, Amount = amount, Score = option.Score };
                c.Grievances.Add($"{clan.Name} wants to build {option.Project.Name} in {option.Village.Name} (cost {need:N0}) but its leader has only {clan.Leader.Gold:N0}");
                if (schemer && amount > need) c.Grievances.Add($"{clan.Leader.Name} asks {amount:N0}, more than the work costs: the rest would stay in his purse");
                if (best == null || c.Score > best.Score) best = c;
            }
            return best;
        }

        // â”€â”€ Prompt â”€â”€

        internal static AiRequest BuildRequest(CourtCase @case, List<string> parts)
        {
            var values = new Dictionary<string, string>
            {
                ["LANGUAGE"] = C.Language,
                ["CASE"] = CaseInput(@case, parts).ToString(Formatting.Indented),
                ["PARTS"] = string.Join(", ", parts.Select(p => "\"" + (p == CourtPart.Accusation ? "petition" : p) + "\"")),
                ["SCHEMA"] = PromptLibrary.Get(PromptSchema) ?? "",
                ["SPEECH_MAX_WORDS"] = C.SpeechMaxWords.ToString(),
                ["JURY_SIZE"] = @case.Jury.Count.ToString(),
                ["MAX_GRANT"] = Math.Min(@case.AmountAsked, C.PetitionMax).ToString(),
                ["MAX_RELATION_EFFECT"] = Math.Max(0, C.SpeechRelationMax).ToString(),
            };
            return new AiRequest
            {
                Tag = "court_petition",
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
            var ruler = CourtService.FindHero(@case.RulerId);
            var petitioner = CourtService.FindHero(@case.AccuserId);
            var kingdom = Kingdom.All.FirstOrDefault(k => k.StringId == @case.KingdomId);
            var village = GameAccess.FindVillage(@case.VillageId);
            var project = string.IsNullOrEmpty(@case.ProjectId) ? null : VillageProjectRegistry.Get(@case.ProjectId);
            var record = StatecraftStateBehavior.Current?.Find(@case.VillageId);
            var petitionerClan = Clan.All.FirstOrDefault(c => c.StringId == @case.PetitionerClanId);

            // Each juror sees roughly what his house would pay (equal shares, capped).
            var houses = CourtService.KingdomHouses(kingdom, petitionerClan).Where(c => C.PetitionPlayerPays || c != Clan.PlayerClan).ToList();
            var shares = Treasury.PlanHouses(houses, @case.AmountAsked).ToDictionary(x => x.clan, x => x.amount);

            var jury = new JArray(@case.Jury.Select(id => Clan.All.FirstOrDefault(c => c.StringId == id)).Where(c => c?.Leader != null).Select(c =>
            {
                var o = CourtService.PersonJson(bios, c.Leader, false, false);
                o.AddFirst(new JProperty("clan_id", c.StringId));
                o["relation_to_petitioner"] = petitioner != null ? c.Leader.GetRelation(petitioner) : 0;
                o["relation_to_ruler"] = ruler != null ? c.Leader.GetRelation(ruler) : 0;
                o["house_would_pay"] = shares.TryGetValue(c, out var share) ? share : 0;
                o["house_gold"] = c.Leader.Gold;
                if (c == Clan.PlayerClan) o["speaks_himself"] = true;
                return o;
            }));

            var rulerJson = CourtService.PersonJson(bios, ruler, false, false);
            rulerJson["relation_to_petitioner"] = ruler.GetRelation(petitioner);
            rulerJson["ruler_can_overrule"] = ruler.Clan != null && ruler.Clan.Influence >= Math.Max(0, C.OverruleInfluenceCost);
            var petitionerJson = CourtService.PersonJson(bios, petitioner, true, true);
            petitionerJson["relation_to_ruler"] = petitioner.GetRelation(ruler);

            var request = new JObject
            {
                ["amount_requested"] = @case.AmountAsked,
                ["village"] = village?.Name?.ToString(),
                ["village_hearths"] = village == null ? 0 : (int)village.Hearth,
                ["village_raided"] = village != null && village.VillageState != Village.VillageStates.Normal,
                ["village_welfare"] = record == null ? 100 : (int)record.Health,
                ["purpose"] = project == null ? "works in the village (no specific project)" : project.Name?.ToString(),
            };
            if (project != null)
            {
                var description = project.Description?.ToString();
                if (!string.IsNullOrWhiteSpace(description)) request["purpose_description"] = description;
                request["known_cost_of_the_work"] = @case.ProjectCost;
            }
            if (!string.IsNullOrEmpty(@case.Charge)) request["petitioner_summary"] = @case.Charge;

            var input = new JObject
            {
                ["kingdom"] = kingdom?.Name?.ToString(),
                ["request"] = request,
                ["houses_that_would_pay"] = shares.Count,
                ["ruler"] = rulerJson,
                ["petitioner"] = petitionerJson,
                ["jury"] = jury,
            };
            if (@case.Grievances.Count > 0) input["known_facts"] = new JArray(@case.Grievances);
            if (@case.Lines.Count > 0) input["transcript_so_far"] = CourtService.TranscriptJson(@case);
            if (parts.Contains(CourtPart.Ruler))
            {
                var (yes, no) = CourtService.Tally(@case);
                input["jury_result"] = new JObject { ["approve_points"] = yes, ["reject_points"] = no, ["verdict"] = yes > no ? "approve" : "reject" };
            }
            return input;
        }
    }
}
