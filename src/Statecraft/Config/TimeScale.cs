using System;

namespace Statecraft.Config
{
    /// <summary>
    /// The mod's calendar. Every duration, rate and chance in the XML/MCM is written for a REFERENCE year of 84 days
    /// (Bannerlord's own calendar: 7-day weeks, 21-day seasons, 4 seasons). General.DaysPerYear lets the player say how
    /// many campaign days a "year" lasts; everything is converted here so that the same FRACTION OF A YEAR is kept:
    ///   - durations/intervals:  days × (DaysPerYear / 84)
    ///   - per-week rates:       spread so that the total PER YEAR stays the same
    ///   - daily chances:        p' = 1 − (1 − p)^(84 / DaysPerYear)   (same expected occurrences per year)
    /// With the default (84) every factor is 1 and nothing changes.
    /// </summary>
    public static class TimeScale
    {
        /// <summary>Bannerlord's calendar (CampaignTime: 7 × 3 × 4). The unit the XML and MCM values are written in, not a tunable.</summary>
        public const int ReferenceDaysPerYear = 84;
        public const int DaysPerWeek = 7;

        public static int DaysPerYear => Math.Max(1, SafeDaysPerYear());

        /// <summary>DaysPerYear / 84. 1 with the default calendar; 2 = the mod's year lasts twice as many days.</summary>
        public static float YearFactor => DaysPerYear / (float)ReferenceDaysPerYear;

        /// <summary>Reference days → campaign days (cooldowns, intervals, durations). Never below 1 when the input is positive.</summary>
        public static int Days(int referenceDays) =>
            referenceDays <= 0 ? 0 : Math.Max(1, (int)Math.Round(referenceDays * YearFactor));

        /// <summary>A "per week" amount (reference) → amount actually applied per campaign day.</summary>
        public static float PerDay(float perReferenceWeek) => perReferenceWeek / DaysPerWeek / YearFactor;

        /// <summary>A "per week" amount (reference) → amount actually applied per campaign week (what the UI shows).</summary>
        public static float PerWeek(float perReferenceWeek) => perReferenceWeek / YearFactor;

        /// <summary>A "per week" amount (reference) → total per mod year (independent of DaysPerYear).</summary>
        public static float PerYear(float perReferenceWeek) => perReferenceWeek * ReferenceDaysPerYear / DaysPerWeek;

        /// <summary>A daily chance (reference) → daily chance that keeps the same expected occurrences per year.</summary>
        public static float Chance(float perReferenceDay)
        {
            if (perReferenceDay <= 0) return 0f;
            if (perReferenceDay >= 1) return 1f;
            return (float)(1.0 - Math.Pow(1.0 - perReferenceDay, 1.0 / YearFactor));
        }

        /// <summary>Campaign days → mod years (for display and the payback logic).</summary>
        public static float Years(double days) => (float)(days / DaysPerYear);

        private static int SafeDaysPerYear()
        {
            try { return StatecraftConfig.IsLoaded ? StatecraftConfig.General.DaysPerYear : ReferenceDaysPerYear; }
            catch { return ReferenceDaysPerYear; }
        }
    }
}
