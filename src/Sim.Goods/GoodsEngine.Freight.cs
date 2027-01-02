using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Goods
{
    /// <summary>
    /// Loads between regions. Traders send goods to where they are dearer, by the route that costs least once its
    /// price and days are counted. Busy routes get dearer, and now and then one is blocked and its loads come late.
    /// </summary>
    public sealed partial class GoodsEngine
    {
        private static readonly Fix RateSpeed = Fix.Ratio(5, 100);
        private static readonly Fix RateRise = Fix.FromInt(2);
        private static readonly Fix LowestRate = Fix.Ratio(7, 10);
        private static readonly Fix HighestRate = Fix.Ratio(5, 2);
        private static readonly Fix HallRise = Fix.FromInt(3);
        private static readonly Fix SinglePrice = Fix.Ratio(12, 10);
        private const int TrafficDays = 14;
        private const int MostTrips = 4;

        /// <summary>The most days of use that carriers bring into a region in one day, when it pays far more than the trip costs.</summary>
        private static readonly Fix MostBrought = Fix.FromInt(3);

        /// <summary>Sellers hold a little less than they like, because part of it is on the way.</summary>
        private static readonly Fix UsualStore = Fix.Ratio(96, 100);

        /// <summary>Stores that run full or empty keep routes a little quieter than on a day when nothing ever changes.</summary>
        private static readonly Fix UsualTraffic = Fix.Ratio(87, 100);

        private readonly List<Route> _routes = new List<Route>();
        private readonly List<Shipment> _loads = new List<Shipment>();
        private readonly List<Shipment> _sent = new List<Shipment>();
        private int _lastLoad;

        /// <summary>The routes between each pair of regions, found once.</summary>
        private Route[][] _between = Array.Empty<Route[]>();

        /// <summary>How dear storage is in each region against normal.</summary>
        private Fix[] _halls = Array.Empty<Fix>();

        public IReadOnlyList<Route> Routes => _routes;

        /// <summary>What traders have on the way, oldest first.</summary>
        public IReadOnlyList<Shipment> Loads => _loads;

        /// <summary>What people and their businesses have on the way.</summary>
        public IReadOnlyList<Shipment> Sent => _sent;

        /// <summary>Loads of people that arrived today. The world hands them over and clears this.</summary>
        public List<Shipment> Arrived { get; } = new List<Shipment>();

        private void OpenRoutes()
        {
            for (int i = 0; i < _settings.Freight.Routes.Count; i++) _routes.Add(new Route(i, _settings.Freight.Routes[i]) { Traffic = _plan.Traffic[i] });
            _halls = new Fix[_settings.Regions.Count];
            for (int r = 0; r < _halls.Length; r++) _halls[r] = Fix.One;
            LinkRoutes();
        }

        private void LinkRoutes()
        {
            int regions = _settings.Regions.Count;
            _between = new Route[regions * regions][];
            for (int a = 0; a < regions; a++)
            {
                for (int b = 0; b < regions; b++)
                    _between[a * regions + b] = _routes.FindAll(r => (r.Settings.From == a && r.Settings.To == b) || (r.Settings.From == b && r.Settings.To == a)).ToArray();
            }
        }

        /// <summary>Kilograms in this many thousandths of a unit.</summary>
        public long Kilograms(int good, long amount) => WideMath.MulDiv(amount, _settings.Goods[good].Weight.Raw, Fix.Scale);

        /// <summary>The most that a route carries in a day in normal times, in kilograms.</summary>
        public long RoomOf(Route route)
        {
            long all = 0;
            foreach (long part in _plan.Traffic) all += part;
            return Part(WideMath.MulDiv(Math.Max(_plan.Traffic[route.Index], all / 400), Fix.Scale, _settings.Freight.Ways[route.Settings.Way].Busy.Raw), _growth);
        }

        private long FreeRoom(Route route) => _rng == null ? long.MaxValue : Part(RoomOf(route), Fix.One - route.Blocked) - route.Sent;

        /// <summary>How many days a load needs that leaves today.</summary>
        public int DaysOn(Route route, GameDate today) =>
            route.Settings.Days + (route.Blocked > Fix.Zero ? (int)Math.Min(route.Delay, Math.Max(0, route.BlockedUntil.DayNumber - today.DayNumber)) : 0);

        /// <summary>What sending this much costs. Single customers pay a fifth more than traders, who book ahead.</summary>
        public Money CostToSend(int good, Route route, long amount)
        {
            GoodSettings item = _settings.Goods[good];
            Money worth = Money.FromCents(WideMath.MulDiv(amount, item.Price.Cents, 1_000));
            return (worth * (item.Freight * route.Settings.Cost * route.Rate * SinglePrice) + _settings.Freight.LoadFee) * _macro!.PriceLevel;
        }

        /// <summary>Sends goods that their owner has already paid for. They no longer belong to any region's sellers.</summary>
        public Shipment Send(int good, Route route, int from, long amount, ActorId owner, int paysFrom, int firm, int carrier, Money cost, GameDate today)
        {
            var load = new Shipment
            {
                Number = ++_lastLoad, Good = good, Amount = amount, Route = route.Index, Back = from == route.Settings.To, Left = today, Arrives = today.AddDays(DaysOn(route, today)),
                Late = DaysOn(route, today) - route.Settings.Days, Owner = owner, PaysFrom = paysFrom, Firm = firm, Carrier = carrier, Cost = cost,
            };
            route.Asked += Kilograms(good, amount);
            _sent.Add(load);
            return load;
        }

        /// <summary>Takes a load off the road, for an owner who gives it up.</summary>
        public void TakeOff(Shipment load) => _sent.Remove(load);

        public Route? FindRoute(int way, int from, int to)
        {
            int index = _settings.Freight.Between(way, from, to);
            return index < 0 ? null : _routes[index];
        }

        /// <summary>People get at most a quarter of a route's room in a day. The rest is for traders.</summary>
        public bool Fits(Route route, int good, long amount) => Kilograms(good, amount) <= LeftToSend(route);

        /// <summary>Kilograms that people can still send by a route today.</summary>
        public long LeftToSend(Route route) => Math.Max(0, RoomOf(route) / 4 - route.Asked);

        public int HeadedFor(Shipment load) => load.Back ? _routes[load.Route].Settings.From : _routes[load.Route].Settings.To;
        public int CameFrom(Shipment load) => load.Back ? _routes[load.Route].Settings.To : _routes[load.Route].Settings.From;

        // ---- Goods that people keep ------------------------------------------------------------------------

        /// <summary>Takes goods out of a region's store for someone who keeps them.</summary>
        public void TakeToKeep(int good, int region, long amount)
        {
            GoodsMarket market = _goods[good].Markets[region];
            if (amount < 0 || amount > market.Stock) throw new ArgumentOutOfRangeException(nameof(amount));
            market.Stock -= amount;
            market.BoughtToday += amount;
            _goods[good].Kept += amount;
        }

        /// <summary>Puts kept goods back on sale.</summary>
        public void GiveBack(int good, int region, long amount)
        {
            GoodsMarket market = _goods[good].Markets[region];
            if (amount < 0 || amount > _goods[good].Kept) throw new ArgumentOutOfRangeException(nameof(amount));
            market.Stock += amount;
            market.SoldToday += amount;
            _goods[good].Kept -= amount;
        }

        /// <summary>Goods that somebody brings from another country and keeps, or that a business uses.</summary>
        public void BringIn(int good, long amount, bool toKeep)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            _goods[good].TotalImported += amount;
            if (toKeep) _goods[good].Kept += amount;
            else _goods[good].TotalUsed += amount;
        }

        /// <summary>Kept goods that leave for another country.</summary>
        public void TakeOut(int good, long amount)
        {
            if (amount < 0 || amount > _goods[good].Kept) throw new ArgumentOutOfRangeException(nameof(amount));
            _goods[good].Kept -= amount;
            _goods[good].TotalExported += amount;
        }

        /// <summary>Kept goods that went bad.</summary>
        public void Spoil(int good, long amount)
        {
            if (amount < 0 || amount > _goods[good].Kept) throw new ArgumentOutOfRangeException(nameof(amount));
            _goods[good].Kept -= amount;
            _goods[good].TotalUsed += amount;
        }

        /// <summary>What a buyer pays for this much at once, after the discount that a large sale needs.</summary>
        public Money SaleOf(int good, int region, long amount)
        {
            Money plain = Worth(good, region, amount);
            return plain - plain * Pressure(good, region, amount, _goods[good].Markets[region].SoldToday);
        }

        /// <summary>How much more people can buy or sell in a region today: together at most what it uses in 20 days.</summary>
        public long LeftToBuy(int good, int region) => Math.Max(0, DailyUse(_goods[good], region) * MostDays - _goods[good].Markets[region].BoughtToday);
        public long LeftToSell(int good, int region) => Math.Max(0, DailyUse(_goods[good], region) * MostDays - _goods[good].Markets[region].SoldToday);

        /// <summary>What a ton costs to keep for a day.</summary>
        public Money StoragePrice(int region) => _settings.Freight.StoragePrice * (_halls[region] * _macro!.PriceLevel);
        public Fix StorageRate(int region) => _halls[region];

        /// <summary>The average of all regions.</summary>
        public Fix StorageRate()
        {
            Fix sum = Fix.Zero;
            foreach (Fix hall in _halls) sum += hall;
            return sum / Fix.FromInt(_halls.Length);
        }

        /// <summary>Tons that people can rent room for in one region.</summary>
        public long StorageRoom => Part(_settings.Freight.StorageRoom, _growth);

        // ---- What carriers earn ----------------------------------------------------------------------------

        /// <summary>The price of freight by one way against normal, in one region or everywhere with -1.</summary>
        public Fix RateOf(int way, int region = -1)
        {
            Fix sum = Fix.Zero;
            int count = 0;
            foreach (Route route in _routes)
            {
                if (route.Settings.Way != way || (region >= 0 && route.Settings.From != region && route.Settings.To != region)) continue;
                sum += route.Rate;
                count++;
            }
            return count == 0 ? Fix.One : sum / Fix.FromInt(count);
        }

        /// <summary>How much is moved by one way in one region against a usual day, at most double.</summary>
        public Fix TrafficOf(int way, int region)
        {
            long moved = 0, usual = 0;
            foreach (Route route in _routes)
            {
                if (route.Settings.Way != way || (route.Settings.From != region && route.Settings.To != region)) continue;
                moved += route.Traffic;
                usual += Part(RoomOf(route), _settings.Freight.Ways[way].Busy * UsualTraffic);
            }
            return usual == 0 ? Fix.One : Fix.Min(Fix.FromInt(2), Fix.FromRaw(WideMath.MulDiv(moved, Fix.Scale, usual)));
        }

        // ---- Every day -------------------------------------------------------------------------------------

        private void StepRoutes(GameDate today, List<GoodsNews>? news)
        {
            foreach (Route route in _routes)
            {
                route.Sent = route.Asked;
                route.Asked = 0;
            }
            if (_rng == null) return;
            int kept = 0;
            for (int i = 0; i < _loads.Count; i++)
            {
                Shipment load = _loads[i];
                if (today < load.Arrives)
                {
                    _loads[kept++] = load;
                    continue;
                }
                Good good = _goods[load.Good];
                GoodsMarket market = good.Markets[HeadedFor(load)];
                market.Stock += load.Amount;
                good.OnTheWay -= load.Amount;
                if (load.Late == 0) market.OnTheWay -= load.Amount;
            }
            _loads.RemoveRange(kept, _loads.Count - kept);
            for (int i = _sent.Count - 1; i >= 0; i--)
            {
                if (today < _sent[i].Arrives) continue;
                Arrived.Add(_sent[i]);
                _sent.RemoveAt(i);
            }
            foreach (Route route in _routes)
            {
                if (route.Blocked > Fix.Zero && today >= route.BlockedUntil)
                {
                    route.Blocked = Fix.Zero;
                    route.Delay = 0;
                }
                FreightWay way = _settings.Freight.Ways[route.Settings.Way];
                if (_rng.Chance(way.TroublesAYear / Fix.FromInt(365)) && route.Blocked == Fix.Zero)
                    Block(route, Fix.FromInt(50 + _rng.NextBelow(51)) * Hundredth, 2 + (int)_rng.NextBelow(way.LongestDelay - 1), today, news);
            }
        }

        /// <summary>Closes part of a route. Everything on it comes later.</summary>
        internal void Block(Route route, Fix share, int days, GameDate today, List<GoodsNews>? news)
        {
            route.Blocked = share;
            route.Delay = days;
            route.BlockedUntil = today.AddDays(days + days / 2);
            foreach (Shipment load in _loads)
            {
                if (load.Route != route.Index) continue;

                // Buyers stop counting on a late load.
                if (load.Late == 0) _goods[load.Good].Markets[HeadedFor(load)].OnTheWay -= load.Amount;
                Hold(load, days);
            }
            foreach (Shipment load in _sent) if (load.Route == route.Index) Hold(load, days);
            news?.Add(new GoodsNews(-1, route.Index, GoodsNewsKind.RouteTrouble, share));
        }

        private static void Hold(Shipment load, int days)
        {
            load.Arrives = load.Arrives.AddDays(days);
            load.Late += days;
        }

        /// <summary>Every region is served from where the goods cost least once they have arrived.</summary>
        private void Move(Good good, GameDate today)
        {
            if (good.Settings.Moves == GoodMoves.Never) return;
            for (int to = 0; to < good.Markets.Count; to++)
            {
                // When the best way is full, the rest goes by the next best.
                Fix sent = Fix.Zero;
                for (int trip = 0; trip < MostTrips && Supply(good, to, today, ref sent); trip++) { }
            }
        }

        /// <summary>Sends one load to a region. Returns true when its route is now full and more is wanted.</summary>
        private bool Supply(Good good, int to, GameDate today, ref Fix sent)
        {
            int regions = good.Markets.Count;
            GoodsMarket market = good.Markets[to];
            Fix best = Fix.Zero;
            int from = -1;
            Route? by = null;
            for (int r = 0; r < regions; r++)
            {
                if (r == to) continue;
                Fix gap = market.Log - good.Markets[r].Log;
                if (gap <= best) continue;
                if (good.Settings.Moves == GoodMoves.Grid)
                {
                    if (gap - good.Settings.Freight <= best) continue;
                    best = gap - good.Settings.Freight;
                    from = r;
                    continue;
                }
                foreach (Route route in _between[r * regions + to])
                {
                    Fix gain = gap - good.Settings.Freight * route.Settings.Cost * route.Rate - _settings.Freight.Waiting * Fix.FromInt(route.Settings.Days);
                    if (gain <= best || FreeRoom(route) <= 0) continue;
                    best = gain;
                    from = r;
                    by = route;
                }
            }
            if (from < 0) return false;
            GoodsMarket source = good.Markets[from];
            Fix wanted = Fix.Min(by == null ? Fix.One : MostBrought, best * TraderSpeed * Fix.FromInt(2)) - sent;
            if (wanted <= Fix.Zero) return false;
            long moved = Math.Min(source.Stock / 6, Part(market.Need, wanted));
            if (moved <= 0) return false;
            bool full = false;
            if (by != null)
            {
                long kilograms = Kilograms(good.Index, moved), room = FreeRoom(by);
                if (kilograms > room)
                {
                    long fits = WideMath.MulDiv(moved, room, kilograms);
                    sent += wanted * Fix.Ratio(fits, moved);
                    moved = fits;
                    kilograms = room;
                    full = true;
                }
                by.Sent += kilograms;
            }
            if (moved <= 0) return full;
            source.Stock -= moved;
            source.MovedIn -= moved;
            market.MovedIn += moved;
            if (by == null || _rng == null)
            {
                market.Stock += moved;
                return full;
            }
            int days = DaysOn(by, today);
            var load = new Shipment { Good = good.Index, Amount = moved, Route = by.Index, Back = from == by.Settings.To, Left = today, Arrives = today.AddDays(days), Late = days - by.Settings.Days };
            _loads.Add(load);
            good.OnTheWay += moved;
            if (load.Late == 0) market.OnTheWay += moved;
            return full;
        }

        /// <summary>Prices of freight and storage follow how full routes and halls are.</summary>
        private void FinishRoutes(GameDate today)
        {
            Fix fuel = Fix.One + _settings.Freight.FuelShare * (_goods[_settings.Freight.Fuel].RealPrice - Fix.One);
            foreach (Route route in _routes)
            {
                route.Traffic += (route.Sent - route.Traffic) / TrafficDays;
                if (_rng == null) continue;
                Fix normal = _settings.Freight.Ways[route.Settings.Way].Busy * UsualTraffic;
                Fix busy = Share(route.Traffic, Math.Max(1, Part(RoomOf(route), Fix.One - route.Blocked * Fix.Ratio(1, 2))));
                Fix target = Fix.Clamp((Fix.One + (busy - normal) * RateRise) * fuel, LowestRate, HighestRate);
                route.Rate += (target - route.Rate) * RateSpeed;
                if (today.Weekday == 7) route.Record();
            }
            if (_rng == null) return;
            for (int r = 0; r < _halls.Length; r++)
            {
                long full = 0, usual = 0;
                foreach (Good good in _goods)
                {
                    if (good.Settings.Moves != GoodMoves.Loads) continue;
                    full += Kilograms(good.Index, good.Markets[r].Stock) / 1_000;
                    usual += Kilograms(good.Index, DailyUse(good, r) * good.Settings.StockDays) / 1_000;
                }
                Fix target = Fix.Clamp(Fix.One + (Share(full, Math.Max(1, usual)) - UsualStore) * HallRise, Fix.Ratio(6, 10), HighestRate);
                _halls[r] += (target - _halls[r]) * RateSpeed;
            }
        }

        /// <summary>A game that begins in a larger economy also has larger loads on the way.</summary>
        private void GrowLoads(Fix growth)
        {
            foreach (Shipment load in _loads) load.Amount = Part(load.Amount, growth);
            foreach (Route route in _routes) route.Traffic = Part(route.Traffic, growth);
            CountLoads();
        }

        private void CountLoads()
        {
            foreach (Good good in _goods)
            {
                good.OnTheWay = 0;
                foreach (GoodsMarket market in good.Markets) market.OnTheWay = 0;
            }
            foreach (Shipment load in _loads)
            {
                _goods[load.Good].OnTheWay += load.Amount;
                if (load.Late == 0) _goods[load.Good].Markets[HeadedFor(load)].OnTheWay += load.Amount;
            }
        }

        private void SyncFreight(StateSync s)
        {
            bool open = s.Value("open", true);

            // A game saved before there were routes. They open now, as busy as usual but with nothing on them,
            // because everything in that save is already in some region's store.
            if (!open)
            {
                _loads.Clear();
                _sent.Clear();
                CountLoads();
                return;
            }
            int count = _routes.Count, at = 0;
            s.List("routes", _routes, (x, route) =>
            {
                if (x.Loading)
                {
                    if (at >= count) throw new ArgumentException("This save has routes that this version of the game does not know.");
                    route = new Route(at, _settings.Freight.Routes[at]);
                    at++;
                }
                route.Sync(x);
                return route;
            });
            if (_routes.Count != count) throw new ArgumentException("This save has a different list of routes.");
            if (s.Loading) LinkRoutes();
            for (int r = 0; r < _halls.Length; r++) _halls[r] = s.Value("hall_" + r, _halls[r]);
            _lastLoad = s.Value("last_load", _lastLoad);
            s.List("sent", _sent, Shipment.Sync);

            // Traders have hundreds of loads on the way, so theirs are kept short.
            var packed = new List<long>();
            foreach (Shipment load in _loads)
            {
                packed.Add(load.Good * 1_000 + load.Route * 2 + (load.Back ? 1 : 0));
                packed.Add(load.Amount);
                packed.Add(load.Left.DayNumber);
                packed.Add(load.Arrives.DayNumber - load.Left.DayNumber);
                packed.Add(load.Late);
            }
            s.Packed("loads", packed);
            if (!s.Loading) return;
            if (packed.Count % 5 != 0) throw new ArgumentException("The loads in this save are incomplete.");
            _loads.Clear();
            for (int i = 0; i < packed.Count; i += 5)
            {
                var load = new Shipment
                {
                    Good = (int)(packed[i] / 1_000), Route = (int)(packed[i] % 1_000 / 2), Back = packed[i] % 2 == 1, Amount = packed[i + 1], Left = GameDate.FromDayNumber(packed[i + 2]),
                    Arrives = GameDate.FromDayNumber(packed[i + 2] + packed[i + 3]), Late = checked((int)packed[i + 4]),
                };
                if (load.Good < 0 || load.Good >= _settings.Goods.Count || load.Route >= _routes.Count || load.Amount < 0) throw new ArgumentException("This save has a load that this version of the game does not know.");
                _loads.Add(load);
            }
        }
    }
}
