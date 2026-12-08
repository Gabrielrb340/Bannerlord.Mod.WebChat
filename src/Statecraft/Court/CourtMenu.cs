using System;
using System.Collections.Generic;
using System.Linq;
using SandBox.GauntletUI;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Core.ImageIdentifiers;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ScreenSystem;
using Statecraft.Ai;
using Statecraft.Api;
using Statecraft.Config;
using Statecraft.Engine;
using Statecraft.LordAi;
using Statecraft.Projects;
using Statecraft.State;
using C = Statecraft.Config.StatecraftConfig.Court;

namespace Statecraft.Court
{
    /// <summary>
    /// The player's way into the court without the console: kingdom screen button (or Court.ViewHotkey with nothing pending)
    /// → "Accuse a lord" / "Petition for a village" / "Read the last case". Uses the game's own inquiry popups.
    /// Every rule is checked again by CourtService / PetitionService when the case is opened.
    /// </summary>
    internal static class CourtMenu
    {
        private const string Accuse = "accuse", Petition = "petition", View = "view";
        private static readonly object NoProject = new object();

        public static void ShowHub()
        {
            var state = StatecraftStateBehavior.Current;
            if (state == null || Hero.MainHero == null) return;
            var block = GeneralBlock(state);
            var kingdom = Clan.PlayerClan?.Kingdom;
            var hasVillages = LordInvestmentPlanner.VillagesOf(Clan.PlayerClan).Any();
            var petitionBlock = block ?? (!C.PetitionEnabled ? T("{=vi_cm_no_pet}Petições desligadas nas configurações (7.2).")
                : !hasVillages ? T("{=vi_cm_no_villages}Seu clã não tem vilas.") : null);
            var hasCase = state.Courts.Any(c => c.KingdomId == kingdom?.StringId || c.PlayerRole != null);

            var elements = new List<InquiryElement>
            {
                new InquiryElement(Accuse, T("{=vi_cm_accuse}Acusar um lorde"), null, block == null,
                    block ?? $"{T("{=vi_cm_accuse_h}Leve um lorde do reino a julgamento. Custa")} {Math.Max(0, C.AccuseInfluenceCost)} {T("{=vi_ct_influence2}de influência.")}"),
                new InquiryElement(Petition, T("{=vi_cm_petition}Pedir apoio para uma vila (petição)"), null, petitionBlock == null,
                    petitionBlock ?? $"{T("{=vi_cm_petition_h}Peça às casas do reino ouro para obras numa vila sua. Custa")} {Math.Max(0, C.PetitionInfluenceCost)} {T("{=vi_ct_influence2}de influência.")}"),
                new InquiryElement(View, T("{=vi_cm_view}Ler o último caso"), null, hasCase, hasCase ? "" : T("{=vi_cm_no_case}Nenhum caso no seu reino ainda.")),
            };
            MBInformationManager.ShowMultiSelectionInquiry(new MultiSelectionInquiryData(
                $"{T("{=vi_ct_title}Corte de")} {kingdom?.Name}", block ?? T("{=vi_cm_hub}O que deseja levar à corte?"), elements, true, 1, 1,
                T("{=vi_cm_choose}Escolher"), T("{=vi_cm_cancel}Cancelar"),
                selected =>
                {
                    switch (selected.FirstOrDefault()?.Identifier as string)
                    {
                        case Accuse: ChooseDefendant(); break;
                        case Petition: ChooseVillage(); break;
                        case View: CourtUi.OpenLatestOnMap(); break;
                    }
                }, null), true);
        }

        /// <summary>Why the player cannot bring anything to the court now (null = he can).</summary>
        private static string GeneralBlock(StatecraftState state)
        {
            var kingdom = Clan.PlayerClan?.Kingdom;
            if (!StatecraftConfig.General.Enabled || !C.Enabled) return T("{=vi_cm_off}O tribunal está desligado nas configurações (7.2).");
            if (!AiClient.IsConnected) return T("{=vi_cm_noai}O tribunal precisa da IA externa conectada (grupo 7: ligada, URL e chave).");
            if (kingdom == null || kingdom.Leader == null) return T("{=vi_cm_nokingdom}Seu clã não está num reino.");
            if (Clan.PlayerClan.IsUnderMercenaryService) return T("{=vi_cm_merc}Mercenários não têm assento na corte.");
            var pending = state.Courts.FirstOrDefault(c => c.Status == CourtStatus.Pending && c.KingdomId == kingdom.StringId);
            if (pending != null) return $"{T("{=vi_cm_busy}A corte já está em sessão")} (#{pending.Id}: {CourtUi.Subject(pending)})";
            return null;
        }

        // ── Accusation ──

