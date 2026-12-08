using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Statecraft.Infrastructure;
    /// <summary>Where court fines go. AiChoice = the ruler (AI) picks it in the trial.</summary>
    public enum FineDestination { Houses, Ruler, Victim, AiChoice }

    /// <summary>Which court outcomes become public news in ChatAi (every NPC hears them).</summary>
    public enum CourtNews { Off, Convictions, All }

    /// <summary>Where AI lords open trials by themselves.</summary>
    public enum CourtScope { Off, PlayerKingdom, All }

    public enum CourtExpelMode { Off, Vote, Direct }


namespace Statecraft.Config
{
    /// <summary>
    /// SINGLE access point for configuration. No number, limit, chance, interval or toggle in the mod
    /// is read from anywhere else.
    ///
    /// PRECEDENCE (lowest to highest; the highest ACTIVE layer with a VALID value wins):
    ///   0. Default in ModuleData/statecraft_settings.xml            (always present)
    ///   1. Fallback file  Documents\...\Configs\Statecraft\Statecraft.settings.json   (ONLY when MCM is missing)
    ///   2. MCM global                                                   (when MCM is present)
    ///   3. MCM per save                                                 (in a campaign, if "use own settings in this save" is on,
    ///                                                                     and only for settings marked perSave="true")
    ///
    /// An invalid value (wrong type, out of [min,max], option that does not exist) in a layer is ignored with a
    /// warning (once per value) and resolution moves on to the layer below; at worst the XML default is used,
    /// which is validated at load. Nothing here throws to the caller.
    ///
    /// Live changes: every read goes through the layers, so a change in MCM applies on the next read.
    /// The rare settings that cannot change mid-game are marked requiresNewSave/requiresRestart in the XML.
    /// </summary>
    public static class StatecraftConfig
    {
        public const int PriorityFile = 10;
        public const int PriorityMcmGlobal = 20;
        public const int PriorityMcmPerSave = 30;

        private static readonly object LayersGate = new object();
        // Copy-on-write: reads (possibly off the main thread) see an immutable array.
        private static KeyValuePair<int, IConfigLayer>[] _layers = Array.Empty<KeyValuePair<int, IConfigLayer>>();
        private static readonly ConcurrentDictionary<string, byte> WarnedOnce = new ConcurrentDictionary<string, byte>();

        public static SettingsSchema Schema { get; } = new SettingsSchema();

        /// <summary>False if statecraft_settings.xml could not be read: the mod then stays inactive.</summary>
        public static bool IsLoaded { get; private set; }

        /// <summary>Raised (on the thread that made the change, normally the main one) when a layer reports a change.</summary>
        public static event Action<string> SettingChanged;

        public static string SettingsXmlFileName => "statecraft_settings.xml";

        // ───────────────────────── Loading and layers ─────────────────────────

        public static void LoadDefaults(string moduleDataDirectory)
        {
            var path = Path.Combine(moduleDataDirectory, SettingsXmlFileName);
            try
            {
                var count = Schema.LoadFromXml(XDocument.Load(path), SettingsXmlFileName);
                IsLoaded = count > 0;
                ModLog.Info($"Config: {count} settings loaded from {SettingsXmlFileName}.");
            }
            catch (Exception ex)
            {
                IsLoaded = false;
                ModLog.Error($"Config: could not read {path}. The mod will stay INACTIVE.", ex);
            }
            ApplyLogLevel();
        }

        public static void AddLayer(IConfigLayer layer, int priority)
        {
            lock (LayersGate)
            {
                _layers = _layers.Where(l => !ReferenceEquals(l.Value, layer))
                    .Append(new KeyValuePair<int, IConfigLayer>(priority, layer))
                    .OrderByDescending(l => l.Key)
                    .ToArray();
            }
            ModLog.Debug($"Config: layer '{layer.Name}' added (priority {priority}).");
            ApplyLogLevel();
        }

        public static void RemoveLayer(IConfigLayer layer)
        {
            lock (LayersGate)
            {
                _layers = _layers.Where(l => !ReferenceEquals(l.Value, layer)).ToArray();
            }
        }

        /// <summary>Layers call this when a value changes (e.g. MCM setter). Triggers live updates.</summary>
        public static void NotifyChanged(string settingId)
        {
            if (settingId == Ids.LogLevel || settingId == Ids.DebugLog) ApplyLogLevel();
            try { SettingChanged?.Invoke(settingId); }
            catch (Exception ex) { ModLog.Error($"Config: SettingChanged handler failed for '{settingId}'.", ex); }
        }

