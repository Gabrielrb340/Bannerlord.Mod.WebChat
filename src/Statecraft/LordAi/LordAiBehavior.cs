using System;
using System.Collections.Generic;
using System.Text;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Localization;
using Statecraft.Config;
using Statecraft.Engine;
using Statecraft.Infrastructure;
using Statecraft.State;

namespace Statecraft.LordAi
{
    /// <summary>
    /// NPC clans invest in their own villages. Uses DailyTickClanEvent and spreads the clans across the days of the
    /// interval (each clan decides once every LordAi.DecisionIntervalDays, on a fixed "slot" from its StringId), so
    /// there is no weekly spike with every clan deciding on the same tick.
    ///
    /// Limits applied HERE, whatever the source of the suggestion (rules now, external AI in step 5):
    /// gold/influence reserve, spend fraction per period, minimum score, projects per decision, one project per village per decision.
    /// InvestmentService.TryInvest re-checks ownership, limit per village, duplicates and price at payment time.
    /// </summary>
    public sealed class LordAiBehavior : CampaignBehaviorBase
    {
        public LordAiBehavior() : base("VillageInvest_LordAi") { }

        public override void RegisterEvents()
        {
            CampaignEvents.DailyTickClanEvent.AddNonSerializedListener(this, OnDailyTickClan);
        }

        public override void SyncData(IDataStore dataStore) { }

        private static void OnDailyTickClan(Clan clan)
        {
            if (!StatecraftConfig.General.Enabled || !StatecraftConfig.LordAi.Enabled) return;
            if (StatecraftStateBehavior.Current == null || !IsEligible(clan, out _)) return;

            var interval = Math.Max(1, TimeScale.Days(StatecraftConfig.LordAi.DecisionIntervalDays));
            var day = (int)Math.Floor(GameAccess.Today);
            if ((day + StableHash(clan.StringId)) % interval != 0) return;

            try
            {
                Decide(clan, null);
            }
            catch (Exception ex)
            {
                ModLog.Error($"LordAi: failure deciding for {clan.Name}.", ex);
            }
        }

        /// <summary>Clans that may invest automatically. The player's clan never does.</summary>
        internal static bool IsEligible(Clan clan, out string reason)
        {
            reason = null;
            if (clan == null) reason = "no clan";
            else if (clan == Clan.PlayerClan) reason = "player clan (never automatic)";
            else if (clan.IsEliminated) reason = "eliminated";
            else if (clan.IsBanditFaction) reason = "bandit faction";
            else if (clan.IsMinorFaction && !StatecraftConfig.LordAi.IncludeMinorFactions) reason = "minor faction (LordAi.IncludeMinorFactions off)";
            else if (clan.Leader == null || !clan.Leader.IsAlive) reason = "no living leader";
            else if (clan.Leader.IsPrisoner) reason = "leader is a prisoner";
            return reason == null;
        }

        /// <summary>
        /// Runs one decision for the clan. <paramref name="report"/> (optional) receives the reasoning, for the console.
        /// Returns the number of projects started.
        /// </summary>
        internal static int Decide(Clan clan, StringBuilder report)
        {
            var maxPerDecision = StatecraftConfig.LordAi.MaxProjectsPerDecision;
            if (maxPerDecision <= 0)
            {
                report?.AppendLine("LordAi.MaxProjectsPerDecision = 0: nothing to do.");
                return 0;
            }

            var leader = clan.Leader;
            var interval = Math.Max(1, TimeScale.Days(StatecraftConfig.LordAi.DecisionIntervalDays));
            var periodFactor = StatecraftConfig.LordAi.MaxWeeklySpendFraction * interval / 7f;
            var goldBudget = Math.Max(0f, leader.Gold - StatecraftConfig.LordAi.MinGoldReserve) * periodFactor;
            var influenceBudget = Math.Max(0f, clan.Influence - StatecraftConfig.LordAi.MinInfluenceReserve) * periodFactor;
            var minScore = StatecraftConfig.LordAi.MinScore;

            ActivityTracker.Count(ActivityTracker.LordDecision);
            report?.AppendLine($"{clan.Name}: leader gold {leader.Gold}, influence {clan.Influence:0}");
            report?.AppendLine($"  budget this decision: {goldBudget:0}g / {influenceBudget:0.#}inf; min score {minScore:0.00}");
            if (goldBudget <= 0 && influenceBudget <= 0)
            {
                report?.AppendLine("No budget above the reserves.");
                return 0;
            }

            var started = 0;
            var villagesUsed = new HashSet<string>();
            foreach (var c in LordInvestmentPlanner.Rank(clan))
            {
                if (c.Score < minScore) break; // sorted: nothing below is good enough
                if (villagesUsed.Contains(c.Village.Settlement.StringId)) continue;
                if (c.Price.Gold > goldBudget || c.Price.Influence > influenceBudget)
                {
                    report?.AppendLine($"  skip (budget) {c}");
                    continue;
                }

                var instance = InvestmentService.TryInvest(c.Village, clan, c.Project, out var check);
                if (instance == null)
                {
                    report?.AppendLine($"  refused ({check.Reason}) {c}");
                    continue;
                }

                report?.AppendLine($"  INVESTED {c}");
                ModLog.Info($"LordAi: {clan.Name} chose '{c.Project.Id}' in {c.Village.Name} (score {c.Score:0.00}, cond={c.ConditionMet}, trait={c.TraitFactor:0.00}, roi={c.ReturnFactor:0.00}).");
                ActivityTracker.Record(ActivityTracker.LordInvest, $"{clan.Name} started {c.Project.Id} in {c.Village.Name} ({c.Price.Gold}g, score {c.Score:0.00})", c.Price.Gold);
                NotifyKingdom(clan, c);
                goldBudget -= c.Price.Gold;
                influenceBudget -= c.Price.Influence;
                villagesUsed.Add(c.Village.Settlement.StringId);
                if (++started >= maxPerDecision) break;
            }

            if (started == 0) report?.AppendLine("No option reached the minimum score within the budget.");
            StatecraftStateBehavior.Current.LastLordDecisionDay = GameAccess.Today;
            return started;
        }

        /// <summary>TryInvest already notifies when the village is the player's; this covers the other clans of the player's kingdom.</summary>
        private static void NotifyKingdom(Clan clan, ProjectCandidate c)
        {
            if (!StatecraftConfig.LordAi.NotifyPlayerKingdom || GameAccess.IsPlayerRelated(c.Village)) return;
            var kingdom = Clan.PlayerClan?.Kingdom;
            if (kingdom == null || clan.Kingdom != kingdom) return;
            GameAccess.Notify(new TextObject("{=vi_n_lord_started}{CLAN} investiu em {PROJECT} na vila {VILLAGE}.")
                .SetTextVariable("CLAN", clan.Name)
                .SetTextVariable("PROJECT", c.Project.Name)
                .SetTextVariable("VILLAGE", c.Village.Name), positive: true);
        }

        /// <summary>FNV-1a: stable across sessions and machines (string.GetHashCode is not guaranteed to be).</summary>
        private static int StableHash(string text)
        {
            unchecked
            {
                var hash = 2166136261u;
                foreach (var ch in text ?? string.Empty) hash = (hash ^ ch) * 16777619u;
                return (int)(hash & 0x7FFFFFFF);
            }
        }
    }
}
