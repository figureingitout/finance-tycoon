using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    public enum ThingGroup
    {
        Boat = 1,
        Car = 2,
        Aircraft = 3,
        Watch = 4,
        Jewel = 5,
        Art = 6,
        Motorcycle = 7,

        /// <summary>Homes and rockets for people who have everything else.</summary>
        Place = 8,

        /// <summary>Old bottles to own.</summary>
        Bottle = 9,

        /// <summary>Coins and stamps.</summary>
        Coin = 10,

        /// <summary>Baseball cards and comics.</summary>
        Card = 11,
        Music = 12,

        /// <summary>Rare finds from the ground, from the sky and from old palaces.</summary>
        Find = 13,
    }

    /// <summary>One fancy thing that money can buy. Everything about it comes from the era pack, so more can be added there.</summary>
    public sealed class ThingKind
    {
        public string Id = "";
        public ThingGroup Group;
        public string Name = "";

        /// <summary>What it is in a few words, and what makes it special.</summary>
        public string Kind = "";
        public string About = "";

        /// <summary>What it costs when the game begins.</summary>
        public Money Price;

        /// <summary>There is only one in the world.</summary>
        public bool OnlyOne;

        /// <summary>The part of its value that is gone as soon as it is bought, and the part of the rest that goes each year. Zero for what does not wear out.</summary>
        public Fix LosesAtOnce, LosesAYear;

        /// <summary>For what collectors want: how its price moves in a usual year beyond inflation, how much that swings, and how much of the economy's growth it follows.</summary>
        public Fix Growth, Swing, Follows;

        /// <summary>What a year of keeping it costs, as a part of its price when new.</summary>
        public Fix Keep;

        /// <summary>What a dealer takes when it is sold again.</summary>
        public Fix SellingFee;

        /// <summary>How much more pleasant it makes everyday life. Only the best one of each group counts.</summary>
        public int Comfort;

        /// <summary>Energy from a week on it, in points. Zero if nobody could take a week off there.</summary>
        public int Rest;

        /// <summary>What a party on it costs, and what it does for the owner's name, in points.</summary>
        public Money Party;
        public int PartyFame;

        /// <summary>How much closer it brings a husband or wife as a present, in points.</summary>
        public int Present;

        /// <summary>For aircraft: how far it flies, and what each mile costs.</summary>
        public int Miles;
        public Fix PerMile;

        /// <summary>True for what collectors want, whose price goes its own way.</summary>
        public bool IsCollected => LosesAYear == Fix.Zero;
    }

    /// <summary>A place that sells some of the fancy things. Everybody can shop there, and people can own a business of the same kind.</summary>
    public sealed class DealerKind
    {
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>What it sells, in a few words.</summary>
        public string Sells = "";
        public List<ThingGroup> Groups { get; } = new List<ThingGroup>();

        /// <summary>The kind of private business that people own to be a dealer like this one, or empty if nobody can.</summary>
        public string Business = "";
    }

    /// <summary>The boats, cars and other fancy things of an era.</summary>
    public sealed class ThingsSettings
    {
        public List<ThingKind> Kinds { get; } = new List<ThingKind>();

        /// <summary>Who sells them. Each group has one dealer.</summary>
        public List<DealerKind> Dealers { get; } = new List<DealerKind>();
        public DealerKind? DealerOf(ThingKind kind) => Dealers.Find(dealer => dealer.Groups.Contains(kind.Group));
        public ThingKind? Find(string id) => Kinds.Find(kind => kind.Id == id);
    }

    /// <summary>A fancy thing that somebody owns.</summary>
    public sealed class Thing
    {
        public int Number { get; internal set; }
        public string Kind { get; internal set; } = "";
        public ActorId Owner { get; internal set; }
        public GameDate Bought { get; internal set; }
        public Money Paid { get; internal set; }

        /// <summary>What is left of its price when new. Always one for what collectors want.</summary>
        public Fix Left { get; internal set; } = Fix.One;

        /// <summary>The name of whoever got it as a present, or empty.</summary>
        public string GivenTo { get; internal set; } = "";
    }
}
