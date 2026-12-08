using System;
using System.Collections.Generic;
using Statecraft.Api;
using Statecraft.Projects;
using Statecraft.State;

namespace Statecraft.Engine
{
    public readonly struct ActiveEffect
    {
        public ActiveEffect(EffectKind kind, float amount, string tag, ProjectInstance instance, IVillageProject project, bool isGain, bool isBeneficial)
        {
            Kind = kind;
            Amount = amount;
            Tag = tag;
            Instance = instance;
            Project = project;
            IsGain = isGain;
            IsBeneficial = isBeneficial;
        }

        public EffectKind Kind { get; }
        public float Amount { get; }
        public string Tag { get; }
        public ProjectInstance Instance { get; }
        public IVillageProject Project { get; }
        public bool IsGain { get; }
        public bool IsBeneficial { get; }
    }

    /// <summary>
    /// Which effects are in force in a village RIGHT NOW. A single place that knows the time windows:
    ///  - main gain:  [GainStartDay, GainEndDay)   (GainEndDay = 0 → no end)
    ///  - modifiers:  [CompleteDay, CompleteDay + DurationDays)   (Duration = 0 → while the project operates)
    ///  - only Operating projects. Suspended (unpaid upkeep) → beneficial effects off, harmful ones stay.
    /// The gain uses the amount "frozen" at start (GainAmountAtStart); modifiers use the current value (live MCM).
    /// </summary>
    public static class ActiveEffects
    {
        public const string SuspendedKey = "suspended";
        public const string ColdTag = "cold";
        public const string BanditsTag = "bandits";

        public static List<ActiveEffect> For(VillageRecord record, double now)
        {
            var result = new List<ActiveEffect>();
            if (record == null) return result;

            foreach (var instance in record.Active)
            {
                if (instance.Status != ProjectStatus.Operating) continue;
                var project = VillageProjectRegistry.Get(instance.ProjectId);
                if (project == null) continue;
                var suspended = IsSuspended(instance);

                var gain = project.Gain;
                var gainActive = now >= instance.GainStartDay && (instance.GainEndDay <= 0 || now < instance.GainEndDay);
                if (gainActive && !suspended)
                    result.Add(new ActiveEffect(gain.Kind, instance.GainAmountAtStart, gain.Tag, instance, project, isGain: true, isBeneficial: true));

                AddModifiers(result, project, project.PositiveBonuses, instance, now, suspended);
                AddModifiers(result, project, project.NegativeBonuses, instance, now, suspended);
            }
            return result;
        }

        private static void AddModifiers(List<ActiveEffect> result, IVillageProject project, IReadOnlyList<ProjectModifier> modifiers,
            ProjectInstance instance, double now, bool suspended)
        {
            if (modifiers == null) return;
            foreach (var m in modifiers)
            {
                if (m == null || m.Kind == EffectKind.Note) continue;
                if (now < instance.CompleteDay) continue;
                var duration = ProjectEconomics.GetModifierDurationDays(m);
                if (duration > 0 && now >= instance.CompleteDay + duration) continue;

                var amount = ProjectEconomics.GetModifierAmount(project, m);
                var beneficial = IsBeneficial(m.Kind, amount);
                if (suspended && beneficial) continue;
                result.Add(new ActiveEffect(m.Kind, amount, m.Tag, instance, project, isGain: false, isBeneficial: beneficial));
            }
        }

        public static bool IsBeneficial(EffectKind kind, float amount) =>
            kind == EffectKind.BanditAttraction || kind == EffectKind.DisasterRisk ? amount <= 0 : amount >= 0;

        public static bool IsSuspended(ProjectInstance instance) =>
            instance.Accumulators != null && instance.Accumulators.TryGetValue(SuspendedKey, out var s) && s > 0;

        /// <summary>Fraction (0..1) of damage avoided for a tag. "cold" and "bandits" also count their specific kinds.</summary>
        public static float Mitigation(List<ActiveEffect> effects, string tag)
        {
            float sum = 0;
            foreach (var e in effects)
            {
                if (e.Kind == EffectKind.ColdMitigation && Same(tag, ColdTag)) sum += e.Amount;
                else if (e.Kind == EffectKind.BanditMitigation && Same(tag, BanditsTag)) sum += e.Amount;
                else if (e.Kind == EffectKind.DisasterMitigation && Same(tag, e.Tag)) sum += e.Amount;
            }
            return Math.Max(0f, Math.Min(1f, sum));
        }

        /// <summary>Extra daily chance for a tag: BanditAttraction counts for "bandits"; DisasterRisk for its tag.</summary>
        public static float ExtraRisk(List<ActiveEffect> effects, string tag)
        {
            float sum = 0;
            foreach (var e in effects)
            {
                if (e.Kind == EffectKind.BanditAttraction && Same(tag, BanditsTag)) sum += e.Amount;
                else if (e.Kind == EffectKind.DisasterRisk && Same(tag, e.Tag)) sum += e.Amount;
            }
            return Math.Max(0f, sum);
        }

        public static float Sum(List<ActiveEffect> effects, EffectKind kind)
        {
            float sum = 0;
            foreach (var e in effects)
                if (e.Kind == kind) sum += e.Amount;
            return sum;
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
