using System;
using System.IO;
using System.Linq;
using System.Reflection;
using TaleWorlds.ModuleManager;
using Statecraft.Infrastructure;

namespace Statecraft.Integration
{
    /// <summary>
    /// Detection and loading of optional mods (soft dependencies).
    ///
    /// Pattern used: checking the module ID is not enough. Total conversions bundle MCM/Harmony
    /// under a different module ID, and a module can be active with a DLL that failed to load.
    /// So "available" means "the ASSEMBLY is loaded in the AppDomain"; the module ID is only used for diagnostics.
    /// </summary>
    public static class OptionalIntegrations
    {
        public const string McmModuleId = "Bannerlord.MBOptionScreen";
        public const string McmAssemblyName = "MCMv5";
        private const string McmBridgeFile = "Statecraft.MCM.dll";
        private const string McmBridgeType = "Statecraft.MCM.McmBridge";

        /// <summary>MCM integration, or null if MCM is missing/incompatible.</summary>
        public static IMcmIntegration Mcm { get; private set; }

        /// <summary>True once the MCM bridge has loaded and initialized successfully.</summary>
        public static bool IsMcmActive => Mcm != null;

        /// <summary>Turns off the MCM integration for the rest of the session (e.g. the global screen failed to register):
        /// half-working MCM is worse than none, because the player would edit screens that change nothing.</summary>
        public static void DisableMcm(string reason)
        {
            if (Mcm == null) return;
            Mcm = null;
            ModLog.Warn($"MCM integration disabled: {reason}. Using the fallback file.");
        }

        public static bool IsModuleActive(string moduleId)
        {
            try { return ModuleHelper.IsModuleActive(moduleId); }
            catch (Exception) { return false; }
        }

        public static bool IsAssemblyLoaded(string simpleName) =>
            AppDomain.CurrentDomain.GetAssemblies().Any(a =>
            {
                try { return string.Equals(a.GetName().Name, simpleName, StringComparison.OrdinalIgnoreCase); }
                catch (Exception) { return false; }
            });

        /// <summary>
        /// Loads Statecraft.MCM.dll only if MCMv5 is present. Call in OnBeforeInitialModuleScreenSetAsRoot:
        /// by then every module (including MCM, which loads MCMv5.dll dynamically) has run OnSubModuleLoad.
        /// Never throws; on any failure the mod falls back to the XML/file defaults.
        /// </summary>
        public static void TryLoadMcmBridge()
        {
            var moduleActive = IsModuleActive(McmModuleId);
            var assemblyLoaded = IsAssemblyLoaded(McmAssemblyName);
            ModLog.Debug($"MCM: module '{McmModuleId}' active={moduleActive}, assembly '{McmAssemblyName}' loaded={assemblyLoaded}");

            if (!assemblyLoaded)
            {
                ModLog.Info(moduleActive
                    ? "MCM module is active but MCMv5.dll was not loaded; using default config (XML/file)."
                    : "MCM not found; using default config (XML/file).");
                return;
            }

            var bridgePath = Path.Combine(ModPaths.BinDirectory, McmBridgeFile);
            if (!File.Exists(bridgePath))
            {
                ModLog.Warn($"MCM is present but {McmBridgeFile} is missing from {ModPaths.BinDirectory}; using default config.");
                return;
            }

            try
            {
                var assembly = Assembly.LoadFrom(bridgePath);
                var type = assembly.GetType(McmBridgeType, throwOnError: true);
                var init = type.GetMethod("Initialize", BindingFlags.Public | BindingFlags.Static)
                           ?? throw new MissingMethodException(McmBridgeType, "Initialize");
                Mcm = init.Invoke(null, null) as IMcmIntegration;
                ModLog.Info(IsMcmActive ? "MCM bridge active." : "MCM bridge did not initialize; using default config.");
            }
            catch (Exception ex)
            {
                // Typical case: an MCM version incompatible with the one we compiled against (TypeLoadException / MissingMethodException).
                Mcm = null;
                ModLog.Error("Failed to load the MCM bridge; using default config.", (ex as TargetInvocationException)?.InnerException ?? ex);
            }
        }
    }
}
