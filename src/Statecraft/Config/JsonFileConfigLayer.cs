using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Statecraft.Infrastructure;

namespace Statecraft.Config
{
    /// <summary>
    /// Fallback configuration WHEN MCM IS NOT INSTALLED:
    /// Documents\Mount and Blade II Bannerlord\Configs\Statecraft\Statecraft.settings.json
    ///
    /// - Created automatically with every setting and its default value on first run.
    /// - Edit it with the game closed, or between campaigns: it is reread every time a campaign is loaded.
    /// - Invalid values are ignored with a log entry (the XML default applies).
    /// - Settings missing from the file (e.g. a new project) are appended without touching the values you already changed.
    /// - Secrets (Ai.ApiKey) start EMPTY: the mod never writes a secret value; if you fill it in, it stays
    ///   in plain text in this file — same as MCM.
    /// </summary>
    public sealed class JsonFileConfigLayer : IConfigLayer
    {
        public const string FileName = "Statecraft.settings.json";

        private readonly ConcurrentDictionary<string, object> _values = new ConcurrentDictionary<string, object>(StringComparer.Ordinal);

        public JsonFileConfigLayer(string directory)
        {
            FilePath = Path.Combine(directory, FileName);
        }

        public string Name => "file " + FileName;
        public bool IsActive => true;
        public string FilePath { get; }

        public bool TryGetRaw(string settingId, out object raw) => _values.TryGetValue(settingId, out raw);

        /// <summary>Rereads the file and appends any missing settings (defaults). Never throws.</summary>
        public void Reload(SettingsSchema schema)
        {
            JObject json;
            try
            {
                json = File.Exists(FilePath) ? JObject.Parse(File.ReadAllText(FilePath)) : new JObject();
            }
            catch (Exception ex)
            {
                ModLog.Error($"Config: {FilePath} is invalid JSON; using XML defaults. Fix or delete the file to regenerate it. ({ex.Message})");
                _values.Clear();
                return;
            }

            _values.Clear();
            foreach (var property in json.Properties())
            {
                if (property.Name.StartsWith("_", StringComparison.Ordinal)) continue; // comments
                if (property.Value is JValue value && value.Value != null) _values[property.Name] = value.Value;
            }

            var added = 0;
            foreach (var def in schema.All.Where(d => json.Property(d.Id) == null))
            {
                json[def.Id] = def.IsSecret ? new JValue(string.Empty) : JToken.FromObject(def.DefaultValue);
                added++;
            }

            if (added > 0 || json.Property("_readme") == null)
            {
                json["_readme"] =
                    "Statecraft configuration (used only WITHOUT MCM). Limits and descriptions: ModuleData/statecraft_settings.xml. " +
                    "Invalid values fall back to the default and are logged in Statecraft.log. Reread on every campaign load.";
                TryWrite(json);
                ModLog.Info($"Config: {FilePath} updated ({added} setting(s) added with default values).");
            }
            ModLog.Info($"Config: file layer active with {_values.Count} value(s).");
        }

        private void TryWrite(JObject json)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath) ?? ".");
                var ordered = new JObject(json.Properties().OrderBy(p => p.Name.StartsWith("_") ? "" : p.Name, StringComparer.Ordinal));
                File.WriteAllText(FilePath, ordered.ToString(Formatting.Indented));
            }
            catch (Exception ex)
            {
                ModLog.Warn($"Config: could not write {FilePath}: {ex.Message}");
            }
        }
    }
}