        // ───────────────────────── Generic reads ─────────────────────────

        public static bool GetBool(string id) => Resolve(id) is bool b && b;
        public static int GetInt(string id) => Resolve(id) is int i ? i : 0;
        public static float GetFloat(string id) => Resolve(id) is float f ? f : 0f;
        public static string GetString(string id) => Resolve(id) as string ?? string.Empty;

        public static TEnum GetEnum<TEnum>(string id) where TEnum : struct
        {
            var text = Resolve(id) as string;
            if (text != null && Enum.TryParse(text, ignoreCase: true, out TEnum value)) return value;
            WarnOnce($"enum|{id}|{text}", $"Config: '{id}' = '{text}' does not map to {typeof(TEnum).Name}; using the first value.");
            return default;
        }

        /// <summary>Variant for dynamic settings, which may not exist yet (project not registered): returns <paramref name="fallback"/>.</summary>
        public static bool GetBool(string id, bool fallback) => Schema.TryGet(id, out _) ? GetBool(id) : fallback;
        public static float GetFloat(string id, float fallback) => Schema.TryGet(id, out _) ? GetFloat(id) : fallback;
        public static int GetInt(string id, int fallback) => Schema.TryGet(id, out _) ? GetInt(id) : fallback;

        /// <summary>For diagnostics: which layer supplied the current value. Masks secrets.</summary>
        public static string Describe(string id)
        {
            if (!Schema.TryGet(id, out var def)) return $"{id}: (does not exist)";
            var value = Resolve(id, out var source);
            return $"{id} = {(def.IsSecret ? ModLog.Redact(value as string) : value)} (source: {source})";
        }

        public static object Resolve(string id) => Resolve(id, out _);

        private static object Resolve(string id, out string source)
        {
            if (!Schema.TryGet(id, out var def))
            {
                source = "missing";
                WarnOnce("missing|" + id, $"Config: setting '{id}' does not exist in the schema (bug or outdated XML).");
                return null;
            }

            foreach (var entry in _layers)
            {
                var layer = entry.Value;
                if (!layer.IsActive) continue;
                if (def.PerSave == false && entry.Key == PriorityMcmPerSave) continue;

                object raw;
                try
                {
                    if (!layer.TryGetRaw(id, out raw)) continue;
                }
                catch (Exception ex)
                {
                    WarnOnce($"throw|{layer.Name}|{id}", $"Config: layer '{layer.Name}' failed to read '{id}': {ex.Message}");
                    continue;
                }

                if (def.TryCoerce(raw, out var value, out var error))
                {
                    source = layer.Name;
                    return value;
                }

                var shown = def.IsSecret ? "****" : Convert.ToString(raw);
                WarnOnce($"invalid|{layer.Name}|{id}|{shown}",
                    $"Config: invalid value for '{id}' in '{layer.Name}' ({error}); falling back to the lower layer/default.");
            }

            source = "default (XML)";
            return def.DefaultValue;
        }

        private static void WarnOnce(string key, string message)
        {
            if (WarnedOnce.TryAdd(key, 0)) ModLog.Warn(message);
        }

        private static void ApplyLogLevel()
        {
            if (!IsLoaded) return;
            ModLog.MinLevel = General.DebugLog ? LogLevel.Debug : Extensibility.LogLevel;
        }

        // ───────────────────────── Typed facade ─────────────────────────
        // Each property reads the layers on every access (live). The cost is a few dictionary lookups;
        // in hot loops (daily tick of every village), read into a local variable once per tick.

        /// <summary>IDs of the static settings. Must match statecraft_settings.xml.</summary>
        public static class Ids
        {
            public const string Enabled = "General.Enabled";
            public const string Mode = "General.Mode";
            public const string CostCurrency = "General.CostCurrency";
            public const string InfluencePerThousandGold = "General.InfluencePerThousandGold";
            public const string CostMultiplier = "General.CostMultiplier";
            public const string GainMultiplier = "General.GainMultiplier";
            public const string DelayMultiplier = "General.DelayMultiplier";
            public const string ShowNotifications = "General.ShowNotifications";
            public const string DebugLog = "General.DebugLog";

