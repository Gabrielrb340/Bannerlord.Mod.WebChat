using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using Statecraft.Api;
using Statecraft.Config;
using Statecraft.Engine;
using Statecraft.Infrastructure;
using Statecraft.Projects;
using Statecraft.State;

namespace Statecraft.LordAi
{
    /// <summary>One (village, project) option with its score and the reasons behind it (for the console/log and, later, the AI prompt).</summary>
    public sealed class ProjectCandidate
    {
        public Village Village { get; internal set; }
        public IVillageProject Project { get; internal set; }
        public ProjectEconomics.Price Price { get; internal set; }
        public float Score { get; internal set; }
        public bool ConditionMet { get; internal set; }
        public float TraitFactor { get; internal set; }
        public float ReturnFactor { get; internal set; }
        /// <summary>Estimated years to recover the gold (null = no gold income, or never pays back).</summary>
        public float? PaybackYears { get; internal set; }
        /// <summary>The leader's acceptable payback (LordAi.TargetPaybackYears adjusted by traits).</summary>
        public float TargetYears { get; internal set; }
        /// <summary>True when the payback exceeds TargetYears × PaybackHardLimit (or never happens): score forced to 0.</summary>
        public bool TooSlow { get; internal set; }
        public InvestBlockReason Block { get; internal set; }

        /// <summary>Two short lines (the game console cuts long lines).</summary>
        public override string ToString() =>
            $"{Score:0.00} {ShortId(Project.Id)} @ {Village.Name}" + (Block != InvestBlockReason.None ? $" [{Block}]" : "") +
            $"\n      {Price.Gold}g/{Price.Influence:0}inf cond={(ConditionMet ? "yes" : "no")} trait={TraitFactor:0.00} roi={ReturnFactor:0.00}" +
            $" payback={(PaybackYears.HasValue ? PaybackYears.Value.ToString("0.0") + "a" : "-")}/{TargetYears:0.0}a{(TooSlow ? " LENTO" : "")}";

        private static string ShortId(string id) =>
            id != null && id.StartsWith("villageinvest.", StringComparison.Ordinal) ? id.Substring("villageinvest.".Length) : id;
    }

    /// <summary>
    /// Rule-based scoring. ONLY suggests: it ranks options; LordAiBehavior applies budget, reserves and limits,
    /// and InvestmentService re-checks everything at the time of payment. In step 5, the external AI will be one
    /// more source of suggestions passing through the same limits.
    ///
    /// score = AiRule.BaseWeight
    ///       × (1 + ConditionBonus)               if AiRule.Condition matches the village (empty condition = neutral)
    ///       × max(0, 1 + TraitInfluence × Σ TraitWeight(t) × level(t))   over the traits whose TraitTags intersect the project's tags
    ///       × max(0, 1 + ReturnWeight × ln(target / payback))   only for projects with gold income, where
    ///             payback = ProjectEconomics.EstimatePayback (years, same simulation the UI shows)
    ///             target  = LordAi.TargetPaybackYears + Σ level(t) × LordAi.TraitPayback.{t}   (patient/impatient lords)
    ///         and the option is DISCARDED (score 0) if payback > target × LordAi.PaybackHardLimit or never happens
    ///       × (1 ± Randomness)
    /// </summary>
    public static class LordInvestmentPlanner
    {
        private static readonly Dictionary<string, AiCondition> ConditionCache = new Dictionary<string, AiCondition>();