        private static void ChooseDefendant()
        {
            var state = StatecraftStateBehavior.Current;
            var kingdom = Clan.PlayerClan?.Kingdom;
            if (state == null || kingdom == null) return;
            var elements = kingdom.Clans
                .Where(c => c != null && c != Clan.PlayerClan && !c.IsEliminated && c.Leader != null && c.Leader.IsAlive && !c.IsUnderMercenaryService)
                .OrderBy(c => Hero.MainHero.GetRelation(c.Leader))
                .Select(c =>
                {
                    var why = CourtService.CheckTrial(state, Hero.MainHero, c.Leader, out _);
                    var title = $"{c.Leader.Name} ({c.Name}) - {T("{=vi_cm_relation}relação")} {Hero.MainHero.GetRelation(c.Leader)}";
                    return new InquiryElement(c.Leader, title, Portrait(c.Leader), why == null, why == null ? "" : Reason(why));
                }).ToList();
            if (elements.Count == 0) { Info(T("{=vi_cm_nolords}Não há outros lordes no reino.")); return; }
            MBInformationManager.ShowMultiSelectionInquiry(new MultiSelectionInquiryData(
                T("{=vi_cm_accuse}Acusar um lorde"), T("{=vi_cm_accuse_who}Quem você acusa? (o líder do clã responde pela casa)"), elements, true, 1, 1,
                T("{=vi_cm_next}Continuar"), T("{=vi_cm_cancel}Cancelar"),
                selected => { if (selected.FirstOrDefault()?.Identifier is Hero h) WriteCharge(h); }, null, "", true), true);
        }

        private static void WriteCharge(Hero defendant)
        {
            var max = Math.Max(50, C.PlayerMaxChars);
            InformationManager.ShowTextInquiry(new TextInquiryData(
                $"{T("{=vi_cm_charge_t}Acusação contra")} {defendant.Name}",
                T("{=vi_cm_charge_b}Escreva a acusação. Ela é a sua fala na corte: o réu se defende, o júri opina e o governante decide."),
                true, true, T("{=vi_cm_convene}Convocar a corte"), T("{=vi_cm_cancel}Cancelar"),
                text =>
                {
                    CourtService.StartTrial(Hero.MainHero, defendant, text, out var message);
                    Info(message);
                }, null, false, TextLength(10, max)), true);
        }

        // ── Petition ──

        private static void ChooseVillage()
        {
            var villages = LordInvestmentPlanner.VillagesOf(Clan.PlayerClan).ToList();
            if (villages.Count == 0) { Info(T("{=vi_cm_no_villages}Seu clã não tem vilas.")); return; }
            if (villages.Count == 1) { ChooseProject(villages[0]); return; }
            var state = StatecraftStateBehavior.Current;
            var elements = villages.Select(v =>
            {
                var record = state?.Find(v.Settlement.StringId);
                var raided = v.VillageState != Village.VillageStates.Normal;
                var title = $"{v.Name} - {(int)v.Hearth} {T("{=vi_cm_hearths}lares")}, {T("{=vi_cm_welfare}bem-estar")} {(int)(record?.Health ?? 100)}" +
                            (raided ? $" ({T("{=vi_cm_raided}saqueada")})" : "");
                return new InquiryElement(v, title, null);
            }).ToList();
            MBInformationManager.ShowMultiSelectionInquiry(new MultiSelectionInquiryData(
                T("{=vi_cm_petition}Pedir apoio para uma vila (petição)"), T("{=vi_cm_which_village}Para qual vila?"), elements, true, 1, 1,
                T("{=vi_cm_next}Continuar"), T("{=vi_cm_cancel}Cancelar"),
                selected => { if (selected.FirstOrDefault()?.Identifier is Village v) ChooseProject(v); }, null), true);
        }

        private static void ChooseProject(Village village)
        {
            var elements = new List<InquiryElement>
            {
                new InquiryElement(NoProject, T("{=vi_cm_noproject}Sem projeto específico (obras na vila)"), null, true,
                    T("{=vi_cm_noproject_h}A corte não sabe quanto a obra custa. Você terá de gastar o ouro em projetos nesta vila dentro do prazo.")),
            };
            foreach (var project in VillageProjectRegistry.Available)
            {
                var check = InvestmentService.Check(village, Clan.PlayerClan, project);
                var usable = check.CanInvest || check.Reason == InvestBlockReason.NotEnoughGold || check.Reason == InvestBlockReason.NotEnoughInfluence;
                if (!usable && check.Reason == InvestBlockReason.ProjectUnavailable) continue;
                elements.Add(new InquiryElement(project, $"{project.Name} - {check.Price.Gold:N0} {T("{=vi_ct_res_denars}denares")}", null, usable,
                    usable ? project.Description?.ToString() ?? "" : InvestmentService.Describe(check.Reason, project)?.ToString() ?? check.Reason.ToString()));
            }
            MBInformationManager.ShowMultiSelectionInquiry(new MultiSelectionInquiryData(
                $"{T("{=vi_cm_petition}Pedir apoio para uma vila (petição)")}: {village.Name}", T("{=vi_cm_which_project}Para qual obra?"), elements, true, 1, 1,
                T("{=vi_cm_next}Continuar"), T("{=vi_cm_cancel}Cancelar"),
                selected =>
                {
                    var id = selected.FirstOrDefault()?.Identifier;
                    ChooseAmount(village, id as IVillageProject);
                }, null), true);
        }

