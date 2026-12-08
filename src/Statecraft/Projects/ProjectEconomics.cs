using System;
using System.Linq;
using Statecraft.Api;
using Statecraft.Config;

namespace Statecraft.Projects
{
    /// <summary>
    /// Turns a project's BASE values into EFFECTIVE values (global multipliers × per-project multipliers × currency rule).
    /// Single source for the UI (step 6), the engine (step 3) and the AI (steps 4-5): whatever the player sees is what gets applied.
    /// </summary>
    public static class ProjectEconomics
    {
        public readonly struct Price
        {
            public Price(int gold, float influence)
            {
                Gold = gold;
                Influence = influence;
            }

            public int Gold { get; }
            public float Influence { get; }
        }

        /// <summary>
        /// Currency rule (General.CostCurrency), with conversion rate R = General.InfluencePerThousandGold:
        ///   Gold:      gold = Gold + Influence×1000/R                influence = 0
        ///   Influence: gold = 0                                      influence = Influence + Gold/1000×R
        ///   Both:      gold = Gold                                   influence = Influence (or Gold/1000×R if the project has none)
        /// Then everything × General.CostMultiplier × Project.{id}.CostMultiplier.
        /// </summary>
        public static Price GetPrice(IVillageProject project)
        {
            var cost = project.Cost;
            var rate = Math.Max(StatecraftConfig.General.InfluencePerThousandGold, 0.0001f);
            var multiplier = StatecraftConfig.General.CostMultiplier * StatecraftConfig.Projects.CostMultiplier(project.Id);

            float gold, influence;
            switch (StatecraftConfig.General.CostCurrency)
            {
                case CostCurrency.Influence:
                    gold = 0;
                    influence = cost.Influence + cost.Gold / 1000f * rate;
                    break;
                case CostCurrency.Both:
                    gold = cost.Gold;
                    influence = cost.Influence > 0 ? cost.Influence : cost.Gold / 1000f * rate;
                    break;
                default:
                    gold = cost.Gold + cost.Influence * 1000f / rate;
                    influence = 0;
                    break;
            }
            return new Price((int)Math.Round(gold * multiplier), (float)Math.Round(influence * multiplier, 1));
        }

        /// <summary>Construction days (reference year) × year scale × General.DelayMultiplier.</summary>
        public static int GetBuildDays(IVillageProject project) =>
            ScaleDays(project.Cost.BuildDays);

        /// <summary>
        /// Days between completion and the start of the main gain. Gold returns add Return.DelayDays
        /// (the "N days" delay of the briefing); other gains use only the project's own delay.
        /// </summary>
        public static int GetGainDelayDays(IVillageProject project)
        {
            var days = project.Gain.DelayDays;
            if (project.Gain.Kind == EffectKind.GoldPerWeek) days += StatecraftConfig.Returns.DelayDays;
            return ScaleDays(days);
        }

        /// <summary>How long the main gain lasts, in campaign days (0 = no end). Scaled by the year only (not by DelayMultiplier).</summary>
        public static int GetGainDurationDays(IVillageProject project) => TimeScale.Days(project.Gain.DurationDays);

        /// <summary>How long a modifier lasts after completion, in campaign days (0 = while the project operates).</summary>
        public static int GetModifierDurationDays(ProjectModifier modifier) => TimeScale.Days(modifier.DurationDays);

        /// <summary>Minimum days between two builds of a repeatable project in the same village (0 = no limit).</summary>
        public static int GetRepeatCooldownDays(IVillageProject project) =>
            project is IVillageProjectRepeatOptions r ? TimeScale.Days(r.RepeatCooldownDays) : 0;

        /// <summary>Payout period in campaign days (Return.Frequency).</summary>
        public static int PayoutPeriodDays => StatecraftConfig.Returns.Frequency == ReturnFrequency.Daily ? 1 : TimeScale.DaysPerWeek;

        /// <summary>
        /// Gold per campaign week of a project's return after <paramref name="paidYears"/> years of payouts:
        /// gainAtStart (reference, per week) × (1 − Return.DecayPerYear)^years, spread over the mod's year.
        /// Single formula for the engine and the estimate.
        /// </summary>
        public static float PayoutPerWeek(float gainAtStart, double paidYears)
        {
            var decay = Math.Max(0f, Math.Min(0.99f, StatecraftConfig.Returns.DecayPerYear));
            return TimeScale.PerWeek(gainAtStart) * (float)Math.Pow(1 - decay, paidYears);
        }

        /// <summary>Gold-equivalent of a price (influence converted with General.InfluencePerThousandGold).</summary>
        public static float GoldEquivalent(Price price) =>
            price.Gold + price.Influence * 1000f / Math.Max(0.0001f, StatecraftConfig.General.InfluencePerThousandGold);

        /// <summary>Result of <see cref="EstimatePayback"/>. Days are counted from the investment.</summary>
        public readonly struct PaybackEstimate
        {
            public PaybackEstimate(bool generatesGold, double? paybackDays, float lifetimeRatio, float upkeepPerYear)
            {
                GeneratesGold = generatesGold;
                PaybackDays = paybackDays;
                LifetimeRatio = lifetimeRatio;
                UpkeepPerYear = upkeepPerYear;
            }

            /// <summary>The main gain is gold: payback makes sense.</summary>
            public bool GeneratesGold { get; }
            /// <summary>Days until the net gold returned covers the price; null = never (within the simulated horizon).</summary>
            public double? PaybackDays { get; }
            /// <summary>Net gold over the whole life ÷ price (1 = breaks even, 2.5 = returns 2.5× the price).</summary>
            public float LifetimeRatio { get; }
            /// <summary>Gold-equivalent upkeep per mod year (gold + influence).</summary>
            public float UpkeepPerYear { get; }
            public float? PaybackYears => PaybackDays.HasValue ? TimeScale.Years(PaybackDays.Value) : (float?)null;
        }

