using System;
using System.Collections.Generic;
using TaleWorlds.Localization;

namespace Statecraft.Api
{
    /// <summary>
    /// Effect types the mod knows how to apply (step 3). "PerWeek" values are spread over the daily tick.
    /// Targets: "village" = the village itself; "town" = the town/castle the village is bound to (Village.Bound).
    /// Names are used as-is in village_projects.xml (attribute kind="...").
    /// </summary>
    public enum EffectKind
    {
        /// <summary>Descriptive only (e.g. "high upfront cost"). No mechanical effect.</summary>
        Note,
        /// <summary>Gold to the return recipient per week (negative = upkeep paid by the investor).</summary>
        GoldPerWeek,
        /// <summary>Influence to the clan per week (negative = influence upkeep).</summary>
        InfluencePerWeek,
        /// <summary>village.Hearth per week (respects Prosperity.HearthMin/Max).</summary>
        HearthPerWeek,
        /// <summary>Prosperity of the bound town/castle per week.</summary>
        ProsperityPerWeek,
        /// <summary>Loyalty of the bound town/castle per week.</summary>
        LoyaltyPerWeek,
        /// <summary>Food stocks of the bound town/castle per week.</summary>
        FoodPerWeek,
        /// <summary>Militia of the bound town/castle per week.</summary>
        MilitiaPerWeek,
        /// <summary>Points added to the village's "effective security" (0-100) used by the bandit risk.</summary>
        SecurityFlat,
        /// <summary>Fraction (0..1) of the cold damage avoided.</summary>
        ColdMitigation,
        /// <summary>Fraction (0..1) of the bandit damage avoided.</summary>
        BanditMitigation,
        /// <summary>Added to the bandit risk daily chance (e.g. a market attracts bandits).</summary>
        BanditAttraction,
        /// <summary>Fraction (0..1) of the damage avoided for catastrophes with the given <see cref="ProjectModifier.Tag"/> (e.g. "flood").</summary>
        DisasterMitigation,
        /// <summary>Added to the daily chance of catastrophes with the given Tag (e.g. a mine adds "accident").</summary>
        DisasterRisk,
        /// <summary>Renown for the investor clan when the project completes (one-time).</summary>
        RenownOnComplete
    }

    /// <summary>Base cost of a project, BEFORE the MCM multipliers and the currency rule.</summary>
    public sealed class ProjectCost
    {
        public ProjectCost(int gold, float influence, int buildDays)
        {
            Gold = gold;
            Influence = influence;
            BuildDays = buildDays;
        }

        public int Gold { get; }
        /// <summary>Influence cost of its own. If 0 and the currency requires influence, it is converted from gold.</summary>
        public float Influence { get; }
        /// <summary>Construction days before the effects start.</summary>
        public int BuildDays { get; }
    }

    /// <summary>Main gain: type, value, delay and duration.</summary>
    public sealed class ProjectGain
    {
        public ProjectGain(EffectKind kind, float amount, int delayDays = 0, int durationDays = 0, string tag = null)
        {
            Kind = kind;
            Amount = amount;
            DelayDays = delayDays;
            DurationDays = durationDays;
            Tag = tag;
        }

        public EffectKind Kind { get; }
        /// <summary>Value in the unit of <see cref="Kind"/> (per week for the *PerWeek kinds, 0..1 for mitigations).</summary>
        public float Amount { get; }
        /// <summary>Extra days after construction before the gain starts (gold returns also add Return.DelayDays).</summary>
        public int DelayDays { get; }
        /// <summary>0 = permanent (gold still decays according to Return.DecayPerYear). Days of the 84-day reference year.</summary>
        public int DurationDays { get; }
        /// <summary>Required for DisasterMitigation/DisasterRisk: which catastrophe (e.g. "flood").</summary>
        public string Tag { get; }
    }

    /// <summary>Positive or negative bonus of a project.</summary>
    public sealed class ProjectModifier
    {
        public ProjectModifier(EffectKind kind, float amount, TextObject description, string tag = null, int durationDays = 0)
        {
            Kind = kind;
            Amount = amount;
            Description = description ?? TextObject.GetEmpty();
            Tag = tag;
            DurationDays = durationDays;
        }

        public EffectKind Kind { get; }
        public float Amount { get; }
        /// <summary>Text shown in the list ("Less hunger in winter").</summary>
        public TextObject Description { get; }
        public string Tag { get; }
        /// <summary>0 = lasts as long as the project is active.</summary>
        public int DurationDays { get; }
    }

    /// <summary>How the lords' AI (rules or external AI) looks at the project.</summary>
    public sealed class AiRule
    {
        public AiRule(IReadOnlyList<string> tags, float baseWeight, string condition, string promptHint)
        {
            Tags = tags ?? Array.Empty<string>();
            BaseWeight = baseWeight;
            Condition = condition ?? string.Empty;
            PromptHint = promptHint ?? string.Empty;
        }

        /// <summary>Categories, e.g. "defense", "income", "climate". Used for trait affinity and in the prompt.</summary>
        public IReadOnlyList<string> Tags { get; }
        /// <summary>Base weight in the score (1 = neutral).</summary>
        public float BaseWeight { get; }
        /// <summary>
        /// Condition that makes the project ATTRACTIVE (not required), e.g. "security &lt; 30 or season == winter".
        /// Grammar in <see cref="Projects.AiCondition"/>. Empty = always.
        /// </summary>
        public string Condition { get; }
        /// <summary>Short hint for the batch prompt (step 5). One line.</summary>
        public string PromptHint { get; }
    }

    public enum ParameterType
    {
        Bool,
        Int,
        Float
    }

    /// <summary>A parameter declared by the project/event, exposed automatically in MCM and read with VillageProjectRegistry.GetParameter.</summary>
    public sealed class ProjectParameter
    {
        public ProjectParameter(string id, TextObject name, ParameterType type, float defaultValue, float min = 0, float max = 1, TextObject hint = null)
        {
            Id = id;
            Name = name;
            Type = type;
            DefaultValue = defaultValue;
            Min = min;
            Max = max;
            Hint = hint;
        }

        /// <summary>Unique within the project, e.g. "readers_per_week".</summary>
        public string Id { get; }
        public TextObject Name { get; }
        public ParameterType Type { get; }
        /// <summary>For Bool: 0 = false, 1 = true.</summary>
        public float DefaultValue { get; }
        public float Min { get; }
        public float Max { get; }
        public TextObject Hint { get; }
    }
}
