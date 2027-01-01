using System;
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

        /// <summary>How many months a tenant usually stays.</summary>
        public int Stay;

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

        /// <summary>True for luxury and landmark buildings. They stand only on a neighborhood's grand street and along the beach.</summary>
        public bool IsGrand;

        /// <summary>True for ranches. They stand on a country road, and on grand streets where people are less rich.</summary>
        public bool IsCountry;

        /// <summary>True for buildings that stand only along a beach.</summary>
        public bool IsBeach;

        /// <summary>For luxury: the ordinary building of the same size and use that stands there instead where people are less rich, or -1.</summary>
        public int Plain = -1;

        /// <summary>How much more a square foot is worth, brings and costs to keep than an ordinary one of the same use.</summary>
        public Fix Luxury = Fix.One;

        /// <summary>The most comfort it can give the people who live there.</summary>
        public int MostComfort = OrdinaryComfort;
        public const int OrdinaryComfort = 40;

        /// <summary>The smallest city it is built in, as a part of all the space in the country.</summary>
        public Fix LeastCity;

        /// <summary>True for houses whose owner can have the walls, the roof and the front door painted.</summary>
        public bool TakesPaint;

        /// <summary>Other looks of the same building. Style 1 is the first of them; style 0 is how it always looked.</summary>
        public List<HomeStyle> Styles { get; } = new List<HomeStyle>();

        public HomeStyle? StyleAt(int style) => style > 0 && style <= Styles.Count ? Styles[style - 1] : null;
    }

    /// <summary>A way a villa, mansion or estate can look. Size, price and comfort are the same.</summary>
    public sealed class HomeStyle
    {
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>True if a pool belongs to it, so that none can be added.</summary>
        public bool HasPool;
    }

    public sealed class PaintColor
    {
        public string Name = "";

        /// <summary>Six letters and digits: red, green and blue.</summary>
        public string Color = "";
    }

    /// <summary>The colors a house can be painted in, and what the painters ask.</summary>
    public sealed class PaintShop
    {
        public int Days;

        /// <summary>For one square foot of the home, in the prices of the first year.</summary>
        public Money WallCost;
        public Money RoofCost;
        public Money DoorCost;
        public List<PaintColor> Walls { get; } = new List<PaintColor>();
        public List<PaintColor> Roofs { get; } = new List<PaintColor>();
        public List<PaintColor> Doors { get; } = new List<PaintColor>();

        public bool Knows(HomePaint paint) => paint.Walls <= Walls.Count && paint.Roof <= Roofs.Count && paint.Door <= Doors.Count;
    }

    /// <summary>Something that can be added to a building once: a side wing, a pool, solar panels.</summary>
    public sealed class Extra
    {
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>The kinds of building that can have it, or none if all can.</summary>
        public List<int> Kinds { get; } = new List<int>();

        /// <summary>True if it needs a permit and a crew that digs and builds, false if it is only fitted.</summary>
        public bool Outside;

        /// <summary>New floor space, as a part of what there is.</summary>
        public Fix Area;

        /// <summary>What it adds to the value, the rent and the upkeep, as parts of them. Upkeep can fall.</summary>
        public Fix Worth;
        public Fix Rent;
        public Fix Keep;

        /// <summary>For the people who live there.</summary>
        public int Comfort;

        /// <summary>How dear it is for what it adds. 1 is usual.</summary>
        public Fix Cost = Fix.One;
        public int Days;

        public bool Suits(int building) => building >= 0 && (Kinds.Count == 0 || Kinds.Contains(building));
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

        /// <summary>The same for the street behind the others, or empty if it has none.</summary>
        public List<int> Grand { get; } = new List<int>();

        /// <summary>True if that street is a country road with ranches, not a grand street.</summary>
        public bool IsCountry;

        /// <summary>True for the ranch land outside a city. It has no blocks and no streets, only large pieces of land.</summary>
        public bool IsRange;
    }

    public sealed class Neighborhood
    {
        /// <summary>Its place among all neighborhoods.</summary>
        public int Index;
        public string Name = "";
        public int City;
        public int Character;

        /// <summary>Its beach in the list of shores, or -1 if it does not lie at the open sea.</summary>
        public int Shore = -1;
    }

    /// <summary>A kind of beach and what stands along it.</summary>
    public sealed class Shore
    {
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>The street behind the sand.</summary>
        public string Street = "";

        /// <summary>How common each kind of building is, in the order of the buildings. The last one is empty land.</summary>
        public List<int> Mix { get; } = new List<int>();
    }

    /// <summary>What the sea does to a lot, compared with the same building elsewhere in the neighborhood.</summary>
    public sealed class SeaView
    {
        public Fix Price = Fix.One;
        public Fix Rent = Fix.One;
        public Fix Insurance = Fix.One;
        public int Comfort;
    }

    /// <summary>A state with its taxes and its outline, or another country.</summary>
    public sealed class State
    {
        /// <summary>Two letters, as on letters and number plates. Another country has three.</summary>
        public string Id = "";
        public string Name = "";

        /// <summary>For another country: what sets it apart. Null for the states at home.</summary>
        public Nation? Abroad;

        /// <summary>One rate for all income, close to what an ordinary earner pays there.</summary>
        public Fix IncomeTax;

        /// <summary>A part of a building's value each year.</summary>
        public Fix PropertyTax;

        /// <summary>False for islands that only planes and ships reach.</summary>
        public bool ByRoad = true;

        /// <summary>The largest piece of land first, each as x, y, x, y and so on, on the scale of the cities.</summary>
        public List<List<int>> Land { get; } = new List<List<int>>();

        /// <summary>Places in the list of cities.</summary>
        public List<int> Cities { get; } = new List<int>();
    }

    public sealed class City
    {
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>Its part of the country for goods, or -1 in another country.</summary>
        public int Region;

        /// <summary>Its place in the list of states.</summary>
        public int State;

        /// <summary>Compared with all the space in the 24 largest cities.</summary>
        public Fix Size;

        /// <summary>Rent compared with an ordinary city.</summary>
        public Fix Level;

        /// <summary>How much faster than the country it grows in a year.</summary>
        public Fix Growth;

        /// <summary>How hard its good and bad years are.</summary>
        public Fix Swing;

        /// <summary>The first of its neighborhoods.</summary>
        public int First;

        /// <summary>Where it lies on the picture of the map.</summary>
        public int X, Y;

        /// <summary>For a city in another country: where it lies on the map of the world.</summary>
        public int WorldX, WorldY;

        /// <summary>Where it lies on the globe, in hundredths of a degree. Below zero is south and east.</summary>
        public int North, West;

        /// <summary>What a home to rent, everything else for daily life, and work bring or cost here, compared with the country.</summary>
        public Fix Rent = Fix.One, Prices = Fix.One, Pay = Fix.One;
    }

    /// <summary>What banks ask for a loan with a building behind it.</summary>
    public sealed class MortgageTerms
    {
        /// <summary>Added to the ten-year government bond.</summary>
        public Fix Spread;

        /// <summary>Added on top when the borrower does not live there.</summary>
        public Fix LetExtra;

        /// <summary>The part of an ordinary loan's extra for a weak score that a mortgage carries too.</summary>
        public Fix ScoreShare;

        /// <summary>A part of the loan, paid at the start.</summary>
        public Fix Fee;

        /// <summary>The most that all loan payments may take from a month's income.</summary>
        public Fix MostOfIncome;

        /// <summary>The rent left after costs must be this many times the payment.</summary>
        public Fix RentCover;
        public List<int> Years { get; } = new List<int>();

        /// <summary>The largest part of the price, for each band of credit score.</summary>
        public List<Fix> HomeShare { get; } = new List<Fix>();
        public List<Fix> LetShare { get; } = new List<Fix>();
    }

    public sealed class MapSettings
    {
        /// <summary>Every city has this many neighborhoods.</summary>
        public const int PerCity = 8;

        /// <summary>A part of the value each year.</summary>
        public Fix Insurance;

        /// <summary>Parts of the price, paid to agents, lawyers and the land office.</summary>
        public Fix BuyingFee;
        public Fix SellingFee;
        public MortgageTerms Mortgages { get; } = new MortgageTerms();
        public List<SpaceUse> Uses { get; } = new List<SpaceUse>();
        public List<BuildingKind> Buildings { get; } = new List<BuildingKind>();
        public PaintShop Paints { get; } = new PaintShop();

        /// <summary>Saves hold their places in this list, so new ones go at the end. There can be 30.</summary>
        public List<Extra> Extras { get; } = new List<Extra>();
        public List<Character> Characters { get; } = new List<Character>();
        public List<Shore> Shores { get; } = new List<Shore>();

        /// <summary>For lots that touch the sand, and for those one lot back.</summary>
        public SeaView Oceanfront { get; } = new SeaView();
        public SeaView NearOcean { get; } = new SeaView();

        /// <summary>What the sea does to this lot, or null away from it.</summary>
        public SeaView? SeaOf(Lot lot) => !lot.IsShore ? null : lot.IsOceanfront ? Oceanfront : NearOcean;

        /// <summary>The states of the player's own country, and then all other countries.</summary>
        public List<State> States { get; } = new List<State>();

        /// <summary>The other countries, in the order they have among the states.</summary>
        public List<Nation> Nations { get; } = new List<Nation>();

        /// <summary>The map of the world, or null for an era that has only the player's own country.</summary>
        public WorldMap? World;

        /// <summary>Lot numbers go by places in this list, so new ones go at the end. The cities at home come first.</summary>
        public List<City> Cities { get; } = new List<City>();

        /// <summary>First those of the cities at home, then the ranch land outside each of these, and then those of the cities in other countries.</summary>
        public List<Neighborhood> Neighborhoods { get; } = new List<Neighborhood>();

        /// <summary>The ranch land and its animals, or null in an era without them.</summary>
        public CountrySettings? Country { get; set; }

        /// <summary>How many places are ranch land. It lies outside every city at home, and nowhere else.</summary>
        public int Ranges => Country == null ? 0 : HomeCities;
        public bool IsRange(int neighborhood) => neighborhood >= HomeNeighborhoods && neighborhood < FirstAbroad;

        /// <summary>The ranch land outside a city, or -1.</summary>
        public int RangeOf(int city) => Country == null || city >= HomeCities ? -1 : HomeNeighborhoods + city;
        public StateLand LandOf(int city) => Country!.States[Cities[city].State];

        /// <summary>Where someone lives who never chose a city. Rent, pay and prices there are about what they are in the whole country.</summary>
        public int HomeCity;
        public List<string> Streets { get; } = new List<string>();
        public List<string> Owners { get; } = new List<string>();

        public Fix LevelOf(Neighborhood place, int use) => Cities[place.City].Level * Characters[place.Character].Levels[use];
        public State StateOf(int city) => States[Cities[city].State];

        /// <summary>Null for a city at home.</summary>
        public Nation? NationOf(int city) => StateOf(city).Abroad;
        public bool IsAbroad(int city) => NationOf(city) != null;

        /// <summary>How many of the states, cities and neighborhoods in cities are at home. They stand first in their lists.</summary>
        public int HomeStates => States.Count - Nations.Count;
        public int HomeCities => Nations.Count == 0 ? Cities.Count : States[Nations[0].State].Cities[0];
        public int HomeNeighborhoods => HomeCities * PerCity;

        /// <summary>The first neighborhood in another country.</summary>
        public int FirstAbroad => HomeNeighborhoods + Ranges;

        public Fix BuyingFeeIn(int city) => NationOf(city)?.BuyingFee ?? BuyingFee;

        /// <summary>A city with its state or country, such as "Dallas, TX" or "Munich, Germany".</summary>
        public string PlaceName(int city)
        {
            State state = StateOf(city);
            return state.Abroad == null ? Cities[city].Name + ", " + state.Id : state.Name == Cities[city].Name ? state.Name : Cities[city].Name + ", " + state.Name;
        }

        /// <summary>Miles through the air between two cities, right to about one part in a hundred.</summary>
        public int MilesBetween(int from, int to)
        {
            City a = Cities[from], b = Cities[to];
            if (IsAbroad(from) || IsAbroad(to)) return AroundTheGlobe(a, b);
            Fix up = Fix.Ratio((a.North - b.North) * 69L, 100), middle = Fix.Ratio((a.North + b.North) * 174_533L, 2 * 100 * 10_000_000L);
            Fix across = Fix.Ratio((a.West - b.West) * 6_917L, 10_000) * Cosine(middle);
            return (int)(FixMath.Sqrt(up * up + across * across).Raw / Fix.Scale);
        }

        /// <summary>The shortest way over the globe, from the straight line through it.</summary>
        private static int AroundTheGlobe(City a, City b)
        {
            Fix up = SineOf(a.North - b.North, 2), across = SineOf(a.West - b.West, 2);
            Fix half = up * up + SineOf(9_000 - Math.Abs(a.North), 1) * SineOf(9_000 - Math.Abs(b.North), 1) * across * across;
            Fix part = FixMath.Sqrt(Fix.Clamp(half, Fix.Zero, Fix.One));

            // The angle whose sine this is, found by halving.
            int low = 0, high = 18_000;
            while (high - low > 1)
            {
                int middle = (low + high) / 2;
                if (SineOf(middle, 2) <= part) low = middle;
                else high = middle;
            }
            return (int)(low * 69_093L / 100_000);
        }

        /// <summary>The sine of a part of an angle in hundredths of a degree, for angles whose part is no wider than 180 degrees.</summary>
        private static Fix SineOf(int angle, int parts)
        {
            // Sines are cosines of what is missing to 90 degrees.
            Fix wide = Fix.Ratio(Math.Abs(angle), parts), missing = Fix.FromInt(9_000) - wide;
            Fix sine = Cosine(missing * Fix.Ratio(174_533, 1_000_000_000));
            return angle < 0 ? -sine : sine;
        }

        // Good to five digits between the equator and the pole.
        private static Fix Cosine(Fix angle)
        {
            Fix square = angle * angle;
            return Fix.One - square * Fix.Ratio(1, 2) * (Fix.One - square * Fix.Ratio(1, 12) * (Fix.One - square * Fix.Ratio(1, 30) * (Fix.One - square * Fix.Ratio(1, 56))));
        }

        public int FindCity(string id) => Cities.FindIndex(city => city.Id == id);
        public bool IsHomeCity(string id) => FindCity(id) is int city && city >= 0 && !IsAbroad(city);
        public int FindBuilding(string id) => Buildings.FindIndex(kind => kind.Id == id);
    }
}
