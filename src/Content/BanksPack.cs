using System.Collections.Generic;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;

namespace Tycoon.Content
{
    /// <summary>Reads and checks the rules for banks, what loans bring and cost, the sizes of banks and the listed ones.</summary>
    internal static class BanksPack
    {
        private static readonly string[] KindNames = { "mortgage", "personal", "business", "margin" };
        private const int Bands = 5;

        public static BanksSettings? Read(IPackFiles files, string name, GoodsSettings? goods, FirmsSettings? firms, LaunchesSettings? launches, CompaniesSettings? companies, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var banks = new BanksSettings();
            FieldReader? rules = file.Section("rules");
            if (rules != null)
            {
                banks.LowestCapital = rules.Rate("lowest_capital", 0.02m, 0.30m);
                banks.Buffer = rules.Rate("buffer", 0m, 0.10m);
                banks.Reserves = rules.Rate("reserves", 0m, 0.30m);
                banks.InsuredLimit = rules.Amount("insured_limit", 1_000, 1_000_000_000);
                banks.OwnerWeight = rules.Rate("owner_weight", 1m, 12.5m);
                banks.Premium = rules.Rate("premium", 0m, 0.01m);
                banks.WindowSpread = rules.Rate("window_spread", 0m, 0.10m);
                banks.DepositShare = rules.Rate("deposit_share", 0m, 1m);
                banks.Market = rules.Rate("market", 0.05m, 3m);
                rules.RejectUnknownFields();
            }

            List<FieldReader> loans = file.Items("loans", KindNames.Length, KindNames.Length);
            for (int i = 0; i < loans.Count; i++)
            {
                FieldReader item = loans[i];
                if (i < KindNames.Length && item.Text("kind") != KindNames[i]) item.Problem("kind", "must be \"" + KindNames[i] + "\", because the four kinds come in a fixed order");
                var terms = new LoanTerms
                {
                    Kind = (LoanKind)i, Name = item.Text("name"), About = item.Text("about"), Weight = item.Rate("weight", 0.05m, 12.5m), Months = item.WholeNumber("months", 1, 360), Care = item.Rate("care", 0m, 0.10m),
                    Fee = item.Rate("fee", 0m, 0.10m), Cyclicality = item.WholeNumber("cyclicality", 0, 200), Demand = item.Rate("demand", 0m, 2m), IsFixed = item.Flag("fixed"), IsLong = item.Flag("long"),
                };
                terms.Spreads.AddRange(Falling(item, "spreads", 0.50m));
                terms.Losses.AddRange(Falling(item, "losses", 0.50m));
                item.RejectUnknownFields();
                banks.Loans.Add(terms);
            }

            var ids = new HashSet<string>();
            foreach (FieldReader item in file.Items("sizes", 1, 6))
            {
                var size = new BankSize
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), About = item.Text("about"), Capital = item.Amount("capital", 100_000, 1_000_000_000_000), Fee = item.Amount("fee", 0, 1_000_000_000), ReviewDays = item.WholeNumber("review_days", 1, 1_000),
                    Setup = item.Amount("setup", 0, 100_000_000_000), HeadOffice = item.Amount("head_office", 0, 100_000_000_000), BranchPrice = item.Amount("branch_price", 1_000, 10_000_000_000), BranchCost = item.Amount("branch_cost", 1_000, 10_000_000_000),
                    BranchDeposits = item.Amount("branch_deposits", 1_000, 100_000_000_000), MostBranches = item.WholeNumber("most_branches", 1, 100_000), OneRegion = item.Flag("one_region"), Uninsured = item.Rate("uninsured", 0m, 0.90m),
                    ManagerPay = item.Amount("manager_pay", 1_000, 1_000_000_000), Count = item.WholeNumber("count", 0, 40),
                };
                List<int> start = item.WholeNumbers("start_branches", 2, 2, 1, 100_000);
                if (start.Count == 2)
                {
                    size.FewestBranches = start[0];
                    size.MostAtStart = start[1];
                    if (start[1] > size.MostBranches) item.Problem("start_branches", "is above most_branches");
                }
                if (banks.Sizes.Count > 0 && size.Capital <= banks.Sizes[banks.Sizes.Count - 1].Capital) item.Problem("capital", "must rise from one size to the next");
                item.RejectUnknownFields();
                banks.Sizes.Add(size);
            }

            foreach (FieldReader item in file.Items("listed", 0, 20))
            {
                var listed = new ListedBank { Company = item.Text("company"), Size = item.Text("size"), Branches = item.WholeNumber("branches", 1, 100_000) };
                CompanySettings? company = companies?.Companies.Find(other => other.Id == listed.Company);
                if (companies != null && company == null) item.Problem("company", "is \"" + listed.Company + "\", which is not a listed company");
                listed.Name = company?.Name ?? listed.Company;
                if (banks.FindSize(listed.Size) == null) item.Problem("size", "is \"" + listed.Size + "\", which is not one of the sizes");
                item.RejectUnknownFields();
                banks.Listed.Add(listed);
            }
            file.RejectUnknownFields();
            if (goods == null || firms == null || launches == null) return null;
            foreach (RegionSettings region in goods.Regions)
            {
                banks.Regions.Add(region.Name);
                banks.RegionIds.Add(region.Id);
                banks.RegionShares.Add(region.Buyers);
            }
            banks.Fronts.AddRange(launches.Fronts);
            banks.Backs.AddRange(launches.Backs);
            banks.People.AddRange(firms.ManagerNames);
            return banks;
        }

        /// <summary>One number for each band of credit score, from the weakest. None may be above the one before.</summary>
        private static List<Fix> Falling(FieldReader item, string field, decimal most)
        {
            List<Fix> found = item.Rates(field, Bands, 0m, most);
            for (int i = 1; i < found.Count; i++) if (found[i] > found[i - 1]) item.Problem(field, "must fall from the weakest band to the best");
            return found;
        }
    }
}
