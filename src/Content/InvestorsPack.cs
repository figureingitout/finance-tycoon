using System.Collections.Generic;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Core;

namespace Tycoon.Content
{
    /// <summary>Reads the kinds of private investors and the hedge funds.</summary>
    internal static class InvestorsPack
    {
        private const int WholeShare = 1000;

        public static InvestorsSettings? Read(IPackFiles files, string name, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var all = new InvestorsSettings { People = file.WholeNumber("people", 1, 50_000) };
            var ids = new HashSet<string>();
            int shares = 0;
            foreach (FieldReader item in file.Items("kinds", 1, 20))
            {
                var kind = new InvestorStyle
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), About = item.Text("about"), Share = item.WholeNumber("share", 1, WholeShare),
                    Least = item.Amount("least", 1m, 1_000_000_000m), Most = item.Amount("most", 1m, 100_000_000_000m), Saves = item.Rate("saves", 0m, 1m),
                    Soonest = item.WholeNumber("soonest", 1, 10_000), Latest = item.WholeNumber("latest", 1, 10_000), Compares = item.WholeNumber("compares", 1, 200),
                    Trend = item.Rate("trend", 0m, 20m), Today = item.Rate("today", 0m, 20m), Talk = item.Rate("talk", 0m, 20m), Cheap = item.Rate("cheap", 0m, 20m), Pays = item.Rate("pays", 0m, 20m),
                    Whim = item.Rate("whim", 0.001m, 20m), Part = item.Rate("part", 0.01m, 1m), GivesUp = item.Rate("gives_up", 0m, 1m), TakesGain = item.Rate("takes_gain", 0m, 100m), TooDear = item.Rate("too_dear", 0m, 10m),
                };
                if (kind.Most < kind.Least) item.Problem("most", "must not be less than least");
                if (kind.Latest < kind.Soonest) item.Problem("latest", "must not be before soonest");
                item.RejectUnknownFields();
                shares += kind.Share;
                all.Kinds.Add(kind);
            }
            if (shares != WholeShare) file.Problem("kinds", "must have shares that add up to " + WholeShare);
            ids.Clear();
            foreach (FieldReader item in file.Items("fund_styles", 1, 20))
            {
                var style = new FundStyle
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), About = item.Text("about"), Buys = item.Flag("buys"), Shorts = item.Flag("shorts"),
                    Cheap = item.Rate("cheap", 0m, 20m), Trend = item.Rate("trend", 0m, 20m), Talk = item.Rate("talk", 0m, 20m), Weak = item.Rate("weak", 0m, 1m), Error = item.Rate("error", 0m, 1m),
                    Bets = item.WholeNumber("bets", 1, 40), Borrows = item.Rate("borrows", 0.1m, 3m), Shortest = item.WholeNumber("shortest", 1, 1000), Longest = item.WholeNumber("longest", 1, 3000), GivesUp = item.Rate("gives_up", 0.01m, 1m),
                };
                if (!style.Buys && !style.Shorts) item.Problem("buys", "must be true if shorts is not");
                if (style.Longest < style.Shortest) item.Problem("longest", "must not be before shortest");
                item.RejectUnknownFields();
                all.Styles.Add(style);
            }
            var names = new HashSet<string>();
            foreach (FieldReader item in file.Items("funds", 1, 100))
            {
                string id = item.Text("style"), called = item.Text("name");
                int style = all.Styles.FindIndex(one => one.Id == id);
                if (style < 0) item.Problem("style", "is not one of fund_styles");
                if (!names.Add(called)) item.Problem("name", "is there twice");
                all.Funds.Add(new FundSettings { Name = called, Style = style, Size = item.Amount("size", 1_000_000m, 1_000_000_000_000m) });
                item.RejectUnknownFields();
            }
            foreach (string later in file.Texts("later_funds"))
            {
                if (!names.Add(later)) file.Problem("later_funds", "has " + later + " twice");
                all.Later.Add(later);
            }
            file.RejectUnknownFields();
            return all;
        }
    }
}
