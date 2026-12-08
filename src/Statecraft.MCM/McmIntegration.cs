using System;
using System.Collections.Generic;
using System.Linq;
using MCM.Abstractions.Base.Global;
using MCM.Abstractions.Base.PerSave;
using MCM.Abstractions.FluentBuilder;
using MCM.Common;
using TaleWorlds.Localization;
using Statecraft.Config;
using Statecraft.Infrastructure;
using Statecraft.Integration;

namespace Statecraft.MCM
{
    /// <summary>
    /// Builds the MCM screens FROM THE SCHEMA with the fluent API (BaseSettingsBuilder) of MCM v5.
    /// No setting is declared here: adding a &lt;Setting&gt; to the XML is enough for it to show up in MCM.
    ///
    /// Three containers (each one is a separate entry in the MCM menu):
    ///  - Statecraft_Global    : every static setting (global values, saved in Documents\...\ModSettings\Global\Statecraft\).
    ///  - Statecraft_Projects  : per-project/per-event entries, generated from the registry (global; rebuilt every session).
    ///  - Statecraft_PerSave   : perSave="true" settings + switch "use own settings in this save" (saved inside the save, by MCM).
    /// </summary>
    internal sealed class McmIntegration : IMcmIntegration
    {
        private const string GlobalId = "Statecraft_Global";
        private const string DynamicId = "Statecraft_Projects";
        // Legacy id (before the rename): MCM keeps the per-save values in the save under this id. Never change.
        private const string PerSaveId = "VillageInvest_PerSave";
        private const string FolderName = "Statecraft";
        private const string PerSaveToggleId = "PerSave.UseOwnSettings";
        private const string ResetButtonId = "PerSave.HardReset";
        private const char GroupDelimiter = '/';

        /// <summary>
        /// Storage format of the GLOBAL screens. REQUIRED: the builder's default is "memory", which (a) never writes to disk
        /// and (b) in MCM 5.13.1 throws a NullReferenceException in MemorySettingsFormat.Load on the first Register
        /// (it calls OverrideSettings(settings, null) when nothing is saved yet). "json2" is the format MCM uses
        /// for its own settings: Documents\...\Configs\ModSettings\Global\Statecraft\{id}.json.
        /// </summary>
        private const string GlobalFormat = "json2";

        private readonly McmValueStore _global;
        private readonly McmValueStore _perSave;
        private FluentGlobalSettings _globalSettings;
        private FluentGlobalSettings _dynamicSettings;
        private FluentPerSaveSettings _perSaveSettings;
        private volatile bool _perSaveRegistered;
        private volatile bool _useOwnPerSaveSettings;

        public McmIntegration()
        {
            _global = new McmValueStore("MCM (global)", () => true);
            _perSave = new McmValueStore("MCM (per save)", () => _perSaveRegistered && _useOwnPerSaveSettings);
        }

        public IConfigLayer GlobalLayer => _global;
        public IConfigLayer PerSaveLayer => _perSave;

        public void RegisterGlobal(SettingsSchema schema)
        {
            if (_globalSettings != null) return;
            var definitions = schema.Static;
            foreach (var def in definitions) _global.Seed(def, def.DefaultValue);

            var builder = BaseSettingsBuilder.Create(GlobalId, L("{=vi_mcm_title}Statecraft"))
                .SetFolderName(FolderName)
                .SetFormat(GlobalFormat)
                .SetSubGroupDelimiter(GroupDelimiter);
            AddGroups(builder, definitions, _global);

            _globalSettings = builder.BuildAsGlobal();
            _globalSettings.Register();
            ModLog.Info($"MCM: global screen registered ({definitions.Count} settings).");
        }

        public void RegisterDynamic(SettingsSchema schema)
        {
            if (_dynamicSettings != null)
            {
                _dynamicSettings.Unregister();
                _dynamicSettings = null;
            }

            var definitions = schema.Dynamic;
            if (definitions.Count == 0) return;
            foreach (var def in definitions) _global.Seed(def, def.DefaultValue);

            var builder = BaseSettingsBuilder.Create(DynamicId, L("{=vi_mcm_projects_title}Statecraft - Projetos e eventos"))
                .SetFolderName(FolderName)
                .SetFormat(GlobalFormat)
                .SetSubGroupDelimiter(GroupDelimiter);
            AddGroups(builder, definitions, _global);

            _dynamicSettings = builder.BuildAsGlobal();
            _dynamicSettings.Register();
            ModLog.Info($"MCM: projects/events screen registered ({definitions.Count} settings).");
        }

