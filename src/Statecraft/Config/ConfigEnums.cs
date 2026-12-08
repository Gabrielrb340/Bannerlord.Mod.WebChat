namespace Statecraft.Config
{
    // The names of these values MUST match the <Option value="..."> values in statecraft_settings.xml.

    /// <summary>How NPC lords decide their investments.</summary>
    public enum ModMode
    {
        /// <summary>Rules only (RuleBasedProvider). Never calls the network.</summary>
        Offline,
        /// <summary>External AI (NanoGPT), with automatic fallback to rules.</summary>
        Ai
    }

    public enum CostCurrency
    {
        Gold,
        Influence,
        Both
    }

    public enum ReturnFrequency
    {
        Daily,
        Weekly
    }

    /// <summary>Who receives the gold return of a project.</summary>
    public enum ReturnRecipient
    {
        /// <summary>The clan that owns the village at payout time (village changed hands = new owner receives).</summary>
        Owner,
        /// <summary>The clan that invested, as long as it still exists.</summary>
        Investor
    }

    public enum ProjectListSort
    {
        Name,
        Cost,
        Gain
    }
}
