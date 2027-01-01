using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;

namespace Tycoon.Service
{
    /// <summary>Animals of one kind that graze on a lot, for the map.</summary>
    public sealed class GrazingView
    {
        public string Kind = "";
        public int Grown;
        public int Young;

        /// <summary>The pictures of them. A herd is a mix of these.</summary>
        public List<string> Looks { get; } = new List<string>();
    }

    /// <summary>One kind of animal on a ranch: what it costs and brings, and how many the player has there.</summary>
    public sealed class AnimalView
    {
        public string Id = "";

        /// <summary>The herd, one of them, several of them, and several young ones.</summary>
        public string Name = "";
        public string One = "";
        public string Many = "";
        public string Youngs = "";
        public string About = "";
        public string Look = "";

        /// <summary>What one costs with the truck that brings it, and what one brings after the market's part.</summary>
        public Money Cost;
        public Money Sale;

        /// <summary>Today's price compared with the usual one: 0.1 is ten percent above it.</summary>
        public Fix Away;

        /// <summary>What a young one brings in fall, young ones a year for each grown one, and a year of feed and care.</summary>
        public Money YoungSale;
        public Fix Born;
        public Money Keep;

        /// <summary>What one of them leaves in a usual year, after its feed and care.</summary>
        public Money Profit;

        /// <summary>How much land one needs, compared with a cow.</summary>
        public Fix Room;

        /// <summary>How many more fit there, and how many of these the grass feeds without hay.</summary>
        public int Fits;
        public int Fed;

        public int Grown;
        public int Young;
        public Money Paid;
        public Money Worth;

        /// <summary>True if up to half of the young ones stay each fall.</summary>
        public bool Grow;
    }

    /// <summary>The grazing land of a lot and the animals on it.</summary>
    public sealed class RanchView
    {
        /// <summary>How many cows the grass feeds all year, and how much of that is taken.</summary>
        public Fix Room;
        public Fix Taken;

        /// <summary>A month of feed and care, and the part of it that pays for hay.</summary>
        public Money Care;
        public Money Hay;

        /// <summary>What a cow that the grass does not feed costs in hay for a year.</summary>
        public Money HayEach;

        /// <summary>What young animals brought in so far, and what feed and care cost.</summary>
        public Money Earned;
        public Money Costs;
        public Money Worth;
        public List<AnimalView> Animals { get; } = new List<AnimalView>();
    }

    /// <summary>How the land of a place outside a city looks and what it costs.</summary>
    public sealed class RangeView
    {
        public LandLook Look;
        public Money Acre;
        public Fix AcresPerCow;
        public int ForSale;
        public int Ranches;
    }
}
