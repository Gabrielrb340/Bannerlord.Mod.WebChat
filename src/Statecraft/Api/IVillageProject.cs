using System;
using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Localization;

namespace Statecraft.Api
{
    /// <summary>
    /// A village investment project. Register it with <see cref="VillageProjectRegistry.Register"/>
    /// in your mod's OnGameStart. The values declared here are BASE values: the mod applies the MCM
    /// multipliers (global and per project) and the currency rule on top of them.
    ///
    /// Standard effects (Gain and the bonuses, see <see cref="EffectKind"/>) are applied by the mod itself.
    /// Use the On* hooks only for custom logic. Exceptions thrown by them are caught and logged, and the
    /// project is disabled for the rest of the session.
    /// </summary>
    public interface IVillageProject
    {
        /// <summary>Unique and stable (it goes into the save), lowercase, with the mod prefix: "mymod.library". Allowed: a-z 0-9 . _ -</summary>
        string Id { get; }
        TextObject Name { get; }
        TextObject Description { get; }
        ProjectCost Cost { get; }
        ProjectGain Gain { get; }
        IReadOnlyList<ProjectModifier> PositiveBonuses { get; }
        IReadOnlyList<ProjectModifier> NegativeBonuses { get; }
        AiRule Ai { get; }
        /// <summary>Extra parameters exposed in MCM (in addition to enable/cost/gain, which every project gets).</summary>
        IReadOnlyList<ProjectParameter> Parameters { get; }

        /// <summary>Extra availability rule (e.g. "only coastal villages"). The mod already checks the limit of active projects, duplicates and cost.</summary>
        bool IsAvailable(Village village, Clan clan);
        void OnStart(Village village, Clan clan);
        void OnDailyTick(Village village);
        void OnComplete(Village village, Clan clan);
    }

    /// <summary>
    /// Optional convenience base class: implements the hooks as no-ops and accepts immutable data in the constructor.
    /// Not required: any IVillageProject works.
    /// </summary>
    public abstract class VillageProjectBase : IVillageProject
    {
        protected VillageProjectBase(string id, TextObject name, TextObject description, ProjectCost cost, ProjectGain gain,
            IReadOnlyList<ProjectModifier> positive = null, IReadOnlyList<ProjectModifier> negative = null,
            AiRule ai = null, IReadOnlyList<ProjectParameter> parameters = null)
        {
            Id = id;
            Name = name;
            Description = description ?? TextObject.GetEmpty();
            Cost = cost;
            Gain = gain;
            PositiveBonuses = positive ?? Array.Empty<ProjectModifier>();
            NegativeBonuses = negative ?? Array.Empty<ProjectModifier>();
            Ai = ai ?? new AiRule(null, 1f, null, null);
            Parameters = parameters ?? Array.Empty<ProjectParameter>();
        }

        public string Id { get; }
        public TextObject Name { get; }
        public TextObject Description { get; }
        public ProjectCost Cost { get; }
        public ProjectGain Gain { get; }
        public IReadOnlyList<ProjectModifier> PositiveBonuses { get; }
        public IReadOnlyList<ProjectModifier> NegativeBonuses { get; }
        public AiRule Ai { get; }
        public IReadOnlyList<ProjectParameter> Parameters { get; }

        public virtual bool IsAvailable(Village village, Clan clan) => true;
        public virtual void OnStart(Village village, Clan clan) { }
        public virtual void OnDailyTick(Village village) { }
        public virtual void OnComplete(Village village, Clan clan) { }
    }
}