        /// <summary>All options for the clan's villages, best first. Includes blocked options (Block != None) when <paramref name="includeBlocked"/>.</summary>
        public static List<ProjectCandidate> Rank(Clan clan, bool includeBlocked = false, bool randomize = true)
        {
            var result = new List<ProjectCandidate>();
            var state = StatecraftStateBehavior.Current;
            var leader = clan?.Leader;
            if (state == null || leader == null) return result;

            var projects = VillageProjectRegistry.Available;
            if (projects.Count == 0) return result;

            var traits = TraitSnapshot(leader);
            var target = TargetPaybackYears(leader);
            var paybacks = new Dictionary<string, ProjectEconomics.PaybackEstimate>();
            var now = GameAccess.Today;
            var season = CampaignTime.Now.GetSeasonOfYear.ToString().ToLowerInvariant();

            foreach (var village in VillagesOf(clan))
            {
                var ctx = new VillageEventContext(village, state, now);
                Func<string, float> metric = m => Metric(m, ctx, clan);

                foreach (var project in projects)
                {
                    var check = InvestmentService.Check(village, clan, project);
                    if (!check.CanInvest && !includeBlocked) continue;

                    var candidate = new ProjectCandidate
                    {
                        Village = village,
                        Project = project,
                        Price = check.Price,
                        Block = check.Reason,
                        TargetYears = target,
                    };
                    if (!paybacks.TryGetValue(project.Id, out var payback))
                        paybacks[project.Id] = payback = ProjectEconomics.EstimatePayback(project);
                    candidate.PaybackYears = payback.GeneratesGold ? payback.PaybackYears : null;
                    Score(candidate, metric, season, traits, randomize);
                    result.Add(candidate);
                }
            }
            return result.OrderByDescending(c => c.Score).ToList();
        }

        /// <summary>Whether the project's AiRule.Condition matches the village now (null = the project has no condition). Used by the UI.</summary>
        public static bool? ConditionMet(IVillageProject project, Village village, Clan clan)
        {
            var state = StatecraftStateBehavior.Current;
            var condition = Parse(project?.Ai?.Condition);
            if (state == null || village == null || condition.IsAlways) return null;
            var ctx = new VillageEventContext(village, state, GameAccess.Today);
            var season = CampaignTime.Now.GetSeasonOfYear.ToString().ToLowerInvariant();
            return SafeEvaluate(condition, m => Metric(m, ctx, clan), season, project.Id);
        }

        /// <summary>Villages owned by the clan (same ownership rule InvestmentService uses).</summary>
        public static IEnumerable<Village> VillagesOf(Clan clan) =>
            Village.All.Where(v => v.Settlement?.OwnerClan == clan);

        private static void Score(ProjectCandidate c, Func<string, float> metric, string season,
            List<(string tags, float weightedLevel)> traits, bool randomize)
        {
            var rule = c.Project.Ai;
            var score = Math.Max(0f, rule?.BaseWeight ?? 1f);

            var condition = Parse(rule?.Condition);
            c.ConditionMet = !condition.IsAlways && SafeEvaluate(condition, metric, season, c.Project.Id);
            if (c.ConditionMet) score *= 1f + StatecraftConfig.LordAi.ConditionBonus;

            c.TraitFactor = TraitFactor(rule?.Tags, traits);
            score *= c.TraitFactor;

            c.ReturnFactor = ReturnFactor(c, out var tooSlow);
            c.TooSlow = tooSlow;
            score *= c.ReturnFactor;

            if (randomize)
            {
                var r = StatecraftConfig.LordAi.Randomness;
                if (r > 0) score *= 1f + (MBRandom.RandomFloat * 2f - 1f) * r;
            }
            c.Score = Math.Max(0f, score);
        }

        /// <summary>Per trait: (preferred tags from config, TraitWeight × leader's level). Read once per clan.</summary>
        private static List<(string tags, float weightedLevel)> TraitSnapshot(Hero leader)
        {
            var list = new List<(string, float)>();
            foreach (var trait in new[] { DefaultTraits.Calculating, DefaultTraits.Generosity, DefaultTraits.Valor, DefaultTraits.Mercy, DefaultTraits.Honor })
            {
                if (trait == null) continue;
                var level = leader.GetTraitLevel(trait);
                if (level == 0) continue;
                list.Add((StatecraftConfig.LordAi.TraitTags(trait.StringId), StatecraftConfig.LordAi.TraitWeight(trait.StringId) * level));
            }
            return list;
        }

        private static float TraitFactor(IReadOnlyList<string> projectTags, List<(string tags, float weightedLevel)> traits)
        {
            if (projectTags == null || projectTags.Count == 0 || traits.Count == 0) return 1f;
            float sum = 0;
            foreach (var (tags, weightedLevel) in traits)
            {
                var preferred = tags.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(t => t.Trim());
                if (preferred.Any(p => projectTags.Any(t => string.Equals(t, p, StringComparison.OrdinalIgnoreCase)))) sum += weightedLevel;
            }
            return Math.Max(0f, 1f + StatecraftConfig.LordAi.TraitInfluence * sum);
        }

