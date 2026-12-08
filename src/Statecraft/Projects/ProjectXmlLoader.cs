using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using TaleWorlds.Localization;
using TaleWorlds.ModuleManager;
using Statecraft.Api;
using Statecraft.Infrastructure;

namespace Statecraft.Projects
{
    /// <summary>
    /// Reads ModuleData/village_projects.xml from EVERY active module (ours and third parties'), so other
    /// mods can add data-only projects without writing C#.
    /// Format: see Module/ModuleData/village_projects.xml (our 20 default projects) and docs/API.md.
    /// A malformed project is skipped with a log entry; a malformed file is skipped as a whole.
    /// </summary>
    public static class ProjectXmlLoader
    {
        public const string FileName = "village_projects.xml";

        public sealed class LoadedProject
        {
            public LoadedProject(DataVillageProject project, string moduleId)
            {
                Project = project;
                ModuleId = moduleId;
            }

            public DataVillageProject Project { get; }
            public string ModuleId { get; }
        }

        public static List<LoadedProject> LoadFromActiveModules()
        {
            var result = new List<LoadedProject>();
            List<ModuleInfo> modules;
            try
            {
                modules = ModuleHelper.GetActiveModules();
            }
            catch (Exception ex)
            {
                ModLog.Error("Projects: could not list the active modules.", ex);
                return result;
            }

            foreach (var module in modules)
            {
                var path = Path.Combine(module.FolderPath, "ModuleData", FileName);
                if (!File.Exists(path)) continue;
                result.AddRange(LoadFile(path, module.Id));
            }
            return result;
        }

        public static List<LoadedProject> LoadFile(string path, string moduleId)
        {
            var result = new List<LoadedProject>();
            XDocument doc;
            try
            {
                doc = XDocument.Load(path);
            }
            catch (Exception ex)
            {
                ModLog.Error($"Projects: {path} is not valid XML and was ignored: {ex.Message}");
                return result;
            }

            if (doc.Root?.Name.LocalName != "VillageProjects")
            {
                ModLog.Error($"Projects: {path} must have the root <VillageProjects>; ignored.");
                return result;
            }

            var label = $"{moduleId}/{FileName}";
            foreach (var element in doc.Root.Elements("Project"))
            {
                var id = (string)element.Attribute("id") ?? "(no id)";
                try
                {
                    result.Add(new LoadedProject(Parse(element, label), moduleId));
                }
                catch (Exception ex)
                {
                    ModLog.Error($"Projects: project '{id}' in {label} ignored: {ex.Message}");
                }
            }
            ModLog.Debug($"Projects: {result.Count} project(s) read from {label}.");
            return result;
        }

        private static DataVillageProject Parse(XElement e, string sourceFile)
        {
            var costElement = e.Element("Cost") ?? throw new FormatException("missing <Cost>");
            var gainElement = e.Element("Gain") ?? throw new FormatException("missing <Gain>");

            var cost = new ProjectCost(
                gold: Int(costElement, "gold", 0),
                influence: Float(costElement, "influence", 0f),
                buildDays: Int(costElement, "buildDays", 0));

            var gain = new ProjectGain(
                kind: Kind(gainElement),
                amount: Float(gainElement, "amount", required: true),
                delayDays: Int(gainElement, "delayDays", 0),
                durationDays: Int(gainElement, "durationDays", 0),
                tag: (string)gainElement.Attribute("tag"));

            var aiElement = e.Element("Ai");
            var ai = aiElement == null
                ? new AiRule(null, 1f, null, null)
                : new AiRule(
                    tags: SplitList((string)aiElement.Attribute("tags")),
                    baseWeight: Float(aiElement, "weight", 1f),
                    condition: (string)aiElement.Attribute("condition"),
                    promptHint: (string)aiElement.Attribute("hint"));

            return new DataVillageProject(
                id: Required(e, "id"),
                name: new TextObject(Required(e, "name")),
                description: new TextObject((string)e.Attribute("description") ?? string.Empty),
                cost: cost,
                gain: gain,
                positive: e.Elements("Positive").Select(Modifier).ToList(),
                negative: e.Elements("Negative").Select(Modifier).ToList(),
                ai: ai,
                parameters: e.Elements("Parameter").Select(Parameter).ToList(),
                repeatable: Bool(e, "repeatable", false),
                enabledByDefault: Bool(e, "enabled", true),
                sourceFile: sourceFile,
                repeatCooldownDays: Int(e, "repeatCooldownDays", 0),
                requiredTerrain: Terrain(e),
                requiredTerrainText: e.Attribute("requiresTerrainText") != null ? new TextObject((string)e.Attribute("requiresTerrainText")) : null,
                welfarePoints: e.Attribute("welfare") != null ? Float(e, "welfare", 0f) : (float?)null);
        }

