using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Actors
{
    /// <summary>The private investors and hedge funds of an era.</summary>
    public sealed class InvestorsSettings
    {
        /// <summary>How many private investors there are.</summary>
        public int People;
        public List<InvestorStyle> Kinds { get; } = new List<InvestorStyle>();
        public List<FundStyle> Styles { get; } = new List<FundStyle>();

        /// <summary>The hedge funds there are at the start, the largest first.</summary>
        public List<FundSettings> Funds { get; } = new List<FundSettings>();

        /// <summary>Names for funds that open when another one closes.</summary>
        public List<string> Later { get; } = new List<string>();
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

        /// <summary>They sell once the price is this far above what analysts think. 0 for never.</summary>
        public Fix TooDear;
    }

    /// <summary>How one kind of hedge fund works.</summary>
    public sealed class FundStyle
    {
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>Whether it buys shares that it likes, and sells short what it does not.</summary>
        public bool Buys, Shorts;

        /// <summary>What it looks for: a price below what it thinks a share is worth, a rise over months, talk and news, a weak company.</summary>
        public Fix Cheap, Trend, Talk, Weak;

        /// <summary>How far its own estimate is off, usually.</summary>
        public Fix Error;

        /// <summary>How many bets it has at once, and how much they add up to compared with its money.</summary>
        public int Bets;
        public Fix Borrows;

        /// <summary>Workdays it stays in a bet, at least and at most, unless it loses too much.</summary>
        public int Shortest, Longest;
        public Fix GivesUp;
    }

    public sealed class FundSettings
    {
        public string Name = "";

        /// <summary>The place of its style in the list.</summary>
        public int Style;
        public Money Size;
    }
}
