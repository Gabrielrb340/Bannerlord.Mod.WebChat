using System.Runtime.CompilerServices;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.ModuleManager;
using TaleWorlds.MountAndBlade;

namespace Statecraft.ExampleAddon
{
    /// <summary>
    /// Example of an addon with a SOFT dependency on Statecraft: the mod works with or without it.
    /// Rule: nothing in THIS class mentions Statecraft types. They live in Register(), a non-inlined method
    /// that only runs when the module is active; so the JIT never tries to load Statecraft.dll without it.
    /// </summary>
    public sealed class SubModule : MBSubModuleBase
    {
        protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
        {
            base.OnGameStart(game, gameStarterObject);
            if (game.GameType is Campaign && ModuleHelper.IsModuleActive("Statecraft"))
                Register();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Register()
        {
            Statecraft.Api.VillageProjectRegistry.Register(new LibraryProject());
        }
    }
}
