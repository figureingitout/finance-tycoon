using System;
using System.Collections.Generic;

namespace Tycoon.Sim.Markets
{
    public enum SetupKind
    {
        None = 0,

        /// <summary>The trend goes one way, and the price comes back from a band on the other side.</summary>
        BackFromBand = 1,

        /// <summary>The short average crosses the long one in the direction of the trend.</summary>
        CrossWithTrend = 2,

        /// <summary>The same, not long after the price was at the band.</summary>
        StretchAndSnap = 3,
    }

    /// <summary>
    /// What people who read charts look for at the end of each day: the averages of 10 and 50 days, bands around 20 days
    /// and the trend of 90 days. The charts show the same lines with the same lengths, so a player can see what they see.
    /// </summary>
    public readonly struct ChartSetup
    {
        public const int ShortDays = 10, LongDays = 50, BandDays = 20, TrendDays = 90;

        /// <summary>How many days ago the price may have been at a band.</summary>
        public const int BandWithin = 15;

        public readonly SetupKind Kind;

        /// <summary>1 if it speaks for a rise, -1 for a fall.</summary>
        public readonly int Side;

        private ChartSetup(SetupKind kind, int side)
        {
            Kind = kind;
            Side = side;
        }

        /// <param name="last">The day to look at, which must be over. Only it and the days before it count.</param>
        public static ChartSetup Find(IReadOnlyList<Candle> days, int last)
        {
            if (last < TrendDays - 1 || last >= days.Count) return default;
            int cross = Cross(days, last), back = cross != 0 ? 0 : Back(days, last);
            if (cross == 0 && back == 0) return default;
            int trend = Trend(days, last);
            if (back != 0) return back == trend ? new ChartSetup(SetupKind.BackFromBand, back) : default;
            if (cross != trend) return default;
            for (int day = last; day > last - BandWithin; day--)
            {
                if (AtBand(days, day, cross > 0 ? days[day].Low : days[day].High) == cross) return new ChartSetup(SetupKind.StretchAndSnap, cross);
            }
            return new ChartSetup(SetupKind.CrossWithTrend, cross);
        }

        /// <summary>1 on the day the short average rises above the long one, and -1 on the day it falls below.</summary>
        private static int Cross(IReadOnlyList<Candle> days, int day)
        {
            long now = Sum(days, day, ShortDays) * (LongDays / ShortDays) - Sum(days, day, LongDays), before = Sum(days, day - 1, ShortDays) * (LongDays / ShortDays) - Sum(days, day - 1, LongDays);
            return now > 0 && before <= 0 ? 1 : now < 0 && before >= 0 ? -1 : 0;
        }

        private static long Sum(IReadOnlyList<Candle> days, int day, int count)
        {
            long sum = 0;
            for (int i = day - count + 1; i <= day; i++) sum += days[i].Close;
            return sum;
        }

        /// <summary>1 if the straight line through the last days rises, and -1 if it falls.</summary>
        private static int Trend(IReadOnlyList<Candle> days, int day)
        {
            long slope = 0;
            for (int i = 0; i < TrendDays; i++) slope += (2 * i - TrendDays + 1) * days[day - TrendDays + 1 + i].Close;
            return Math.Sign(slope);
        }

        /// <summary>1 on the first day that ends above the lower band again, and -1 on the first that ends below the upper one.</summary>
        private static int Back(IReadOnlyList<Candle> days, int day)
        {
            int before = AtBand(days, day - 1, days[day - 1].Close);
            return before != 0 && AtBand(days, day, days[day].Close) != before ? before : 0;
        }

        /// <summary>1 if this price is at the lower band of a day or below it, and -1 at the upper one or above.</summary>
        private static int AtBand(IReadOnlyList<Candle> days, int day, long price)
        {
            // Counted from the last price in steps that keep the squares small, also after a share has lost nearly everything.
            long from = days[day].Close, highest = price, sum = 0, squares = 0;
            for (int i = day - BandDays + 1; i <= day; i++) highest = Math.Max(highest, days[i].Close);
            long step = Math.Max(1, Math.Max(from, highest / 100) / 100_000);
            for (int i = day - BandDays + 1; i <= day; i++)
            {
                long away = (days[i].Close - from) / step;
                sum += away;
                squares += away * away;
            }

            // Two standard deviations, all of it times the number of days.
            long off = (price - from) / step * BandDays - sum, spread = BandDays * squares - sum * sum;
            if (off == 0 || spread == 0 || off * off < 4 * spread) return 0;
            return off < 0 ? 1 : -1;
        }
    }
}
