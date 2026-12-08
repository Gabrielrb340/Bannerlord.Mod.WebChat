using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Statecraft.Api;

namespace Statecraft.Projects
{
    public sealed class ValidationReport
    {
        public List<string> Errors { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();

        /// <summary>Errors always reject. Warnings reject only in strict mode (Ext.StrictValidation).</summary>
        public bool IsAccepted(bool strict) => Errors.Count == 0 && (!strict || Warnings.Count == 0);

        public string Summary => string.Join("; ", Errors.Select(e => "ERROR: " + e).Concat(Warnings.Select(w => "WARNING: " + w)));
    }

    /// <summary>
    /// Validates projects and events BEFORE they enter the registry. Reads the third-party object's properties
    /// inside try/catch: an implementation that throws in a getter is rejected, never takes down the game.
    ///
    /// The limits below are SANITY limits (they protect the engine from absurd values, e.g. 1e30 gold),
    /// not balance: balance lives in village_projects.xml and in MCM.
    /// </summary>
    public static class ProjectValidator
    {
        private static readonly Regex IdRegex = new Regex("^[a-z0-9][a-z0-9._-]{2,63}$", RegexOptions.Compiled);
        private static readonly Regex ParamIdRegex = new Regex("^[a-z0-9_]{1,32}$", RegexOptions.Compiled);

        private const int MaxGold = 10_000_000;
        private const float MaxInfluence = 100_000f;
        private const int MaxDays = 3650;
        private const float MaxWeight = 100f;

        public static ValidationReport Validate(IVillageProject project)
        {
            var r = new ValidationReport();
            if (project == null)
            {
                r.Errors.Add("project is null");
                return r;
            }

            try
            {
                ValidateId(project.Id, r);
                if (project.Name == null || string.IsNullOrWhiteSpace(project.Name.ToString())) r.Errors.Add("Name is missing");

                var cost = project.Cost;
                if (cost == null) r.Errors.Add("Cost is missing");
                else
                {
                    if (cost.Gold < 0 || cost.Gold > MaxGold) r.Errors.Add($"Cost.Gold={cost.Gold} outside [0, {MaxGold}]");
                    if (!IsFinite(cost.Influence) || cost.Influence < 0 || cost.Influence > MaxInfluence) r.Errors.Add($"Cost.Influence={cost.Influence} outside [0, {MaxInfluence}]");
                    if (cost.BuildDays < 0 || cost.BuildDays > MaxDays) r.Errors.Add($"Cost.BuildDays={cost.BuildDays} outside [0, {MaxDays}]");
                    if (cost.Gold == 0 && cost.Influence <= 0) r.Warnings.Add("project has no cost");
                }

                var gain = project.Gain;
                if (gain == null) r.Errors.Add("Gain is missing");
                else
                {
                    ValidateEffect("Gain", gain.Kind, gain.Amount, gain.Tag, r);
                    if (gain.DelayDays < 0 || gain.DelayDays > MaxDays) r.Errors.Add($"Gain.DelayDays={gain.DelayDays} outside [0, {MaxDays}]");
                    if (gain.DurationDays < 0 || gain.DurationDays > MaxDays) r.Errors.Add($"Gain.DurationDays={gain.DurationDays} outside [0, {MaxDays}]");
                    if (gain.Kind == EffectKind.Note) r.Warnings.Add("main gain is only descriptive (Note)");
                }

                ValidateModifiers("PositiveBonuses", project.PositiveBonuses, expectPositive: true, r);
                ValidateModifiers("NegativeBonuses", project.NegativeBonuses, expectPositive: false, r);
                ValidateAi(project.Ai, r);
                ValidateParameters(project.Parameters, r);
            }
            catch (Exception ex)
            {
                r.Errors.Add($"exception while reading the project: {ex.GetType().Name}: {ex.Message}");
            }
            return r;
        }

        public static ValidationReport Validate(IVillageEvent villageEvent)
        {
            var r = new ValidationReport();
            if (villageEvent == null)
            {
                r.Errors.Add("event is null");
                return r;
            }
            try
            {
                ValidateId(villageEvent.Id, r);
                if (villageEvent.Name == null || string.IsNullOrWhiteSpace(villageEvent.Name.ToString())) r.Errors.Add("Name is missing");
                if (villageEvent.Tags == null || villageEvent.Tags.Count == 0) r.Warnings.Add("event has no Tags (no project will be able to mitigate it)");
                else if (villageEvent.Tags.Any(string.IsNullOrWhiteSpace)) r.Errors.Add("Tags contains an empty value");
                ValidateParameters(villageEvent.Parameters, r);
            }
            catch (Exception ex)
            {
                r.Errors.Add($"exception while reading the event: {ex.GetType().Name}: {ex.Message}");
            }
            return r;
        }

        private static void ValidateId(string id, ValidationReport r)
        {
            if (string.IsNullOrWhiteSpace(id)) r.Errors.Add("Id is missing");
            else if (!IdRegex.IsMatch(id)) r.Errors.Add($"invalid Id '{id}' (use 3-64 characters: a-z 0-9 . _ -, starting with a letter/digit)");
        }

