using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Statecraft.Infrastructure
{
    /// <summary>
    /// Session-only activity counters (memory only, never saved): lets you check, over the passing days, that the
    /// daily ticks run and what the mod did. Read with the console command statecraft.activity.
    /// Cleared when the campaign ends / a save is loaded.
    /// </summary>
    internal static class ActivityTracker
    {
        // Counter names (also the labels in the report).
        public const string EngineTick = "engine: villages processed";
        public const string RiskTick = "risks: villages rolled";
        public const string LordDecision = "lords: decisions";
        public const string LordInvest = "lords: projects started";
        public const string PlayerInvest = "player: projects started";
        public const string Completed = "projects completed";
        public const string Finished = "projects finished";
        public const string Payout = "gold returned (payouts)";
        public const string Unpaid = "upkeep unpaid";
        public const string Event = "events fired";

        private const int KeepDays = 120;
        private const int KeepEntries = 200;

        private sealed class Counter
        {
            public int Count;
            public float Sum;
        }

        private static readonly SortedDictionary<int, Dictionary<string, Counter>> ByDay = new SortedDictionary<int, Dictionary<string, Counter>>();
        private static readonly LinkedList<string> Entries = new LinkedList<string>();
        private static readonly object Lock = new object();

        public static void Count(string counter, float value = 0f)
        {
            var day = Today();
            lock (Lock)
            {
                if (!ByDay.TryGetValue(day, out var counters)) ByDay[day] = counters = new Dictionary<string, Counter>();
                if (!counters.TryGetValue(counter, out var c)) counters[counter] = c = new Counter();
                c.Count++;
                c.Sum += value;
                while (ByDay.Count > KeepDays) ByDay.Remove(ByDay.Keys.First());
            }
        }

        /// <summary>Counter + a line in the recent-activity list.</summary>
        public static void Record(string counter, string text, float value = 0f)
        {
            Count(counter, value);
            lock (Lock)
            {
                Entries.AddLast($"day {Today()}: {text}");
                while (Entries.Count > KeepEntries) Entries.RemoveFirst();
            }
        }

        public static void Reset()
        {
            lock (Lock)
            {
                ByDay.Clear();
                Entries.Clear();
            }
        }

        public static string Report(int days, int recent)
        {
            var today = Today();
            var sb = new StringBuilder();
            lock (Lock)
            {
                if (ByDay.Count == 0) return "No activity recorded yet in this session (advance at least one day).";
                var first = ByDay.Keys.First();
                sb.AppendLine($"Today: day {today}. Recording since day {first} (this session only).");

                sb.AppendLine("Per day (last days):");
                var names = ByDay.Values.SelectMany(d => d.Keys).Distinct().OrderBy(n => n).ToList();
                foreach (var day in ByDay.Keys.Where(d => d > today - days))
                {
                    var c = ByDay[day];
                    sb.AppendLine($"  day {day}: " + string.Join(" | ", names.Where(c.ContainsKey).Select(n => Short(n, c[n]))));
                }

                sb.AppendLine("Session totals:");
                foreach (var name in names)
                {
                    var count = ByDay.Values.Where(d => d.ContainsKey(name)).Sum(d => d[name].Count);
                    var sum = ByDay.Values.Where(d => d.ContainsKey(name)).Sum(d => d[name].Sum);
                    sb.AppendLine($"  {name}: {count}{(sum != 0 ? $" (total {sum:0})" : "")}");
                }

                var missing = Enumerable.Range(first, Math.Max(0, today - first)).Where(d => !ByDay.ContainsKey(d)).ToList();
                if (missing.Count > 0) sb.AppendLine($"WARNING: days with no tick at all: {string.Join(", ", missing.Take(10))}{(missing.Count > 10 ? "..." : "")}");

                if (recent > 0 && Entries.Count > 0)
                {
                    sb.AppendLine($"Recent ({Math.Min(recent, Entries.Count)} of {Entries.Count}):");
                    foreach (var e in Entries.Skip(Math.Max(0, Entries.Count - recent))) sb.AppendLine("  " + e);
                }
            }
            return sb.ToString().TrimEnd();
        }

        private static string Short(string name, Counter c) => c.Sum != 0 ? $"{name} {c.Count} ({c.Sum:0})" : $"{name} {c.Count}";

        private static int Today()
        {
            try { return (int)Math.Floor(TaleWorlds.CampaignSystem.CampaignTime.Now.ToDays); }
            catch { return -1; }
        }
    }
}