            public const string HearthMin = "Prosperity.HearthMin";
            public const string HearthMax = "Prosperity.HearthMax";
            public const string TownBonusEnabled = "Prosperity.TownBonusEnabled";
            public const string TownBonusFactor = "Prosperity.TownBonusFactor";

            public const string ReturnDelayDays = "Return.DelayDays";
            public const string ReturnDecayPerYear = "Return.DecayPerYear";
            public const string ReturnFrequency = "Return.Frequency";
            public const string ReturnMinPayout = "Return.MinPayout";
            public const string ReturnRecipient = "Return.Recipient";

            public const string LogLevel = "Ext.LogLevel";
        }

        public static class General
        {
            /// <summary>Master switch. Also false if the settings XML failed to load.</summary>
            public static bool Enabled => IsLoaded && GetBool(Ids.Enabled);
            public static ModMode Mode => GetEnum<ModMode>(Ids.Mode);
            public static CostCurrency CostCurrency => GetEnum<CostCurrency>(Ids.CostCurrency);
            /// <summary>Gold→influence conversion when a project has no influence cost of its own but the currency requires influence.</summary>
            public static float InfluencePerThousandGold => GetFloat(Ids.InfluencePerThousandGold);
            public static float CostMultiplier => GetFloat(Ids.CostMultiplier);
            public static float GainMultiplier => GetFloat(Ids.GainMultiplier);
            public static float DelayMultiplier => GetFloat(Ids.DelayMultiplier);
            /// <summary>Campaign days in a mod year (84 = Bannerlord's calendar). See TimeScale.</summary>
            public static int DaysPerYear => GetInt("General.DaysPerYear");
            public static bool ShowNotifications => GetBool(Ids.ShowNotifications);
            public static bool DebugLog => GetBool(Ids.DebugLog);
        }

        public static class Prosperity
        {
            public static float HearthMin => GetFloat(Ids.HearthMin);
            public static float HearthMax => GetFloat(Ids.HearthMax);
            public static bool TownBonusEnabled => GetBool(Ids.TownBonusEnabled);
            /// <summary>Fraction of each Hearth change in the village that is also applied to the bound town/castle Prosperity.</summary>
            public static float TownBonusFactor => GetFloat(Ids.TownBonusFactor);
            /// <summary>Health points (0-100) a village recovers per day.</summary>
            public static float HealthRecoveryPerDay => GetFloat("Prosperity.HealthRecoveryPerDay");
            /// <summary>Hearth lost per day at health 0, proportional to the missing health.</summary>
            public static float LowHealthHearthPenalty => GetFloat("Prosperity.LowHealthHearthPenalty");
        }

        /// <summary>Optional ChatAi bridge (Integration/ChatAiBridge.cs).</summary>
        public static class ChatAi
        {
            public static bool Enabled => GetBool("ChatAi.Enabled");
            /// <summary>Also tell about investments made by AI lords (not only the player's).</summary>
            public static bool NotifyLordInvestments => GetBool("ChatAi.NotifyLordInvestments");
            public static bool NotifyCompletion => GetBool("ChatAi.NotifyCompletion");
            public static bool NotifyVillageEvents => GetBool("ChatAi.NotifyVillageEvents");
            public static bool IncludeNotables => GetBool("ChatAi.IncludeNotables");
            /// <summary>Investments costing at least this much also become public news (0 = never).</summary>
            public static int PublicNewsMinCost => GetInt("ChatAi.PublicNewsMinCost");
            /// <summary>Keep a "village dossier" in each relevant NPC's ChatAi stats (StaticStats).</summary>
            public static bool Dossier => GetBool("ChatAi.Dossier");
            public static int DossierMaxVillages => GetInt("ChatAi.DossierMaxVillages");
            public static int DossierMaxRelations => GetInt("ChatAi.DossierMaxRelations");
            public static int DossierMaxChars => GetInt("ChatAi.DossierMaxChars");
            /// <summary>Lords can commit, in a ChatAi conversation, to fund a project (read from ChatAi's thoughts.json).</summary>
            public static bool Deals => GetBool("ChatAi.Deals");
            public static bool DealsConfirm => GetBool("ChatAi.DealsConfirm");
            public static bool DealsRespectTraits => GetBool("ChatAi.DealsRespectTraits");
            public static int DealsMaxOptions => GetInt("ChatAi.DealsMaxOptions");
            public static int DealsCooldownDays => GetInt("ChatAi.DealsCooldownDays");
            public static int DealsScanIntervalHours => GetInt("ChatAi.DealsScanIntervalHours");
        }

