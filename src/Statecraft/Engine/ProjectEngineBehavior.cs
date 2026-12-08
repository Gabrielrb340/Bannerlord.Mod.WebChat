using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Localization;
using Statecraft.Api;
using Statecraft.Config;
using Statecraft.Infrastructure;
using Statecraft.Projects;
using Statecraft.State;

namespace Statecraft.Engine
{
    /// <summary>
    /// Daily engine for the projects. Runs on DailyTickSettlementEvent (once per settlement per day; the game
    /// spreads settlements across the day) and only touches villages that HAVE a record in the state.
    ///
    /// Per project:
    ///   Building  → on reaching CompleteDay becomes Operating; OnComplete; RenownOnComplete.
    ///   Operating → every day: *PerWeek effects (÷7), the OnDailyTick hook.
    ///               every "period" (Return.Frequency: 1 or 7 days): upkeep (negative gold/influence) and
    ///               gold return with diminishing returns: ProjectEconomics.PayoutPerWeek (−Return.DecayPerYear per mod year).
    ///               Ends (Finished) when the gain's duration runs out or the return falls below Return.MinPayout.
    /// Nothing is persisted here: everything lives in StatecraftState (this behavior's SyncData is empty).
    /// </summary>
    public sealed class ProjectEngineBehavior : CampaignBehaviorBase
    {
        private const string UpkeepGoldKey = "upkeepGold";
        private const string PayoutKey = "payout";
        private const string InfluenceKey = "influence";

        public ProjectEngineBehavior() : base("VillageInvest_ProjectEngine") { }

        public override void RegisterEvents()
        {
            CampaignEvents.DailyTickSettlementEvent.AddNonSerializedListener(this, OnDailyTickSettlement);
        }

        public override void SyncData(IDataStore dataStore) { }

        private static void OnDailyTickSettlement(Settlement settlement)
        {
            if (!settlement.IsVillage || !StatecraftConfig.General.Enabled) return;
            var record = StatecraftStateBehavior.Current?.Find(settlement.StringId);
            if (record == null) return;

            try
            {
                ProcessVillage(settlement.Village, record, GameAccess.Today);
                ActivityTracker.Count(ActivityTracker.EngineTick);
            }
            catch (Exception ex)
            {
                // A failure in one village must not stop the tick of the others (nor the game).
                ModLog.Error($"Engine: failure processing {settlement.Name}.", ex);
            }
        }

        internal static void ProcessVillage(Village village, VillageRecord record, double now)
        {
            var raided = village.VillageState != Village.VillageStates.Normal;
            var pauseWhenRaided = StatecraftConfig.Projects.PauseWhenRaided;

            foreach (var instance in record.Active.ToList())
            {
                if (instance.Status == ProjectStatus.Orphaned) continue;
                var project = VillageProjectRegistry.Get(instance.ProjectId);
                if (project == null) continue; // becomes Orphaned when the session starts

                if (instance.Status == ProjectStatus.Building)
                {
                    if (now < instance.CompleteDay) continue;
                    Complete(village, instance, project);
                }

                if (instance.Status != ProjectStatus.Operating) continue;

                ProcessPeriod(village, record, instance, project, now);
                if (instance.Status != ProjectStatus.Operating) continue; // may have finished in the period

                if (!(raided && pauseWhenRaided))
                    ApplyDailyEffects(village, record, instance, project, now);

                if (!VillageProjectRegistry.IsDisabledForSession(project.Id))
                    ProjectHooks.Run(project, "OnDailyTick", () => project.OnDailyTick(village));

                if (instance.GainEndDay > 0 && now >= instance.GainEndDay)
                    Finish(village, record, instance, project, "duration");
            }

            ApplyHealth(village, record);
        }

        private static void Complete(Village village, ProjectInstance instance, IVillageProject project)
        {
            instance.Status = ProjectStatus.Operating;
            var clan = GameAccess.FindClan(instance.InvestorClanId);

            if (!VillageProjectRegistry.IsDisabledForSession(project.Id))
                ProjectHooks.Run(project, "OnComplete", () => project.OnComplete(village, clan));

            // One-time effects on completion.
            foreach (var m in (project.PositiveBonuses ?? Array.Empty<ProjectModifier>()).Where(m => m?.Kind == EffectKind.RenownOnComplete))
                GameAccess.AddRenown(clan, Projects.ProjectEconomics.GetModifierAmount(project, m));
            if (project.Gain.Kind == EffectKind.RenownOnComplete) GameAccess.AddRenown(clan, instance.GainAmountAtStart);

            ModLog.Info($"Engine: '{project.Id}' completed in {village.Name}.");
            ActivityTracker.Record(ActivityTracker.Completed, $"{project.Id} completed in {village.Name}");
            StatecraftEvents.RaiseProjectCompleted(village, clan, project, instance);
            if (GameAccess.IsPlayerRelated(village, instance))
                GameAccess.Notify(new TextObject("{=vi_n_done}{PROJECT} concluído em {VILLAGE}.")
                    .SetTextVariable("PROJECT", project.Name).SetTextVariable("VILLAGE", village.Name), positive: true);
        }

