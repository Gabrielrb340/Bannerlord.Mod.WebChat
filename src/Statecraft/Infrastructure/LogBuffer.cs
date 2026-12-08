using System;
using System.Collections.Generic;
using System.Linq;

namespace Statecraft.Infrastructure
{
    /// <summary>One log line as the dev panel sees it.</summary>
    public sealed class LogEntry
    {
        public long Seq { get; set; }
        public string Time { get; set; }
        public string Level { get; set; }
        /// <summary>Text before the first ':' when it looks like a tag ("Engine", "LordAi", "Config"...); empty otherwise.</summary>
        public string Category { get; set; }
        public string Message { get; set; }
        public string Exception { get; set; }
        public bool Worker { get; set; }
        /// <summary>Campaign day when it was written (-1 outside a campaign).</summary>
        public double Day { get; set; }
    }

    /// <summary>
    /// In-memory ring buffer of log entries for the dev panel. Thread-safe. Memory only (never saved).
    /// Capacity comes from Dev.LogBufferSize; disabled = nothing is stored.
    /// </summary>
    internal static class LogBuffer
    {
        private static readonly object Gate = new object();
        private static readonly LinkedList<LogEntry> Entries = new LinkedList<LogEntry>();
        private static long _seq;

        public static bool Enabled { get; set; }
        public static int Capacity { get; set; } = 1;

        public static void Add(LogLevel level, string message, Exception ex, bool worker)
        {
            try
            {
                var entry = new LogEntry
                {
                    Time = DateTime.Now.ToString("HH:mm:ss.fff"),
                    Level = level.ToString(),
                    Category = CategoryOf(message),
                    Message = message ?? "",
                    Exception = ex?.ToString(),
                    Worker = worker,
                    Day = CurrentDay(),
                };
                lock (Gate)
                {
                    entry.Seq = ++_seq;
                    Entries.AddLast(entry);
                    while (Entries.Count > Math.Max(1, Capacity)) Entries.RemoveFirst();
                }
            }
            catch
            {
                // Logging never throws.
            }
        }

        /// <summary>Entries with Seq greater than <paramref name="since"/> (at most <paramref name="max"/>, newest kept).</summary>
        public static List<LogEntry> Since(long since, int max)
        {
            lock (Gate)
            {
                var list = Entries.Where(e => e.Seq > since).ToList();
                return list.Count > max ? list.Skip(list.Count - max).ToList() : list;
            }
        }

        public static void Clear()
        {
            lock (Gate) Entries.Clear();
        }

        private static string CategoryOf(string message)
        {
            if (string.IsNullOrEmpty(message)) return "";
            var colon = message.IndexOf(':');
            if (colon <= 0 || colon > 20) return "";
            var tag = message.Substring(0, colon);
            return tag.IndexOf(' ') >= 0 ? "" : tag;
        }

        private static double CurrentDay()
        {
            try { return TaleWorlds.CampaignSystem.Campaign.Current != null ? Math.Round(TaleWorlds.CampaignSystem.CampaignTime.Now.ToDays, 1) : -1; }
            catch { return -1; }
        }
    }
}
