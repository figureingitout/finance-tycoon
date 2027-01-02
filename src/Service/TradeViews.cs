using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Service
{
    /// <summary>One good in one other country, compared with home for a load of an ordinary size.</summary>
    public sealed class TradePrice
    {
        public string Good = "";
        public string Name = "";
        public string Unit = "";
        public string CountryId = "";
        public string Country = "";

        /// <summary>The country's place in the list of states.</summary>
        public int State;

        /// <summary>1 if the country makes more than it needs, -1 if it must buy, 0 for the rest.</summary>
        public int Makes;

        /// <summary>What a unit costs there, and on average at home.</summary>
        public Money Price;
        public Money Home;

        /// <summary>What a unit from there costs here with customs and the trip, and what one from here brings there after them.</summary>
        public Money Landed;
        public Money Brings;

        /// <summary>What is left of each dollar after all costs, dealers included, for the best trip each way. Below zero for a loss.</summary>
        public Fix GainIn;
        public Fix GainOut;
    }

    /// <summary>One of the best trips today.</summary>
    public sealed class TradeDeal
    {
        public TradePrice Price = new TradePrice();
        public bool IsExport;
        public string RegionId = "";
        public string Region = "";
        public string Way = "";
        public int Days;

        /// <summary>What an ordinary load costs with everything, and what would be left at the prices of today.</summary>
        public Money Cost;
        public Money Left;
    }

    /// <summary>Goods between the player's country and the others.</summary>
    public sealed class TradeView
    {
        /// <summary>False in runs without it.</summary>
        public bool Exists;
        public GameDate Today;

        /// <summary>Best first: those that pay, and the closest ones when there are only a few.</summary>
        public List<TradeDeal> Deals { get; } = new List<TradeDeal>();
        public List<LoadView> Loads { get; } = new List<LoadView>();
    }

    /// <summary>What one other country sells to others and what it must buy, with today's prices.</summary>
    public sealed class NationTradeView
    {
        public List<TradePrice> Makes { get; } = new List<TradePrice>();
        public List<TradePrice> Needs { get; } = new List<TradePrice>();

        /// <summary>What it charges on goods that come in.</summary>
        public Fix Customs;
    }

    /// <summary>One good in all other countries.</summary>
    public sealed class GoodAbroadView
    {
        public GoodQuote Quote = new GoodQuote();

        /// <summary>What the player's country charges when it comes in.</summary>
        public Fix Duty;
        public List<TradePrice> Countries { get; } = new List<TradePrice>();
    }

    /// <summary>One way to bring goods home.</summary>
    public sealed class ImportTrip
    {
        public string Id = "";
        public string Way = "";
        public string By = "";
        public int Days;
        public int Late;
        public GameDate Arrives;
        public Money Cost;
    }

    /// <summary>Buying goods in another country to bring them home.</summary>
    public sealed class ImportView
    {
        public GoodQuote Good = new GoodQuote();
        public string Units = "";
        public string CountryId = "";
        public string Country = "";
        public int Makes;
        public GameDate Today;
        public Money Price;

        /// <summary>The price of a unit in each region at home, and the one that is chosen.</summary>
        public List<RegionPrice> Regions { get; } = new List<RegionPrice>();
        public string RegionId = "";
        public string Region = "";
        public List<ImportTrip> Trips { get; } = new List<ImportTrip>();
        public ImportTrip Trip = new ImportTrip();
        public Money Cash;
        public long MostToBuy;
        public string MostToBuyWords = "";
        public string AmountWords = "";

        // For the amount, when that much can be bought
        public Money Goods;
        public Fix Duty;
        public Money Customs;
        public Money Cost;

        /// <summary>What it would sell for at home today, after the dealer's fee.</summary>
        public Money Worth;
        public Money RentPerMonth;
    }
}
