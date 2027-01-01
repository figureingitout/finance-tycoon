using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;

namespace Tycoon.Sim.Goods
{
    /// <summary>One load between the player's country and another one.</summary>
    public sealed class TradeLoad
    {
        public int Number { get; internal set; }
        public int Good { get; internal set; }

        /// <summary>Thousandths of a unit.</summary>
        public long Amount { get; internal set; }
        public int Country { get; internal set; }

        /// <summary>The region at home where it began or is going.</summary>
        public int Region { get; internal set; }

        /// <summary>True when it goes to the other country and is sold there.</summary>
        public bool IsExport { get; internal set; }
        public int Way { get; internal set; }
        public GameDate Left { get; internal set; }
        public GameDate Arrives { get; internal set; }
        public int Late { get; internal set; }
        public ActorId Owner { get; internal set; }

        /// <summary>The account that pays for storage, or that the sale abroad is paid into.</summary>
        public int PaysFrom { get; internal set; }

        /// <summary>The business it is for, or zero.</summary>
        public int Firm { get; internal set; }

        /// <summary>What the goods, the customs and the trip have cost.</summary>
        public Money Cost { get; internal set; }

        internal static TradeLoad Sync(StateSync s, TradeLoad load)
        {
            load ??= new TradeLoad();
            load.Number = s.Value("number", load.Number);
            load.Good = s.Value("good", load.Good);
            load.Amount = s.Value("amount", load.Amount);
            load.Country = s.Value("country", load.Country);
            load.Region = s.Value("region", load.Region);
            load.IsExport = s.Value("export", load.IsExport);
            load.Way = s.Value("way", load.Way);
            load.Left = s.Value("left", load.Left);
            load.Arrives = s.Value("arrives", load.Arrives);
            load.Late = s.Value("late", load.Late);
            load.Owner = new ActorId(s.Value("owner", load.Owner.Value));
            load.PaysFrom = s.Value("pays_from", load.PaysFrom);
            load.Firm = s.Value("firm", load.Firm);
            load.Cost = s.Value("cost", load.Cost);
            return load;
        }
    }

    /// <summary>
    /// What goods cost in other countries. Each good has one price in each country. It stays close to the price at home,
    /// follows the world market and the country's money a little, and wanders on its own. Makers there sell for less than at
    /// home by about what customs and the trip cost, so an ordinary load loses a little and only a good moment pays.
    /// Other traders see the best deals too, and close them within days.
    /// It has its own random numbers and changes nothing at home until somebody trades.
    /// </summary>
    public sealed class TradeEngine
    {
        private static readonly Fix HomeCounts = Fix.Ratio(88, 100), WorldCounts = Fix.Ratio(8, 100), MoneyCounts = Fix.Ratio(12, 100);
        private static readonly Fix Wander = Fix.Ratio(20, 1_000), Fades = Fix.Ratio(2, 100), DealMoves = Fix.Ratio(1, 100), MostMoved = Fix.Ratio(30, 100);

        /// <summary>What a trader gets for each day that money is on the way, less what traders always lose to be allowed to trade at all.</summary>
        private static readonly Fix Waits = Fix.Ratio(2, 1_000), Loses = Fix.Ratio(3, 100);
        /// <summary>Other traders want this much for a deal, a little more for each day it takes, and close this part of what is left of a better one each day.</summary>
        private static readonly Fix OthersWant = Fix.Ratio(5, 100), OthersWait = Fix.Ratio(5, 10_000), OthersClose = Fix.Ratio(25, 100);
        private static readonly Fix PerDay = Fix.Ratio(5, 100), SinglePrice = Fix.Ratio(12, 10);
        private const int MostDays = 20, MakersSell = 3;

        private readonly GoodsEngine _goods;
        private readonly TradeSettings _settings;
        private readonly MacroEngine _macro;
        private readonly Rng _rng;
        private readonly int _count;

        // One entry for each good in each country, country by country.
        private readonly long[] _local, _bought, _sold;
        private readonly Fix[] _place;

