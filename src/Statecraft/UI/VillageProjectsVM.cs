using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using Statecraft.Api;
using Statecraft.Config;
using Statecraft.Engine;
using Statecraft.Infrastructure;
using Statecraft.LordAi;
using Statecraft.Projects;
using Statecraft.State;

namespace Statecraft.UI
{
    /// <summary>
    /// Root ViewModel of the "Projetos da vila" screen (prefab StatecraftProjects.xml).
    /// Gauntlet binds by property name: every [DataSourceProperty] here appears as @Name in the prefab,
    /// and Execute* methods are the Command.Click targets.
    /// </summary>
    public sealed class VillageProjectsVM : ViewModel
    {
        private readonly Village _village;
        private readonly Action _onClose;

        private string _titleText;
        private string _infoText;
        private string _activeText;
        private string _footerText;
        private MBBindingList<ProjectRowVM> _projects = new MBBindingList<ProjectRowVM>();

        public VillageProjectsVM(Village village, Action onClose)
        {
            _village = village;
            _onClose = onClose;
            Refresh();
        }

        // ── Column visibility (MCM Ui.Show*); also copied into each row, since an ItemTemplate binds to the row VM. ──
        [DataSourceProperty] public bool ShowCost => StatecraftConfig.Ui.ShowCost;
        [DataSourceProperty] public bool ShowGain => StatecraftConfig.Ui.ShowGain;
        [DataSourceProperty] public bool ShowPositive => StatecraftConfig.Ui.ShowPositive;
        [DataSourceProperty] public bool ShowNegative => StatecraftConfig.Ui.ShowNegative;
        [DataSourceProperty] public bool ShowAiRule => StatecraftConfig.Ui.ShowAiRule;

        // ── Fixed labels (localizable). ──
        [DataSourceProperty] public string ProjectHeader => new TextObject("{=vi_ui_col_project}Projeto").ToString();
        [DataSourceProperty] public string CostHeader => new TextObject("{=vi_ui_col_cost}Custo").ToString();
        [DataSourceProperty] public string GainHeader => new TextObject("{=vi_ui_col_gain}Ganho").ToString();
        [DataSourceProperty] public string PositiveHeader => new TextObject("{=vi_ui_col_pos}Bônus positivos").ToString();
        [DataSourceProperty] public string NegativeHeader => new TextObject("{=vi_ui_col_neg}Bônus negativos").ToString();
        [DataSourceProperty] public string AiHeader => new TextObject("{=vi_ui_col_ai}Regra de IA").ToString();
        [DataSourceProperty] public string CloseText => new TextObject("{=vi_ui_close}Fechar").ToString();

        [DataSourceProperty]
        public string TitleText
        {
            get => _titleText;
            set { if (value != _titleText) { _titleText = value; OnPropertyChangedWithValue(value); } }
        }

        [DataSourceProperty]
        public string InfoText
        {
            get => _infoText;
            set { if (value != _infoText) { _infoText = value; OnPropertyChangedWithValue(value); } }
        }

        /// <summary>Projects already running in this village (one line each).</summary>
        [DataSourceProperty]
        public string ActiveText
        {
            get => _activeText;
            set { if (value != _activeText) { _activeText = value; OnPropertyChangedWithValue(value); } }
        }

        [DataSourceProperty]
        public string FooterText
        {
            get => _footerText;
            set { if (value != _footerText) { _footerText = value; OnPropertyChangedWithValue(value); } }
        }

        [DataSourceProperty]
        public MBBindingList<ProjectRowVM> Projects
        {
            get => _projects;
            set { if (value != _projects) { _projects = value; OnPropertyChangedWithValue(value); } }
        }

        public void ExecuteClose() => _onClose?.Invoke();

