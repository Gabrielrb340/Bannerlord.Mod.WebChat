using System;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using Statecraft.Api;
using Statecraft.Config;
using Statecraft.Infrastructure;
using Statecraft.State;

namespace Statecraft.Engine
{
    /// <summary>
    /// Writes VillageRecord.Log: who invested, who raided, who let a project's upkeep go unpaid, and village events.
    /// Only the last Dossier.MaxEntries per village are kept. Benefactors/wrongdoers are derived from this log,
    /// so an old deed is "forgotten" once it falls out of the window.
    /// </summary>
    public static class VillageLog
    {
        /// <summary>Accumulator flag on a ProjectInstance: 1 while its upkeep is unpaid (logs only the transition).</summary>
        public const string UnpaidKey = "unpaidNow";

        private static bool _subscribed;

        public static void Initialize()
        {
            if (_subscribed) return;
            StatecraftEvents.ProjectStarted += (v, c, p, i) => Add(v, new VillageLogEntry
            {
                Kind = VillageLogKind.Invest, HeroId = c?.Leader?.StringId, ClanId = c?.StringId, Subject = p.Id, Gold = i.PaidGold,
            });
            StatecraftEvents.ProjectCompleted += (v, c, p, i) => Add(v, new VillageLogEntry
            {
                Kind = VillageLogKind.Completed, HeroId = c?.Leader?.StringId, ClanId = c?.StringId, Subject = p.Id,
            });
            StatecraftEvents.EventFired += (v, ev) => Add(v, new VillageLogEntry
            {
                Kind = VillageLogKind.Event, Subject = ev.Id, Positive = ev.Kind == VillageEventKind.Opportunity,
            });
            _subscribed = true;
        }

        public static void Unpaid(Village village, VillageRecord record, ProjectInstance instance)
        {
            var clan = GameAccess.FindClan(instance.InvestorClanId);
            AddTo(record, new VillageLogEntry
            {
                Kind = VillageLogKind.Unpaid, HeroId = clan?.Leader?.StringId ?? instance.InvestorHeroId, ClanId = instance.InvestorClanId, Subject = instance.ProjectId,
            });
        }

        internal static void Raid(Village village, MobileParty raider)
        {
            var hero = raider?.LeaderHero;
            var clan = hero?.Clan ?? raider?.ActualClan;
            Add(village, new VillageLogEntry
            {
                Kind = VillageLogKind.Raid, HeroId = hero?.StringId, ClanId = clan?.StringId,
                Name = hero == null && clan == null ? raider?.Name?.ToString() : null,
            });
        }

        private static void Add(Village village, VillageLogEntry entry)
        {
            var state = StatecraftStateBehavior.Current;
            if (state == null || village?.Settlement == null) return;
            AddTo(state.GetOrCreate(village.Settlement.StringId), entry);
        }

        private static void AddTo(VillageRecord record, VillageLogEntry entry)
        {
            if (record == null || !StatecraftConfig.IsLoaded) return;
            entry.Day = GameAccess.Today;
            record.AddLog(entry, StatecraftConfig.Dossier.MaxEntries);
        }
    }

    /// <summary>Raids come from the game: VillageStateChanged carries the raiding party.</summary>
    public sealed class VillageLogBehavior : CampaignBehaviorBase
    {
        public override void RegisterEvents()
        {
            CampaignEvents.VillageStateChanged.AddNonSerializedListener(this, OnVillageStateChanged);
        }

        public override void SyncData(IDataStore dataStore) { }

        private static void OnVillageStateChanged(Village village, Village.VillageStates oldState, Village.VillageStates newState, MobileParty raider)
        {
            try
            {
                if (newState != Village.VillageStates.Looted || oldState == Village.VillageStates.Looted) return;
                if (!StatecraftConfig.IsLoaded || !StatecraftConfig.General.Enabled) return;
                VillageLog.Raid(village, raider);
            }
            catch (Exception ex)
            {
                ModLog.Error("VillageLog: failed to record a raid.", ex);
            }
        }
    }
}
