using System;
using System.Collections.Generic;
using System.IO;

namespace Statecraft.Infrastructure
{
    /// <summary>
    /// The mod was called VillageInvest. On the first start as Statecraft, copies the user's files from the old folders
    /// (never moves or deletes them, and never overwrites a file that already exists):
    ///   Configs\VillageInvest\VillageInvest.settings.json → Configs\Statecraft\Statecraft.settings.json  (fallback settings without MCM)
    ///   Configs\VillageInvest\prompts\*                   → Configs\Statecraft\prompts\                   (custom prompts)
    ///   Configs\ModSettings\VillageInvest\VillageInvest_Global.json   → ...\Statecraft\Statecraft_Global.json   (MCM, includes the API key)
    ///   Configs\ModSettings\VillageInvest\VillageInvest_Projects.json → ...\Statecraft\Statecraft_Projects.json
    /// The save itself needs nothing: the state behavior keeps its old id and key (StatecraftStateBehavior), and the
    /// per-save MCM settings keep theirs (McmIntegration.PerSaveId).
    /// </summary>
    internal static class LegacyMigration
    {
        private const string OldName = "VillageInvest";

        /// <summary>Runs before the log exists; returns what it did, for the log.</summary>
        public static List<string> Run()
        {
            var done = new List<string>();
            try
            {
                var configs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Mount and Blade II Bannerlord", "Configs");
                var oldData = Path.Combine(configs, OldName);
                var newData = ModPaths.UserDataDirectory;
                Copy(Path.Combine(oldData, OldName + ".settings.json"), Path.Combine(newData, ModPaths.ModuleId + ".settings.json"), done);
                var oldPrompts = Path.Combine(oldData, "prompts");
                if (Directory.Exists(oldPrompts))
                    foreach (var file in Directory.GetFiles(oldPrompts))
                        Copy(file, Path.Combine(newData, "prompts", Path.GetFileName(file)), done);

                var oldMcm = Path.Combine(configs, "ModSettings", OldName);
                var newMcm = Path.Combine(configs, "ModSettings", ModPaths.ModuleId);
                Copy(Path.Combine(oldMcm, OldName + "_Global.json"), Path.Combine(newMcm, ModPaths.ModuleId + "_Global.json"), done);
                Copy(Path.Combine(oldMcm, OldName + "_Projects.json"), Path.Combine(newMcm, ModPaths.ModuleId + "_Projects.json"), done);
            }
            catch (Exception ex)
            {
                done.Add("migration from VillageInvest failed: " + ex.Message);
            }
            return done;
        }

        private static void Copy(string from, string to, List<string> done)
        {
            if (!File.Exists(from) || File.Exists(to)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Copy(from, to);
            done.Add($"copied {Path.GetFileName(from)} from the old VillageInvest folder");
        }
    }
}
