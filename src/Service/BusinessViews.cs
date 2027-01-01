using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;

namespace Tycoon.Service
{
    /// <summary>One line in the list of goods.</summary>
    public sealed class GoodQuote
    {
        public string Id = "";
        public string Name = "";
        public string Group = "";

        /// <summary>What one of it is, such as "ton".</summary>
        public string Unit = "";

        /// <summary>The average of the country's regions.</summary>
        public Money Price;
        public Fix MonthChange;

        /// <summary>True while makers in some region have to cut output.</summary>
        public bool InTrouble;

        /// <summary>True if one of the player's businesses buys or makes it.</summary>
        public bool Mine;

        /// <summary>False for what only goes through wires and pipes, or does not last.</summary>
        public bool CanKeep;
    }

    public sealed class GoodsView
    {
        /// <summary>False in runs without goods markets.</summary>
        public bool Exists;

        /// <summary>In the order of the groups.</summary>
        public List<GoodQuote> Goods { get; } = new List<GoodQuote>();
    }

    /// <summary>A good in one region.</summary>
    public sealed class RegionPrice
    {
        public string Id = "";
        public string Region = "";
        public Money Price;

        /// <summary>The share of the country's output made here lately.</summary>
        public Fix Made;

        /// <summary>The share of normal output that is missing, or zero.</summary>
        public Fix Trouble;
        public GameDate TroubleUntil;
    }

    /// <summary>A good, company or business that has to do with a good.</summary>
    public readonly struct GoodLink
    {
        public readonly string Id;
        public readonly string Name;

        /// <summary>The share of costs, sales or output. What it is a share of depends on the list.</summary>
        public readonly Fix Share;

        public GoodLink(string id, string name, Fix share = default)
        {
            Id = id;
            Name = name;
            Share = share;
        }
    }

    /// <summary>Everything about one good.</summary>
    public sealed class GoodView
    {
        public GoodQuote Quote = new GoodQuote();
        public GameDate Today;

        /// <summary>The day of the last price.</summary>
        public GameDate PricedOn;
        public Fix YearChange;
        public Money ImportPrice;

        /// <summary>How many days sellers could deliver with nothing new made.</summary>
        public Fix DaysInStore;
        public int NormalDaysInStore;
        public List<RegionPrice> Regions { get; } = new List<RegionPrice>();

        /// <summary>What it is made from, as shares of its price.</summary>
        public List<GoodLink> MadeFrom { get; } = new List<GoodLink>();

        /// <summary>The goods that need it, as shares of their price, most first.</summary>
        public List<GoodLink> UsedIn { get; } = new List<GoodLink>();

        /// <summary>Listed companies that sell it, as shares of their sales, most first.</summary>
        public List<GoodLink> Makers { get; } = new List<GoodLink>();

        /// <summary>Listed companies that need it, as shares of their materials, most first.</summary>
        public List<GoodLink> Buyers { get; } = new List<GoodLink>();

        /// <summary>Prices in dollars, oldest first: one for each of the last days, and one for each of the last weeks.</summary>
        public List<double> Days { get; } = new List<double>();
        public List<double> Weeks { get; } = new List<double>();
    }

    /// <summary>One line in a list of private businesses.</summary>
    public sealed class FirmQuote
    {
        public int Number;
        public string Name = "";
        public string Kind = "";
        public string Region = "";

        /// <summary>As it reads in a sentence: "in the South" or "in Japan".</summary>
        public string Where = "";

        /// <summary>The country it works in, by its three letters, or empty at home.</summary>
        public string CountryId = "";
        public bool IsAbroad => CountryId.Length > 0;

        /// <summary>What one place of work is called, such as "shop".</summary>
        public string Site = "";
        public int Sites;
        public bool Mine;

        /// <summary>The asking price, or zero when it is not for sale.</summary>
        public Money Asking;

        /// <summary>Over the last four quarters.</summary>
        public Money Sales;
        public Money Profit;

        /// <summary>What a careful buyer would pay.</summary>
        public Money Worth;

        /// <summary>The newest quarter's profit.</summary>
        public Money LastProfit;
        public Money Bills;
        public bool IsStopped;

        /// <summary>True while its manager waits for an answer.</summary>
        public bool Asks;

        // For the player's own
        public Money Cash;

        /// <summary>Who gets what it pays out, if that is not the player: the number of another business, or of a trust, and its name.</summary>
        public int Parent, Trust;
        public string Holder = "";

        /// <summary>Why it cannot buy shares or a business now, or empty.</summary>
        public string WhyNoShares = "", WhyNoFirms = "";
    }

    /// <summary>Another holder that a business could get.</summary>
    public sealed class HolderChoice
    {
        /// <summary>For the command: a business above zero, a trust below.</summary>
        public int Number;
        public string Name = "";

        /// <summary>Why not now, or empty.</summary>
        public string Problem = "";

        /// <summary>Only for a trust.</summary>
        public Money GiftTax;
    }

    public sealed class FirmsView
    {
        /// <summary>False in runs without private businesses.</summary>
        public bool Exists;

        /// <summary>True if they can be in other countries too.</summary>
        public bool WorksAbroad;

        /// <summary>Everything the player owns, together.</summary>
        public Money Worth;
        public List<FirmQuote> Mine { get; } = new List<FirmQuote>();

        /// <summary>Cheapest first.</summary>
        public List<FirmQuote> ForSale { get; } = new List<FirmQuote>();
    }

