using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Localization;
using TaleWorlds.ModuleManager;
using Statecraft.Api;
using Statecraft.Infrastructure;

namespace Statecraft.Events
{
    /// <summary>
    /// Reads ModuleData/village_events.xml from every active module. Same rules as the project loader:
    /// a malformed event is skipped with a log entry, never takes down the game.
    /// </summary>
    public static class EventXmlLoader
    {
        public const string FileName = "village_events.xml";

        public sealed class LoadedEvent
        {
            public LoadedEvent(DataVillageEvent ev, string moduleId)
            {
                Event = ev;
                ModuleId = moduleId;
            }

            public DataVillageEvent Event { get; }
            public string ModuleId { get; }
        }

        public static List<LoadedEvent> LoadFromActiveModules()
        {
            var result = new List<LoadedEvent>();
            List<ModuleInfo> modules;
            try { modules = ModuleHelper.GetActiveModules(); }
            catch (Exception ex)
            {
                ModLog.Error("Events: could not list the active modules.", ex);
                return result;
            }

            foreach (var module in modules)
            {
                var path = Path.Combine(module.FolderPath, "ModuleData", FileName);
                if (File.Exists(path)) result.AddRange(LoadFile(path, module.Id));
            }
            return result;
        }

        public static List<LoadedEvent> LoadFile(string path, string moduleId)
        {
            var result = new List<LoadedEvent>();
            XDocument doc;
            try { doc = XDocument.Load(path); }
            catch (Exception ex)
            {
                ModLog.Error($"Events: {path} is not valid XML and was ignored: {ex.Message}");
                return result;
            }
            if (doc.Root?.Name.LocalName != "VillageEvents")
            {
                ModLog.Error($"Events: {path} must have the root <VillageEvents>; ignored.");
                return result;
            }

            var label = $"{moduleId}/{FileName}";
            foreach (var e in doc.Root.Elements("Event"))
            {
                var id = (string)e.Attribute("id") ?? "(no id)";
                try { result.Add(new LoadedEvent(Parse(e, label), moduleId)); }
                catch (Exception ex) { ModLog.Error($"Events: event '{id}' in {label} ignored: {ex.Message}"); }
            }
            return result;
        }

        private static DataVillageEvent Parse(XElement e, string sourceFile)
        {
            var handlerText = Required(e, "handler");
            if (!Enum.TryParse(handlerText, true, out EventHandlerKind handler))
                throw new FormatException($"unknown handler '{handlerText}' (valid: {string.Join(", ", Enum.GetNames(typeof(EventHandlerKind)))})");

            var kindText = (string)e.Attribute("kind") ?? nameof(VillageEventKind.Risk);
            if (!Enum.TryParse(kindText, true, out VillageEventKind kind))
                throw new FormatException($"unknown kind '{kindText}' (Risk or Opportunity)");

            var seasons = new List<CampaignTime.Seasons>();
            foreach (var s in Split((string)e.Attribute("seasons")))
            {
                if (!Enum.TryParse(s, true, out CampaignTime.Seasons season)) throw new FormatException($"unknown season '{s}'");
                seasons.Add(season);
            }

            var parameters = e.Elements("Parameter").Select(p =>
            {
                var typeText = (string)p.Attribute("type") ?? "float";
                if (!Enum.TryParse(typeText, true, out ParameterType type)) throw new FormatException($"parameter of unknown type '{typeText}'");
                return new ProjectParameter(
                    Required(p, "id"),
                    new TextObject((string)p.Attribute("name") ?? Required(p, "id")),
                    type,
                    Float(p, "default"),
                    Float(p, "min"),
                    Float(p, "max"),
                    p.Attribute("hint") == null ? null : new TextObject((string)p.Attribute("hint")));
            }).ToList();

            return new DataVillageEvent(
                Required(e, "id"),
                new TextObject(Required(e, "name")),
                kind,
                handler,
                Split((string)e.Attribute("tags")).ToArray(),
                parameters,
                (string)e.Attribute("message"),
                seasons,
                inBasePool: !string.Equals((string)e.Attribute("inBasePool"), "false", StringComparison.OrdinalIgnoreCase),
                sourceFile: sourceFile);
        }

        private static IEnumerable<string> Split(string text) =>
            string.IsNullOrWhiteSpace(text)
                ? Enumerable.Empty<string>()
                : text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0);

        private static string Required(XElement e, string attribute) =>
            (string)e.Attribute(attribute) ?? throw new FormatException($"<{e.Name.LocalName}> missing the '{attribute}' attribute");

        private static float Float(XElement e, string attribute)
        {
            var text = Required(e, attribute);
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
                ? v
                : throw new FormatException($"<{e.Name.LocalName} {attribute}=\"{text}\"> is not a number");
        }
    }
}
