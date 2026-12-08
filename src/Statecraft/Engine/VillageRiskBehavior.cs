using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Localization;
using Statecraft.Api;
using Statecraft.Config;
using Statecraft.Events;
using Statecraft.Infrastructure;
using Statecraft.State;

namespace Statecraft.Engine
{
    /// <summary>
    /// Rolls the events (risks and opportunities) once per day per village.
    ///  - Independent events (cold, bandits, generic, third-party C#): each with its own chance and cooldown.
    ///  - Catastrophes (handler "disaster"): ONE base draw per day (Risk.Disaster.DailyChance) and, if it hits, the
    ///    type is drawn weighted by Event.{id}.ChanceMultiplier. If it misses, each catastrophe can still happen through
    ///    the extra risk the projects add (DisasterRisk, e.g. a mine → "accident"). Shared cooldown: "disaster".
    /// Villages being raided/looted are skipped (they already suffer the vanilla effect).
    /// </summary>
    public sealed class VillageRiskBehavior : CampaignBehaviorBase
    {
        private const string DisasterCooldownKey = "disaster";

        private static int _cachedDay = -1;
        private static List<IVillageEvent> _cachedEvents = new List<IVillageEvent>();

        public VillageRiskBehavior() : base("VillageInvest_Risks") { }

        public override void RegisterEvents()
        {
            CampaignEvents.DailyTickSettlementEvent.AddNonSerializedListener(this, OnDailyTickSettlement);
        }

        public override void SyncData(IDataStore dataStore) { }

        private static void OnDailyTickSettlement(Settlement settlement)
        {
            if (!settlement.IsVillage || !StatecraftConfig.General.Enabled) return;
            var state = StatecraftStateBehavior.Current;
            if (state == null) return;
            if (!StatecraftConfig.Risks.AffectAllVillages && state.Find(settlement.StringId) == null) return;
            if (settlement.Village.VillageState != Village.VillageStates.Normal) return;

            try
            {
                RollVillage(settlement.Village, state, GameAccess.Today);
                ActivityTracker.Count(ActivityTracker.RiskTick);
            }
            catch (Exception ex)
            {
                ModLog.Error($"Risks: failure processing {settlement.Name}.", ex);
            }
        }

        internal static void RollVillage(Village village, StatecraftState state, double now)
        {
            var ctx = new VillageEventContext(village, state, now);
            var pool = new List<DataVillageEvent>();

            foreach (var ev in EventsForToday(now))
            {
                if (ev is DataVillageEvent data && data.Handler == EventHandlerKind.Disaster)
                {
                    pool.Add(data);
                    continue;
                }
                ctx.Event = ev;
                if (IsOnCooldown(ctx, ev, now)) continue;

                // Chances are written per day of the 84-day reference year; TimeScale keeps the expected count per mod year.
                var chance = TimeScale.Chance(Math.Min(1f, SafeChance(ev, ctx) * StatecraftConfig.Events.ChanceMultiplier(ev.Id)));
                if (chance > 0 && MBRandom.RandomFloat < chance) Fire(ev, ctx, now);
            }

            RollDisasters(pool, ctx, now);
        }

        private static void RollDisasters(List<DataVillageEvent> pool, VillageEventContext ctx, double now)
        {
            var disaster = StatecraftConfig.Risks.Disaster;
            if (!disaster.Enabled || pool.Count == 0) return;
            if (ctx.Record != null && ctx.Record.LastEventDay.TryGetValue(DisasterCooldownKey, out var last) && now - last < TimeScale.Days(disaster.CooldownDays)) return;

            // 1) Base draw: is there a catastrophe today? If so, which one (by weight).
            if (MBRandom.RandomFloat < TimeScale.Chance(disaster.DailyChance * disaster.Intensity))
            {
                var candidates = pool.Where(d => d.InBasePool).Select(d => (ev: d, w: StatecraftConfig.Events.ChanceMultiplier(d.Id))).Where(x => x.w > 0).ToList();
                var total = candidates.Sum(x => x.w);
                if (total > 0)
                {
                    var pick = MBRandom.RandomFloat * total;
                    foreach (var (ev, w) in candidates)
                    {
                        pick -= w;
                        if (pick > 0) continue;
                        ctx.Event = ev;
                        Fire(ev, ctx, now);
                        return;
                    }
                }
            }

            // 2) Risk induced by projects (DisasterRisk by tag): only those, without a base draw.
            foreach (var ev in pool)
            {
                ctx.Event = ev;
                var extra = ev.Tags.Select(ctx.GetExtraRisk).DefaultIfEmpty(0f).Max();
                if (extra <= 0) continue;
                if (MBRandom.RandomFloat < TimeScale.Chance(Math.Min(1f, extra * disaster.Intensity * StatecraftConfig.Events.ChanceMultiplier(ev.Id))))
                {
                    Fire(ev, ctx, now);
                    return;
                }
            }
        }

