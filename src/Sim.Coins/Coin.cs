using Tycoon.Sim.Core;

namespace Tycoon.Sim.Coins
{
    public enum CoinState
    {
        Trading = 1,

        /// <summary>Nobody trades it any more. What is left of it is worth nothing.</summary>
        Dead = 2,
    }

    /// <summary>How the people behind a small coin mean it. Players can only guess from what is public.</summary>
    public enum CoinIntent
    {
        /// <summary>One of the main coins.</summary>
        None = 0,
        Joke = 1,
        Earnest = 2,

        /// <summary>The makers plan to sell everything they kept.</summary>
        Trap = 3,
    }

    public sealed class Coin
    {
        internal Coin(int index, CoinSettings settings)
        {
            Index = index;
            Settings = settings;
            UnitPower = settings.UnitPower;
            Base = settings.UnitPrice;
        }

        public int Index { get; }
        public CoinSettings Settings { get; internal set; }
        /// <summary>For small coins the place of its name in the era's list, and how many coins had that name before. -1 for the main coins.</summary>
        internal int Name = -1, Turn;
        public int Listing { get; internal set; } = -1;
        public CoinState State { get; internal set; } = CoinState.Trading;
        public CoinIntent Intent { get; internal set; }
        public bool IsSmall => Intent != CoinIntent.None;
        public GameDate Born { get; internal set; }

        /// <summary>One unit on the exchange is ten to this power of coins.</summary>
        public int UnitPower { get; internal set; }

        /// <summary>All units there are.</summary>
        public long Units { get; internal set; }

        /// <summary>The part the makers of a small coin kept for themselves. Everyone can see it.</summary>
        public Fix Kept { get; internal set; }

        /// <summary>New coins a year now, as a part of all there are, and the next day that halves.</summary>
        public Fix NewCoins { get; internal set; }
        public GameDate Halves { get; internal set; }

        /// <summary>The network stands still until this hour of the run. 0 if it works.</summary>
        public long DownUntil { get; internal set; }

        /// <summary>What one unit is worth is Base times e to the power of this.</summary>
        internal Fix Log;
        internal long Base;

        /// <summary>How lively it is today, where 1 is usual.</summary>
        internal Fix Mood = Fix.One;

        /// <summary>What a crash, and a day that can go either way, add on average. Taken off again so that no one can earn from knowing it.</summary>
        internal Fix CrashCost, ShockCost;

        internal void Sync(StateSync s)
        {
            Listing = s.Value("listing", Listing);
            State = (CoinState)s.Value("state", (int)State);
            Intent = (CoinIntent)s.Value("intent", (int)Intent);
            Born = s.Value("born", Born);
            UnitPower = s.Value("unit_power", UnitPower);
            Units = s.Value("units", Units);
            Kept = s.Value("kept", Kept);
            NewCoins = s.Value("new_coins", NewCoins);
            Halves = s.Value("halves", Halves);
            DownUntil = s.Value("down_until", DownUntil);
            Log = s.Value("log", Log);
            Base = s.Value("base", Base);
            Mood = s.Value("mood", Mood);
        }
    }
}
