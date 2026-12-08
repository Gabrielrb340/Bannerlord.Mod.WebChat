using System;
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
    public enum InvestBlockReason
    {
        None,
        ModDisabled,
        NoCampaign,
        ProjectUnavailable,
        NotOwnVillage,
        LimitReached,
        AlreadyActive,
        AlreadyBuilt,
        NotEnoughGold,
        NotEnoughInfluence,
        RefusedByProject,
        VillageRaided,
        RepeatCooldown,
        TerrainMissing
    }

    public readonly struct InvestCheck
    {
        public InvestCheck(InvestBlockReason reason, ProjectEconomics.Price price)
        {
            Reason = reason;
            Price = price;
        }

        public InvestBlockReason Reason { get; }
        public ProjectEconomics.Price Price { get; }
        public bool CanInvest => Reason == InvestBlockReason.None;
    }

    /// <summary>
    /// SINGLE entry point for starting a project: used by the player's screen (step 6), by the lords' AI (step 4)
    /// and by the console. Validates everything, charges, creates the instance and calls the OnStart hook.
    /// </summary>
    public static class InvestmentService
    {
        public static InvestCheck Check(Village village, Clan clan, IVillageProject project)
        {
            var price = project != null ? ProjectEconomics.GetPrice(project) : default;

            var state = StatecraftStateBehavior.Current;
            if (state == null) return new InvestCheck(InvestBlockReason.NoCampaign, price);
            if (!StatecraftConfig.General.Enabled) return new InvestCheck(InvestBlockReason.ModDisabled, price);
            if (project == null || village == null || clan == null || !VillageProjectRegistry.IsAvailable(project.Id))
                return new InvestCheck(InvestBlockReason.ProjectUnavailable, price);
            if (village.Settlement.OwnerClan != clan && !StatecraftConfig.Projects.AllowForeignVillages)
                return new InvestCheck(InvestBlockReason.NotOwnVillage, price);
            if (village.VillageState != Village.VillageStates.Normal)
                return new InvestCheck(InvestBlockReason.VillageRaided, price);
            if (project is IVillageProjectTerrainOptions terrain && !VillageTerrain.HasAny(village, terrain.RequiredTerrain))
                return new InvestCheck(InvestBlockReason.TerrainMissing, price);

            var record = state.Find(village.Settlement.StringId);
            if (record != null)
            {
                if (record.HasActive(project.Id)) return new InvestCheck(InvestBlockReason.AlreadyActive, price);
                var repeatable = project is IVillageProjectOptions o && o.Repeatable;
                if (!repeatable && record.HasEverBuilt(project.Id)) return new InvestCheck(InvestBlockReason.AlreadyBuilt, price);
                if (repeatable && RepeatDaysLeft(record, project) > 0) return new InvestCheck(InvestBlockReason.RepeatCooldown, price);
                var activeCount = record.Active.Count(p => p.Status != ProjectStatus.Orphaned);
                if (activeCount >= StatecraftConfig.Projects.MaxActivePerVillage) return new InvestCheck(InvestBlockReason.LimitReached, price);
            }

            var payer = clan.Leader;
            if (price.Gold > 0 && (payer == null || payer.Gold < price.Gold)) return new InvestCheck(InvestBlockReason.NotEnoughGold, price);
            if (price.Influence > 0 && clan.Influence < price.Influence) return new InvestCheck(InvestBlockReason.NotEnoughInfluence, price);

            if (!SafeIsAvailable(project, village, clan)) return new InvestCheck(InvestBlockReason.RefusedByProject, price);
            return new InvestCheck(InvestBlockReason.None, price);
        }

        /// <summary>Starts the project paid for by <paramref name="clan"/> (its leader pays). Returns the instance, or null if blocked.</summary>
        public static ProjectInstance TryInvest(Village village, Clan clan, IVillageProject project, out InvestCheck check)
        {
            check = Check(village, clan, project);
            if (!check.CanInvest)
            {
                ModLog.Debug($"Invest blocked: {project?.Id} in {village?.Name} by {clan?.Name}: {check.Reason}");
                return null;
            }

            var price = check.Price;
            // Charge first; if either part fails (concurrent change), refund what was charged.
            if (!GameAccess.ChangeGold(clan.Leader, -price.Gold))
            {
                check = new InvestCheck(InvestBlockReason.NotEnoughGold, price);
                return null;
            }
            if (!GameAccess.ChangeInfluence(clan, -price.Influence))
            {
                GameAccess.ChangeGold(clan.Leader, price.Gold);
                check = new InvestCheck(InvestBlockReason.NotEnoughInfluence, price);
                return null;
            }

            var state = StatecraftStateBehavior.Current;
            var record = state.GetOrCreate(village.Settlement.StringId);
            var now = GameAccess.Today;
            var complete = now + ProjectEconomics.GetBuildDays(project);
            var gainStart = complete + ProjectEconomics.GetGainDelayDays(project);

            var instance = new ProjectInstance
            {
                InstanceId = state.NewInstanceId(),
                ProjectId = project.Id,
                Status = ProjectStatus.Building,
                InvestorClanId = clan.StringId,
                InvestorHeroId = clan.Leader?.StringId,
                StartDay = now,
                CompleteDay = complete,
                GainStartDay = gainStart,
                GainEndDay = ProjectEconomics.GetGainDurationDays(project) > 0 ? gainStart + ProjectEconomics.GetGainDurationDays(project) : 0,
                PaidGold = price.Gold,
                PaidInfluence = price.Influence,
                GainAmountAtStart = ProjectEconomics.GetGainAmount(project),
                // Periods (upkeep) start counting at completion; gold returns additionally wait for GainStartDay.
                LastPayoutDay = complete,
            };
            record.Active.Add(instance);
            record.CapitalGold += price.Gold;
            record.CapitalInfluence += price.Influence;

            if (!ProjectHooks.Run(project, "OnStart", () => project.OnStart(village, clan)))
            {
                // Third-party hook failed: the project stays (already paid), but without custom logic for the rest of the session.
            }

            ModLog.Info($"Invest: {clan.Name} started '{project.Id}' in {village.Name} for {price.Gold}g/{price.Influence}inf; " +
                        $"ready on day {complete:0.#}, gain from day {gainStart:0.#}.");
            if (clan == Clan.PlayerClan)
                ActivityTracker.Record(ActivityTracker.PlayerInvest, $"player started {project.Id} in {village.Name} ({price.Gold}g)", price.Gold);
            if (clan == Clan.PlayerClan || GameAccess.IsPlayerRelated(village))
            {
                GameAccess.Notify(new TextObject("{=vi_n_started}{CLAN} iniciou {PROJECT} em {VILLAGE} (pronto em {DAYS} dias).")
                    .SetTextVariable("CLAN", clan.Name)
                    .SetTextVariable("PROJECT", project.Name)
                    .SetTextVariable("VILLAGE", village.Name)
                    .SetTextVariable("DAYS", ProjectEconomics.GetBuildDays(project)), positive: true);
            }
            StatecraftEvents.RaiseProjectStarted(village, clan, project, instance);
            return instance;
        }

        /// <summary>Text for the player explaining why the investment is blocked (UI, step 6).</summary>
        public static TextObject Describe(InvestBlockReason reason)
        {
            switch (reason)
            {
                case InvestBlockReason.None: return new TextObject("{=vi_b_ok}Disponível");
                case InvestBlockReason.ModDisabled: return new TextObject("{=vi_b_off}O mod está desligado nas configurações.");
                case InvestBlockReason.NoCampaign: return new TextObject("{=vi_b_nocamp}Nenhuma campanha carregada.");
                case InvestBlockReason.ProjectUnavailable: return new TextObject("{=vi_b_unavail}Projeto desativado ou indisponível.");
                case InvestBlockReason.NotOwnVillage: return new TextObject("{=vi_b_notown}A vila não pertence ao seu clã.");
                case InvestBlockReason.LimitReached: return new TextObject("{=vi_b_limit}Limite de projetos ativos nesta vila atingido.");
                case InvestBlockReason.AlreadyActive: return new TextObject("{=vi_b_active}Este projeto já está em andamento aqui.");
                case InvestBlockReason.AlreadyBuilt: return new TextObject("{=vi_b_built}Este projeto já foi construído aqui.");
                case InvestBlockReason.NotEnoughGold: return new TextObject("{=vi_b_gold}Ouro insuficiente.");
                case InvestBlockReason.NotEnoughInfluence: return new TextObject("{=vi_b_infl}Influência insuficiente.");
                case InvestBlockReason.RefusedByProject: return new TextObject("{=vi_b_refused}Esta vila não atende aos requisitos do projeto.");
                case InvestBlockReason.VillageRaided: return new TextObject("{=vi_b_raided}A vila está sendo saqueada ou foi saqueada.");
                case InvestBlockReason.RepeatCooldown: return new TextObject("{=vi_b_repeat}Só pode ser repetido após o intervalo do projeto.");
                case InvestBlockReason.TerrainMissing: return new TextObject("{=vi_b_terrain}A vila não fica no terreno exigido pelo projeto.");
                default: return new TextObject(reason.ToString());
            }
        }

        /// <summary>Days until a repeatable project may be started again in this village (0 = allowed). Counted from the last START.</summary>
        public static double RepeatDaysLeft(VillageRecord record, IVillageProject project)
        {
            var cooldown = ProjectEconomics.GetRepeatCooldownDays(project);
            if (record == null || cooldown <= 0) return 0;
            var last = record.Active.Concat(record.Completed)
                .Where(p => p.ProjectId == project.Id)
                .Select(p => (double?)p.StartDay)
                .Max();
            return last == null ? 0 : Math.Max(0, last.Value + cooldown - GameAccess.Today);
        }

        /// <summary>Like Describe(reason), but uses the project's own text when it has one (e.g. "Precisa ficar perto do mar.").</summary>
        public static TextObject Describe(InvestBlockReason reason, IVillageProject project)
        {
            if (reason == InvestBlockReason.TerrainMissing && project is IVillageProjectTerrainOptions t && t.RequiredTerrainText != null)
                return t.RequiredTerrainText;
            return Describe(reason);
        }

        private static bool SafeIsAvailable(IVillageProject project, Village village, Clan clan)
        {
            var result = true;
            ProjectHooks.Run(project, "IsAvailable", () => result = project.IsAvailable(village, clan));
            return result;
        }
    }

    /// <summary>Runs third-party code (project hooks) without letting an exception take down the game.</summary>
    internal static class ProjectHooks
    {
        public static bool Run(IVillageProject project, string hook, Action action)
        {
            try
            {
                action();
                return true;
            }
            catch (Exception ex)
            {
                ModLog.Error($"Project '{project?.Id}' threw in {hook}.", ex);
                if (project != null) VillageProjectRegistry.DisableForSession(project.Id, $"exception in {hook}: {ex.Message}");
                return false;
            }
        }
    }
}
