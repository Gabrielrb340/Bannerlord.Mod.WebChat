using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.Settlements;
using Statecraft.Config;

namespace Statecraft.UI
{
    /// <summary>
    /// Adds "Projetos da vila" to the vanilla village menu (id "village", created by PlayerTownVisitCampaignBehavior).
    /// Menu options are not saved, so the mod stays removable. Shown in every village (in others' villages the list
    /// is informative and explains why you cannot invest), only while General.Enabled.
    /// </summary>
    public sealed class VillageMenuBehavior : CampaignBehaviorBase
    {
        private const int MenuIndex = 2; // after "Recruit troops" / "Buy products"

        public VillageMenuBehavior() : base("VillageInvest_Menu") { }

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);
        }

        public override void SyncData(IDataStore dataStore) { }

        private static void OnSessionLaunched(CampaignGameStarter starter)
        {
            starter.AddGameMenuOption("village", "statecraft_projects", "{=vi_menu_projects}Projetos da vila",
                OnCondition, OnConsequence, false, MenuIndex);
        }

        private static bool OnCondition(MenuCallbackArgs args)
        {
            args.optionLeaveType = GameMenuOption.LeaveType.Manage;
            return StatecraftConfig.General.Enabled && Settlement.CurrentSettlement?.IsVillage == true;
        }

        private static void OnConsequence(MenuCallbackArgs args)
        {
            VillageProjectsScreen.Open(Settlement.CurrentSettlement?.Village);
        }
    }
}
