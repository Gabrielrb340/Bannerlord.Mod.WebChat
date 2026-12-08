using Statecraft.Config;

namespace Statecraft.Integration
{
    /// <summary>
    /// Contract between the core and Statecraft.MCM.dll. Defined HERE (core) so the core never needs to see
    /// MCM types: the bridge implements it, and the core uses it only through this interface.
    /// </summary>
    public interface IMcmIntegration
    {
        /// <summary>Values from the global screens (static + per-project/event).</summary>
        IConfigLayer GlobalLayer { get; }

        /// <summary>Values from the per-save screen. Active only in a campaign and with "use own settings in this save" on.</summary>
        IConfigLayer PerSaveLayer { get; }

        /// <summary>Registers the GLOBAL screen with the static settings. Main menu, once.</summary>
        void RegisterGlobal(SettingsSchema schema);

        /// <summary>(Re)registers the per-project/per-event screen from the current dynamic settings.</summary>
        void RegisterDynamic(SettingsSchema schema);

        /// <summary>Registers the PER-SAVE screen (perSave="true" settings). Campaign start.</summary>
        void RegisterPerSave(SettingsSchema schema);

        /// <summary>Removes the per-save screen when leaving the campaign.</summary>
        void UnregisterPerSave();
    }
}
