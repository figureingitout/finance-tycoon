using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Service
{
    /// <summary>A route between two regions.</summary>
    public sealed class RouteView
    {
        public string Id = "";

        /// <summary>The way, such as "Rail", and what carries it, such as "train".</summary>
        public string Way = "";
        public string By = "";
        public string From = "";
        public string To = "";
        public GameDate Today;

        /// <summary>The day of the last price.</summary>
        public GameDate PricedOn;

        /// <summary>How many days a load needs that leaves today, and without trouble.</summary>
        public int Days;
        public int NormalDays;

        /// <summary>The price of freight against normal, before general inflation.</summary>
        public Fix Rate;

        /// <summary>The share of its room that is used lately.</summary>
        public Fix Busy;
        public Fix NormalBusy;

        /// <summary>The share of its room that is blocked, or zero.</summary>
        public Fix Blocked;
        public GameDate BlockedUntil;
        public string Trouble = "";

        /// <summary>The listed company that carries most loads, or empty in runs without a stock market.</summary>
        public string Carrier = "";
        public string CarrierName = "";

        // Only on the route's own page

        /// <summary>The price in percent of normal at the end of each of the last weeks and today, oldest first.</summary>
        public List<double> Weeks { get; } = new List<double>();

        /// <summary>Loads of traders and people on it now, and their weight in tons.</summary>
        public int Loads;
        public long Tons;

        /// <summary>What they are, as shares of the weight, most first.</summary>
        public List<GoodLink> Goods { get; } = new List<GoodLink>();
    }

    /// <summary>A load that belongs to the player or one of their businesses.</summary>
    public sealed class LoadView
    {
        public int Number;
        public string Good = "";
        public string Name = "";

        /// <summary>Such as "40 tons".</summary>
        public string Amount = "";
        public string Route = "";
        public string Way = "";
        public string From = "";
        public string To = "";
        public GameDate Left;
        public GameDate Arrives;
        public int Late;

        /// <summary>From 0 to 1.</summary>
        public Fix Progress;

        /// <summary>What the goods and the trip have cost.</summary>
        public Money Cost;

        /// <summary>The business it is for, or zero and empty when the player keeps it.</summary>
        public int Firm;
        public string FirmName = "";

        /// <summary>The player's own business that carries it, or empty.</summary>
        public string CarriedBy = "";

        /// <summary>For a load between countries: the other country, its place in the list of states, and what carries it. Empty for one at home.</summary>
        public string Country = "";
        public int State = -1;
        public string By = "";

        /// <summary>True when it goes to the other country and is sold there.</summary>
        public bool IsExport;

        /// <summary>Its way on the map of the world from where it left to where it goes, as x, y, x, y and so on.</summary>
        public IReadOnlyList<int> Lane = new int[0];
    }

    /// <summary>Something the player has in store.</summary>
    public sealed class KeptView
    {
        public string Good = "";
        public string Name = "";
        public string RegionId = "";
        public string Region = "";
        public string Amount = "";
        public Money Cost;
        public Money Worth;
    }

    /// <summary>Rented storage in one region.</summary>
    public sealed class StorageView
    {
        public string Region = "";

        /// <summary>What a ton costs for a month.</summary>
        public Money Price;

        /// <summary>The price against normal, before general inflation.</summary>
        public Fix Rate;

        /// <summary>The player's own tons there, and rent since the first of the month.</summary>
        public long Tons;
        public Money Rent;
    }

    public sealed class FreightView
    {
        /// <summary>False in runs without goods.</summary>
        public bool Exists;
        public GameDate Today;

        /// <summary>What the player's goods in store and on the way would bring today, and what they have cost.</summary>
        public Money Worth;
        public Money Cost;
        public List<KeptView> Kept { get; } = new List<KeptView>();

        /// <summary>False in runs without other countries.</summary>
        public bool HasTrade;

        /// <summary>Soonest first.</summary>
        public List<LoadView> Loads { get; } = new List<LoadView>();
        public List<RouteView> Routes { get; } = new List<RouteView>();
        public List<StorageView> Storage { get; } = new List<StorageView>();
        public string Keeper = "";
        public string KeeperName = "";
    }

    /// <summary>One way to send goods that the player keeps.</summary>
    public sealed class SendOffer
    {
        public string ToId = "";
        public string To = "";
        public string WayId = "";
        public string Way = "";
        public string By = "";
        public int Days;
        public GameDate Arrives;

        /// <summary>True while trouble makes it slower.</summary>
        public bool IsBlocked;
        public Money Cost;

        /// <summary>What it would sell for there today, after the dealer's fee.</summary>
        public Money WorthThere;

        /// <summary>False when it is more than the route can still take today.</summary>
        public bool Fits;

        /// <summary>True for another country. The goods are sold there on arrival.</summary>
        public bool IsAbroad;
    }

    /// <summary>One good in one region for someone who keeps goods: what buying, selling and sending an amount would cost.</summary>
    public sealed class KeepView
    {
        public GoodQuote Good = new GoodQuote();
        /// <summary>Such as "tons".</summary>
        public string Units = "";
        public string RegionId = "";
        public string Region = "";
        public GameDate Today;
        public Money Price;
        public Money Cash;
        public List<RegionPrice> Regions { get; } = new List<RegionPrice>();

        /// <summary>Tons in one unit.</summary>
        public Fix Weight;

        /// <summary>The share that goes bad in a year.</summary>
        public Fix Spoils;

        /// <summary>The amount asked about, in thousandths of a unit and in words.</summary>
        public long Amount;
        public string AmountWords = "";

        // Buying
        public long MostToBuy;
        public string MostToBuyWords = "";

        /// <summary>With the dealer's fee. Zero when it is more than can be bought today.</summary>
        public Money Cost;
        public Money RentPerMonth;

        // What the player has there
        public long Kept;
        public string KeptWords = "";
        public Money KeptCost;
        public Money KeptWorth;
        public Money KeptRent;

        // Selling and sending, when the player has that much
        public long MostToSell;
        public string MostToSellWords = "";
        public Money Sale;
        public Money SaleGain;
        public List<SendOffer> Sends { get; } = new List<SendOffer>();

        /// <summary>The best way to sell it in each other country, best first.</summary>
        public List<SendOffer> SendsAbroad { get; } = new List<SendOffer>();
    }

    /// <summary>One way to get a material from another region.</summary>
    public sealed class OrderOffer
    {
        public string FromId = "";
        public string From = "";
        public string WayId = "";
        public string Way = "";
        public string By = "";
        public int Days;
        public GameDate Arrives;
        public bool IsBlocked;
        public Money Trip;

        /// <summary>The goods and the trip, together and for each unit.</summary>
        public Money Cost;
        public Money UnitCost;
        public bool Fits;

        /// <summary>True for another country, and what customs here take of the cost.</summary>
        public bool IsAbroad;
        public Money Customs;
    }

    /// <summary>What some days of a material cost from every other region.</summary>
    public sealed class FirmOrderView
    {
        public string FirmName = "";
        public string Region = "";
        public Money Cash;
        public string Good = "";
        public string Name = "";
        public string Unit = "";
        public int Days;
        public string Amount = "";

        /// <summary>What the same amount costs where the business is.</summary>
        public Money CostHere;
        public Money UnitCostHere;

        /// <summary>Cheapest first.</summary>
        public List<OrderOffer> Offers { get; } = new List<OrderOffer>();
    }
}
