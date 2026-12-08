using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using TaleWorlds.InputSystem;
using Statecraft.Config;
using Statecraft.Infrastructure;

namespace Statecraft.DevPanel
{
    /// <summary>
    /// Entry point for the dev panel WITHOUT any WebView2/WinForms type in its signatures: if the WebView2 DLLs are
    /// missing or the runtime is not installed, only the NoInlining calls below fail (caught), never the rest of the mod.
    /// </summary>
    internal static class DevPanelLauncher
    {
        private static int _frame;
        private static bool _failed;

        /// <summary>Every frame (SubModule.OnApplicationTick): hotkey, and every ~second sync the log buffer with the config.</summary>
        public static void Tick()
        {
            if (++_frame % 60 == 0) SyncBufferSettings();
            if (!StatecraftConfig.IsLoaded || !StatecraftConfig.Dev.PanelEnabled) return;

            var key = HotkeyFromConfig();
            if (key == null || !Input.IsKeyPressed(key.Value)) return;
            if (StatecraftConfig.Dev.PanelHotkeyCtrl && !(Input.IsKeyDown(InputKey.LeftControl) || Input.IsKeyDown(InputKey.RightControl))) return;
            Toggle();
        }

        public static string Toggle()
        {
            if (!StatecraftConfig.Dev.PanelEnabled) return "Dev panel is disabled in MCM (Desenvolvimento > Painel de desenvolvimento).";
            if (_failed) return "Dev panel failed to start earlier in this session; see Statecraft.log.";
            try
            {
                return ToggleCore();
            }
            catch (Exception ex)
            {
                // FileNotFoundException / TypeLoadException here = WebView2 DLLs not deployed next to Statecraft.dll.
                _failed = true;
                ModLog.Error("DevPanel: could not start (WebView2 DLLs missing or WebView2 Runtime not installed?).", ex);
                return "Dev panel failed to start: " + ex.GetType().Name + " (see Statecraft.log).";
            }
        }

        public static void Shutdown()
        {
            try { ShutdownCore(); }
            catch { /* the panel never opened or its DLLs are missing */ }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ToggleCore()
        {
            var gameWindow = Process.GetCurrentProcess().MainWindowHandle; // read on the main thread
            return DevPanelHost.Toggle(gameWindow);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ShutdownCore() => DevPanelHost.Shutdown();

        private static void SyncBufferSettings()
        {
            if (!StatecraftConfig.IsLoaded) return;
            LogBuffer.Enabled = StatecraftConfig.Dev.PanelEnabled;
            LogBuffer.Capacity = StatecraftConfig.Dev.LogBufferSize;
        }

        private static InputKey? HotkeyFromConfig()
        {
            switch (StatecraftConfig.Dev.PanelHotkey)
            {
                case "F9": return InputKey.F9;
                case "F10": return InputKey.F10;
                case "F11": return InputKey.F11;
                case "F12": return InputKey.F12;
                default: return null;
            }
        }
    }
}
