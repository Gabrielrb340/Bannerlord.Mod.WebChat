using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Statecraft.Config;
using Statecraft.Infrastructure;

namespace Statecraft.Ai
{
    /// <summary>
    /// Prompt templates are plain files, so players can tune them without recompiling:
    ///   1. default:  &lt;module&gt;/ModuleData/prompts/&lt;name&gt;           (replaced by mod updates)
    ///   2. override: Documents/.../Configs/Statecraft/prompts/&lt;name&gt;  (if Ai.UseCustomPrompts; survives updates)
    /// Variables are {UPPER_CASE} tokens. JSON braces in templates are safe: only {[A-Z][A-Z0-9_]*} is a variable.
    /// An unknown variable is logged once and rendered empty.
    /// </summary>
    public static class PromptLibrary
    {
        private static readonly Regex Variable = new Regex(@"\{([A-Z][A-Z0-9_]*)\}", RegexOptions.CultureInvariant);
        private static readonly Dictionary<string, string> Cache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> Warned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static string DefaultDirectory => Path.Combine(ModPaths.ModuleDirectory, "ModuleData", "prompts");
        public static string UserDirectory => Path.Combine(ModPaths.UserDataDirectory, "prompts");

        /// <summary>Template text; null if the file is missing in both places (logged).</summary>
        public static string Get(string name)
        {
            lock (Cache)
            {
                if (Cache.TryGetValue(name, out var cached)) return cached;
                string text = null, source = null;
                var user = Path.Combine(UserDirectory, name);
                if (StatecraftConfig.ExternalAi.UseCustomPrompts && File.Exists(user)) { text = File.ReadAllText(user, Encoding.UTF8); source = user; }
                else
                {
                    var def = Path.Combine(DefaultDirectory, name);
                    if (File.Exists(def)) { text = File.ReadAllText(def, Encoding.UTF8); source = def; }
                }
                if (text == null) ModLog.Error($"Prompts: '{name}' not found in {UserDirectory} nor {DefaultDirectory}.");
                else ModLog.Debug($"Prompts: '{name}' loaded from {source}.");
                Cache[name] = text;
                return text;
            }
        }

        /// <summary>Where a template comes from right now ("custom", "default" or "missing").</summary>
        public static string SourceOf(string name) =>
            StatecraftConfig.ExternalAi.UseCustomPrompts && File.Exists(Path.Combine(UserDirectory, name)) ? "custom" :
            File.Exists(Path.Combine(DefaultDirectory, name)) ? "default" : "missing";

        public static string Render(string template, IReadOnlyDictionary<string, string> values)
        {
            if (string.IsNullOrEmpty(template)) return string.Empty;
            return Variable.Replace(template, m =>
            {
                var key = m.Groups[1].Value;
                if (values != null && values.TryGetValue(key, out var v)) return v ?? string.Empty;
                lock (Warned)
                    if (Warned.Add(key)) ModLog.Warn($"Prompts: unknown variable {{{key}}} rendered empty.");
                return string.Empty;
            });
        }

        public static void Reload()
        {
            lock (Cache) Cache.Clear();
            lock (Warned) Warned.Clear();
        }

        /// <summary>Copies the default templates to the user folder for editing. Returns the files written.</summary>
        public static List<string> Export(bool overwrite)
        {
            var written = new List<string>();
            if (!Directory.Exists(DefaultDirectory)) return written;
            Directory.CreateDirectory(UserDirectory);
            foreach (var file in Directory.GetFiles(DefaultDirectory))
            {
                var target = Path.Combine(UserDirectory, Path.GetFileName(file));
                if (File.Exists(target) && !overwrite) continue;
                File.Copy(file, target, true);
                written.Add(Path.GetFileName(file));
            }
            Reload();
            return written;
        }

        public static IEnumerable<string> DefaultNames() =>
            Directory.Exists(DefaultDirectory) ? Directory.GetFiles(DefaultDirectory).Select(Path.GetFileName) : Enumerable.Empty<string>();
    }
}
