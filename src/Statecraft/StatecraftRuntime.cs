using System;
using System.IO;
using TaleWorlds.CampaignSystem;
using Statecraft.Api;
using Statecraft.Config;
using Statecraft.Infrastructure;
using Statecraft.Integration;
using Statecraft.State;

namespace Statecraft
{
    /// <summary>
    /// Orchestrates the mod's lifecycle. SubModule only forwards the game's calls here;
    /// the ORDER of operations is concentrated here because it is what matters most:
    ///
    ///  OnSubModuleLoad     → log, config schema/defaults (XML)
    ///  Main menu           → MCM (global screen) or fallback file
    ///  OnGameStart         → registers the behaviors (state always; gameplay in step 3)
    ///  SyncData (load)     → state restored
    ///  OnSessionLaunched   → XML projects reloaded, registries frozen, dynamic settings,
    ///                        MCM per-project and per-save screens, orphan reconciliation
    ///  OnGameEnd           → clears session state (the AppDomain survives between saves)
    /// </summary>
    internal static class StatecraftRuntime
    {
        private static JsonFileConfigLayer _fileLayer;
        private static bool _subscribedToRegistries;

        public static void OnSubModuleLoad()
        {
            // Optional ChatAi bridge: only subscribes to our events; ChatAi itself is looked up lazily (reflection).
            Integration.ChatAiBridge.Initialize();
            Engine.VillageLog.Initialize();
            var migrated = LegacyMigration.Run(); // before the log and the MCM read their files
            ModLog.Initialize(ModPaths.UserDataDirectory);
            foreach (var line in migrated) ModLog.Info("Rename: " + line);
            ModLog.Info($"Statecraft v{typeof(StatecraftRuntime).Assembly.GetName().Version} loading. Module: {ModPaths.ModuleDirectory}");
            StatecraftConfig.LoadDefaults(Path.Combine(ModPaths.ModuleDirectory, "ModuleData"));
            // Dev panel log buffer starts with the XML defaults (MCM values are synced later, see DevPanelLauncher).
            if (StatecraftConfig.IsLoaded)
            {
                LogBuffer.Capacity = StatecraftConfig.Dev.LogBufferSize;
                LogBuffer.Enabled = StatecraftConfig.Dev.PanelEnabled;
            }
        }

        public static void OnMainMenuReady()
        {
            ModLog.MarkMainThread();
            OptionalIntegrations.TryLoadMcmBridge();
            var mcm = OptionalIntegrations.Mcm;
            if (mcm != null)
            {
                try
                {
                    mcm.RegisterGlobal(StatecraftConfig.Schema);
                    StatecraftConfig.AddLayer(mcm.GlobalLayer, StatecraftConfig.PriorityMcmGlobal);
                    StatecraftConfig.AddLayer(mcm.PerSaveLayer, StatecraftConfig.PriorityMcmPerSave);
                    return;
                }
                catch (Exception ex)
                {
                    ModLog.Error("MCM: failed to register the settings screen.", ex);
                    OptionalIntegrations.DisableMcm("global screen registration failed");
                }
            }

            _fileLayer = new JsonFileConfigLayer(ModPaths.UserDataDirectory);
            _fileLayer.Reload(StatecraftConfig.Schema);
            StatecraftConfig.AddLayer(_fileLayer, StatecraftConfig.PriorityFile);
        }

        public static void OnCampaignStart(CampaignGameStarter starter)
        {
            // The state behavior is ALWAYS registered (see StatecraftStateBehavior).
            starter.AddBehavior(new StatecraftStateBehavior());

            if (!StatecraftConfig.IsLoaded)
            {
                ModLog.Error("Config did not load: only the state will be preserved; no gameplay in this session.");
                return;
            }
            // Gameplay behaviors (they check General.Enabled themselves, so the switch works live).
            starter.AddBehavior(new Engine.ProjectEngineBehavior());
            starter.AddBehavior(new Engine.VillageRiskBehavior());
            starter.AddBehavior(new Engine.WelfareBehavior());
            starter.AddBehavior(new Engine.VillageLogBehavior());
            starter.AddBehavior(new Integration.ChatAiDossierBehavior());
            starter.AddBehavior(new Integration.ChatAiDealsBehavior());
            starter.AddBehavior(new Ai.ClanProfileBehavior());
            starter.AddBehavior(new Court.CourtSchedulerBehavior());
            starter.AddBehavior(new LordAi.LordAiBehavior());
            starter.AddBehavior(new UI.VillageMenuBehavior());
        }

        public static void OnSessionLaunched()
        {
            if (!_subscribedToRegistries)
            {
                // Late registration (after the session starts) regenerates the MCM entries.
                VillageProjectRegistry.Changed += RebuildDynamicSettings;
                VillageEventRegistry.Changed += RebuildDynamicSettings;
                _subscribedToRegistries = true;
            }

            VillageProjectRegistry.ReloadXmlProjects();
            VillageEventRegistry.ReloadXmlEvents();
            Engine.VillageRiskBehavior.InvalidateCache();
            VillageProjectRegistry.Freeze();
            VillageEventRegistry.Freeze();
            RebuildDynamicSettings();

            // Welfare → production needs Harmony (soft dependency); without it only that effect is off.
            Integration.WelfarePatchLoader.TryApply();

            var mcm = OptionalIntegrations.Mcm;
            if (mcm != null)
            {
                try { mcm.RegisterPerSave(StatecraftConfig.Schema); }
                catch (Exception ex) { ModLog.Error("MCM: failed to register the per-save screen.", ex); }
            }
            else
            {
                _fileLayer?.Reload(StatecraftConfig.Schema); // picks up file edits + new project keys
            }

            ModLog.Info($"Session started: {VillageProjectRegistry.Available.Count}/{VillageProjectRegistry.All.Count} project(s) available, " +
                        $"{VillageEventRegistry.Available.Count}/{VillageEventRegistry.All.Count} event(s). Mod {(StatecraftConfig.General.Enabled ? "ON" : "OFF")}.");
        }

        public static void OnGameEnd()
        {
            ModLog.Info("Campaign ended; clearing session state.");
            UI.VillageProjectsScreen.Close();
            VillageProjectRegistry.ResetSession();
            VillageEventRegistry.ResetSession();
            StatecraftStateBehavior.ClearSession();
            ActivityTracker.Reset();
            Statecraft.Engine.VillageTerrain.Reset();
            Integration.ChatAiDossier.Reset();
            Integration.ChatAiDeals.Reset();
            Ai.ClanProfiles.Reset();
            Court.CourtService.Reset();
            Court.CourtUi.Reset();
            Statecraft.Engine.Welfare.Reset();
            try { OptionalIntegrations.Mcm?.UnregisterPerSave(); }
            catch (Exception ex) { ModLog.Error("MCM: failed to remove the per-save screen.", ex); }
        }

        private static void RebuildDynamicSettings()
        {
            DynamicSettings.Rebuild(StatecraftConfig.Schema, VillageProjectRegistry.ForSettings, VillageEventRegistry.ForSettings);
            ModLog.Debug($"Config: {StatecraftConfig.Schema.Dynamic.Count} dynamic setting(s) generated.");
            try { OptionalIntegrations.Mcm?.RegisterDynamic(StatecraftConfig.Schema); }
            catch (Exception ex) { ModLog.Error("MCM: failed to register the projects/events screen.", ex); }
        }
    }
}