        /// <summary>
        /// The payback (in mod years) this leader accepts: LordAi.TargetPaybackYears + Σ trait level × LordAi.TraitPayback.{trait}.
        /// Defaults: Calculating shortens it (wants quick money), Generosity/Honor/Mercy lengthen it (accepts slow,
        /// community-minded investments). Never below 0.1 year.
        /// </summary>
        public static float TargetPaybackYears(Hero leader)
        {
            var target = StatecraftConfig.LordAi.TargetPaybackYears;
            if (leader != null)
            {
                foreach (var trait in new[] { DefaultTraits.Calculating, DefaultTraits.Generosity, DefaultTraits.Valor, DefaultTraits.Mercy, DefaultTraits.Honor })
                {
                    if (trait == null) continue;
                    var level = leader.GetTraitLevel(trait);
                    if (level != 0) target += level * StatecraftConfig.LordAi.TraitPayback(trait.StringId);
                }
            }
            return Math.Max(0.1f, target);
        }

        /// <summary>
        /// Only gold-income projects: faster payback than the leader's target raises the score, slower lowers it (log scale).
        /// Beyond target × PaybackHardLimit (or no payback at all) the option is discarded regardless of ReturnWeight.
        /// </summary>
        private static float ReturnFactor(ProjectCandidate c, out bool tooSlow)
        {
            tooSlow = false;
            if (c.Project.Gain == null || c.Project.Gain.Kind != EffectKind.GoldPerWeek) return 1f;
            var target = c.TargetYears;
            var limit = target * Math.Max(1f, StatecraftConfig.LordAi.PaybackHardLimit);
            if (!c.PaybackYears.HasValue || c.PaybackYears.Value > limit)
            {
                tooSlow = true;
                return 0f;
            }
            var weight = StatecraftConfig.LordAi.ReturnWeight;
            if (weight <= 0) return 1f;
            var payback = Math.Max(0.01f, c.PaybackYears.Value);
            return (float)Math.Max(0.0, 1.0 + weight * Math.Log(target / payback));
        }

        /// <summary>Values for the AiCondition metrics (list in AiCondition.KnownMetrics).</summary>
        internal static float Metric(string name, VillageEventContext ctx, Clan clan)
        {
            var town = ctx.Village.Bound?.Town;
            switch (name)
            {
                case "hearth": return ctx.Village.Hearth;
                case "security": return ctx.EffectiveSecurity;
                case "loyalty": return town?.Loyalty ?? 0f;
                case "prosperity": return town?.Prosperity ?? 0f;
                case "food": return town?.FoodStocks ?? 0f;
                case "health": return ctx.Health;
                case "welfare": return Welfare.Get(ctx.Village).Index;
                case "bandits_nearby": return ctx.NearbyBanditParties;
                case "clan_gold": return clan?.Leader?.Gold ?? 0;
                case "clan_influence": return clan?.Influence ?? 0f;
                case "active_projects": return ctx.Record?.Active.Count(p => p.Status != ProjectStatus.Orphaned) ?? 0;
                default: return 0f;
            }
        }

        private static AiCondition Parse(string text)
        {
            text = text ?? string.Empty;
            if (ConditionCache.TryGetValue(text, out var cached)) return cached;
            // Already validated when the project was registered; an error here only means "neutral".
            if (!AiCondition.TryParse(text, out var parsed, out var error))
            {
                ModLog.Warn($"LordAi: invalid condition '{text}' treated as neutral: {error}");
                parsed = AiCondition.Always;
            }
            ConditionCache[text] = parsed;
            return parsed;
        }

        private static bool SafeEvaluate(AiCondition condition, Func<string, float> metric, string season, string projectId)
        {
            try { return condition.Evaluate(metric, season); }
            catch (Exception ex)
            {
                ModLog.Error($"LordAi: failed to evaluate the condition of '{projectId}'.", ex);
                return false;
            }
        }
    }
}
