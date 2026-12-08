using System;
using System.Linq;
using TaleWorlds.CampaignSystem;
using Statecraft.Api;
using Statecraft.Infrastructure;

namespace Statecraft.State
{
    /// <summary>
    /// Owns the persisted state. ALWAYS registered (even with the mod disabled in the settings): otherwise
    /// a save made with the mod off would lose the existing investments. The gameplay behaviors (step 3+)
    /// are the ones that respect General.Enabled.
    /// </summary>
    public sealed class StatecraftStateBehavior : CampaignBehaviorBase
    {
        /// <summary>
        /// Explicit, fixed StringId. The game indexes the behavior's save data by this id; the default would be the type
        /// name, and renaming the class would lose the saves. Never change this value.
        /// </summary>
        // Legacy ids from before the rename to Statecraft: the saves are indexed by them. Never change.
        public const string BehaviorId = "VillageInvest_State";

        private const string StateKey = "VillageInvest.State.json";

        /// <summary>
        /// The game's save system writes each string with a 16-bit length (TaleWorlds.SaveSystem logs "encoded string
        /// length N exceeds short.MaxValue and will wrap"), and a save with a longer string can no longer be loaded
        /// ("Source array was not long enough"). So the JSON goes in pieces: the first piece under StateKey (as before),
        /// the count under PartsKey and the rest under StateKey + ".1", ".2"... A piece has at most PartChars characters,
        /// which stays under the limit even if every character took 4 bytes. Saves without PartsKey load as before.
        /// </summary>
        private const string PartsKey = "VillageInvest.State.parts";
        private const int PartChars = 8000;

        private string _json;

        public StatecraftStateBehavior() : base(BehaviorId)
        {
            Current = new StatecraftState();
        }

        /// <summary>State of the current campaign. Null outside a campaign.</summary>
        public static StatecraftState Current { get; private set; }

        /// <summary>Hard reset (Infrastructure/HardReset): the campaign continues with this state; the next save stores it.</summary>
        internal static void Replace(StatecraftState state) => Current = state ?? new StatecraftState();

        public override void RegisterEvents()
        {
            // "NonSerialized" listener: the subscription is not saved (the default for mods). We re-subscribe on every load.
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);
        }

        public override void SyncData(IDataStore dataStore)
        {
            // Called by the game when saving (IsSaving) and when loading (IsLoading), BEFORE OnSessionLaunched.
            // We save a single string: see StateSerializer for why that keeps the mod removable.
            if (dataStore.IsSaving)
            {
                try
                {
                    // History limit comes from the config (Projects.HistoryPerVillage); without config we do not trim.
                    if (Config.StatecraftConfig.IsLoaded)
                    {
                        var keep = Config.StatecraftConfig.Projects.HistoryPerVillage;
                        foreach (var record in Current.Villages.Values) record.TrimHistory(keep);
                    }
                    _json = StateSerializer.Serialize(Current);
                }
                catch (Exception ex)
                {
                    // Failing to serialize must NEVER prevent the game from saving: we keep the last valid JSON.
                    ModLog.Error("State: failed to serialize; the save will keep the previously loaded state.", ex);
                }
            }

            SyncJson(dataStore);

            if (dataStore.IsLoading)
            {
                Current = StateSerializer.Deserialize(_json);
                ModLog.Info($"State: loaded ({Current.Villages.Count} village(s) with data, {_json?.Length ?? 0} bytes).");
            }
        }

        private void SyncJson(IDataStore dataStore)
        {
            if (dataStore.IsSaving)
            {
                var json = _json ?? "";
                var count = Math.Max(1, (json.Length + PartChars - 1) / PartChars);
                var first = json.Length > PartChars ? json.Substring(0, PartChars) : json;
                dataStore.SyncData(StateKey, ref first);
                dataStore.SyncData(PartsKey, ref count);
                for (var i = 1; i < count; i++)
                {
                    var part = json.Substring(i * PartChars, Math.Min(PartChars, json.Length - i * PartChars));
                    dataStore.SyncData(StateKey + "." + i, ref part);
                }
                return;
            }

            string head = null;
            var parts = 1;
            dataStore.SyncData(StateKey, ref head);
            dataStore.SyncData(PartsKey, ref parts);
            if (parts <= 1) { _json = head; return; }
            var sb = new System.Text.StringBuilder(head ?? "", parts * PartChars);
            for (var i = 1; i < parts; i++)
            {
                string part = null;
                if (!dataStore.SyncData(StateKey + "." + i, ref part) || part == null)
                {
                    ModLog.Warn($"State: piece {i} of {parts} is missing from the save; starting from an empty state.");
                    _json = null;
                    return;
                }
                sb.Append(part);
            }
            _json = sb.ToString();
        }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            StatecraftRuntime.OnSessionLaunched();
            ReconcileOrphans();
        }

        /// <summary>
        /// Projects whose definition disappeared (third-party mod removed) become Orphaned: frozen, no effect,
        /// but kept in the save. If the mod comes back, they go back to their normal status.
        /// </summary>
        private static void ReconcileOrphans()
        {
            var orphaned = 0;
            var restored = 0;
            foreach (var instance in Current.Villages.Values.SelectMany(v => v.Active))
            {
                var exists = VillageProjectRegistry.Get(instance.ProjectId) != null;
                if (!exists && instance.Status != ProjectStatus.Orphaned)
                {
                    // We store the real status in EndReason to restore it later.
                    instance.EndReason = "orphan:" + instance.Status;
                    instance.Status = ProjectStatus.Orphaned;
                    orphaned++;
                }
                else if (exists && instance.Status == ProjectStatus.Orphaned)
                {
                    var previous = instance.EndReason?.StartsWith("orphan:") == true ? instance.EndReason.Substring(7) : null;
                    instance.Status = Enum.TryParse(previous, out ProjectStatus status) ? status : ProjectStatus.Operating;
                    instance.EndReason = null;
                    restored++;
                }
            }
            if (orphaned > 0) ModLog.Warn($"State: {orphaned} project(s) without a definition (mod removed?) were frozen as Orphaned.");
            if (restored > 0) ModLog.Info($"State: {restored} orphaned project(s) found their definition again and were reactivated.");
        }

        internal static void ClearSession() => Current = null;
    }
}