        /// <summary>"   Bem-estar: 72/100 (+11% produção)" plus the weakest factor, or "" when welfare is off.</summary>
        private string WelfareLine()
        {
            if (!Welfare.Enabled) return "";
            var w = Welfare.Get(_village);
            var factors = new[]
            {
                (w.Health, new TextObject("{=vi_w_health}saúde")), (w.Security, new TextObject("{=vi_w_security}segurança")),
                (w.Food, new TextObject("{=vi_w_food}comida")), (w.Infrastructure, new TextObject("{=vi_w_infra}infraestrutura")),
                (w.Trauma, new TextObject("{=vi_w_trauma}traumas recentes")),
            };
            var weakest = factors.OrderBy(f => f.Item1).First();
            var production = Integration.WelfarePatchLoader.ProductionActive ? Welfare.ProductionFactor(_village) : 0f;
            return new TextObject("{=vi_ui_welfare}\nBem-estar: {INDEX}/100 ({PROD} produção, {GROWTH} crescimento)   ponto fraco: {WEAK} ({WEAKV})")
                .SetTextVariable("INDEX", w.Index.ToString("0", CultureInfo.CurrentCulture))
                .SetTextVariable("PROD", production.ToString("+0%;-0%;0%", CultureInfo.CurrentCulture))
                .SetTextVariable("GROWTH", Welfare.HearthFactor(w).ToString("+0%;-0%;0%", CultureInfo.CurrentCulture))
                .SetTextVariable("WEAK", weakest.Item2)
                .SetTextVariable("WEAKV", weakest.Item1.ToString("0", CultureInfo.CurrentCulture))
                .ToString();
        }

        /// <summary>Rebuilds everything (after an investment, or when reopening).</summary>
        public void Refresh()
        {
            var clan = Clan.PlayerClan;
            var hero = Hero.MainHero;
            var state = StatecraftStateBehavior.Current;
            var record = state?.Find(_village.Settlement.StringId);

            TitleText = new TextObject("{=vi_ui_title}Projetos da vila - {VILLAGE}").SetTextVariable("VILLAGE", _village.Name).ToString();
            InfoText = new TextObject("{=vi_ui_info}Dono: {OWNER}   Hearth: {HEARTH}   Saúde: {HEALTH}/100   Seu ouro: {GOLD}   Influência: {INF}{WELFARE}")
                .SetTextVariable("WELFARE", WelfareLine())
                .SetTextVariable("OWNER", _village.Settlement.OwnerClan?.Name ?? TextObject.GetEmpty())
                .SetTextVariable("HEARTH", _village.Hearth.ToString("0", CultureInfo.CurrentCulture))
                .SetTextVariable("HEALTH", (record?.Health ?? 100f).ToString("0", CultureInfo.CurrentCulture))
                .SetTextVariable("GOLD", (hero?.Gold ?? 0).ToString("N0", CultureInfo.CurrentCulture))
                .SetTextVariable("INF", (clan?.Influence ?? 0f).ToString("0", CultureInfo.CurrentCulture))
                .ToString();
            ActiveText = DescribeActive(record);

            var rows = new MBBindingList<ProjectRowVM>();
            foreach (var project in SortedProjects())
                rows.Add(new ProjectRowVM(this, _village, clan, project));
            Projects = rows;

            var max = StatecraftConfig.Projects.MaxActivePerVillage;
            var active = record?.Active.Count(p => p.Status != ProjectStatus.Orphaned) ?? 0;
            FooterText = new TextObject("{=vi_ui_footer}Projetos ativos nesta vila: {N}/{MAX}. Valores já incluem os multiplicadores do MCM.")
                .SetTextVariable("N", active).SetTextVariable("MAX", max).ToString();
        }

        private IEnumerable<IVillageProject> SortedProjects()
        {
            var list = VillageProjectRegistry.Available.ToList();
            IOrderedEnumerable<IVillageProject> ordered;
            switch (StatecraftConfig.Ui.SortBy)
            {
                case ProjectListSort.Cost:
                    ordered = list.OrderBy(p => ProjectEconomics.GetPrice(p).Gold + ProjectEconomics.GetPrice(p).Influence * 1000f / Math.Max(0.1f, StatecraftConfig.General.InfluencePerThousandGold));
                    break;
                case ProjectListSort.Gain:
                    ordered = list.OrderBy(p => p.Gain.Kind).ThenBy(p => ProjectEconomics.GetGainAmount(p));
                    break;
                default:
                    ordered = list.OrderBy(p => p.Name.ToString(), StringComparer.CurrentCultureIgnoreCase);
                    break;
            }
            IEnumerable<IVillageProject> result = ordered;
            if (StatecraftConfig.Ui.SortDescending) result = result.Reverse();
            return result.Take(Math.Max(1, StatecraftConfig.Ui.MaxRows));
        }