        /// <summary>requiresTerrain="CoastalSea,OpenSea": unknown names are dropped with a warning (a typo must not block the project everywhere silently).</summary>
        private static IReadOnlyList<string> Terrain(XElement e)
        {
            var names = SplitList((string)e.Attribute("requiresTerrain"));
            if (names == null || names.Count == 0) return null;
            var known = names.Where(Engine.VillageTerrain.IsKnown).ToList();
            foreach (var bad in names.Except(known))
                ModLog.Warn($"Project '{(string)e.Attribute("id")}': unknown terrain '{bad}' in requiresTerrain (see TaleWorlds.Core.TerrainType).");
            return known;
        }

        private static ProjectModifier Modifier(XElement m) => new ProjectModifier(
            kind: Kind(m),
            amount: Float(m, "amount", m.Attribute("kind")?.Value == nameof(EffectKind.Note) ? 0f : float.NaN, required: false),
            description: new TextObject((string)m.Attribute("text") ?? string.Empty),
            tag: (string)m.Attribute("tag"),
            durationDays: Int(m, "durationDays", 0));

        private static ProjectParameter Parameter(XElement p)
        {
            var typeText = (string)p.Attribute("type") ?? "float";
            if (!Enum.TryParse(typeText, true, out ParameterType type)) throw new FormatException($"parameter of unknown type '{typeText}'");
            return new ProjectParameter(
                id: Required(p, "id"),
                name: new TextObject((string)p.Attribute("name") ?? Required(p, "id")),
                type: type,
                defaultValue: Float(p, "default", required: true),
                min: Float(p, "min", 0f),
                max: Float(p, "max", 1f),
                hint: p.Attribute("hint") == null ? null : new TextObject((string)p.Attribute("hint")));
        }

        private static EffectKind Kind(XElement e)
        {
            var text = Required(e, "kind");
            if (!Enum.TryParse(text, ignoreCase: false, out EffectKind kind) || !Enum.IsDefined(typeof(EffectKind), kind))
                throw new FormatException($"unknown effect kind='{text}' (valid: {string.Join(", ", Enum.GetNames(typeof(EffectKind)))})");
            return kind;
        }

        private static IReadOnlyList<string> SplitList(string text) =>
            string.IsNullOrWhiteSpace(text)
                ? Array.Empty<string>()
                : text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();

        private static string Required(XElement e, string attribute) =>
            (string)e.Attribute(attribute) ?? throw new FormatException($"<{e.Name.LocalName}> missing the '{attribute}' attribute");

        private static int Int(XElement e, string attribute, int fallback)
        {
            var text = (string)e.Attribute(attribute);
            if (text == null) return fallback;
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
                ? v
                : throw new FormatException($"<{e.Name.LocalName} {attribute}=\"{text}\"> is not an integer");
        }

        private static float Float(XElement e, string attribute, float fallback, bool required = false)
        {
            var text = (string)e.Attribute(attribute);
            if (text == null)
            {
                if (required || float.IsNaN(fallback)) throw new FormatException($"<{e.Name.LocalName}> missing the '{attribute}' attribute");
                return fallback;
            }
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
                ? v
                : throw new FormatException($"<{e.Name.LocalName} {attribute}=\"{text}\"> is not a number (use a dot as the decimal separator)");
        }

        private static float Float(XElement e, string attribute, bool required) => Float(e, attribute, float.NaN, required);

        private static bool Bool(XElement e, string attribute, bool fallback)
        {
            var text = (string)e.Attribute(attribute);
            if (text == null) return fallback;
            return bool.TryParse(text, out var v) ? v : throw new FormatException($"<{e.Name.LocalName} {attribute}=\"{text}\"> must be true/false");
        }
    }
}
