using System.Collections.Generic;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;

namespace Tycoon.Content
{
    /// <summary>Reads the kinds of private investors and the hedge funds.</summary>
    internal static class InvestorsPack
    {
        private const int WholeShare = 1000;

        public static InvestorsSettings? Read(IPackFiles files, string name, CompaniesSettings? companies, List<PackProblem> problems)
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
                    Whim = item.Rate("whim", 0.001m, 20m), Part = item.Rate("part", 0.01m, 1m), GivesUp = item.Rate("gives_up", 0m, 1m), TakesGain = item.Rate("takes_gain", 0m, 100m), TooDear = item.Rate("too_dear", 0m, 10m), Wastes = item.Rate("wastes", 0m, 0.5m),
                };
                if (kind.Most < kind.Least) item.Problem("most", "must not be less than least");
                if (kind.Latest < kind.Soonest) item.Problem("latest", "must not be before soonest");
                item.RejectUnknownFields();
                shares += kind.Share;
                all.Kinds.Add(kind);
            }
            if (shares != WholeShare) file.Problem("kinds", "must have shares that add up to " + WholeShare);
            var owners = new HashSet<string>();
            if (file.Has("property")) foreach (FieldReader item in file.Items("property", 1, 20))
            {
                string id = item.Text("kind"), looks = item.Text("looks_for");
                var lots = new LotStyle
                {
                    Owns = item.Rate("owns", 0m, 1m), Most = item.WholeNumber("most", 1, 40), Least = item.Amount("least", 1_000m, 1_000_000_000m), Dearest = item.Amount("dearest", 1_000m, 100_000_000_000m),
                    TakesGain = item.Rate("takes_gain", 0m, 100m), Fears = item.Rate("fears", 0m, 1m), Years = item.WholeNumber("years", 1, 100),
                };
                if (looks == "home") lots.Looks = LotLook.Home;
                else if (looks == "hot") lots.Looks = LotLook.Hot;
                else if (looks == "cheap") lots.Looks = LotLook.Cheap;
                else if (looks == "rent") lots.Looks = LotLook.Rent;
                else item.Problem("looks_for", "must be home, hot, cheap or rent");
                if (lots.Dearest < lots.Least) item.Problem("dearest", "must not be less than least");
                if (!owners.Add(id)) item.Problem("kind", "is there twice");
                if (all.Kinds.Find(kind => kind.Id == id) is InvestorStyle style) style.Lots = lots;
                else item.Problem("kind", "has " + id + ", which is not a kind of investor");
                item.RejectUnknownFields();
            }
            var names = new HashSet<string>();
            foreach (FieldReader item in file.Items("funds", 1, 100))
            {
                Fix Maybe(string field, decimal low, decimal high) => item.Has(field) ? item.Rate(field, low, high) : Fix.Zero;
                bool Is(string field) => item.Has(field) && item.Flag(field);
                var fund = new FundSettings
                {
                    Name = item.Text("name"), Founder = item.Text("founder"), Kind = item.Text("kind"), About = item.Text("about"), Size = item.Amount("size", 1_000_000m, 1_000_000_000_000m),
                    Buys = item.Flag("buys"), Shorts = item.Flag("shorts"), Cheap = Maybe("cheap", 0m, 20m), Talk = Maybe("talk", 0m, 20m), Pays = Maybe("pays", 0m, 20m), Trend = Maybe("trend", -20m, 20m),
                    Weak = Maybe("weak", -1m, 1m), Copies = Maybe("copies", 0m, 20m), Economy = Maybe("economy", 0m, 20m), Waits = Is("waits"), Wild = Is("wild"),
                    Smallest = item.Has("smallest") ? item.Amount("smallest", 1m, 10_000_000_000_000m) : Money.Zero, Largest = item.Has("largest") ? item.Amount("largest", 1m, 10_000_000_000_000m) : Money.Zero,
                    DearestPrice = item.Has("dearest_price") ? item.Amount("dearest_price", 0.01m, 1_000_000m).Cents * 100 : 0,
                    Error = item.Rate("error", 0m, 1m), Bets = item.WholeNumber("bets", 1, 60), Borrows = item.Rate("borrows", 0.1m, 3m), Most = item.Rate("most", 0.001m, 0.2m), Every = item.WholeNumber("every", 1, 400), Buildings = item.Has("buildings") ? item.WholeNumber("buildings", 0, 60) : 0,
                    Shortest = item.WholeNumber("shortest", 1, 1000), Longest = item.WholeNumber("longest", 1, 3000), GivesUp = item.Rate("gives_up", 0.01m, 1m),
                };
                if (!names.Add(fund.Name)) item.Problem("name", "is there twice");
                if (!names.Add(fund.Founder)) item.Problem("founder", "is there twice");
                if (!fund.Buys && !fund.Shorts) item.Problem("buys", "must be true if shorts is not");
                if (fund.Longest < fund.Shortest) item.Problem("longest", "must not be before shortest");
                if (item.Has("sectors"))
                {
                    foreach (string id in item.Texts("sectors"))
                    {
                        if (CompaniesPack.Sectors.TryGetValue(id, out Sector sector)) fund.Sectors.Add(sector);
                        else item.Problem("sectors", "has " + id + ", which is not a kind of business");
                    }
                }
                if (item.Has("companies"))
                {
                    foreach (string id in item.Texts("companies"))
                    {
                        if (companies == null || companies.Companies.Exists(one => one.Id == id)) fund.Companies.Add(id);
                        else item.Problem("companies", "has " + id + ", which is not a company of this era");
                    }
                }
                item.RejectUnknownFields();
                all.Funds.Add(fund);
            }
            foreach (FieldReader item in file.Items("own", 1, 1))
            {
                all.Own = new OwnFundSettings
                {
                    LeastWorth = item.Amount("least_worth", 0m, 1_000_000_000_000m), LeastMoney = item.Amount("least_money", 1_000m, 1_000_000_000m), Setup = item.Amount("setup", 0m, 1_000_000_000m), Fee = item.Rate("fee", 0m, 0.1m), Cut = item.Rate("cut", 0m, 0.5m),
                    Staff = item.Amount("staff", 0m, 1_000_000m), StaffPart = item.Rate("staff_part", 0m, 0.05m), FirstClients = item.Amount("first_clients", 0m, 1_000_000_000m), MostComes = item.Rate("most_comes", 0m, 0.5m), MostGoes = item.Rate("most_goes", 0m, 1m),
                };
                item.RejectUnknownFields();
            }
            file.RejectUnknownFields();
            return all;
        }
    }
}
