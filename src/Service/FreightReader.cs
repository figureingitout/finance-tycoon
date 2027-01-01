using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Builds what screens show about routes, loads and storage. Never changes the world.</summary>
    internal static class FreightReader
    {
        private const int DaysInMonth = 30, GoodsShown = 5;

        public static FreightView All(GameWorld world)
        {
            var view = new FreightView { Exists = world.HasGoods, Today = world.Today };
            if (!world.HasGoods) return view;
            GoodsEngine goods = world.Goods;
            view.Worth = world.GoodsWorth(world.PlayerPerson);
            foreach (Route route in goods.Routes) view.Routes.Add(Read(world, route));
            AddLoads(world, view.Loads);
            view.HasTrade = world.Trade != null;
            foreach (LoadView load in view.Loads) view.Cost += load.Firm == 0 ? load.Cost : Money.Zero;
            for (int r = 0; r < goods.Settings.Regions.Count; r++)
            {
                StorageRoom? room = world.Storage.RoomOf(world.Player, r);
                RegionSettings region = goods.Settings.Regions[r];
                view.Storage.Add(new StorageView
                {
                    Region = region.Name, Price = goods.StoragePrice(r) * Fix.FromInt(DaysInMonth), Rate = goods.StorageRate(r), Tons = room == null ? 0 : (world.Storage.Kilograms(room) + 500) / 1_000, Rent = room?.Rent ?? Money.Zero,
                });
                if (room == null) continue;
                foreach (KeptGood item in room.Goods)
                {
                    GoodSettings good = goods.Settings.Goods[item.Good];
                    view.Cost += item.Cost;
                    view.Kept.Add(new KeptView
                    {
                        Good = good.Id, Name = good.Name, RegionId = region.Id, Region = region.Name, Amount = FreightWords.Units(good, item.Amount), Cost = item.Cost, Worth = world.Storage.SaleOf(item.Good, r, item.Amount),
                    });
                }
            }
            (view.Keeper, view.KeeperName) = Company(world, goods.Settings.Freight.Keeper);
            return view;
        }

        public static Route? Find(GameWorld world, string id)
        {
            if (!world.HasGoods) return null;
            foreach (Route route in world.Goods.Routes)
            {
                if (route.Settings.Id == id) return route;
            }
            return null;
        }

        private static RouteView Read(GameWorld world, Route route)
        {
            GoodsEngine goods = world.Goods;
            FreightWay way = goods.Settings.Freight.Ways[route.Settings.Way];
            var view = new RouteView
            {
                Id = route.Settings.Id, Way = way.Name, By = way.By, From = goods.Settings.Regions[route.Settings.From].Name, To = goods.Settings.Regions[route.Settings.To].Name, Today = world.Today,
                Days = goods.DaysOn(route, world.Today), NormalDays = route.Settings.Days, Rate = route.Rate, Busy = Fix.Min(Fix.One, Fix.Ratio(route.Traffic, Math.Max(1, goods.RoomOf(route)))), NormalBusy = way.Busy,
                Blocked = route.Blocked, BlockedUntil = route.BlockedUntil, Trouble = route.Blocked > Fix.Zero ? way.Trouble : "",
            };
            (view.Carrier, view.CarrierName) = Company(world, way.Carrier);
            return view;
        }

        private static (string Id, string Name) Company(GameWorld world, string id)
        {
            if (!world.HasMarket) return ("", "");
            foreach (Sim.Companies.Company company in world.Companies.Companies)
            {
                if (company.Settings.Id == id) return (id, company.Settings.Name);
            }
            return ("", "");
        }

        public static RouteView? One(GameWorld world, string id)
        {
            Route? route = Find(world, id);
            if (route == null) return null;
            RouteView view = Read(world, route);
            view.PricedOn = world.GoodsPricedOn;
            foreach (long week in route.Weeks) view.Weeks.Add(week * 100.0 / Good.HistoryScale);
            view.Weeks.Add((double)route.Rate.ToDecimal() * 100);
            GoodsEngine goods = world.Goods;
            var weights = new long[goods.Goods.Count];
            long all = 0;
            foreach (IReadOnlyList<Shipment> loads in new[] { goods.Loads, goods.Sent })
            {
                foreach (Shipment load in loads)
                {
                    if (load.Route != route.Index) continue;
                    long weight = goods.Kilograms(load.Good, load.Amount);
                    view.Loads++;
                    weights[load.Good] += weight;
                    all += weight;
                }
            }
            view.Tons = all / 1_000;
            for (int i = 0; i < weights.Length; i++)
            {
                if (weights[i] > 0) view.Goods.Add(new GoodLink(goods.Settings.Goods[i].Id, goods.Settings.Goods[i].Name, Fix.Ratio(weights[i], all)));
            }
            GoodsReader.SortByShare(view.Goods);
            if (view.Goods.Count > GoodsShown) view.Goods.RemoveRange(GoodsShown, view.Goods.Count - GoodsShown);
            return view;
        }

        /// <summary>Adds the player's loads, or those for one of their businesses, soonest first.</summary>
        internal static void AddLoads(GameWorld world, List<LoadView> to, int firm = -1)
        {
            GoodsEngine goods = world.Goods;
            foreach (Shipment load in goods.Sent)
            {
                if (load.Owner != world.Player || (firm >= 0 && load.Firm != firm)) continue;
                Route route = goods.Routes[load.Route];
                GoodSettings good = goods.Settings.Goods[load.Good];
                to.Add(new LoadView
                {
                    Number = load.Number, Good = good.Id, Name = good.Name, Amount = FreightWords.Units(good, load.Amount), Route = route.Settings.Id, Way = goods.Settings.Freight.Ways[route.Settings.Way].Name,
                    From = goods.Settings.Regions[goods.CameFrom(load)].Name, To = goods.Settings.Regions[goods.HeadedFor(load)].Name, Left = load.Left, Arrives = load.Arrives, Late = load.Late, Cost = load.Cost,
                    Progress = Progress(world.Today, load.Left, load.Arrives),
                    Firm = load.Firm, FirmName = load.Firm == 0 ? "" : world.Firms.Find(load.Firm)?.Name ?? "", CarriedBy = load.Carrier == 0 ? "" : world.Firms.Find(load.Carrier)?.Name ?? "",
                });
            }
            TradeReader.AddLoads(world, to, firm);
            to.Sort((a, b) => a.Arrives != b.Arrives ? a.Arrives.CompareTo(b.Arrives) : a.State != b.State ? a.State.CompareTo(b.State) : a.Number.CompareTo(b.Number));
        }

        internal static Fix Progress(GameDate today, GameDate left, GameDate arrives) => Fix.Clamp(Fix.Ratio(today.DayNumber - left.DayNumber, Math.Max(1, arrives.DayNumber - left.DayNumber)), Fix.Zero, Fix.One);

        public static KeepView? Keep(GameWorld world, string id, string regionId, long amount)
        {
            int good = world.HasGoods ? world.Goods.Settings.Find(id) : -1, region = world.HasGoods ? world.Goods.Settings.FindRegion(regionId) : -1;
            if (good < 0 || region < 0) return null;
            GoodsEngine goods = world.Goods;
            StorageOffice storage = world.Storage;
            GoodSettings item = goods.Settings.Goods[good];
            StorageRoom? room = storage.RoomOf(world.Player, region);
            KeptGood? kept = room?.Goods.Find(k => k.Good == good);
            long most = storage.MostToBuy(world.Player, good, region), have = kept?.Amount ?? 0;
            var view = new KeepView
            {
                Good = GoodsReader.Quote(world, good), Units = FreightWords.Many(item.Unit), RegionId = regionId, Region = goods.Settings.Regions[region].Name, Today = world.Today, Price = goods.PriceOf(good, region), Cash = world.GetAccount(world.PlayerCash).Balance,
                Weight = item.Weight, Spoils = item.Spoils, Amount = amount, AmountWords = FreightWords.Units(item, amount), MostToBuy = most, MostToBuyWords = FreightWords.Units(item, most),
                Kept = have, KeptWords = FreightWords.Units(item, have), MostToSell = Math.Min(have, goods.LeftToSell(good, region)),
            };
            view.MostToSellWords = FreightWords.Units(item, view.MostToSell);
            for (int r = 0; r < goods.Settings.Regions.Count; r++) view.Regions.Add(new RegionPrice { Id = goods.Settings.Regions[r].Id, Region = goods.Settings.Regions[r].Name, Price = goods.PriceOf(good, r) });
            if (kept != null)
            {
                view.KeptCost = kept.Cost;
                view.KeptWorth = storage.SaleOf(good, region, have);
                view.KeptRent = storage.RentPerDay(region, goods.Kilograms(good, have)) * Fix.FromInt(DaysInMonth);
            }
            if (amount > 0 && amount <= most)
            {
                view.Cost = storage.CostOf(good, region, amount);
                view.RentPerMonth = storage.RentPerDay(region, goods.Kilograms(good, amount)) * Fix.FromInt(DaysInMonth);
            }
            if (amount <= 0 || amount > have) return view;
            TradeReader.AddSends(world, view, good, region, amount);
            view.Sale = storage.SaleOf(good, region, amount);
            view.SaleGain = view.Sale - StorageOffice.CostPart(kept!, amount);
            foreach (Route route in goods.Routes)
            {
                if (route.Settings.From != region && route.Settings.To != region) continue;
                int to = route.Settings.From == region ? route.Settings.To : route.Settings.From, days = goods.DaysOn(route, world.Today);
                FreightWay way = goods.Settings.Freight.Ways[route.Settings.Way];
                view.Sends.Add(new SendOffer
                {
                    ToId = goods.Settings.Regions[to].Id, To = goods.Settings.Regions[to].Name, WayId = way.Id, Way = way.Name, By = way.By, Days = days, Arrives = world.Today.AddDays(days), IsBlocked = days > route.Settings.Days,
                    Cost = goods.CostToSend(good, route, amount), WorthThere = storage.SaleOf(good, to, amount), Fits = goods.Fits(route, good, amount),
                });
            }
            return view;
        }

        public static FirmOrderView? Order(GameWorld world, int number, string id, int days)
        {
            Firm? firm = world.HasFirms ? world.Firms.Find(number) : null;
            int good = firm == null ? -1 : world.Goods.Settings.Find(id);
            int input = firm == null ? -1 : firm.Kind.Inputs.FindIndex(item => item.Good == good);
            if (firm == null || firm.Owner != world.Player || firm.IsAbroad || input < 0 || days < 1 || days > 365) return null;
            GoodsEngine goods = world.Goods;
            GoodSettings settings = goods.Settings.Goods[good];
            long amount = world.Firms.DailyNeed(firm, input) * days;
            var view = new FirmOrderView
            {
                FirmName = firm.Name, Region = goods.Settings.Regions[firm.Region].Name, Cash = world.Firms.CashOf(firm), Good = id, Name = settings.Name, Unit = settings.Unit, Days = days, Amount = FreightWords.Units(settings, amount),
                CostHere = goods.CostOf(good, firm.Region, amount),
            };
            view.UnitCostHere = Each(view.CostHere, amount);
            if (settings.Moves != GoodMoves.Loads) return view;
            foreach (Route route in goods.Routes)
            {
                if (route.Settings.From != firm.Region && route.Settings.To != firm.Region) continue;
                int from = route.Settings.From == firm.Region ? route.Settings.To : route.Settings.From, on = goods.DaysOn(route, world.Today);
                FreightWay way = goods.Settings.Freight.Ways[route.Settings.Way];
                Money trip = goods.CostToSend(good, route, amount), cost = goods.CostOf(good, from, amount) + trip;
                view.Offers.Add(new OrderOffer
                {
                    FromId = goods.Settings.Regions[from].Id, From = goods.Settings.Regions[from].Name, WayId = way.Id, Way = way.Name, By = way.By, Days = on, Arrives = world.Today.AddDays(on), IsBlocked = on > route.Settings.Days,
                    Trip = trip, Cost = cost, UnitCost = Each(cost, amount), Fits = goods.Fits(route, good, amount),
                });
            }
            TradeReader.AddOffers(world, view, firm, good, amount);
            view.Offers.Sort((a, b) => a.Cost != b.Cost ? a.Cost.CompareTo(b.Cost) : string.CompareOrdinal(a.WayId + a.FromId, b.WayId + b.FromId));
            return view;
        }

        internal static Money Each(Money cost, long amount) => amount <= 0 ? Money.Zero : Money.FromCents(WideMath.MulDiv(cost.Cents, 1_000, amount));
    }
}
