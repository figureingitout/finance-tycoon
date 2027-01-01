using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Markets
{
    /// <summary>The right to buy (a call) or to sell (a put) one share at a fixed price up to its last day.</summary>
    public readonly struct OptionSeries : IEquatable<OptionSeries>
    {
        /// <summary>The place of the share or fund on the exchange.</summary>
        public readonly int Listing;
        public readonly bool Call;

        /// <summary>The fixed price, in ten-thousandths of a dollar.</summary>
        public readonly long Strike;

        /// <summary>It ends at the closing bell of this day.</summary>
        public readonly GameDate LastDay;

        public OptionSeries(int listing, bool call, long strike, GameDate lastDay)
        {
            Listing = listing;
            Call = call;
            Strike = strike;
            LastDay = lastDay;
        }

        public bool Equals(OptionSeries other) => Listing == other.Listing && Call == other.Call && Strike == other.Strike && LastDay == other.LastDay;
        public override bool Equals(object? obj) => obj is OptionSeries other && Equals(other);
        public override int GetHashCode() => unchecked((int)(Listing * 31 + Strike * 7 + LastDay.DayNumber * 2 + (Call ? 1 : 0)));
        public static bool operator ==(OptionSeries a, OptionSeries b) => a.Equals(b);
        public static bool operator !=(OptionSeries a, OptionSeries b) => !a.Equals(b);
    }

    /// <summary>
    /// Which options are on offer. As on real exchanges that follows from the price of the share and the calendar alone, so
    /// nothing has to be remembered about options that nobody holds.
    /// </summary>
    public static class OptionChain
    {
        /// <summary>One contract is for this many shares.</summary>
        public const int SharesEach = 100;
        public const int Weeks = 4, Months = 6, YearsAhead = 2, Dailies = 5;

        /// <summary>Shares below this price have no options.</summary>
        public const long LowestPrice = 50_000;
        private const long Dollar = 10_000;

        /// <summary>
        /// The last days on offer, soonest first: the next four Fridays, the third Friday of the next six months, and of January
        /// for up to two years. Busy funds also have one for each of the next five workdays.
        /// </summary>
        /// <param name="today">A day whose closing bell has not rung yet.</param>
        public static List<GameDate> LastDays(GameDate today, bool everyDay)
        {
            var days = new List<GameDate>();
            if (everyDay)
            {
                GameDate day = today.NextWorkday();
                for (int i = 0; i < Dailies; i++, day = day.AddDays(1).NextWorkday()) Add(day);
            }
            GameDate friday = today.AddDays((5 - today.Weekday + 7) % 7);
            for (int i = 0; i < Weeks; i++) Add(friday.AddDays(i * 7));
            int year = today.Year, month = today.Month;
            for (int found = 0; found < Months;)
            {
                GameDate third = ThirdFriday(year, month);
                if (third >= today)
                {
                    Add(third);
                    found++;
                }
                if (++month <= 12) continue;
                month = 1;
                year++;
            }
            for (int ahead = 1; ahead <= YearsAhead; ahead++) Add(ThirdFriday(today.Year + ahead, 1));
            days.Sort();
            return days;

            void Add(GameDate day)
            {
                if (!days.Contains(day)) days.Add(day);
            }
        }

        public static GameDate ThirdFriday(int year, int month)
        {
            GameDate first = GameDate.Of(year, month, 1);
            return first.AddDays((5 - first.Weekday + 7) % 7 + 14);
        }

        /// <summary>How far apart strikes near a price are: about a fortieth of it, in round numbers.</summary>
        public static long StepAt(long price)
        {
            long wanted = Math.Max(Dollar / 2, price / 40), step = Dollar / 2;
            for (int i = 0; ; i++)
            {
                // 0.50, 1, 2.50, 5, 10, 25, 50, 100, 250 ...
                long next = i % 3 == 1 ? step / 2 * 5 : step * 2;
                if (next > wanted) return step;
                step = next;
            }
        }

        /// <summary>The strikes on offer, lowest first. The longer an option lasts, the further away they reach, in wider steps.</summary>
        public static List<long> Strikes(long price, GameDate today, GameDate last)
        {
            var strikes = new List<long>();
            long days = Math.Max(0, last.DayNumber - today.DayNumber), step = StepAt(price);
            long near = Math.Max(price / 5, step * 5), far = Math.Max(step * 8, days <= 35 ? price * 2 / 5 : days <= 200 ? price * 3 / 4 : price * 3 / 2);
            for (long strike = step; strike <= price + far; strike += step)
            {
                // Below the price a strike is as far away as one above it when it is as many times smaller.
                bool close = strike >= price - near && strike < price + near;
                if ((close || strike % (step * 4) == 0) && WideMath.MulDiv(strike, price + far, price) >= price) strikes.Add(strike);
            }
            return strikes;
        }

        /// <summary>Whether somebody may still open this one. Close to the prices of today, a little more is allowed than the list shows, because prices move while somebody looks.</summary>
        public static bool IsOffered(OptionSeries series, long price, GameDate today, bool everyDay)
        {
            if (price < LowestPrice || series.Strike <= 0 || !LastDays(today, everyDay).Contains(series.LastDay)) return false;
            foreach (long near in new[] { price, price * 21 / 20, price * 19 / 20 })
            {
                if (Strikes(near, today, series.LastDay).Contains(series.Strike)) return true;
            }
            return false;
        }
    }
}