        public void RegisterPerSave(SettingsSchema schema)
        {
            UnregisterPerSave();
            var definitions = schema.Static.Where(d => d.PerSave).ToList();

            // Initial value = CURRENT global value: a save that turns on "own settings" starts from what it was already using.
            // If this save already has MCM values, MCM overwrites them via the setters during Register.
            foreach (var def in definitions) _perSave.Seed(def, StatecraftConfig.Resolve(def.Id));
            _useOwnPerSaveSettings = false;

            var builder = BaseSettingsBuilder.Create(PerSaveId, L("{=vi_mcm_persave_title}Statecraft - Este save"))
                .SetFolderName(FolderName)
                .SetSubGroupDelimiter(GroupDelimiter)
                .CreateGroup(L("{=vi_mcm_persave_group}Este save"), g => g
                    .SetGroupOrder(-1)
                    .AddBool(PerSaveToggleId, L("{=vi_mcm_persave_toggle}Usar configurações próprias neste save"),
                        new ProxyRef<bool>(() => _useOwnPerSaveSettings, v =>
                        {
                            _useOwnPerSaveSettings = v;
                            StatecraftConfig.NotifyChanged(PerSaveToggleId);
                        }),
                        b => b.SetOrder(0).SetHintText(L("{=vi_mcm_persave_toggle_hint}Desligado: este save usa as configurações globais. Ligado: os valores abaixo valem SÓ para este save e têm precedência sobre os globais.")))
                    // Hard reset: the button only asks; HardReset.Request shows the confirmation and does the work.
                    .AddButton(ResetButtonId, L("{=vi_mcm_reset}Apagar tudo do mod neste save"),
                        new ProxyRef<Action>(() => HardReset.Request, _ => { }), L("{=vi_mcm_reset_btn}Apagar"),
                        b => b.SetOrder(1).SetHintText(L("{=vi_mcm_reset_hint}Remove todos os projetos das vilas (em obra, funcionando e histórico), os registros das vilas e a corte (casos, petições, fatos). Pede confirmação. O que os projetos já fizeram no mundo fica; os perfis dos clãs são mantidos. Só vale depois de salvar."))));
            AddGroups(builder, definitions, _perSave);

            _perSaveSettings = builder.BuildAsPerSave();
            _perSaveSettings.Register();
            _perSaveRegistered = true;
            ModLog.Info($"MCM: per-save screen registered ({definitions.Count} settings; own settings {(_useOwnPerSaveSettings ? "ON" : "OFF")}).");
        }

        public void UnregisterPerSave()
        {
            _perSaveRegistered = false;
            _useOwnPerSaveSettings = false;
            if (_perSaveSettings == null) return;
            _perSaveSettings.Unregister();
            _perSaveSettings = null;
        }

        // ───────────────────────── Building from the schema ─────────────────────────

        private static void AddGroups(ISettingsBuilder builder, IReadOnlyList<SettingDefinition> definitions, McmValueStore store)
        {
            foreach (var group in definitions.GroupBy(d => d.GroupPath))
            {
                var first = group.First();
                builder.CreateGroup(LocalizePath(group.Key), g =>
                {
                    g.SetGroupOrder(first.GroupOrder);
                    foreach (var def in group) AddProperty(g, def, store);
                });
            }
        }

        private static void AddProperty(ISettingsPropertyGroupBuilder g, SettingDefinition def, McmValueStore store)
        {
            var name = L(def.Name);
            var hint = BuildHint(def);
            try
            {
                switch (def.Type)
                {
                    case SettingType.Bool:
                        g.AddBool(def.Id, name,
                            new ProxyRef<bool>(() => store.Get<bool>(def), v => store.Set(def, v)),
                            b => b.SetOrder(def.Order).SetHintText(hint).SetRequireRestart(def.RequiresRestart));
                        break;

                    case SettingType.Int:
                        g.AddInteger(def.Id, name, (int)def.Min.GetValueOrDefault(), (int)def.Max.GetValueOrDefault(),
                            new ProxyRef<int>(() => store.Get<int>(def), v => store.Set(def, v)),
                            b =>
                            {
                                b.SetOrder(def.Order).SetHintText(hint).SetRequireRestart(def.RequiresRestart);
                                if (!string.IsNullOrEmpty(def.Format)) b.AddValueFormat(def.Format);
                            });
                        break;

                    case SettingType.Float:
                        g.AddFloatingInteger(def.Id, name, (float)def.Min.GetValueOrDefault(), (float)def.Max.GetValueOrDefault(),
                            new ProxyRef<float>(() => store.Get<float>(def), v => store.Set(def, v)),
                            b =>
                            {
                                b.SetOrder(def.Order).SetHintText(hint).SetRequireRestart(def.RequiresRestart);
                                if (!string.IsNullOrEmpty(def.Format)) b.AddValueFormat(def.Format);
                            });
                        break;

                    case SettingType.String:
                        g.AddText(def.Id, name,
                            new ProxyRef<string>(() => store.Get<string>(def) ?? string.Empty, v => store.Set(def, v ?? string.Empty)),
                            b => b.SetOrder(def.Order).SetHintText(hint).SetRequireRestart(def.RequiresRestart));
                        break;

                    case SettingType.Option:
                        var initial = store.Get<Dropdown<string>>(def);
                        g.AddDropdown(def.Id, name, initial?.SelectedIndex ?? 0,
                            new ProxyRef<Dropdown<string>>(() => store.Get<Dropdown<string>>(def), v => store.Set(def, v)),
                            b => b.SetOrder(def.Order).SetHintText(hint).SetRequireRestart(def.RequiresRestart));
                        break;
                }
            }
            catch (Exception ex)
            {
                // One broken property must not take down the whole screen.
                ModLog.Error($"MCM: could not create the property '{def.Id}'.", ex);
            }
        }

        private static string BuildHint(SettingDefinition def)
        {
            var hint = L(def.Hint);
            if (def.RequiresNewSave) hint += " " + L("{=vi_mcm_requires_new_save}[Efeito completo só em novos saves]");
            if (def.IsSecret) hint += " " + L("{=vi_mcm_secret}[ATENÇÃO: o MCM grava este valor em TEXTO PURO em Documents\\Mount and Blade II Bannerlord\\Configs\\ModSettings\\.]");
            return hint;
        }

        /// <summary>Localizes each segment of "{=a}Risks/{=b}Cold" separately (the '/' is the subgroup delimiter).</summary>
        private static string LocalizePath(string path) =>
            string.Join(GroupDelimiter.ToString(), path.Split(GroupDelimiter).Select(L));

        private static string L(string text) => string.IsNullOrEmpty(text) ? string.Empty : new TextObject(text).ToString();
    }
}
