using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Content
{
    /// <summary>Reads the boats, cars, aircraft, watches, jewelry and art that money can buy.</summary>
    internal static class ThingsPack
    {
        private static readonly string[] Groups = { "boat", "car", "aircraft", "watch", "jewelry", "art" };

        public static ThingsSettings? Read(IPackFiles files, string name, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var all = new ThingsSettings();
            var ids = new HashSet<string>();
            var names = new HashSet<string>();
            foreach (FieldReader item in file.Items("things", 1, 200))
            {
                string group = item.Text("group");
                var kind = new ThingKind
                {
                    Id = item.NewId("id", ids), Group = (ThingGroup)(1 + System.Array.IndexOf(Groups, group)), Name = item.Text("name"), Kind = item.Text("kind"), About = item.Text("about"),
                    Price = item.Amount("price", 1_000m, 10_000_000_000_000m), OnlyOne = item.Has("only_one") && item.Flag("only_one"), Keep = item.Rate("keep", 0m, 1m), SellingFee = item.Rate("selling_fee", 0m, 0.5m), Comfort = Points(item, "comfort", 20),
                };
                if (kind.Group == 0) item.Problem("group", "must be one of " + string.Join(", ", Groups));
                if (!names.Add(kind.Name)) item.Problem("name", "is there twice");
                FieldReader? loses = item.Has("loses") ? item.Section("loses") : null, gains = item.Has("gains") ? item.Section("gains") : null;
                if ((loses == null) == (gains == null)) item.Problem("loses", "or gains must be there, and not both");
                if (loses != null)
                {
                    kind.LosesAtOnce = loses.Rate("at_once", 0m, 0.9m);
                    kind.LosesAYear = loses.Rate("a_year", 0.001m, 0.5m);
                    loses.RejectUnknownFields();
                }
                if (gains != null)
                {
                    kind.Growth = gains.Rate("a_year", -0.1m, 0.2m);
                    kind.Swing = gains.Rate("swing", 0m, 0.5m);
                    kind.Follows = gains.Rate("follows", 0m, 5m);
                    gains.RejectUnknownFields();
                }
                if (item.Has("party")) kind.Party = item.Amount("party", 1m, 1_000_000_000m);
                kind.PartyFame = Points(item, "party_fame", 30);
                if (kind.Party > Money.Zero != kind.PartyFame > 0) item.Problem("party", "and party_fame belong together");
                kind.Rest = Points(item, "rest", 50);
                kind.Present = Points(item, "present", 60);
                if (item.Has("miles"))
                {
                    kind.Miles = item.WholeNumber("miles", 50, 20_000);
                    kind.PerMile = item.Rate("per_mile", 0.1m, 1_000m);
                }
                item.RejectUnknownFields();
                all.Kinds.Add(kind);
            }
            file.RejectUnknownFields();
            return all;
        }

        private static int Points(FieldReader item, string field, int most) => item.Has(field) ? item.WholeNumber(field, 1, most) : 0;
    }
}