        /// <summary>Village history (VillageRecord.Log).</summary>
        public static class Dossier
        {
            /// <summary>How many history entries each village keeps (oldest are dropped).</summary>
            public static int MaxEntries => GetInt("Dossier.MaxEntries");
        }

        /// <summary>Village welfare (quality of life): index 0-100 and its effects. See Engine/Welfare.cs.</summary>
        public static class WelfareSettings
        {
            public static bool Enabled => GetBool("Welfare.Enabled");
            /// <summary>Index with no effect; above it bonuses, below it penalties.</summary>
            public static float Neutral => GetFloat("Welfare.Neutral");
            public static float WeightHealth => GetFloat("Welfare.WeightHealth");
            public static float WeightSecurity => GetFloat("Welfare.WeightSecurity");
            public static float WeightFood => GetFloat("Welfare.WeightFood");
            public static float WeightInfrastructure => GetFloat("Welfare.WeightInfrastructure");
            public static float WeightTrauma => GetFloat("Welfare.WeightTrauma");
            /// <summary>Bound town food stock that counts as 100 in the food factor.</summary>
            public static float FoodGoodStock => GetFloat("Welfare.FoodGoodStock");
            /// <summary>Infrastructure points of an operating project without its own "welfare" value.</summary>
            public static float DefaultProjectPoints => GetFloat("Welfare.DefaultProjectPoints");
            /// <summary>Reference days for a raid/catastrophe to stop weighing on welfare.</summary>
            public static int TraumaDays => GetInt("Welfare.TraumaDays");
            /// <summary>Catastrophe trauma relative to a raid (1 = as bad).</summary>
            public static float DisasterTraumaFactor => GetFloat("Welfare.DisasterTraumaFactor");
            public static bool ProductionEnabled => GetBool("Welfare.ProductionEnabled");
            public static float MaxProductionBonus => GetFloat("Welfare.MaxProductionBonus");
            public static float MaxProductionPenalty => GetFloat("Welfare.MaxProductionPenalty");
            public static float MaxHearthBonus => GetFloat("Welfare.MaxHearthBonus");
            public static float MaxHearthPenalty => GetFloat("Welfare.MaxHearthPenalty");
            /// <summary>Bound town loyalty per week (reference) at index 100; scaled down to the penalty side.</summary>
            public static float LoyaltyPerWeekAtMax => GetFloat("Welfare.LoyaltyPerWeekAtMax");
            public static int RelationIntervalDays => GetInt("Welfare.RelationIntervalDays");
            public static int RelationChange => GetInt("Welfare.RelationChange");
            public static float RelationHigh => GetFloat("Welfare.RelationHigh");
            public static float RelationLow => GetFloat("Welfare.RelationLow");
        }

        public static class Returns
        {
            /// <summary>Base days (after construction) before ANY gold return starts; added to the project's own delay.</summary>
            public static int DelayDays => GetInt(Ids.ReturnDelayDays);
            /// <summary>Fraction by which each payout shrinks relative to the previous one (diminishing returns).</summary>
            /// <summary>Fraction the return drops per mod year (0.3 = -30%/year).</summary>
            public static float DecayPerYear => GetFloat(Ids.ReturnDecayPerYear);
            public static ReturnFrequency Frequency => GetEnum<ReturnFrequency>(Ids.ReturnFrequency);
            /// <summary>Once a payout falls below this value, the return ends.</summary>
            public static int MinPayout => GetInt(Ids.ReturnMinPayout);
            public static ReturnRecipient Recipient => GetEnum<ReturnRecipient>(Ids.ReturnRecipient);
        }

        public static class Risks
        {
            /// <summary>Common shape of the three built-in risks (Cold, Bandits, Disaster): ids "Risk.{name}.*".</summary>
            public sealed class RiskSettings
            {
                private readonly string _prefix;
                internal RiskSettings(string name) { _prefix = "Risk." + name + "."; }

                public bool Enabled => GetBool(_prefix + "Enabled");
                /// <summary>Base chance per village per day (0..1), before modifiers and mitigation.</summary>
                public float DailyChance => GetFloat(_prefix + "DailyChance");
                /// <summary>Base Hearth loss per occurrence.</summary>
                public float Severity => GetFloat(_prefix + "Severity");
                /// <summary>Multiplier on top of chance and severity (quick difficulty knob).</summary>
                public float Intensity => GetFloat(_prefix + "Intensity");
                /// <summary>Minimum days between two occurrences of this risk in the same village.</summary>
                public int CooldownDays => GetInt(_prefix + "CooldownDays");
            }

