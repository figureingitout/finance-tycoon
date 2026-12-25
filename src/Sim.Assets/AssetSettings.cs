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

    public sealed class AssetsSettings
    {
        /// <summary>What the public pays yearly swings of gold are, before anything else moves it.</summary>
        public Fix GoldSwing;
        public List<FundSettings> Funds { get; } = new List<FundSettings>();
        public List<BondSettings> Bonds { get; } = new List<BondSettings>();
    }
}
