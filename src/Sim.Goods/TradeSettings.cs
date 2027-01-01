using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Goods
{
    /// <summary>A way to carry goods between the player's country and another one.</summary>
    public sealed class TradeWay
    {
        public string Id = "";
        public string Name = "";

        /// <summary>What carries it, such as "ship".</summary>
        public string By = "";

        /// <summary>The way at home whose price it follows, or -1.</summary>
        public int Like = -1;

        /// <summary>The price against <see cref="GoodSettings.Freight"/>, and what each day on the way adds.</summary>
        public Fix Base, PerDay;

        /// <summary>The price of a ton in dollars of the first day, and what each day of the trip by ship adds.</summary>
        public Money PerTon, PerTonDay;

        /// <summary>What goes wrong now and then, as the start of a headline. Empty when nothing does.</summary>
        public string Trouble = "";
        public Fix TroublesAYear;
        public int LongestDelay;
    }

    /// <summary>A country that sells and buys goods.</summary>
    public sealed class TradeCountry
    {
        public string Id = "";
        public string Name = "";

        /// <summary>Its name inside a sentence, such as "the Netherlands".</summary>
        public string Called => NameIn(Name);

        /// <summary>A country's name as it reads after a word like "in".</summary>
        public static string NameIn(string name) =>
            name.StartsWith("United ", System.StringComparison.Ordinal) || name.EndsWith("lands", System.StringComparison.Ordinal) || name.EndsWith("Republic", System.StringComparison.Ordinal) || name == "Philippines" || name == "Bahamas" ? "the " + name : name;

        /// <summary>Its place in the list of nations.</summary>
        public int Nation;

        /// <summary>How much it uses against the player's own country.</summary>
        public Fix Size;

        /// <summary>What work costs there against the player's country on the first day.</summary>
        public Fix Costs = Fix.One;

        /// <summary>What it charges on goods that come in, as a part of their price.</summary>
        public Fix Duty;

        /// <summary>Days to each region at home for each way, or null where a way does not go.</summary>
        public List<int[]?> Days { get; } = new List<int[]?>();

        /// <summary>For each region at home, the way of a ship from there to this country on the map of the world, as x, y, x, y and so on.</summary>
        public List<int[]> Lanes { get; } = new List<int[]>();

        /// <summary>1 for a good it makes more of than it needs, -1 for one it must buy abroad, 0 for the rest.</summary>
        public int[] Makes = new int[0];
    }

    /// <summary>Goods between countries.</summary>
    public sealed class TradeSettings
    {
        /// <summary>Papers and handling for one load.</summary>
        public Money Papers;

        /// <summary>What the player's country charges on goods that come in, for each good.</summary>
        public Fix[] Duties = new Fix[0];
        public List<TradeWay> Ways { get; } = new List<TradeWay>();
        public List<TradeCountry> Countries { get; } = new List<TradeCountry>();

        public int Find(string id) => Countries.FindIndex(country => country.Id == id);
        public int FindWay(string id) => Ways.FindIndex(way => way.Id == id);
    }
}
