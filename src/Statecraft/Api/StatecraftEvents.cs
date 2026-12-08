using System;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using Statecraft.Infrastructure;
using Statecraft.State;

namespace Statecraft.Api
{
    /// <summary>
    /// What happened in Statecraft, for other mods and our own optional bridges (e.g. ChatAi).
    /// Raised on the game's main thread. A handler that throws is logged and does not affect the others.
    /// Subscribe once (e.g. in OnSubModuleLoad): these are plain static events that survive between campaigns.
    /// </summary>
    public static class StatecraftEvents
    {
        /// <summary>A clan paid for a project (player, lord AI or console). Args: village, investor clan, project, instance.</summary>
        public static event Action<Village, Clan, IVillageProject, ProjectInstance> ProjectStarted;

        /// <summary>Construction finished; the project now operates. Args: village, investor clan (may be null), project, instance.</summary>
        public static event Action<Village, Clan, IVillageProject, ProjectInstance> ProjectCompleted;

        /// <summary>A village event happened (cold, bandits, flood, good harvest...). Args: village, event.</summary>
        public static event Action<Village, IVillageEvent> EventFired;

        internal static void RaiseProjectStarted(Village v, Clan c, IVillageProject p, ProjectInstance i) => Raise(ProjectStarted, v, c, p, i, nameof(ProjectStarted));
        internal static void RaiseProjectCompleted(Village v, Clan c, IVillageProject p, ProjectInstance i) => Raise(ProjectCompleted, v, c, p, i, nameof(ProjectCompleted));

        internal static void RaiseEventFired(Village village, IVillageEvent ev)
        {
            var handlers = EventFired;
            if (handlers == null) return;
            foreach (Action<Village, IVillageEvent> h in handlers.GetInvocationList())
            {
                try { h(village, ev); }
                catch (Exception ex) { ModLog.Error("StatecraftEvents.EventFired handler failed.", ex); }
            }
        }

        private static void Raise(Action<Village, Clan, IVillageProject, ProjectInstance> handlers,
            Village v, Clan c, IVillageProject p, ProjectInstance i, string name)
        {
            if (handlers == null) return;
            foreach (Action<Village, Clan, IVillageProject, ProjectInstance> h in handlers.GetInvocationList())
            {
                try { h(v, c, p, i); }
                catch (Exception ex) { ModLog.Error($"StatecraftEvents.{name} handler failed.", ex); }
            }
        }
    }
}
