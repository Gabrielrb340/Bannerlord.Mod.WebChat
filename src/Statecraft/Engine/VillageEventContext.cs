using System;
using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using Statecraft.Api;
using Statecraft.Config;
using Statecraft.State;

namespace Statecraft.Engine
{
    /// <summary>
    /// Implementation of IVillageEventContext. One per village per day, reused across the events rolled that day.
    /// Expensive values (nearby bandits, project effects) are computed lazily and only once.
    /// The village record is created only if something is actually changed (villages with no history stay out of the save).
    /// </summary>
    internal sealed class VillageEventContext : IVillageEventContext
    {
        private readonly StatecraftState _state;
        private readonly double _now;
        private List<ActiveEffect> _effects;
        private int? _nearbyBandits;
        private float? _security;

        public VillageEventContext(Village village, StatecraftState state, double now)
        {
            Village = village;
            _state = state;
            _now = now;
            Record = state.Find(village.Settlement.StringId);
            Season = CampaignTime.Now.GetSeasonOfYear;
        }

        public Village Village { get; }
        public IVillageEvent Event { get; set; }
        public CampaignTime.Seasons Season { get; }

        /// <summary>Null until the first change (or if the village already had data).</summary>
        public VillageRecord Record { get; private set; }

        private List<ActiveEffect> Effects => _effects ?? (_effects = ActiveEffects.For(Record, _now));

        public float EffectiveSecurity
        {
            get
            {
                if (_security == null)
                {
                    var townSecurity = Village.Bound?.Town?.Security ?? 0f;
                    _security = Math.Max(0f, Math.Min(100f, townSecurity + ActiveEffects.Sum(Effects, EffectKind.SecurityFlat)));
                }
                return _security.Value;
            }
        }

        public int NearbyBanditParties
        {
            get
            {
                if (_nearbyBandits == null)
                {
                    var radius = StatecraftConfig.Risks.BanditNearbyRadius;
                    var radiusSq = radius * radius;
                    var position = Village.Settlement.GetPosition2D;
                    var count = 0;
                    foreach (var party in MobileParty.AllBanditParties)
                        if (party.IsActive && party.GetPosition2D.DistanceSquared(position) <= radiusSq) count++;
                    _nearbyBandits = count;
                }
                return _nearbyBandits.Value;
            }
        }

        public float Health => Record?.Health ?? 100f;

        public float GetMitigation(string tag) => ActiveEffects.Mitigation(Effects, tag);
        public float GetExtraRisk(string tag) => ActiveEffects.ExtraRisk(Effects, tag);
        public float GetParameter(string parameterId) => VillageEventRegistry.GetParameter(Event?.Id, parameterId);

        /// <summary>Strongest mitigation among the current event's tags (they do not add up across tags).</summary>
        private float EventMitigation()
        {
            float best = 0;
            if (Event?.Tags == null) return 0;
            foreach (var tag in Event.Tags) best = Math.Max(best, GetMitigation(tag));
            return best;
        }

        public float ChangeHearth(float delta)
        {
            if (delta == 0f) return 0f;
            if (delta < 0) delta *= 1f - EventMitigation();
            EnsureRecord();
            return HearthService.Channel.ApplyInstant(Village, Record, delta, Event?.Id);
        }

        public void ChangeHealth(float delta)
        {
            if (delta == 0f) return;
            if (delta < 0) delta *= 1f - EventMitigation();
            EnsureRecord();
            Record.Health = Math.Max(0f, Math.Min(100f, Record.Health + delta));
        }

        public VillageRecord EnsureRecord() => Record ?? (Record = _state.GetOrCreate(Village.Settlement.StringId));
    }
}