            public static RiskSettings Cold { get; } = new RiskSettings("Cold");
            public static RiskSettings Bandits { get; } = new RiskSettings("Bandits");
            public static RiskSettings Disaster { get; } = new RiskSettings("Disaster");

            public static bool ColdInSeason(TaleWorlds.CampaignSystem.CampaignTime.Seasons season) =>
                GetBool("Risk.Cold.Season." + season);

            /// <summary>Below this effective security (0-100), the bandit risk starts to grow.</summary>
            public static float BanditSecurityThreshold => GetFloat("Risk.Bandits.SecurityThreshold");
            /// <summary>Map radius in which bandit parties count as "nearby".</summary>
            public static float BanditNearbyRadius => GetFloat("Risk.Bandits.NearbyRadius");
            /// <summary>Added to the daily chance for each nearby bandit party.</summary>
            public static float BanditChancePerParty => GetFloat("Risk.Bandits.ChancePerParty");
            /// <summary>Lower/upper bounds of the bandit multiplier from effective security.</summary>
            public static float BanditMinSecurityFactor => GetFloat("Risk.Bandits.MinSecurityFactor");
            public static float BanditMaxSecurityFactor => GetFloat("Risk.Bandits.MaxSecurityFactor");
            /// <summary>False = risks only hit villages that already have a record (had some project).</summary>
            public static bool AffectAllVillages => GetBool("Risk.AffectAllVillages");
        }

        public static class LordAi
        {
            public static bool Enabled => GetBool("LordAi.Enabled");
            public static int MinGoldReserve => GetInt("LordAi.MinGoldReserve");
            /// <summary>Maximum fraction (0..1) of the gold above the reserve that a clan can spend per week.</summary>
            public static float MaxWeeklySpendFraction => GetFloat("LordAi.MaxWeeklySpendFraction");
            public static int DecisionIntervalDays => GetInt("LordAi.DecisionIntervalDays");
            public static int MaxProjectsPerDecision => GetInt("LordAi.MaxProjectsPerDecision");
            public static float MinInfluenceReserve => GetFloat("LordAi.MinInfluenceReserve");
            /// <summary>Projects scoring below this are never chosen.</summary>
            public static float MinScore => GetFloat("LordAi.MinScore");
            /// <summary>Score × (1 + this) when the project's AiRule.Condition matches the village.</summary>
            public static float ConditionBonus => GetFloat("LordAi.ConditionBonus");
            /// <summary>Score change per trait level for projects with tags the trait prefers.</summary>
            public static float TraitInfluence => GetFloat("LordAi.TraitInfluence");
            /// <summary>Payback (years) a trait-neutral lord accepts for income projects.</summary>
            public static float TargetPaybackYears => GetFloat("LordAi.TargetPaybackYears");
            /// <summary>Income projects slower than (lord target × this) are never chosen.</summary>
            public static float PaybackHardLimit => GetFloat("LordAi.PaybackHardLimit");
            /// <summary>Years added to the lord's target payback per trait level.</summary>
            public static float TraitPayback(string traitStringId) => GetFloat("LordAi.TraitPayback." + traitStringId, 0f);
            public static float ReturnWeight => GetFloat("LordAi.ReturnWeight");
            /// <summary>Random spread of the score (0.2 = ±20%).</summary>
            public static float Randomness => GetFloat("LordAi.Randomness");
            public static bool IncludeMinorFactions => GetBool("LordAi.IncludeMinorFactions");
            public static bool NotifyPlayerKingdom => GetBool("LordAi.NotifyPlayerKingdom");
            /// <summary>Project tags a trait prefers (comma-separated in the config).</summary>
            public static string TraitTags(string traitStringId) => GetString("LordAi.TraitTags." + traitStringId);

            /// <summary>Weight of a personality trait (Mercy, Valor, Honor, Generosity, Calculating) in the decision.</summary>
            public static float TraitWeight(string traitStringId) => GetFloat("LordAi.TraitWeight." + traitStringId, 0f);
        }

