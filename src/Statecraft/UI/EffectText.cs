using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TaleWorlds.Localization;
using Statecraft.Api;
using Statecraft.Config;
using Statecraft.Projects;

namespace Statecraft.UI
{
    /// <summary>Readable texts (Portuguese, localizable through the {=id}) for costs and effects, used by the screen.</summary>
    internal static class EffectText
    {
        public static string Cost(ProjectEconomics.Price price, int buildDays)
        {
            var parts = new List<string>();
            if (price.Gold > 0) parts.Add(T("{=vi_fx_costgold}{A} ouro", price.Gold.ToString("N0", CultureInfo.CurrentCulture)));
            if (price.Influence > 0) parts.Add(T("{=vi_fx_costinf}{A} influência", price.Influence.ToString("0.#", CultureInfo.CurrentCulture)));
            if (parts.Count == 0) parts.Add(T("{=vi_fx_free}Grátis", ""));
            parts.Add(T("{=vi_fx_build}obra: {A} dias", buildDays.ToString(CultureInfo.CurrentCulture)));
            return string.Join("\n", parts);
        }

        /// <summary>
        /// Estimated recovery of the investment (ProjectEconomics.EstimatePayback, same rules as the engine):
        /// "recupera em ≈1,4 ano(s)" + "total ≈2,5×", "não se paga", or "sem renda em ouro" (+ upkeep per year).
        /// </summary>
        public static string Payback(ProjectEconomics.PaybackEstimate estimate)
        {
            var c = CultureInfo.CurrentCulture;
            if (!estimate.GeneratesGold)
            {
                var text = T("{=vi_fx_nogold}sem renda em ouro", "");
                if (estimate.UpkeepPerYear > 0) text += "\n" + T("{=vi_fx_upkeepyr}manutenção {A}/ano", estimate.UpkeepPerYear.ToString("N0", c));
                return text;
            }
            var total = "\n" + T("{=vi_fx_total}total ≈{A}×", estimate.LifetimeRatio.ToString("0.0", c));
            if (!estimate.PaybackYears.HasValue) return T("{=vi_fx_never}não se paga", "") + total;
            return T("{=vi_fx_payback}recupera em ≈{A} ano(s)", estimate.PaybackYears.Value.ToString("0.0", c)) + total;
        }

        public static string Gain(IVillageProject project)
        {
            var gain = project.Gain;
            var amount = ProjectEconomics.GetGainAmount(project);
            var text = Effect(gain.Kind, amount, gain.Tag);
            if (gain.Kind == EffectKind.GoldPerWeek)
                text += "\n" + T("{=vi_fx_goldyr}(≈{A}/ano no 1º ano)", ((int)TimeScale.PerYear(amount)).ToString("N0", CultureInfo.CurrentCulture));
            var delay = ProjectEconomics.GetGainDelayDays(project);
            if (delay > 0) text += "\n" + T("{=vi_fx_delay}começa {A} dias após a obra", delay.ToString(CultureInfo.CurrentCulture));
            var duration = ProjectEconomics.GetGainDurationDays(project);
            if (duration > 0) text += "\n" + T("{=vi_fx_duration}dura {A} dias", duration.ToString(CultureInfo.CurrentCulture));
            var decay = StatecraftConfig.Returns.DecayPerYear;
            if (gain.Kind == EffectKind.GoldPerWeek && decay > 0)
                text += "\n" + T("{=vi_fx_decay}(-{A} por ano)", Percent(decay));
            return text;
        }

        public static string Modifiers(IVillageProject project, IReadOnlyList<ProjectModifier> modifiers)
        {
            if (modifiers == null || modifiers.Count == 0) return "-";
            return string.Join("\n", modifiers.Where(m => m != null).Select(m =>
            {
                var description = m.Description?.ToString();
                if (m.Kind == EffectKind.Note) return description ?? "";
                var effect = Effect(m.Kind, ProjectEconomics.GetModifierAmount(project, m), m.Tag);
                return string.IsNullOrEmpty(description) ? effect : $"{description} ({effect})";
            }));
        }

        /// <summary>Per-week kinds are shown per CAMPAIGN week (TimeScale.PerWeek), i.e. what is really applied each week.</summary>
        public static string Effect(EffectKind kind, float a, string tag)
        {
            if (IsPerWeek(kind)) a = TimeScale.PerWeek(a);
            switch (kind)
            {
                case EffectKind.GoldPerWeek: return T("{=vi_fx_gold}{A} ouro/semana", Signed(a, "0"));
                case EffectKind.InfluencePerWeek: return T("{=vi_fx_inf}{A} influência/semana", Signed(a, "0.#"));
                case EffectKind.HearthPerWeek: return T("{=vi_fx_hearth}{A} Hearth/semana", Signed(a, "0.#"));
                case EffectKind.ProsperityPerWeek: return T("{=vi_fx_prosp}{A} prosperidade/semana", Signed(a, "0.#"));
                case EffectKind.LoyaltyPerWeek: return T("{=vi_fx_loyal}{A} lealdade/semana", Signed(a, "0.#"));
                case EffectKind.FoodPerWeek: return T("{=vi_fx_food}{A} comida/semana", Signed(a, "0.#"));
                case EffectKind.MilitiaPerWeek: return T("{=vi_fx_militia}{A} milícia/semana", Signed(a, "0.#"));
                case EffectKind.SecurityFlat: return T("{=vi_fx_security}{A} segurança", Signed(a, "0"));
                case EffectKind.ColdMitigation: return T("{=vi_fx_coldmit}-{A} dano do frio", Percent(a));
                case EffectKind.BanditMitigation: return T("{=vi_fx_banditmit}-{A} dano de bandidos", Percent(a));
                case EffectKind.BanditAttraction: return T("{=vi_fx_banditattr}+{A} chance/dia de bandidos", Percent(a, "0.##"));
                case EffectKind.DisasterMitigation: return T("{=vi_fx_dismit}-{A} dano de", Percent(a)) + " " + TagName(tag);
                case EffectKind.DisasterRisk: return T("{=vi_fx_disrisk}+{A} chance/dia de", Percent(a, "0.##")) + " " + TagName(tag);
                case EffectKind.RenownOnComplete: return T("{=vi_fx_renown}{A} renome ao concluir", Signed(a, "0"));
                default: return "";
            }
        }

        /// <summary>Catastrophe name from the registered events (whatever event uses the tag), falling back to the raw tag.</summary>
        public static string TagName(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return "";
            var ev = VillageEventRegistry.All.FirstOrDefault(e => e.Tags != null && e.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase));
            return ev?.Name?.ToString().ToLowerInvariant() ?? tag;
        }

        private static bool IsPerWeek(EffectKind kind) =>
            kind == EffectKind.GoldPerWeek || kind == EffectKind.InfluencePerWeek || kind == EffectKind.HearthPerWeek ||
            kind == EffectKind.ProsperityPerWeek || kind == EffectKind.LoyaltyPerWeek || kind == EffectKind.FoodPerWeek ||
            kind == EffectKind.MilitiaPerWeek;

        private static string Signed(float a, string format) =>
            (a > 0 ? "+" : "") + a.ToString(format, CultureInfo.CurrentCulture);

        private static string Percent(float a, string format = "0") =>
            (a * 100f).ToString(format, CultureInfo.CurrentCulture) + "%";

        private static string T(string template, string a) => new TextObject(template).SetTextVariable("A", a).ToString();
    }
}
