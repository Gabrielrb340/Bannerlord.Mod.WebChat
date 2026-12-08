using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Localization;

namespace Statecraft.Api
{
    public enum VillageEventKind
    {
        Risk,
        Opportunity
    }

    /// <summary>
    /// An event that can hit a village (risk) or benefit it (opportunity). Rolled once a day per village.
    /// Register it with <see cref="VillageEventRegistry.Register"/> in your mod's OnGameStart.
    ///
    /// The final chance is GetDailyChance × the event's MCM multiplier (Event.{id}.ChanceMultiplier), and
    /// events are subject to Event.{id}.Enabled. Mitigation by projects is applied through the context.
    /// </summary>
    public interface IVillageEvent
    {
        /// <summary>Same rules as <see cref="IVillageProject.Id"/>.</summary>
        string Id { get; }
        TextObject Name { get; }
        VillageEventKind Kind { get; }
        /// <summary>Tags matched against DisasterMitigation/DisasterRisk of the projects, e.g. "flood", "cold", "bandits".</summary>
        IReadOnlyList<string> Tags { get; }
        IReadOnlyList<ProjectParameter> Parameters { get; }

        /// <summary>Chance (0..1) of happening TODAY in this village. Do not include project mitigation here: use ctx.GetExtraRisk if you want it.</summary>
        float GetDailyChance(IVillageEventContext context);

        /// <summary>Applies the effects. Returns the text for the notification/log (null = silent).</summary>
        TextObject Apply(IVillageEventContext context);
    }

    /// <summary>
    /// What an event can read and change. Implemented by the mod (step 3). Every change goes through here
    /// so that limits (Hearth min/max), mitigation, history and the town bonus are respected.
    /// </summary>
    public interface IVillageEventContext
    {
        Village Village { get; }
        IVillageEvent Event { get; }
        CampaignTime.Seasons Season { get; }

        /// <summary>Effective security (0-100): bound town security + SecurityFlat from the projects.</summary>
        float EffectiveSecurity { get; }
        /// <summary>Bandit parties within Risk.Bandits.NearbyRadius.</summary>
        int NearbyBanditParties { get; }
        /// <summary>Village health (0-100), kept by the mod.</summary>
        float Health { get; }

        /// <summary>Sum (capped at 1) of the active projects' mitigations for a tag ("cold", "bandits", "flood"...).</summary>
        float GetMitigation(string tag);
        /// <summary>Extra daily chance added by the active projects for a tag (e.g. a mine adds "accident").</summary>
        float GetExtraRisk(string tag);
        /// <summary>Value of a parameter declared in <see cref="IVillageEvent.Parameters"/>, already resolved by the config.</summary>
        float GetParameter(string parameterId);

        /// <summary>Changes the Hearth respecting min/max. Returns the delta actually applied. Negative deltas already apply GetMitigation for the event's tags.</summary>
        float ChangeHearth(float delta);
        void ChangeHealth(float delta);
    }
}