        private string DescribeActive(VillageRecord record)
        {
            if (record == null || record.Active.Count == 0)
                return new TextObject("{=vi_ui_noactive}Nenhum projeto em andamento nesta vila.").ToString();

            var today = GameAccess.Today;
            var lines = new List<string>();
            foreach (var i in record.Active)
            {
                var project = VillageProjectRegistry.Get(i.ProjectId);
                var name = project?.Name?.ToString() ?? i.ProjectId;
                var investor = GameAccess.FindClan(i.InvestorClanId)?.Name?.ToString() ?? "?";
                string status;
                switch (i.Status)
                {
                    case ProjectStatus.Building:
                        status = new TextObject("{=vi_ui_st_building}em obra, faltam {D} dias")
                            .SetTextVariable("D", Math.Max(0, i.CompleteDay - today).ToString("0", CultureInfo.CurrentCulture)).ToString();
                        break;
                    case ProjectStatus.Operating:
                        status = ActiveEffects.IsSuspended(i)
                            ? new TextObject("{=vi_ui_st_suspended}SUSPENSO (manutenção não paga)").ToString()
                            : project?.Gain.Kind == EffectKind.GoldPerWeek && today < i.GainStartDay
                                ? new TextObject("{=vi_ui_st_waiting}funcionando, renda em {D} dias")
                                    .SetTextVariable("D", (i.GainStartDay - today).ToString("0", CultureInfo.CurrentCulture)).ToString()
                                : new TextObject("{=vi_ui_st_operating}funcionando").ToString();
                        if (i.TotalReturnedGold > 0)
                            status += new TextObject("{=vi_ui_st_returned} - rendeu {G} ouro").SetTextVariable("G", i.TotalReturnedGold.ToString("N0", CultureInfo.CurrentCulture)).ToString();
                        break;
                    case ProjectStatus.Orphaned:
                        status = new TextObject("{=vi_ui_st_orphan}congelado (mod de origem ausente)").ToString();
                        break;
                    default:
                        status = i.Status.ToString();
                        break;
                }
                lines.Add($"{name} ({investor}): {status}");
            }
            return string.Join("\n", lines);
        }

        public override void OnFinalize()
        {
            base.OnFinalize();
            foreach (var row in _projects) row.OnFinalize();
        }

        internal void AfterInvest() => Refresh();
    }

    /// <summary>One project in the list: the 5 fields (cost, gain, positive, negative, AI rule) + invest button.</summary>
    public sealed class ProjectRowVM : ViewModel
    {
        private readonly VillageProjectsVM _parent;
        private readonly Village _village;
        private readonly Clan _clan;
        private readonly IVillageProject _project;
        private readonly ProjectEconomics.PaybackEstimate _payback;

        public ProjectRowVM(VillageProjectsVM parent, Village village, Clan clan, IVillageProject project)
        {
            _parent = parent;
            _village = village;
            _clan = clan;
            _project = project;

            var check = InvestmentService.Check(village, clan, project);
            CanInvest = check.CanInvest;
            NameText = project.Name?.ToString() ?? project.Id;
            DescriptionText = project.Description?.ToString() ?? "";
            StatusText = InvestmentService.Describe(check.Reason, project).ToString(); // "Disponível" when it can be built
            _payback = ProjectEconomics.EstimatePayback(project);
            CostText = EffectText.Cost(check.Price, ProjectEconomics.GetBuildDays(project));
            PaybackText = EffectText.Payback(_payback);
            GainText = EffectText.Gain(project);
            PositiveText = EffectText.Modifiers(project, project.PositiveBonuses);
            NegativeText = EffectText.Modifiers(project, project.NegativeBonuses);
            AiText = DescribeAi(project, village, clan);
            InvestText = new TextObject("{=vi_ui_invest}Investir").ToString();
        }

