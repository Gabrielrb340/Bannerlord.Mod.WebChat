using System;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using Statecraft.Config;
using Statecraft.Infrastructure;
using Statecraft.State;

namespace Statecraft.Engine
{
    /// <summary>
    /// Thin layer over the game API (gold, influence, renown, lookups, messages). Concentrated here so that
    /// differences between game versions only need fixing in one place.
    /// </summary>
    internal static class GameAccess
    {
        public static double Today => CampaignTime.Now.ToDays;

        public static Clan FindClan(string stringId) =>
            string.IsNullOrEmpty(stringId) ? null : Clan.All.FirstOrDefault(c => c.StringId == stringId);

        public static Village FindVillage(string settlementId) =>
            string.IsNullOrEmpty(settlementId) ? null : Settlement.Find(settlementId)?.Village;

        /// <summary>Who receives a project's gold return, per Return.Recipient. Null = nobody (village with no owner).</summary>
        public static Hero ReturnRecipient(Village village, ProjectInstance instance)
        {
            if (StatecraftConfig.Returns.Recipient == Config.ReturnRecipient.Investor)
            {
                var investor = FindClan(instance.InvestorClanId);
                if (investor != null && !investor.IsEliminated && investor.Leader != null) return investor.Leader;
            }
            // Owner, or a vanished investor: the village's current owner receives it.
            return village.Settlement?.OwnerClan?.Leader;
        }

        /// <summary>Who pays a project's upkeep: the investor clan's leader (or the owner, if the investor vanished).</summary>
        public static Hero UpkeepPayer(Village village, ProjectInstance instance)
        {
            var investor = FindClan(instance.InvestorClanId);
            if (investor != null && !investor.IsEliminated && investor.Leader != null) return investor.Leader;
            return village.Settlement?.OwnerClan?.Leader;
        }

        /// <summary>Transfers gold. amount > 0 credits, amount &lt; 0 debits. Returns false if there is not enough to debit.</summary>
        public static bool ChangeGold(Hero hero, int amount)
        {
            if (hero == null || amount == 0) return amount == 0;
            if (amount < 0 && hero.Gold < -amount) return false;
            // GiveGoldAction with one side null = creates/destroys gold (the game uses this for taxes and payments).
            // disableNotification: true — our own messages are less verbose than the native one.
            if (amount > 0) GiveGoldAction.ApplyBetweenCharacters(null, hero, amount, disableNotification: true);
            else GiveGoldAction.ApplyBetweenCharacters(hero, null, -amount, disableNotification: true);
            return true;
        }

        public static bool ChangeInfluence(Clan clan, float amount)
        {
            if (clan == null || amount == 0f) return amount == 0f;
            if (amount < 0 && clan.Influence < -amount) return false;
            ChangeClanInfluenceAction.Apply(clan, amount);
            return true;
        }

        public static void AddRenown(Clan clan, float amount)
        {
            if (clan?.Leader == null || amount <= 0) return;
            GainRenownAction.Apply(clan.Leader, amount, doNotNotify: true);
        }

        public static bool IsPlayerRelated(Village village, ProjectInstance instance = null)
        {
            var player = Clan.PlayerClan;
            if (player == null) return false;
            return village?.Settlement?.OwnerClan == player || (instance != null && instance.InvestorClanId == player.StringId);
        }

        /// <summary>On-screen message, only for things that involve the player and if General.ShowNotifications is on.</summary>
        public static void Notify(TextObject text, bool positive)
        {
            if (text == null || !StatecraftConfig.General.ShowNotifications) return;
            try
            {
                InformationManager.DisplayMessage(new InformationMessage(text.ToString(),
                    positive ? Color.FromUint(0xFF8FBC8F) : Color.FromUint(0xFFE0A050)));
            }
            catch (Exception ex)
            {
                ModLog.Debug("Notification failed: " + ex.Message);
            }
        }
    }
}
