using System;
using System.Linq;
using Statecraft.Api;
using Statecraft.Config;
using Statecraft.Engine;
using Statecraft.Infrastructure;
using Statecraft.State;

namespace Statecraft.DevPanel
{
    /// <summary>
    /// Payloads for the dev panel. MUST run on the game's main thread (called through MainThread.Post):
    /// it reads campaign objects (villages, clans, CampaignTime) and config layers. No WebView2 types here.
    /// </summary>
    internal static class PanelData
    {
        public static object Build(string type)
        {
            try
            {
                switch (type)
                {
                    case "activity": return new { type, text = ActivityTracker.Report(days: 30, recent: 60) };
                    case "state": return State();
                    case "config": return Config();
                    default: return new { type = "error", message = "unknown request " + type };
                }
            }
            catch (Exception ex)
            {
                ModLog.Error("DevPanel: failed to build '" + type + "'.", ex);
                return new { type = "error", message = ex.Message };
            }
        }

        private static object State()
        {
            var state = StatecraftStateBehavior.Current;
            if (state == null) return new { type = "state", campaign = false };
            var today = GameAccess.Today;

            var villages = state.Villages
                .Select(kv => new { id = kv.Key, record = kv.Value, village = GameAccess.FindVillage(kv.Key) })
                .Where(x => x.village != null)
                .OrderBy(x => x.village.Name.ToString())
                .Select(x => new
                {
                    id = x.id,
                    name = x.village.Name.ToString(),
                    owner = x.village.Settlement.OwnerClan?.Name?.ToString() ?? "-",
                    hearth = Math.Round(x.village.Hearth, 1),
                    welfare = Math.Round(Welfare.Get(x.village).Index, 0),
                    health = Math.Round(x.record.Health, 1),
                    hearthDelta = Math.Round(x.record.TotalHearthDelta, 2),
                    villageState = x.village.VillageState.ToString(),
                    projects = x.record.Active.Select(i => new
                    {
                        instance = i.InstanceId,
                        id = i.ProjectId,
                        name = VillageProjectRegistry.Get(i.ProjectId)?.Name?.ToString() ?? i.ProjectId,
                        status = i.Status.ToString(),
                        investor = GameAccess.FindClan(i.InvestorClanId)?.Name?.ToString() ?? i.InvestorClanId,
                        daysToComplete = i.Status == ProjectStatus.Building ? Math.Round(Math.Max(0, i.CompleteDay - today), 1) : 0,
                        daysToGain = Math.Round(Math.Max(0, i.GainStartDay - today), 1),
                        paidGold = i.PaidGold,
                        paidInfluence = Math.Round(i.PaidInfluence, 1),
                        payouts = i.PayoutsMade,
                        returned = i.TotalReturnedGold,
                        suspended = ActiveEffects.IsSuspended(i),
                    }).ToList(),
                    history = x.record.Completed.Count,
                    events = x.record.LastEventDay.Select(e => new { id = e.Key, daysAgo = Math.Round(today - e.Value, 1) }).ToList(),
                })
                .ToList();

            return new
            {
                type = "state",
                campaign = true,
                today = Math.Round(today, 1),
                villages,
                activeTotal = villages.Sum(v => v.projects.Count),
            };
        }

        private static object Config()
        {
            if (!StatecraftConfig.IsLoaded) return new { type = "config", settings = new object[0] };
            // Describe() already masks secrets (API key): "Ai.ApiKey = sk-a**** (source: ...)".
            var settings = StatecraftConfig.Schema.All
                .Select(d => new { id = d.Id, text = StatecraftConfig.Describe(d.Id) })
                .ToList();
            return new { type = "config", settings };
        }
    }
}
