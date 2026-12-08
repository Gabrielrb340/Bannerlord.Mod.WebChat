using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Settlements;
using Statecraft.Api;
using Statecraft.Config;
using Statecraft.Infrastructure;
using Statecraft.State;
using W = Statecraft.Config.StatecraftConfig.WelfareSettings;

namespace Statecraft.Engine
{
    /// <summary>
    /// Optional: how many welfare points (0-100 scale, may be negative) an OPERATING project adds to its village's
    /// infrastructure factor. Separate interface so existing third-party projects keep loading. Without it the
    /// project counts Welfare.DefaultProjectPoints.
    /// </summary>
    public interface IVillageProjectWelfareOptions
    {
        float WelfarePoints { get; }
    }

    /// <summary>Welfare of one village on one day: the index (0-100) and the factors behind it.</summary>
    public readonly struct WelfareSnapshot
    {
        public WelfareSnapshot(int day, float index, float health, float security, float food, float infrastructure, float trauma)
        {
            Day = day;
            Index = index;
            Health = health;
            Security = security;
            Food = food;
            Infrastructure = infrastructure;
            Trauma = trauma;
        }

        public int Day { get; }
        public float Index { get; }
        public float Health { get; }
        public float Security { get; }
        public float Food { get; }
        public float Infrastructure { get; }
        /// <summary>100 = no recent raid/catastrophe, 0 = right now.</summary>
        public float Trauma { get; }

        /// <summary>-1 (index 0) .. 0 (Welfare.Neutral) .. +1 (index 100).</summary>
        public float Signed => Welfare.Signed(Index);
    }

    /// <summary>
    /// Quality of life of the villagers. A weighted index (Welfare.Weight*) of health, security, food, infrastructure
    /// (operating projects) and recent trauma (raids, catastrophes). Above Welfare.Neutral it raises production,
    /// Hearth growth, town loyalty and the notables' relation with the owner; below it, it lowers them (softer).
    /// Cached per village per campaign day: the production patch reads it many times a day.
    /// </summary>
    public static class Welfare
    {
        /// <summary>Key in VillageRecord.LastEventDay for the last day the village was being raided / looted.</summary>
        public const string RaidKey = "raid";
        private const string DisasterKey = "disaster";

        private static readonly Dictionary<string, WelfareSnapshot> Cache = new Dictionary<string, WelfareSnapshot>();

        public static bool Enabled =>
            StatecraftConfig.IsLoaded && StatecraftConfig.General.Enabled && W.Enabled;

        public static WelfareSnapshot Get(Village village)
        {
            var day = (int)Math.Floor(GameAccess.Today);
            var id = village.Settlement.StringId;
            if (Cache.TryGetValue(id, out var cached) && cached.Day == day) return cached;
            var snapshot = Compute(village, day);
            Cache[id] = snapshot;
            return snapshot;
        }

        /// <summary>Clamped to −1..1 around Welfare.Neutral.</summary>
        public static float Signed(float index)
        {
            var neutral = Math.Max(1f, Math.Min(99f, W.Neutral));
            var s = index >= neutral ? (index - neutral) / (100f - neutral) : (index - neutral) / neutral;
            return Math.Max(-1f, Math.Min(1f, s));
        }

        /// <summary>Extra production as a factor (0.11 = +11%). 0 when disabled.</summary>
        public static float ProductionFactor(Village village)
        {
            if (!Enabled || !W.ProductionEnabled || village?.Settlement == null) return 0f;
            var s = Get(village).Signed;
            return s >= 0 ? s * W.MaxProductionBonus : s * W.MaxProductionPenalty;
        }

        /// <summary>Extra Hearth growth as a fraction of the game's own daily change (0.25 = 25% more).</summary>
        public static float HearthFactor(WelfareSnapshot snapshot)
        {
            var s = snapshot.Signed;
            return s >= 0 ? s * W.MaxHearthBonus : s * W.MaxHearthPenalty;
        }

        public static void Invalidate(Village village)
        {
            if (village?.Settlement != null) Cache.Remove(village.Settlement.StringId);
        }

        public static void Reset() => Cache.Clear();

