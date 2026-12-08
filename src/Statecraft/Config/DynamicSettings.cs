using System;
using System.Collections.Generic;
using Statecraft.Api;
using Statecraft.Infrastructure;

namespace Statecraft.Config
{
    /// <summary>
    /// Generates the per-project and per-event settings (enable, multipliers, declared Parameters) from the
    /// registry, using the templates in &lt;DynamicTemplates&gt; of statecraft_settings.xml for type, limits and texts.
    /// This is what makes third-party projects show up in MCM without any code.
    /// </summary>
    public static class DynamicSettings
    {
        public const int ProjectsGroupOrder = 1000;
        public const int EventsGroupOrder = 1001;

        public static string ProjectEnabled(string projectId) => $"Project.{projectId}.Enabled";
        public static string ProjectCostMultiplier(string projectId) => $"Project.{projectId}.CostMultiplier";
        public static string ProjectGainMultiplier(string projectId) => $"Project.{projectId}.GainMultiplier";
        public static string ProjectParameter(string projectId, string parameterId) => $"Project.{projectId}.Param.{parameterId}";

        public static string EventEnabled(string eventId) => $"Event.{eventId}.Enabled";
        public static string EventChanceMultiplier(string eventId) => $"Event.{eventId}.ChanceMultiplier";
        public static string EventParameter(string eventId, string parameterId) => $"Event.{eventId}.Param.{parameterId}";

        /// <summary>Rebuilds every dynamic setting of the schema. Call after the registries are frozen.</summary>
        public static void Rebuild(SettingsSchema schema, IEnumerable<IVillageProject> projects, IEnumerable<IVillageEvent> events)
        {
            schema.RemoveDynamic();
            var order = 0;
            foreach (var p in projects)
            {
                var group = schema.ProjectsGroupName + "/" + SafeGroupName(p.Name?.ToString(), p.Id);
                var enabledDefault = !(p is IVillageProjectOptions o) || o.EnabledByDefault;
                AddFromTemplate(schema, "Project.Enabled", ProjectEnabled(p.Id), group, ProjectsGroupOrder, order++, enabledDefault);
                AddFromTemplate(schema, "Project.CostMultiplier", ProjectCostMultiplier(p.Id), group, ProjectsGroupOrder, order++);
                AddFromTemplate(schema, "Project.GainMultiplier", ProjectGainMultiplier(p.Id), group, ProjectsGroupOrder, order++);
                AddParameters(schema, p.Parameters, pid => ProjectParameter(p.Id, pid), group, ProjectsGroupOrder, ref order);
            }

            foreach (var e in events)
            {
                var group = schema.EventsGroupName + "/" + SafeGroupName(e.Name?.ToString(), e.Id);
                AddFromTemplate(schema, "Event.Enabled", EventEnabled(e.Id), group, EventsGroupOrder, order++);
                AddFromTemplate(schema, "Event.ChanceMultiplier", EventChanceMultiplier(e.Id), group, EventsGroupOrder, order++);
                AddParameters(schema, e.Parameters, pid => EventParameter(e.Id, pid), group, EventsGroupOrder, ref order);
            }
        }

        private static void AddFromTemplate(SettingsSchema schema, string templateId, string id, string group, int groupOrder, int order, object defaultOverride = null)
        {
            if (!schema.TryGetTemplate(templateId, out var template))
            {
                ModLog.Error($"Config: template '{templateId}' is missing from statecraft_settings.xml; '{id}' will use the code fallback.");
                return;
            }
            try
            {
                schema.AddOrReplace(template.CloneAs(id, group, groupOrder, order, defaultOverride));
            }
            catch (Exception ex)
            {
                ModLog.Error($"Config: could not create '{id}' from template '{templateId}': {ex.Message}");
            }
        }

        private static void AddParameters(SettingsSchema schema, IReadOnlyList<ProjectParameter> parameters, Func<string, string> idOf,
            string group, int groupOrder, ref int order)
        {
            if (parameters == null) return;
            foreach (var p in parameters)
            {
                try
                {
                    // Type, limits and default come from the parameter the project declared (already validated).
                    SettingType type;
                    object defaultValue;
                    switch (p.Type)
                    {
                        case ParameterType.Bool:
                            type = SettingType.Bool;
                            defaultValue = p.DefaultValue >= 0.5f;
                            break;
                        case ParameterType.Int:
                            type = SettingType.Int;
                            defaultValue = (int)Math.Round(p.DefaultValue);
                            break;
                        default:
                            type = SettingType.Float;
                            defaultValue = p.DefaultValue;
                            break;
                    }
                    var isBool = type == SettingType.Bool;
                    schema.AddOrReplace(new SettingDefinition(
                        id: idOf(p.Id), type: type, defaultValue: defaultValue, groupPath: group,
                        name: p.Name?.ToString() ?? p.Id, hint: p.Hint?.ToString(),
                        min: isBool ? (double?)null : p.Min, max: isBool ? (double?)null : p.Max,
                        format: type == SettingType.Float ? "0.00" : null,
                        order: order++, groupOrder: groupOrder, isDynamic: true));
                }
                catch (Exception ex)
                {
                    ModLog.Error($"Config: parameter '{p?.Id}' ignored: {ex.Message}");
                }
            }
        }

        /// <summary>'/' is the MCM subgroup delimiter: it cannot appear inside a name.</summary>
        private static string SafeGroupName(string name, string fallback) =>
            string.IsNullOrWhiteSpace(name) ? fallback : name.Replace('/', '-');
    }
}
