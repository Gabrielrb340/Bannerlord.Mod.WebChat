using System;
using TaleWorlds.CampaignSystem.Settlements;
using Statecraft.Config;
using Statecraft.State;

namespace Statecraft.Engine
{
    /// <summary>
    /// How Hearth changes reach the game. Two kinds of change:
    ///  - CONTINUOUS (per day, from projects/health): candidates to move into a GameModel, so they show up in the
    ///    Hearth tooltip ("+0.6 Statecraft: Mill").
    ///  - INSTANT (events: cold, bandits, catastrophes): always direct, the way the game itself does in incidents.
    ///
    /// MIGRATION PLAN (not done yet): in v1.5.7, SettlementProsperityModel is an MBGameModel with only 3
    /// abstract methods. A "ModelHearthChannel" would store the daily continuous total per village and a
    /// wrapper model (CampaignGameStarter.AddModel(MBGameModel&lt;SettlementProsperityModel&gt;)) would add it to
    /// CalculateHearthChange via ExplainedNumber.Add(value, description). The game then applies the value in its
    /// own daily tick, and ApplyContinuous here stops changing Hearth. Only this file and the registration change.
    /// </summary>
    public interface IHearthChannel
    {
        /// <summary>Daily change from a lasting source (project, health). Returns what was applied.</summary>
        float ApplyContinuous(Village village, VillageRecord record, float perDay, string sourceId);

        /// <summary>One-time change (event). Returns what was applied.</summary>
        float ApplyInstant(Village village, VillageRecord record, float delta, string sourceId);
    }

    /// <summary>Current implementation: changes village.Hearth directly, respecting Prosperity.HearthMin/Max.</summary>
    public sealed class DirectHearthChannel : IHearthChannel
    {
        public float ApplyContinuous(Village village, VillageRecord record, float perDay, string sourceId) =>
            Apply(village, record, perDay);

        public float ApplyInstant(Village village, VillageRecord record, float delta, string sourceId) =>
            Apply(village, record, delta);

        private static float Apply(Village village, VillageRecord record, float delta)
        {
            if (village == null || delta == 0f || float.IsNaN(delta) || float.IsInfinity(delta)) return 0f;

            var applied = HearthService.ClampDelta(village.Hearth, delta);
            if (applied == 0f) return 0f;

            village.Hearth += applied;
            if (record != null) record.TotalHearthDelta += applied;

            // Option: direct bonus/penalty on the bound town/castle's Prosperity (on top of the Hearth's natural effect).
            if (StatecraftConfig.Prosperity.TownBonusEnabled && village.Bound?.Town != null)
                village.Bound.Town.Prosperity += applied * StatecraftConfig.Prosperity.TownBonusFactor;

            return applied;
        }
    }

    public static class HearthService
    {
        /// <summary>Active channel. Swapping this instance is the whole migration to a GameModel.</summary>
        public static IHearthChannel Channel { get; set; } = new DirectHearthChannel();

        /// <summary>
        /// Limits only the MOD's change: it never pushes the Hearth above HearthMax nor below HearthMin.
        /// If the Hearth is already outside the range (the game's natural growth), the mod does not "pull it back": it just stops pushing.
        /// </summary>
        public static float ClampDelta(float current, float delta)
        {
            var min = StatecraftConfig.Prosperity.HearthMin;
            var max = StatecraftConfig.Prosperity.HearthMax;
            if (delta > 0) return Math.Max(0f, Math.Min(delta, max - current));
            return -Math.Max(0f, Math.Min(-delta, current - min));
        }
    }
}