        /// <summary>
        /// Simulates the project the way ProjectEngineBehavior runs it (build, delay, period payouts with yearly decay,
        /// upkeep from completion, end when the weekly payout drops below Return.MinPayout or the gain duration ends).
        /// Same formulas as the engine, so the estimate shown to the player is what will happen (minus events).
        /// </summary>
        public static PaybackEstimate EstimatePayback(IVillageProject project)
        {
            var price = GoldEquivalent(GetPrice(project));
            var rate = Math.Max(0.0001f, StatecraftConfig.General.InfluencePerThousandGold);
            var upkeepRef = -(project.NegativeBonuses ?? Array.Empty<ProjectModifier>())
                .Where(m => m != null && m.Amount < 0 && (m.Kind == EffectKind.GoldPerWeek || m.Kind == EffectKind.InfluencePerWeek))
                .Sum(m => m.Kind == EffectKind.GoldPerWeek ? m.Amount : m.Amount * 1000f / rate);
            var bonusRef = (project.PositiveBonuses ?? Array.Empty<ProjectModifier>())
                .Where(m => m != null && m.Kind == EffectKind.GoldPerWeek && m.Amount > 0)
                .Sum(m => GetModifierAmount(project, m));
            var upkeepPerYear = TimeScale.PerYear(upkeepRef);

            var generatesGold = project.Gain?.Kind == EffectKind.GoldPerWeek && GetGainAmount(project) > 0;
            if (!generatesGold && bonusRef <= 0) return new PaybackEstimate(false, null, 0f, upkeepPerYear);

            var period = PayoutPeriodDays;
            var build = GetBuildDays(project);
            var gainStart = build + GetGainDelayDays(project);
            var duration = GetGainDurationDays(project);
            var gainEnd = duration > 0 ? gainStart + duration : double.MaxValue;
            var gainAtStart = generatesGold ? GetGainAmount(project) : 0f;
            var periodWeeks = period / (float)TimeScale.DaysPerWeek;
            var upkeepPerPeriod = TimeScale.PerWeek(upkeepRef) * periodWeeks;
            var bonusPerPeriod = TimeScale.PerWeek(bonusRef) * periodWeeks;
            var minPayout = StatecraftConfig.Returns.MinPayout;
            var horizon = TimeScale.DaysPerYear * MaxSimulatedYears;

            double net = 0;
            double? payback = null;
            var payouts = 0;
            for (double day = build + period; day <= build + horizon; day += period)
            {
                net -= upkeepPerPeriod;
                var gainOn = day >= gainStart && day < gainEnd;
                if (generatesGold && gainOn)
                {
                    var weekly = PayoutPerWeek(gainAtStart, payouts * period / (double)TimeScale.DaysPerYear);
                    if (weekly < minPayout) break; // the engine finishes the project here
                    net += weekly * periodWeeks;
                    payouts++;
                }
                else if (generatesGold && day >= gainEnd)
                {
                    break;
                }
                net += bonusPerPeriod;
                if (payback == null && net >= price) payback = day;
            }
            var ratio = price > 0 ? (float)(net / price) : 0f;
            return new PaybackEstimate(true, payback, ratio, upkeepPerYear);
        }

        /// <summary>Safety cap of the payback simulation (projects that never finish, e.g. no decay).</summary>
        private const int MaxSimulatedYears = 30;

        /// <summary>Effective amount of the main gain.</summary>
        public static float GetGainAmount(IVillageProject project) =>
            Scale(project, project.Gain.Kind, project.Gain.Amount, isBeneficial: true);

        /// <summary>
        /// Effective amount of a modifier. The gain multipliers only amplify BENEFICIAL effects; harmful ones
        /// (upkeep, risks) stay as they are: "more gain" should not mean "more upkeep".
        /// </summary>
        public static float GetModifierAmount(IVillageProject project, ProjectModifier modifier)
        {
            var beneficial = modifier.Kind == EffectKind.BanditAttraction || modifier.Kind == EffectKind.DisasterRisk
                ? modifier.Amount <= 0
                : modifier.Amount >= 0;
            return Scale(project, modifier.Kind, modifier.Amount, beneficial);
        }

        private static float Scale(IVillageProject project, EffectKind kind, float amount, bool isBeneficial)
        {
            if (kind == EffectKind.Note || !isBeneficial) return amount;
            var scaled = amount * StatecraftConfig.General.GainMultiplier * StatecraftConfig.Projects.GainMultiplier(project.Id);
            // Mitigations are fractions: they can never exceed 100%.
            return IsFraction(kind) ? Math.Min(scaled, 1f) : scaled;
        }

        private static int ScaleDays(int days) =>
            days <= 0 ? 0 : Math.Max(0, (int)Math.Round(days * TimeScale.YearFactor * StatecraftConfig.General.DelayMultiplier));

        public static bool IsFraction(EffectKind kind) =>
            kind == EffectKind.ColdMitigation || kind == EffectKind.BanditMitigation || kind == EffectKind.DisasterMitigation
            || kind == EffectKind.BanditAttraction || kind == EffectKind.DisasterRisk;
    }
}