    /// <summary>One material that a business uses.</summary>
    public sealed class MaterialView
    {
        public string Good = "";
        public string Name = "";
        public string Unit = "";

        /// <summary>Today's price where the business is.</summary>
        public Money Price;
        public Fix MonthChange;

        /// <summary>The share of normal sales that goes into it.</summary>
        public Fix Share;
        public Money InStore;

        /// <summary>How long the store lasts at the usual pace, and how many days' worth are on the way.</summary>
        public int Days;
        public int DaysComing;

        /// <summary>True if it can be ordered from another region.</summary>
        public bool CanOrder;

        /// <summary>What one more month would cost today.</summary>
        public Money MonthCost;
        public bool HasContract;
        public Money ContractPrice;
        public GameDate ContractUntil;

        /// <summary>The fixed prices suppliers offer for 6, 12 and 24 months.</summary>
        public List<(int Months, Money Price)> Offers { get; } = new List<(int Months, Money Price)>();
    }

    /// <summary>Everything about one private business.</summary>
    public sealed class FirmView
    {
        /// <summary>For a casino: how high guests may bet, what the tables win in a usual year, and their luck this quarter and in the last four.</summary>
        public bool IsCasino;
        public TableLimits Limits;
        public Money TablesWin, Luck, PastLuck;

        /// <summary>For a casino: its buildings on the map.</summary>
        public List<LotQuote> Grounds { get; } = new List<LotQuote>();

        /// <summary>The most the owner can take out now, so that its debts stay covered.</summary>
        public Money MostOut;

        /// <summary>True if it puts up buildings for clients.</summary>
        public bool Builds;
        public FirmQuote Quote = new FirmQuote();
        public string About = "";
        public string Product = "";

        /// <summary>The good it makes, or empty.</summary>
        public string Good = "";
        public GameDate Today;
        public GameDate OwnedSince;

        // How it stands. 1 is usual for each.
        public Fix Quality;
        public Fix Reputation;
        public Fix Morale;
        public GameDate StoppedUntil;

        // Decisions
        public FirmPlan Plan;
        public FirmPlan NextPlan;
        public PlanControl Control;

        /// <summary>A suggestion that waits for an answer.</summary>
        public bool HasIdea, IdeaSite;
        public FirmPlan Idea;

        // Who runs it
        public string Manager = "";

        /// <summary>From 0 to 1, with a busy owner's lack of time counted.</summary>
        public Fix Skill;
        public int OwnerHours;
        public int HoursNeeded;
        public int FreeHours;
        public Money ManagerPay;
        public List<ManagerOffer> Managers { get; } = new List<ManagerOffer>();

        // Places of work
        public int Staff;
        public Money SiteCost;
        public int DaysToOpen;

        /// <summary>For a business abroad: the tax there on its profit, what people earn against home, and its money.</summary>
        public Fix TaxAbroad, PayAbroad;
        public NationView? Abroad;
        public List<GameDate> Opening { get; } = new List<GameDate>();

        // Money
        public Money Cash;
        public Money DailyCosts;
        public Money Debt;
        public Fix DebtRate;
        public Money Payment;
        public bool Guaranteed;
        public bool CanGuarantee;
        public FirmLoanOffer Loan;
        public FirmLoanOffer GuaranteedLoan;

        /// <summary>What it owes the Central Bank and pays back each month.</summary>
        public Money Emergency;
        public Fix EmergencyRate;
        public Money EmergencyPayment;

        /// <summary>The day it closes if its bills are still unpaid.</summary>
        public GameDate ClosesOn;

        /// <summary>What the player can take out without paying tax.</summary>
        public Money FreeOfTax;
        public Money Basis;
        public bool PassesThrough;
        public bool PassesNextYear;

        // Buying and selling
        public Money QuickPrice;
        public Money Fee;
        public GameDate TalksFrom;

        public List<MaterialView> Materials { get; } = new List<MaterialView>();

        /// <summary>Loads on their way to it, soonest first.</summary>
        public List<LoadView> Loads { get; } = new List<LoadView>();

        /// <summary>Paid for, but not here yet.</summary>
        public Money OnTheWay;

        /// <summary>What rented room for large stores costs a month.</summary>
        public Money ExtraRoom;

        // For businesses that carry or keep goods for others

        /// <summary>What it earns from, such as "Road freight", or empty for every other business.</summary>
        public string Carries = "";

        /// <summary>The going price where it is and how much there is to carry, against a usual day.</summary>
        public Fix CarryRate;
        public Fix CarryTraffic;

        // What it owns, and who owns it

        /// <summary>Its shares, funds and bonds at today's prices.</summary>
        public Money Shares;

        /// <summary>True if it or a business below it holds shares. They must be sold before it can change hands.</summary>
        public bool GroupHasShares;
        public List<FirmQuote> Owned { get; } = new List<FirmQuote>();
        public List<HolderChoice> Holders { get; } = new List<HolderChoice>();

        /// <summary>Whoever would hold it one step up, as the middle of a sentence, and why that is not possible now. Both empty if it is the player's own.</summary>
        public string Above = "", WhyNotUp = "";

        /// <summary>What the holder paid for it and put in, which is what a gain is counted from.</summary>
        public Money GainInside;

        /// <summary>The quarter so far, and finished ones with the newest first.</summary>
        public FirmReport Current = new FirmReport();
        public List<FirmReport> Reports { get; } = new List<FirmReport>();
    }
}
