using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;

namespace Tycoon.Content
{
    /// <summary>Reads the ranch land outside the cities and the animals that graze there, and adds it to the map.</summary>
    internal static class CountryPack
    {
        private static readonly string[] Looks = { "green", "prairie", "dry" };

        public static void Read(IPackFiles files, string name, MapSettings map, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return;
            var country = new CountrySettings
            {
                Character = map.Characters.Count, Name = file.Text("name"), TaxedPart = file.Rate("taxed_part", 0m, 1m), Hay = file.Amount("hay", 1m, 100_000m), Hauling = file.Rate("hauling", 0m, 0.2m), MarketFee = file.Rate("market_fee", 0m, 0.3m),
            };
            var character = new Character { Id = "country", About = file.Text("about"), RoomToBuild = Fix.One, IsRange = true };
            Fix home = file.Rate("home_level", 0.1m, 10m);
            for (int i = 0; i < map.Uses.Count; i++) character.Levels.Add(home);
            FieldReader? mix = file.Section("mix");
            if (mix != null)
            {
                int total = 0;
                foreach (BuildingKind kind in map.Buildings)
                {
                    int weight = mix.Has(kind.Id) ? mix.WholeNumber(kind.Id, 0, 1_000) : 0;
                    if (weight > 0 && (kind.Use != 0 || kind.Units != 1)) mix.Problem(kind.Id, "is no house for one family, and nothing else stands on ranch land");
                    character.Mix.Add(weight);
                    total += weight;
                }
                character.Mix.Add(mix.WholeNumber("land", 0, 1_000));
                if (total == 0) file.Problem("mix", "has no buildings");
                mix.RejectUnknownFields();
            }
            var ids = new HashSet<string>();
            foreach (FieldReader item in file.Items("livestock", 1, 20))
            {
                var kind = new LivestockKind
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), One = item.Text("one"), Many = item.Text("many"), Young = item.Text("young"), Youngs = item.Text("youngs"), About = item.Text("about"),
                    Price = item.Amount("price", 1m, 1_000_000m), YoungPrice = item.Amount("young_price", 1m, 1_000_000m), Born = item.Rate("born", 0m, 5m), Keep = item.Amount("keep", 1m, 100_000m), Room = item.Rate("room", 0.01m, 5m), Swing = item.Rate("swing", 0m, 0.5m),
                };
                kind.Looks.AddRange(item.Texts("looks"));
                if (kind.Looks.Count == 0) item.Problem("looks", "must name at least one picture");
                if (kind.YoungPrice > kind.Price) item.Problem("young_price", "is above the price of a grown one");

                // Buying, waiting and selling again must not be a way to print money on land that costs nothing.
                if (kind.YoungPrice * kind.Born > kind.Keep + kind.Price) item.Problem("born", "brings in more in a year than the animal and its keep cost");
                item.RejectUnknownFields();
                country.Livestock.Add(kind);
            }
            foreach (State _ in map.States) country.States.Add(new StateLand());
            var known = new HashSet<string>();
            foreach (FieldReader item in file.Items("states", 1, 100))
            {
                string id = item.Text("id"), look = item.Text("look");
                int at = map.States.FindIndex(state => state.Id == id);
                var land = new StateLand { Acre = item.Amount("acre", 10m, 1_000_000m), AcresPerCow = item.Rate("acres_per_cow", 0.5m, 200m), Look = (LandLook)System.Array.IndexOf(Looks, look) };
                if (at < 0) item.Problem("id", "names \"" + id + "\", which is not one of the states");
                else country.States[at] = land;
                if (!known.Add(id)) item.Problem("id", "is used twice");
                if (land.Look < 0) item.Problem("look", "must be one of " + string.Join(", ", Looks));
                item.RejectUnknownFields();
            }
            if (known.Count != map.States.Count) file.Problem("states", "must have every state once");
            file.RejectUnknownFields();
            map.Characters.Add(character);
            map.Country = country;
            for (int city = 0; city < map.Cities.Count; city++) map.Neighborhoods.Add(new Neighborhood { Index = map.Neighborhoods.Count, Name = country.Name, City = city, Character = country.Character });
        }
    }
}
