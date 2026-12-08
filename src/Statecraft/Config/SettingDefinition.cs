using System;
using System.Collections.Generic;
using System.Globalization;

namespace Statecraft.Config
{
    public enum SettingType
    {
        Bool,
        Int,
        Float,
        String,
        /// <summary>Fixed list of values (dropdown in MCM). The value is the option's <see cref="SettingOption.Value"/>.</summary>
        Option
    }

    public sealed class SettingOption
    {
        public SettingOption(string value, string name)
        {
            Value = value;
            Name = name;
        }

        /// <summary>Stable value used in code and saved in the files (e.g. "Gold").</summary>
        public string Value { get; }

        /// <summary>Display text, with a localization key: "{=vi_opt_gold}Gold".</summary>
        public string Name { get; }
    }

    /// <summary>
    /// Describes one setting: type, default, limits, where it can be overridden. Comes from
    /// ModuleData/statecraft_settings.xml (static settings) or is generated from the registry (per-project/per-event settings).
    /// Immutable once created.
    /// </summary>
    public sealed class SettingDefinition
    {
        public SettingDefinition(
            string id, SettingType type, object defaultValue, string groupPath, string name, string hint,
            double? min = null, double? max = null, IReadOnlyList<SettingOption> options = null,
            bool perSave = false, bool requiresNewSave = false, bool requiresRestart = false,
            bool isSecret = false, string format = null, int order = 0, int groupOrder = 0, bool isDynamic = false)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Setting id is empty.", nameof(id));
            Id = id;
            Type = type;
            GroupPath = groupPath ?? "General";
            Name = name ?? id;
            Hint = hint ?? string.Empty;
            Min = min;
            Max = max;
            Options = options ?? Array.Empty<SettingOption>();
            PerSave = perSave;
            RequiresNewSave = requiresNewSave;
            RequiresRestart = requiresRestart;
            IsSecret = isSecret;
            Format = format;
            Order = order;
            GroupOrder = groupOrder;
            IsDynamic = isDynamic;

            if (Type == SettingType.Option && Options.Count == 0)
                throw new ArgumentException($"Setting '{id}' is of type option but has no options.");

            // The default itself must be valid; if it is not, this is a bug in the data XML: fail at load, not mid-game.
            if (!TryCoerce(defaultValue, out var coerced, out var error))
                throw new ArgumentException($"Invalid default for '{id}': {error}");
            DefaultValue = coerced;
        }

        public string Id { get; }
        public SettingType Type { get; }
        public object DefaultValue { get; }

        /// <summary>Group path in MCM, segments separated by '/': "Risks/Cold". Already localized-ready ({=id}text per segment).</summary>
        public string GroupPath { get; }

        public string Name { get; }
        public string Hint { get; }
        public double? Min { get; }
        public double? Max { get; }
        public IReadOnlyList<SettingOption> Options { get; }

        /// <summary>Can be overridden per save (MCM "per save" screen). False = global only.</summary>
        public bool PerSave { get; }

        /// <summary>Only takes full effect in new campaigns (e.g. affects the starting state). Shown in the hint.</summary>
        public bool RequiresNewSave { get; }

        /// <summary>Takes effect only on the next game start.</summary>
        public bool RequiresRestart { get; }

        /// <summary>Secret value (API key): never logged; the fallback file is created with it empty (the mod never writes the value).</summary>
        public bool IsSecret { get; }

        /// <summary>MCM display format, e.g. "0.00", "0%", "#0".</summary>
        public string Format { get; }

        public int Order { get; }
        public int GroupOrder { get; }

        /// <summary>Generated at runtime from the project/event registry (not from the settings XML).</summary>
        public bool IsDynamic { get; }

        /// <summary>
        /// Converts and validates a raw value (from MCM, JSON or XML) to this setting's type.
        /// Never throws. Numeric values out of [Min, Max] are REJECTED (not clamped) so the
        /// resolver falls back to the next layer and logs the problem: a silent clamp would hide config errors.
        /// </summary>
        public bool TryCoerce(object raw, out object value, out string error)
        {
            value = null;
            error = null;
            if (raw == null)
            {
                error = "null value";
                return false;
            }

            try
            {
                switch (Type)
                {
                    case SettingType.Bool:
                        if (raw is bool b) { value = b; return true; }
                        if (raw is string sb && bool.TryParse(sb.Trim(), out var pb)) { value = pb; return true; }
                        error = $"expected bool, got '{raw}'";
                        return false;

                    case SettingType.Int:
                    {
                        if (!TryGetDouble(raw, out var d) || Math.Abs(d - Math.Round(d)) > 1e-9)
                        {
                            error = $"expected integer, got '{raw}'";
                            return false;
                        }
                        if (!InRange(d, out error)) return false;
                        value = (int)Math.Round(d);
                        return true;
                    }

                    case SettingType.Float:
                    {
                        if (!TryGetDouble(raw, out var d))
                        {
                            error = $"expected number, got '{raw}'";
                            return false;
                        }
                        if (!InRange(d, out error)) return false;
                        value = (float)d;
                        return true;
                    }

                    case SettingType.String:
                        value = raw as string ?? Convert.ToString(raw, CultureInfo.InvariantCulture);
                        return true;

                    case SettingType.Option:
                    {
                        var s = (raw as string ?? Convert.ToString(raw, CultureInfo.InvariantCulture))?.Trim();
                        foreach (var o in Options)
                        {
                            if (string.Equals(o.Value, s, StringComparison.OrdinalIgnoreCase))
                            {
                                value = o.Value;
                                return true;
                            }
                        }
                        error = $"option '{s}' does not exist";
                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }

            error = "unknown type";
            return false;
        }

        /// <summary>
        /// Creates a dynamic setting from this template (see &lt;DynamicTemplates&gt; in the XML): same type, limits,
        /// format and texts, with a new id/group and, optionally, a different default.
        /// </summary>
        public SettingDefinition CloneAs(string id, string groupPath, int groupOrder, int order, object defaultOverride = null, string nameOverride = null) =>
            new SettingDefinition(id, Type, defaultOverride ?? DefaultValue, groupPath, nameOverride ?? Name, Hint, Min, Max, Options,
                PerSave, RequiresNewSave, RequiresRestart, IsSecret, Format, order, groupOrder, isDynamic: true);

        public int IndexOfOption(string value)
        {
            for (var i = 0; i < Options.Count; i++)
                if (string.Equals(Options[i].Value, value, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        private bool InRange(double d, out string error)
        {
            error = null;
            if (double.IsNaN(d) || double.IsInfinity(d))
            {
                error = "non-finite value";
                return false;
            }
            if (Min.HasValue && d < Min.Value - 1e-6 || Max.HasValue && d > Max.Value + 1e-6)
            {
                error = $"{d.ToString(CultureInfo.InvariantCulture)} outside [{Min?.ToString(CultureInfo.InvariantCulture) ?? "-inf"}, {Max?.ToString(CultureInfo.InvariantCulture) ?? "+inf"}]";
                return false;
            }
            return true;
        }

        private static bool TryGetDouble(object raw, out double d)
        {
            switch (raw)
            {
                case double x: d = x; return true;
                case float x: d = x; return true;
                case int x: d = x; return true;
                case long x: d = x; return true;
                case decimal x: d = (double)x; return true;
                case string s: return double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d);
                default:
                    d = 0;
                    return false;
            }
        }
    }
}