        internal static void Fire(IVillageEvent ev, VillageEventContext ctx, double now)
        {
            ctx.Event = ev;
            TextObject message = null;
            try
            {
                message = ev.Apply(ctx);
            }
            catch (Exception ex)
            {
                ModLog.Error($"Event '{ev.Id}' threw in Apply.", ex);
                VillageEventRegistry.DisableForSession(ev.Id, "exception in Apply: " + ex.Message);
                return;
            }

            var record = ctx.EnsureRecord();
            record.LastEventDay[CooldownKey(ev)] = now;
            ModLog.Debug($"Event '{ev.Id}' in {ctx.Village.Name}: Hearth {ctx.Village.Hearth:0}, health {record.Health:0}.");
            ActivityTracker.Record(ActivityTracker.Event, $"{ev.Id} in {ctx.Village.Name} (Hearth now {ctx.Village.Hearth:0}, health {record.Health:0})");
            StatecraftEvents.RaiseEventFired(ctx.Village, ev);
            if (message != null && GameAccess.IsPlayerRelated(ctx.Village))
                GameAccess.Notify(message, positive: ev.Kind == VillageEventKind.Opportunity);
        }

        private static bool IsOnCooldown(VillageEventContext ctx, IVillageEvent ev, double now)
        {
            if (ctx.Record == null || !ctx.Record.LastEventDay.TryGetValue(CooldownKey(ev), out var last)) return false;
            return now - last < TimeScale.Days(CooldownDays(ev, ctx));
        }

        private static string CooldownKey(IVillageEvent ev) =>
            ev is DataVillageEvent d && d.Handler == EventHandlerKind.Disaster ? DisasterCooldownKey : ev.Id;

        private static int CooldownDays(IVillageEvent ev, VillageEventContext ctx)
        {
            if (!(ev is DataVillageEvent d)) return 0;
            switch (d.Handler)
            {
                case EventHandlerKind.Cold: return StatecraftConfig.Risks.Cold.CooldownDays;
                case EventHandlerKind.Bandits: return StatecraftConfig.Risks.Bandits.CooldownDays;
                case EventHandlerKind.Disaster: return StatecraftConfig.Risks.Disaster.CooldownDays;
                default: return d.GenericCooldownDays(ctx);
            }
        }

        private static float SafeChance(IVillageEvent ev, VillageEventContext ctx)
        {
            try
            {
                var chance = ev.GetDailyChance(ctx);
                return float.IsNaN(chance) || chance < 0 ? 0f : chance;
            }
            catch (Exception ex)
            {
                ModLog.Error($"Event '{ev.Id}' threw in GetDailyChance.", ex);
                VillageEventRegistry.DisableForSession(ev.Id, "exception in GetDailyChance: " + ex.Message);
                return 0f;
            }
        }

        /// <summary>List of available events, rebuilt once per day (avoids reading the registry + config ~200×/day).</summary>
        private static List<IVillageEvent> EventsForToday(double now)
        {
            var day = (int)Math.Floor(now);
            if (day != _cachedDay)
            {
                _cachedEvents = VillageEventRegistry.Available.ToList();
                _cachedDay = day;
            }
            return _cachedEvents;
        }

        internal static void InvalidateCache() => _cachedDay = -1;
    }
}
