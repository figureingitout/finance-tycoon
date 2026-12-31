using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>What makes a rival speak up.</summary>
    public enum RivalCause
    {
        Hello = 0,
        PassedYou = 1,
        YouPassed = 2,

        /// <summary>The rival paid more at an auction where the player bid too.</summary>
        WonAuction = 3,
        LostAuction = 4,

        /// <summary>The rival bought a building whose owner had named the player a price.</summary>
        BoughtIt = 5,
        YouBoughtTheirs = 6,
        GoodMonth = 7,
        BadMonth = 8,
        Milestone = 9,

        /// <summary>The player bought one of the tallest kinds of building.</summary>
        Tower = 10,
        WentPublic = 11,
        AheadThisYear = 12,
        BehindThisYear = 13,
        Farewell = 14,

        /// <summary>Share prices moved a lot in one month.</summary>
        MarketRose = 15,
        MarketFell = 16,

        /// <summary>Nothing happened, they just feel like talking.</summary>
        Chat = 17,

        /// <summary>What they say back to a kind word, and to a tease.</summary>
        Thanks = 18,
        Stung = 19,
    }

    /// <summary>The way a rival is, with everything they can say.</summary>
    public sealed class RivalStyle
    {
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>How hard a good or bad word lands.</summary>
        public Fix Temper;

        /// <summary>True for someone who keeps away for a while after a loss.</summary>
        public bool Sulks;

        /// <summary>How likely this rival is to bid where the player bids, while they feel nothing special about the player.</summary>
        public Fix Tries;

        /// <summary>One list for each <see cref="RivalCause"/>, in that order.</summary>
        public List<List<string>> Lines { get; } = new List<List<string>>();
    }

    /// <summary>What a rival earns their money with.</summary>
    public sealed class RivalField
    {
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>What they gain in an ordinary month, and how far one month can lie from that.</summary>
        public Fix Growth;
        public Fix Swing;

        /// <summary>How much of the stock market's moves they feel.</summary>
        public Fix FollowsMarket;
        public int MostBuildings;
    }

    /// <summary>The people who race the player, from an era pack.</summary>
    public sealed class RivalsSettings
    {
        /// <summary>What a rival who is not on the rich list puts aside each month at the start of the era.</summary>
        public Money SavesAMonth;
        public List<RivalField> Fields { get; } = new List<RivalField>();
        public List<RivalStyle> Styles { get; } = new List<RivalStyle>();
    }
}
