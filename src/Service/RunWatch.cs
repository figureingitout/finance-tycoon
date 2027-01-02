using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Coins;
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
        private const long HighInflation = 1_200, LowInflation = -400, ManyJobless = 1_800, HighRate = 1_800, IndexDay = 1_000, SmallDay = 15_000, LargeDay = 4_000, HomeYear = 3_500, BusinessMargin = 6_000, MuchForFunds = 4_000, CoinDay = 6_000;

        // Prices in another country against those at home: four times as dear, or a quarter. And a load this many days late.
        private const long FarDear = 40_000, FarCheap = 2_500, VeryLate = 45;
        private const long Jump = 2_000, LastHour = 23;
        private const int MessagesADay = 40, Most = 3_000;
        private static readonly Money LeastJump = Money.FromUnits(1_000), NearTheLargest = Money.FromUnits(40_000_000_000_000_000), LargeCompany = Money.FromUnits(50_000_000_000);
        private static readonly string[] PartNames = { "cash, savings and debts", "the broker", "businesses", "banks", "stored goods", "property", "boats, cars and other things", "the hedge fund", "the asset manager", "coins in their own wallet", "options", "giant projects" };

        private readonly GameWorld _world;
        private readonly Dictionary<int, Money> _worths = new Dictionary<int, Money>();
        private readonly Dictionary<int, int> _quarters = new Dictionary<int, int>();
        private readonly Dictionary<int, LoadSeen> _loads = new Dictionary<int, LoadSeen>();
        private readonly List<RunFact> _facts = new List<RunFact>();
        private readonly List<OddThing> _odd = new List<OddThing>();
        private readonly List<OwnMove> _jumps = new List<OwnMove>();
        private readonly List<Thing> _things = new List<Thing>();
        private readonly Dictionary<int, HomeLook> _homes = new Dictionary<int, HomeLook>();
        private readonly Money[] _parts = new Money[PartNames.Length];
        private GameDate _day, _late, _nextWeekOff, _nextParty;
        private TradeRecord? _trade;
        private OptionRecord? _option;

        /// <summary>What one main coin cost a day ago, by its place on the exchange, and the units its price was for.</summary>
        private readonly Dictionary<int, (long Price, int Power)> _coins = new Dictionary<int, (long, int)>();
        private Money _net;
        private long _index;
        private int _messages, _actions, _lastJob;
        private bool _acted;

        /// <summary>The last round at a casino that was counted, and every game since the watch began: rounds, bet, and how far off what is usual.</summary>
        private (int Visit, int Round) _round;
        private readonly GameLook[] _games = new GameLook[5];

        private struct GameLook
        {
            public int Rounds;
            public double Bet, Won, Share, Spread;
        }

        /// <summary>How a home of the player looked at the last look, and what had been paid for it.</summary>
        private struct HomeLook
        {
            public int Building, Style;
            public HomePaint Paint, Next;
            public bool Painting;
            public GameDate Since;
            public Money Paid;
        }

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
            _option = NewestOption();
            if (world.Trade != null) foreach (TradeLoad load in world.Trade.Loads) if (IsMine(load)) _loads[load.Number] = new LoadSeen(load);
            RememberThings();
            RememberGiants();
            RememberGiving();
            RememberHomes();
            RememberRound();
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
        internal void Acted()
        {
            _actions++;
            _acted = true;
        }

        /// <summary>Call after time passed or the player did something. Most of the work is done once a game day.</summary>
        internal void Look()
        {
            LookAtTrades();
            LookAtOptions();
            LookAtLoads();
            LookAtThings();
            LookAtGiants();
            LookAtCasino();
            if (_acted || _day != _world.Today) LookAtGiving();
            if (_acted || _day != _world.Today)
            {
                LookAtPaint();
                LookAtHerds();
            }
            _acted = false;
            if (_world.Hour == LastHour && _late != _world.Today) LookAtTheClose();
            if (_day == _world.Today) return;
            Count("world", "game days");
            LookAtWorth();
            LookAtEconomy();
            LookAtShares();
            LookAtCoins();
            LookAtBusinesses();
            LookAtInvestors();
            if (_world.Challenge != null) LookAtChallenge(_world.Challenge);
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
            _coins.Clear();
            if (!_world.HasCoins) return;
            foreach (Coin coin in _world.Coins.Coins) if (coin.Listing >= 0 && coin.State == CoinState.Trading) _coins[coin.Listing] = (_world.Exchange.Listings[coin.Listing].Last, coin.UnitPower);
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
            parts[7] = world.FundOf(world.Player) is OwnFund fund ? world.StakeIn(fund) : Money.Zero;
            parts[8] = world.ManagerWorth(person);
            parts[9] = world.PlayerBroker is BrokerAccount own ? world.Broker.WalletValue(own) : Money.Zero;
            parts[10] = world.PlayerBroker is BrokerAccount trader ? world.Broker.OptionValue(trader) : Money.Zero;
            parts[11] = world.GiantsWorth(person);
            parts[0] = world.NetWorthOf(person);
            for (int i = 1; i < parts.Length; i++) parts[0] -= parts[i];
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

        /// <summary>How far a challenge is, how it ends, and whether something turned up that it leaves out.</summary>
        private void LookAtChallenge(ChallengeInfo challenge)
        {
            string name = challenge.Id + ", ";
            GoalState goal = _world.Goal;
            long days = _world.Today.DayNumber - _world.Started.DayNumber;
            if (goal.IsDone)
            {
                if (goal.DoneOn != _world.Today) return;
                Count("challenges", name + (goal.Medal != Medal.None ? "won, " + goal.Medal : "lost, " + goal.Loss));
                Add("challenges", name + "days it took", FactKind.Most, FactUnit.Count, days);
                return;
            }
            Count("challenges", name + "game days");
            Add("challenges", name + "most done", FactKind.Most, FactUnit.Percent, Percent(_world.ChallengeProgress.Raw, Fix.Scale));
            if (!challenge.Allows(PlayArea.Shares) && _world.PlayerBroker is BrokerAccount broker && broker.Lots.Count > 0) Odd("something a challenge leaves out", broker.Lots.Count, challenge.Id + ", shares");
            if (!challenge.Allows(PlayArea.Businesses) && _world.HasFirms && _world.Firms.OwnersFirms(_world.Player).Count > 0) Odd("something a challenge leaves out", 1, challenge.Id + ", a business");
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

        /// <summary>Coins trade day and night, so each of them should have traded since yesterday, and none should be free.</summary>
        private void LookAtCoins()
        {
            if (!_world.HasCoins) return;
            int small = 0;
            foreach (Coin coin in _world.Coins.Coins)
            {
                if (coin.Listing < 0 || coin.State != CoinState.Trading) continue;
                if (coin.IsSmall) small++;
                long price = _world.Exchange.Listings[coin.Listing].Last;
                if (price <= 0) Odd("a coin that costs nothing and is not dead", 1, coin.Settings.Name);

                // After a day on which its units were split or joined the prices cannot be compared.
                if (!_coins.TryGetValue(coin.Listing, out (long Price, int Power) before) || before.Price <= 0 || before.Power != coin.UnitPower) continue;
                long move = Percent(price - before.Price, before.Price);
                if (Math.Abs(move) >= 1_000) Count("world", coin.IsSmall ? "small coins that moved 10% or more in a day" : "main coins that moved 10% or more in a day");
                if (!coin.IsSmall) Range("main coins in one day", move);
                if (!coin.IsSmall && Math.Abs(move) >= CoinDay) Odd("a main coin that moved 60% or more in one day", Math.Abs(move), coin.Settings.Name + " " + Said(move));
            }
            Add("world", "small coins, most", FactKind.Most, FactUnit.Count, small);
            Add("world", "small coins, least", FactKind.Least, FactUnit.Count, small);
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

        private void LookAtOptions()
        {
            OptionRecord? newest = NewestOption();
            if (newest == null || ReferenceEquals(newest, _option)) return;
            List<OptionRecord> history = _world.PlayerBroker!.OptionHistory;
            for (int i = history.Count - 1; i >= 0 && !ReferenceEquals(history[i], _option); i--)
            {
                OptionRecord item = history[i];
                string kind = item.Series.Call ? "Call" : "Put";
                Count("options", kind + ", " + item.Act);
                if (item.Paid != Money.Zero) Dollars("options", item.Paid > Money.Zero ? "paid" : "received", Money.FromCents(Size(item.Paid)));
                if (item.Gain != Money.Zero) Dollars("options", item.Gain > Money.Zero ? "gains" : "losses", item.Gain);
            }
            _option = newest;
        }

        private OptionRecord? NewestOption() => _world.PlayerBroker is BrokerAccount account && account.OptionHistory.Count > 0 ? account.OptionHistory[account.OptionHistory.Count - 1] : null;

        private TradeRecord? NewestTrade() => _world.PlayerBroker is BrokerAccount account && account.History.Count > 0 ? account.History[account.History.Count - 1] : null;

        /// <summary>What was bought and sold since the last look. A sale happens when the player does it, so today's prices are the ones it was sold for.</summary>
        private void LookAtThings()
        {
            if (!_world.HasThings) return;
            foreach (Thing thing in _things)
            {
                if (Has(_world.Things, thing)) continue;
                Money gets = _world.SalePriceOf(thing);
                Count("things", _world.KindOf(thing).Group + ", sold");
                Dollars("things", "sold for", gets);
                if (thing.Bought == _world.Today && gets > thing.Paid) Odd("a thing sold for more than it cost on the same day", (gets - thing.Paid).Cents / 100, thing.Kind + " cost " + thing.Paid.Said + " and brought " + gets.Said);
            }
            foreach (Thing thing in _world.Things)
            {
                if (Has(_things, thing)) continue;
                ThingKind kind = _world.KindOf(thing);
                Count("things", kind.Group + ", bought");
                Dollars("things", "paid for them", thing.Paid);
                if (thing.Paid < _world.PriceOf(kind)) Count("things", "bought for what dealers pay");
            }
            if (_world.NextWeekOff != _nextWeekOff) Count("things", "weeks off on them");
            if (_world.NextParty != _nextParty) Count("things", "parties on them");
            RememberThings();
        }

        /// <summary>How a giant project was at the last look.</summary>
        private struct GiantLook
        {
            public string Kind, Trouble;
            public int Parts, Titles;
            public bool IsShort;
            public Money Sells, Spent;
        }

        private readonly Dictionary<int, GiantLook> _giants = new Dictionary<int, GiantLook>();

        /// <summary>Giant projects: what was begun, finished and sold, and where the work stood still.</summary>
        private void LookAtGiants()
        {
            if (!_world.HasGiants || _world.Giants.Count == 0 && _giants.Count == 0) return;
            foreach (KeyValuePair<int, GiantLook> old in _giants)
            {
                if (GiantNow(old.Key) != null) continue;
                Count("giants", old.Value.Kind + ", sold");
                Dollars("giants", "sold for", old.Value.Sells);
            }
            foreach (Giant giant in _world.Giants)
            {
                if (giant.Owner != _world.Player) continue;
                if (!_giants.TryGetValue(giant.Number, out GiantLook was)) Count("giants", giant.Kind + ", begun");
                for (int i = was.Parts; i < giant.Parts.Count; i++)
                {
                    GiantStep step = _world.KindOf(giant).Steps[i];
                    Count("giants", giant.Kind + " " + step.Id + " " + step.Plans[giant.Parts[i].Plan].Id + ", finished");
                }
                if (giant.Spent > was.Spent) Dollars("giants", "paid for building", giant.Spent - was.Spent);
                if (giant.Trouble.Length > 0 && giant.Trouble != was.Trouble) Count("giants", giant.Kind + ", trouble: " + giant.Trouble);
                if (giant.IsShort && !was.IsShort) Count("giants", "work stood still without money");
                if (giant.Team != null && giant.Team.Titles > was.Titles) Count("giants", "titles won", giant.Team.Titles - was.Titles);
                if (giant.Done < Fix.Zero || giant.Done > Fix.One + Fix.Ratio(1, 100)) Odd("a giant project is done by less than nothing or more than all", 1, giant.Kind + " " + Whole(giant.Parts.Count));
            }
            RememberGiants();
        }

        private Giant? GiantNow(int number)
        {
            foreach (Giant giant in _world.Giants) if (giant.Number == number && giant.Owner == _world.Player) return giant;
            return null;
        }

        private void RememberGiants()
        {
            _giants.Clear();
            if (!_world.HasGiants) return;
            foreach (Giant giant in _world.Giants)
            {
                if (giant.Owner == _world.Player) _giants[giant.Number] = new GiantLook { Kind = giant.Kind, Trouble = giant.Trouble, Parts = giant.Parts.Count, Titles = giant.Team?.Titles ?? 0, IsShort = giant.IsShort, Sells = _world.SalePriceOf(giant), Spent = giant.Spent };
            }
        }

        private static bool Has(IReadOnlyList<Thing> list, Thing wanted)
        {
            foreach (Thing thing in list) if (ReferenceEquals(thing, wanted)) return true;
            return false;
        }

        private void RememberThings()
        {
            if (!_world.HasThings) return;
            _things.Clear();
            _things.AddRange(_world.Things);
            _nextWeekOff = _world.NextWeekOff;
            _nextParty = _world.NextParty;
        }

        private Money _given;
        private int _times;
        private Deed? _lastDeed;
        private readonly List<int> _named = new List<int>();

        /// <summary>What was given since the last look, and what people will remember.</summary>
        private void LookAtGiving()
        {
            if (!_world.HasGiving || !(_world.FindName(_world.Player) is GoodName name)) return;
            if (name.Times != _times) Count("giving", "gifts and parts of them", name.Times - _times);
            if (name.Given != _given) Dollars("giving", "given", name.Given - _given);
            foreach (NamedGift gift in _world.NamedGifts) if (gift.Giver == _world.Player && !_named.Contains(gift.Number)) Count("giving", gift.Cause + " " + gift.Gift + (gift.Owed > Money.Zero ? ", in parts" : ", at once"));
            foreach (int number in _named) if (!Stands(number)) Count("giving", "names that came down");
            for (int i = _lastDeed == null ? 0 : name.Deeds.IndexOf(_lastDeed) + 1; i < name.Deeds.Count; i++) Count("trust", name.Deeds[i].Kind.ToString());
            RememberGiving();
        }

        private bool Stands(int number)
        {
            foreach (NamedGift gift in _world.NamedGifts) if (gift.Number == number) return true;
            return false;
        }

        private void RememberGiving()
        {
            if (!_world.HasGiving) return;
            _named.Clear();
            foreach (NamedGift gift in _world.NamedGifts) if (gift.Giver == _world.Player) _named.Add(gift.Number);
            if (!(_world.FindName(_world.Player) is GoodName name)) return;
            (_given, _times) = (name.Given, name.Times);
            if (name.Deeds.Count > 0) _lastDeed = name.Deeds[name.Deeds.Count - 1];
        }

        private int _herdMonth;

        /// <summary>Homes that were ordered in a style, and painted houses. A look or a color that changes by itself is a fault.</summary>
        private void LookAtPaint()
        {
            if (!_world.HasEstate) return;
            MapSettings map = _world.Estate.Map;
            if (_world.HasFirms)
            {
                foreach (Job job in _world.Firms.Jobs)
                {
                    if (job.Number <= _lastJob || job.Client != _world.Player || job.Work != JobWork.New || map.Buildings[job.Building].Styles.Count == 0) continue;
                    Count("homes", "ordered " + StyleName(map.Buildings[job.Building], job.Style));
                }
            }
            foreach (Holding lot in _world.Estate.Holdings)
            {
                if (lot.Owner != _world.Player) continue;
                BuildingKind? kind = _world.Estate.KindOf(lot);
                string example = kind == null ? "an empty lot" : kind.Id;
                if (lot.Style < 0 || lot.Style > (kind?.Styles.Count ?? 0)) Odd("a home in a style that does not exist", lot.Style, example);
                if ((lot.Painting || !lot.Paint.IsOriginal) && kind?.TakesPaint != true) Odd("paint on something that is not a house", 1, example);
                if (lot.Painting && _world.Today > lot.PaintedOn) Odd("painters who do not finish", _world.Today.DayNumber - lot.PaintedOn.DayNumber, example + ", due " + lot.PaintedOn.Words);

                // Only the same building of the same owner can be compared.
                if (!_homes.TryGetValue(lot.Lot, out HomeLook before) || before.Since != lot.Since || before.Building != lot.Building) continue;
                if (before.Style != lot.Style) Odd("a home that changed its style by itself", 1, example + ", " + Whole(before.Style) + " to " + Whole(lot.Style));
                if (!before.Painting && lot.Painting)
                {
                    Money price = _world.Estate.PaintPrice(lot, lot.NextPaint), paid = lot.Paid - before.Paid;
                    Count("homes", "painters called");
                    Dollars("homes", "paid for paint", price);
                    if (_world.Today == _day && paid > price) Odd("paint that cost more than its price", (paid - price).Cents / 100, example + " paid " + paid.Said + " and the price was " + price.Said);
                }
                HomePaint expected = before.Painting && !lot.Painting ? before.Next : before.Paint;
                if (lot.Painting ? !lot.Paint.Equals(before.Paint) : !lot.Paint.Equals(expected)) Odd("a house in colors nobody ordered", 1, example + ", " + Whole(expected.Number) + " to " + Whole(lot.Paint.Number));
                if (before.Painting && !lot.Painting) Count("homes", "painted");
            }
            RememberHomes();
        }

        /// <summary>Animals on the player's land: how many months they were there, and what cannot be right.</summary>
        private void LookAtHerds()
        {
            if (!_world.HasAnimals) return;
            bool has = false;
            foreach (Holding lot in _world.Estate.Holdings)
            {
                if (lot.Herds.Count == 0) continue;
                if (lot.Owner == _world.Player) has = true;
                Fix room = _world.Estate.RoomFor(_world.Estate.GroundOf(lot)), taken = _world.Estate.RoomTaken(lot);
                if (taken > room * Fix.FromInt(2)) Odd("more animals than fit on the land", (taken - room).Raw / Fix.Scale, "room for " + Whole(room.Raw / Fix.Scale) + " cows");
                foreach (Herd herd in lot.Herds)
                {
                    if (herd.Grown < 1 || herd.Young < 0 || herd.Paid < Money.Zero) Odd("a herd with a wrong number", herd.Grown, herd.Kind + ", " + Whole(herd.Young) + " young, paid " + herd.Paid.Said);
                    if (herd.Young > 0 && (_world.Today.Month < 4 || _world.Today.Month > 10)) Odd("young animals outside their season", herd.Young, herd.Kind);
                }
            }
            if (has && _world.Today.Month != _herdMonth) Count("homes", "months with animals on a ranch");
            _herdMonth = _world.Today.Month;
        }

        private void RememberHomes()
        {
            _homes.Clear();
            if (_world.HasFirms) foreach (Job job in _world.Firms.Jobs) _lastJob = Math.Max(_lastJob, job.Number);
            if (!_world.HasEstate) return;
            foreach (Holding lot in _world.Estate.Holdings)
            {
                if (lot.Owner == _world.Player) _homes[lot.Lot] = new HomeLook { Building = lot.Building, Style = lot.Style, Paint = lot.Paint, Next = lot.NextPaint, Painting = lot.Painting, Since = lot.Since, Paid = lot.Paid };
            }
        }

        internal static string StyleName(BuildingKind kind, int style) => kind.StyleAt(style)?.Id ?? kind.Id + " in the first look";

        private void RememberRound()
        {
            // A hand that is still being played is counted when it is over.
            if (_world.HasCasinos && _world.GuestOf(_world.Player) is CasinoGuest guest) _round = (guest.Visits, guest.IsPlaying ? guest.Rounds - 1 : guest.Rounds);
        }

        /// <summary>Counts every round once it is over. A game that wins or loses far more than its rules say is a fault.</summary>
        private void LookAtCasino()
        {
            if (!_world.HasCasinos || !(_world.GuestOf(_world.Player) is CasinoGuest guest) || _round == (guest.Visits, guest.Rounds)) return;
            if (_round.Visit != guest.Visits)
            {
                Count("casino", guest.Firm > 0 ? "visits to the player's own" : "visits");
                _round = (guest.Visits, 0);
            }
            if (guest.IsPlaying || guest.Rounds == 0 || _round.Round == guest.Rounds) return;
            _round.Round = guest.Rounds;
            string game = guest.Game.ToString();
            Count("casino", game + ", rounds");
            Dollars("casino", game + ", bet", guest.Staked);
            Dollars("casino", game + ", paid out", guest.Paid);
            if (guest.Firm > 0) Dollars("casino", "won or lost by the player's own casinos", guest.Staked - guest.Paid);

            double bet = guest.Staked.Cents, share, spread;
            switch (guest.Game)
            {
                case CasinoGame.Blackjack: (share, spread) = ((double)Blackjack.Edge.ToDecimal() * bet, 1.4 * bet * bet); break;
                case CasinoGame.Roulette: (share, spread) = ((double)Roulette.Edge.ToDecimal() * bet, SpreadOf(guest.Bets, bet)); break;
                case CasinoGame.Holdem:
                    Dollars("casino", "taken from pots", Money.FromUnits(guest.Poker?.Taken ?? 0));
                    return;
                case CasinoGame.Slots: (share, spread) = ((1 - (double)_world.Settings.Casinos!.SlotReturn.ToDecimal()) * bet, _slotSpread ??= SpreadOf(_world.Settings.Casinos)); spread *= bet * bet; break;
                default: return;
            }
            ref GameLook look = ref _games[(int)guest.Game];
            look.Rounds++;
            look.Bet += bet;
            look.Won += guest.Paid.Cents - bet;
            look.Share += share;
            look.Spread += spread;
            if (look.Rounds < (guest.Game == CasinoGame.Slots ? 2_000 : 300)) return;

            // Bad play at blackjack loses more than the rules say, so there only winning too much is odd.
            double off = (look.Won + look.Share) / Math.Sqrt(look.Spread);
            if (off > 5 || (off < -5 && guest.Game != CasinoGame.Blackjack)) Odd("a casino game far from its rules", (long)Math.Abs(off), game + ", " + Whole(look.Rounds) + " rounds, " + Whole((long)(look.Bet / 100)) + " dollars bet, " + Whole((long)(look.Won / 100)) + " won");
        }

        private double? _slotSpread;

        /// <summary>How much a spin with these bets varies, over all places where the ball can land.</summary>
        private static double SpreadOf(List<RouletteBet> bets, double bet)
        {
            double sum = 0, squares = 0;
            for (int pocket = 0; pocket < Roulette.Pockets; pocket++)
            {
                double won = -bet;
                foreach (RouletteBet item in bets) if (Roulette.Covers(item.Spot, item.Which, pocket)) won += item.Stake.Cents * (1.0 + Roulette.Pays(item.Spot));
                sum += won;
                squares += won * won;
            }
            return squares / Roulette.Pockets - sum * sum / Roulette.Pockets / Roulette.Pockets;
        }

        /// <summary>The same for a pull of one dollar.</summary>
        private static double SpreadOf(CasinoSettings settings)
        {
            double squares = 0, stops = settings.Stops, back = (double)settings.SlotReturn.ToDecimal();
            foreach (SlotSymbol symbol in settings.Symbols)
            {
                double part = symbol.Stops / stops;
                squares += part * part * part * symbol.Pays * symbol.Pays + 3 * part * part * (1 - part) * symbol.Pair * symbol.Pair;
            }
            return squares - back * back;
        }

        private bool IsDealer(Firm firm) => _world.HasThings && _world.Settings.Things!.Dealers.Exists(dealer => dealer.Business == firm.Kind.Id);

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
                if (!known || seen == number) continue;

                // One that paid rent for the quarter before too was open all the time.
                bool wasOpen = firm.Sites > 0 && quarter.Rent > Money.Zero && firm.Reports.Count > 1 && firm.Reports[firm.Reports.Count - 2].Rent > Money.Zero;
                if (wasOpen && quarter.Sales <= Money.Zero && IsDealer(firm)) Odd("an open dealership that sold nothing for a quarter", 1, firm.Kind.Id + " with " + Whole(firm.Sites) + " places");
                if (quarter.Sales <= Money.Zero) continue;
                Money kept = quarter.OwnProfit;
                Count("businesses", firm.Kind.Id + (kept > Money.Zero ? ", quarters with a profit" : ", quarters with a loss"));
                Dollars("businesses", firm.Kind.Id + ", sales", quarter.Sales);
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

        /// <summary>Whether the private investors and hedge funds trade, live and stay a reasonable part of the market.</summary>
        private void LookAtInvestors()
        {
            if (!_world.HasInvestors) return;
            Count("investors", "trades of private investors", _world.Investors.TradesYesterday);
            if (_world.Investors.TradesYesterday == 0 && !_day.IsWeekend) Odd("a workday on which no private investor traded", 1, "none of " + Whole(_world.Investors.Count));
            if (_world.HasBuyers)
            {
                Add("investors", "homes and buildings they own, most", FactKind.Most, FactUnit.Count, _world.Buyers.Owned.Count);
                Add("investors", "homes and buildings they own, least", FactKind.Least, FactUnit.Count, _world.Buyers.Owned.Count);
            }
            Money largest = Money.Zero;
            int open = 0;
            foreach (HedgeFund fund in _world.HedgeFunds.Funds)
            {
                if (!fund.IsOpen) continue;
                open++;
                largest = Money.Max(largest, _world.HedgeFunds.WorthOf(fund));
            }
            Add("investors", "largest hedge fund", FactKind.Most, FactUnit.Dollars, largest.Cents / 100);
            Add("investors", "hedge funds open, least", FactKind.Least, FactUnit.Count, open);
            foreach (Company company in _world.Companies.Companies)
            {
                if (company.State != CompanyState.Listed) continue;
                long part = Percent(_world.HedgeFunds.HeldTogether(company.Listing), Math.Max(1, company.Shares));
                if (part >= MuchForFunds) Odd("a company of which hedge funds own 40% or more", part, NameOf(company) + " " + Said(part));
            }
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