        /// <summary>What each country's money buys in goods against the first day, as a logarithm.</summary>
        private readonly Fix[] _money;
        private readonly Port[] _ports;
        private readonly Fix[] _rates;
        private readonly List<TradeLoad> _loads = new List<TradeLoad>();
        private int _lastLoad;

        private struct Port
        {
            public int Delay;
            public GameDate Until;
        }

        public TradeEngine(GoodsEngine goods, TradeSettings settings, MacroEngine macro, Rng rng)
        {
            _goods = goods;
            _settings = settings;
            _macro = macro;
            _rng = rng;
            _count = goods.Goods.Count;
            int all = _count * settings.Countries.Count;
            _local = new long[all];
            _bought = new long[all];
            _sold = new long[all];
            _place = new Fix[all];
            _money = new Fix[settings.Countries.Count];
            _rates = new Fix[settings.Ways.Count];
            _ports = new Port[settings.Countries.Count];
            for (int c = 0; c < _ports.Length; c++) _ports[c].Until = GameDate.FromDayNumber(0);
            for (int c = 0; c < settings.Countries.Count; c++)
            {
                for (int g = 0; g < _count; g++)
                {
                    if (!Moves(g))
                    {
                        // What cannot be sent, such as power and concrete, is half local work.
                        _place[c * _count + g] = FixMath.Ln((Fix.One + settings.Countries[c].Costs) * Fix.Ratio(1, 2));
                        continue;
                    }
                    int makes = settings.Countries[c].Makes[g];
                    Fix trip = CheapestTrip(c, g);
                    if (makes > 0) _place[c * _count + g] = -FixMath.Ln(Fix.One + settings.Duties[g] + trip);
                    if (makes < 0) _place[c * _count + g] = FixMath.Ln(Fix.One + settings.Countries[c].Duty + trip);
                    _local[c * _count + g] = (SwingOf(g) * _rng.NextNormal()).Raw;
                }
            }
        }

        public TradeSettings Settings => _settings;
        public IReadOnlyList<TradeLoad> Loads => _loads;

        /// <summary>Loads that arrived today. The storage office hands them over and clears this.</summary>
        public List<TradeLoad> Arrived { get; } = new List<TradeLoad>();

        /// <summary>Countries whose ports got into trouble today.</summary>
        public List<int> Troubled { get; } = new List<int>();

        public bool Moves(int good) => _goods.Settings.Goods[good].Moves == GoodMoves.Loads;

        // ---- Prices ----------------------------------------------------------------------------------------

        private Fix SwingOf(int good) => Fix.Clamp(Wander * (_goods.Settings.Goods[good].Swing / Fix.Ratio(15, 100)), Fix.Ratio(8, 1_000), Fix.Ratio(25, 1_000));

        /// <summary>What a trip usually costs, as a part of the good's normal price and without papers.</summary>
        private Fix TripPart(int country, int region, int way, int good)
        {
            GoodSettings item = _goods.Settings.Goods[good];
            TradeWay by = _settings.Ways[way];
            Fix part = item.Freight * (by.Base + by.PerDay * Fix.FromInt(_settings.Countries[country].Days[way]![region])) * SinglePrice;
            if (by.PerTon > Money.Zero) part += Fix.FromRaw(WideMath.MulDiv(_goods.Kilograms(good, 1_000) * TonPrice(by, country, region).Cents, Fix.Scale, item.Price.Cents * 1_000));
            return part;
        }

        /// <summary>What the best way to get a good there usually costs, as a part of its price, with something for the days it takes.</summary>
        private Fix CheapestTrip(int country, int good)
        {
            Fix best = Fix.One;
            for (int w = 0; w < _settings.Ways.Count; w++)
            {
                if (!(_settings.Countries[country].Days[w] is int[] days)) continue;
                for (int r = 0; r < days.Length; r++)
                {
                    Fix cost = TripPart(country, r, w, good);
                    best = Fix.Min(best, cost + Waits * Fix.FromInt(days[r]));
                }
            }
            return best - Loses;
        }

