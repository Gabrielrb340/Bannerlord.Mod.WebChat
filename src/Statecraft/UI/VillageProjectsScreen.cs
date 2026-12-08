using System;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.ScreenSystem;
using Statecraft.Infrastructure;

namespace Statecraft.UI
{
    /// <summary>
    /// Opens the "Projetos da vila" panel as a GauntletLayer ON TOP of the current screen (the village game menu),
    /// the same way the game opens the encyclopedia: no new GameState, so closing it returns exactly to the menu.
    /// Layer order 310 (encyclopedia's); the game's confirmation popups live at 19300, so they appear above it.
    /// </summary>
    internal static class VillageProjectsScreen
    {
        private const string MovieName = "StatecraftProjects"; // = Module/GUI/Prefabs/StatecraftProjects.xml
        private const int LayerOrder = 310;

        private static GauntletLayer _layer;
        private static GauntletMovieIdentifier _movie;
        private static VillageProjectsVM _dataSource;
        private static ScreenBase _screen;

        public static bool IsOpen => _layer != null;

        public static void Open(Village village)
        {
            if (village == null) return;
            if (IsOpen) Close();
            try
            {
                _screen = ScreenManager.TopScreen;
                if (_screen == null) return;

                _dataSource = new VillageProjectsVM(village, Close);
                _layer = new GauntletLayer("StatecraftProjects", LayerOrder, false);
                _movie = _layer.LoadMovie(MovieName, _dataSource);
                _layer.InputRestrictions.SetInputRestrictions(true, InputUsageMask.All);
                _layer.Input.RegisterHotKeyCategory(HotKeyManager.GetCategory("GenericPanelGameKeyCategory"));
                _layer.IsFocusLayer = true;
                _screen.AddLayer(_layer);
                ScreenManager.TrySetFocus(_layer);
            }
            catch (Exception ex)
            {
                ModLog.Error("UI: could not open the projects screen (prefab missing from Module/GUI/Prefabs?).", ex);
                SafeCleanup();
                InformationManager.DisplayMessage(new InformationMessage("Statecraft: não foi possível abrir a tela (veja o Statecraft.log)."));
            }
        }

        public static void Close()
        {
            if (!IsOpen) return;
            SafeCleanup();
        }

        /// <summary>Called every frame (SubModule.OnApplicationTick): Esc / right-click closes the panel.</summary>
        public static void Tick()
        {
            if (!IsOpen) return;
            try
            {
                // The panel belongs to the screen it was opened on; if that screen is gone (left the settlement, loaded a save), drop it.
                if (ScreenManager.TopScreen != _screen)
                {
                    SafeCleanup();
                    return;
                }
                if (_layer.Input.IsHotKeyReleased("Exit")) Close();
            }
            catch (Exception ex)
            {
                ModLog.Error("UI: tick failed; closing the screen.", ex);
                SafeCleanup();
            }
        }

        private static void SafeCleanup()
        {
            var layer = _layer;
            _layer = null;
            try
            {
                if (layer != null)
                {
                    if (_movie != null) layer.ReleaseMovie(_movie);
                    layer.InputRestrictions.ResetInputRestrictions();
                    ScreenManager.TryLoseFocus(layer);
                    _screen?.RemoveLayer(layer);
                }
            }
            catch (Exception ex)
            {
                ModLog.Error("UI: failure while closing the screen.", ex);
            }
            try { _dataSource?.OnFinalize(); } catch { /* finalization only */ }
            _movie = null;
            _dataSource = null;
            _screen = null;
        }
    }
}
