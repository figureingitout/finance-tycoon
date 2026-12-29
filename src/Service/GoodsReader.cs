using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Builds what screens show about goods. Never changes the world.</summary>
    internal static class GoodsReader
    {
        private const int DaysInMonth = 30, WeeksInYear = 52;

        public static GoodsView All(GameWorld world)
        {
            var view = new GoodsView { Exists = world.HasGoods };
            if (!world.HasGoods) return view;
            for (int i = 0; i < world.Goods.Goods.Count; i++) view.Goods.Add(Quote(world, i));
            return view;
        }

        internal static GoodQuote Quote(GameWorld world, int index)
        {
            GoodsEngine goods = world.Goods;
            Good good = goods.Goods[index];
            var quote = new GoodQuote
            {
                Id = good.Settings.Id, Name = good.Settings.Name, Group = goods.Settings.Groups[good.Settings.Group].Name, Unit = good.Settings.Unit, Price = goods.AveragePrice(index), MonthChange = Change(good.Days, DaysInMonth), CanKeep = good.Settings.Moves == GoodMoves.Loads,
            };
            foreach (GoodsMarket market in good.Markets) quote.InTrouble |= market.Trouble > Fix.Zero;
            if (!world.HasFirms) return quote;
            foreach (Firm firm in world.Firms.Firms) quote.Mine |= firm.Owner == world.Player && (firm.Kind.Good == index || firm.Kind.Inputs.Exists(input => input.Good == index));
            return quote;
        }

        /// <summary>How far a price has moved over the last so many entries.</summary>
        internal static Fix Change(IReadOnlyList<long> prices, int back)
        {
            if (prices.Count < 2) return Fix.Zero;
            long before = prices[Math.Max(0, prices.Count - 1 - back)];
            return Fix.Ratio(prices[prices.Count - 1] - before, before);
        }

        public static GoodView? One(GameWorld world, string id)
        {
            int index = world.HasGoods ? world.Goods.Settings.Find(id) : -1;
            if (index < 0) return null;
            GoodsEngine goods = world.Goods;
            Good good = goods.Goods[index];
            var view = new GoodView
            {
                Quote = Quote(world, index), Today = world.Today, PricedOn = world.GoodsPricedOn, YearChange = Change(good.Weeks, WeeksInYear), ImportPrice = goods.ImportPrice(index), DaysInStore = goods.DaysInStore(index), NormalDaysInStore = good.Settings.StockDays,
            };
            long made = 0;
            foreach (GoodsMarket market in good.Markets) made += market.Made;
            for (int r = 0; r < good.Markets.Count; r++)
            {
                GoodsMarket market = good.Markets[r];
                view.Regions.Add(new RegionPrice
                {
                    Id = goods.Settings.Regions[r].Id, Region = goods.Settings.Regions[r].Name, Price = goods.PriceOf(index, r), Made = made == 0 ? good.Settings.MadeIn[r] : Fix.Ratio(market.Made, made), Trouble = market.Trouble, TroubleUntil = market.TroubleUntil,
                });
            }
            foreach (GoodShare input in good.Settings.Inputs) view.MadeFrom.Add(new GoodLink(goods.Settings.Goods[input.Good].Id, goods.Settings.Goods[input.Good].Name, input.Share));
            foreach (GoodSettings other in goods.Settings.Goods)
            {
                foreach (GoodShare input in other.Inputs)
                {
                    if (input.Good == index) view.UsedIn.Add(new GoodLink(other.Id, other.Name, input.Share));
                }
            }
            if (world.HasMarket)
            {
                foreach (Company company in world.Companies.Companies)
                {
                    foreach (GoodUse use in company.Settings.Makes) if (use.Good == index) view.Makers.Add(new GoodLink(company.Settings.Id, company.Settings.Name, use.Share));
                    foreach (GoodUse use in company.Settings.Uses) if (use.Good == index) view.Buyers.Add(new GoodLink(company.Settings.Id, company.Settings.Name, use.Share));
                }
            }
            foreach (List<GoodLink> links in new[] { view.MadeFrom, view.UsedIn, view.Makers, view.Buyers }) SortByShare(links);
            decimal normal = good.Settings.Price.Cents / 100m / Good.HistoryScale;
            foreach (long price in good.Days) view.Days.Add((double)(price * normal));
            foreach (long price in good.Weeks) view.Weeks.Add((double)(price * normal));
            return view;
        }

        internal static void SortByShare(List<GoodLink> links) =>
            links.Sort((a, b) => a.Share != b.Share ? b.Share.CompareTo(a.Share) : string.CompareOrdinal(a.Name, b.Name));
    }
}
