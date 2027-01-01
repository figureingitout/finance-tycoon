using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Property
{
    /// <summary>What sets another country apart from the player's own. In the list of states it is one state.</summary>
    public sealed class Nation
    {
        /// <summary>Its place in the list of nations and in the list of states.</summary>
        public int Index;
        public int State;

        /// <summary>The country or group of countries whose money is used here, by its name in the contracts.</summary>
        public string Money = "";

        /// <summary>The part of the world: "americas", "europe" or "asia".</summary>
        public string Part = "";
        public string About = "";

        /// <summary>What buyers want above the return in a calm country, because more can go wrong here.</summary>
        public Fix ExtraYield;

        /// <summary>How much more the country makes each year at the start, without inflation. Over decades it comes down to the usual pace.</summary>
        public Fix RealGrowth;

        /// <summary>What the country takes of the profit from rent, and of the gain from a sale.</summary>
        public Fix RentTax, GainTax;

        /// <summary>What the country takes of a business's profit.</summary>
        public Fix BusinessTax;

        /// <summary>Taxes, lawyers and the land office, as a part of the price. The buyer pays them.</summary>
        public Fix BuyingFee;

        /// <summary>What work and materials cost compared with the player's country on the first day.</summary>
        public Fix Costs = Fix.One;

        /// <summary>True where people write the street first and then the number.</summary>
        public bool NumberAfter;
        public List<string> Streets { get; } = new List<string>();
        public List<string> Owners { get; } = new List<string>();
        public List<string> FirstNames { get; } = new List<string>();

        /// <summary>Its outline on the map of the world.</summary>
        public List<List<int>> WorldLand { get; } = new List<List<int>>();
    }

    /// <summary>The map of the world, 12,000 wide and 6,000 high.</summary>
    public sealed class WorldMap
    {
        public const int Wide = 12_000, High = 6_000;

        /// <summary>The outline of the player's own country, and all land where nothing can be bought yet.</summary>
        public List<List<int>> HomeLand { get; } = new List<List<int>>();
        public List<List<int>> PlainLand { get; } = new List<List<int>>();
    }

    /// <summary>What another country's economy does today, for the prices of its buildings.</summary>
    public readonly struct Outlook
    {
        /// <summary>What its money costs in dollars, against the first day.</summary>
        public readonly Fix Rate;

        /// <summary>Its prices in its own money, against the first day.</summary>
        public readonly Fix Prices;

        /// <summary>What it makes above or below normal, as a part.</summary>
        public readonly Fix Gap;
        public readonly Fix Inflation;

        /// <summary>What its Central Bank charges, and what it charges in normal times.</summary>
        public readonly Fix BaseRate, UsualRate;

        /// <summary>The usual rate after inflation.</summary>
        public readonly Fix RealRate;

        public Outlook(Fix rate, Fix prices, Fix gap, Fix inflation, Fix baseRate, Fix usualRate, Fix realRate)
        {
            Rate = rate;
            Prices = prices;
            Gap = gap;
            Inflation = inflation;
            BaseRate = baseRate;
            UsualRate = usualRate;
            RealRate = realRate;
        }

        /// <summary>A country where nothing ever moves, for worlds without other countries' money.</summary>
        public static readonly Outlook Still = new Outlook(Fix.One, Fix.One, Fix.Zero, Fix.Zero, Fix.Ratio(3, 100), Fix.Ratio(3, 100), Fix.Ratio(1, 100));
    }

    /// <summary>
    /// The economy that a city's buildings live in. Prices are kept in the country's own money, counted so that one of it was
    /// worth one dollar on the first day. Nothing at home is ever changed into other money.
    /// </summary>
    public sealed class Economy
    {
        /// <summary>Everywhere countries grow about this fast in the end.</summary>
        private static readonly Fix UsualGrowth = Fix.Ratio(20, 1_000), GrowthFades = Fix.Ratio(5, 100);
        private static readonly Fix OverRealRate = Fix.Ratio(32, 1_000), RateCounts = Fix.Ratio(4, 10), Lowest = Fix.Ratio(5, 1_000);

        internal Economy(Nation? nation)
        {
            Nation = nation;
            Growth = nation?.RealGrowth ?? Fix.Zero;
            Costs = nation?.Costs ?? Fix.One;
        }

        /// <summary>Null for the player's own country.</summary>
        public Nation? Nation { get; }

        /// <summary>What one of its money costs in dollars, against the first day.</summary>
        public Fix Rate { get; private set; } = Fix.One;

        /// <summary>The price level in its own money, against the first day of the era.</summary>
        public Fix Level { get; private set; } = Fix.One;
        public Fix Costs { get; }

        /// <summary>What work and materials cost in dollars today, against the player's country on the first day.</summary>
        public Fix CostNow => Costs * Level * Rate;

        // What it was on the day the country opened, and how much more it makes since.
        internal Fix FirstLevel = Fix.One, FirstRate = Fix.One, Growth;
        public Fix Size { get; private set; } = Fix.One;
        internal Fix Inflation;

        /// <summary>How far the country is from its usual pace.</summary>
        public Fix Gap { get; private set; }

        /// <summary>What a calm building should bring a year, before what its use and the city add.</summary>
        internal Fix Yield = Fix.Ratio(4, 100);

        internal void Open(Outlook now)
        {
            Follow(now);
            FirstLevel = Level;
            FirstRate = Rate;
        }

        internal void Follow(Outlook now)
        {
            Rate = now.Rate;
            Level = now.Prices;
            Gap = now.Gap;
            Inflation = now.Inflation;

            // Rents rise with prices, so only the rate after inflation counts. Buyers look through most of what the Central Bank does.
            Yield = Fix.Max(Lowest, now.RealRate + OverRealRate + (now.BaseRate - now.UsualRate) * RateCounts) + (Nation?.ExtraYield ?? Fix.Zero);
        }

        internal void StepMonth(Fix part)
        {
            Size += Size * Growth * part;
            Growth += (UsualGrowth - Growth) * GrowthFades * part;
        }

        internal void Sync(StateSync s)
        {
            Rate = s.Value("rate", Rate);
            Level = s.Value("level", Level);
            FirstLevel = s.Value("first_level", FirstLevel);
            FirstRate = s.Value("first_rate", FirstRate);
            Size = s.Value("size", Size);
            Growth = s.Value("growth", Growth);
            Inflation = s.Value("inflation", Inflation);
            Gap = s.Value("gap", Gap);
            Yield = s.Value("yield", Yield);
        }
    }
}
