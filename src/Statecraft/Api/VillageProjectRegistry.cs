using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Statecraft.Config;
using Statecraft.Infrastructure;
using Statecraft.Projects;

namespace Statecraft.Api
{
    /// <summary>
    /// PUBLIC registry of projects. Call <see cref="Register"/> in your mod's OnGameStart:
    /// <code>
    /// protected override void OnGameStart(Game game, IGameStarter starter)
    /// {
    ///     if (game.GameType is Campaign) VillageProjectRegistry.Register(new LibraryProject());
    /// }
    /// </code>
    /// An invalid project is rejected with a clear log entry (Documents\...\Configs\Statecraft\Statecraft.log)
    /// and never takes down the game. To avoid a hard dependency on Statecraft, see docs/API.md.
    /// </summary>
    public static class VillageProjectRegistry
    {
        private static readonly Registry<IVillageProject> Inner =
            new Registry<IVillageProject>("Project", p => p.Id, ProjectValidator.Validate);

        private static readonly string OwnAssemblyName = typeof(VillageProjectRegistry).Assembly.GetName().Name;

        /// <summary>Raised when the set of projects changes after the session has started (late registration).</summary>
        public static event Action Changed
        {
            add => Inner.Changed += value;
            remove => Inner.Changed -= value;
        }

        /// <summary>Registers a project. Returns false if it was rejected (see the log).</summary>
        [MethodImpl(MethodImplOptions.NoInlining)] // so that GetCallingAssembly sees the caller
        public static bool Register(IVillageProject project)
        {
            var source = Assembly.GetCallingAssembly().GetName().Name;
            var isThirdParty = !string.Equals(source, OwnAssemblyName, StringComparison.Ordinal);
            return Inner.Register(project, source, isThirdParty, fromXml: false, StatecraftConfig.Extensibility.StrictValidation);
        }

        /// <summary>Projects usable now: valid, enabled in MCM, allowed (third-party) and not disabled by an error.</summary>
        public static IReadOnlyList<IVillageProject> Available =>
            Inner.Snapshot().Where(IsUsable).Select(e => e.Item).ToList();

        /// <summary>Every registered project, including those disabled in MCM (useful for UI/diagnostics).</summary>
        public static IReadOnlyList<IVillageProject> All => Inner.Snapshot().Select(e => e.Item).ToList();

        /// <summary>Projects whose settings should appear in MCM (everything registered, third-party only if allowed).</summary>
        internal static IReadOnlyList<IVillageProject> ForSettings =>
            Inner.Snapshot().Where(e => !e.IsThirdParty || StatecraftConfig.Extensibility.AllowThirdPartyProjects).Select(e => e.Item).ToList();

        public static IVillageProject Get(string projectId) => Inner.GetEntry(projectId)?.Item;

        public static bool IsAvailable(string projectId)
        {
            var e = Inner.GetEntry(projectId);
            return e != null && IsUsable(e);
        }

        public static bool IsThirdParty(string projectId) => Inner.GetEntry(projectId)?.IsThirdParty ?? false;

        /// <summary>Module/assembly that registered the project.</summary>
        public static string GetSource(string projectId) => Inner.GetEntry(projectId)?.Source;

        /// <summary>Current value (MCM/defaults) of a parameter declared in IVillageProject.Parameters.</summary>
        public static float GetParameter(string projectId, string parameterId)
        {
            var project = Get(projectId);
            var declared = project?.Parameters?.FirstOrDefault(p => p.Id == parameterId);
            var fallback = declared?.DefaultValue ?? 0f;
            var settingId = DynamicSettings.ProjectParameter(projectId, parameterId);
            if (!StatecraftConfig.Schema.TryGet(settingId, out var def)) return fallback;
            switch (StatecraftConfig.Resolve(settingId))
            {
                case bool b: return b ? 1f : 0f;
                case int i: return i;
                case float f: return f;
                default: return fallback;
            }
        }

        // ── Internal: used by the mod's session lifecycle ──

        internal static bool IsFrozen => Inner.IsFrozen;

        /// <summary>True if a hook of the project threw in this session (its custom logic is no longer called).</summary>
        internal static bool IsDisabledForSession(string projectId) => Inner.GetEntry(projectId)?.DisabledReason != null;

