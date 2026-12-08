namespace Statecraft.Config
{
    /// <summary>
    /// A source of setting values (MCM global, MCM per save, fallback file...).
    /// Layers only RETURN raw values; validation is done centrally by <see cref="StatecraftConfig"/>
    /// against the <see cref="SettingDefinition"/>, so an invalid value in any layer is handled the same way.
    ///
    /// Implementations must be safe to read from multiple threads (the AI in step 5 reads config off the main thread).
    /// </summary>
    public interface IConfigLayer
    {
        /// <summary>Name for logs, e.g. "MCM (per save)".</summary>
        string Name { get; }

        /// <summary>False = the layer is ignored (e.g. per save outside a campaign, or with the override turned off).</summary>
        bool IsActive { get; }

        bool TryGetRaw(string settingId, out object raw);
    }
}
