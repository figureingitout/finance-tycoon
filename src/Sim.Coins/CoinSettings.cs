using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Coins
{
    /// <summary>One made-up coin, from the era pack. Rates are yearly fractions.</summary>
    public sealed class CoinSettings
    {
        public string Id = "";
        public string Name = "";
        public string Ticker = "";
        public string About = "";

        /// <summary>One unit on the exchange is ten to this power of coins: -4 is a ten-thousandth of a dear coin, 6 a million of a cheap one.</summary>
        public int UnitPower;

        /// <summary>The first price of one unit, in ten-thousandths of a dollar.</summary>
        public long UnitPrice;

        /// <summary>What all coins together are worth at the start.</summary>
        public Money Worth;

        /// <summary>What changes hands on a normal day, as a part of what all are worth.</summary>
        public Fix Traded;

        /// <summary>How far it goes along with the whole crypto market, where 1 is just as far.</summary>
        public Fix Follows;

        /// <summary>How far it moves on its own in a normal year.</summary>
        public Fix Swing;

        /// <summary>What a buyer earns in an average year, over many games.</summary>
        public Fix Return;

        /// <summary>New coins a year, as a part of all there are.</summary>
        public Fix NewCoins;

        /// <summary>The first day the number of new coins halves, and again every four years. The start of the calendar if it never does.</summary>
        public GameDate Halves;

        /// <summary>What locking it up pays a year, and how many days getting it back takes. 0 for coins that pay nothing.</summary>
        public Fix Reward;
        public int DaysToLeave;

        /// <summary>How often in a year its network stops working for some hours.</summary>
        public Fix Breakdowns;
    }

    /// <summary>A name a small coin may get.</summary>
    public sealed class SmallCoinName
    {
        public string Name = "";
        public string Ticker = "";
        public string About = "";
    }

    public sealed class CoinsSettings
    {
        public readonly List<CoinSettings> Coins = new List<CoinSettings>();
        public readonly List<SmallCoinName> SmallNames = new List<SmallCoinName>();

        /// <summary>How many small coins there are at once at most, and how many are made in a year.</summary>
        public int MostSmall;
        public Fix SmallPerYear;
    }
}
