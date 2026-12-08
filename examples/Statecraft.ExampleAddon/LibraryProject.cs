using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Localization;
using Statecraft.Api;

namespace Statecraft.ExampleAddon
{
    /// <summary>
    /// Example third-party project: a library that raises the village's loyalty and, with custom logic,
    /// grants extra Hearth while the bound town's loyalty is low. Shows the declared Parameters being read from MCM.
    /// </summary>
    internal sealed class LibraryProject : VillageProjectBase
    {
        public LibraryProject() : base(
            id: "exampleaddon.library",
            name: new TextObject("{=exa_library}Biblioteca"),
            description: new TextObject("{=exa_library_d}Livros e um escriba para ensinar as crianças."),
            cost: new ProjectCost(gold: 7000, influence: 0, buildDays: 20),
            gain: new ProjectGain(EffectKind.LoyaltyPerWeek, amount: 0.4f),
            positive: new[] { new ProjectModifier(EffectKind.HearthPerWeek, 0.5f, new TextObject("{=exa_library_pos}Famílias atraídas pela escola")) },
            negative: new[] { new ProjectModifier(EffectKind.GoldPerWeek, -25f, new TextObject("{=exa_library_neg}Salário do escriba")) },
            ai: new AiRule(new[] { "loyalty", "long_term" }, baseWeight: 0.8f, condition: "loyalty < 50", promptHint: "Library: slow loyalty gain; cheap upkeep."),
            parameters: new[]
            {
                new ProjectParameter("bonus_hearth", new TextObject("{=exa_p_bonus}Hearth extra por dia (lealdade baixa)"),
                    ParameterType.Float, defaultValue: 0.2f, min: 0f, max: 2f),
            })
        {
        }

        /// <summary>Only villages whose bound settlement is a town (not a castle).</summary>
        public override bool IsAvailable(Village village, Clan clan) => village.Bound?.IsTown == true;

        public override void OnDailyTick(Village village)
        {
            // Value of the declared parameter, already resolved by the config (MCM / file / default).
            var bonus = VillageProjectRegistry.GetParameter(Id, "bonus_hearth");
            if (village.Bound?.Town != null && village.Bound.Town.Loyalty < 50f)
                village.Hearth += bonus; // Simple example. Prefer the standard effects (EffectKind), which respect the Hearth limits.
        }
    }
}
