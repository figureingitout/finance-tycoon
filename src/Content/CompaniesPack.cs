using System.Collections.Generic;
using System.Text.RegularExpressions;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;

namespace Tycoon.Content
{
    /// <summary>Reads and checks an era's listed companies.</summary>
    internal static class CompaniesPack
    {
        private const decimal Most = 20_000_000_000_000m;

        internal static readonly Dictionary<string, Sector> Sectors = new Dictionary<string, Sector>
        {
            ["technology"] = Sector.Technology,
            ["communication"] = Sector.Communication,
            ["consumer_discretionary"] = Sector.ConsumerDiscretionary,
            ["consumer_staples"] = Sector.ConsumerStaples,
            ["energy"] = Sector.Energy,
            ["financials"] = Sector.Financials,
            ["health_care"] = Sector.HealthCare,
            ["industrials"] = Sector.Industrials,
            ["materials"] = Sector.Materials,
            ["real_estate"] = Sector.RealEstate,
            ["utilities"] = Sector.Utilities,
        };

        internal static Sector SectorOf(FieldReader item)
        {
            string name = item.Text("sector");
            if (Sectors.TryGetValue(name, out Sector sector)) return sector;
            if (name.Length > 0) item.Problem("sector", "must be one of: " + string.Join(", ", Sectors.Keys));
            return Sector.Technology;
        }

        internal static Sector? SectorNamed(string name) => Sectors.TryGetValue(name, out Sector sector) ? sector : (Sector?)null;

        public static CompaniesSettings? Read(IPackFiles files, string name, GoodsSettings? goods, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var all = new CompaniesSettings { SharePremium = file.Rate("share_premium", 0.005m, 0.15m) };
            var ids = new HashSet<string>();
            var names = new HashSet<string>();
            var tickers = new HashSet<string>();
            foreach (FieldReader item in file.Items("companies", 1, 500))
            {
                var c = new CompanySettings { Id = item.NewId("id", ids), Name = item.Text("name"), Ticker = item.Text("ticker"), Business = item.Text("business") };
                if (c.Name.Length > 0 && !names.Add(c.Name)) item.Problem("name", "is already used above");
                if (c.Ticker.Length > 0 && !Regex.IsMatch(c.Ticker, "^[A-Z]{1,5}$")) item.Problem("ticker", "must be 1 to 5 capital letters");
                else if (c.Ticker.Length > 0 && !tickers.Add(c.Ticker)) item.Problem("ticker", "is already used above");
                c.Sector = SectorOf(item);

                Money price = item.Amount("price", 0.01m, 100_000m);
                c.Price = price.Cents * 100;
                c.Shares = item.Amount("shares", 1_000_000m, 100_000_000_000m).Cents / 100;
                c.Revenue = item.Amount("revenue", 1_000_000m, Most);
                FieldReader? costs = item.Section("costs");
                if (costs != null)
                {
                    c.Materials = costs.Rate("materials", 0m, 1m);
                    c.Wages = costs.Rate("wages", 0.01m, 1m);
                    c.Research = costs.Rate("research", 0m, 1m);
                    c.Selling = costs.Rate("selling", 0m, 1m);
                    c.Depreciation = costs.Rate("depreciation", 0m, 1m);
                    if (c.NormalMargin < Fix.Ratio(1, 100)) costs.Problem("wages", "and the other costs must leave at least 0.01 of each dollar as normal profit");
                    costs.RejectUnknownFields();
                }
                if (goods != null)
                {
                    foreach (GoodShare use in GoodsPack.Shares(item, "uses", goods, 0.90m)) c.Uses.Add(new GoodUse(use.Good, use.Share));
                    foreach (GoodShare made in GoodsPack.Shares(item, "makes", goods, 1m)) c.Makes.Add(new GoodUse(made.Good, made.Share));
                    ReadCarries(item, goods.Freight, c);
                    Money materials = c.Revenue * (c.Materials * c.OtherBusiness);
                    foreach (GoodUse use in c.Uses) goods.Goods[use.Good].CompanyUse += materials * use.Share;
                }
                c.MarginGap = item.Rate("margin_gap", -5m, 1m);
                c.ExtraGrowth = item.Rate("extra_growth", -0.20m, 0.40m);
                c.Payout = item.Rate("payout", 0m, 1m);
                c.Cash = item.Amount("cash", 0, Most);
                c.Debt = item.Amount("debt", 0, Most);
                c.Property = item.Amount("property", 0, Most);
                c.WorkingCapital = item.Amount("working_capital", 0, Most);
                c.Cyclicality = item.Rate("cyclicality", 0m, 4m);
                c.Risk = item.Rate("risk", 0.1m, 4m);
                c.Beta = item.Rate("beta", 0.1m, 4m);
                if (item.Has("hype")) c.Hype = item.Rate("hype", 0m, 6m);
                item.RejectUnknownFields();
                all.Companies.Add(c);
            }
            file.RejectUnknownFields();
            if (goods != null)
            {
                foreach (FreightWay way in goods.Freight.Ways) if (!ids.Contains(way.Carrier)) file.Problem("companies", "has no \"" + way.Carrier + "\", which carries goods by " + way.Id);
                if (!ids.Contains(goods.Freight.Keeper)) file.Problem("companies", "has no \"" + goods.Freight.Keeper + "\", which keeps goods");
            }
            return all;
        }

        /// <summary>Such as { "rail": 0.3 } or { "storage": 0.3 }.</summary>
        private static void ReadCarries(FieldReader item, FreightSettings freight, CompanySettings company)
        {
            FieldReader? group = item.Has("carries") ? item.Section("carries") : null;
            if (group == null) return;
            foreach (string id in group.Names())
            {
                int way = id == "storage" ? freight.Ways.Count : freight.Find(id);
                Fix share = group.Rate(id, 0.0001m, 1m);
                if (way < 0) group.Problem(id, "is not one of the ways to carry goods, or storage");
                else company.Carries.Add(new GoodUse(way, share));
            }
        }
    }
}
