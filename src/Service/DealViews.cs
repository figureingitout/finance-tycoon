using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;

namespace Tycoon.Service
{
    /// <summary>A company that takes bids for its first shares. Prices are in ten-thousandths of a dollar.</summary>
    public sealed class LaunchView
    {
        public int Number;
        public string Name = "";
        public string Ticker = "";
        public Sector Sector;
        public string Business = "";

        /// <summary>True for a business that the player takes public.</summary>
        public bool Mine;
        public long Offered;

        /// <summary>The part of the company that is sold.</summary>
        public Fix Sold;
        public long Low;
        public long High;

        /// <summary>The highest price that can be bid.</summary>
        public long MostPrice;

        /// <summary>The most shares that one bidder can ask for.</summary>
        public long MostShares;
        public GameDate Closes;

        /// <summary>The whole company at the lowest and at the highest price of the range.</summary>
        public Money WorthLow;
        public Money WorthHigh;
        public Money Sales;
        public Money Profit;
        public Money Cash;
        public Money Debt;

        /// <summary>Bids so far, as a multiple of the shares on offer. The bank's guess.</summary>
        public Fix Bids;

        /// <summary>The player's own bid, or 0.</summary>
        public long MyShares;
        public long MyLimit;
        public Money MySetAside;

        /// <summary>True if it needs a yes from the Central Bank before its shares may trade.</summary>
        public bool Waits;
    }

    /// <summary>A company that will name its price later.</summary>
    public sealed class ComingLaunchView
    {
        public string Name = "";
        public string Business = "";
        public Sector Sector;
        public GameDate Date;
        public Money Worth;

        /// <summary>The day from which everyone can order.</summary>
        public GameDate Opens;
    }

    public sealed class LaunchesView
    {
        public bool Exists;
        public bool HasAccount;

        /// <summary>Money at the broker that is not promised to anything.</summary>
        public Money FreeCash;
        public List<LaunchView> Open { get; } = new List<LaunchView>();
        public List<ComingLaunchView> Coming { get; } = new List<ComingLaunchView>();
    }

    /// <summary>One kind of business that can be started.</summary>
    public sealed class StartKindView
    {
        public string Id = "";
        public string Name = "";
        public string About = "";
        public string Site = "";
        public Money SiteCost;
        public Money Papers;

        /// <summary>Money for the first months, while customers are few.</summary>
        public Money Reserve;
        public Money SiteSales;
        public int DaysToOpen;
        public int HoursNeeded;
        public int Staff;

        /// <summary>What the manager costs a year, who is needed from the first day abroad.</summary>
        public Money ManagerPay;

        /// <summary>True if it stands on the map, so that the owner chooses a city for it.</summary>
        public bool HasCity;
        public Money Needed => SiteCost + Papers + Reserve;
    }

    /// <summary>What another country means for a business there.</summary>
    public sealed class FirmNationQuote
    {
        public string Id = "";
        public string Name = "";

        /// <summary>The name inside a sentence, such as "the Netherlands".</summary>
        public string Called = "";

        /// <summary>Its place in the list of states.</summary>
        public int State;

        /// <summary>The tax on profit, and what people earn and customers buy there against home.</summary>
        public Fix Tax, Pay, Size;

        /// <summary>How far the country is from its usual pace. Below zero in a slump.</summary>
        public Fix Gap;
        public int ForSale, Mine;
    }

    public sealed class FirmNationView
    {
        public FirmNationQuote Quote = new FirmNationQuote();
        public NationView? Money;
        public List<FirmQuote> Mine { get; } = new List<FirmQuote>();
        public List<FirmQuote> ForSale { get; } = new List<FirmQuote>();
    }

    public sealed class StartFirmView
    {
        /// <summary>The country these would start in, or null at home.</summary>
        public FirmNationQuote? Nation;

        /// <summary>True if businesses can be opened in other countries too.</summary>
        public bool WorksAbroad;
        public Money Cash;
        public int FreeHours;

        /// <summary>Cheapest first.</summary>
        public List<StartKindView> Kinds { get; } = new List<StartKindView>();
        public List<(string Id, string Name)> Regions { get; } = new List<(string, string)>();

        /// <summary>The cities of each region. Those known for their casinos come first, then the largest.</summary>
        public List<(string Id, string Name, string Region)> Cities { get; } = new List<(string, string, string)>();
    }

    /// <summary>What taking a business public would bring.</summary>
    public sealed class GoPublicView
    {
        public string Name = "";

        /// <summary>What stops it, or empty.</summary>
        public string Problem = "";

        /// <summary>The number of its open launch, or 0.</summary>
        public int Launch;
        public Money Worth;
        public Money Raised;
        public Money Fee;

        /// <summary>Cash beyond a year of sales, which goes back to the owner first.</summary>
        public Money Spare;
        public int Days;
    }

    /// <summary>How a listed company is run, for the player who runs it.</summary>
    public sealed class ControlView
    {
        public CompanyPlan Plan;
        public CompanyPlan NextPlan;
        public CompanyPlan Usual;
        public bool Automatic;

        /// <summary>What advisers suggest for each lever, in order.</summary>
        public List<Fix> Advice { get; } = new List<Fix>();
        public Fix MostDebt;
        public long Staff;
        public GameDate NextQuarter;

        /// <summary>New shares can be sold from this day, at this price.</summary>
        public GameDate MayIssueFrom;
        public long IssuePrice;

        /// <summary>The ways in which shares can be split or merged now, with what one would cost then.</summary>
        public List<(int Parts, bool Merge, long Price)> Splits { get; } = new List<(int Parts, bool Merge, long Price)>();

        /// <summary>Why there are none, or empty.</summary>
        public string WhyNoSplits = "";

        /// <summary>True while the player only runs it as its founder, without more than half of the shares.</summary>
        public bool OnlyAsFounder;
        public int LossQuarters;
    }

    public sealed class OfferView
    {
        public long Price;
        public Fix Wanted;
        public GameDate Closes;
        public Money SetAside;

        /// <summary>The company that offers more, or empty.</summary>
        public string Rival = "";
        public long RivalPrice;

        /// <summary>The business whose money it is, or 0 and empty for the player's own.</summary>
        public int Firm;
        public string Payer = "";
    }

    /// <summary>What an offer for a company would cost and bring.</summary>
    public sealed class OfferPlanView
    {
        /// <summary>The board would tell people to accept about this price.</summary>
        public long BoardPrice;
        public long LowestPrice;
        public Money Cost;
        public Money Fee;
        public Money FreeCash;

        /// <summary>The part of the company that the player would own after it.</summary>
        public Fix Expected;
    }
}