        internal static void ReloadXmlProjects()
        {
            Inner.RemoveXmlEntries();
            var strict = StatecraftConfig.Extensibility.StrictValidation;
            var accepted = 0;
            var loaded = ProjectXmlLoader.LoadFromActiveModules();
            foreach (var lp in loaded)
            {
                var isThirdParty = !string.Equals(lp.ModuleId, ModPaths.ModuleId, StringComparison.OrdinalIgnoreCase);
                if (Inner.Register(lp.Project, lp.ModuleId, isThirdParty, fromXml: true, strict)) accepted++;
            }
            ModLog.Info($"Projects: {accepted}/{loaded.Count} project(s) from XML accepted.");
        }

        internal static void Freeze() => Inner.Freeze();
        internal static void ResetSession() => Inner.ResetSession();
        internal static void DisableForSession(string projectId, string reason) => Inner.DisableForSession(projectId, reason);

        private static bool IsUsable(Registry<IVillageProject>.Entry e) =>
            e.DisabledReason == null
            && (!e.IsThirdParty || StatecraftConfig.Extensibility.AllowThirdPartyProjects)
            && StatecraftConfig.Projects.IsEnabled(e.Id);
    }

    /// <summary>PUBLIC registry of events (risks/opportunities). Same rules as <see cref="VillageProjectRegistry"/>.</summary>
    public static class VillageEventRegistry
    {
        private static readonly Registry<IVillageEvent> Inner =
            new Registry<IVillageEvent>("Event", e => e.Id, ProjectValidator.Validate);

        private static readonly string OwnAssemblyName = typeof(VillageEventRegistry).Assembly.GetName().Name;

        public static event Action Changed
        {
            add => Inner.Changed += value;
            remove => Inner.Changed -= value;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool Register(IVillageEvent villageEvent)
        {
            var source = Assembly.GetCallingAssembly().GetName().Name;
            var isThirdParty = !string.Equals(source, OwnAssemblyName, StringComparison.Ordinal);
            return Inner.Register(villageEvent, source, isThirdParty, fromXml: false, StatecraftConfig.Extensibility.StrictValidation);
        }

        public static IReadOnlyList<IVillageEvent> Available =>
            Inner.Snapshot().Where(IsUsable).Select(e => e.Item).ToList();

        public static IReadOnlyList<IVillageEvent> All => Inner.Snapshot().Select(e => e.Item).ToList();

        internal static IReadOnlyList<IVillageEvent> ForSettings =>
            Inner.Snapshot().Where(e => !e.IsThirdParty || StatecraftConfig.Extensibility.AllowThirdPartyEvents).Select(e => e.Item).ToList();

        public static IVillageEvent Get(string eventId) => Inner.GetEntry(eventId)?.Item;
        public static bool IsThirdParty(string eventId) => Inner.GetEntry(eventId)?.IsThirdParty ?? false;
        public static string GetSource(string eventId) => Inner.GetEntry(eventId)?.Source;

        public static float GetParameter(string eventId, string parameterId)
        {
            var ev = Get(eventId);
            var declared = ev?.Parameters?.FirstOrDefault(p => p.Id == parameterId);
            var fallback = declared?.DefaultValue ?? 0f;
            var settingId = DynamicSettings.EventParameter(eventId, parameterId);
            if (!StatecraftConfig.Schema.TryGet(settingId, out _)) return fallback;
            switch (StatecraftConfig.Resolve(settingId))
            {
                case bool b: return b ? 1f : 0f;
                case int i: return i;
                case float f: return f;
                default: return fallback;
            }
        }

        internal static bool IsFrozen => Inner.IsFrozen;
        internal static void Freeze() => Inner.Freeze();
        internal static void ResetSession() => Inner.ResetSession();
        internal static void DisableForSession(string eventId, string reason) => Inner.DisableForSession(eventId, reason);

        internal static void ReloadXmlEvents()
        {
            Inner.RemoveXmlEntries();
            var strict = StatecraftConfig.Extensibility.StrictValidation;
            var accepted = 0;
            var loaded = Events.EventXmlLoader.LoadFromActiveModules();
            foreach (var le in loaded)
            {
                var isThirdParty = !string.Equals(le.ModuleId, ModPaths.ModuleId, StringComparison.OrdinalIgnoreCase);
                if (Inner.Register(le.Event, le.ModuleId, isThirdParty, fromXml: true, strict)) accepted++;
            }
            ModLog.Info($"Events: {accepted}/{loaded.Count} event(s) from XML accepted.");
        }

        private static bool IsUsable(Registry<IVillageEvent>.Entry e) =>
            e.DisabledReason == null
            && (!e.IsThirdParty || StatecraftConfig.Extensibility.AllowThirdPartyEvents)
            && StatecraftConfig.Events.IsEnabled(e.Id);
    }
}
