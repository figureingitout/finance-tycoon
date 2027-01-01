using System.Collections.Generic;
using System.Text.RegularExpressions;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;

namespace Tycoon.Content
{
    /// <summary>Reads and checks an era's funds and bonds.</summary>
    internal static class AssetsPack
    {
        private static readonly Dictionary<string, FundKind> Kinds = new Dictionary<string, FundKind>
        {
            ["shares"] = FundKind.Shares,
            ["government_bonds"] = FundKind.GovernmentBonds,
            ["company_bonds"] = FundKind.CompanyBonds,
            ["gold"] = FundKind.Gold,
        };

        public static AssetsSettings? Read(IPackFiles files, string name, CompaniesSettings? companies, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var assets = new AssetsSettings { GoldSwing = file.Rate("gold_swing", 0m, 0.60m) };
            var ids = new HashSet<string>();
            var names = new HashSet<string>();
            var tickers = new HashSet<string>();
            if (companies != null)
            {
                foreach (CompanySettings company in companies.Companies)
                {
                    ids.Add(company.Id);
                    names.Add(company.Name);
                    tickers.Add(company.Ticker);
                }
            }

            foreach (FieldReader item in file.Items("funds", 1, 100))
            {
                var fund = new FundSettings { Id = item.NewId("id", ids), Name = NewName(item, names), Ticker = NewTicker(item, tickers), About = item.Text("about") };
                string kind = item.Text("kind");
                if (kind.Length > 0 && !Kinds.TryGetValue(kind, out fund.Kind)) item.Problem("kind", "must be one of: " + string.Join(", ", Kinds.Keys));
                fund.Fee = item.Rate("fee", 0m, 0.03m);
                fund.Price = item.Amount("price", 10m, 1_000m).Cents * 100;
                fund.Units = item.Amount("units", 1_000_000m, 100_000_000_000m).Cents / 100;
                if (item.Has("multiple"))
                {
                    fund.Multiple = item.WholeNumber("multiple", -3, 3);
                    if (fund.Multiple == 0 || fund.Kind != FundKind.Shares) item.Problem("multiple", "must be -3 to 3 without 0, and only a fund of shares can have it");
                }
                if (fund.Kind == FundKind.Shares) ReadShares(item, fund, companies);
                else if (fund.Kind != FundKind.Gold && fund.Kind != 0) fund.Reach = item.Rate("reach", 1m, 30m);
                item.RejectUnknownFields();
                assets.Funds.Add(fund);
            }

            foreach (FieldReader item in file.Items("bonds", 1, 200))
            {
                var bond = new BondSettings { Id = item.NewId("id", ids), Name = NewName(item, names), Ticker = NewTicker(item, tickers) };
                if (item.Has("issuer"))
                {
                    bond.Issuer = item.Text("issuer");
                    if (companies != null && !companies.Companies.Exists(company => company.Id == bond.Issuer)) item.Problem("issuer", "is not a listed company");
                }
                bond.Years = item.WholeNumber("years", 1, 30);
                bond.MonthsOld = item.WholeNumber("months_old", 0, 359);
                if (bond.MonthsOld >= bond.Years * 12 - 1) item.Problem("months_old", "must leave at least two months before the bond ends");
                bond.Amount = item.Amount("amount", 1_000_000m, 10_000_000_000_000m);
                item.RejectUnknownFields();
                assets.Bonds.Add(bond);
            }
            if (file.Has("managers"))
            {
                foreach (FieldReader item in file.Items("managers", 1, 1))
                {
                    assets.Makers = new MakerRules
                    {
                        Setup = item.Amount("setup", 0m, 10_000_000m), Launch = item.Amount("launch", 0m, 10_000_000m), LeastSeed = item.Amount("least_seed", 1_000m, 1_000_000_000m),
                        Staff = item.Amount("staff", 0m, 1_000_000m), StaffEach = item.Amount("staff_each", 0m, 1_000_000m), StaffPart = item.Rate("staff_part", 0m, 0.01m),
                        MostFee = item.Rate("most_fee", 0.001m, 0.05m), UsualFee = item.Rate("usual_fee", 0m, 0.05m), FirstBuyers = item.Amount("first_buyers", 0m, 1_000_000_000m),
                        MostComes = item.Rate("most_comes", 0m, 1m), MostGoes = item.Rate("most_goes", 0m, 1m), MostOfCompany = item.Rate("most_of_company", 0.001m, 0.25m),
                        MostFunds = item.WholeNumber("most_funds", 1, 50), MostEver = item.WholeNumber("most_ever", 1, 1000), YearsPaid = item.Rate("years_paid", 0m, 50m),
                    };
                    item.RejectUnknownFields();
                }
            }
            file.RejectUnknownFields();
            return assets;
        }

        private static void ReadShares(FieldReader item, FundSettings fund, CompaniesSettings? companies)
        {
            if (item.Has("sectors"))
            {
                foreach (string sector in item.Texts("sectors"))
                {
                    if (CompaniesPack.Sectors.TryGetValue(sector, out Sector found)) fund.Sectors.Add(found);
                    else item.Problem("sectors", "must be from: " + string.Join(", ", CompaniesPack.Sectors.Keys));
                }
            }
            if (item.Has("largest")) fund.Largest = item.WholeNumber("largest", 1, 500);
            if (item.Has("most_in_one")) fund.MostInOne = item.Rate("most_in_one", 0.05m, 1m);
            fund.NewsWorthy = item.Has("news") && item.Flag("news");
            if (companies != null && !companies.Companies.Exists(company => fund.Sectors.Count == 0 || fund.Sectors.Contains(company.Sector)))
                item.Problem("sectors", "leave no company in the fund");
        }

        private static string NewName(FieldReader item, HashSet<string> names)
        {
            string name = item.Text("name");
            if (name.Length > 0 && !names.Add(name)) item.Problem("name", "is already used above");
            return name;
        }

        private static string NewTicker(FieldReader item, HashSet<string> tickers)
        {
            string ticker = item.Text("ticker");
            if (ticker.Length > 0 && !Regex.IsMatch(ticker, "^[A-Z][A-Z0-9]{0,5}$")) item.Problem("ticker", "must be 1 to 6 capital letters or numbers, starting with a letter");
            else if (ticker.Length > 0 && !tickers.Add(ticker)) item.Problem("ticker", "is already used above");
            return ticker;
        }
    }
}