        /// <summary>Tells what a country's money buys against the first day: above one when things there got dearer in dollars.</summary>
        public void SetMoney(int country, Fix level) => _money[country] = FixMath.Ln(Fix.Clamp(level, Fix.Ratio(1, 10), Fix.FromInt(10)));

        /// <summary>The price in a country against the normal price at the start of the era, without inflation at home.</summary>
        public Fix LevelOf(int country, int good)
        {
            Good item = _goods.Goods[good];
            int at = country * _count + good;
            return FixMath.Exp(FixMath.Ln(item.RealPrice) * HomeCounts + item.World * WorldCounts + _money[country] * MoneyCounts + _place[at] + Fix.FromRaw(_local[at]));
        }

        /// <summary>The same in an ordinary year.</summary>
        public Fix UsualOf(int country, int good) => FixMath.Exp(_place[country * _count + good]);

        /// <summary>Today's price of one unit there, in dollars and before customs.</summary>
        public Money PriceOf(int country, int good) => _goods.Settings.Goods[good].Price * (LevelOf(country, good) * _macro.PriceLevel);

        private Money Worth(int country, int good, long amount) =>
            Money.FromCents(WideMath.MulDiv(WideMath.MulDiv(amount, _goods.Settings.Goods[good].Price.Cents, 1_000), (LevelOf(country, good) * _macro.PriceLevel).Raw, Fix.Scale));

        /// <summary>What a day of trade in a good is in a country.</summary>
        private long Daily(int country, int good, bool selling)
        {
            long home = 0;
            foreach (GoodsMarket market in _goods.Goods[good].Markets) home += market.Used;
            TradeCountry item = _settings.Countries[country];
            long there = GoodsEngine.Part(home, item.Size);
            if (item.Makes[good] == (selling ? 1 : -1)) there *= MakersSell;
            return Math.Max(1, there);
        }

        private static Fix Pressure(long daily, long amount, long before) =>
            Fix.FromRaw(Math.Min(MostDays * 2 * Fix.Scale, WideMath.MulDiv(amount + before * 2, Fix.Scale, daily))) * PerDay;

        /// <summary>What buying this much at once costs there, before customs and the trip.</summary>
        public Money CostOf(int country, int good, long amount)
        {
            if (amount <= 0) return Money.Zero;
            Money plain = Worth(country, good, amount);
            return plain + plain * Pressure(Daily(country, good, true), amount, _bought[country * _count + good]);
        }

        public Money DutyOn(int good, Money price) => price * _settings.Duties[good];

        /// <summary>What a buyer there pays for this much at once, after that country's customs.</summary>
        public Money SaleOf(int country, int good, long amount)
        {
            if (amount <= 0) return Money.Zero;
            Money plain = Worth(country, good, amount);
            Fix off = Fix.Min(Fix.Ratio(9, 10), Pressure(Daily(country, good, false), amount, _sold[country * _count + good]));
            return (plain - plain * off) * (Fix.One / (Fix.One + _settings.Countries[country].Duty));
        }

        /// <summary>How much more people can buy there today.</summary>
        public long LeftToBuy(int country, int good) => Moves(good) ? Math.Max(0, Daily(country, good, true) * MostDays - _bought[country * _count + good]) : 0;

        /// <summary>How much more people can send there, after what is already on its way.</summary>
        public long LeftToSell(int country, int good)
        {
            if (!Moves(good)) return 0;
            long left = Daily(country, good, false) * MostDays - _sold[country * _count + good];
            foreach (TradeLoad load in _loads) if (load.IsExport && load.Country == country && load.Good == good) left -= load.Amount;
            return Math.Max(0, left);
        }

        // ---- Trips -----------------------------------------------------------------------------------------

        public bool Goes(int country, int way) => country >= 0 && way >= 0 && _settings.Countries[country].Days[way] != null;

        public int UsualDays(int country, int region, int way) => _settings.Countries[country].Days[way]![region];

        /// <summary>By how many days loads that leave today are late, and until when.</summary>
        public int DelayOf(int country, int way, GameDate today) =>
            _settings.Ways[way].Trouble.Length == 0 || today >= _ports[country].Until ? 0 : Math.Min(_ports[country].Delay, (int)(_ports[country].Until.DayNumber - today.DayNumber));
        public GameDate TroubleUntil(int country) => _ports[country].Until;

