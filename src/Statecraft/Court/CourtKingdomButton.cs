using System;
using SandBox.GauntletUI;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ScreenSystem;
using Statecraft.Config;
using Statecraft.Infrastructure;
using Statecraft.UI;
using C = Statecraft.Config.StatecraftConfig.Court;

namespace Statecraft.Court
{
    /// <summary>
    /// The "Kingdom court" button over the game's kingdom screen (GauntletKingdomScreen). A separate Gauntlet layer on top
    /// of that screen, so no prefab of the game is patched and mods that change the kingdom screen are not affected.
    /// Mouse clicks only hit the button itself (the rest of the layer lets them through). Clicking opens CourtMenu.
    /// </summary>
    internal static class CourtKingdomButton
    {
        private const string MovieName = "StatecraftCourtButton"; // = Module/GUI/Prefabs/StatecraftCourtButton.xml
        private const int LayerOrder = 50; // above the kingdom screen (1) and its army management (2)

        private static GauntletLayer _layer;
        private static GauntletMovieIdentifier _movie;
        private static ScreenBase _screen;
        private static bool _failed;

        internal static void Reset()
        {
            Remove();
            _failed = false;
        }

        /// <summary>Every frame (CourtUi.Tick).</summary>
        internal static void Tick()
        {
            var top = ScreenManager.TopScreen;
            var wanted = !_failed && top is GauntletKingdomScreen && Campaign.Current != null && StatecraftConfig.IsLoaded &&
                         StatecraftConfig.General.Enabled && C.Enabled && C.KingdomButton && Clan.PlayerClan?.Kingdom != null;
            if (_layer != null && (!wanted || top != _screen)) Remove();
            if (wanted && _layer == null) Add(top);
        }

        private static void Add(ScreenBase screen)
        {
            try
            {
                _layer = new GauntletLayer("StatecraftCourtButton", LayerOrder, false);
                _movie = _layer.LoadMovie(MovieName, new CourtButtonVM(CourtMenu.ShowHub));
                _layer.InputRestrictions.SetInputRestrictions(false, InputUsageMask.MouseButtons);
                screen.AddLayer(_layer);
                _screen = screen;
            }
            catch (Exception ex)
            {
                _failed = true; // do not retry every frame
                ModLog.Error("Court UI: could not add the button to the kingdom screen (prefab missing from Module/GUI/Prefabs?).", ex);
                Remove();
            }
        }

        private static void Remove()
        {
            var layer = _layer;
            _layer = null;
            if (layer == null) return;
            try
            {
                if (_movie != null) layer.ReleaseMovie(_movie);
                layer.InputRestrictions.ResetInputRestrictions();
                _screen?.RemoveLayer(layer);
            }
            catch (Exception ex)
            {
                ModLog.Error("Court UI: failure while removing the kingdom screen button.", ex);
            }
            _movie = null;
            _screen = null;
        }
    }
}

namespace Statecraft.UI
{
    public sealed class CourtButtonVM : ViewModel
    {
        private readonly Action _onOpen;

        public CourtButtonVM(Action onOpen) => _onOpen = onOpen;

        [DataSourceProperty] public string ButtonText => new TextObject("{=vi_ct_button}Corte do reino").ToString();
        [DataSourceProperty] public float MarginLeft => Math.Max(0, StatecraftConfig.Court.ButtonMarginLeft);
        [DataSourceProperty] public float MarginBottom => Math.Max(0, StatecraftConfig.Court.ButtonMarginBottom);

        public void ExecuteOpen() => _onOpen?.Invoke();
    }
}
