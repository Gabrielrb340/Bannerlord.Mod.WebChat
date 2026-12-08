using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace Statecraft.State
{
    public enum ProjectStatus
    {
        /// <summary>Paid, under construction (until CompleteDay).</summary>
        Building,
        /// <summary>Built; effects active (gain may still be waiting for GainStartDay).</summary>
        Operating,
        /// <summary>Gain finished (duration over or return decayed below the minimum). Goes to history.</summary>
        Finished,
        /// <summary>Removed by the player/event before finishing. Goes to history.</summary>
        Cancelled,
        /// <summary>The project no longer exists in the registry (third-party mod removed). Kept frozen; reactivates if the mod returns.</summary>
        Orphaned
    }

    /// <summary>
    /// ROOT of the persisted state. Serialized to JSON and saved as a single string in the save (see
    /// StatecraftCampaignBehavior.SyncData). Rules for keeping saves compatible:
    ///  - only primitive types, lists and dictionaries; NEVER references to game objects (use StringId);
    ///  - new fields need a default; renaming fields requires a migration in StateSerializer.
    /// </summary>
    public sealed class StatecraftState
    {
        public const int CurrentSchemaVersion = 1;

        [JsonProperty("v")] public int SchemaVersion { get; set; } = CurrentSchemaVersion;

        /// <summary>Per village, keyed by the Settlement's StringId (stable across saves).</summary>
        [JsonProperty("villages")] public Dictionary<string, VillageRecord> Villages { get; set; } = new Dictionary<string, VillageRecord>();

        [JsonProperty("nextId")] public long NextInstanceId { get; set; } = 1;

        /// <summary>Last lord AI decision (campaign day), so the weekly cadence survives save/load.</summary>
        [JsonProperty("lastAiDay")] public double LastLordDecisionDay { get; set; } = -1;

        /// <summary>ChatAi deals: last campaign day each lord (Hero.StringId) funded a project because of a chat.</summary>
        [JsonProperty("chatDeal")] public Dictionary<string, double> ChatDealLastDay { get; set; } = new Dictionary<string, double>();

        /// <summary>Clan political profiles (Ai/ClanProfiles), by Clan.StringId.</summary>
        [JsonProperty("clanProfiles")] public Dictionary<string, ClanProfile> ClanProfiles { get; set; } = new Dictionary<string, ClanProfile>();

        /// <summary>Court sessions, newest last (capped by Court.MaxStoredCases).</summary>
        [JsonProperty("courts")] public List<CourtCase> Courts { get; set; } = new List<CourtCase>();
        [JsonProperty("courtNext")] public int NextCourtId { get; set; } = 1;
        /// <summary>Hero.StringId → campaign day until which the hero cannot be tried again.</summary>
        [JsonProperty("courtImmune")] public Dictionary<string, double> CourtImmuneUntil { get; set; } = new Dictionary<string, double>();
        /// <summary>Kingdom.StringId → campaign day of its next court session (AI accusations).</summary>
        [JsonProperty("courtSession")] public Dictionary<string, double> CourtNextSession { get; set; } = new Dictionary<string, double>();
        /// <summary>Clan StringId → day until which it cannot petition again (Court.PetitionCooldownDays).</summary>
        [JsonProperty("petitionCd")] public Dictionary<string, double> PetitionCooldownUntil { get; set; } = new Dictionary<string, double>();
        /// <summary>Grievances that can be brought to court (Court/CourtFacts), oldest first.</summary>
        [JsonProperty("courtFacts")] public List<CourtFact> CourtFacts { get; set; } = new List<CourtFact>();
        /// <summary>Town/castle StringId → consecutive days of misrule (low loyalty, low security or hunger).</summary>
        [JsonProperty("misrule")] public Dictionary<string, int> MisruleDays { get; set; } = new Dictionary<string, int>();

        public VillageRecord GetOrCreate(string settlementId)
        {
            if (!Villages.TryGetValue(settlementId, out var record))
            {
                record = new VillageRecord { SettlementId = settlementId };
                Villages[settlementId] = record;
            }
            return record;
        }

        public VillageRecord Find(string settlementId) =>
            settlementId != null && Villages.TryGetValue(settlementId, out var r) ? r : null;

        public long NewInstanceId() => NextInstanceId++;
    }

    public sealed class VillageRecord
    {
        [JsonProperty("id")] public string SettlementId { get; set; }

        /// <summary>Building or operating projects (statuses Building/Operating/Orphaned).</summary>
        [JsonProperty("active")] public List<ProjectInstance> Active { get; set; } = new List<ProjectInstance>();

        /// <summary>History: finished or cancelled. Kept trimmed (see TrimHistory).</summary>
        [JsonProperty("done")] public List<ProjectInstance> Completed { get; set; } = new List<ProjectInstance>();

        /// <summary>Total capital ever invested in this village.</summary>
        [JsonProperty("goldIn")] public long CapitalGold { get; set; }
        [JsonProperty("inflIn")] public float CapitalInfluence { get; set; }

        /// <summary>Village "health" (0-100): drops with catastrophes/disease, recovers over time. Step 3.</summary>
        [JsonProperty("health")] public float Health { get; set; } = 100f;

        /// <summary>Sum of every Hearth change applied by the mod (diagnostics and future migration to a GameModel).</summary>
        [JsonProperty("hearthDelta")] public float TotalHearthDelta { get; set; }

        /// <summary>Last occurrence (campaign day) per event id, for cooldown.</summary>
        [JsonProperty("lastEvent")] public Dictionary<string, double> LastEventDay { get; set; } = new Dictionary<string, double>();

        /// <summary>What happened here and who did it (investments, raids, unpaid upkeep, events). Only the last Dossier.MaxEntries are kept.</summary>
        [JsonProperty("log")] public List<VillageLogEntry> Log { get; set; } = new List<VillageLogEntry>();

        public void AddLog(VillageLogEntry entry, int max)
        {
            if (entry == null || max <= 0) return;
            Log.Add(entry);
            if (Log.Count > max) Log.RemoveRange(0, Log.Count - max);
        }

        public bool HasActive(string projectId) => Active.Any(p => p.ProjectId == projectId);
        public bool HasEverBuilt(string projectId) => HasActive(projectId) || Completed.Any(p => p.ProjectId == projectId && p.Status == ProjectStatus.Finished);

        /// <summary>Keeps only the most recent N history entries (the save should not grow forever).</summary>
        public void TrimHistory(int max)
        {
            if (Completed.Count <= max) return;
            Completed = Completed.OrderByDescending(p => p.EndDay).Take(max).ToList();
        }
    }

    /// <summary>Kinds of VillageLogEntry. Strings in the save, so new kinds never break old saves.</summary>
    public static class VillageLogKind
    {
        public const string Invest = "invest";
        public const string Completed = "done";
        public const string Raid = "raid";
        public const string Unpaid = "unpaid";
        public const string Event = "event";
    }

    /// <summary>One line of a village's history. Heroes/clans by StringId (resolved again when shown).</summary>
    public sealed class VillageLogEntry
    {
        [JsonProperty("d")] public double Day { get; set; }
        [JsonProperty("k")] public string Kind { get; set; }
        [JsonProperty("h", NullValueHandling = NullValueHandling.Ignore)] public string HeroId { get; set; }
        [JsonProperty("c", NullValueHandling = NullValueHandling.Ignore)] public string ClanId { get; set; }
        /// <summary>Who, when there is no hero/clan to resolve (e.g. "Looters").</summary>
        [JsonProperty("n", NullValueHandling = NullValueHandling.Ignore)] public string Name { get; set; }
        /// <summary>Project id (invest/done/unpaid) or event id (event).</summary>
        [JsonProperty("x", NullValueHandling = NullValueHandling.Ignore)] public string Subject { get; set; }
        [JsonProperty("g", DefaultValueHandling = DefaultValueHandling.Ignore)] public int Gold { get; set; }
        /// <summary>Event entries: true = good news (opportunity).</summary>
        [JsonProperty("p", DefaultValueHandling = DefaultValueHandling.Ignore)] public bool Positive { get; set; }
    }

    /// <summary>One instance of a project in a village. Days are "campaign days" (CampaignTime.ToDays).</summary>
    public sealed class ProjectInstance
    {
        [JsonProperty("iid")] public long InstanceId { get; set; }
        [JsonProperty("pid")] public string ProjectId { get; set; }
        [JsonProperty("st")] public ProjectStatus Status { get; set; }

        /// <summary>Clan StringId of the investor (not the Clan object: the save stores only text).</summary>
        [JsonProperty("clan")] public string InvestorClanId { get; set; }
        [JsonProperty("hero")] public string InvestorHeroId { get; set; }

        [JsonProperty("start")] public double StartDay { get; set; }
        [JsonProperty("built")] public double CompleteDay { get; set; }
        [JsonProperty("gainAt")] public double GainStartDay { get; set; }
        /// <summary>0 = no end date (permanent, or ends by return decay).</summary>
        [JsonProperty("gainEnd")] public double GainEndDay { get; set; }
        [JsonProperty("end")] public double EndDay { get; set; }

        /// <summary>Price actually paid (after multipliers): the basis for refunds and AI statistics.</summary>
        [JsonProperty("paidG")] public int PaidGold { get; set; }
        [JsonProperty("paidI")] public float PaidInfluence { get; set; }

        /// <summary>Snapshot of the effective amount of the main gain at start time (MCM changes do not retroactively alter running contracts).</summary>
        [JsonProperty("gain")] public float GainAmountAtStart { get; set; }

        [JsonProperty("payouts")] public int PayoutsMade { get; set; }
        [JsonProperty("returned")] public long TotalReturnedGold { get; set; }
        [JsonProperty("lastPay")] public double LastPayoutDay { get; set; } = -1;

        /// <summary>Fractional remainders of weekly effects spread over daily ticks (avoids losing decimals in int fields).</summary>
        [JsonProperty("acc")] public Dictionary<string, float> Accumulators { get; set; } = new Dictionary<string, float>();

        [JsonProperty("why")] public string EndReason { get; set; }
    }

    /// <summary>Political profile of a clan. Axes go from -2 to +2. Source: "ai" or "rules".</summary>
    public sealed class ClanProfile
    {
        [JsonProperty("clan")] public string ClanId { get; set; }
        [JsonProperty("day")] public double Day { get; set; }
        [JsonProperty("src")] public string Source { get; set; }
        [JsonProperty("leader")] public string LeaderId { get; set; }
        [JsonProperty("summary")] public string Summary { get; set; }
        [JsonProperty("values")] public List<string> Values { get; set; } = new List<string>();
        [JsonProperty("greed")] public int Greed { get; set; }
        [JsonProperty("mercy")] public int Mercy { get; set; }
        [JsonProperty("honor")] public int Honor { get; set; }
        [JsonProperty("loyalty")] public int LoyaltyToRuler { get; set; }
        [JsonProperty("risk")] public int RiskAppetite { get; set; }
        [JsonProperty("allies")] public List<string> Allies { get; set; } = new List<string>();
        [JsonProperty("enemies")] public List<string> Enemies { get; set; } = new List<string>();
        /// <summary>Made in the detailed tier (player's kingdom: all members, AI when available).</summary>
        [JsonProperty("detailed")] public bool Detailed { get; set; }
        /// <summary>The AI was already asked (or failed and fell back): do not upgrade it again before the interval.</summary>
        [JsonProperty("aiTried")] public bool AiTried { get; set; }
    }
}
