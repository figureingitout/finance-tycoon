using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>How the numbers of one fact are put together over a longer time.</summary>
    public enum FactKind
    {
        Sum = 0,
        Most = 1,
        Least = 2,
    }

    /// <summary>What a fact counts.</summary>
    public enum FactUnit
    {
        Count = 0,
        Dollars = 1,

        /// <summary>In hundredths of a percent.</summary>
        Percent = 2,
    }

    /// <summary>One number about the run, such as how much came in from rent.</summary>
    public readonly struct RunFact
    {
        public string Group { get; }
        public string Name { get; }
        public FactKind Kind { get; }
        public FactUnit Unit { get; }
        public long Value { get; }
        public RunFact(string group, string name, FactKind kind, FactUnit unit, long value) => (Group, Name, Kind, Unit, Value) = (group, name, kind, unit, value);
    }

    /// <summary>Something that should not happen, or hardly ever. The same thing is counted, and the largest one is told.</summary>
    public readonly struct OddThing
    {
        public string What { get; }
        public long Size { get; }
        public string Example { get; }
        public OddThing(string what, long size, string example) => (What, Size, Example) = (what, size, example);
    }

    /// <summary>
    /// Looks at every part of the run while somebody plays, for the game report: what brought money in, how trades ended, what
    /// happened in the world, sudden jumps, and numbers that cannot be right. It only looks, it is not saved, and it exists only
    /// after a report asked for it, so builds for players do none of this work.
    /// </summary>
    public sealed class RunWatch
    {
        // Beyond these the world is not the one the checks of the balance were made for. In hundredths of a percent.
        private const long HighInflation = 1_200, LowInflation = -400, ManyJobless = 1_800, HighRate = 1_800, IndexDay = 1_000, SmallDay = 15_000, LargeDay = 4_000, HomeYear = 3_500, BusinessMargin = 6_000;

        // Prices in another country against those at home: four times as dear, or a quarter. And a load this many days late.
        private const long FarDear = 40_000, FarCheap = 2_500, VeryLate = 45;
        private const long Jump = 2_000, LastHour = 23;
        private const int MessagesADay = 40, Most = 3_000;
        private static readonly Money LeastJump = Money.FromUnits(1_000), NearTheLargest = Money.FromUnits(40_000_000_000_000_000), LargeCompany = Money.FromUnits(50_000_000_000);
        private static readonly string[] PartNames = { "cash, savings and debts", "the broker", "businesses", "banks", "stored goods", "property", "boats, cars and other things" };

        private readonly GameWorld _world;
        private readonly Dictionary<int, Money> _worths = new Dictionary<int, Money>();
        private readonly Dictionary<int, int> _quarters = new Dictionary<int, int>();
        private readonly Dictionary<int, LoadSeen> _loads = new Dictionary<int, LoadSeen>();
        private readonly List<RunFact> _facts = new List<RunFact>();
        private readonly List<OddThing> _odd = new List<OddThing>();
        private readonly List<OwnMove> _jumps = new List<OwnMove>();
        private readonly Money[] _parts = new Money[PartNames.Length];
        private GameDate _day, _late;
        private TradeRecord? _trade;
        private Money _net;
        private long _index;
        private int _messages, _actions;

        /// <summary>A load of the player's on its way from or to another country, as it was last seen.</summary>
        private readonly struct LoadSeen
        {
            public readonly TradeLoad Load;
            public readonly int Late;
            public LoadSeen(TradeLoad load) => (Load, Late) = (load, load.Late);
        }

        internal RunWatch(GameWorld world)
        {
            _world = world;
            _day = _late = world.Today;
            _trade = NewestTrade();
            if (world.Trade != null) foreach (TradeLoad load in world.Trade.Loads) if (IsMine(load)) _loads[load.Number] = new LoadSeen(load);
            Remember();
        }

        // ---- What it noticed --------------------------------------------------------------------------------

        public bool IsEmpty => _facts.Count == 0 && _odd.Count == 0 && _jumps.Count == 0;

        /// <summary>Everything since somebody last asked. It is then forgotten.</summary>
        public void Take(Action<RunFact> fact, Action<OddThing> odd, Action<OwnMove> jump)
        {
            foreach (RunFact item in _facts) fact(item);
            foreach (OddThing item in _odd) odd(item);
            foreach (OwnMove item in _jumps) jump(item);
            _facts.Clear();
            _odd.Clear();
            _jumps.Clear();
        }

        private void Add(string group, string name, FactKind kind, FactUnit unit, long value)
        {
            if (_facts.Count < Most) _facts.Add(new RunFact(group, name, kind, unit, value));
        }

        private void Count(string group, string name, long value = 1) => Add(group, name, FactKind.Sum, FactUnit.Count, value);
        private void Dollars(string group, string name, Money value) => Add(group, name, FactKind.Sum, FactUnit.Dollars, value.Cents / 100);

        private void Range(string name, long percent)
        {
            Add("world", name + ", least", FactKind.Least, FactUnit.Percent, percent);
            Add("world", name + ", most", FactKind.Most, FactUnit.Percent, percent);
        }

        private void Odd(string what, long size, string example)
        {
            if (_odd.Count < Most) _odd.Add(new OddThing(what, size, _world.Today.Words + ": " + example));
        }

        // ---- Looking ----------------------------------------------------------------------------------------

        /// <summary>Something happened in the world, or the player got a message.</summary>
        internal void Happened(GameEvent item)
        {
            if (item.Kind == GameEventKind.Personal)
            {
                string topic = item.Notice.Topic.ToString();
                if (item.Notice.Kind != NoticeKind.Quiet)
                {
                    _messages++;
                    Count("messages", topic);
                }

                // Bills that were paid come as quiet messages. Other messages only speak of an amount.
                bool income = item.Notice.Kind == NoticeKind.Income, paid = item.Notice.Kind == NoticeKind.Payment || item.Notice.Kind == NoticeKind.Quiet;
                if (item.Notice.Amount != Money.Zero && (income || paid)) Dollars(income && item.Notice.Amount > Money.Zero ? "money in" : "money out", topic, Money.FromCents(Size(item.Notice.Amount)));
            }
            else if (item.Kind == GameEventKind.CompanyNews) Count("news", "company " + item.Company.Kind);
            else if (item.Kind == GameEventKind.MacroNews) Count("news", "economy " + item.News.Kind);
            else if (item.Kind == GameEventKind.GoodsNews) Count("news", "goods " + item.Goods.Kind);
            else if (item.Kind != GameEventKind.CommandAccepted && item.Kind != GameEventKind.CommandRejected) Count("news", item.Kind.ToString());
        }

        /// <summary>The player did something.</summary>
        internal void Acted() => _actions++;

        /// <summary>Call after time passed or the player did something. Most of the work is done once a game day.</summary>
        internal void Look()
        {
            LookAtTrades();
            LookAtLoads();
            if (_world.Hour == LastHour && _late != _world.Today) LookAtTheClose();
            if (_day == _world.Today) return;
            Count("world", "game days");
            LookAtWorth();
            LookAtEconomy();
            LookAtShares();
            LookAtBusinesses();
            if (_world.Today.Day == 2 && _world.HasEstate) LookAtHomes();
            if (_world.Today.Day == 3) LookAbroad();
            if (_world.LedgerSum() != Money.Zero) Odd("the books do not add up to zero", Size(_world.LedgerSum()), "off by " + _world.LedgerSum());
            if (_messages > MessagesADay) Odd("more than " + Whole(MessagesADay) + " messages in one game day", _messages, Whole(_messages) + " messages");
            Add("messages", "most in one game day", FactKind.Most, FactUnit.Count, _messages);
            _messages = _actions = 0;
            _day = _world.Today;
            Remember();
        }

        private void Remember()
        {
            Measure(_parts);
            _net = Sum(_parts);
            if (!_world.HasMarket) return;
            _index = _world.Index.Value;
            _worths.Clear();
            foreach (Company company in _world.Companies.Companies)
            {
                if (company.State == CompanyState.Listed) _worths[company.Listing] = WorthOf(company);
            }
        }

        /// <summary>What the player owns, minus debts, part by part. Together they are the net worth.</summary>
        internal static Money[] PartsOf(GameWorld world)
        {
            var parts = new Money[PartNames.Length];
            Measure(world, parts);
            return parts;
        }

        internal static string PartName(int part) => PartNames[part];

        private void Measure(Money[] parts) => Measure(_world, parts);

        private static void Measure(GameWorld world, Money[] parts)
        {
            Sim.Life.Person person = world.PlayerPerson;
            parts[1] = world.PlayerBroker is BrokerAccount broker ? world.Broker.HeldValue(broker) - world.Broker.ShortValue(broker) + world.Broker.Unsettled(broker) - broker.Loan : Money.Zero;
            parts[2] = world.HasFirms ? world.BusinessWorth(person) : Money.Zero;
            parts[3] = world.HasBanks ? world.BankWorth(person) : Money.Zero;
            parts[4] = world.GoodsWorth(person);
            parts[5] = world.HasEstate ? world.EstateWorth(person) : Money.Zero;
            parts[6] = world.ThingsWorth(person);
            parts[0] = world.NetWorthOf(person) - parts[1] - parts[2] - parts[3] - parts[4] - parts[5] - parts[6];
        }

        private static Money Sum(Money[] parts)
        {
            Money sum = Money.Zero;
            foreach (Money part in parts) sum += part;
            return sum;
        }

        /// <summary>A net worth that changes by a fifth in a day is a bargain, a present, a crash or a fault. Which one, the parts tell.</summary>
        private void LookAtWorth()
        {
            var now = new Money[PartNames.Length];
            Measure(now);
            Money net = Sum(now), change = net - _net;
            int most = 0;
            for (int i = 0; i < now.Length; i++)
            {
                Money moved = now[i] - _parts[i];
                if (moved != Money.Zero) Dollars("worth", PartNames[i], moved);
                if (Money.FromCents(Size(moved)) > Money.FromCents(Size(_parts[most] - now[most]))) most = i;
            }
            if (Size(net) > NearTheLargest.Cents) Odd("a net worth close to the largest amount there can be", Size(net) / 100, net.Said);
            long percent = Percent(change.Cents, Math.Max(100, Size(_net)));
            if (Size(change) < LeastJump.Cents || Math.Abs(percent) < Jump) return;
            _jumps.Add(new OwnMove((int)Math.Min(Math.Abs(percent), int.MaxValue), _world.Today.Words + ": " + _net.Said + " to " + net.Said + ", most of it " + PartNames[most] + " (" + (now[most] - _parts[most]).Said + "), " + Whole(_actions) + " things done that day"));
        }

        private void LookAtEconomy()
        {
            long inflation = Percent(_world.Macro.Inflation), jobless = Percent(_world.Macro.Unemployment), rate = Percent(_world.Macro.BaseRate);
            Range("inflation", inflation);
            Range("jobless", jobless);
            Range("base rate", rate);
            if (inflation > HighInflation || inflation < LowInflation) Odd("inflation far from usual", Math.Abs(inflation), Said(inflation));
            if (jobless > ManyJobless) Odd("very many people without work", jobless, Said(jobless));
            if (rate > HighRate) Odd("a very high base rate", rate, Said(rate));
        }

        private void LookAtShares()
        {
            if (!_world.HasMarket) return;
            long day = Percent(_world.Index.Value - _index, Math.Max(1, _index));
            Range("all shares in one day", day);
            if (Math.Abs(day) >= IndexDay) Odd("all shares together moved 10% or more in one day", Math.Abs(day), Said(day));
            foreach (Company company in _world.Companies.Companies)
            {
                if (company.State != CompanyState.Listed) continue;
                if (_world.Exchange.Listings[company.Listing].Last <= 0) Odd("a listed share that costs nothing", 1, NameOf(company));

                // The worth of all shares together, because a split changes the price of one.
                if (!_worths.TryGetValue(company.Listing, out Money before) || before <= Money.Zero) continue;
                long move = Percent((WorthOf(company) - before).Cents, before.Cents), size = Math.Abs(move);
                if (size >= 1_000) Count("world", "shares that moved 10% or more in a day");
                if (size >= 3_000) Count("world", "shares that moved 30% or more in a day");

                // The smallest companies double or halve on some days, as they should.
                bool large = before >= LargeCompany;
                if (size >= (large ? LargeDay : SmallDay)) Odd(large ? "a large company that moved 40% or more in one day" : "a share that moved 150% or more in one day", size, NameOf(company) + " " + Said(move) + ", worth " + before.Said + " before");
            }
        }

        /// <summary>Just before midnight, when the day's trading is done.</summary>
        private void LookAtTheClose()
        {
            _late = _world.Today;
            if (!_world.HasMarket || _world.Today.IsWeekend) return;
            foreach (Company company in _world.Companies.Companies)
            {
                Sim.Markets.Listing book = _world.Exchange.Listings[company.Listing];
                if (company.State != CompanyState.Listed) continue;
                if (book.IsHalted) Count("world", "shares paused at the end of a day");
                else if (book.VolumeToday == 0) Odd("a listed share that nobody traded all day", 1, NameOf(company));
            }
        }

        private void LookAtTrades()
        {
            TradeRecord? newest = NewestTrade();
            if (newest == null || ReferenceEquals(newest, _trade)) return;
            List<TradeRecord> history = _world.PlayerBroker!.History;
            for (int i = history.Count - 1; i >= 0 && !ReferenceEquals(history[i], _trade); i--)
            {
                TradeRecord trade = history[i];
                string kind = MarketReader.KindOf(_world, trade.Listing).ToString();
                Count("trades", kind + ", " + trade.Side);
                Dollars("trades", kind + ", value traded", trade.Value);
                if (trade.Side == TradeSide.Buy || trade.Side == TradeSide.Short || trade.Gain == Money.Zero) continue;
                Count("trades", kind + (trade.Gain > Money.Zero ? ", closed with a gain" : ", closed with a loss"));
                Dollars("trades", kind + (trade.Gain > Money.Zero ? ", gains" : ", losses"), trade.Gain);
            }
            _trade = newest;
        }

        private TradeRecord? NewestTrade() => _world.PlayerBroker is BrokerAccount account && account.History.Count > 0 ? account.History[account.History.Count - 1] : null;

        private void LookAtBusinesses()
        {
            if (!_world.HasFirms) return;
            foreach (Firm firm in _world.Firms.Firms)
            {
                if (firm.Owner != _world.Player || firm.Reports.Count == 0) continue;
                FirmReport quarter = firm.Reports[firm.Reports.Count - 1];
                int number = quarter.Year * 4 + quarter.Quarter;
                bool known = _quarters.TryGetValue(firm.Number, out int seen);
                _quarters[firm.Number] = number;
                if (!known || seen == number || quarter.Sales <= Money.Zero) continue;
                Money kept = quarter.OwnProfit;
                Count("businesses", firm.Kind.Id + (kept > Money.Zero ? ", quarters with a profit" : ", quarters with a loss"));
                Dollars("businesses", firm.Kind.Id + ", profit", kept);
                if (firm.IsAbroad)
                {
                    string there = _world.Trade!.Settings.Countries[firm.Country].Name;
                    Count("businesses abroad", there + (kept > Money.Zero ? ", quarters with a profit" : ", quarters with a loss"));
                    Dollars("businesses abroad", there + ", profit", kept);
                    Dollars("businesses abroad", "taxes paid there", quarter.Tax);
                }
                long margin = Percent(kept.Cents, quarter.Sales.Cents);
                if (margin >= BusinessMargin) Odd("a business that keeps 60% or more of its sales", margin, firm.Kind.Id + " keeps " + Said(margin) + " of " + quarter.Sales.Said);
            }
        }

        // ---- Other countries --------------------------------------------------------------------------------

        private bool IsMine(TradeLoad load) => load.Owner == _world.Player;
        private string CountryOf(TradeLoad load) => _world.Trade!.Settings.Countries[load.Country].Name;

        /// <summary>Loads from and to other countries: sent, arrived, late, and any that should have arrived but did not.</summary>
        private void LookAtLoads()
        {
            if (!(_world.Trade is TradeEngine trade) || (trade.Loads.Count == 0 && _loads.Count == 0)) return;
            var there = new HashSet<int>();
            foreach (TradeLoad load in trade.Loads)
            {
                if (!IsMine(load)) continue;
                there.Add(load.Number);
                if (!_loads.TryGetValue(load.Number, out LoadSeen seen))
                {
                    string way = (load.IsExport ? "to " : "from ") + CountryOf(load) + " by " + trade.Settings.Ways[load.Way].Id;
                    Count("goods abroad", "loads " + way);
                    Dollars("goods abroad", load.IsExport ? "cost of goods sent" : load.Firm != 0 ? "paid for businesses' orders" : "paid for goods and their trip", load.Cost);
                }
                if (load.Late != seen.Late) Count("goods abroad", "delays on the way");
                if (load.Late > seen.Late && load.Late >= VeryLate) Odd("a load " + Whole(VeryLate) + " days late or more", load.Late, CountryOf(load) + ", " + Whole(load.Late) + " days");
                if (load.Arrives.DayNumber < _world.Today.DayNumber - 1) Odd("a load that should have arrived and did not", _world.Today.DayNumber - load.Arrives.DayNumber, CountryOf(load) + ", due " + load.Arrives.Words);
                _loads[load.Number] = new LoadSeen(load);
            }
            if (_loads.Count == there.Count) return;
            var gone = new List<int>();
            foreach (KeyValuePair<int, LoadSeen> item in _loads) if (!there.Contains(item.Key)) gone.Add(item.Key);
            gone.Sort();
            foreach (int number in gone)
            {
                TradeLoad load = _loads[number].Load;
                _loads.Remove(number);
                Count("goods abroad", _world.Today.DayNumber < load.Arrives.DayNumber ? "loads given up on the way" : load.Late > 0 ? "loads arrived late" : "loads arrived on time");
            }
        }

        /// <summary>Once a month: whether prices and money in other countries stay where they can be.</summary>
        private void LookAbroad()
        {
            if (_world.HasEstate)
            {
                var costs = new Levels();
                foreach (Nation nation in _world.Estate.Map.Nations)
                {
                    Economy economy = _world.Estate.Market.EconomyOf(_world.Estate.Map.States[nation.State].Cities[0]);
                    LookAtLevel(ref costs, "a country that got far too dear or too cheap", Percent(economy.Level * economy.Rate / _world.Macro.PriceLevel), _world.Estate.Map.States[nation.State].Name);
                }
                Range("what a country costs against home, first day 100%", costs);
            }
            if (!(_world.Trade is TradeEngine trade)) return;
            var prices = new Levels();
            for (int good = 0; good < _world.Goods.Settings.Goods.Count; good++)
            {
                if (!trade.Moves(good)) continue;
                Money home = _world.Goods.AveragePrice(good);
                if (home <= Money.Zero) continue;
                for (int country = 0; country < trade.Settings.Countries.Count; country++)
                    LookAtLevel(ref prices, "a good that is far too dear or too cheap in another country", Percent(trade.PriceOf(country, good).Cents, home.Cents), _world.Goods.Settings.Goods[good].Name + ", " + trade.Settings.Countries[country].Name);
            }
            Range("goods in other countries against home", prices);
        }

        private struct Levels
        {
            public bool Any;
            public long Least, Most;
        }

        private void Range(string name, Levels levels)
        {
            if (!levels.Any) return;
            Add("world", name + ", least", FactKind.Least, FactUnit.Percent, levels.Least);
            Add("world", name + ", most", FactKind.Most, FactUnit.Percent, levels.Most);
        }

        private void LookAtLevel(ref Levels levels, string wrong, long level, string where)
        {
            levels = new Levels { Any = true, Least = levels.Any ? Math.Min(levels.Least, level) : level, Most = levels.Any ? Math.Max(levels.Most, level) : level };
            if (level >= FarDear || level <= FarCheap) Odd(wrong, level >= FarDear ? level : 100_000_000 / Math.Max(1, level), where + " " + Said(level));
        }

        private void LookAtHomes()
        {
            for (int city = 0; city < _world.Estate.Market.Cities.Count; city++)
            {
                List<long> prices = _world.Estate.Market.Cities[city].HomePrices;
                if (prices.Count < 13) continue;
                long now = prices[prices.Count - 1], before = prices[prices.Count - 13], year = Percent(now - before, Math.Max(1, before));
                Range("homes in one city in a year", year);
                if (Math.Abs(year) >= HomeYear) Odd("homes in one city changed 35% or more in a year", Math.Abs(year), _world.Estate.Map.Cities[city].Name + " " + Said(year));
            }
        }

        // ---- Numbers ----------------------------------------------------------------------------------------

        /// <summary>Names the player made up stay out of reports.</summary>
        private static string NameOf(Company company) => company.OwnSettings ? "a company the player founded" : company.Settings.Name;

        private Money WorthOf(Company company) => Exchange.Cost(_world.Exchange.Listings[company.Listing].Last, company.Shares);
        private static long Size(Money amount) => Math.Abs(amount.Cents);

        private static long Percent(long part, long whole)
        {
            decimal share = part * 10_000m / whole;
            return share > int.MaxValue ? int.MaxValue : share < -int.MaxValue ? -int.MaxValue : (long)share;
        }

        private static long Percent(Fix share) => (long)(share.ToDecimal() * 10_000m);
        private static string Said(long percent) => (percent / 100m).ToString("0.0", CultureInfo.InvariantCulture) + "%";
        private static string Whole(long number) => number.ToString(CultureInfo.InvariantCulture);
    }
}
