using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Statecraft.Infrastructure;

namespace Statecraft.State
{
    /// <summary>
    /// State ⇄ JSON conversion. Uses the Newtonsoft.Json that ships with the game (no extra DLL).
    ///
    /// Why JSON in a string instead of [SaveableClass]/SaveableTypeDefiner:
    /// the game's save system records the TYPE of each saved object. With our own types in the save, removing the mod
    /// leaves types the game cannot resolve when loading. A string is a native type: the save keeps loading without the
    /// mod (the "Statecraft" entry is simply ignored). That is what makes the mod REMOVABLE.
    /// </summary>
    public static class StateSerializer
    {
        private static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            // Never TypeNameHandling: besides being unnecessary, it would be an attack vector with shared saves.
            TypeNameHandling = TypeNameHandling.None,
            NullValueHandling = NullValueHandling.Ignore,
            MissingMemberHandling = MissingMemberHandling.Ignore,
            Formatting = Formatting.None,
            Converters = { new StringEnumConverter() },
            Culture = System.Globalization.CultureInfo.InvariantCulture
        };

        public static string Serialize(StatecraftState state) => JsonConvert.SerializeObject(state, Settings);

        /// <summary>
        /// Never throws. Corrupt JSON → empty state + backup of the raw text to
        /// Documents\...\Configs\Statecraft\corrupt-state-*.json (for diagnostics/recovery).
        /// </summary>
        public static StatecraftState Deserialize(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new StatecraftState();
            try
            {
                var state = JsonConvert.DeserializeObject<StatecraftState>(json, Settings) ?? new StatecraftState();
                Migrate(state);
                Normalize(state);
                return state;
            }
            catch (Exception ex)
            {
                var backup = TryBackup(json);
                ModLog.Error($"State: corrupt save data; starting with empty state. Original copy: {backup ?? "(could not save)"}", ex);
                return new StatecraftState();
            }
        }

        private static void Migrate(StatecraftState state)
        {
            if (state.SchemaVersion > StatecraftState.CurrentSchemaVersion)
                ModLog.Warn($"State: save created by a NEWER version of the mod (schema {state.SchemaVersion}). Unknown fields will be lost when saving.");
            // Future migrations: if (state.SchemaVersion < 2) { ...; state.SchemaVersion = 2; }
            state.SchemaVersion = StatecraftState.CurrentSchemaVersion;
        }

        /// <summary>JSON can bring nulls into collections (manual editing, old versions): normalize so the code never sees null.</summary>
        private static void Normalize(StatecraftState state)
        {
            if (state.Villages == null) state.Villages = new System.Collections.Generic.Dictionary<string, VillageRecord>();
            if (state.ChatDealLastDay == null) state.ChatDealLastDay = new System.Collections.Generic.Dictionary<string, double>();
            if (state.ClanProfiles == null) state.ClanProfiles = new System.Collections.Generic.Dictionary<string, ClanProfile>();
            if (state.Courts == null) state.Courts = new System.Collections.Generic.List<CourtCase>();
            state.Courts.RemoveAll(c => c == null);
            foreach (var c in state.Courts)
            {
                if (c.Jury == null) c.Jury = new System.Collections.Generic.List<string>();
                if (c.Lines == null) c.Lines = new System.Collections.Generic.List<CourtLine>();
                if (c.Effects == null) c.Effects = new System.Collections.Generic.List<CourtEffect>();
                if (c.Done == null) c.Done = new System.Collections.Generic.List<string>();
                if (c.Grievances == null) c.Grievances = new System.Collections.Generic.List<string>();
                c.Lines.RemoveAll(l => l == null);
                // A save made while waiting for the AI: the request died with the session.
                if (c.Status == CourtStatus.Pending) { c.Status = CourtStatus.Archived; c.Note = "interrupted (game saved while the court was deliberating)"; }
            }
            if (state.NextCourtId < 1) state.NextCourtId = 1;
            if (state.CourtImmuneUntil == null) state.CourtImmuneUntil = new System.Collections.Generic.Dictionary<string, double>();
            if (state.CourtNextSession == null) state.CourtNextSession = new System.Collections.Generic.Dictionary<string, double>();
            if (state.PetitionCooldownUntil == null) state.PetitionCooldownUntil = new System.Collections.Generic.Dictionary<string, double>();
            if (state.CourtFacts == null) state.CourtFacts = new System.Collections.Generic.List<CourtFact>();
            state.CourtFacts.RemoveAll(f => f == null || string.IsNullOrEmpty(f.HeroId) || string.IsNullOrEmpty(f.Kind) || f.Kind == "affair"); // "affair" (Dramalord) was removed
            if (state.MisruleDays == null) state.MisruleDays = new System.Collections.Generic.Dictionary<string, int>();
            foreach (var key in System.Linq.Enumerable.ToList(state.ClanProfiles.Keys))
            {
                var p = state.ClanProfiles[key];
                if (p == null || string.IsNullOrEmpty(p.ClanId)) { state.ClanProfiles.Remove(key); continue; }
                if (p.Values == null) p.Values = new System.Collections.Generic.List<string>();
                if (p.Allies == null) p.Allies = new System.Collections.Generic.List<string>();
                if (p.Enemies == null) p.Enemies = new System.Collections.Generic.List<string>();
            }
            foreach (var pair in state.Villages)
            {
                var r = pair.Value;
                if (r == null) continue;
                r.SettlementId = r.SettlementId ?? pair.Key;
                r.Active = r.Active ?? new System.Collections.Generic.List<ProjectInstance>();
                r.Completed = r.Completed ?? new System.Collections.Generic.List<ProjectInstance>();
                r.LastEventDay = r.LastEventDay ?? new System.Collections.Generic.Dictionary<string, double>();
                r.Log = r.Log ?? new System.Collections.Generic.List<VillageLogEntry>();
                r.Log.RemoveAll(e => e == null || string.IsNullOrEmpty(e.Kind));
                r.Active.RemoveAll(p => p == null || string.IsNullOrEmpty(p.ProjectId));
                r.Completed.RemoveAll(p => p == null || string.IsNullOrEmpty(p.ProjectId));
                foreach (var p in r.Active) p.Accumulators = p.Accumulators ?? new System.Collections.Generic.Dictionary<string, float>();
            }
            // Removes null entries without changing the dictionary while iterating over it.
            foreach (var key in new System.Collections.Generic.List<string>(state.Villages.Keys))
                if (state.Villages[key] == null) state.Villages.Remove(key);
        }

        private static string TryBackup(string json)
        {
            try
            {
                Directory.CreateDirectory(ModPaths.UserDataDirectory);
                var path = Path.Combine(ModPaths.UserDataDirectory, $"corrupt-state-{DateTime.Now:yyyyMMdd-HHmmss}.json");
                File.WriteAllText(path, json);
                return path;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
