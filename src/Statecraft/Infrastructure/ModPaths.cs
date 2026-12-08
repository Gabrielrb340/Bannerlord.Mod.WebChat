using System;
using System.IO;
using TaleWorlds.ModuleManager;

namespace Statecraft.Infrastructure
{
    /// <summary>Mod file locations. Everything we WRITE goes under Documents, never under Program Files.</summary>
    public static class ModPaths
    {
        public const string ModuleId = "Statecraft";

        /// <summary>
        /// Documents\Mount and Blade II Bannerlord\Configs\Statecraft.
        /// Same folder tree the game and MCM use (MCM writes to ...\Configs\ModSettings\).
        /// Steam usually installs under Program Files (x86), which can be read-only for the process,
        /// so logs and the fallback config file must not live in the module folder.
        /// </summary>
        public static string UserDataDirectory { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "Mount and Blade II Bannerlord", "Configs", ModuleId);

        /// <summary>Installed module folder (read-only for us: SubModule.xml, ModuleData, GUI, bin).</summary>
        public static string ModuleDirectory
        {
            get
            {
                // ModuleHelper.GetModuleFullPath returns the path with a trailing separator.
                // Fallback: derive from the DLL location (bin\Win64_Shipping_Client\ -> two levels up).
                try
                {
                    var path = ModuleHelper.GetModuleFullPath(ModuleId);
                    if (!string.IsNullOrEmpty(path)) return Path.GetFullPath(path);
                }
                catch (Exception)
                {
                    // ModuleHelper can throw before the module system is up; use the fallback.
                }
                return Path.GetFullPath(Path.Combine(BinDirectory, "..", ".."));
            }
        }

        /// <summary>Folder where Statecraft.dll was loaded from (bin\Win64_Shipping_Client).</summary>
        public static string BinDirectory { get; } =
            Path.GetDirectoryName(typeof(ModPaths).Assembly.Location) ?? string.Empty;
    }
}
