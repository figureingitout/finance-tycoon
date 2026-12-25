using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Property
{
    /// <summary>What a building is for. Money is per square foot in the prices of the era's first year.</summary>
    public sealed class SpaceUse
    {
        public string Id = "";
        public string Name = "";

        /// <summary>A year's rent in an ordinary place.</summary>
        public Money Rent;

        /// <summary>What keeping it in shape costs in a year.</summary>
        public Money Upkeep;

        /// <summary>The part that stands empty in normal times.</summary>
        public Fix Empty;

        /// <summary>What buyers want to earn above a ten-year government bond.</summary>
        public Fix ExtraYield;

        /// <summary>How strongly demand follows the city's jobs.</summary>
        public Fix FollowsJobs;
    }

    public sealed class BuildingKind
    {
        public string Id = "";
        public string Name = "";
        public int Use;

        /// <summary>Quarters of a block it stands on: 1, 2 or 4.</summary>
        public int Size;

        /// <summary>Square feet of floor.</summary>
        public int Area;

        /// <summary>Homes, shops, offices or rooms that are let one by one.</summary>
        public int Units;
        public int Floors;

        /// <summary>For one square foot.</summary>
        public Money BuildCost;
        public int BuildDays;
    }

    /// <summary>What a neighborhood is like.</summary>
    public sealed class Character
    {
        public string Id = "";
        public string About = "";

        /// <summary>Rent compared with an ordinary place, for each use.</summary>
        public List<Fix> Levels { get; } = new List<Fix>();

        /// <summary>How easily new space can be added.</summary>
        public Fix RoomToBuild;

        /// <summary>How common each kind of building is, in the order of the buildings. The last one is empty land.</summary>
        public List<int> Mix { get; } = new List<int>();
    }

    public sealed class Neighborhood
    {
        /// <summary>Its place among all neighborhoods.</summary>
        public int Index;
        public string Name = "";
        public int City;
        public int Character;
    }

    public sealed class City
    {
        public string Id = "";
        public string Name = "";
        public string About = "";
        public int Region;

        /// <summary>Its part of all the space in the country.</summary>
        public Fix Size;

        /// <summary>Rent compared with an ordinary city.</summary>
        public Fix Level;

        /// <summary>How much faster than the country it grows in a year.</summary>
        public Fix Growth;

        /// <summary>How hard its good and bad years are.</summary>
        public Fix Swing;

        /// <summary>The first of its neighborhoods.</summary>
        public int First;
    }

    public sealed class MapSettings
    {
        /// <summary>Every city has this many neighborhoods.</summary>
        public const int PerCity = 8;

        /// <summary>A part of the value each year.</summary>
        public Fix PropertyTax;
        public Fix Insurance;

        /// <summary>Parts of the price, paid to agents, lawyers and the land office.</summary>
        public Fix BuyingFee;
        public Fix SellingFee;
        public List<SpaceUse> Uses { get; } = new List<SpaceUse>();
        public List<BuildingKind> Buildings { get; } = new List<BuildingKind>();
        public List<Character> Characters { get; } = new List<Character>();
        public List<City> Cities { get; } = new List<City>();
        public List<Neighborhood> Neighborhoods { get; } = new List<Neighborhood>();
        public List<string> Streets { get; } = new List<string>();
        public List<string> Owners { get; } = new List<string>();

        public Fix LevelOf(Neighborhood place, int use) => Cities[place.City].Level * Characters[place.Character].Levels[use];
        public int FindBuilding(string id) => Buildings.FindIndex(kind => kind.Id == id);
    }
}
