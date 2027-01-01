using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;

namespace Tycoon.Content
{
    /// <summary>Reads and checks the kinds of private business that people can buy and run.</summary>
    internal static class FirmsPack
    {
        public static FirmsSettings? Read(IPackFiles files, string name, GoodsSettings goods, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var all = new FirmsSettings { Others = file.WholeNumber("others", 1, 500), ForSale = file.WholeNumber("for_sale", 1, 100), ManagerPay = file.Amount("manager_pay", 1, 10_000_000) };
            if (all.ForSale > all.Others) file.Problem("for_sale", "is above others");
            all.NameStarts.AddRange(file.Texts("name_starts"));
            all.ManagerNames.AddRange(file.Texts("manager_names"));
            var ids = new HashSet<string>();
            bool cheap = false;
            foreach (FieldReader item in file.Items("kinds", 1, 100))
            {
                var kind = new FirmKind { Id = item.NewId("id", ids), Name = item.Text("name"), About = item.Text("about"), Product = item.Text("product"), Site = item.Text("site") };
                kind.Sector = CompaniesPack.SectorOf(item);
                if (item.Has("good"))
                {
                    string good = item.Text("good");
                    kind.Good = goods.Find(good);
                    if (kind.Good < 0) item.Problem("good", "names \"" + good + "\", which is not one of the goods");
                    else
                    {
                        kind.Price = goods.Goods[kind.Good].Price;
                        kind.Market = goods.Goods[kind.Good].YearlySales;
                    }
                }
                else
                {
                    if (item.Has("carries_by"))
                    {
                        string way = item.Text("carries_by");
                        kind.Way = goods.Freight.Find(way);
                        kind.Stores = way == "storage";
                        if (kind.Way < 0 && !kind.Stores) item.Problem("carries_by", "names \"" + way + "\", which is not one of the ways to carry goods, or storage");
                    }
                    kind.Price = item.Amount("price", 0.10m, 1_000_000m);
                    kind.Market = item.Amount("market", 1_000_000_000m, 10_000_000_000_000m);
                }
                if (item.Has("space")) kind.Space = item.Text("space");
                if (item.Has("smallest_job"))
                {
                    kind.Builds = true;
                    kind.SmallestJob = item.WholeNumber("smallest_job", 1, 10_000_000);
                    kind.LargestJob = item.WholeNumber("largest_job", kind.SmallestJob, 10_000_000);
                }
                kind.SiteSales = item.Amount("site_sales", 1_000m, 1_000_000_000_000m);
                kind.SiteCost = item.Amount("site_cost", 1_000m, 1_000_000_000_000m);
                kind.DaysToOpen = item.WholeNumber("days_to_open", 1, 2_000);
                kind.EquipmentYears = item.WholeNumber("equipment_years", 1, 100);
                kind.Staff = item.WholeNumber("staff", 0, 400_000);
                kind.YearlyPay = item.Amount("yearly_pay", 1_000m, 1_000_000m);
                kind.Inputs.AddRange(GoodsPack.Shares(item, "inputs", goods, 0.90m));
                kind.OtherMaterials = item.Rate("other_materials", 0m, 0.90m);
                kind.Rent = item.Rate("rent", 0m, 0.90m);
                kind.Elasticity = item.Rate("elasticity", 1.1m, 7m);
                kind.Cyclicality = item.Rate("cyclicality", 0m, 4m);
                kind.BossHours = item.WholeNumber("boss_hours", 5, 60);
                kind.MostSites = item.WholeNumber("most_sites", 1, 200);
                kind.Weight = item.WholeNumber("weight", 0, 1_000);
                if (item.Has("gambling")) kind.Gambling = item.Rate("gambling", 0.05m, 0.95m);
                kind.NameEndings.AddRange(item.Texts("name_endings"));
                Fix margin = Margin(kind);
                if (kind.SiteSales > Money.Zero && (margin < Fix.Ratio(1, 100) || margin > Fix.Ratio(40, 100)))
                    item.Problem("site_sales", "leaves a profit of " + margin.RoundTo(Fix.Ratio(1, 1_000)) + " of each dollar before a manager, but it must be from 0.01 to 0.4");
                cheap |= kind.SiteCost <= Money.FromUnits(FirmEngine.SmallSite);
                item.RejectUnknownFields();
                all.Kinds.Add(kind);
            }
            Fix shares = Fix.Zero;
            foreach (FieldReader item in file.Items("build_stages", 1, 12))
            {
                var stage = new BuildStage { Name = item.Text("name"), Share = item.Rate("share", 0.01m, 1m) };
                foreach (string good in item.Has("uses") ? item.Texts("uses") : new List<string>())
                {
                    int index = goods.Find(good);
                    if (index < 0) item.Problem("uses", "names \"" + good + "\", which is not one of the goods");
                    else stage.Uses.Add(index);
                }
                shares += stage.Share;
                item.RejectUnknownFields();
                all.Stages.Add(stage);
            }
            if (shares != Fix.One) file.Problem("build_stages", "have shares that add up to " + shares + ", not 1");
            if (!cheap) file.Problem("kinds", "needs at least one with a site_cost of " + FirmEngine.SmallSite + " or less, so that beginners can own something");
            file.RejectUnknownFields();
            return all;
        }

        /// <summary>What is left of a dollar of sales at the usual pace, with usual marketing and research.</summary>
        private static Fix Margin(FirmKind kind)
        {
            if (kind.SiteSales <= Money.Zero) return Fix.Zero;
            Fix left = Fix.One - kind.OtherMaterials - kind.Rent - FirmPlan.Usual.Marketing - FirmPlan.Usual.Research;
            foreach (GoodShare input in kind.Inputs) left -= input.Share;
            left -= Fix.Ratio((kind.YearlyPay * Fix.FromInt(kind.Staff)).Cents, kind.SiteSales.Cents);
            return left - Fix.Ratio(kind.SiteCost.Cents / kind.EquipmentYears, kind.SiteSales.Cents);
        }
    }
}
