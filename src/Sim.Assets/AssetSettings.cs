using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Assets
{
    public enum FundKind
    {
        Shares = 1,
        GovernmentBonds = 2,
        CompanyBonds = 3,
        Gold = 4,

        /// <summary>A fund that a person made and took public. What is inside is up to them.</summary>
        Own = 5,
    }

    /// <summary>A fund as it stands when the market opens.</summary>
    public sealed class FundSettings
    {
        public string Id = "";
        public string Name = "";
        public string Ticker = "";
        public string About = "";
        public FundKind Kind;

        /// <summary>1 for an ordinary fund, 2 or 3 for one that multiplies each day's move, -1 for one that moves the other way.</summary>
        public int Multiple = 1;

        /// <summary>Taken out of the value a little each day, as a share per year.</summary>
        public Fix Fee;

        /// <summary>In ten-thousandths of a dollar.</summary>
        public long Price;
        public long Units;

        /// <summary>For share funds: only companies in these sectors, or all if empty.</summary>
        public List<Sector> Sectors { get; } = new List<Sector>();

        /// <summary>For share funds: only this many of the largest, or all if zero.</summary>
        public int Largest;

        /// <summary>The most that one company may be of the fund.</summary>
        public Fix MostInOne = Fix.One;

        /// <summary>True if the news reports which companies come and go.</summary>
        public bool NewsWorthy;

        /// <summary>For bond funds: how many percent the value falls when yields rise by one percent.</summary>
        public Fix Reach;
    }

    /// <summary>One place on the exchange for a bond. When a bond is paid back, the next one takes its place.</summary>
    public sealed class BondSettings
    {
        public string Id = "";
        public string Name = "";
        public string Ticker = "";

        /// <summary>The company that owes the money, or empty for the government.</summary>
        public string Issuer = "";
        public int Years;

        /// <summary>How long ago the first one was sold.</summary>
        public int MonthsOld;

        /// <summary>How much is borrowed, in the money of the era's first year.</summary>
        public Money Amount;
    }

    /// <summary>What it takes to run an asset manager, and how its funds find buyers. Amounts are in the money of the era's first year.</summary>
    public sealed class MakerRules
    {
        /// <summary>What lawyers and licenses cost at the start, and what it costs to take one fund public.</summary>
        public Money Setup, Launch;

        /// <summary>The least of the maker's own money that each new fund begins with.</summary>
        public Money LeastSeed;

        /// <summary>What office and staff cost: an amount every month, an amount every month for each fund, and a part of all money every year.</summary>
        public Money Staff, StaffEach;
        public Fix StaffPart;

        /// <summary>The highest yearly fee, and the one that buyers find neither dear nor cheap.</summary>
        public Fix MostFee, UsualFee;

        /// <summary>The money that is ready to look at a new fund from somebody with a perfect name.</summary>
        public Money FirstBuyers;

        /// <summary>The most that comes and goes in one month, as a part of other people's money in a fund.</summary>
        public Fix MostComes, MostGoes;

        /// <summary>The most of any company that all these funds together may own.</summary>
        public Fix MostOfCompany;

        /// <summary>How many funds one person can run, and how many can ever be made in one game.</summary>
        public int MostFunds, MostEver;

        /// <summary>Whoever buys the business pays this many years of what it earns.</summary>
        public Fix YearsPaid;
    }

    public sealed class AssetsSettings
    {
        /// <summary>What the public pays yearly swings of gold are, before anything else moves it.</summary>
        public Fix GoldSwing;
        public List<FundSettings> Funds { get; } = new List<FundSettings>();
        public List<BondSettings> Bonds { get; } = new List<BondSettings>();

        /// <summary>The rules for people who make funds of their own, or null where nobody can.</summary>
        public MakerRules? Makers { get; set; }
    }
}
