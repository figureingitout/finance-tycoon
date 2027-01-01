using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Property
{
    /// <summary>How the land looks: green where it rains, tall yellow grass on the plains, sand and bushes where it is dry.</summary>
    public enum LandLook
    {
        Green = 0,
        Prairie = 1,
        Dry = 2,
    }

    /// <summary>Animals that graze on a ranch. Money is for one of them in the prices of the era's first year.</summary>
    public sealed class LivestockKind
    {
        public string Id = "";

        /// <summary>The herd, one of them, several of them, and the same for young ones.</summary>
        public string Name = "";
        public string One = "";
        public string Many = "";
        public string Young = "";
        public string Youngs = "";
        public string About = "";
        public Money Price;
        public Money YoungPrice;

        /// <summary>Young ones a year for each grown one, after those that die and those that take the place of old ones.</summary>
        public Fix Born;

        /// <summary>Feed for the winter, salt, the vet and the hands, for a year.</summary>
        public Money Keep;

        /// <summary>How much land one of them needs, compared with a cow.</summary>
        public Fix Room;

        /// <summary>How much prices swing in a usual year.</summary>
        public Fix Swing;

        /// <summary>The pictures of them. A herd is a mix of these.</summary>
        public List<string> Looks { get; } = new List<string>();

        public string Words(long count) => count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " " + (count == 1 ? One : Many);
        public string YoungWords(long count) => count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " " + (count == 1 ? Young : Youngs);
    }

    /// <summary>What grazing land costs in a state, how much of it a cow needs, and how it looks.</summary>
    public sealed class StateLand
    {
        public Money Acre;
        public Fix AcresPerCow;
        public LandLook Look;
    }

    /// <summary>The ranch land outside the cities, and the animals that can live there.</summary>
    public sealed class CountrySettings
    {
        /// <summary>The place in the list of neighborhood characters of the land outside the cities.</summary>
        public int Character;
        public string Name = "";

        /// <summary>The part of the land's value that property tax counts while it is ranch land.</summary>
        public Fix TaxedPart;

        /// <summary>What hay for a year costs for one cow more than the land feeds.</summary>
        public Money Hay;

        /// <summary>What a buyer pays on top for the truck, and what the livestock market keeps of a sale.</summary>
        public Fix Hauling;
        public Fix MarketFee;
        public List<LivestockKind> Livestock { get; } = new List<LivestockKind>();

        /// <summary>In the order of the map's states.</summary>
        public List<StateLand> States { get; } = new List<StateLand>();

        public int Find(string id) => Livestock.FindIndex(kind => kind.Id == id);
    }

    /// <summary>Animals of one kind on a lot.</summary>
    public sealed class Herd
    {
        /// <summary>The ID of the kind.</summary>
        public string Kind = "";
        public int Grown;

        /// <summary>Born this spring. In fall they are sold, or some of them stay.</summary>
        public int Young;

        /// <summary>What the grown ones cost.</summary>
        public Money Paid;

        /// <summary>True to keep half of the young ones, as long as there is land for them.</summary>
        public bool Grow;

        internal static Herd Sync(StateSync s, Herd herd)
        {
            herd ??= new Herd();
            herd.Kind = s.Value("kind", herd.Kind);
            herd.Grown = s.Value("grown", herd.Grown);
            herd.Young = s.Value("young", herd.Young);
            herd.Paid = s.Value("paid", herd.Paid);
            herd.Grow = s.Value("grow", herd.Grow);
            return herd;
        }
    }
}
