using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;

namespace Tycoon.Content
{
    /// <summary>Reads and checks an era's goods: regions, groups, prices and recipes.</summary>
    internal static class GoodsPack
    {
        /// <summary>Makers need room for wages, machines and profit.</summary>
        private const decimal MostInputs = 0.90m;

        public static GoodsSettings? Read(IPackFiles files, string name, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            int before = problems.Count;
            var all = new GoodsSettings
            {
                InflationPush = file.Rate("inflation_push", 0m, 0.5m), ImportMarkup = file.Rate("import_markup", 0.01m, 1m), ExportDiscount = file.Rate("export_discount", 0.01m, 0.5m),
            };

            var ids = new HashSet<string>();
            Fix buyers = Fix.Zero;
            foreach (FieldReader item in file.Items("regions", 1, 12))
            {
                var region = new RegionSettings { Id = item.NewId("id", ids), Name = item.Text("name"), Buyers = item.Rate("buyers", 0.01m, 1m) };
                buyers += region.Buyers;
                item.RejectUnknownFields();
                all.Regions.Add(region);
            }
            if (all.Regions.Count > 0 && buyers != Fix.One) file.Problem("regions", "must have shares of buyers that add up to 1, not " + buyers);

            ids.Clear();
            foreach (FieldReader item in file.Items("groups", 1, 30))
            {
                all.Groups.Add(new GoodsGroup { Id = item.NewId("id", ids), Name = item.Text("name"), Trouble = item.Text("trouble") });
                item.RejectUnknownFields();
            }

            ids.Clear();
            List<FieldReader> items = file.Items("goods", 1, 200);
            foreach (FieldReader item in items)
            {
                var good = new GoodSettings
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), Unit = item.Text("unit"), Price = item.Amount("price", 0.10m, 10_000_000m),
                    YearlySales = item.Amount("yearly_sales", 1_000_000_000m, 10_000_000_000_000m), StockDays = item.WholeNumber("stock_days", 1, 365),
                    Elasticity = item.Rate("elasticity", 0.05m, 3m), Swing = item.Rate("swing", 0m, 1m), Freight = item.Rate("freight", 0m, 1m),
                };
                string group = item.Text("group");
                good.Group = all.Groups.FindIndex(known => known.Id == group);
                if (group.Length > 0 && good.Group < 0) item.Problem("group", "names \"" + group + "\", which is not a group");
                all.Goods.Add(good);
            }

            // Recipes and regions name other entries, so they are read once all of those are known.
            for (int i = 0; i < items.Count; i++)
            {
                GoodSettings good = all.Goods[i];
                good.Inputs.AddRange(Shares(items[i], "inputs", all, MostInputs));
                foreach (GoodShare input in good.Inputs)
                {
                    if (input.Good == i) items[i].Problem("inputs", "cannot include the good itself");
                }
                FieldReader? places = items[i].Section("made_in");
                if (places == null) continue;
                Fix total = Fix.Zero;
                foreach (RegionSettings region in all.Regions)
                {
                    Fix share = places.Has(region.Id) ? places.Rate(region.Id, 0.01m, 1m) : Fix.Zero;
                    good.MadeIn.Add(share);
                    total += share;
                }
                if (total != Fix.One) places.Problem(all.Regions.Count > 0 ? all.Regions[0].Id : "", "and the other regions must add up to 1, not " + total);
                places.RejectUnknownFields();
                items[i].RejectUnknownFields();
            }
            file.RejectUnknownFields();
            return problems.Count == before ? all : null;
        }

        /// <summary>A group of goods and shares, such as { "cement": 0.28 }. Empty if it is left out.</summary>
        public static List<GoodShare> Shares(FieldReader item, string field, GoodsSettings goods, decimal most)
        {
            var shares = new List<GoodShare>();
            FieldReader? group = item.Has(field) ? item.Section(field) : null;
            if (group == null) return shares;
            Fix total = Fix.Zero;
            foreach (string id in group.Names())
            {
                Fix share = group.Rate(id, 0.0001m, 1m);
                int good = goods.Find(id);
                if (good < 0) group.Problem(id, "is not one of the goods");
                else shares.Add(new GoodShare(good, share));
                total += share;
            }
            if (total.ToDecimal() > most) item.Problem(field, "add up to " + total + ", but may be at most " + most);
            return shares;
        }

        /// <summary>Works out normal production once the companies' purchases are known.</summary>
        public static GoodsPlan? Plan(FieldReader list, GoodsSettings goods, List<PackProblem> problems)
        {
            foreach (GoodSettings good in goods.Goods)
            {
                if (good.CompanyUse > good.YearlySales * Fix.Ratio(8, 10))
                    list.Problem("goods", "says that " + good.CompanyUse + " of " + good.Id + " a year goes to listed companies, which is over 80% of its yearly_sales");
            }
            return problems.Count > 0 ? null : new GoodsPlan(goods);
        }
    }
}
