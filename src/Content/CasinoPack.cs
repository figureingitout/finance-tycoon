using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Content
{
    /// <summary>Reads the casinos that players can visit, and makes sure that the house keeps its advantage.</summary>
    internal static class CasinoPack
    {
        public static CasinoSettings? Read(IPackFiles files, string name, MapSettings? map, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var all = new CasinoSettings { Youngest = file.WholeNumber("youngest", 18, 30) };
            var ids = new HashSet<string>();
            foreach (FieldReader item in file.Items("places", 1, 20))
            {
                var place = new CasinoPlace
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), Kind = item.Text("kind"), About = item.Text("about"),
                    Lowest = item.Amount("lowest", 1m, 1_000_000_000m), NoLimit = item.Has("no_limit") && item.Flag("no_limit"), Worth = item.Amount("worth", 0m, 10_000_000_000_000m),
                };
                if (!place.NoLimit) place.Highest = item.Amount("highest", 1m, 100_000_000_000m);
                if (!place.NoLimit && place.Highest < place.Lowest) item.Problem("highest", "is below lowest");
                if (item.Has("city"))
                {
                    string city = item.Text("city");
                    place.City = map?.Cities.FindIndex(one => one.Id == city) ?? -1;
                    if (map != null && place.City < 0) item.Problem("city", "names \"" + city + "\", which is not one of the cities");
                }
                item.RejectUnknownFields();
                all.Places.Add(place);
            }
            FieldReader? slots = file.Section("slots");
            if (slots != null)
            {
                all.SlotPart = slots.Rate("highest_part", 0.001m, 1m);
                var symbols = new HashSet<string>();
                foreach (FieldReader item in slots.Items("symbols", 3, 12))
                {
                    all.Symbols.Add(new SlotSymbol { Id = item.NewId("id", symbols), Name = item.Text("name"), Stops = item.WholeNumber("stops", 1, 50), Pays = item.WholeNumber("pays", 0, 1_000), Pair = item.Has("pair") ? item.WholeNumber("pair", 1, 100) : 0 });
                    item.RejectUnknownFields();
                }
                if (all.Symbols.Count > 0 && (all.SlotReturn < Fix.Ratio(80, 100) || all.SlotReturn > Fix.Ratio(98, 100)))
                    slots.Problem("symbols", "pay back " + all.SlotReturn.RoundTo(Fix.Ratio(1, 1_000)) + " of each dollar, but it must be from 0.8 to 0.98");
                slots.RejectUnknownFields();
            }
            if (file.Has("poker"))
            {
                var regulars = new HashSet<string>();
                foreach (FieldReader item in file.Items("poker", Poker.Seats, 40))
                {
                    all.Regulars.Add(new PokerRegular { Id = item.NewId("id", regulars), Name = item.Text("name"), About = item.Text("about"), Careful = item.WholeNumber("careful", -100, 200), Bold = item.WholeNumber("bold", 0, 1_000), Bluffs = item.WholeNumber("bluffs", 0, 500) });
                    item.RejectUnknownFields();
                }
            }
            file.RejectUnknownFields();
            return all;
        }
    }
}