        public static class Projects
        {
            public static int MaxActivePerVillage => GetInt("Projects.MaxActivePerVillage");
            public static bool AllowForeignVillages => GetBool("Projects.AllowForeignVillages");
            public static bool PauseWhenRaided => GetBool("Projects.PauseWhenRaided");
            public static bool UnpaidUpkeepSuspends => GetBool("Projects.UnpaidUpkeepSuspends");
            /// <summary>Finished/cancelled projects kept per village in the save.</summary>
            public static int HistoryPerVillage => GetInt("Projects.HistoryPerVillage");

            // Dynamic settings, generated by the registry for each project (see DynamicSettings).
            public static bool IsEnabled(string projectId) => GetBool(DynamicSettings.ProjectEnabled(projectId), true);
            public static float CostMultiplier(string projectId) => GetFloat(DynamicSettings.ProjectCostMultiplier(projectId), 1f);
            public static float GainMultiplier(string projectId) => GetFloat(DynamicSettings.ProjectGainMultiplier(projectId), 1f);
        }

        public static class Events
        {
            public static bool IsEnabled(string eventId) => GetBool(DynamicSettings.EventEnabled(eventId), true);
            public static float ChanceMultiplier(string eventId) => GetFloat(DynamicSettings.EventChanceMultiplier(eventId), 1f);
        }

        /// <summary>External AI. All GLOBAL: they cost money / depend on the player's account, not on the save.</summary>
        public static class ExternalAi
        {
            public static bool Enabled => GetBool("Ai.Enabled");
            public static string Provider => GetString("Ai.Provider");
            public static string BaseUrl => GetString("Ai.BaseUrl");
            public static string Model => GetString("Ai.Model");
            /// <summary>SECRET. Never log; use ModLog.Redact if you need to show something.</summary>
            public static string ApiKey => GetString("Ai.ApiKey");
            public static int TimeoutSeconds => GetInt("Ai.TimeoutSeconds");
            public static int BatchSize => GetInt("Ai.BatchSize");
            public static bool CacheEnabled => GetBool("Ai.CacheEnabled");
            public static int CacheTtlDays => GetInt("Ai.CacheTtlDays");
            public static int FrequencyDays => GetInt("Ai.FrequencyDays");
            public static bool UseNarrative => GetBool("Ai.UseNarrative");
            public static bool AutoFallback => GetBool("Ai.AutoFallback");
            public static int MaxCallsPerDay => GetInt("Ai.MaxCallsPerDay");
            public static int MaxParallelRequests => GetInt("Ai.MaxParallelRequests");
            public static bool UseCustomPrompts => GetBool("Ai.UseCustomPrompts");
            /// <summary>Full prompts/answers in ai_traffic.log (never the key).</summary>
            public static bool LogTraffic => GetBool("Ai.LogTraffic");
            /// <summary>Sends response_format = json_object (OpenAI JSON mode); not every provider/model accepts it.</summary>
            public static bool JsonMode => GetBool("Ai.JsonMode");

            /// <summary>AI is only used if the mode is AI, it is on, and there is a key. Otherwise: rules.</summary>
            public static bool IsUsable => General.Mode == ModMode.Ai && Enabled && !string.IsNullOrWhiteSpace(ApiKey);
        }

        /// <summary>Clan political profiles (Ai/ClanProfiles).</summary>
        public static class AiProfiles
        {
            public static bool Enabled => GetBool("AiProfiles.Enabled");
            public static bool UseAi => GetBool("AiProfiles.UseAi");
            public static bool AiOnlyPlayerKingdom => GetBool("AiProfiles.AiOnlyPlayerKingdom");
            public static bool OthersLeaderOnly => GetBool("AiProfiles.OthersLeaderOnly");
            public static int IntervalDays => GetInt("AiProfiles.IntervalDays");
            public static bool RegenerateOnLeaderChange => GetBool("AiProfiles.RegenerateOnLeaderChange");
            public static float LeaderWeight => GetFloat("AiProfiles.LeaderWeight");
            public static float MemberWeight => GetFloat("AiProfiles.MemberWeight");
            public static int MaxMembers => GetInt("AiProfiles.MaxMembers");
            public static int BioMaxChars => GetInt("AiProfiles.BioMaxChars");
            public static bool UseChatAiBio => GetBool("AiProfiles.UseChatAiBio");
            public static bool UseEncyclopedia => GetBool("AiProfiles.UseEncyclopedia");
            public static int HistoryEntries => GetInt("AiProfiles.HistoryEntries");
            public static int RelationCandidates => GetInt("AiProfiles.RelationCandidates");
            public static int RelationThreshold => GetInt("AiProfiles.RelationThreshold");
            public static bool IncludeMinorFactions => GetBool("AiProfiles.IncludeMinorFactions");
            public static int RequestsPerDay => GetInt("AiProfiles.RequestsPerDay");
            public static string Model => GetString("AiProfiles.Model");
            public static float Temperature => GetFloat("AiProfiles.Temperature");
            public static int MaxTokens => GetInt("AiProfiles.MaxTokens");
            public static int SummaryMaxWords => GetInt("AiProfiles.SummaryMaxWords");
            public static int SummaryMaxChars => GetInt("AiProfiles.SummaryMaxChars");
            public static string Language => GetString("AiProfiles.Language");
        }

