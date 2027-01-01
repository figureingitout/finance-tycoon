using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;

namespace Tycoon.Sim.Goods
{
    /// <summary>
    /// Every good in every region, once a day. Makers follow today's price and costs, buyers take what they need,
    /// and the price moves with what is left in store. Traders and a foreign importer keep prices within reach.
    /// </summary>
    public sealed partial class GoodsEngine
    {
        /// <summary>The share of capacity that is used in normal times.</summary>
        internal static readonly Fix NormalRun = Fix.Ratio(85, 100);

        /// <summary>How much more makers produce for each 1% that the price is above their costs.</summary>
        private static readonly Fix MakersReact = Fix.Ratio(6, 10);
        private static readonly Fix LowestRun = Fix.Ratio(1, 10);
        private static readonly Fix CapacitySpeed = Fix.Ratio(4, 10_000);
        private static readonly Fix StockPull = Fix.Ratio(1, 100);
        private static readonly Fix FlowPull = Fix.Ratio(16, 100);
        private static readonly Fix MostDailyMove = Fix.Ratio(3, 100);

        /// <summary>The importer and traders move more, the more there is to earn. They move a full day of use at a gap of 10%.</summary>
        private static readonly Fix TraderSpeed = Fix.FromInt(10);
        private static readonly Fix WorldPull = Fix.Ratio(2, 1_000);

        /// <summary>Fashions, building booms and new uses. They come and go over about nine months.</summary>
        private static readonly Fix DemandSwing = Fix.Ratio(16, 10);
        private static readonly Fix DemandPull = Fix.Ratio(4, 1_000);
        private static readonly Fix LocalNoise = Fix.Ratio(3, 1_000);
        private static readonly Fix RootOfYear = Fix.Ratio(5234, 100_000);
        private static readonly Fix SpendingReach = Fix.Ratio(3, 2);

        /// <summary>The chance for one good in one region on one day, about once in sixteen years.</summary>
        private static readonly Fix TroubleChance = Fix.Ratio(17, 100_000);
        private static readonly Fix BigMove = Fix.Ratio(25, 100);
        private static readonly Fix Hundredth = Fix.Ratio(1, 100);
        private const int OpeningDays = 364;
        private const int QuietDays = 150;
        private const int MostDays = 20;

        private readonly GoodsPlan _plan;
        private readonly GoodsSettings _settings;
        private readonly Rng? _rng;
        private readonly MacroEngine? _macro;
        private readonly List<Good> _goods = new List<Good>();
        private readonly Fix[] _pulls;

        /// <summary>How much more is used than at the start of the era, with everything growing.</summary>
        private Fix _growth = Fix.One;

        /// <summary>The average price at the last monthly look, for inflation.</summary>
        private Fix _indexBefore = Fix.One;

        /// <summary>A quiet country without surprises, only for finding out where prices settle.</summary>
        internal GoodsEngine(GoodsPlan plan)
        {
            _plan = plan;
            _settings = plan.Settings;
            _pulls = new Fix[_settings.Goods.Count];
            for (int g = 0; g < _settings.Goods.Count; g++)
            {
                var markets = new List<GoodsMarket>();
                foreach (GoodsMarket market in plan.Settled[g]) markets.Add(market.Copy());
                _goods.Add(new Good(g, _settings.Goods[g], markets));
                _pulls[g] = FlowPull / FixMath.Sqrt(Fix.FromInt(_settings.Goods[g].StockDays));
            }
            OpenRoutes();
        }

        /// <summary>Opens the markets after a year of trading, so that there is a past to look at.</summary>
        public GoodsEngine(GoodsPlan plan, Rng rng, MacroEngine macro, GameDate today) : this(plan)
        {
            _rng = rng;
            _macro = macro;
            Fix growth = macro.Size / macro.PriceLevel;
            for (int day = OpeningDays; day > 0; day--)
            {
                GameDate date = today.AddDays(-day);
                Work(Fix.One, date, null);
                Price();
                Record(date);
            }

            // A game from before there were goods starts them at today's size of the economy.
            _growth = growth;
            foreach (Good good in _goods)
            {
                good.TotalMade = good.TotalUsed = good.TotalImported = good.TotalExported = 0;
                foreach (GoodsMarket market in good.Markets)
                {
                    market.Capacity = Part(market.Capacity, growth);
                    market.Stock = Part(market.Stock, growth);
                }
            }
            GrowLoads(growth);
            foreach (Good good in _goods) good.Opening = good.Stock + good.OnTheWay;
            _indexBefore = Index();
        }

        public GoodsSettings Settings => _settings;
        public IReadOnlyList<Good> Goods => _goods;

        // ---- Prices ----------------------------------------------------------------------------------------

