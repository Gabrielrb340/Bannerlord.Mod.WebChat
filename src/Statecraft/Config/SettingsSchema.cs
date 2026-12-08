using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using Statecraft.Infrastructure;

namespace Statecraft.Config
{
    /// <summary>
    /// Catalog of every setting definition. Static settings come from statecraft_settings.xml;
    /// dynamic ones (per project/event) are added by the registries when the session starts.
    /// </summary>
    public sealed class SettingsSchema
    {
        private readonly ConcurrentDictionary<string, SettingDefinition> _definitions =
            new ConcurrentDictionary<string, SettingDefinition>(StringComparer.Ordinal);

        private readonly Dictionary<string, SettingDefinition> _templates = new Dictionary<string, SettingDefinition>(StringComparer.Ordinal);

        public bool TryGet(string id, out SettingDefinition definition) => _definitions.TryGetValue(id, out definition);

        /// <summary>Template for dynamic settings (e.g. "Project.CostMultiplier"), declared in &lt;DynamicTemplates&gt;.</summary>
        public bool TryGetTemplate(string id, out SettingDefinition template) => _templates.TryGetValue(id, out template);

        /// <summary>Group names of the dynamic settings ("Projects", "Events"), from &lt;DynamicTemplates&gt;.</summary>
        public string ProjectsGroupName { get; private set; } = "Projects";
        public string EventsGroupName { get; private set; } = "Events";

        /// <summary>Definitions in display order (group, then order within the group).</summary>
        public IReadOnlyList<SettingDefinition> All =>
            _definitions.Values.OrderBy(d => d.GroupOrder).ThenBy(d => d.GroupPath, StringComparer.Ordinal).ThenBy(d => d.Order).ToList();

        public IReadOnlyList<SettingDefinition> Static => All.Where(d => !d.IsDynamic).ToList();
        public IReadOnlyList<SettingDefinition> Dynamic => All.Where(d => d.IsDynamic).ToList();

        public int Count => _definitions.Count;

        /// <summary>Adds or replaces a dynamic definition (a re-registered project with new limits replaces the old one).</summary>
        public void AddOrReplace(SettingDefinition definition) => _definitions[definition.Id] = definition;

        public void RemoveDynamic()
        {
            foreach (var d in _definitions.Values.Where(d => d.IsDynamic).ToList())
                _definitions.TryRemove(d.Id, out _);
        }

        /// <summary>
        /// Reads statecraft_settings.xml. Format:
        /// <code>
        /// &lt;StatecraftSettings version="1"&gt;
        ///   &lt;Group id="Risks" name="{=vi_g_risks}Risks"&gt;
        ///     &lt;Group id="Cold" name="{=vi_g_cold}Cold"&gt;
        ///       &lt;Setting id="Risk.Cold.Enabled" type="bool" default="true" perSave="true" name="..." hint="..."/&gt;
        ///       &lt;Setting id="Risk.Cold.DailyChance" type="float" default="0.04" min="0" max="1" format="0.000" .../&gt;
        ///       &lt;Setting id="..." type="option" default="Gold"&gt;&lt;Option value="Gold" name="..."/&gt;&lt;/Setting&gt;
        /// </code>
        /// A broken setting is skipped with a log entry; the rest of the file is still used.
        /// Returns the number of settings loaded.
        /// </summary>
        public int LoadFromXml(XDocument document, string sourceName)
        {
            var root = document.Root;
            if (root == null || root.Name.LocalName != "StatecraftSettings")
                throw new FormatException($"{sourceName}: root must be <StatecraftSettings>.");

            var loaded = 0;
            var groupOrder = 0;
            foreach (var group in root.Elements("Group"))
                loaded += LoadGroup(group, parentPath: null, groupOrder: groupOrder++, sourceName);

            var templates = root.Element("DynamicTemplates");
            if (templates != null)
            {
                ProjectsGroupName = (string)templates.Attribute("projectsGroup") ?? ProjectsGroupName;
                EventsGroupName = (string)templates.Attribute("eventsGroup") ?? EventsGroupName;
                foreach (var t in templates.Elements("Template"))
                {
                    var id = (string)t.Attribute("id");
                    try
                    {
                        _templates[id ?? throw new FormatException("missing attribute 'id'")] = ParseSetting(t, "templates", 0, 0);
                    }
                    catch (Exception ex)
                    {
                        ModLog.Error($"{sourceName}: invalid template '{id ?? "(no id)"}' ignored: {ex.Message}");
                    }
                }
            }
            return loaded;
        }

        private int LoadGroup(XElement group, string parentPath, int groupOrder, string sourceName)
        {
            var name = (string)group.Attribute("name") ?? (string)group.Attribute("id") ?? "?";
            var path = parentPath == null ? name : parentPath + "/" + name;
            var loaded = 0;
            var order = 0;

            foreach (var element in group.Elements())
            {
                if (element.Name.LocalName == "Group")
                {
                    loaded += LoadGroup(element, path, groupOrder, sourceName);
                    continue;
                }
                if (element.Name.LocalName != "Setting") continue;

                var id = (string)element.Attribute("id");
                try
                {
                    var definition = ParseSetting(element, path, order++, groupOrder);
                    if (_definitions.ContainsKey(definition.Id))
                    {
                        ModLog.Warn($"{sourceName}: setting '{definition.Id}' is duplicated; keeping the first one.");
                        continue;
                    }
                    _definitions[definition.Id] = definition;
                    loaded++;
                }
                catch (Exception ex)
                {
                    ModLog.Error($"{sourceName}: invalid setting '{id ?? "(no id)"}' ignored: {ex.Message}");
                }
            }
            return loaded;
        }

        private static SettingDefinition ParseSetting(XElement e, string groupPath, int order, int groupOrder)
        {
            var id = Required(e, "id");
            var typeText = Required(e, "type");
            if (!Enum.TryParse(typeText, ignoreCase: true, out SettingType type))
                throw new FormatException($"unknown type '{typeText}'");

            if ((type == SettingType.Int || type == SettingType.Float) && (e.Attribute("min") == null || e.Attribute("max") == null))
                throw new FormatException("numeric settings require 'min' and 'max' (MCM sliders need them, and they are the validation limits)");

            var options = e.Elements("Option")
                .Select(o => new SettingOption(Required(o, "value"), (string)o.Attribute("name") ?? Required(o, "value")))
                .ToList();

            return new SettingDefinition(
                id: id,
                type: type,
                defaultValue: Required(e, "default"),
                groupPath: groupPath,
                name: (string)e.Attribute("name"),
                hint: (string)e.Attribute("hint"),
                min: OptionalDouble(e, "min"),
                max: OptionalDouble(e, "max"),
                options: options,
                perSave: OptionalBool(e, "perSave"),
                requiresNewSave: OptionalBool(e, "requiresNewSave"),
                requiresRestart: OptionalBool(e, "requiresRestart"),
                isSecret: OptionalBool(e, "secret"),
                format: (string)e.Attribute("format"),
                order: order,
                groupOrder: groupOrder);
        }

        private static string Required(XElement e, string attribute) =>
            (string)e.Attribute(attribute) ?? throw new FormatException($"missing attribute '{attribute}'");

        private static double? OptionalDouble(XElement e, string attribute)
        {
            var text = (string)e.Attribute(attribute);
            if (text == null) return null;
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return d;
            throw new FormatException($"'{attribute}' is not a number: '{text}'");
        }

        private static bool OptionalBool(XElement e, string attribute)
        {
            var text = (string)e.Attribute(attribute);
            return text != null && bool.TryParse(text, out var b) && b;
        }
    }
}