        private static WelfareSnapshot Compute(Village village, int day)
        {
            var state = StatecraftStateBehavior.Current;
            var now = GameAccess.Today;
            var ctx = new VillageEventContext(village, state, now);
            var record = ctx.Record;

            var health = Clamp(ctx.Health);
            var security = Clamp(ctx.EffectiveSecurity);

            var town = village.Bound?.Town;
            var foodGood = Math.Max(1f, W.FoodGoodStock);
            var food = town == null ? 50f : Clamp(town.FoodStocks / foodGood * 100f);

            var infrastructure = 0f;
            if (record != null)
            {
                foreach (var instance in record.Active)
                {
                    if (instance.Status != ProjectStatus.Operating || ActiveEffects.IsSuspended(instance)) continue;
                    var project = VillageProjectRegistry.Get(instance.ProjectId);
                    if (project == null) continue;
                    infrastructure += project is IVillageProjectWelfareOptions w ? w.WelfarePoints : W.DefaultProjectPoints;
                }
            }
            infrastructure = Clamp(infrastructure);

            var trauma = 100f;
            if (village.VillageState != Village.VillageStates.Normal) trauma = 0f;
            else if (record != null)
            {
                var traumaDays = Math.Max(1, TimeScale.Days(W.TraumaDays));
                var raid = Recent(record, RaidKey, now, traumaDays);
                var disaster = Recent(record, DisasterKey, now, traumaDays) * W.DisasterTraumaFactor;
                trauma = Clamp(100f - 100f * Math.Max(raid, disaster));
            }

            var weights = new[] { W.WeightHealth, W.WeightSecurity, W.WeightFood, W.WeightInfrastructure, W.WeightTrauma };
            var values = new[] { health, security, food, infrastructure, trauma };
            var total = weights.Sum(w => Math.Max(0f, w));
            var index = total <= 0 ? W.Neutral : values.Select((v, i) => v * Math.Max(0f, weights[i])).Sum() / total;

            return new WelfareSnapshot(day, Clamp(index), health, security, food, infrastructure, trauma);
        }

        /// <summary>1 = it happened today, fading linearly to 0 after <paramref name="days"/>.</summary>
        private static float Recent(VillageRecord record, string key, double now, int days)
        {
            if (!record.LastEventDay.TryGetValue(key, out var last)) return 0f;
            return Math.Max(0f, 1f - (float)((now - last) / days));
        }

        private static float Clamp(float v) => float.IsNaN(v) ? 0f : Math.Max(0f, Math.Min(100f, v));
    }

    /// <summary>
    /// Daily welfare effects that need no patch: Hearth growth (a share of the game's own daily change, through
    /// HearthService), bound town loyalty, and every Welfare.RelationIntervalDays the notables' relation with the owner.
    /// Production is the Harmony patch (Integration/WelfarePatches), which reads the same cached index.
    /// </summary>
    public sealed class WelfareBehavior : CampaignBehaviorBase
    {
        public override void RegisterEvents()
        {
            CampaignEvents.DailyTickSettlementEvent.AddNonSerializedListener(this, OnDailyTickSettlement);
        }

        public override void SyncData(IDataStore dataStore) { }

        private static void OnDailyTickSettlement(Settlement settlement)
        {
            if (settlement?.IsVillage != true || !Welfare.Enabled) return;
            try
            {
                Tick(settlement.Village);
            }
            catch (Exception ex)
            {
                ModLog.Error($"Welfare: daily tick failed for {settlement.Name}.", ex);
            }
        }

        private static void Tick(Village village)
        {
            var state = StatecraftStateBehavior.Current;
            if (state == null) return;
            var now = GameAccess.Today;
            var id = village.Settlement.StringId;

            // Remember raids: they are the biggest trauma. Only raided villages get a record because of this.
            if (village.VillageState != Village.VillageStates.Normal)
            {
                state.GetOrCreate(id).LastEventDay[Welfare.RaidKey] = now;
                Welfare.Invalidate(village);
                return; // the game already handles a raided village; no growth/loyalty effect while it lasts
            }

            var snapshot = Welfare.Get(village);
            var s = snapshot.Signed;
            if (s == 0f) return;
            var record = state.Find(id);

            // Hearth: a share of the game's own daily change. Growing village grows faster; shrinking one shrinks slower.
            var natural = Campaign.Current.Models.SettlementProsperityModel.CalculateHearthChange(village, false).ResultNumber;
            var extra = Math.Abs(natural) * Welfare.HearthFactor(snapshot);
            if (extra != 0f) HearthService.Channel.ApplyContinuous(village, record, extra, "welfare");

            // Loyalty of the bound town (each of its villages contributes).
            var town = village.Bound?.Town;
            if (town != null && W.LoyaltyPerWeekAtMax != 0f)
                town.Loyalty += TimeScale.PerDay(W.LoyaltyPerWeekAtMax) * s;

            // Notables: satisfied villagers like their lord; neglected ones resent him.
            var interval = TimeScale.Days(W.RelationIntervalDays);
            if (interval <= 0 || W.RelationChange <= 0) return;
            if (((int)Math.Floor(now) + StableHash(id)) % interval != 0) return;
            var delta = snapshot.Index >= W.RelationHigh ? W.RelationChange : snapshot.Index <= W.RelationLow ? -W.RelationChange : 0;
            var owner = village.Settlement.OwnerClan?.Leader;
            if (delta == 0 || owner == null || !owner.IsAlive) return;
            foreach (var notable in village.Settlement.Notables.ToList())
            {
                if (notable == null || !notable.IsAlive || notable == owner) continue;
                ChangeRelationAction.ApplyRelationChangeBetweenHeroes(notable, owner, delta, false);
            }
            ModLog.Debug($"Welfare: {village.Name} index {snapshot.Index:0} -> notables {delta:+0;-0} relation with {owner.Name}.");
        }

        private static int StableHash(string s)
        {
            unchecked
            {
                var h = 2166136261u;
                foreach (var c in s) h = (h ^ c) * 16777619u;
                return (int)(h & 0x7FFFFFFF);
            }
        }
    }
}
