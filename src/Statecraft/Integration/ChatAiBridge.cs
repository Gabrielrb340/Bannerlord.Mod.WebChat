using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using Statecraft.Api;
using Statecraft.Config;
using Statecraft.Infrastructure;
using Statecraft.Projects;
using Statecraft.State;

namespace Statecraft.Integration
{
    /// <summary>
    /// Optional bridge to ChatAi (Nexus 7540): tells the heroes involved about investments and village events, so
    /// they can talk about them. Uses ONLY ChatAi's public WorldEventTracker.AddEventForRecipientsWithStableId,
    /// through reflection (no reference to ChatAi.dll): without ChatAi, or if that method changes, the bridge
    /// switches itself off and logs once. Nothing of ChatAi is patched.
    ///
    /// How ChatAi uses it (observed): events addressed to a hero go into every prompt of that hero under
    /// "Recent world events affecting you" (only the last 5, and only with ChatAi's ToggleWorldEvents on);
    /// recipient "*" makes it public news (the last 5 reach everyone). Stored in ChatAi's per-campaign
    /// world_events.json; the stable id prevents duplicates; ChatAi has no public way to remove an entry.
    /// Descriptions are in English, like ChatAi's own events (the model answers in the player's language).
    /// </summary>
    public static class ChatAiBridge
    {
        private const string IdPrefix = "statecraft:";
        private const string PublicRecipient = "*";

        private static bool _subscribed;
        private static bool _resolved;
        private static object _tracker;
        private static MethodInfo _addEvent;

        /// <summary>Call once (OnSubModuleLoad). Cheap: ChatAi is looked up lazily on the first event.</summary>
        public static void Initialize()
        {
            if (_subscribed) return;
            StatecraftEvents.ProjectStarted += OnProjectStarted;
            StatecraftEvents.ProjectCompleted += OnProjectCompleted;
            StatecraftEvents.EventFired += OnEventFired;
            _subscribed = true;
        }

        /// <summary>For the console/panel: is ChatAi loaded and its method found?</summary>
        public static string Status()
        {
            if (!StatecraftConfig.ChatAi.Enabled) return "ChatAi bridge: disabled in settings.";
            return TryResolve() ? "ChatAi bridge: active (WorldEventTracker found)." : "ChatAi bridge: inactive (ChatAi not loaded or its API changed).";
        }

        // ── Our events → ChatAi world events ──

        private static void OnProjectStarted(Village village, Clan investor, IVillageProject project, ProjectInstance instance)
        {
            if (!Wanted(StatecraftConfig.ChatAi.NotifyLordInvestments || investor == Clan.PlayerClan)) return;
            var owner = village.Settlement.OwnerClan;
            var whose = owner == null ? "" : owner == investor ? " (their own village)" : $" (a village of {owner.Leader?.Name ?? owner.Name})";
            var text = $"{Who(investor)} funded a {project.Name} in {village.Name}{whose} for {instance.PaidGold:N0} denars; " +
                       $"it should be ready in about {Math.Max(1, (int)Math.Round(instance.CompleteDay - instance.StartDay))} days.";
            var recipients = Recipients(village, investor);
            var publicNews = StatecraftConfig.ChatAi.PublicNewsMinCost > 0 && instance.PaidGold >= StatecraftConfig.ChatAi.PublicNewsMinCost;
            Send($"{IdPrefix}invest:{instance.InstanceId}", recipients, text, publicNews);
        }

        private static void OnProjectCompleted(Village village, Clan investor, IVillageProject project, ProjectInstance instance)
        {
            if (!Wanted(StatecraftConfig.ChatAi.NotifyCompletion)) return;
            if (investor != Clan.PlayerClan && !StatecraftConfig.ChatAi.NotifyLordInvestments) return;
            var text = $"The {project.Name} that {Who(investor)} funded in {village.Name} is finished and now working.";
            Send($"{IdPrefix}done:{instance.InstanceId}", Recipients(village, investor), text, false);
        }