        /// <summary>Upkeep and gold return, once per period (Return.Frequency).</summary>
        private static void ProcessPeriod(Village village, VillageRecord record, ProjectInstance instance, IVillageProject project, double now)
        {
            var periodDays = ProjectEconomics.PayoutPeriodDays;
            var lastProcessed = Math.Max(instance.LastPayoutDay, instance.CompleteDay);
            if (now - lastProcessed < periodDays) return;
            instance.LastPayoutDay = lastProcessed + periodDays;
            var fractionOfWeek = periodDays / 7f;

            var effects = ActiveEffects.For(record, now).Where(e => e.Instance == instance).ToList();

            // 1) Upkeep (harmful effects in gold/influence). Unpaid + UnpaidUpkeepSuspends → beneficial effects suspended this period.
            // Amounts in the XML are per week of the 84-day reference year; TimeScale keeps the total per mod year.
            var upkeepGold = TimeScale.PerWeek(-effects.Where(e => e.Kind == EffectKind.GoldPerWeek && !e.IsBeneficial).Sum(e => e.Amount)) * fractionOfWeek;
            var upkeepInfluence = TimeScale.PerWeek(-effects.Where(e => e.Kind == EffectKind.InfluencePerWeek && !e.IsBeneficial).Sum(e => e.Amount)) * fractionOfWeek;
            var paid = true;
            var payer = GameAccess.UpkeepPayer(village, instance);
            var goldDue = TakeWhole(instance, UpkeepGoldKey, upkeepGold);
            if (goldDue > 0) paid &= GameAccess.ChangeGold(payer, -goldDue);
            if (upkeepInfluence > 0) paid &= GameAccess.ChangeInfluence(payer?.Clan, -upkeepInfluence);

            var suspend = !paid && StatecraftConfig.Projects.UnpaidUpkeepSuspends;
            instance.Accumulators[ActiveEffects.SuspendedKey] = suspend ? 1f : 0f;
            var wasUnpaid = instance.Accumulators.TryGetValue(VillageLog.UnpaidKey, out var u) && u > 0f;
            instance.Accumulators[VillageLog.UnpaidKey] = paid ? 0f : 1f;
            if (!paid && !wasUnpaid) VillageLog.Unpaid(village, record, instance);
            if (!paid)
            {
                ModLog.Debug($"Engine: unpaid upkeep for '{project.Id}' in {village.Name}{(suspend ? "; effects suspended" : "")}.");
                ActivityTracker.Record(ActivityTracker.Unpaid, $"upkeep of {project.Id} in {village.Name} unpaid{(suspend ? " (suspended)" : "")}");
                if (GameAccess.IsPlayerRelated(village, instance))
                    GameAccess.Notify(new TextObject("{=vi_n_unpaid}Manutenção de {PROJECT} em {VILLAGE} não foi paga.")
                        .SetTextVariable("PROJECT", project.Name).SetTextVariable("VILLAGE", village.Name), positive: false);
            }
            if (suspend) return;

            // 2) Gold return with diminishing returns (main gain GoldPerWeek).
            if (project.Gain.Kind == EffectKind.GoldPerWeek && now >= instance.GainStartDay)
            {
                var yearsPaid = instance.PayoutsMade * periodDays / (double)TimeScale.DaysPerYear;
                var weekly = ProjectEconomics.PayoutPerWeek(instance.GainAmountAtStart, yearsPaid);
                if (weekly < StatecraftConfig.Returns.MinPayout)
                {
                    Finish(village, record, instance, project, "returns exhausted");
                    return;
                }
                var amount = TakeWhole(instance, PayoutKey, weekly * fractionOfWeek);
                var recipient = GameAccess.ReturnRecipient(village, instance);
                if (amount > 0 && recipient != null)
                {
                    GameAccess.ChangeGold(recipient, amount);
                    instance.TotalReturnedGold += amount;
                    ActivityTracker.Record(ActivityTracker.Payout, $"{project.Id} in {village.Name} paid {amount}g to {recipient.Name} (payout #{instance.PayoutsMade + 1})", amount);
                    if (recipient == Hero.MainHero && periodDays >= 7)
                        GameAccess.Notify(new TextObject("{=vi_n_payout}{PROJECT} em {VILLAGE} rendeu {GOLD} de ouro.")
                            .SetTextVariable("PROJECT", project.Name).SetTextVariable("VILLAGE", village.Name).SetTextVariable("GOLD", amount), positive: true);
                }
                instance.PayoutsMade++;
            }

            // 3) Beneficial gold modifiers (rare, e.g. third-party) are paid in the same period, without decay.
            var bonusGold = TimeScale.PerWeek(effects.Where(e => e.Kind == EffectKind.GoldPerWeek && e.IsBeneficial && !e.IsGain).Sum(e => e.Amount)) * fractionOfWeek;
            var bonusDue = TakeWhole(instance, PayoutKey + "Bonus", bonusGold);
            if (bonusDue > 0) GameAccess.ChangeGold(GameAccess.ReturnRecipient(village, instance), bonusDue);
        }