        private static void ChooseAmount(Village village, IVillageProject project)
        {
            var min = Math.Max(1, C.PetitionMin);
            var max = Math.Max(min, C.PetitionMax);
            var price = project == null ? 0 : ProjectEconomics.GetPrice(project).Gold;
            var suggested = Math.Max(min, Math.Min(max, price > 0 ? price : min));
            var body = (project == null ? "" : $"{project.Name}: {T("{=vi_cm_costs}a obra custa")} {price:N0}. ") +
                       $"{T("{=vi_cm_amount_b}Quanto você pede às casas do reino? Entre")} {min:N0} {T("{=vi_cm_and}e")} {max:N0}. " +
                       T("{=vi_cm_amount_warn}Pedir mais do que a obra custa é possível, mas o júri pode desconfiar e, se o ouro não for gasto na vila, alguém pode descobrir.");
            InformationManager.ShowTextInquiry(new TextInquiryData(
                T("{=vi_cm_amount_t}Valor da petição"), body, true, true, T("{=vi_cm_next}Continuar"), T("{=vi_cm_cancel}Cancelar"),
                text => WriteJustification(village, project, ParseAmount(text) ?? suggested), null, false,
                text =>
                {
                    var n = ParseAmount(text);
                    var ok = n.HasValue && n.Value >= min && n.Value <= max;
                    return new Tuple<bool, string>(ok, ok ? "" : $"{min:N0} - {max:N0}");
                }, "", suggested.ToString()), true);
        }

        private static void WriteJustification(Village village, IVillageProject project, int amount)
        {
            var max = Math.Max(50, C.PlayerMaxChars);
            InformationManager.ShowTextInquiry(new TextInquiryData(
                $"{T("{=vi_cm_petition_t}Petição")}: {amount:N0} {T("{=vi_ct_res_denars}denares")} {T("{=vi_ct_for}para")} {(project != null ? $"{project.Name} {T("{=vi_ct_in}em")} " : T("{=vi_ct_works}obras em") + " ")}{village.Name}",
                T("{=vi_cm_petition_b}Escreva o seu pedido. Ele é a sua fala na corte: o júri opina e o governante decide. Se aprovado, cada casa paga uma parte e o ouro vai para você."),
                true, true, T("{=vi_cm_convene}Convocar a corte"), T("{=vi_cm_cancel}Cancelar"),
                text =>
                {
                    PetitionService.StartPetition(Hero.MainHero, village, project, amount, text, out var message);
                    Info(message);
                }, null, false, TextLength(10, max)), true);
        }

        // ── Helpers ──

        private static Func<string, Tuple<bool, string>> TextLength(int min, int max) => text =>
        {
            var n = (text ?? "").Trim().Length;
            return new Tuple<bool, string>(n >= min && n <= max, $"{n}/{max}");
        };

        private static int? ParseAmount(string text)
        {
            var digits = new string((text ?? "").Where(char.IsDigit).ToArray());
            return digits.Length > 0 && digits.Length <= 9 && int.TryParse(digits, out var n) ? n : (int?)null;
        }

        private static ImageIdentifier Portrait(Hero hero) =>
            hero?.CharacterObject == null ? null : new CharacterImageIdentifier(CharacterCode.CreateFrom(hero.CharacterObject));

        /// <summary>The services answer in English (console); the most common reasons are shown in Portuguese.</summary>
        private static string Reason(string why)
        {
            if (why.StartsWith("the ruler cannot be tried")) return T("{=vi_cm_r_ruler}O governante não pode ser julgado pela própria corte.");
            if (why.Contains("was tried recently")) return T("{=vi_cm_r_immune}Foi julgado há pouco tempo (imunidade).");
            if (why.Contains("influence to accuse")) return $"{T("{=vi_cm_r_influence}Influência insuficiente para acusar")} ({Math.Max(0, C.AccuseInfluenceCost)}).";
            if (why.Contains("already in session")) return T("{=vi_cm_busy}A corte já está em sessão");
            return why;
        }

        private static void Info(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            InformationManager.DisplayMessage(new InformationMessage("[Corte] " + message, Colors.Yellow));
        }

        private static string T(string idAndText) => new TextObject(idAndText).ToString();
    }
}
