using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Localization;
using Statecraft.Engine;
using Statecraft.Infrastructure;

namespace Statecraft.Integration
{
    /// <summary>
    /// Welfare → real production (goods and food), via Harmony. Harmony is a SOFT dependency: this class is the only
    /// place that touches HarmonyLib and is reached through WelfarePatchLoader (NoInlining + catch), so without
    /// Bannerlord.Harmony the rest of the mod, welfare included, keeps working; only the production bonus is off.
    ///
    /// Bannerlord specifics: the game asks Campaign.Current.Models.VillageProductionCalculatorModel for each village's
    /// daily production. Other mods may REPLACE that model, so we patch the method of the model that is actually
    /// active in this campaign (its runtime type), not DefaultVillageProductionCalculatorModel. Postfixes only scale
    /// the result: whatever the other model computed is kept, and the tooltip shows our line.
    /// </summary>
    internal static class WelfarePatches
    {
        private const string HarmonyId = "statecraft.welfare";
        private static readonly HashSet<MethodBase> Patched = new HashSet<MethodBase>();
        private static readonly TextObject Description = new TextObject("{=vi_welfare_prod}Bem-estar (Statecraft)");
        private static Harmony _harmony;

        public static bool Active => Patched.Count > 0;

        public static void Apply()
        {
            var model = Campaign.Current?.Models?.VillageProductionCalculatorModel;
            if (model == null) return;
            if (_harmony == null) _harmony = new Harmony(HarmonyId);
            var type = model.GetType();
            Patch(type.GetMethod("CalculateDailyProductionAmount", new[] { typeof(Village), typeof(ItemObject) }), nameof(ProductionPostfix));
            Patch(type.GetMethod("CalculateDailyFoodProductionAmount", new[] { typeof(Village) }), nameof(FoodPostfix));
        }

        private static void Patch(MethodInfo method, string postfix)
        {
            if (method == null || method.IsAbstract || Patched.Contains(method)) return;
            _harmony.Patch(method, postfix: new HarmonyMethod(typeof(WelfarePatches), postfix));
            Patched.Add(method);
            ModLog.Info($"Welfare: production patch on {method.DeclaringType?.FullName}.{method.Name}.");
        }

        // __args instead of a named parameter: a replacement model may name its parameter differently.
        private static void ProductionPostfix(object[] __args, ref ExplainedNumber __result)
        {
            try
            {
                if (__args == null || __args.Length == 0 || !(__args[0] is Village village)) return;
                var factor = Welfare.ProductionFactor(village);
                if (factor != 0f) __result.AddFactor(factor, Description);
            }
            catch (Exception ex)
            {
                ModLog.Error("Welfare: production postfix failed.", ex);
            }
        }

        private static void FoodPostfix(object[] __args, ref float __result)
        {
            try
            {
                if (__args == null || __args.Length == 0 || !(__args[0] is Village village)) return;
                var factor = Welfare.ProductionFactor(village);
                if (factor != 0f) __result *= 1f + factor;
            }
            catch (Exception ex)
            {
                ModLog.Error("Welfare: food postfix failed.", ex);
            }
        }
    }

    /// <summary>No HarmonyLib type in any signature: a missing 0Harmony.dll fails only inside ApplyCore (caught).</summary>
    internal static class WelfarePatchLoader
    {
        private static bool _failed;

        /// <summary>True when the production bonus is really applied (Harmony found and patched).</summary>
        public static bool ProductionActive { get; private set; }

        public static void TryApply()
        {
            if (_failed) return;
            try
            {
                ProductionActive = ApplyCore();
            }
            catch (Exception ex)
            {
                _failed = true;
                ProductionActive = false;
                ModLog.Warn("Welfare: Harmony (Bannerlord.Harmony) not available; welfare will not change village production. " +
                            ex.GetType().Name + ": " + ex.Message);
            }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static bool ApplyCore()
        {
            WelfarePatches.Apply();
            return WelfarePatches.Active;
        }
    }
}