        /// <summary>Kingdom court (Court/CourtService). Needs the external AI.</summary>
        public static class Court
        {
            public static bool Enabled => GetBool("Court.Enabled");
            public static int JurySize => GetInt("Court.JurySize");
            public static CourtScope AutoScope => GetEnum<CourtScope>("Court.AutoScope");
            public static int SessionIntervalDays => GetInt("Court.SessionIntervalDays");
            public static float MinMotive => GetFloat("Court.MinMotive");
            public static float MotiveUnpaid => GetFloat("Court.MotiveUnpaid");
            public static float MotiveRaid => GetFloat("Court.MotiveRaid");
            public static int FactDays => GetInt("Court.FactDays");
            public static bool GrudgeOnly => GetBool("Court.GrudgeOnly");
            public static float RelationFactor => GetFloat("Court.RelationFactor");
            public static float TraitWeight => GetFloat("Court.TraitWeight");
            public static float RoleVictim => GetFloat("Court.RoleVictim");
            public static float RoleKin => GetFloat("Court.RoleKin");
            public static float RoleRuler => GetFloat("Court.RoleRuler");
            public static float RoleThird => GetFloat("Court.RoleThird");
            public static float MotiveExecution => GetFloat("Court.MotiveExecution");
            public static float MotiveFiefLost => GetFloat("Court.MotiveFiefLost");
            public static float MotiveRebellion => GetFloat("Court.MotiveRebellion");
            public static float MotiveMisrule => GetFloat("Court.MotiveMisrule");
            public static float MotiveRumor => GetFloat("Court.MotiveRumor");
            public static float MotiveHoard => GetFloat("Court.MotiveHoard");
            public static int MisruleLoyalty => GetInt("Court.MisruleLoyalty");
            public static int MisruleSecurity => GetInt("Court.MisruleSecurity");
            public static int MisruleDays => GetInt("Court.MisruleDays");
            public static int HoardMinFiefs => GetInt("Court.HoardMinFiefs");
            public static bool WorldEvents => GetBool("Court.WorldEvents");
            public static int RumorCount => GetInt("Court.RumorCount");
            public static int RumorMaxPerCase => GetInt("Court.RumorMaxPerCase");
            public static bool PlayerCanBeAccused => GetBool("Court.PlayerCanBeAccused");
            public static int PlayerMaxChars => GetInt("Court.PlayerMaxChars");
            /// <summary>"None", "F9".."F12".</summary>
            public static string ViewHotkey => GetString("Court.ViewHotkey");
            public static bool ViewHotkeyCtrl => GetBool("Court.ViewHotkeyCtrl");
            public static bool ExcludePlayerFromJury => GetBool("Court.ExcludePlayerFromJury");
            public static int AccuseInfluenceCost => GetInt("Court.AccuseInfluenceCost");
            public static int OverruleInfluenceCost => GetInt("Court.OverruleInfluenceCost");
            public static int ImmunityDays => GetInt("Court.ImmunityDays");
            public static int FineMax => GetInt("Court.FineMax");
            public static FineDestination FineDestination => GetEnum<FineDestination>("Court.FineDestination");
            public static bool AllowCompensation => GetBool("Court.AllowCompensation");
            public static int LordReserve => GetInt("Court.LordReserve");
            public static float MaxSpareFraction => GetFloat("Court.MaxSpareFraction");
            public static bool KingdomButton => GetBool("Court.KingdomButton");
            public static int ButtonMarginLeft => GetInt("Court.ButtonMarginLeft");
            public static int ButtonMarginBottom => GetInt("Court.ButtonMarginBottom");
            public static bool PetitionEnabled => GetBool("Court.PetitionEnabled");
            public static int PetitionInfluenceCost => GetInt("Court.PetitionInfluenceCost");
            public static int PetitionMin => GetInt("Court.PetitionMin");
            public static int PetitionMax => GetInt("Court.PetitionMax");
            public static int PetitionCooldownDays => GetInt("Court.PetitionCooldownDays");
            public static bool PetitionPlayerPays => GetBool("Court.PetitionPlayerPays");
            public static int PetitionSpendDays => GetInt("Court.PetitionSpendDays");
            public static float EmbezzleTolerance => GetFloat("Court.EmbezzleTolerance");
            public static float EmbezzleDetectChance => GetFloat("Court.EmbezzleDetectChance");
            public static bool AutoPetitions => GetBool("Court.AutoPetitions");
            public static float PetitionChance => GetFloat("Court.PetitionChance");
            public static float PetitionGreedMarkup => GetFloat("Court.PetitionGreedMarkup");
            public static int RelationPenaltyMax => GetInt("Court.RelationPenaltyMax");
            public static int RenownPenaltyMax => GetInt("Court.RenownPenaltyMax");
            public static bool FiefPenalty => GetBool("Court.FiefPenalty");
            public static bool FiefPenaltyKeepLast => GetBool("Court.FiefPenaltyKeepLast");
            public static CourtExpelMode ExpelMode => GetEnum<CourtExpelMode>("Court.ExpelMode");
            public static int ConvictRelation => GetInt("Court.ConvictRelation");
            public static int AcquitRelation => GetInt("Court.AcquitRelation");
            public static int JurorVoteRelation => GetInt("Court.JurorVoteRelation");
            public static int JurorVoteRelationAccuser => GetInt("Court.JurorVoteRelationAccuser");
            public static int SpeechRelationMax => GetInt("Court.SpeechRelationMax");
            public static int MaxStoredCases => GetInt("Court.MaxStoredCases");
            public static bool NotifyChatAi => GetBool("Court.NotifyChatAi");
            public static CourtNews PublicNews => GetEnum<CourtNews>("Court.PublicNews");
            public static CourtScope ShowResult => GetEnum<CourtScope>("Court.ShowResult");
            public static int HistoryEntries => GetInt("Court.HistoryEntries");
            public static int BioMaxChars => GetInt("Court.BioMaxChars");
            public static int SpeechMaxWords => GetInt("Court.SpeechMaxWords");
            public static string Language => GetString("Court.Language");
            public static string Model => GetString("Court.Model");
            public static float Temperature => GetFloat("Court.Temperature");
            public static int MaxTokens => GetInt("Court.MaxTokens");
        }

