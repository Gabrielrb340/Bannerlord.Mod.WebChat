using System;
using System.Linq;
using TaleWorlds.Library;
using Statecraft.State;

namespace Statecraft.Infrastructure
{
    /// <summary>
    /// "Hard reset" of the mod in the current campaign: every project in every village (building, operating, history),
    /// the village records, the court (cases, facts, petitions, cooldowns, immunity) and the deal memory are erased.
    /// Kept: the clan profiles (a cache that costs AI tokens to rebuild) and the settings.
    /// What the projects already did to the world stays (Hearth, prosperity, loyalty, militia, gold paid or received):
    /// those are game values, not ours. Nothing is written to disk until the player saves.
    /// Entry points: the button in the per-save MCM screen and "statecraft.reset confirm".
    /// </summary>
    public static class HardReset
    {
        /// <summary>Why it cannot run now, or null.</summary>
        public static string Block()
        {
            var state = StatecraftStateBehavior.Current;
            if (state == null || TaleWorlds.CampaignSystem.Campaign.Current == null) return "no campaign loaded.";
            if (state.Courts.Any(c => c.Status == CourtStatus.Pending)) return "a court is waiting for the AI; try again when it ends.";
            return null;
        }

        /// <summary>Asks for confirmation (inquiry), then resets.</summary>
        public static void Request()
        {
            var block = Block();
            if (block != null)
            {
                InformationManager.DisplayMessage(new InformationMessage("Statecraft: reset não disponível - " + block));
                return;
            }
            var state = StatecraftStateBehavior.Current;
            var projects = state.Villages.Values.Sum(v => v.Active.Count);
            InformationManager.ShowInquiry(new InquiryData(
                "Statecraft: apagar tudo do mod neste save?",
                $"Serão apagados {projects} projeto(s) ativo(s) em {state.Villages.Count} vila(s), o histórico das vilas e da corte " +
                $"({state.Courts.Count} caso(s)), petições e fatos guardados.\n\n" +
                "O que os projetos já fizeram no mundo (lareiras, prosperidade, ouro) fica como está. Os perfis dos clãs são mantidos.\n\n" +
                "Só vale depois que você salvar o jogo. Não dá para desfazer (a não ser carregando um save anterior).",
                true, true, "Apagar", "Cancelar",
                () => InformationManager.DisplayMessage(new InformationMessage("Statecraft: " + Apply())),
                null), true, false);
        }

        /// <summary>Resets now (no confirmation). Returns what was done.</summary>
        public static string Apply()
        {
            var block = Block();
            if (block != null) return "reset not done: " + block;
            var old = StatecraftStateBehavior.Current;
            var projects = old.Villages.Values.Sum(v => v.Active.Count);
            var fresh = new StatecraftState { ClanProfiles = old.ClanProfiles };
            StatecraftStateBehavior.Replace(fresh);
            try { Court.CourtUi.Reset(); } catch (Exception ex) { ModLog.Error("Reset: court UI.", ex); }
            var msg = $"mod state reset: {projects} active project(s) in {old.Villages.Count} village(s) and {old.Courts.Count} court case(s) erased; save the game to keep it.";
            ModLog.Info("Reset: " + msg);
            return msg;
        }
    }
}
