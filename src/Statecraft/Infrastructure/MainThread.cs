using System;
using System.Collections.Concurrent;

namespace Statecraft.Infrastructure
{
    /// <summary>
    /// Runs actions on the game's main thread (drained in SubModule.OnApplicationTick). Anything that reads or changes
    /// the campaign from another thread (dev panel, external AI in step 5) MUST go through here: the campaign
    /// objects are not thread-safe and touching them from a worker can corrupt the save.
    /// </summary>
    internal static class MainThread
    {
        private const int MaxPerFrame = 32; // keeps a burst of requests from stalling a frame

        private static readonly ConcurrentQueue<Action> Queue = new ConcurrentQueue<Action>();

        public static void Post(Action action)
        {
            if (action != null) Queue.Enqueue(action);
        }

        public static void Drain()
        {
            for (var i = 0; i < MaxPerFrame && Queue.TryDequeue(out var action); i++)
            {
                try { action(); }
                catch (Exception ex) { ModLog.Error("MainThread: queued action failed.", ex); }
            }
        }
    }
}