        private static void OnEventFired(Village village, IVillageEvent ev)
        {
            if (!Wanted(StatecraftConfig.ChatAi.NotifyVillageEvents)) return;
            var day = (int)Math.Floor(CampaignTime.Now.ToDays);
            var good = ev.Kind == VillageEventKind.Opportunity;
            var text = good
                ? $"Good news from {village.Name}: {ev.Name}."
                : $"{village.Name} was struck by {ev.Name}; the villagers are suffering.";
            Send($"{IdPrefix}event:{ev.Id}:{village.Settlement.StringId}:{day}", Recipients(village, null), text, false);
        }

        /// <summary>Tells some heroes something (e.g. a chat deal could not be kept). No-op without ChatAi.</summary>
        internal static void Tell(string stableId, IEnumerable<Hero> heroes, string description, bool alsoPublic = false)
        {
            if (!StatecraftConfig.IsLoaded || !StatecraftConfig.ChatAi.Enabled) return;
            var ids = heroes.Where(h => h != null && h != Hero.MainHero).Select(h => h.StringId).Distinct().ToList();
            Send(IdPrefix + stableId, ids, description, alsoPublic);
        }

        // ── Helpers ──

        private static bool Wanted(bool kindEnabled) =>
            kindEnabled && StatecraftConfig.IsLoaded && StatecraftConfig.General.Enabled && StatecraftConfig.ChatAi.Enabled;

        private static string Who(Clan clan)
        {
            if (clan == null) return "someone";
            if (clan == Clan.PlayerClan) return Hero.MainHero?.Name?.ToString() ?? "the player";
            return clan.Leader?.Name?.ToString() ?? clan.Name.ToString();
        }

        /// <summary>Investor's leader, the village owner's leader and (optionally) the village notables. Hero.StringId is ChatAi's npc id.</summary>
        private static List<string> Recipients(Village village, Clan investor)
        {
            var heroes = new List<Hero> { investor?.Leader, village.Settlement.OwnerClan?.Leader };
            if (StatecraftConfig.ChatAi.IncludeNotables) heroes.AddRange(village.Settlement.Notables);
            return heroes
                .Where(h => h != null && h.IsAlive && h != Hero.MainHero)
                .Select(h => h.StringId)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static void Send(string stableId, List<string> recipients, string description, bool alsoPublic)
        {
            if (recipients.Count == 0 && !alsoPublic) return;
            if (!TryResolve()) return;
            try
            {
                if (recipients.Count > 0)
                    _addEvent.Invoke(_tracker, new object[] { stableId, recipients, description });
                if (alsoPublic)
                    _addEvent.Invoke(_tracker, new object[] { stableId + ":public", new List<string> { PublicRecipient }, description });
                ModLog.Debug($"ChatAi bridge: '{description}' -> {string.Join(",", recipients)}{(alsoPublic ? " + public" : "")}");
            }
            catch (Exception ex)
            {
                // A changed or failing ChatAi must never break our game loop: switch off for the session.
                _addEvent = null;
                ModLog.Error("ChatAi bridge: WorldEventTracker call failed; bridge disabled for this session.", ex.InnerException ?? ex);
            }
        }

        private static bool TryResolve()
        {
            if (_addEvent != null) return true;
            if (_resolved) return false;
            _resolved = true;
            try
            {
                var assembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "ChatAi");
                var type = assembly?.GetType("ChatAi.WorldEventTracker");
                if (type == null) { ModLog.Info("ChatAi bridge: ChatAi not loaded; bridge inactive."); return false; }
                _tracker = type.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                _addEvent = type.GetMethod("AddEventForRecipientsWithStableId", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { typeof(string), typeof(IEnumerable<string>), typeof(string) }, null);
                if (_tracker == null || _addEvent == null)
                {
                    _addEvent = null;
                    ModLog.Warn("ChatAi bridge: ChatAi found but WorldEventTracker.AddEventForRecipientsWithStableId is missing; bridge inactive.");
                    return false;
                }
                ModLog.Info("ChatAi bridge: active.");
                return true;
            }
            catch (Exception ex)
            {
                _addEvent = null;
                ModLog.Error("ChatAi bridge: could not resolve ChatAi's API.", ex);
                return false;
            }
        }
    }
}