        /// <summary>Today's price in one region against the normal price at the start of the era.</summary>
        public Fix PriceIndex(int good, int region) => _goods[good].Markets[region].Level / _plan.Normal[good] * _macro!.PriceLevel;

        /// <summary>The same without inflation.</summary>
        internal Fix RealPriceOf(int good, int region) => _goods[good].Markets[region].Level / _plan.Normal[good];

        /// <summary>Today's price of one unit in one region.</summary>
        public Money PriceOf(int good, int region) => _settings.Goods[good].Price * PriceIndex(good, region);

        /// <summary>The average price of one unit across the country.</summary>
        public Money AveragePrice(int good) => _settings.Goods[good].Price * (_goods[good].RealPrice * _macro!.PriceLevel);

        /// <summary>What the importer charges for one unit.</summary>
        public Money ImportPrice(int good) => _settings.Goods[good].Price * (Ceiling(_goods[good]) / _plan.Normal[good] * _macro!.PriceLevel);

        /// <summary>What buying this much at once costs. A purchase of many days' worth pushes up its own price.</summary>
        public Money CostOf(int good, int region, long amount)
        {
            if (amount <= 0) return Money.Zero;
            Money plain = Worth(good, region, amount);
            return plain + plain * Pressure(good, region, amount, _goods[good].Markets[region].BoughtToday);
        }

        /// <summary>How far a deal moves its own price: 2% for each day of the region's use, on top of what was dealt earlier today.</summary>
        private static Fix PressureOf(long daily, long amount, long before) =>
            Fix.FromRaw(Math.Min(MostDays * 2 * Fix.Scale, WideMath.MulDiv(amount + Math.Min(before, daily * MostDays) * 2, Fix.Scale, daily))) * Fix.Ratio(2, 100);

        private Fix Pressure(int good, int region, long amount, long before) => PressureOf(DailyUse(_goods[good], region), amount, before);

        /// <summary>This much at today's price, without moving the price.</summary>
        public Money Worth(int good, int region, long amount) =>
            Money.FromCents(WideMath.MulDiv(WideMath.MulDiv(amount, _settings.Goods[good].Price.Cents, 1_000), PriceIndex(good, region).Raw, Fix.Scale));

        /// <summary>The average price of all goods against normal, by how much of each is bought.</summary>
        public Fix Index()
        {
            long total = 0;
            Fix sum = Fix.Zero;
            foreach (Good good in _goods)
            {
                long weight = good.Settings.YearlySales.Cents / 100_000_000;
                total += weight;
                sum += Fix.FromInt(weight) * good.RealPrice;
            }
            return sum / Fix.FromInt(total);
        }

        /// <summary>The change in the average price since the last call, for the monthly push on inflation.</summary>
        public Fix TakeIndexChange()
        {
            Fix now = Index(), change = now / _indexBefore - Fix.One;
            _indexBefore = now;
            return change;
        }

        /// <summary>How many days the store lasts at the usual pace.</summary>
        public Fix DaysInStore(int good)
        {
            long daily = 0;
            for (int r = 0; r < _settings.Regions.Count; r++) daily += DailyUse(_goods[good], r);
            return Fix.FromRaw(WideMath.MulDiv(_goods[good].Stock, Fix.Scale, Math.Max(1, daily)));
        }

        // ---- Companies buying and selling ------------------------------------------------------------------

        /// <summary>Takes goods out of a region's store. Whatever is not there comes from the importer.</summary>
        public void Buy(int good, int region, long amount)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            Good item = _goods[good];
            GoodsMarket market = item.Markets[region];
            long missing = Math.Max(0, amount - market.Stock);
            market.Stock -= amount - missing;
            item.TotalImported += missing;
            item.TotalUsed += amount;
            market.BoughtToday += amount;
        }