        private static void ValidateModifiers(string field, IReadOnlyList<ProjectModifier> modifiers, bool expectPositive, ValidationReport r)
        {
            if (modifiers == null) return;
            for (var i = 0; i < modifiers.Count; i++)
            {
                var m = modifiers[i];
                var label = $"{field}[{i}]";
                if (m == null)
                {
                    r.Errors.Add($"{label} is null");
                    continue;
                }
                ValidateEffect(label, m.Kind, m.Amount, m.Tag, r);
                if (m.DurationDays < 0 || m.DurationDays > MaxDays) r.Errors.Add($"{label}.DurationDays={m.DurationDays} outside [0, {MaxDays}]");
                if (m.Kind != EffectKind.Note && IsHarmful(m.Kind, m.Amount) == expectPositive)
                    r.Warnings.Add($"{label} ({m.Kind} {m.Amount}) looks like it is in the wrong list ({(expectPositive ? "harmful in the positive list" : "beneficial in the negative list")})");
            }
        }

        private static void ValidateEffect(string label, EffectKind kind, float amount, string tag, ValidationReport r)
        {
            if (!Enum.IsDefined(typeof(EffectKind), kind))
            {
                r.Errors.Add($"{label}: unknown effect '{kind}'");
                return;
            }
            if (!IsFinite(amount))
            {
                r.Errors.Add($"{label}: non-finite value");
                return;
            }

            var (min, max) = RangeOf(kind);
            if (amount < min || amount > max) r.Errors.Add($"{label}: {kind}={amount} outside [{min}, {max}]");

            var needsTag = kind == EffectKind.DisasterMitigation || kind == EffectKind.DisasterRisk;
            if (needsTag && string.IsNullOrWhiteSpace(tag)) r.Errors.Add($"{label}: {kind} requires a Tag (e.g. \"flood\")");
        }

        /// <summary>Sanity limits per effect type.</summary>
        private static (float min, float max) RangeOf(EffectKind kind)
        {
            switch (kind)
            {
                case EffectKind.ColdMitigation:
                case EffectKind.BanditMitigation:
                case EffectKind.DisasterMitigation:
                case EffectKind.BanditAttraction:
                case EffectKind.DisasterRisk:
                    return (0f, 1f);
                case EffectKind.GoldPerWeek:
                    return (-MaxGold, MaxGold);
                case EffectKind.RenownOnComplete:
                    return (0f, 1000f);
                case EffectKind.Note:
                    return (float.MinValue, float.MaxValue);
                default: // Hearth/Prosperity/Loyalty/Food/Militia/Influence per week, SecurityFlat
                    return (-1000f, 1000f);
            }
        }

        private static bool IsHarmful(EffectKind kind, float amount)
        {
            // Attracting bandits or adding risk is harmful even with a positive number.
            if (kind == EffectKind.BanditAttraction || kind == EffectKind.DisasterRisk) return amount > 0;
            return amount < 0;
        }

        private static void ValidateAi(AiRule ai, ValidationReport r)
        {
            if (ai == null)
            {
                r.Warnings.Add("Ai is missing (the AI will use weight 1 with no condition)");
                return;
            }
            if (!IsFinite(ai.BaseWeight) || ai.BaseWeight < 0 || ai.BaseWeight > MaxWeight) r.Errors.Add($"Ai.BaseWeight={ai.BaseWeight} outside [0, {MaxWeight}]");
            if (!AiCondition.TryParse(ai.Condition, out _, out var error)) r.Errors.Add($"Ai.Condition: {error}");
            if (ai.Tags != null && ai.Tags.Any(string.IsNullOrWhiteSpace)) r.Errors.Add("Ai.Tags contains an empty value");
            if (ai.PromptHint != null && ai.PromptHint.Length > 300) r.Warnings.Add("Ai.PromptHint is longer than 300 characters (it will be truncated in the prompt)");
        }

        private static void ValidateParameters(IReadOnlyList<ProjectParameter> parameters, ValidationReport r)
        {
            if (parameters == null) return;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in parameters)
            {
                if (p == null)
                {
                    r.Errors.Add("Parameters contains null");
                    continue;
                }
                if (string.IsNullOrEmpty(p.Id) || !ParamIdRegex.IsMatch(p.Id)) r.Errors.Add($"invalid parameter Id '{p.Id}' (a-z 0-9 _, up to 32)");
                else if (!seen.Add(p.Id)) r.Errors.Add($"duplicate parameter '{p.Id}'");
                if (!IsFinite(p.Min) || !IsFinite(p.Max) || !IsFinite(p.DefaultValue) || p.Min > p.Max || p.DefaultValue < p.Min || p.DefaultValue > p.Max)
                    r.Errors.Add($"parameter '{p.Id}': requires min <= default <= max (got {p.Min} / {p.DefaultValue} / {p.Max})");
            }
        }

        private static bool IsFinite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
    }
}
