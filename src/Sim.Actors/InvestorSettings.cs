using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Actors
{
    /// <summary>The private investors and hedge funds of an era.</summary>
    public sealed class InvestorsSettings
    {
        /// <summary>How many private investors there are.</summary>
        public int People;
        public List<InvestorStyle> Kinds { get; } = new List<InvestorStyle>();
        /// <summary>The hedge funds there are at the start, the largest first.</summary>
        public List<FundSettings> Funds { get; } = new List<FundSettings>();

        /// <summary>What it takes to start and to run a hedge fund yourself.</summary>
        public OwnFundSettings Own { get; set; } = new OwnFundSettings();
    }

    /// <summary>The rules for a hedge fund that a player starts.</summary>
    public sealed class OwnFundSettings
    {
        /// <summary>The net worth it takes, the founder's own money that has to go in, and what lawyers cost at the start.</summary>
        public Money LeastWorth, LeastMoney, Setup;

        /// <summary>What clients pay: a part of their money every year, and a part of what they gain.</summary>
        public Fix Fee, Cut;

        /// <summary>What office and staff cost: an amount every month, and a part of the fund every year.</summary>
        public Money Staff;
        public Fix StaffPart;

        /// <summary>The money that would come in from people who only know the founder's name.</summary>
        public Money FirstClients;

        /// <summary>The most that comes and goes in one month, as a part of the fund.</summary>
        public Fix MostComes, MostGoes;
    }

    /// <summary>How one kind of private investor picks, holds and gives up shares.</summary>
    public sealed class InvestorStyle
    {
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>Of a thousand people, how many are like this.</summary>
        public int Share;

        /// <summary>What such a person starts with, from the least to the most.</summary>
        public Money Least, Most;

        /// <summary>What they put in every month, as a part of what they started with.</summary>
        public Fix Saves;

        /// <summary>Hours of trading between two looks at the market.</summary>
        public int Soonest, Latest;

        /// <summary>How many shares they compare before they pick one.</summary>
        public int Compares;

        /// <summary>What draws them: a rise over months, a rise today, talk, a price below what analysts think, a dividend.</summary>
        public Fix Trend, Today, Talk, Cheap, Pays;

        /// <summary>How much of the choice is a whim.</summary>
        public Fix Whim;

        /// <summary>The part of their cash that goes into one purchase.</summary>
        public Fix Part;

        /// <summary>They sell after a loss or a gain this large. 0 for never.</summary>
        public Fix GivesUp, TakesGain;

        /// <summary>The part of what they have that goes every year to paid tips, courses, dear apps and side bets that never pay off.</summary>
        public Fix Wastes;

        /// <summary>They sell once the price is this far above what analysts think. 0 for never.</summary>
        public Fix TooDear;

        /// <summary>How such people buy homes and buildings, or null if they never do.</summary>
        public LotStyle? Lots;
    }

    /// <summary>What somebody who buys a home or a building looks for.</summary>
    public enum LotLook
    {
        /// <summary>A house to live in, where they are.</summary>
        Home,

        /// <summary>A city where prices rise.</summary>
        Hot,

        /// <summary>A city where prices are low.</summary>
        Cheap,

        /// <summary>A lot of rent for the price.</summary>
        Rent,
    }

    /// <summary>How one kind of private investor buys, holds and sells homes and buildings.</summary>
    public sealed class LotStyle
    {
        public LotLook Looks;

        /// <summary>The part of them who own any, and how many one of them owns at most.</summary>
        public Fix Owns;
        public int Most;

        /// <summary>What the poorest and the richest of them can pay for one, in the money of the first year.</summary>
        public Money Least, Dearest;

        /// <summary>They like to sell after a gain this large, or once prices around it fell this much in a year. 0 for never.</summary>
        public Fix TakesGain, Fears;

        /// <summary>Years they keep one if nothing else happens.</summary>
        public int Years;
    }

    /// <summary>One hedge fund, and how it works. What is zero or empty does not matter to it.</summary>
    public sealed class FundSettings
    {
        public string Name = "";
        public string Founder = "";

        /// <summary>What it is known for, in a few words and in a sentence.</summary>
        public string Kind = "", About = "";

        /// <summary>What clients had in it when the era began.</summary>
        public Money Size;

        /// <summary>Whether it buys shares that it likes, and sells short what it does not.</summary>
        public bool Buys, Shorts;

        /// <summary>What it looks for: a price below what it thinks a share is worth, talk and news, dividends.</summary>
        public Fix Cheap, Talk, Pays;

        /// <summary>A rise over months. Below zero for a fund that goes the other way.</summary>
        public Fix Trend;

        /// <summary>A company in trouble, which it sells short, or buys if this is below zero.</summary>
        public Fix Weak;

        /// <summary>What the largest funds own.</summary>
        public Fix Copies;

        /// <summary>Businesses that follow the economy, when it expects lower interest rates.</summary>
        public Fix Economy;

        /// <summary>It keeps its money until the whole market has fallen.</summary>
        public bool Waits;

        /// <summary>It only looks at these kinds of business and these companies.</summary>
        public List<Sector> Sectors { get; } = new List<Sector>();
        public List<string> Companies { get; } = new List<string>();

        /// <summary>It only looks at companies worth at least and at most this much, in the money of the first year. 0 for no limit.</summary>
        public Money Smallest, Largest;

        /// <summary>It only looks at shares below this price, in ten-thousandths of a dollar. 0 for no limit.</summary>
        public long DearestPrice;

        /// <summary>It only looks at shares that people go crazy about.</summary>
        public bool Wild;

        /// <summary>How far its own estimate is off, usually.</summary>
        public Fix Error;

        /// <summary>How many large buildings it likes to own.</summary>
        public int Buildings;

        /// <summary>How many bets it has at once, and how much they add up to compared with its money.</summary>
        public int Bets;
        public Fix Borrows;

        /// <summary>The largest part of a company that it takes.</summary>
        public Fix Most;

        /// <summary>It thinks about its bets once in this many days.</summary>
        public int Every;

        /// <summary>Days it stays in a bet, at least and at most, unless it loses too much.</summary>
        public int Shortest, Longest;
        public Fix GivesUp;
    }
}
