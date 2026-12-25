using Tycoon.Sim.Core;

namespace Tycoon.Sim.Goods
{
    /// <summary>
    /// One good in one region. Amounts are whole thousandths of a unit, so none is ever lost to rounding.
    /// Inside the engine 1 is a price from the era pack before freight, with rising prices everywhere left out.
    /// </summary>
    public sealed class GoodsMarket
    {
        /// <summary>The price as a natural logarithm, so that it can rise and fall by percentages.</summary>
        internal Fix Log;

        /// <summary>The same price as a plain number.</summary>
        internal Fix Level = Fix.One;

        /// <summary>The most that makers here can produce in a day.</summary>
        public long Capacity { get; internal set; }
        public long Stock { get; internal set; }

        /// <summary>The share of capacity that stands still, until <see cref="TroubleUntil"/>.</summary>
        public Fix Trouble { get; internal set; }
        public GameDate TroubleUntil { get; internal set; }

        // Yesterday's amounts, for screens.
        public long Made { get; internal set; }
        public long Used { get; internal set; }
        public long Imported { get; internal set; }
        public long Exported { get; internal set; }

        /// <summary>More came in from other regions than went out, if above zero.</summary>
        public long MovedIn { get; internal set; }

        /// <summary>What traders have on the way here, apart from late loads. Worked out from the loads.</summary>
        public long OnTheWay { get; internal set; }

        /// <summary>What single companies bought or sold here since the last daily step.</summary>
        internal long BoughtToday, SoldToday;

        /// <summary>Needs of the day while it is being worked out.</summary>
        internal long Need;

        internal GoodsMarket Copy() => (GoodsMarket)MemberwiseClone();

        internal static GoodsMarket Sync(StateSync s, GoodsMarket market)
        {
            market ??= new GoodsMarket();
            market.Log = s.Value("log", market.Log);
            market.Capacity = s.Value("capacity", market.Capacity);
            market.Stock = s.Value("stock", market.Stock);
            market.Trouble = s.Value("trouble", market.Trouble);
            market.TroubleUntil = s.Value("trouble_until", market.TroubleUntil);
            market.Made = s.Value("made", market.Made);
            market.Used = s.Value("used", market.Used);
            market.Imported = s.Value("imported", market.Imported);
            market.Exported = s.Value("exported", market.Exported);
            market.MovedIn = s.Value("moved_in", market.MovedIn);
            market.BoughtToday = s.Value("bought", market.BoughtToday);
            market.SoldToday = s.Value("sold", market.SoldToday);
            if (s.Loading) market.Level = FixMath.Exp(market.Log);
            return market;
        }
    }
}
