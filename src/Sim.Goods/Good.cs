using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Goods
{
    /// <summary>One good across the whole country, with the counts that prove nothing appears or vanishes.</summary>
    public sealed class Good
    {
        /// <summary>History is kept as ten-thousandths of the normal price at the start of the era.</summary>
        public const int HistoryScale = 10_000;
        internal const int DaysKept = 90;
        internal const int WeeksKept = 260;

        private readonly List<long> _days = new List<long>();
        private readonly List<long> _weeks = new List<long>();

        internal Good(int index, GoodSettings settings, List<GoodsMarket> markets)
        {
            Index = index;
            Settings = settings;
            Markets = markets;
        }

        public int Index { get; }
        public GoodSettings Settings { get; }

        /// <summary>One for each region.</summary>
        public IReadOnlyList<GoodsMarket> Markets { get; }

        /// <summary>The price abroad, as a natural logarithm against normal.</summary>
        internal Fix World;

        /// <summary>How much more people want of it than usual, as a natural logarithm.</summary>
        public Fix Demand { get; internal set; }

        /// <summary>The average price by use, against normal and without general inflation. 1 is normal.</summary>
        public Fix RealPrice { get; internal set; } = Fix.One;

        /// <summary>What listed companies buy in a day, or -1 to go by the era pack.</summary>
        internal long Companies = -1;

        // Everything since the game began.
        public long Opening { get; internal set; }
        public long TotalMade { get; internal set; }
        public long TotalUsed { get; internal set; }
        public long TotalImported { get; internal set; }
        public long TotalExported { get; internal set; }

        /// <summary>What traders have on the way.</summary>
        public long OnTheWay { get; internal set; }

        /// <summary>What people have bought to keep, in storage or on the way.</summary>
        public long Kept { get; internal set; }

        /// <summary>The next day on which a big price move may be news again.</summary>
        internal GameDate QuietUntil;

        /// <summary>Prices including inflation, oldest first. The last one is today's.</summary>
        public IReadOnlyList<long> Days => _days;
        public IReadOnlyList<long> Weeks => _weeks;

        public long Stock
        {
            get
            {
                long total = 0;
                foreach (GoodsMarket market in Markets) total += market.Stock;
                return total;
            }
        }

        /// <summary>Zero as long as every unit is accounted for.</summary>
        public long Missing => Opening + TotalMade + TotalImported - TotalUsed - TotalExported - Stock - OnTheWay - Kept;

        internal void Record(long price, bool endOfWeek)
        {
            Append(_days, price, DaysKept);
            if (endOfWeek) Append(_weeks, price, WeeksKept);
        }

        private static void Append(List<long> list, long value, int most)
        {
            if (list.Count == most) list.RemoveAt(0);
            list.Add(value);
        }

        internal void Sync(StateSync s)
        {
            int regions = Markets.Count;
            s.List("markets", (List<GoodsMarket>)Markets, GoodsMarket.Sync);
            if (Markets.Count != regions) throw new System.ArgumentException("This save has a different number of regions.");
            World = s.Value("world", World);
            Demand = s.Value("demand", Demand);
            RealPrice = s.Value("real_price", RealPrice);
            Companies = s.Value("companies", Companies);
            Opening = s.Value("opening", Opening);
            TotalMade = s.Value("total_made", TotalMade);
            TotalUsed = s.Value("total_used", TotalUsed);
            TotalImported = s.Value("total_imported", TotalImported);
            TotalExported = s.Value("total_exported", TotalExported);
            Kept = s.Value("kept", Kept);
            QuietUntil = s.Value("quiet_until", QuietUntil);
            SyncChanges(s, "days", _days);
            SyncChanges(s, "weeks", _weeks);
        }

        /// <summary>Neighboring prices are close together, so the steps between them take half the room.</summary>
        private static void SyncChanges(StateSync s, string name, List<long> prices)
        {
            var steps = new List<long>(prices.Count);
            long last = 0;
            foreach (long price in prices)
            {
                steps.Add(price - last);
                last = price;
            }
            s.Packed(name, steps);
            if (!s.Loading) return;
            prices.Clear();
            last = 0;
            foreach (long step in steps) prices.Add(last += step);
        }
    }

    public enum GoodsNewsKind
    {
        /// <summary>Makers in one region had to cut output.</summary>
        Trouble = 1,

        /// <summary>The price moved a lot in three months.</summary>
        BigMove = 2,

        /// <summary>Something blocks a route. The good is -1 and the region is the route.</summary>
        RouteTrouble = 3,
    }

    public readonly struct GoodsNews
    {
        public readonly int Good;

        /// <summary>The region, or -1 for the whole country.</summary>
        public readonly int Region;
        public readonly GoodsNewsKind Kind;
        public readonly Fix Size;

        public GoodsNews(int good, int region, GoodsNewsKind kind, Fix size)
        {
            Good = good;
            Region = region;
            Kind = kind;
            Size = size;
        }
    }
}