        /// <summary>Adds what a company made to a region's store.</summary>
        public void Deliver(int good, int region, long amount)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            Good item = _goods[good];
            item.Markets[region].Stock += amount;
            item.Markets[region].SoldToday += amount;
            item.TotalMade += amount;
        }

        /// <summary>Tells how much listed companies use, in money a year at normal prices. The rest of the country buys the remainder.</summary>
        public void SetCompanyUse(int good, Money yearly) =>
            _goods[good].Companies = WideMath.MulDiv(yearly.Cents / 365, 1_000, _settings.Goods[good].Price.Cents);

        // ---- Every day -------------------------------------------------------------------------------------

        public void StepDay(GameDate today, List<GoodsNews> news)
        {
            // Everyone sees steady growth coming, so makers build for it in time.
            Fix growth = _macro!.PotentialGrowth / Fix.FromInt(365);
            _growth += _growth * growth;
            foreach (Good good in _goods)
            {
                foreach (GoodsMarket market in good.Markets) market.Capacity += Part(market.Capacity, growth);
            }
            Work(Fix.Clamp(Fix.One + _macro.PublicGap * SpendingReach, Fix.Ratio(6, 10), Fix.Ratio(14, 10)), today, news);
            Price();
            Record(today);
            foreach (Good good in _goods) LookForBigMove(good, today, news);
        }

        internal void Settle()
        {
            Work(Fix.One, GameDate.FromDayNumber(0), null);
            Price();
        }

        /// <summary>Making, using, moving, importing and exporting.</summary>
        private void Work(Fix spending, GameDate today, List<GoodsNews>? news)
        {
            int regions = _settings.Regions.Count;
            StepRoutes(today, news);
            foreach (Good good in _goods)
            {
                if (_rng != null) Surprise(good, today, news);
                for (int r = 0; r < regions; r++) good.Markets[r].Need = FinalNeed(good, r, spending);
            }
            foreach (Good good in _goods)
            {
                List<GoodShare> inputs = good.Settings.Inputs;
                Fix[] perUnit = _plan.PerUnit[good.Index];
                for (int r = 0; r < regions; r++)
                {
                    GoodsMarket market = good.Markets[r];
                    Fix cost = Fix.One;
                    foreach (GoodShare input in inputs) cost += input.Share * (_goods[input.Good].Markets[r].Level - Fix.One);
                    Fix run = Fix.Clamp(NormalRun + NormalRun * MakersReact * (market.Level / cost - Fix.One), LowestRun, Fix.One);
                    market.Made = Part(market.Capacity, run * (Fix.One - market.Trouble));
                    for (int i = 0; i < inputs.Count; i++) _goods[inputs[i].Good].Markets[r].Need += Part(market.Made, perUnit[i]);

                    // Busy makers build more, and idle ones let old plants go.
                    market.Capacity += Part(market.Capacity, CapacitySpeed * (run / NormalRun - Fix.One));
                    good.TotalMade += market.Made;
                }
            }

            // Another good goes first each day, so that none is always left without room on a busy route.
            for (int i = 0; i < _goods.Count; i++) Trade(_goods[(int)((today.DayNumber + i) % _goods.Count)], today);
            FinishRoutes(today);
        }

        private long FinalNeed(Good good, int region, Fix spending)
        {
            long companies = good.Companies < 0 ? Part(_plan.CompanyUse[good.Index], _growth) : good.Companies;
            long plain = Part(_plan.OthersUse[good.Index], _growth) + companies;
            Fix wish = FixMath.Exp(-(good.Settings.Elasticity * good.Markets[region].Log)) * spending * FixMath.Exp(good.Demand);
            return Part(plain, _settings.Regions[region].Buyers * wish);
        }

        /// <summary>The usual pace of use in a region, at least a thousandth of a unit.</summary>
        private static long DailyUse(Good good, int region) => Math.Max(1, good.Markets[region].Used);

        private void Trade(Good good, GameDate today)
        {
            Fix ceiling = Ceiling(good), floor = Floor(good);
            foreach (GoodsMarket market in good.Markets)
            {
                market.Used = market.Need;
                market.MovedIn = 0;
                market.Imported = market.Exported = 0;
                market.Stock += market.Made - market.Need;
                if (_rng != null && market.Level > ceiling) market.Imported = Part(market.Need, Fix.Min(Fix.One, (market.Level / ceiling - Fix.One) * TraderSpeed));
                market.Imported = Math.Max(market.Imported, -market.Stock);
                market.Stock += market.Imported;
                if (_rng != null && market.Level < floor) market.Exported = Math.Min(market.Stock / 4, Part(market.Need, Fix.Min(Fix.One, (floor / market.Level - Fix.One) * TraderSpeed)));
                market.Stock -= market.Exported;
                good.TotalUsed += market.Used;
                good.TotalImported += market.Imported;
                good.TotalExported += market.Exported;
            }
            Move(good, today);
        }

        /// <summary>Moves every price with the day's shortage or surplus and with what is left in store.</summary>
        private void Price()
        {
            foreach (Good good in _goods)
            {
                foreach (GoodsMarket market in good.Markets)
                {
                    long need = Math.Max(1, market.Used + market.BoughtToday);
                    long came = market.Made + market.SoldToday + market.Imported + market.MovedIn - market.Exported;
                    Fix cover = Share(market.Stock + market.OnTheWay, need * good.Settings.StockDays), flow = Share(came, need);
                    Fix move = StockPull * (Fix.One - cover) + _pulls[good.Index] * (Fix.One - flow);
                    if (_rng != null) move += LocalNoise * _rng.NextNormal() * good.Settings.Swing * Fix.FromInt(5);
                    market.Log += Fix.Clamp(move, -MostDailyMove, MostDailyMove);
                    market.Level = FixMath.Exp(market.Log);
                    market.BoughtToday = market.SoldToday = 0;
                }
                good.RealPrice = AverageLevel(good.Index) / _plan.Normal[good.Index];
            }
        }

        /// <summary>At most 3, which is far beyond where the exact size matters.</summary>
        private static Fix Share(long part, long whole) =>
            part >= whole * 3 ? Fix.FromInt(3) : part <= -whole * 3 ? Fix.FromInt(-3) : Fix.FromRaw(WideMath.MulDiv(part, Fix.Scale, whole));

        internal Fix AverageLevel(int good)
        {
            Fix sum = Fix.Zero;
            for (int r = 0; r < _settings.Regions.Count; r++) sum += _settings.Regions[r].Buyers * _goods[good].Markets[r].Level;
            return sum;
        }

        private Fix Ceiling(Good good) => FixMath.Exp(good.World) * _plan.Normal[good.Index] * (Fix.One + _settings.ImportMarkup + good.Settings.Freight);
        private Fix Floor(Good good) => FixMath.Exp(good.World) * _plan.Normal[good.Index] * (Fix.One - _settings.ExportDiscount - good.Settings.Freight / Fix.FromInt(2));

        /// <summary>Stops part of the makers of one good in one region for a while. A share of zero gets them going again.</summary>
        public GoodsNews StopMakers(int good, int region, Fix share, GameDate until)
        {
            GoodsMarket market = _goods[good].Markets[region];
            market.Trouble = share;
            market.TroubleUntil = until;
            return new GoodsNews(good, region, GoodsNewsKind.Trouble, share);
        }

        /// <summary>The world price wanders, and now and then something goes wrong for makers in one region.</summary>
        private void Surprise(Good good, GameDate today, List<GoodsNews>? news)
        {
            good.World += good.Settings.Swing * RootOfYear * _rng!.NextNormal() - good.World * WorldPull;
            good.Demand += good.Settings.Swing * DemandSwing * RootOfYear * _rng.NextNormal() - good.Demand * DemandPull;
            for (int r = 0; r < _settings.Regions.Count; r++)
            {
                GoodsMarket market = good.Markets[r];
                if (market.Trouble > Fix.Zero && today >= market.TroubleUntil) market.Trouble = Fix.Zero;
                if (!_rng.Chance(TroubleChance) || market.Trouble > Fix.Zero || good.Settings.MadeIn[r] < Fix.Ratio(1, 10)) continue;
                market.Trouble = Fix.FromInt(20 + _rng.NextBelow(41)) * Hundredth;
                market.TroubleUntil = today.AddDays(20 + _rng.NextBelow(60));
                news?.Add(new GoodsNews(good.Index, r, GoodsNewsKind.Trouble, market.Trouble));
            }
        }

        private void Record(GameDate today)
        {
            foreach (Good good in _goods) good.Record((good.RealPrice * _macro!.PriceLevel).Raw / (Fix.Scale / Good.HistoryScale), today.Weekday == 7);
        }

        private static void LookForBigMove(Good good, GameDate today, List<GoodsNews> news)
        {
            if (today < good.QuietUntil || good.Days.Count < Good.DaysKept) return;
            Fix change = Fix.Ratio(good.Days[good.Days.Count - 1], good.Days[0]) - Fix.One;
            if (change < BigMove && change > -BigMove) return;
            news.Add(new GoodsNews(good.Index, -1, GoodsNewsKind.BigMove, change));
            good.QuietUntil = today.AddDays(QuietDays);
        }

        /// <summary>A share of an amount. It stays within 64 bits, which keeps a phone fast.</summary>
        internal static long Part(long amount, Fix share)
        {
            long millionths = share.Raw / 1_000;
            return amount > 1_000_000_000_000 || amount < -1_000_000_000_000 ? amount / 1_000 * millionths / 1_000 : amount * millionths / 1_000_000;
        }

        public void Sync(StateSync s)
        {
            _rng!.Sync(s);
            _growth = s.Value("growth", _growth);
            _indexBefore = s.Value("index_before", _indexBefore);
            s.Group("freight", SyncFreight);
            int count = _goods.Count, at = 0;
            s.List("goods", _goods, (sync, good) =>
            {
                if (sync.Loading)
                {
                    if (at >= count) throw new ArgumentException("This save has goods that this version of the game does not know.");
                    var markets = new List<GoodsMarket>();
                    foreach (GoodsMarket market in _plan.Settled[at]) markets.Add(market.Copy());
                    good = new Good(at, _settings.Goods[at], markets);
                    at++;
                }
                good.Sync(sync);
                return good;
            });
            if (_goods.Count != count) throw new ArgumentException("This save has a different list of goods.");
            if (s.Loading) CountLoads();
        }
    }
}
