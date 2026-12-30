namespace Tycoon.Sim.Core
{
    /// <summary>
    /// Between the bells trading comes in bursts. Most of the time little happens. Then, for a quarter of an hour to
    /// three, everybody trades at once and the price runs or falls. In a share a burst leans a little to one side. Which
    /// side only shows in the price, so whoever reads the chart well and gets in early is right a bit more often than not.
    /// Bursts follow from the world's seed alone, so there is nothing to save.
    /// </summary>
    public static class Bursts
    {
        public const int QuarterMinutes = 15;

        /// <summary>Places for what is not on the exchange by itself: the whole market, other countries' money, and gold and interest rates.</summary>
        public const int WholeMarket = -1, OtherMoney = -2, GoldAndRates = -3;

        private const int Longest = 3;

        /// <summary>For one share, or one contract on a good.</summary>
        private static readonly Kind Own = new Kind(55, Fix.Ratio(85, 100), Fix.FromInt(3), Fix.FromInt(5));

        /// <summary>For what moves everything at once.</summary>
        private static readonly Kind Wide = new Kind(45, Fix.Ratio(95, 100), Fix.FromInt(2), Fix.Ratio(20, 10));

        private readonly struct Kind
        {
            public readonly int StartsPerMille;
            public readonly Fix Calm, Least, More;

            public Kind(int startsPerMille, Fix calm, Fix least, Fix more)
            {
                StartsPerMille = startsPerMille;
                Calm = calm;
                Least = least;
                More = more;
            }
        }

        /// <summary>How far something moves and how much of it trades in one quarter of an hour, compared with what is usual at that time of day.</summary>
        /// <param name="place">Its place on the exchange, or one of the constants above.</param>
        /// <param name="minute">Any minute of the day.</param>
        public static Fix At(ulong seed, int place, GameDate day, int minute) => At(seed, place, day, minute, out _);

        /// <param name="side">1 or -1 for the way a burst leans, 0 without one.</param>
        public static Fix At(ulong seed, int place, GameDate day, int minute, out int side)
        {
            side = 0;
            if (day.IsWeekend || minute < MarketHours.OpenHour * 60 + MarketHours.OpenMinute || minute >= MarketHours.CloseHour * 60) return Fix.One;
            Kind kind = place < 0 ? Wide : Own;
            int quarter = minute / QuarterMinutes;
            Fix now = kind.Calm;
            for (int ago = 0; ago < Longest; ago++)
            {
                ulong luck = Mix(Mix(seed ^ 0x6275_7273_7473UL), place, day.DayNumber * 96L + quarter - ago);
                if (luck % 1_000 >= (ulong)kind.StartsPerMille || Length(luck / 1_000 % 5) <= ago) continue;
                Fix size = Fix.Ratio((long)(luck / 1_000_000 % 1_001), 1_000);
                size = kind.Least + kind.More * size * size;
                if (size <= now) continue;
                now = size;
                side = luck / 1_000_000_000_000 % 2 == 0 ? 1 : -1;
            }
            return now;
        }

        /// <summary>One time in five a burst is over after a quarter of an hour. Otherwise it lasts two or three.</summary>
        private static int Length(ulong luck) => luck == 0 ? 1 : luck < 3 ? 2 : Longest;

        private static ulong Mix(ulong key, long place, long time)
        {
            unchecked
            {
                return Mix(key + ((ulong)(place + 16) << 40) + (ulong)time);
            }
        }

        private static ulong Mix(ulong z)
        {
            unchecked
            {
                z += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }
    }
}
