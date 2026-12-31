using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.Contracts
{
    /// <summary>
    /// Works out what every contract is worth from public facts: what goods, indexes and interest rates are now, and
    /// where everybody can see them heading. It never sets a price. Contracts trade in the same order books as shares.
    /// </summary>
    public sealed class ContractEngine
    {
        /// <summary>The number of days whose average settles a contract on a good.</summary>
        public const int LastDays = 5;
        private const int EndDay = 20;
        private const int DaysInYear = 365;

        /// <summary>Prices are in ten-thousandths of a dollar.</summary>
        private const long PerDollar = 10_000;
        private const long Hundred = 100 * PerDollar;

        /// <summary>Weekends are like this hour of a weekday night.</summary>
        private const int QuietHour = 3;

        private static readonly Fix RootWorkdays = Fix.FromRaw(16_124_515_497);

        // Traders' moods: about a third of a normal day's move, half gone after two weeks. All dates share one, or trading
        // one date against another would be free money. Futures on shares and gold have none, as anyone can hold the real thing.
        private static readonly Fix MoodStays = Fix.Ratio(97, 100);
        private static readonly Fix MoodSwing = Fix.Ratio(424, 1000), GoodsMoodSwing = Fix.Ratio(80, 100);
        private const int CalmDays = 20;

        private readonly ContractsSettings _settings;
        private readonly MacroEngine _macro;
        private readonly GoodsEngine _goods;
        private readonly Exchange _exchange;
        private readonly Rng _rng;
        private readonly List<Contract> _contracts = new List<Contract>();
        private readonly List<GoodPast> _past = new List<GoodPast>();

        /// <summary>For each kind of contract on a fund: its index at the last close.</summary>
        private readonly List<long> _atClose = new List<long>();
        private GameDate _today;

        /// <summary>How far a fund's companies have moved since the last close.</summary>
        public Func<string, Fix>? MoveOfFund;

        /// <summary>The value of all listed companies together.</summary>
        public Func<long>? MarketLevel;

        /// <summary>The part of its price that a fund's companies, or all of them if the name is empty, will pay out in dividends until a day.</summary>
        public Func<string, GameDate, Fix>? PaidOutBy;

        /// <summary>For a fund, or all companies if the name is empty: what analysts think its companies are worth and what they traded at lately, as natural logarithms of the part of their last prices.</summary>
        public Func<string, (Fix Value, Fix Lately)>? ShareFacts;

        /// <summary>What the government pays to borrow for ten years, and how much of that is a mood that passes in a year.</summary>
        public Func<Fix>? LongRate;
        public Func<Fix>? LongRateMood;

        /// <summary>What events are expected to do beyond what the figures say.</summary>
        public PublicPulls? Pulls;

        public ContractEngine(ContractsSettings settings, MacroEngine macro, GoodsEngine goods, Exchange exchange, ForeignEngine foreign, Rng rng, GameDate today)
        {
            _settings = settings;
            _macro = macro;
            _goods = goods;
            _exchange = exchange;
            _rng = rng;
            Foreign = foreign;
            _today = today;
            foreach (Good good in goods.Goods) _past.Add(StartPast(good));
            foreach (ContractSettings item in settings.Contracts)
            {
                _atClose.Add(item.Price);
                for (int slot = 0; slot < Math.Max(1, item.Months); slot++)
                    _contracts.Add(new Contract(item, slot) { Ends = item.Months > 0 ? EndOf(slot, item.Months, today) : default });
            }
        }

        public ForeignEngine Foreign { get; }
        public ContractsSettings Settings => _settings;
        public IReadOnlyList<Contract> Contracts => _contracts;

        /// <summary>Lists everything. Call once the outside world is connected.</summary>
        public void List()
        {
            _hour = GameClock.MarketCloseHour;
            ListMissing();
        }

        private void List(Contract contract)
        {
            CountPayouts(contract);
            contract.Value = contract.Quoted = Worth(contract);
            contract.Listing = _exchange.AddContract(contract.Value, 1, Terms(contract));
            NoteListing(contract);
            SetVolume(contract);
        }

        private static ContractTerms Terms(Contract contract) => new ContractTerms(contract.Settings.Size, contract.Settings.Step, contract.Settings.ToOpen, contract.Settings.ToKeep, Exchange.RoundTo(contract.Settings.Step, contract.Quoted));

        public Contract? At(int listing) => listing >= 0 && listing < _byListing.Count ? _byListing[listing] : null;

        /// <summary>By place on the exchange. Contracts that joined later stand apart from the first ones.</summary>
        private readonly List<Contract?> _byListing = new List<Contract?>();

        private void NoteListing(Contract contract)
        {
            while (_byListing.Count <= contract.Listing) _byListing.Add(null);
            _byListing[contract.Listing] = contract;
        }

        private int _listed;

        /// <summary>Lists what this version of the game added after the game was saved.</summary>
        public IReadOnlyList<Contract> ListMissing()
        {
            var added = new List<Contract>();
            for (; _listed < _contracts.Count; _listed++)
            {
                List(_contracts[_listed]);
                added.Add(_contracts[_listed]);
            }
            return added;
        }

        public int Find(string id) => _contracts.Find(item => item.Id == id)?.Listing ?? -1;

        // ---- End dates -------------------------------------------------------------------------------------

        public static GameDate EndIn(int year, int quarter) => GameDate.Of(year, quarter * 3, EndDay).NextWorkday();

        /// <summary>The end date a slot trades on a day. Quarters take turns, so each keeps its slot.</summary>
        public static GameDate EndOf(int slot, int months, GameDate today)
        {
            int quarter = today.Year * 4 + today.Quarter - 1;
            if (EndIn(today.Year, today.Quarter) < today) quarter++;
            while (quarter % months != slot) quarter++;
            return EndIn(quarter / 4, quarter % 4 + 1);
        }

        /// <summary>A number of micro contracts as people say it, such as "2 contracts and 3 micros".</summary>
        public static string Words(long micros, int full)
        {
            long whole = full > 1 ? micros / full : 0, rest = micros - whole * full;
            string Many(long number, string one) => number.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " " + one + (number == 1 ? "" : "s");
            return whole == 0 ? Many(rest, "micro") : rest == 0 ? Many(whole, "contract") : Many(whole, "contract") + " and " + Many(rest, "micro");
        }

        private static string MonthOf(GameDate day) => day.Words.Substring(0, day.Words.IndexOf(' '));

        /// <summary>The name on a day in the past or now, such as "Crude oil, March 2027".</summary>
        public static string NameOn(Contract contract, GameDate day)
        {
            if (!contract.HasEnd) return contract.Settings.Name;
            GameDate end = EndOf(contract.Slot, contract.Settings.Months, day);
            return contract.Settings.Name + ", " + MonthOf(end) + " " + end.Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public string NameOf(Contract contract) => NameOn(contract, contract.HasEnd ? contract.Ends : _today);

        // ---- What they stand for ---------------------------------------------------------------------------

        /// <summary>The price today of what the contract is about.</summary>
        public long Spot(ContractSettings item)
        {
            switch (item.Kind)
            {
                case ContractKind.Currency: return Math.Max(Exchange.Tick, WideMath.MulDiv(item.Price, Foreign.Level(item.Of).Raw, Fix.Scale));
                case ContractKind.Good: return SpotOfGood(item);
                case ContractKind.Market: return MarketLevel!();
                case ContractKind.Fund: return Math.Max(Exchange.Tick, WideMath.MulDiv(_atClose[_settings.Contracts.IndexOf(item)], (Fix.One + MoveOfFund!(item.FundId)).Raw, Fix.Scale));
                case ContractKind.BaseRate: return FromRate(_macro.BaseRate);
                default: return FromRate(LongRate!());
            }
        }

        private long SpotOfGood(ContractSettings item)
        {
            Good good = _goods.Goods[item.Of];
            long normal = WideMath.MulDiv(good.Settings.Price.Cents * (PerDollar / 100), item.Quote.Raw, Fix.Scale);
            return Math.Max(Exchange.Tick, WideMath.MulDiv(normal, (good.RealPrice * _macro.PriceLevel).Raw, Fix.Scale));
        }

        private static long FromRate(Fix rate) => Hundred - rate.Raw / (Fix.Scale / Hundred);

        private static Fix Along(IReadOnlyList<int> days, long ahead, Func<int, Fix> at)
        {
            if (ahead <= 0) return Fix.Zero;
            int before = 0;
            Fix last = Fix.Zero;
            for (int i = 0; i < days.Count; i++)
            {
                Fix now = at(i);
                if (ahead <= days[i]) return last + (now - last) * Fix.Ratio(ahead - before, days[i] - before);
                before = days[i];
                last = now;
            }
            return last;
        }

        private static Fix Sum(List<Fix> weights, Fix[] facts)
        {
            Fix sum = Fix.Zero;
            for (int i = 0; i < facts.Length; i++) sum += weights[i] * facts[i];
            return sum;
        }

        /// <summary>What is known about a good's price, in the order of <see cref="ForecastTables"/>.</summary>
        public Fix[] FactsOf(int index)
        {
            Good good = _goods.Goods[index];
            GoodPast past = _past[index];
            Fix stopped = Fix.Zero, inputs = Fix.Zero;
            for (int r = 0; r < good.Markets.Count; r++) stopped += good.Markets[r].Trouble * good.Settings.MadeIn[r];
            foreach (GoodShare input in good.Settings.Inputs) inputs += input.Share * Newest(_past[input.Good].Prices);
            Fix abroad = FixMath.Ln(Fix.Max(Fix.Ratio(1, 1000), Fix.Ratio(_goods.ImportPrice(index).Cents, good.Settings.Price.Cents) / _macro.PriceLevel));
            var facts = new Fix[ForecastTables.GoodFacts];
            int at = 0;
            facts[at++] = Fix.One;
            facts[at++] = Newest(past.Prices);
            facts[at++] = Newest(past.Stores);
            facts[at++] = abroad;
            facts[at++] = stopped;
            facts[at++] = _macro.PublicGap;
            facts[at++] = inputs;
            foreach (int days in ForecastTables.PriceDays) facts[at++] = Change(past.Prices, days);
            foreach (int days in ForecastTables.StoreDays) facts[at++] = Change(past.Stores, days);
            foreach (int days in ForecastTables.InputDays)
            {
                foreach (GoodShare input in good.Settings.Inputs) facts[at] += input.Share * Change(_past[input.Good].Prices, days);
                at++;
            }
            return facts;
        }

        private static Fix Newest(List<long> past) => Fix.FromRaw(past[past.Count - 1]);
        private static Fix Change(List<long> past, int days) => Fix.FromRaw(past[past.Count - 1] - past[Math.Max(0, past.Count - 1 - days)]);

        private bool HasForecast(int index) => _settings.Forecasts.Goods[index].Count > 0;

        private Fix ExpectedOfGood(int index, Fix[] facts, long days)
        {
            List<List<Fix>> tables = _settings.Forecasts.Goods[index];
            return Along(ForecastTables.GoodDays, days, i => Sum(tables[i], facts));
        }

        public Fix[] RateFacts() => new[]
        {
            Fix.One, _macro.BaseRate, _macro.ExpectedMove, _macro.PublicTarget, _macro.PublicInflation, _macro.PublicGap, _macro.LastPublished(MacroNewsKind.Gdp),
            Since(MacroNewsKind.RateDecision, 1), Since(MacroNewsKind.RateDecision, 3), Since(MacroNewsKind.Inflation, 1), Since(MacroNewsKind.Inflation, 3),
            Since(MacroNewsKind.Jobs, 1), Since(MacroNewsKind.Jobs, 3),
        };

        private Fix Since(MacroNewsKind kind, int releases) => _macro.LastPublished(kind) - _macro.PublishedBefore(kind, releases);

        /// <summary>
        /// Shares drift a little above their worth during the day and fall back at the next opening. Everyone knows, so
        /// the futures look through it. On the last day only the index itself counts.
        /// </summary>
        private Fix PassingGap(ContractSettings item, long days)
        {
            if (days <= 0) return Fix.Zero;
            List<List<Fix>> hours = _settings.Forecasts.Shares[_settings.Contracts.IndexOf(item)];
            if (hours.Count == 0) return Fix.Zero;
            (Fix value, Fix lately) = ShareFacts!(item.FundId);
            List<Fix> weights = hours[_today.IsWeekend ? QuietHour : _hour];
            return weights[0] + weights[1] * value + weights[2] * lately;
        }

        /// <summary>Rate decisions still to come, up to and including the last day.</summary>
        private int DecisionsBefore(GameDate end)
        {
            int count = 0;
            for (int month = _today.Year * 12 + _today.Month - 1; month <= end.Year * 12 + end.Month - 1; month++)
            {
                if (!MacroCalendar.HasRateDecision(month % 12 + 1)) continue;
                GameDate day = MacroCalendar.RateDecisionDay(month / 12, month % 12 + 1);
                if (day <= end && (day > _today || (day == _today && !_decided))) count++;
            }
            return count;
        }

        private bool _decided;
        private int _hour;

        /// <summary>What the contract should be worth on its last day, by everything the public knows.</summary>
        private long Worth(Contract contract)
        {
            ContractSettings item = contract.Settings;
            long spot = Spot(item);
            if (item.Kind == ContractKind.Currency) return spot;
            long days = contract.Ends.DayNumber - _today.DayNumber;
            switch (item.Kind)
            {
                case ContractKind.Good:
                    // Prices everywhere rise on the first of each month.
                    int months = contract.Ends.Year * 12 + contract.Ends.Month - _today.Year * 12 - _today.Month;
                    Fix rise = GoodIn(item.Of, days - LastDays / 2) + _macro.PublicInflation * Fix.Ratio(months, 12);
                    long ahead = WideMath.MulDiv(spot, FixMath.Exp(rise).Raw, Fix.Scale);
                    return days >= LastDays ? ahead : LastWeek(item, days, ahead);
                case ContractKind.BaseRate:
                    return FromRate(BaseRateOn(contract.Ends));
                case ContractKind.LongRate:
                    return FromRate(LongRateIn(days));
                default:
                    return WideMath.MulDiv(spot, (Fix.One + PassingGap(item, days) + _macro.BaseRate * Fix.Ratio(days, DaysInYear) - contract.PaidOut).Raw, Fix.Scale);
            }
        }

        /// <summary>What the public expects the base rate to be at the end of a day.</summary>
        public Fix BaseRateOn(GameDate day)
        {
            int meetings = DecisionsBefore(day);
            if (meetings == 0) return _macro.BaseRate;
            List<Fix> weights = _settings.Forecasts.BaseRate[Math.Min(meetings, ForecastTables.MostMeetings) - 1];
            return Fix.Clamp(Sum(weights, RateFacts()) + (Pulls?.BaseRate?.Invoke(day.DayNumber - _today.DayNumber) ?? Fix.Zero), _macro.MinBaseRate, _macro.MaxBaseRate);
        }

        /// <summary>What the public expects the government to pay for ten years, some days from now.</summary>
        public Fix LongRateIn(long days)
        {
            Fix[] facts = RateFacts();
            Fix change = Along(ForecastTables.LongRateDays, days, i => Sum(_settings.Forecasts.LongRate[i], facts));
            return LongRate!() + change + (Pulls?.LongRate?.Invoke(days) ?? Fix.Zero) - LongRateMood!() * (Fix.One - FixMath.Exp(-Fix.Ratio(days, DaysInYear)));
        }

        /// <summary>How far the public expects a good's price to rise in some days, as a power of e and without inflation.</summary>
        public Fix GoodIn(int index, long days) => ExpectedOfGood(index, FactsOf(index), days) + (Pulls?.Good?.Invoke(index, days) ?? Fix.Zero);

        /// <summary>In the last days part of the average is already known.</summary>
        private long LastWeek(ContractSettings item, long daysLeft, long ahead)
        {
            List<long> prices = _past[item.Of].Prices;
            long normal = WideMath.MulDiv(_goods.Goods[item.Of].Settings.Price.Cents * (PerDollar / 100), item.Quote.Raw, Fix.Scale), total = 0;
            int known = (int)(LastDays - daysLeft);
            for (int i = 0; i < known; i++)
                total += WideMath.MulDiv(normal, (FixMath.Exp(Fix.FromRaw(prices[prices.Count - 1 - i])) * _macro.PriceLevel).Raw, Fix.Scale);
            return (total + ahead * daysLeft) / LastDays;
        }

        /// <summary>The number a contract ends on.</summary>
        public long LastPrice(Contract contract) => Exchange.RoundPrice(Worth(contract));

        // ---- Timetable -------------------------------------------------------------------------------------

        private static GoodPast StartPast(Good good)
        {
            // The goods market keeps its own past, a little less exact than this one.
            var past = new GoodPast();
            int from = Math.Max(0, good.Days.Count - GoodPast.Kept);
            for (int i = from; i < good.Days.Count; i++) past.Prices.Add(FixMath.Ln(Fix.Ratio(Math.Max(1, good.Days[i]), good.Days[good.Days.Count - 1]) * good.RealPrice).Raw);
            return past;
        }

        private Fix StoreOf(Good good) => _goods.DaysInStore(good.Index) / Fix.FromInt(good.Settings.StockDays) - Fix.One;

        private static void Keep(List<long> list, Fix value)
        {
            list.Add(value.Raw);
            if (list.Count > GoodPast.Kept) list.RemoveAt(0);
        }

        /// <summary>For a new world: the facts so far, without a trading day.</summary>
        public void Begin()
        {
            foreach (Good good in _goods.Goods)
            {
                GoodPast past = _past[good.Index];
                if (past.Prices.Count == 0) Keep(past.Prices, FixMath.Ln(good.RealPrice));
                if (past.Stores.Count == 0) Keep(past.Stores, StoreOf(good));
            }
            foreach (Good good in _goods.Goods)
            {
                if (!HasForecast(good.Index)) continue;
                GoodPast past = _past[good.Index];
                past.Expected = Fix.FromRaw(past.Prices[past.Prices.Count - 1]) + ExpectedOfGood(good.Index, FactsOf(good.Index), 90);
            }
        }

        /// <summary>Early every morning, after the goods have traded.</summary>
        public void StepDay(GameDate today, List<ForeignNews> news)
        {
            _today = today;
            _decided = false;
            foreach (Good good in _goods.Goods)
            {
                GoodPast past = _past[good.Index];
                Keep(past.Prices, FixMath.Ln(good.RealPrice));
                Keep(past.Stores, StoreOf(good));
            }
            foreach (Good good in _goods.Goods)
            {
                if (!HasForecast(good.Index)) continue;
                GoodPast past = _past[good.Index];
                Fix now = Fix.FromRaw(past.Prices[past.Prices.Count - 1]) + ExpectedOfGood(good.Index, FactsOf(good.Index), 90);
                past.Moved = now - past.Expected;
                past.Expected = now;
            }
            foreach (Contract contract in _contracts) CountPayouts(contract);
            Foreign.StepDay(today, good => _past[good].Moved, news);
            if (!today.IsWeekend)
            {
                foreach (Contract contract in _contracts) contract.Mood *= MoodStays;
            }
        }

        private void CountPayouts(Contract contract)
        {
            ContractSettings item = contract.Settings;
            if (item.Kind == ContractKind.Market || item.Kind == ContractKind.Fund) contract.PaidOut = PaidOutBy!(item.FundId, contract.Ends);
        }

        /// <summary>News from home and abroad, at any hour.</summary>
        public void Hear(int hour, IReadOnlyList<MacroNews> home, List<ForeignNews> news)
        {
            foreach (MacroNews item in home)
            {
                if (item.Kind == MacroNewsKind.RateDecision) _decided = true;
            }
            Foreign.Hear(_today, hour, home, news);
        }

        /// <summary>Some minutes of a stretch of trading. Currencies move by themselves, and traders' moods move the rest a little.</summary>
        /// <param name="motion">How far prices usually move in this time, as a part of a day's move.</param>
        /// <param name="money">The same for other countries' money.</param>
        /// <param name="burst">How lively trading in one contract is now, by its place on the exchange.</param>
        public void Step(Fix motion, Fix money, Func<int, Fix> burst)
        {
            Foreign.Step(money);
            foreach (Contract contract in _contracts)
            {
                if (!contract.HasEnd || contract.Settings.Kind == ContractKind.Market || contract.Settings.Kind == ContractKind.Fund) continue;
                if (contract.Slot == 0) contract.Mood += _rng.NextNormal() * contract.Settings.Swing / RootWorkdays * (contract.Settings.Kind == ContractKind.Good ? GoodsMoodSwing : MoodSwing) * (motion * burst(contract.Listing));
                else contract.Mood = FirstOf(contract).Mood;
            }
        }

        /// <summary>The contract on the same thing that ends first in the list. All of them move together.</summary>
        public Contract FirstOf(Contract contract) => _contracts[_contracts.IndexOf(contract) - contract.Slot];

        public void Update(int hour)
        {
            _hour = hour;
            foreach (Contract contract in _contracts)
            {
                contract.Value = Value(contract);
                contract.Quoted = Move(contract.Value, Pressure(contract));
                _exchange.SetMark(contract.Listing, contract.Quoted);
            }
        }

        private long Value(Contract contract)
        {
            long worth = Worth(contract);
            if (contract.HasEnd) worth = Move(worth, contract.Mood * Fix.Min(Fix.One, Fix.Ratio(contract.Ends.DayNumber - _today.DayNumber, CalmDays)));
            return Math.Max(Exchange.Tick * 2, Math.Min(Exchange.HighestPrice / 2, worth));
        }

        private static long Move(long price, Fix by) => price + WideMath.MulDiv(price, by.Raw, Fix.Scale);

        /// <summary>A normal day's move.</summary>
        public static Fix DailySwing(ContractSettings item) => item.Swing / RootWorkdays;

        /// <summary>
        /// What players' own positions do to the price, for as long as they hold them. It works the same way in and out, so
        /// nobody gains by pushing.
        /// </summary>
        private Fix Pressure(Contract contract, long more = 0) => DailySwing(contract.Settings) * LargeOrders.Pressure(Fix.Ratio(_exchange.HeldByPlayers(contract.Listing) + more, _exchange.Listings[contract.Listing].NormalVolume));

        /// <summary>What a contract is quoted at once players hold this much more of it than now.</summary>
        public long QuotedWith(Contract contract, long more) => Move(contract.Value, Pressure(contract, more));

        /// <summary>Counts a large position that has just come or gone, instead of waiting for the next hour.</summary>
        public void Requote(Contract contract)
        {
            contract.Quoted = QuotedWith(contract, 0);
            _exchange.SetMark(contract.Listing, contract.Quoted);
        }

        /// <summary>The same future with the next later last day, or null when none trades yet.</summary>
        public Contract? After(Contract contract)
        {
            Contract? next = null;
            if (!contract.HasEnd) return null;
            foreach (Contract other in _contracts)
            {
                if (other.Settings == contract.Settings && other.Ends > contract.Ends && (next == null || other.Ends < next.Ends)) next = other;
            }
            return next;
        }

        /// <summary>After each close. Funds start the next day from today's level.</summary>
        public void Close()
        {
            for (int i = 0; i < _settings.Contracts.Count; i++)
            {
                if (_settings.Contracts[i].Kind == ContractKind.Fund) _atClose[i] = Spot(_settings.Contracts[i]);
            }
        }

        /// <summary>The end date is over, and the next one takes its place.</summary>
        public void Renew(Contract contract)
        {
            contract.Ends = EndOf(contract.Slot, contract.Settings.Months, contract.Ends.AddDays(1));
            CountPayouts(contract);
            contract.Value = Value(contract);
            contract.Quoted = Move(contract.Value, Pressure(contract));
            _exchange.SetMark(contract.Listing, contract.Quoted);
            SetVolume(contract);
        }

        public void SetVolumes()
        {
            foreach (Contract contract in _contracts) SetVolume(contract);
        }

        private void SetVolume(Contract contract)
        {
            Money one = Exchange.Cost(Exchange.RoundPrice(contract.Value), contract.Settings.Size);
            _exchange.SetNormalVolume(contract.Listing, Math.Max(10, (contract.Settings.Daily * _macro.Size).Cents / Math.Max(1, one.Cents)));
        }

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            _today = s.Value("today", _today);
            _decided = s.Value("decided", _decided);
            _hour = s.Value("hour", _hour);
            s.Group("foreign", Foreign.Sync);
            int kinds = _atClose.Count;
            s.Packed("at_close", _atClose);
            if (_atClose.Count > kinds) throw new ArgumentException("This save has different contracts.");
            while (_atClose.Count < kinds) _atClose.Add(_settings.Contracts[_atClose.Count].Price);
            int at = 0, count = _past.Count;
            s.List("past", _past, (x, past) =>
            {
                past ??= new GoodPast();
                past.Sync(x);
                return past;
            });
            if (_past.Count != count) throw new ArgumentException("This save has a different list of goods.");
            count = _contracts.Count;
            var known = new List<Contract>(_contracts);
            s.List("contracts", _contracts, (x, contract) =>
            {
                if (x.Loading)
                {
                    if (at >= count) throw new ArgumentException("This save has more contracts than this version of the game.");
                    contract = known[at++];
                }
                contract.Sync(x);
                return contract;
            });
            if (!s.Loading) return;
            _byListing.Clear();
            _listed = _contracts.Count;
            foreach (Contract contract in _contracts)
            {
                NoteListing(contract);
                _exchange.SetTerms(contract.Listing, Terms(contract));
            }
            for (int i = _listed; i < count; i++) _contracts.Add(known[i]);
        }
    }
}
