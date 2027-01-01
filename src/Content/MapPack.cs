using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Property;

namespace Tycoon.Content
{
    /// <summary>Reads and checks the map: cities, neighborhoods, what stands there, and what it costs.</summary>
    internal static class MapPack
    {
        private const string Land = "land";
        private const int CreditBands = 5, Widest = 12_000;

        public static MapSettings? Read(IPackFiles files, string name, string states, GoodsSettings goods, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var map = new MapSettings
            {
                Insurance = file.Rate("insurance", 0m, 0.03m),
                BuyingFee = file.Rate("buying_fee", 0m, 0.10m), SellingFee = file.Rate("selling_fee", 0m, 0.10m),
            };
            ReadMortgages(file, map.Mortgages);
            if (file.Has("paints")) ReadPaints(file, map.Paints);
            var ids = new HashSet<string>();
            var plain = new List<string>();
            foreach (FieldReader item in file.Items("uses", 1, 10))
            {
                var use = new SpaceUse
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), Rent = item.Amount("rent", 0.10m, 10_000m), Upkeep = item.Amount("upkeep", 0m, 5_000m), Empty = item.Rate("empty", 0.01m, 0.40m),
                    ExtraYield = item.Rate("extra_yield", 0m, 0.20m), FollowsJobs = item.Rate("follows_jobs", 0m, 4m), Stay = item.WholeNumber("stay_months", 1, 240),
                };
                if (use.Upkeep.Cents * 2 > use.Rent.Cents) item.Problem("upkeep", "takes more than half of the rent");
                item.RejectUnknownFields();
                map.Uses.Add(use);
            }
            ids.Clear();
            foreach (FieldReader item in file.Items("buildings", 1, 60))
            {
                string use = item.Text("use");
                var kind = new BuildingKind
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), Use = map.Uses.FindIndex(each => each.Id == use), Size = item.WholeNumber("size", 1, 4), Area = item.WholeNumber("area", 100, 5_000_000),
                    Units = item.WholeNumber("units", 1, 2_000), Floors = item.WholeNumber("floors", 1, 120), BuildCost = item.Amount("build_cost", 1m, 10_000m), BuildDays = item.WholeNumber("build_days", 30, 3_000), IsGrand = item.Has("luxury"), IsCountry = item.Has("country") && item.Flag("country"), IsBeach = item.Has("beach") && item.Flag("beach"),
                };
                if (kind.IsGrand)
                {
                    kind.Luxury = item.Rate("luxury", 1m, 5m);
                    kind.LeastCity = item.Has("least_city") ? item.Rate("least_city", 0m, 1m) : Fix.Zero;
                    kind.MostComfort = item.Has("comfort") ? item.WholeNumber("comfort", BuildingKind.OrdinaryComfort, 70) : BuildingKind.OrdinaryComfort;
                    if (kind.Size == 1) item.Problem("size", "must be 2 or 4 on the grand street");
                }
                if (kind.IsGrand && kind.IsCountry) item.Problem("country", "does not go with luxury");
                if (kind.IsBeach && (kind.IsGrand || kind.IsCountry)) item.Problem("beach", "does not go with luxury or country");
                kind.TakesPaint = item.Has("paint") && item.Flag("paint");
                if (item.Has("styles"))
                {
                    var looks = new HashSet<string>();
                    foreach (FieldReader style in item.Items("styles", 1, 30))
                    {
                        kind.Styles.Add(new HomeStyle { Id = style.NewId("id", looks), Name = style.Text("name"), About = style.Text("about"), HasPool = style.Has("pool") && style.Flag("pool") });
                        style.RejectUnknownFields();
                    }
                }
                plain.Add(kind.IsGrand && item.Has("plain") ? item.Text("plain") : "");
                if (kind.Use < 0) item.Problem("use", "names \"" + use + "\", which is not one of the uses");
                if (kind.Size == 3) item.Problem("size", "must be 1, 2 or 4 quarters of a block");
                item.RejectUnknownFields();
                map.Buildings.Add(kind);
            }
            for (int i = 0; i < plain.Count; i++)
            {
                if (plain[i].Length == 0) continue;
                BuildingKind kind = map.Buildings[i];
                kind.Plain = map.FindBuilding(plain[i]);
                BuildingKind? other = kind.Plain < 0 ? null : map.Buildings[kind.Plain];
                if (other == null || other.IsGrand || other.Use != kind.Use || other.Size != kind.Size || other.Units == 1 != (kind.Units == 1)) file.Problem("buildings", "give " + kind.Id + " the plain building \"" + plain[i] + "\", which is not an ordinary one of the same use and size");
            }
            ids.Clear();
            foreach (FieldReader item in file.Items("extras", 0, 30))
            {
                var extra = new Extra
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), About = item.Text("about"), Outside = item.Flag("outside"), Area = item.Rate("area", 0m, 1m), Worth = item.Rate("worth", 0m, 0.5m), Rent = item.Rate("rent", 0m, 0.5m),
                    Keep = item.Rate("keep", -0.5m, 0.5m), Comfort = item.WholeNumber("comfort", 0, 10), Cost = item.Rate("cost", 0.1m, 10m), Days = item.WholeNumber("days", 1, 1_000),
                };

                // Without a list it suits every building.
                foreach (string id in item.Has("kinds") ? item.Texts("kinds") : new List<string>())
                {
                    int kind = map.FindBuilding(id);
                    if (kind < 0) item.Problem("kinds", "names \"" + id + "\", which is not one of the buildings");
                    extra.Kinds.Add(kind);
                }
                if (extra.Area == Fix.Zero && extra.Worth == Fix.Zero) item.Problem("worth", "and \"area\" are both 0, so it would add nothing");
                item.RejectUnknownFields();
                map.Extras.Add(extra);
            }
            ids.Clear();
            foreach (FieldReader item in file.Items("characters", 1, 60))
            {
                var character = new Character { Id = item.NewId("id", ids), About = item.Text("about"), RoomToBuild = item.Rate("room_to_build", 0.05m, 5m) };
                FieldReader? levels = item.Section("levels"), mix = item.Section("mix"), grand = item.Has("grand") ? item.Section("grand") : null, country = item.Has("country") ? item.Section("country") : null;
                if (levels != null)
                {
                    foreach (SpaceUse use in map.Uses) character.Levels.Add(levels.Rate(use.Id, 0.10m, 10m));
                    levels.RejectUnknownFields();
                }
                if (mix != null)
                {
                    int total = 0;
                    foreach (BuildingKind kind in map.Buildings) total += Add(mix, kind, !kind.IsGrand && !kind.IsCountry && !kind.IsBeach, character.Mix);
                    character.Mix.Add(Weight(mix, Land));
                    if (total == 0) item.Problem("mix", "has no buildings");
                    mix.RejectUnknownFields();
                }
                if (grand != null)
                {
                    int total = 0;
                    foreach (BuildingKind kind in map.Buildings) total += Add(grand, kind, kind.IsGrand, character.Grand) * (kind.LeastCity == Fix.Zero ? 1 : 0);
                    character.Grand.Add(Weight(grand, Land));
                    if (total == 0) item.Problem("grand", "has no buildings that every city can have");
                    grand.RejectUnknownFields();
                    if (country != null) item.Problem("country", "does not go with a grand street");
                }
                else if (country != null)
                {
                    int total = 0;
                    foreach (BuildingKind kind in map.Buildings) total += Add(country, kind, kind.IsCountry, character.Grand);
                    character.Grand.Add(Weight(country, Land));
                    character.IsCountry = true;
                    if (total == 0) item.Problem("country", "has no buildings");
                    country.RejectUnknownFields();
                }
                item.RejectUnknownFields();
                map.Characters.Add(character);
            }
            if (file.Has("shores")) ReadShores(file, map);
            ids.Clear();
            ReadStates(files, states, map, problems);
            foreach (FieldReader item in file.Items("cities", 1, 200))
            {
                string region = item.Text("region");
                var city = new City
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), About = item.Text("about"), Region = goods.FindRegion(region), Size = item.Rate("size", 0.001m, 1m), Level = item.Rate("level", 0.10m, 10m),
                    Growth = item.Rate("growth", -0.02m, 0.03m), Swing = item.Rate("swing", 0m, 3m), X = item.WholeNumber("x", 0, Widest), Y = item.WholeNumber("y", 0, Widest), First = map.Neighborhoods.Count,
                    North = item.WholeNumber("north", 1_800, 7_200), West = item.WholeNumber("west", 6_600, 18_000), Rent = item.Rate("rent", 0.20m, 5m), Pay = item.Rate("pay", 0.50m, 2m), Prices = item.Rate("prices", 0.50m, 2m),
                };
                string state = item.Text("state");
                city.State = map.States.FindIndex(each => each.Id == state);
                if (city.State < 0) item.Problem("state", "names \"" + state + "\", which is not one of the states");
                else map.States[city.State].Cities.Add(map.Cities.Count);
                if (city.Region < 0) item.Problem("region", "names \"" + region + "\", which is not one of the regions");
                foreach (FieldReader part in item.Items("neighborhoods", MapSettings.PerCity, MapSettings.PerCity))
                {
                    string character = part.Text("character");
                    var place = new Neighborhood { Index = map.Neighborhoods.Count, Name = part.Text("name"), City = map.Cities.Count, Character = map.Characters.FindIndex(each => each.Id == character) };
                    if (place.Character < 0) part.Problem("character", "names \"" + character + "\", which is not one of the characters");
                    if (part.Has("shore"))
                    {
                        string shore = part.Text("shore");
                        place.Shore = map.Shores.FindIndex(each => each.Id == shore);
                        if (place.Shore < 0) part.Problem("shore", "names \"" + shore + "\", which is not one of the shores");
                    }
                    part.RejectUnknownFields();
                    map.Neighborhoods.Add(place);
                }
                item.RejectUnknownFields();
                map.Cities.Add(city);
            }
            string home = file.Text("home_city");
            map.HomeCity = Math.Max(0, map.FindCity(home));
            if (map.FindCity(home) < 0) file.Problem("home_city", "names \"" + home + "\", which is not one of the cities");
            foreach (State state in map.States) if (state.Cities.Count == 0) file.Problem("cities", "has none in " + state.Name);
            map.Streets.AddRange(file.Texts("streets"));
            map.Owners.AddRange(file.Texts("owners"));
            if (map.Streets.Count < 10) file.Problem("streets", "needs at least 10 names");
            if (map.Owners.Count < 10) file.Problem("owners", "needs at least 10 names");
            file.RejectUnknownFields();
            return map;
        }

        private static void ReadStates(IPackFiles files, string name, MapSettings map, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return;
            var ids = new List<string>();
            foreach (FieldReader item in file.Items("states", 1, 100))
            {
                var state = new State { Id = item.Text("id"), Name = item.Text("name"), IncomeTax = item.Rate("income_tax", 0m, 0.15m), PropertyTax = item.Rate("property_tax", 0m, 0.05m), ByRoad = item.Flag("by_road") };
                if (state.Id.Length != 2) item.Problem("id", "must be two letters");
                else if (ids.Contains(state.Id)) item.Problem("id", "is used twice");
                ids.Add(state.Id);
                foreach (FieldReader piece in item.Items("land", 1, 50))
                {
                    var points = new List<int>(piece.WholeNumbers("points", 6, 4_000, 0, Widest, rising: false));
                    if (points.Count % 2 != 0) piece.Problem("points", "must come in pairs");
                    piece.RejectUnknownFields();
                    state.Land.Add(points);
                }
                item.RejectUnknownFields();
                map.States.Add(state);
            }
            file.RejectUnknownFields();
        }

        private static void ReadMortgages(FieldReader file, MortgageTerms terms)
        {
            FieldReader? item = file.Section("mortgages");
            if (item == null) return;
            terms.Spread = item.Rate("spread", 0m, 0.10m);
            terms.LetExtra = item.Rate("let_extra", 0m, 0.05m);
            terms.ScoreShare = item.Rate("score_share", 0m, 1m);
            terms.Fee = item.Rate("fee", 0m, 0.05m);
            terms.MostOfIncome = item.Rate("most_of_income", 0.10m, 0.80m);
            terms.RentCover = item.Rate("rent_cover", 1m, 3m);
            terms.Years.AddRange(item.WholeNumbers("years", 1, 6, 5, 40));
            foreach (int share in item.WholeNumbers("home_share_percent", CreditBands, CreditBands, 0, 97)) terms.HomeShare.Add(Fix.Ratio(share, 100));
            foreach (int share in item.WholeNumbers("let_share_percent", CreditBands, CreditBands, 0, 90)) terms.LetShare.Add(Fix.Ratio(share, 100));
            item.RejectUnknownFields();
        }

        private static void ReadShores(FieldReader file, MapSettings map)
        {
            var ids = new HashSet<string>();
            foreach (FieldReader item in file.Items("shores", 1, 20))
            {
                var shore = new Shore { Id = item.NewId("id", ids), Name = item.Text("name"), About = item.Text("about"), Street = item.Text("street") };
                FieldReader? mix = item.Section("mix");
                if (mix != null)
                {
                    int total = 0;
                    foreach (BuildingKind kind in map.Buildings) total += Add(mix, kind, !kind.IsCountry, shore.Mix) * (kind.LeastCity == Fix.Zero ? 1 : 0);
                    shore.Mix.Add(Weight(mix, Land));
                    if (total == 0) item.Problem("mix", "has no buildings that every city can have");
                    mix.RejectUnknownFields();
                }
                item.RejectUnknownFields();
                map.Shores.Add(shore);
            }
            foreach ((string name, SeaView view) in new[] { ("oceanfront", map.Oceanfront), ("near_ocean", map.NearOcean) })
            {
                FieldReader? item = file.Section(name);
                if (item == null) continue;
                view.Price = item.Rate("price", 1m, 3m);
                view.Rent = item.Rate("rent", 1m, 3m);
                view.Insurance = item.Rate("insurance", 1m, 5m);
                view.Comfort = item.WholeNumber("comfort", 0, 10);
                item.RejectUnknownFields();
            }
        }

        private static void ReadPaints(FieldReader file, PaintShop shop)
        {
            FieldReader? item = file.Section("paints");
            if (item == null) return;
            shop.Days = item.WholeNumber("days", 1, 60);
            shop.WallCost = item.Amount("wall_cost", 0m, 100m);
            shop.RoofCost = item.Amount("roof_cost", 0m, 100m);
            shop.DoorCost = item.Amount("door_cost", 0m, 100m);
            foreach ((string list, List<PaintColor> colors) in new[] { ("walls", shop.Walls), ("roofs", shop.Roofs), ("doors", shop.Doors) })
            {
                foreach (FieldReader each in item.Items(list, 1, 99))
                {
                    var color = new PaintColor { Name = each.Text("name"), Color = each.Text("color") };
                    if (color.Color.Length != 6 || !int.TryParse(color.Color, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out _)) each.Problem("color", "must be six letters and digits, such as a94f33");
                    each.RejectUnknownFields();
                    colors.Add(color);
                }
            }
            item.RejectUnknownFields();
        }

        private static int Weight(FieldReader mix, string id) => mix.Has(id) ? mix.WholeNumber(id, 0, 1_000) : 0;

        /// <summary>Reads how common a building is. Luxury buildings belong on grand streets, ranches on country roads, beach buildings on the beach and all others on none of them, so anything else is left over as an unknown field.</summary>
        private static int Add(FieldReader mix, BuildingKind kind, bool belongs, List<int> weights)
        {
            int weight = belongs ? Weight(mix, kind.Id) : 0;
            weights.Add(weight);
            return weight;
        }
    }
}
