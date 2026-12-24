using Tycoon.Sim.Core;

namespace Tycoon.Sim.Macro
{
    /// <summary>When releases and rate decisions happen. The dates are known in advance, as in real life.</summary>
    public static class MacroCalendar
    {
        public const int ReleaseHour = 8;
        public const int RateDecisionHour = 14;

        /// <summary>The first Friday of the month.</summary>
        public static GameDate JobsDay(int year, int month)
        {
            GameDate first = GameDate.Of(year, month, 1);
            return first.AddDays((5 - first.Weekday + 7) % 7);
        }

        public static GameDate InflationDay(int year, int month) => GameDate.Of(year, month, 12).NextWorkday();

        /// <summary>The 26th, or the next workday, in the month after each quarter ends.</summary>
        public static GameDate GdpDay(int year, int month) => GameDate.Of(year, month, 26).NextWorkday();

        public static bool HasGdpRelease(int month) => month % 3 == 1;

        /// <summary>The third Wednesday, eight times a year.</summary>
        public static GameDate RateDecisionDay(int year, int month)
        {
            GameDate first = GameDate.Of(year, month, 1);
            return first.AddDays((3 - first.Weekday + 7) % 7 + 14);
        }

        public static bool HasRateDecision(int month) =>
            month == 1 || month == 3 || month == 5 || month == 6 || month == 7 || month == 9 || month == 10 || month == 12;
    }
}
