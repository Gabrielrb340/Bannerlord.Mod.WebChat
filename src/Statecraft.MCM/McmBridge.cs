using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using MCM.Abstractions.FluentBuilder;
using Statecraft.Infrastructure;
using Statecraft.Integration;

namespace Statecraft.MCM
{
    /// <summary>
    /// Entry point of the MCM bridge, invoked via reflection by OptionalIntegrations.TryLoadMcmBridge.
    /// Returns the IMcmIntegration (an interface defined in the core) or null if MCM is incompatible.
    /// </summary>
    public static class McmBridge
    {
        public static IMcmIntegration Initialize()
        {
            try
            {
                var mcmAssembly = ProbeMcm();
                ModLog.Info($"MCM detected: {mcmAssembly.Name} {mcmAssembly.Version}");
                return Create();
            }
            catch (Exception ex)
            {
                ModLog.Error("MCM bridge: incompatible MCM.", ex);
                return null;
            }
        }

        // The JIT resolves the types a method uses when it COMPILES that method, before running the first line.
        // Keeping the MCM types in separate, non-inlined methods makes a TypeLoadException fall into
        // Initialize's try, at startup, instead of happening later in the middle of a campaign.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static AssemblyName ProbeMcm() => typeof(BaseSettingsBuilder).Assembly.GetName();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static IMcmIntegration Create() => new McmIntegration();
    }
}
