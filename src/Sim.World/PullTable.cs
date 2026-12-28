using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// What one kind of event does to rates, bonds, gold, currencies and goods over the months after it, if nobody saw it
    /// coming. Measured with pairs of worlds that differ in nothing else. Made with "tycoon pulls", never by hand.
    /// </summary>
    public sealed class PullTable
    {
        /// <summary>Days since the event, from 0. After the last one nothing is left.</summary>
        public static readonly int[] Days = { 0, 2, 5, 10, 20, 30, 45, 60, 90, 120, 150, 180, 240, 300, 365, 450, 540, 640, 730, 900, 1080, 1260, 1440 };

        /// <summary>How many days ahead a forecast looks.</summary>
        public static readonly int[] Ahead = { 0, 15, 30, 60, 90, 135, 180, 240, 300, 365 };
        public static int LastDay => Days[Days.Length - 1];

        /// <summary>The part of the largest move that holders expect to stay for long. It goes into prices on the first day.</summary>
        private static readonly Fix Stays = Fix.Ratio(60, 100);

        /// <summary>By day since the event.</summary>
        public Series TwoYears = new Series(), TenYears = new Series(), ThirtyYears = new Series(), Spread = new Series(), Gold = new Series(), BaseRate = new Series();
        public readonly List<Series> Currencies = new List<Series>();

        /// <summary>By good. Null for a good without futures.</summary>
        public readonly List<Series?> Goods = new List<Series?>();

        /// <summary>How far forecasts from published figures miss, by day since the event and then days ahead.</summary>
        public List<List<Fix>> BaseRateMissed = new List<List<Fix>>(), LongRateMissed = new List<List<Fix>>();
        public readonly List<List<List<Fix>>?> GoodsMissed = new List<List<List<Fix>>?>();

        public sealed class Series
        {
            private readonly List<Fix> _values;
            private readonly Fix _held;

            public Series() : this(new List<Fix>()) { }

            public Series(List<Fix> values)
            {
                _values = values;
                foreach (Fix value in values) if (Size(value) > Size(_held)) _held = value;
                _held *= Stays;
            }

            private static Fix Size(Fix value) => value < Fix.Zero ? -value : value;

            /// <summary>What prices take in on the first day.</summary>
            public Fix Held => _held;

            /// <summary>What the figures alone would do by this day.</summary>
            public Fix At(long day)
            {
                if (_values.Count == 0 || day < 0 || day >= LastDay) return Fix.Zero;
                Place(Days, day, out int at, out Fix part);
                return _values[at] + (_values[at + 1] - _values[at]) * part;
            }

            /// <summary>What has to be added on this day so that the whole move comes at once and then fades slowly.</summary>
            public Fix Push(long day) => day >= LastDay ? Fix.Zero : _held * (Fix.One - Fix.Ratio(day, LastDay)) - At(day);
        }

        /// <summary>How far a forecast misses that is made some days after the event, for some days ahead.</summary>
        public static Fix Missed(List<List<Fix>>? table, long day, long ahead)
        {
            if (table == null || table.Count == 0 || day < 0 || day >= LastDay || ahead <= 0) return Fix.Zero;
            Place(Days, day, out int at, out Fix part);
            Place(Ahead, Math.Min(ahead, Ahead[Ahead.Length - 1]), out int far, out Fix partFar);
            Fix now = table[at][far] + (table[at][far + 1] - table[at][far]) * partFar, next = table[at + 1][far] + (table[at + 1][far + 1] - table[at + 1][far]) * partFar;
            return now + (next - now) * part;
        }

        private static void Place(int[] marks, long day, out int at, out Fix part)
        {
            at = 0;
            while (at < marks.Length - 2 && marks[at + 1] <= day) at++;
            part = Fix.Ratio(day - marks[at], marks[at + 1] - marks[at]);
        }
    }
}
