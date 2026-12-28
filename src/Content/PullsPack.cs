using System;
using System.Collections.Generic;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Content
{
    /// <summary>Reads what events do to rates, currencies and goods. The file is made with "tycoon pulls", never by hand.</summary>
    internal static class PullsPack
    {
        public static void Read(IPackFiles files, string name, EventsSettings events, ContractsSettings contracts, Sim.Goods.GoodsSettings goods, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return;
            foreach (string id in file.Names())
            {
                EventSettings? kind = events.Find(id);
                FieldReader? item = file.Section(id);
                if (kind == null) file.Problem(id, "is not an event of this era");
                if (kind == null || item == null) continue;
                var table = new PullTable { TwoYears = Read(item, "two_years"), TenYears = Read(item, "ten_years"), ThirtyYears = Read(item, "thirty_years"), Spread = Read(item, "spread"), Gold = Read(item, "gold"), BaseRate = Read(item, "base_rate") };
                table.BaseRateMissed = Missed(item, "base_rate_missed");
                table.LongRateMissed = Missed(item, "long_rate_missed");
                FieldReader? currencies = item.Section("currencies"), prices = item.Section("goods"), missed = item.Section("goods_missed");
                if (currencies == null || prices == null || missed == null) continue;
                foreach (CountrySettings country in contracts.Countries) table.Currencies.Add(Read(currencies, country.Id));
                for (int good = 0; good < goods.Goods.Count; good++)
                {
                    bool traded = contracts.Contracts.Exists(found => found.Kind == ContractKind.Good && found.Of == good);
                    table.Goods.Add(traded ? Read(prices, goods.Goods[good].Id) : null);
                    table.GoodsMissed.Add(traded ? Missed(missed, goods.Goods[good].Id) : null);
                }
                currencies.RejectUnknownFields();
                prices.RejectUnknownFields();
                missed.RejectUnknownFields();
                item.RejectUnknownFields();
                kind.Pulls = table;
            }
            file.RejectUnknownFields();
        }

        private static PullTable.Series Read(FieldReader item, string field) => new PullTable.Series(item.Rates(field, PullTable.Days.Length, -20m, 20m));

        /// <summary>One row for each day since the event, one after the other.</summary>
        private static List<List<Fix>> Missed(FieldReader item, string field)
        {
            int wide = PullTable.Ahead.Length;
            List<Fix> all = item.Rates(field, PullTable.Days.Length * wide, -20m, 20m);
            var rows = new List<List<Fix>>();
            for (int i = 0; i + wide <= all.Count; i += wide) rows.Add(all.GetRange(i, wide));
            return rows;
        }
    }
}