        public static class Ui
        {
            public static bool ShowGain => GetBool("Ui.ShowGain");
            public static bool ShowAiRule => GetBool("Ui.ShowAiRule");
            public static bool ShowPositive => GetBool("Ui.ShowPositive");
            public static bool ShowNegative => GetBool("Ui.ShowNegative");
            public static bool ShowCost => GetBool("Ui.ShowCost");
            public static ProjectListSort SortBy => GetEnum<ProjectListSort>("Ui.SortBy");
            public static bool SortDescending => GetBool("Ui.SortDescending");
            public static int MaxRows => GetInt("Ui.MaxRows");
        }

        /// <summary>Dev panel (WebView2). All global.</summary>
        public static class Dev
        {
            public static bool PanelEnabled => GetBool("Dev.PanelEnabled");
            /// <summary>"None", "F9".."F12".</summary>
            public static string PanelHotkey => GetString("Dev.PanelHotkey");
            public static bool PanelHotkeyCtrl => GetBool("Dev.PanelHotkeyCtrl");
            public static int PanelWidthPercent => GetInt("Dev.PanelWidthPercent");
            public static int LogBufferSize => GetInt("Dev.LogBufferSize");
            public static int RefreshMs => GetInt("Dev.RefreshMs");
        }

        public static class Extensibility
        {
            public static bool AllowThirdPartyProjects => GetBool("Ext.AllowThirdPartyProjects");
            public static bool AllowThirdPartyEvents => GetBool("Ext.AllowThirdPartyEvents");
            /// <summary>On: any warning (unknown effect, suspicious value) rejects the project. Off: the problematic item is ignored.</summary>
            public static bool StrictValidation => GetBool("Ext.StrictValidation");
            public static LogLevel LogLevel => GetEnum<LogLevel>(Ids.LogLevel);
        }
    }
}
