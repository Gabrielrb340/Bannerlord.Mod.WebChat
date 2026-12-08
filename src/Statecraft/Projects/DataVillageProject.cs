using System;
using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Localization;
using Statecraft.Api;

namespace Statecraft.Api
{
    /// <summary>
    /// Optional extra options for a project. Implement it alongside IVillageProject if you need them;
    /// projects without it use the defaults below.
    /// </summary>
    public interface IVillageProjectOptions
    {
        /// <summary>Can it be built again in the same village after it finishes (e.g. an annual festival)? Default: false.</summary>
        bool Repeatable { get; }
        /// <summary>Default for the "enabled" setting in MCM. Default: true.</summary>
        bool EnabledByDefault { get; }
    }

    /// <summary>
    /// Optional, separate from IVillageProjectOptions so that mods already implementing that interface keep loading.
    /// </summary>
    public interface IVillageProjectRepeatOptions
    {
        /// <summary>Repeatable projects: minimum days (reference 84-day year) between two builds in the same village. 0 = none.</summary>
        int RepeatCooldownDays { get; }
    }

    /// <summary>
    /// Optional: the project can only be started in villages with one of these terrains around them
    /// (TaleWorlds.Core.TerrainType names, e.g. "CoastalSea", "Water", "River"). Empty = anywhere.
    /// </summary>
    public interface IVillageProjectTerrainOptions
    {
        IReadOnlyList<string> RequiredTerrain { get; }
        /// <summary>Shown to the player when the village does not qualify (e.g. "Precisa ficar perto do mar."). May be null.</summary>
        TextObject RequiredTerrainText { get; }
    }
}

namespace Statecraft.Projects
{
    /// <summary>
    /// Project defined only by data (village_projects.xml). Has no custom logic: all its effects are
    /// standard ones (EffectKind), applied by the mod's engine in step 3.
    /// </summary>
    public sealed class DataVillageProject : IVillageProject, IVillageProjectOptions, IVillageProjectRepeatOptions, IVillageProjectTerrainOptions,
        Statecraft.Engine.IVillageProjectWelfareOptions
    {
        public DataVillageProject(string id, TextObject name, TextObject description, ProjectCost cost, ProjectGain gain,
            IReadOnlyList<ProjectModifier> positive, IReadOnlyList<ProjectModifier> negative, AiRule ai,
            IReadOnlyList<ProjectParameter> parameters, bool repeatable, bool enabledByDefault, string sourceFile, int repeatCooldownDays = 0,
            IReadOnlyList<string> requiredTerrain = null, TextObject requiredTerrainText = null, float? welfarePoints = null)
        {
            Id = id;
            Name = name;
            Description = description;
            Cost = cost;
            Gain = gain;
            PositiveBonuses = positive;
            NegativeBonuses = negative;
            Ai = ai;
            Parameters = parameters;
            Repeatable = repeatable;
            EnabledByDefault = enabledByDefault;
            RepeatCooldownDays = Math.Max(0, repeatCooldownDays);
            RequiredTerrain = requiredTerrain ?? Array.Empty<string>();
            RequiredTerrainText = requiredTerrainText;
            _welfarePoints = welfarePoints;
            SourceFile = sourceFile;
        }

        public string Id { get; }
        public TextObject Name { get; }
        public TextObject Description { get; }
        public ProjectCost Cost { get; }
        public ProjectGain Gain { get; }
        public IReadOnlyList<ProjectModifier> PositiveBonuses { get; }
        public IReadOnlyList<ProjectModifier> NegativeBonuses { get; }
        public AiRule Ai { get; }
        public IReadOnlyList<ProjectParameter> Parameters { get; }
        public bool Repeatable { get; }
        public bool EnabledByDefault { get; }
        public int RepeatCooldownDays { get; }
        public IReadOnlyList<string> RequiredTerrain { get; }
        public TextObject RequiredTerrainText { get; }

        private readonly float? _welfarePoints;
        /// <summary>XML attribute "welfare"; without it, Welfare.DefaultProjectPoints (read live, so MCM changes apply).</summary>
        public float WelfarePoints => _welfarePoints ?? Statecraft.Config.StatecraftConfig.WelfareSettings.DefaultProjectPoints;

        /// <summary>File it came from (for logs).</summary>
        public string SourceFile { get; }

        public bool IsAvailable(Village village, Clan clan) => true;
        public void OnStart(Village village, Clan clan) { }
        public void OnDailyTick(Village village) { }
        public void OnComplete(Village village, Clan clan) { }

        public override string ToString() => $"{Id} ({SourceFile})";
    }
}
