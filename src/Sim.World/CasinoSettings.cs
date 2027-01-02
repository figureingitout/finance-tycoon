using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>A casino that belongs to somebody else, where players can bet.</summary>
    public sealed class CasinoPlace
    {
        public string Id = "";
        public string Name = "";
        public string Kind = "";
        public string About = "";

        /// <summary>The smallest and the largest bet when the game begins.</summary>
        public Money Lowest, Highest;

        /// <summary>Guests can bet all that is in their bank account. There is no largest bet then.</summary>
        public bool NoLimit;

        /// <summary>What a guest must own to be let in, when the game begins.</summary>
        public Money Worth;

        /// <summary>The city in which it stands, by its place in the list, or -1.</summary>
        public int City = -1;
    }

    /// <summary>One picture on the reels of a slot machine.</summary>
    public sealed class SlotSymbol
    {
        public string Id = "";
        public string Name = "";

        /// <summary>How many places it has on each reel.</summary>
        public int Stops;

        /// <summary>What three of them pay for each dollar, and what exactly two pay.</summary>
        public int Pays, Pair;
    }

    /// <summary>The casinos of an era. People can go as often as they like.</summary>
    public sealed class CasinoSettings
    {
        /// <summary>Guests must be this old.</summary>
        public int Youngest;
        public List<CasinoPlace> Places { get; } = new List<CasinoPlace>();

        /// <summary>The largest bet on a slot machine, as a part of the largest bet at the tables.</summary>
        public Fix SlotPart;
        public List<SlotSymbol> Symbols { get; } = new List<SlotSymbol>();

        /// <summary>People who sit at the poker tables. Without them there is no poker.</summary>
        public List<PokerRegular> Regulars { get; } = new List<PokerRegular>();
        public CasinoPlace? Find(string id) => Places.Find(place => place.Id == id);

        /// <summary>The places on one reel.</summary>
        public int Stops
        {
            get
            {
                int all = 0;
                foreach (SlotSymbol symbol in Symbols) all += symbol.Stops;
                return all;
            }
        }

        /// <summary>What a slot machine gives back of each dollar over a very long time.</summary>
        public Fix SlotReturn
        {
            get
            {
                long paid = 0, stops = Stops;
                foreach (SlotSymbol symbol in Symbols)
                {
                    long own = symbol.Stops;
                    paid += own * own * own * symbol.Pays + 3 * own * own * (stops - own) * symbol.Pair;
                }
                return Fix.Ratio(paid, stops * stops * stops);
            }
        }
    }
}
