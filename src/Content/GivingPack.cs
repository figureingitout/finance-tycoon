using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Content
{
    /// <summary>Reads the places that somebody can give to, and everything that can carry a name there.</summary>
    internal static class GivingPack
    {
        public static GivingSettings? Read(IPackFiles files, string name, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            const decimal most = 10_000_000_000_000m;
            var all = new GivingSettings
            {
                Least = file.Amount("least", 1m, 10_000m), PledgeFrom = file.Amount("pledge_from", 1m, most), PledgeYears = file.WholeNumber("pledge_years", 2, 20), PledgeWaits = file.WholeNumber("pledge_waits_days", 1, 300),
                NewsFrom = file.Amount("in_the_news_from", 1m, most),
            };
            var ids = new HashSet<string>();
            foreach (FieldReader item in file.Items("causes", 1, 30))
            {
                var cause = new CauseKind { Id = item.NewId("id", ids), Name = item.Text("name"), Place = item.Text("place"), Near = item.Text("near"), About = item.Text("about") };
                var gifts = new HashSet<string>();
                int buildings = 0, countries = 0;
                Money before = Money.Zero;
                foreach (FieldReader one in item.Items("gifts", 1, 20))
                {
                    var gift = new GiftKind
                    {
                        Id = one.NewId("id", gifts), Name = one.Text("name"), About = one.Text("about"), Sign = one.Text("sign"), Price = one.Amount("price", 1m, most), Days = one.WholeNumber("days", 1, 5_000),
                        Lasting = one.WholeNumber("lasting", 1, 90), Opening = one.Text("opening"), IsBuilding = one.Has("building") && one.Flag("building"), IsCountry = one.Has("country") && one.Flag("country"),
                    };
                    if (gift.Price <= before) one.Problem("price", "must be above the one before it");
                    before = gift.Price;
                    if (!gift.Opening.Contains("{sign}")) one.Problem("opening", "must say {sign}");
                    if (gift.IsBuilding && gift.IsCountry) one.Problem("building", "and country cannot both be true");
                    if (gift.IsBuilding) buildings++;
                    if (gift.IsCountry) countries++;
                    one.RejectUnknownFields();
                    cause.Gifts.Add(gift);
                }
                if (buildings > 1 || countries > 1) item.Problem("gifts", "can have only one building and one gift for the whole country");
                cause.Letters.AddRange(item.Texts("letters"));
                if (cause.Letters.Count == 0) item.Problem("letters", "must have at least one");
                item.RejectUnknownFields();
                all.Causes.Add(cause);
            }
            file.RejectUnknownFields();
            return all;
        }
    }
}
