using System;
using System.Collections.Concurrent;
using System.Linq;
using MCM.Common;
using TaleWorlds.Localization;
using Statecraft.Config;

namespace Statecraft.MCM
{
    /// <summary>
    /// Values edited in an MCM screen, exposed to the core as an IConfigLayer.
    ///
    /// How MCM talks to us: each property is created with a ProxyRef(getter, setter). MCM calls the getter
    /// to display the value and the setter when the player changes it OR when MCM loads the JSON saved on disk.
    /// So this dictionary always holds what MCM shows, and the core reads it live.
    ///
    /// Dropdowns are an exception: MCM may change SelectedIndex on the Dropdown instance returned by the getter
    /// without calling the setter. That is why we keep the INSTANCE and read SelectedIndex on every query.
    /// </summary>
    internal sealed class McmValueStore : IConfigLayer
    {
        private readonly ConcurrentDictionary<string, object> _values = new ConcurrentDictionary<string, object>(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, SettingDefinition> _definitions = new ConcurrentDictionary<string, SettingDefinition>(StringComparer.Ordinal);
        private readonly Func<bool> _isActive;

        public McmValueStore(string name, Func<bool> isActive)
        {
            Name = name;
            _isActive = isActive;
        }

        public string Name { get; }
        public bool IsActive => _isActive();

        public bool TryGetRaw(string settingId, out object raw)
        {
            raw = null;
            if (!_values.TryGetValue(settingId, out var value)) return false;
            if (value is Dropdown<string> dropdown)
            {
                if (!_definitions.TryGetValue(settingId, out var def)) return false;
                var index = dropdown.SelectedIndex;
                if (index < 0 || index >= def.Options.Count) return false;
                raw = def.Options[index].Value;
                return true;
            }
            raw = value;
            return true;
        }

        /// <summary>Prepares the property with its initial value (before MCM loads what is saved).</summary>
        public void Seed(SettingDefinition def, object initialValue)
        {
            _definitions[def.Id] = def;
            if (def.Type == SettingType.Option)
            {
                var index = Math.Max(0, def.IndexOfOption(initialValue as string ?? def.DefaultValue as string));
                _values[def.Id] = new Dropdown<string>(def.Options.Select(o => new TextObject(o.Name).ToString()).ToList(), index);
            }
            else
            {
                _values[def.Id] = initialValue ?? def.DefaultValue;
            }
        }

        public void Forget(string settingId)
        {
            _values.TryRemove(settingId, out _);
            _definitions.TryRemove(settingId, out _);
        }

        public T Get<T>(SettingDefinition def) =>
            _values.TryGetValue(def.Id, out var v) && v is T typed ? typed : (def.DefaultValue is T d ? d : default);

        public void Set(SettingDefinition def, object value)
        {
            _values[def.Id] = value;
            StatecraftConfig.NotifyChanged(def.Id);
        }
    }
}