        /// <summary>*PerWeek effects (except gold, handled per period) applied as 1/7 per day.</summary>
        private static void ApplyDailyEffects(Village village, VillageRecord record, ProjectInstance instance, IVillageProject project, double now)
        {
            var town = village.Bound?.Town;
            foreach (var e in ActiveEffects.For(record, now))
            {
                if (e.Instance != instance) continue;
                var perDay = TimeScale.PerDay(e.Amount);
                switch (e.Kind)
                {
                    case EffectKind.HearthPerWeek:
                        HearthService.Channel.ApplyContinuous(village, record, perDay, project.Id);
                        break;
                    case EffectKind.ProsperityPerWeek:
                        if (town != null) town.Prosperity += perDay;
                        break;
                    case EffectKind.LoyaltyPerWeek:
                        if (town != null) town.Loyalty += perDay;
                        break;
                    case EffectKind.FoodPerWeek:
                        if (town != null) town.FoodStocks += perDay;
                        break;
                    case EffectKind.MilitiaPerWeek:
                        if (village.Bound != null) village.Bound.Militia += perDay;
                        break;
                    case EffectKind.InfluencePerWeek:
                        if (e.IsBeneficial)
                        {
                            var influence = TakeFraction(instance, InfluenceKey, perDay);
                            if (influence > 0) GameAccess.ChangeInfluence(GameAccess.FindClan(instance.InvestorClanId), influence);
                        }
                        break;
                }
            }
        }

        /// <summary>
        /// Village health: recovers every day; while below 100 it pulls the Hearth down
        /// (Prosperity.LowHealthHearthPenalty × missing fraction).
        /// </summary>
        private static void ApplyHealth(Village village, VillageRecord record)
        {
            if (record.Health < 100f)
            {
                var missing = (100f - record.Health) / 100f;
                var penalty = StatecraftConfig.Prosperity.LowHealthHearthPenalty * missing / TimeScale.YearFactor;
                if (penalty > 0) HearthService.Channel.ApplyContinuous(village, record, -penalty, "health");
                record.Health = Math.Min(100f, record.Health + StatecraftConfig.Prosperity.HealthRecoveryPerDay / TimeScale.YearFactor);
            }
        }

        private static void Finish(Village village, VillageRecord record, ProjectInstance instance, IVillageProject project, string reason)
        {
            instance.Status = ProjectStatus.Finished;
            instance.EndDay = GameAccess.Today;
            instance.EndReason = reason;
            record.Active.Remove(instance);
            record.Completed.Add(instance);
            ModLog.Info($"Engine: '{project.Id}' finished in {village.Name} ({reason}); returned {instance.TotalReturnedGold}g over {instance.PayoutsMade} payouts.");
            ActivityTracker.Record(ActivityTracker.Finished, $"{project.Id} finished in {village.Name} ({reason}), returned {instance.TotalReturnedGold}g total");
            if (GameAccess.IsPlayerRelated(village, instance))
                GameAccess.Notify(new TextObject("{=vi_n_finished}{PROJECT} em {VILLAGE} encerrou seu ciclo.")
                    .SetTextVariable("PROJECT", project.Name).SetTextVariable("VILLAGE", village.Name), positive: false);
        }

        /// <summary>Accumulates fractions and returns only the WHOLE part (gold is int); the rest carries over to the next one.</summary>
        private static int TakeWhole(ProjectInstance instance, string key, float amount)
        {
            if (amount <= 0) return 0;
            instance.Accumulators.TryGetValue(key, out var acc);
            acc += amount;
            var whole = (int)Math.Floor(acc);
            instance.Accumulators[key] = acc - whole;
            return whole;
        }

        /// <summary>Same as TakeWhole, at 0.1 resolution (influence accepts decimals but tiny values are noise).</summary>
        private static float TakeFraction(ProjectInstance instance, string key, float amount)
        {
            if (amount <= 0) return 0;
            instance.Accumulators.TryGetValue(key, out var acc);
            acc += amount;
            var take = (float)Math.Floor(acc * 10f) / 10f;
            instance.Accumulators[key] = acc - take;
            return take;
        }
    }
}