        public int DaysOf(int country, int region, int way, GameDate today) => UsualDays(country, region, way) + DelayOf(country, way, today);

        /// <summary>What a trip costs, with papers.</summary>
        public Money TripOf(int country, int region, int way, int good, long amount)
        {
            GoodSettings item = _goods.Settings.Goods[good];
            TradeWay by = _settings.Ways[way];
            Fix days = Fix.FromInt(UsualDays(country, region, way));
            Money worth = Money.FromCents(WideMath.MulDiv(amount, item.Price.Cents, 1_000));
            Money price = worth * (item.Freight * (by.Base + by.PerDay * days) * SinglePrice);
            if (by.PerTon > Money.Zero)
            {
                price += Money.FromCents(WideMath.MulDiv(_goods.Kilograms(good, amount), TonPrice(by, country, region).Cents, 1_000));
            }
            return (price * (by.Like < 0 ? Fix.One : _goods.RateOf(by.Like)) + _settings.Papers) * _macro.PriceLevel;
        }

        /// <summary>Planes carry what is far away for more, and the trip by ship says how far that is.</summary>
        private Money TonPrice(TradeWay way, int country, int region) => way.PerTon + way.PerTonDay * Fix.FromInt(FarBy(country, region));

        private int FarBy(int country, int region)
        {
            for (int w = 0; w < _settings.Ways.Count; w++)
                if (_settings.Ways[w].Trouble.Length > 0 && _settings.Countries[country].Days[w] is int[] days) return days[region];
            return 0;
        }

        /// <summary>Sends a load that its owner has already paid for.</summary>
        public TradeLoad Send(int good, long amount, int country, int region, int way, bool export, ActorId owner, int paysFrom, int firm, Money cost, GameDate today)
        {
            int late = DelayOf(country, way, today);
            var load = new TradeLoad
            {
                Number = ++_lastLoad, Good = good, Amount = amount, Country = country, Region = region, Way = way, IsExport = export, Owner = owner, PaysFrom = paysFrom, Firm = firm, Cost = cost,
                Left = today, Arrives = today.AddDays(UsualDays(country, region, way) + late), Late = late,
            };
            _loads.Add(load);
            return load;
        }

        public void TakeOff(TradeLoad load) => _loads.Remove(load);

        /// <summary>Somebody bought this much there today.</summary>
        public void Bought(int country, int good, long amount) => _bought[country * _count + good] += amount;
        public void Sold(int country, int good, long amount) => _sold[country * _count + good] += amount;

        // ---- Every day -------------------------------------------------------------------------------------

        public void StepDay(GameDate today)
        {
            for (int w = 0; w < _rates.Length; w++) if (_settings.Ways[w].Like >= 0) _rates[w] = _goods.RateOf(_settings.Ways[w].Like);
            for (int c = 0; c < _settings.Countries.Count; c++)
            {
                for (int g = 0; g < _count; g++)
                {
                    if (!Moves(g)) continue;
                    int at = c * _count + g;
                    Fix local = Fix.FromRaw(_local[at]);

                    // Large deals are still felt for weeks.
                    if (_bought[at] > 0) local += DealMoves * Fix.FromRaw(Math.Min(MostDays * Fix.Scale, WideMath.MulDiv(_bought[at], Fix.Scale, Daily(c, g, true))));
                    if (_sold[at] > 0) local -= DealMoves * Fix.FromRaw(Math.Min(MostDays * Fix.Scale, WideMath.MulDiv(_sold[at], Fix.Scale, Daily(c, g, false))));
                    _bought[at] = _sold[at] = 0;
                    local += SwingOf(g) * Fifth * _rng.NextNormal() - local * Fades;
                    if (_settings.Countries[c].Makes[g] != 0) local += OthersMove(c, g);
                    _local[at] = Fix.Clamp(local, -MostMoved, MostMoved).Raw;
                }
                Trouble(c, today);
            }
            for (int i = 0; i < _loads.Count;)
            {
                if (today < _loads[i].Arrives)
                {
                    i++;
                    continue;
                }
                Arrived.Add(_loads[i]);
                _loads.RemoveAt(i);
            }
        }

