using System.Collections.Generic;
using System.Linq;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;

namespace Tycoon.Content
{
    /// <summary>Reads other countries and their cities, and puts them behind the states and cities of the player's own country. The file is made with tools/world_map, never by hand.</summary>
    internal static class WorldPack
    {
        private const int Frame = 12_000;
        private static readonly string[] Parts = { "americas", "europe", "asia" };

        public static void Read(IPackFiles files, string name, MapSettings map, ContractsSettings? contracts, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return;
            var world = new WorldMap();
            ReadLand(file, "home_land", world.HomeLand, WorldMap.Wide);
            ReadLand(file, "plain_land", world.PlainLand, WorldMap.Wide);
            map.World = world;
            var ids = new HashSet<string>(map.Cities.Select(city => city.Id));
            var names = new HashSet<string>(map.Neighborhoods.Select(place => place.Name));
            foreach (FieldReader item in file.Items("countries", 1, 250))
            {
                var nation = new Nation
                {
                    Index = map.Nations.Count, State = map.States.Count, Money = item.Text("money"), Part = item.Text("part"), About = item.Text("about"), ExtraYield = item.Rate("extra_yield", -0.03m, 0.20m),
                    RealGrowth = item.Rate("real_growth", -0.02m, 0.12m), RentTax = item.Rate("rent_tax", 0m, 0.60m), GainTax = item.Rate("gain_tax", 0m, 0.60m), BusinessTax = item.Rate("business_tax", 0m, 0.60m), BuyingFee = item.Rate("buying_fee", 0m, 0.20m),
                    Costs = item.Rate("costs", 0.10m, 3m), NumberAfter = item.Flag("number_after"),
                };
                var state = new State { Id = item.Text("id"), Name = item.Text("name"), PropertyTax = item.Rate("property_tax", 0m, 0.05m), ByRoad = false, Abroad = nation };
                if (state.Id.Length != 3) item.Problem("id", "must be three letters");
                else if (map.States.Exists(other => other.Id == state.Id)) item.Problem("id", "is used twice");
                if (!Parts.Contains(nation.Part)) item.Problem("part", "must be one of: " + string.Join(", ", Parts));
                if (contracts != null && !contracts.Countries.Exists(country => country.Id == nation.Money)) item.Problem("money", "names \"" + nation.Money + "\", which is not one of the countries with money of their own");
                nation.Streets.AddRange(item.Texts("streets"));
                nation.Owners.AddRange(item.Texts("owners"));
                nation.FirstNames.AddRange(item.Texts("first_names"));
                if (nation.Streets.Count < 10) item.Problem("streets", "needs at least 10 names");
                if (nation.Owners.Count < 10) item.Problem("owners", "needs at least 10 names");
                if (nation.FirstNames.Count < 6) item.Problem("first_names", "needs at least 6 names");
                ReadLand(item, "world_land", nation.WorldLand, WorldMap.Wide);
                ReadLand(item, "land", state.Land, Frame);
                foreach (FieldReader part in item.Items("cities", 1, 40))
                {
                    var city = new City
                    {
                        Id = part.NewId("id", ids), Name = part.Text("name"), About = part.Text("about"), Region = -1, State = nation.State, Size = part.Rate("size", 0.001m, 1m), Level = part.Rate("level", 0.05m, 10m),
                        Growth = part.Rate("growth", -0.02m, 0.03m), Swing = part.Rate("swing", 0m, 3m), X = part.WholeNumber("x", 0, Frame), Y = part.WholeNumber("y", 0, Frame), First = map.Neighborhoods.Count,
                        WorldX = part.WholeNumber("world_x", 0, WorldMap.Wide), WorldY = part.WholeNumber("world_y", 0, WorldMap.High), North = part.WholeNumber("north", -6_000, 7_500), West = part.WholeNumber("west", -18_000, 18_000),
                        Rent = part.Rate("rent", 0.05m, 5m), Pay = part.Rate("pay", 0.05m, 3m), Prices = part.Rate("prices", 0.10m, 3m),
                    };
                    foreach (FieldReader quarter in part.Items("neighborhoods", MapSettings.PerCity, MapSettings.PerCity))
                    {
                        string character = quarter.Text("character");
                        var place = new Neighborhood { Index = map.Neighborhoods.Count, Name = quarter.Text("name"), City = map.Cities.Count, Character = map.Characters.FindIndex(each => each.Id == character) };
                        if (place.Character < 0) quarter.Problem("character", "names \"" + character + "\", which is not one of the characters");
                        if (!names.Add(place.Name)) quarter.Problem("name", "is used twice");
                        quarter.RejectUnknownFields();
                        map.Neighborhoods.Add(place);
                    }
                    part.RejectUnknownFields();
                    state.Cities.Add(map.Cities.Count);
                    map.Cities.Add(city);
                }
                item.RejectUnknownFields();
                map.Nations.Add(nation);
                map.States.Add(state);
            }
            file.RejectUnknownFields();
        }

        private static void ReadLand(FieldReader item, string field, List<List<int>> land, int widest)
        {
            foreach (FieldReader piece in item.Items(field, 1, 2_000))
            {
                var points = new List<int>(piece.WholeNumbers("points", 6, 20_000, 0, widest, rising: false));
                if (points.Count % 2 != 0) piece.Problem("points", "must come in pairs");
                piece.RejectUnknownFields();
                land.Add(points);
            }
        }
    }
}
