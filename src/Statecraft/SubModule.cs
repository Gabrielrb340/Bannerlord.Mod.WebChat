using System;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using Statecraft.Config;
using Statecraft.Infrastructure;
using Statecraft.Integration;

namespace Statecraft
{
    /// <summary>
    /// Mod entry point (declared in SubModule.xml -> SubModuleClassType). It only forwards to StatecraftRuntime.
    ///
    /// Lifecycle of MBSubModuleBase (order of calls by the game):
    ///  1. OnSubModuleLoad                       - once, when the DLL is loaded. No game or UI yet.
    ///  2. OnBeforeInitialModuleScreenSetAsRoot  - before the main menu. Every module is loaded;
    ///                                             this is where MCM registration is recommended.
    ///  3. OnGameStart(game, starter)            - on EVERY new campaign or save load.
    ///  4. OnGameEnd(game)                       - when leaving the campaign. The AppDomain survives between saves.
    ///  5. OnSubModuleUnloaded                   - when the game closes.
    /// Every call is wrapped in try/catch: an exception escaping a SubModule crashes the game.
    /// </summary>
    public sealed class SubModule : MBSubModuleBase
    {
        private bool _initialScreenDone;

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();
            Guard("OnSubModuleLoad", StatecraftRuntime.OnSubModuleLoad);
        }

        protected override void OnBeforeInitialModuleScreenSetAsRoot()
        {
            base.OnBeforeInitialModuleScreenSetAsRoot();
            // Defensive guard: initialization must happen only once, even if the game calls this again.
            if (_initialScreenDone) return;
            _initialScreenDone = true;

            Guard("OnBeforeInitialModuleScreenSetAsRoot", () =>
            {
                StatecraftRuntime.OnMainMenuReady();
                var message = !StatecraftConfig.IsLoaded
                    ? new TextObject("{=vi_msg_badxml}Statecraft: XML de configurações inválido; mod inativo (veja Statecraft.log).").ToString()
                    : new TextObject("{=vi_msg_loaded}Statecraft carregado (configuração: {SOURCE}).").SetTextVariable("SOURCE", OptionalIntegrations.IsMcmActive ? "MCM" : "arquivo").ToString();
                InformationManager.DisplayMessage(new InformationMessage(message,
                    StatecraftConfig.IsLoaded ? Color.FromUint(0xFF8FBC8F) : Color.FromUint(0xFFFF6B6B)));
            });
        }

        protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
        {
            base.OnGameStart(game, gameStarterObject);

            // OnGameStart also fires for custom battles and multiplayer; we only act in the campaign.
            // "Campaign" covers sandbox and the story mode (CampaignStoryMode derives from Campaign).
            if (!(game.GameType is Campaign) || !(gameStarterObject is CampaignGameStarter starter))
                return;

            Guard("OnGameStart", () => StatecraftRuntime.OnCampaignStart(starter));
        }

        public override void OnGameEnd(Game game)
        {
            base.OnGameEnd(game);
            if (game.GameType is Campaign) Guard("OnGameEnd", StatecraftRuntime.OnGameEnd);
        }

        /// <summary>Every frame: main-thread queue, dev panel hotkey, Esc on the projects panel. Kept as cheap as possible.</summary>
        protected override void OnApplicationTick(float dt)
        {
            base.OnApplicationTick(dt);
            try
            {
                MainThread.Drain();
                DevPanel.DevPanelLauncher.Tick();
                if (UI.VillageProjectsScreen.IsOpen) UI.VillageProjectsScreen.Tick();
                Court.CourtUi.Tick();
            }
            catch (Exception ex)
            {
                ModLog.Error("OnApplicationTick failed.", ex);
            }
        }

        protected override void OnSubModuleUnloaded()
        {
            DevPanel.DevPanelLauncher.Shutdown();
            ModLog.Info("Statecraft unloaded.");
            base.OnSubModuleUnloaded();
        }

        private static void Guard(string stage, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                ModLog.Error($"Unexpected failure in {stage}. The mod may stay partially inactive in this session.", ex);
            }
        }
    }
}
