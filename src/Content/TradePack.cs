using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Property;

namespace Tycoon.Content
{
    /// <summary>Reads what other countries make and need, their customs, and the trips there.</summary>
    internal static class TradePack
    {
        public static TradeSettings? Read(IPackFiles files, string name, GoodsSettings goods, MapSettings map, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            int before = problems.Count;
            var all = new TradeSettings { Papers = file.Amount("papers", 0m, 100_000m), Duties = new Fix[goods.Goods.Count] };
            int plane = file.WholeNumber("plane_days", 1, 30);
            Fix duty = file.Rate("duty", 0m, 1m);
            for (int g = 0; g < all.Duties.Length; g++) all.Duties[g] = duty;
            FieldReader? duties = file.Section("duties");
            if (duties != null)
            {
                foreach (string id in duties.Names())
                {
                    int group = goods.Groups.FindIndex(item => item.Id == id);
                    Fix rate = duties.Rate(id, 0m, 1m);
                    if (group < 0) duties.Problem(id, "is not one of the groups of goods");
                    for (int g = 0; g < all.Duties.Length; g++) if (goods.Goods[g].Group == group) all.Duties[g] = rate;
                }
            }
            var ids = new HashSet<string>();
            foreach (FieldReader item in file.Items("ways", 1, 6))
            {
                var way = new TradeWay
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), By = item.Text("by"), Base = item.Rate("base", 0m, 10m), PerDay = item.Rate("per_day", 0m, 1m), PerTon = item.Amount("per_ton", 0m, 1_000_000m), PerTonDay = item.Amount("per_ton_day", 0m, 100_000m),
                    TroublesAYear = item.Rate("troubles_a_year", 0m, 12m),
                };
                if (item.Has("trouble"))
                {
                    way.Trouble = item.Text("trouble");
                    way.LongestDelay = item.WholeNumber("longest_delay", 3, 90);
                }
                if (item.Has("like"))
                {
                    string like = item.Text("like");
                    way.Like = goods.Freight.Find(like);
                    if (way.Like < 0) item.Problem("like", "names \"" + like + "\", which is not a way to send goods at home");
                }
                item.RejectUnknownFields();
                all.Ways.Add(way);
            }
            foreach (FieldReader item in file.Items("countries", 1, 250))
            {
                string id = item.Text("id");
                State? state = map.States.Find(each => each.Id == id && each.Abroad != null);
                var country = new TradeCountry { Id = id, Name = state?.Name ?? "", Nation = state?.Abroad!.Index ?? -1, Size = item.Rate("size", 0.001m, 10m), Duty = item.Rate("duty", 0m, 2m), Makes = new int[goods.Goods.Count] };
                if (state == null) item.Problem("id", "names \"" + id + "\", which is not one of the other countries");
                if (all.Find(id) >= 0) item.Problem("id", "is used twice");
                foreach (TradeWay way in all.Ways)
                {
                    if (way.PerTon > Money.Zero)
                    {
                        // Planes go everywhere, and take about as long wherever they go.
                        var same = new int[goods.Regions.Count];
                        for (int r = 0; r < same.Length; r++) same[r] = plane;
                        country.Days.Add(same);
                        continue;
                    }
                    FieldReader? trips = item.Has(way.Id) ? item.Section(way.Id) : null;
                    if (trips == null)
                    {
                        country.Days.Add(null);
                        continue;
                    }
                    var days = new int[goods.Regions.Count];
                    for (int r = 0; r < days.Length; r++) days[r] = trips.WholeNumber(goods.Regions[r].Id, 1, 120);
                    trips.RejectUnknownFields();
                    country.Days.Add(days);
                }
                Mark(item, "makes", 1, country, goods);
                Mark(item, "needs", -1, country, goods);
                item.RejectUnknownFields();
                all.Countries.Add(country);
            }
            if (problems.Count == before && all.Countries.Count != map.Nations.Count) file.Problem("countries", "must have every country of the world map once");
            file.RejectUnknownFields();
            return problems.Count == before ? all : null;
        }

        private static void Mark(FieldReader item, string field, int mark, TradeCountry country, GoodsSettings goods)
        {
            foreach (string id in item.Texts(field))
            {
                int good = goods.Find(id);
                if (good < 0 || goods.Goods[good].Moves != GoodMoves.Loads) item.Problem(field, "names \"" + id + "\", which is not a good that travels as loads");
                else if (country.Makes[good] != 0) item.Problem(field, "names \"" + id + "\" twice");
                else country.Makes[good] = mark;
            }
        }
    }
}