        /// <summary>By how much other traders move a price today, because they too see a deal that pays too well.</summary>
        private Fix OthersMove(int country, int good)
        {
            bool sells = _settings.Countries[country].Makes[good] > 0;
            Fix there = LevelOf(country, good), most = Fix.Zero;
            for (int w = 0; w < _settings.Ways.Count; w++)
            {
                if (!(_settings.Countries[country].Days[w] is int[] days)) continue;
                for (int r = 0; r < days.Length; r++)
                {
                    Fix trip = TripPart(country, r, w, good) * (_settings.Ways[w].Like < 0 ? Fix.One : _rates[w]), home = _goods.RealPriceOf(good, r);
                    Fix gain = sells ? home / (there * (Fix.One + _settings.Duties[good]) + trip) : there / (Fix.One + _settings.Countries[country].Duty) / (home + trip);
                    most = Fix.Max(most, gain - Fix.One - OthersWant - OthersWait * Fix.FromInt(days[r]));
                }
            }
            return (sells ? most : -most) * OthersClose;
        }

        /// <summary>With prices that forget 2% a day, this much news keeps the usual swing as it is: the root of twice 2%.</summary>
        private static readonly Fix Fifth = Fix.Ratio(2, 10);

        private void Trouble(int country, GameDate today)
        {
            for (int w = 0; w < _settings.Ways.Count; w++)
            {
                TradeWay way = _settings.Ways[w];
                if (way.Trouble.Length == 0 || !_rng.Chance(way.TroublesAYear / Fix.FromInt(365)) || today < _ports[country].Until) continue;
                Hold(country, w, 3 + (int)_rng.NextBelow(way.LongestDelay - 2), today);
            }
        }

        /// <summary>Loads to and from a country come this many days later.</summary>
        internal void Hold(int country, int way, int days, GameDate today)
        {
            _ports[country].Delay = days;
            _ports[country].Until = today.AddDays(days * 2);
            foreach (TradeLoad load in _loads)
            {
                if (load.Country != country || load.Way != way) continue;
                load.Arrives = load.Arrives.AddDays(days);
                load.Late += days;
            }
            Troubled.Add(country);
        }

        public void Sync(StateSync s)
        {
            _rng.Sync(s);
            _lastLoad = s.Value("last_load", _lastLoad);
            s.List("loads", _loads, TradeLoad.Sync);
            Pack(s, "local", _local);
            Pack(s, "bought", _bought);
            Pack(s, "sold", _sold);
            var ports = new List<long>();
            foreach (Port port in _ports)
            {
                ports.Add(port.Delay);
                ports.Add(port.Until.DayNumber);
            }
            s.Packed("ports", ports);
            if (!s.Loading) return;
            if (ports.Count != _ports.Length * 2) throw new ArgumentException("This save has a different list of countries to trade with.");
            for (int i = 0; i < _ports.Length; i++) _ports[i] = new Port { Delay = checked((int)ports[i * 2]), Until = GameDate.FromDayNumber(ports[i * 2 + 1]) };
            foreach (TradeLoad load in _loads)
            {
                if (load.Good < 0 || load.Good >= _count || load.Region < 0 || load.Region >= _goods.Settings.Regions.Count || load.Amount < 0 || load.Way < 0 || load.Way >= _settings.Ways.Count
                    || load.Country < 0 || load.Country >= _settings.Countries.Count || !Goes(load.Country, load.Way)) throw new ArgumentException("This save has a load from abroad that this version of the game does not know.");
            }
        }

        private static void Pack(StateSync s, string name, long[] values)
        {
            var list = new List<long>(values);
            s.Packed(name, list);
            if (!s.Loading) return;
            if (list.Count != values.Length) throw new ArgumentException("This save has different prices abroad than this version of the game knows.");
            for (int i = 0; i < values.Length; i++) values[i] = list[i];
        }
    }
}
