using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Builds what screens show about goods between countries. Never changes the world.</summary>
    internal static class TradeReader
    {
        private const int DaysInMonth = 30, DealsShown = 8, AlwaysShown = 3;

        /// <summary>The load that countries are compared with, in dollars of the first day.</summary>
        private const int Ordinary = 100_000;

        /// <summary>A trip that leaves less than this of each dollar is not worth the wait. It is only shown when there are few better ones.</summary>
        private static readonly Fix Worthwhile = Fix.Ratio(5, 1_000);

        private readonly struct Trip
        {
            public readonly int Region, Way;
            public readonly Money Cost, Brings;

            public Trip(int region, int way, Money cost, Money brings) { Region = region; Way = way; Cost = cost; Brings = brings; }
            public Money Left => Brings - Cost;
        }

        private static int StateOf(GameWorld world, TradeCountry country) => world.Settings.Map!.Nations[country.Nation].State;

        private static long OrdinaryLoad(GameWorld world, int good) => Math.Max(1, WideMath.MulDiv(Ordinary * 100_000L, 1, world.Goods.Settings.Goods[good].Price.Cents));

        /// <summary>The trip home that leaves the most. Buyers there and here are asked for the same amount.</summary>
        private static Trip BestIn(GameWorld world, int country, int good, long amount, int region = -1, int way = -1)
        {
            TradeEngine trade = world.Trade!;
            Money goods = trade.CostOf(country, good, amount);
            goods += goods * StorageOffice.DealersFee + trade.DutyOn(good, goods);
            Trip? best = null;
            for (int r = 0; r < world.Goods.Settings.Regions.Count; r++)
            {
                if (region >= 0 && r != region) continue;
                Money brings = world.Storage.SaleOf(good, r, amount);
                for (int w = 0; w < trade.Settings.Ways.Count; w++)
                {
                    if (!trade.Goes(country, w) || (way >= 0 && w != way)) continue;
                    var trip = new Trip(r, w, goods + trade.TripOf(country, r, w, good, amount), brings);
                    if (best == null || trip.Left > best.Value.Left) best = trip;
                }
            }
            return best!.Value;
        }

        /// <summary>The trip there that leaves the most.</summary>
        private static Trip BestOut(GameWorld world, int country, int good, long amount)
        {
            TradeEngine trade = world.Trade!;
            Money brings = world.Storage.SaleAbroad(good, country, amount);
            Trip? best = null;
            for (int r = 0; r < world.Goods.Settings.Regions.Count; r++)
            {
                Money goods = world.Storage.CostOf(good, r, amount);
                for (int w = 0; w < trade.Settings.Ways.Count; w++)
                {
                    if (!trade.Goes(country, w)) continue;
                    var trip = new Trip(r, w, goods + trade.TripOf(country, r, w, good, amount), brings);
                    if (best == null || trip.Left > best.Value.Left) best = trip;
                }
            }
            return best!.Value;
        }

        private static Fix Gain(Trip trip) => Fix.Ratio(trip.Left.Cents, Math.Max(1, trip.Cost.Cents));

        private static TradePrice Read(GameWorld world, int country, int good, out Trip home, out Trip there)
        {
            TradeEngine trade = world.Trade!;
            TradeCountry item = trade.Settings.Countries[country];
            GoodSettings settings = world.Goods.Settings.Goods[good];
            long amount = OrdinaryLoad(world, good);
            home = BestIn(world, country, good, amount);
            there = BestOut(world, country, good, amount);
            Money goods = trade.CostOf(country, good, amount);
            return new TradePrice
            {
                Good = settings.Id, Name = settings.Name, Unit = settings.Unit, CountryId = item.Id, Country = item.Name, State = StateOf(world, item), Makes = item.Makes[good], Price = trade.PriceOf(country, good), Home = world.Goods.AveragePrice(good),
                Landed = FreightReader.Each(goods + trade.DutyOn(good, goods) + trade.TripOf(country, home.Region, home.Way, good, amount), amount),
                Brings = FreightReader.Each(trade.SaleOf(country, good, amount) - trade.TripOf(country, there.Region, there.Way, good, amount), amount), GainIn = Gain(home), GainOut = Gain(there),
            };
        }

        public static TradeView All(GameWorld world)
        {
            var view = new TradeView { Exists = world.Trade != null, Today = world.Today };
            TradeEngine? trade = world.Trade;
            if (trade == null) return view;
            for (int c = 0; c < trade.Settings.Countries.Count; c++)
            {
                for (int g = 0; g < world.Goods.Goods.Count; g++)
                {
                    if (trade.Settings.Countries[c].Makes[g] == 0) continue;
                    TradePrice price = Read(world, c, g, out Trip home, out Trip there);
                    Add(price, home, false, price.GainIn);
                    Add(price, there, true, price.GainOut);
                }

                void Add(TradePrice price, Trip trip, bool export, Fix gain)
                {
                    RegionSettings region = world.Goods.Settings.Regions[trip.Region];
                    view.Deals.Add(new TradeDeal { Price = price, IsExport = export, RegionId = region.Id, Region = region.Name, Way = trade.Settings.Ways[trip.Way].Name, Days = trade.DaysOf(c, trip.Region, trip.Way, world.Today), Cost = trip.Cost, Left = trip.Left });
                }
            }
            view.Deals.Sort((a, b) =>
            {
                Fix left = a.IsExport ? a.Price.GainOut : a.Price.GainIn, right = b.IsExport ? b.Price.GainOut : b.Price.GainIn;
                return left != right ? right.CompareTo(left) : string.CompareOrdinal(a.Price.CountryId + a.Price.Good, b.Price.CountryId + b.Price.Good);
            });
            int shown = Math.Min(DealsShown, Math.Max(AlwaysShown, view.Deals.FindAll(deal => (deal.IsExport ? deal.Price.GainOut : deal.Price.GainIn) >= Worthwhile).Count));
            if (view.Deals.Count > shown) view.Deals.RemoveRange(shown, view.Deals.Count - shown);
            AddLoads(world, view.Loads);
            view.Loads.Sort((a, b) => a.Arrives != b.Arrives ? a.Arrives.CompareTo(b.Arrives) : a.Number.CompareTo(b.Number));
            return view;
        }

        public static GoodAbroadView? Good(GameWorld world, string id)
        {
            int good = world.HasGoods ? world.Goods.Settings.Find(id) : -1;
            if (good < 0 || world.Trade == null || !world.Trade.Moves(good)) return null;
            var view = new GoodAbroadView { Quote = GoodsReader.Quote(world, good), Duty = world.Trade.Settings.Duties[good] };
            for (int c = 0; c < world.Trade.Settings.Countries.Count; c++) view.Countries.Add(Read(world, c, good, out _, out _));
            view.Countries.Sort((a, b) => a.Price != b.Price ? a.Price.CompareTo(b.Price) : string.CompareOrdinal(a.Country, b.Country));
            return view;
        }

        /// <summary>What a country makes and needs, and its customs.</summary>
        public static NationTradeView? Nation(GameWorld world, string id)
        {
            int country = world.Trade?.Settings.Find(id) ?? -1;
            if (country < 0) return null;
            var view = new NationTradeView();
            TradeCountry item = world.Trade!.Settings.Countries[country];
            view.Customs = item.Duty;
            for (int g = 0; g < item.Makes.Length; g++)
            {
                if (item.Makes[g] == 0) continue;
                (item.Makes[g] > 0 ? view.Makes : view.Needs).Add(Read(world, country, g, out _, out _));
            }
            view.Makes.Sort((a, b) => a.GainIn != b.GainIn ? b.GainIn.CompareTo(a.GainIn) : string.CompareOrdinal(a.Name, b.Name));
            view.Needs.Sort((a, b) => a.GainOut != b.GainOut ? b.GainOut.CompareTo(a.GainOut) : string.CompareOrdinal(a.Name, b.Name));
            return view;
        }

        public static ImportView? Import(GameWorld world, string goodId, string countryId, string regionId, string wayId, long amount)
        {
            TradeEngine? trade = world.Trade;
            int good = trade == null ? -1 : world.Goods.Settings.Find(goodId), country = trade == null ? -1 : trade.Settings.Find(countryId);
            if (trade == null || good < 0 || country < 0 || !trade.Moves(good)) return null;
            GoodsEngine goods = world.Goods;
            GoodSettings item = goods.Settings.Goods[good];
            int region = goods.Settings.FindRegion(regionId), way = trade.Settings.FindWay(wayId);
            if (!trade.Goes(country, way)) way = -1;
            Trip best = BestIn(world, country, good, amount > 0 ? amount : OrdinaryLoad(world, good), region, way);
            region = best.Region;
            way = best.Way;
            long most = world.Storage.MostFromAbroad(world.Player, good, country, region);
            var view = new ImportView
            {
                Good = GoodsReader.Quote(world, good), Units = FreightWords.Many(item.Unit), CountryId = countryId, Country = trade.Settings.Countries[country].Name, Makes = trade.Settings.Countries[country].Makes[good], Today = world.Today, Price = trade.PriceOf(country, good),
                RegionId = goods.Settings.Regions[region].Id, Region = goods.Settings.Regions[region].Name, Cash = world.GetAccount(world.PlayerCash).Balance, MostToBuy = most, MostToBuyWords = FreightWords.Units(item, most), AmountWords = FreightWords.Units(item, amount), Duty = trade.Settings.Duties[good],
            };
            for (int r = 0; r < goods.Settings.Regions.Count; r++) view.Regions.Add(new RegionPrice { Id = goods.Settings.Regions[r].Id, Region = goods.Settings.Regions[r].Name, Price = goods.PriceOf(good, r) });
            for (int w = 0; w < trade.Settings.Ways.Count; w++)
            {
                if (!trade.Goes(country, w)) continue;
                int days = trade.DaysOf(country, region, w, world.Today);
                var trip = new ImportTrip
                {
                    Id = trade.Settings.Ways[w].Id, Way = trade.Settings.Ways[w].Name, By = trade.Settings.Ways[w].By, Days = days, Late = trade.DelayOf(country, w, world.Today), Arrives = world.Today.AddDays(days), Cost = trade.TripOf(country, region, w, good, amount),
                };
                view.Trips.Add(trip);
                if (w == way) view.Trip = trip;
            }
            if (amount <= 0 || amount > most) return view;
            Money there = trade.CostOf(country, good, amount);
            view.Goods = there * (Fix.One + StorageOffice.DealersFee);
            view.Customs = trade.DutyOn(good, there);
            view.Cost = world.Storage.CostFromAbroad(good, country, region, way, amount);
            view.Worth = world.Storage.SaleOf(good, region, amount);
            view.RentPerMonth = world.Storage.RentPerDay(region, goods.Kilograms(good, amount)) * Fix.FromInt(DaysInMonth);
            return view;
        }

        /// <summary>The best way to sell something from store in each other country.</summary>
        public static void AddSends(GameWorld world, KeepView view, int good, int region, long amount)
        {
            TradeEngine? trade = world.Trade;
            if (trade == null || !trade.Moves(good)) return;
            for (int c = 0; c < trade.Settings.Countries.Count; c++)
            {
                Money worth = world.Storage.SaleAbroad(good, c, amount);
                bool fits = amount <= trade.LeftToSell(c, good);
                SendOffer? best = null;
                for (int w = 0; w < trade.Settings.Ways.Count; w++)
                {
                    if (!trade.Goes(c, w)) continue;
                    TradeWay way = trade.Settings.Ways[w];
                    Money cost = trade.TripOf(c, region, w, good, amount);
                    if (best != null && cost >= best.Cost) continue;
                    int days = trade.DaysOf(c, region, w, world.Today);
                    best = new SendOffer { ToId = trade.Settings.Countries[c].Id, To = trade.Settings.Countries[c].Name, WayId = way.Id, Way = way.Name, By = way.By, Days = days, Arrives = world.Today.AddDays(days), IsBlocked = trade.DelayOf(c, w, world.Today) > 0, Cost = cost, WorthThere = worth, Fits = fits, IsAbroad = true };
                }
                if (best != null) view.SendsAbroad.Add(best);
            }
            view.SendsAbroad.Sort((a, b) =>
            {
                Money left = a.WorthThere - a.Cost, right = b.WorthThere - b.Cost;
                return a.Fits != b.Fits ? (a.Fits ? -1 : 1) : left != right ? right.CompareTo(left) : string.CompareOrdinal(a.ToId, b.ToId);
            });
        }

        /// <summary>Adds the cheapest way to get a material for a business from each other country.</summary>
        public static void AddOffers(GameWorld world, FirmOrderView view, Firm firm, int good, long amount)
        {
            TradeEngine? trade = world.Trade;
            if (trade == null) return;
            for (int c = 0; c < trade.Settings.Countries.Count; c++)
            {
                Money there = trade.CostOf(c, good, amount), customs = trade.DutyOn(good, there);
                OrderOffer? best = null;
                for (int w = 0; w < trade.Settings.Ways.Count; w++)
                {
                    if (!trade.Goes(c, w)) continue;
                    TradeWay way = trade.Settings.Ways[w];
                    Money trip = trade.TripOf(c, firm.Region, w, good, amount), cost = there + customs + trip;
                    if (best != null && cost >= best.Cost) continue;
                    int days = trade.DaysOf(c, firm.Region, w, world.Today);
                    best = new OrderOffer
                    {
                        FromId = trade.Settings.Countries[c].Id, From = trade.Settings.Countries[c].Name, WayId = way.Id, Way = way.Name, By = way.By, Days = days, Arrives = world.Today.AddDays(days), IsBlocked = trade.DelayOf(c, w, world.Today) > 0, Trip = trip, Cost = cost, UnitCost = FreightReader.Each(cost, amount),
                        Fits = amount <= trade.LeftToBuy(c, good), IsAbroad = true, Customs = customs,
                    };
                }
                if (best != null) view.Offers.Add(best);
            }
        }

        public static void AddLoads(GameWorld world, List<LoadView> to, int firm = -1)
        {
            TradeEngine? trade = world.Trade;
            if (trade == null) return;
            GoodsEngine goods = world.Goods;
            foreach (TradeLoad load in trade.Loads)
            {
                if (load.Owner != world.Player || (firm >= 0 && load.Firm != firm)) continue;
                GoodSettings good = goods.Settings.Goods[load.Good];
                TradeCountry country = trade.Settings.Countries[load.Country];
                TradeWay way = trade.Settings.Ways[load.Way];
                string home = goods.Settings.Regions[load.Region].Name;
                to.Add(new LoadView
                {
                    Number = load.Number, Good = good.Id, Name = good.Name, Amount = FreightWords.Units(good, load.Amount), Way = way.Name, By = way.By, From = load.IsExport ? home : country.Name, To = load.IsExport ? country.Name : home, Country = country.Name, State = StateOf(world, country), IsExport = load.IsExport,
                    Left = load.Left, Arrives = load.Arrives, Late = load.Late, Cost = load.Cost, Progress = FreightReader.Progress(world.Today, load.Left, load.Arrives), Firm = load.Firm, FirmName = load.Firm == 0 ? "" : world.Firms.Find(load.Firm)?.Name ?? "",
                    Lane = LaneOf(world, country, load, way),
                });
            }
        }

        /// <summary>Ships keep to the sea. Planes and trucks go straight to the first city of the country.</summary>
        private static int[] LaneOf(GameWorld world, TradeCountry country, TradeLoad load, TradeWay way)
        {
            int[] lane = country.Lanes[load.Region];
            if (way.Trouble.Length == 0)
            {
                MapSettings map = world.Settings.Map!;
                City city = map.Cities[map.States[StateOf(world, country)].Cities[0]];
                lane = new[] { lane[0], lane[1], city.WorldX, city.WorldY };
            }
            if (load.IsExport) return lane;
            var back = new int[lane.Length];
            for (int i = 0; i < lane.Length; i += 2) (back[i], back[i + 1]) = (lane[lane.Length - 2 - i], lane[lane.Length - 1 - i]);
            return back;
        }
    }
}