        [DataSourceProperty] public string NameText { get; }
        [DataSourceProperty] public string DescriptionText { get; }
        /// <summary>"Disponível" (green) or why it cannot be built now (red).</summary>
        [DataSourceProperty] public string StatusText { get; }
        [DataSourceProperty] public string CostText { get; }
        /// <summary>Estimated payback (below the cost, same column).</summary>
        [DataSourceProperty] public string PaybackText { get; }
        [DataSourceProperty] public string GainText { get; }
        [DataSourceProperty] public string PositiveText { get; }
        [DataSourceProperty] public string NegativeText { get; }
        [DataSourceProperty] public string AiText { get; }
        [DataSourceProperty] public string InvestText { get; }
        [DataSourceProperty] public bool CanInvest { get; }

        [DataSourceProperty] public bool ShowCost => StatecraftConfig.Ui.ShowCost;
        [DataSourceProperty] public bool ShowGain => StatecraftConfig.Ui.ShowGain;
        [DataSourceProperty] public bool ShowPositive => StatecraftConfig.Ui.ShowPositive;
        [DataSourceProperty] public bool ShowNegative => StatecraftConfig.Ui.ShowNegative;
        [DataSourceProperty] public bool ShowAiRule => StatecraftConfig.Ui.ShowAiRule;

        /// <summary>Asks for confirmation (game's own popup) and invests through the same service as the console/lords.</summary>
        public void ExecuteInvest()
        {
            var check = InvestmentService.Check(_village, _clan, _project);
            if (!check.CanInvest)
            {
                InformationManager.DisplayMessage(new InformationMessage(InvestmentService.Describe(check.Reason, _project).ToString()));
                _parent.AfterInvest();
                return;
            }

            var title = new TextObject("{=vi_ui_confirm_title}Investir em {PROJECT}?").SetTextVariable("PROJECT", _project.Name).ToString();
            var body = new TextObject("{=vi_ui_confirm_body}{VILLAGE}\n\nCusto: {COST}\nRetorno estimado: {PAYBACK}")
                .SetTextVariable("VILLAGE", _village.Name)
                .SetTextVariable("COST", EffectText.Cost(check.Price, ProjectEconomics.GetBuildDays(_project)).Replace("\n", ", "))
                .SetTextVariable("PAYBACK", EffectText.Payback(_payback).Replace("\n", ", "))
                .ToString();
            InformationManager.ShowInquiry(new InquiryData(title, body, true, true,
                new TextObject("{=vi_ui_confirm_yes}Investir").ToString(),
                new TextObject("{=vi_ui_confirm_no}Cancelar").ToString(),
                () =>
                {
                    try
                    {
                        var instance = InvestmentService.TryInvest(_village, _clan, _project, out var result);
                        if (instance == null) InformationManager.DisplayMessage(new InformationMessage(InvestmentService.Describe(result.Reason, _project).ToString()));
                    }
                    catch (Exception ex)
                    {
                        ModLog.Error($"UI: failure investing in '{_project.Id}'.", ex);
                    }
                    _parent.AfterInvest();
                },
                null));
        }

        private static string DescribeAi(IVillageProject project, Village village, Clan clan)
        {
            var rule = project.Ai;
            if (rule == null) return "-";
            var lines = new List<string>
            {
                new TextObject("{=vi_ui_ai_weight}Peso {W}").SetTextVariable("W", rule.BaseWeight.ToString("0.0#", CultureInfo.CurrentCulture)).ToString()
            };
            if (rule.Tags.Count > 0) lines.Add(string.Join(", ", rule.Tags));
            if (!string.IsNullOrWhiteSpace(rule.Condition))
            {
                lines.Add(new TextObject("{=vi_ui_ai_when}Atrai quando: {C}").SetTextVariable("C", rule.Condition).ToString());
                var met = LordInvestmentPlanner.ConditionMet(project, village, clan);
                if (met.HasValue)
                    lines.Add(met.Value
                        ? new TextObject("{=vi_ui_ai_met}(atendida nesta vila)").ToString()
                        : new TextObject("{=vi_ui_ai_notmet}(não atendida nesta vila)").ToString());
            }
            return string.Join("\n", lines);
        }
    }
}
