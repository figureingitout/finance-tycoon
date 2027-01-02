using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Runs the stock market many times. First without a player, to see whether prices behave like real ones. Then
    /// with simple computer players, each repeating one trick, to see whether any of them is a money machine.
    /// </summary>
    internal static class MassMarket
    {
        private enum Trick
        {
            /// <summary>Nobody trades. Only the market is measured.</summary>
            None = 0,

            /// <summary>Buys a bit of everything and waits. The one that others are compared with.</summary>
            Hold = 1,

            /// <summary>The same with a broker loan.</summary>
            HoldBorrowed = 2,

            /// <summary>Buys the evening before a dividend and sells the next day.</summary>
            Dividends = 3,

            /// <summary>Trades in the direction of each surprise after results come out.</summary>
            Results = 4,

            /// <summary>Buys whatever fell most yesterday and sells it a day later.</summary>
            Dips = 5,

            /// <summary>Buys whatever rose most yesterday and sells it a day later.</summary>
            Winners = 6,

            /// <summary>Offers to buy a little lower and sell a little higher, all day long.</summary>
            Spread = 7,

            /// <summary>Has $20 billion, pushes one price up for a week and then sells.</summary>
            Pump = 8,

            /// <summary>Each month moves into the twelve shares that fell most in four months, against the whole market.</summary>
            Slumps = 9,

            /// <summary>Jumps on every craze the hour it is in the news, and sells after two weeks or when it bursts.</summary>
            Crazes = 10,

            /// <summary>Owns only the shares that crazes form around, and evens them out every month.</summary>
            WildMix = 11,

            /// <summary>Buys one index fund and waits.</summary>
            HoldFund = 12,

            /// <summary>Buys funds and bonds that cost less than their own page says they are worth, and sells when that is over.</summary>
            BelowValue = 13,

            /// <summary>Buys funds and bonds the evening before they pay and sells the next day.</summary>
            Payouts = 14,

            /// <summary>Holds the four bonds that promise the most.</summary>
            BestYield = 15,

            /// <summary>Buys long bonds after a rate cut and sells them short after a rise, for a week.</summary>
            RateNews = 16,

            /// <summary>Buys what joins a well-known fund and sells short what leaves it, for a week.</summary>
            Joins = 17,

            /// <summary>Sells the daily funds short, both ways at once, to collect what they lose to swings.</summary>
            ShortDaily = 18,

            /// <summary>Holds the triple daily fund while the market is above its 50-day average, and government bonds otherwise.</summary>
            TripleTrend = 19,

            /// <summary>Has $20 billion, holds the triple fund, pushes up the shares inside it for a week, then sells all of it.</summary>
            PumpFund = 20,

            /// <summary>Each month moves into the four companies that are closest to failing.</summary>
            Weakest = 21,

            /// <summary>Each month sells the four companies that are closest to failing short, with a third of its money.</summary>
            ShortWeakest = 22,

            /// <summary>Buys the shares of every company in bankruptcy court or under rescue, and holds them for four months.</summary>
            Court = 23,

            /// <summary>Trades in the direction of every headline of a story, for two weeks.</summary>
            Headlines = 24,

            /// <summary>Does the opposite of every headline, for two weeks.</summary>
            AgainstHeadlines = 25,

            /// <summary>Buys every company that somebody may want to buy, and keeps it until the talks end.</summary>
            Takeovers = 26,

            /// <summary>Believes what is on paper and bets against loose talk, until the story ends. The careful reader.</summary>
            Reader = 27,

            /// <summary>Buys each share that has a story and keeps it to the end, whatever the story is.</summary>
            EveryStory = 28,

            /// <summary>Trades in the direction of every headline about a world event, for three weeks. This one and the next four hold an index fund the rest of the time.</summary>
            EventNews = 29,

            /// <summary>Does the opposite.</summary>
            AgainstEventNews = 30,

            /// <summary>Follows reports about world events and bets against loose talk about them, until the next headline that says something else or the end.</summary>
            EventReader = 31,

            /// <summary>Bets that every warning sign comes true.</summary>
            EventSigns = 32,

            /// <summary>Trades the day something happens, in the direction it pushes shares, and waits half a year for more of it.</summary>
            EventStrikes = 33,
        }

        private sealed record Game(Trick Trick, double YearlyReturn, double Index, double IndexSwing, double WorstFall, double StockSwing, double Gap,
            double Volume, double Echo, double PriceToProfit, int Splits, double Dear, bool Sound);

        public static int Run(EraPack pack, int seeds, int years, int from = 0, int to = 99)
        {
            var timer = Stopwatch.StartNew();
            Trick[] tricks = Enum.GetValues<Trick>();
            if (from > 0 || to < 99) tricks = tricks.Where(t => t is Trick.None or Trick.Hold || ((int)t >= from && (int)t <= to)).ToArray();
            var games = new Game[seeds * tricks.Length];
            Parallel.For(0, games.Length, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount },
                i => games[i] = Play(pack, (ulong)(i / tricks.Length) + 1, tricks[i % tricks.Length], years));
            Console.WriteLine($"{games.Length} games of {years} years in {timer.Elapsed.TotalSeconds:0.0} s");

            Game[] quiet = games.Where(g => g.Trick == Trick.None).ToArray();
            Console.WriteLine($"{"",-26}{"lowest",9}{"middle",9}{"highest",9}");
            Print("Index per year", quiet, g => g.Index);
            Print("Index swings per year", quiet, g => g.IndexSwing);
            Print("Worst fall from a high", quiet, g => g.WorstFall);
            Print("One share's swings", quiet, g => g.StockSwing);
            Print("Price away from value", quiet, g => g.Gap);
            Console.WriteLine($"Price is {Middle(quiet, g => g.PriceToProfit):0.0} times profit, trading is {Middle(quiet, g => g.Volume):0.00} of normal, "
                + $"one day echoes {Middle(quiet, g => g.Echo):0.00} into the next, {quiet.Average(g => g.Splits) / years:0.0} splits a year, {quiet.Average(g => g.Dear):0.0%} of shares cost more than $1,500 at the end");
            Console.WriteLine();

            double hold = Mean(games, Trick.Hold);

            // Bonds pay about the same in every world, while shares do well in some and badly in others. A few worlds can
            // make shares look poor by chance, so bonds are compared with shares in three times as many.
            var more = new double[tricks.Contains(Trick.BestYield) ? seeds * 2 : 0];
            Parallel.For(0, more.Length, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount },
                i => more[i] = Play(pack, (ulong)(seeds + i) + 1, Trick.Hold, years).YearlyReturn);
            double longHold = (hold * seeds + more.Sum()) / (seeds + more.Length);
            Console.WriteLine($"{"Return per year",-26}{"lowest",9}{"mean",9}{"highest",9}");
            foreach (Trick trick in tricks.Skip(1))
            {
                double[] results = games.Where(g => g.Trick == trick).Select(g => g.YearlyReturn).Order().ToArray();
                Console.WriteLine($"{trick,-26}{results[0],9:P1}{results.Average(),9:P1}{results[^1],9:P1}");
            }
            Console.WriteLine();

            var checks = new List<(string Name, bool Passed)>
            {
                ("Money, shares and company books add up in every game", games.All(g => g.Sound)),
                ("The index swings 10% to 26% a year", quiet.All(g => Within(g.IndexSwing, 0.10, 0.26))),
                ("It never falls more than 65% from a high", quiet.All(g => g.WorstFall < 0.65)),
                ("Prices stay within 3% of value on average", quiet.All(g => g.Gap < 0.03)),
                ("Yesterday's move says little about today's", quiet.All(g => Within(g.Echo, -0.2, 0.1))),
                ("Trading stays between six tenths and just over twice the normal, bursts included", quiet.All(g => Within(g.Volume, 0.6, 2.2))),
            };

            // One world gains 17% a year and the next loses 7%, so the middle of eight of them lies anywhere between 1% and 8%.
            // Only many worlds say how much the market gains: "after a big day", "stories" and "triple trend" play 32 and 40.
            if (seeds >= 32) checks.Add(("The middle index gains 2% to 14% a year", Within(Middle(quiet, g => g.Index), 0.02, 0.14)));
            foreach (Trick trick in tricks.Where(t => t > Trick.HoldBorrowed))
            {
                // Buying slumps is known to win by 6% to 9% a year, as patient bargain hunting should. It must not grow into more.
                // Owning all the wild shares wins by about 10%, for six times the swings of the market.
                // Following the trend with the triple fund won by 5% a year over 40 worlds, anywhere from -23% to +57%. A few worlds
                // say nothing about it, so it is only judged by many: "market --seeds 40 --years 4 --from-trick 19 --to-trick 19".
                if (trick == Trick.TripleTrend && seeds < 32) continue;
                // A careful reader of the news should do a little better than somebody who only waits.
                double most = trick is Trick.Reader or Trick.EventReader ? 0.10 : trick is Trick.Slumps or Trick.TripleTrend ? 0.12 : trick == Trick.WildMix ? 0.16 : 0.05;
                checks.Add(($"{trick} does not beat holding by more than {most:P0} a year", Mean(games, trick) < (trick == Trick.BestYield ? longHold : hold) + most));
            }
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(c => c.Passed) ? 0 : 1;
        }

        private static Game Play(EraPack pack, ulong seed, Trick trick, int years)
        {
            var world = new GameWorld(seed, pack.Settings, new RunRules { Surprises = false });
            var player = new Trickster(world, trick);
            int count = world.Companies.Companies.Count;
            var index = new List<double> { world.Index.Value };
            var closes = Enumerable.Range(0, count).Select(i => new List<double> { world.Exchange.Listings[i].Last }).ToArray();
            var parts = Enumerable.Repeat(1.0, count).ToArray();
            double gap = 0, volume = 0, fall = 0, high = 0;
            int days = 0, splits = 0, watched = 0;
            bool sound = true;
            long end = years * 365L * GameClock.TicksPerDay;
            while (world.CurrentTick < end)
            {
                world.Tick();
                List<GameEvent> news = world.TakeEvents();
                foreach (GameEvent item in news)
                {
                    if (item.Kind != GameEventKind.CompanyNews || item.Company.Listing < 0 || item.Company.Listing >= count) continue;
                    if (item.Company.Kind == CompanyNewsKind.Merged) parts[item.Company.Listing] /= (double)item.Company.Size.ToDecimal();
                    if (item.Company.Kind != CompanyNewsKind.Split) continue;
                    parts[item.Company.Listing] *= (double)item.Company.Size.ToDecimal();
                    splits++;
                }
                player.Act(news);
                if (world.Hour != GameClock.MarketCloseHour || world.Today.IsWeekend) continue;
                days++;
                index.Add(world.Index.Value);
                high = Math.Max(high, world.Index.Value);
                fall = Math.Max(fall, 1 - world.Index.Value / high);
                for (int i = 0; i < count; i++)
                {
                    if (!world.IsListed(i)) continue;
                    watched++;
                    Listing listing = world.Exchange.Listings[i];
                    closes[i].Add(listing.Last * parts[i]);
                    gap += Math.Abs(Math.Log((double)listing.Last / world.Companies.At(i)!.Value));
                    volume += (double)listing.VolumeToday / listing.NormalVolume;
                }
                int one = days % count, any = days % world.Exchange.Listings.Count;
                sound &= world.Exchange.Listings[one].Shares == world.Companies.At(one)!.Shares && world.Exchange.CountShares(any) == world.Exchange.Listings[any].Shares;
                sound &= world.Exchange.Listings.Skip(count).All(l => l.Last > 0);
            }
            sound &= world.LedgerSum() == Money.Zero && world.Companies.Companies.All(c => c.Statements.All(s => s.Equity == s.Assets - s.Debt));
            Company[] alive = world.Companies.Companies.ToArray();
            double worth = alive.Sum(c => (double)Exchange.Cost(world.Exchange.Listings[c.Listing].Last, c.Shares).Cents), profit = alive.Sum(c => (double)c.YearProfit().Cents);
            return new Game(trick, Math.Pow(Math.Max(0.0001, player.Growth), 1.0 / years) - 1, Math.Pow(index[^1] / index[0], 1.0 / years) - 1, Swing(index), fall,
                closes.Where(c => c.Count > 200).Select(Swing).Order().ElementAt(count / 2), gap / watched, volume / watched, closes.Where(c => c.Count > 200).Average(Echo), worth / profit, splits, alive.Average(c => world.Exchange.Listings[c.Listing].Last > 15_000_000 ? 1.0 : 0.0), sound);
        }

        /// <summary>One computer player who knows only what the screens show.</summary>
        private sealed class Trickster
        {
            private readonly GameWorld _world;
            private readonly Trick _trick;
            private readonly Money _start;
            private readonly double[] _yesterday;
            private readonly List<double>[] _closes;
            private readonly double[] _parts;
            private readonly List<double> _index = new();
            private readonly List<int> _wanted = new();
            private int _month;
            private readonly Dictionary<int, long> _until = new();
            private bool _bought;

            public Trickster(GameWorld world, Trick trick)
            {
                _world = world;
                _trick = trick;
                _yesterday = new double[world.Companies.Companies.Count];
                _closes = _yesterday.Select(_ => new List<double>()).ToArray();
                _parts = _yesterday.Select(_ => 1.0).ToArray();
                _start = Money.FromUnits(trick is Trick.Pump or Trick.PumpFund ? 20_000_000_000 : 1_000_000);
                if (trick == Trick.None) return;
                world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, _start));
                Do(new OpenBrokerage(_start));
                if (trick is Trick.HoldBorrowed or Trick.Results or Trick.RateNews or Trick.Joins or Trick.ShortDaily or Trick.ShortWeakest or Trick.Headlines or Trick.AgainstHeadlines or Trick.Reader or >= Trick.EventNews) Do(new SetMargin(true));
            }

            private BrokerAccount Mine => _world.PlayerBroker!;
            private IReadOnlyList<Listing> Listings => _world.Exchange.Listings;
            public double Growth => _trick == Trick.None ? 1 : (double)_world.Broker.Equity(Mine).Cents / _start.Cents;
            private double Equity => _world.Broker.Equity(Mine).Cents / 100.0;

            private bool Do(Command command) => _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command).Accepted;

            private bool Trade(int company, TradeSide side, long shares, TradeType type = TradeType.Market, long price = 0) => shares > 0
                && Do(new PlaceOrder(_world.IdOf(company), side, type, shares, price, false));

            private long SharesFor(int company, double dollars) => (long)(dollars / (Listings[company].Last / 10_000.0));

            public void Act(List<GameEvent> news)
            {
                if (_trick == Trick.None) return;
                int hour = _world.Hour;
                if (hour == GameClock.MarketCloseHour && !_world.Today.IsWeekend)
                {
                    for (int i = 0; i < _yesterday.Length; i++) _yesterday[i] = (double)Listings[i].Last / Listings[i].PreviousClose - 1;
                    for (int i = 0; i < _closes.Length; i++) _closes[i].Add(Listings[i].Last * _parts[i]);
                    _index.Add(_world.Index.Value);
                }
                foreach (GameEvent item in news)
                {
                    if (item.Kind == GameEventKind.CompanyNews && item.Company.Listing < 0) continue;
                    bool old = item.Kind == GameEventKind.CompanyNews && item.Company.Listing < _parts.Length;
                    if (old && item.Company.Kind == CompanyNewsKind.Merged) _parts[item.Company.Listing] /= (double)item.Company.Size.ToDecimal();
                    if (old && item.Company.Kind == CompanyNewsKind.Split) _parts[item.Company.Listing] *= (double)item.Company.Size.ToDecimal();
                    if (_trick == Trick.Crazes && item.Kind == GameEventKind.CompanyNews)
                    {
                        int hot = item.Company.Listing;
                        if (item.Company.Kind == CompanyNewsKind.CrazeEnded) _until[hot] = 0;
                        if (item.Company.Kind == CompanyNewsKind.CrazeBegan) _wanted.Add(hot);
                    }
                    if (_trick == Trick.RateNews && item.Kind == GameEventKind.MacroNews && item.News.Kind == MacroNewsKind.RateDecision)
                    {
                        decimal now = _world.Macro.BaseRate.ToDecimal();
                        if (_rate >= 0 && now != _rate) _plan = now < _rate ? TradeSide.Buy : TradeSide.Short;
                        _rate = now;
                    }
                    if (_trick == Trick.Joins && item.Kind == GameEventKind.CompanyNews && item.Company.Kind is CompanyNewsKind.JoinedFund or CompanyNewsKind.LeftFund)
                        _moves[item.Company.Listing] = item.Company.Kind == CompanyNewsKind.JoinedFund ? TradeSide.Buy : TradeSide.Short;
                    if (_trick is >= Trick.Headlines and < Trick.EventNews && item.Kind == GameEventKind.CompanyNews && item.Company.Kind is CompanyNewsKind.Story or CompanyNewsKind.BeingBought) Read(item.Company);
                    if (_trick != Trick.Results || item.Kind != GameEventKind.CompanyNews || item.Company.Kind != CompanyNewsKind.Results) continue;
                    double size = (double)item.Company.Size.ToDecimal();
                    if (Math.Abs(size) < 0.03) continue;
                    int company = item.Company.Listing;
                    if (Trade(company, size > 0 ? TradeSide.Buy : TradeSide.Short, SharesFor(company, Equity / 5))) _until[company] = _world.Today.DayNumber + 7;
                }
                if (_world.Today.IsWeekend || hour < GameClock.MarketOpenHour || hour > GameClock.MarketCloseHour) return;
                if (_trick >= Trick.EventNews) ReadEvents(hour);
                switch (_trick)
                {
                    case Trick.Hold:
                    case Trick.HoldBorrowed:
                        if (_bought || hour != 11) break;
                        _bought = true;
                        for (int i = 0; i < 60; i++) Trade(i, TradeSide.Buy, SharesFor(i, _start.Cents / 100.0 / 62 * (_trick == Trick.Hold ? 1 : 1.6)));
                        break;
                    case Trick.Results:
                    case Trick.Crazes:
                        if (hour != 10) break;
                        CloseDue();
                        foreach (int hot in _wanted)
                        {
                            if (Trade(hot, TradeSide.Buy, SharesFor(hot, Equity / 4))) _until[hot] = _world.Today.DayNumber + 14;
                        }
                        _wanted.Clear();
                        break;
                    case Trick.Headlines:
                    case Trick.AgainstHeadlines:
                    case Trick.Takeovers:
                    case Trick.Reader:
                    case Trick.EveryStory:
                        if (hour != 9) break;
                        CloseDue();
                        foreach ((int company, TradeSide side) in _moves)
                        {
                            if (_world.Broker.SharesOf(Mine, company) != 0) Close(company);
                            if (_world.IsListed(company) && Trade(company, side, SharesFor(company, Equity / 8))) _until[company] = _world.Today.DayNumber + (_trick is Trick.Headlines or Trick.AgainstHeadlines ? 14 : 150);
                        }
                        _moves.Clear();
                        break;
                    case Trick.WildMix:
                        if (hour == 11 && _world.Today.Month != _month) BalanceWild();
                        break;
                    case Trick.Slumps:
                        if (hour == 11 && _world.Today.Month != _month) BuySlumps();
                        break;
                    case Trick.Dividends:
                        if (hour == 10) CloseAll();
                        if (hour != 16) break;
                        for (int i = 0; i < _yesterday.Length; i++)
                        {
                            if (_world.Companies.At(i)!.Dividend > 0 && _world.Companies.At(i)!.NextDividend == _world.Today.AddDays(1).NextWorkday())
                                Trade(i, TradeSide.Buy, SharesFor(i, Equity / 4));
                        }
                        break;
                    case Trick.Dips:
                    case Trick.Winners:
                        if (hour != 9) break;
                        CloseAll();
                        int[] order = Enumerable.Range(0, _yesterday.Length).Where(_world.IsListed).OrderBy(i => _trick == Trick.Dips ? _yesterday[i] : -_yesterday[i]).Take(4).ToArray();
                        foreach (int i in order) Trade(i, TradeSide.Buy, SharesFor(i, Equity / 4.4));
                        break;
                    case Trick.Spread:
                        foreach (PlayerOrder old in Mine.Orders.ToArray()) Do(new CancelOrder(old.Number));
                        for (int i = 0; i < 20; i++)
                        {
                            long held = _world.Broker.SharesOf(Mine, i), last = Listings[i].Last / 100;
                            Trade(i, TradeSide.Sell, held, TradeType.Limit, last * 1_005 / 1_000 * 100);
                            if (held == 0) Trade(i, TradeSide.Buy, SharesFor(i, Equity / 22), TradeType.Limit, last * 995 / 1_000 * 100);
                        }
                        break;
                    case Trick.HoldFund:
                        if (_bought || hour != 11) break;
                        _bought = Trade(Id("whole_market_fund"), TradeSide.Buy, SharesFor(Id("whole_market_fund"), Equity * 0.96));
                        break;
                    case Trick.BelowValue:
                        double Off(int i) => (double)Listings[i].Last / _world.Assets.ValueOf(i) - 1;
                        foreach (int i in Others)
                        {
                            if (_world.Broker.SharesOf(Mine, i) > 0 && Off(i) >= 0) Close(i);
                        }
                        foreach (int i in Others.Where(i => Off(i) < -0.003).OrderBy(Off).Take(4)) Trade(i, TradeSide.Buy, SharesFor(i, _world.Broker.BuyingPower(Mine).Cents / 420.0));
                        break;
                    case Trick.Payouts:
                        if (hour == 10) CloseAll();
                        if (hour != 16) break;
                        GameDate tomorrow = _world.Today.AddDays(1).NextWorkday();
                        foreach (int i in Others)
                        {
                            GameDate pays = _world.Assets.FundAt(i) is { PaysOut: true } fund ? fund.NextPayout : _world.Assets.BondAt(i)?.NextPayment.NextWorkday() ?? default;
                            if (pays == tomorrow) Trade(i, TradeSide.Buy, SharesFor(i, Equity / 4.2));
                        }
                        break;
                    case Trick.Weakest:
                    case Trick.ShortWeakest:
                        if (hour != 11 || _world.Today.Month == _month) break;
                        _month = _world.Today.Month;
                        CloseAll();
                        Company[] weakest = _world.Companies.Companies.Where(c => c.State == CompanyState.Listed && !c.InCourt && c.Rating >= CreditRating.B)
                            .OrderByDescending(c => c.Rating).ThenBy(c => c.Listing).Take(4).ToArray();
                        foreach (Company c in weakest) Trade(c.Listing, _trick == Trick.Weakest ? TradeSide.Buy : TradeSide.Short, SharesFor(c.Listing, Equity * (_trick == Trick.Weakest ? 0.24 : 0.08)));
                        break;
                    case Trick.Court:
                        if (hour != 11) break;
                        CloseDue();
                        foreach (Company c in _world.Companies.Companies)
                        {
                            if (c.State != CompanyState.Listed || !c.InCourt || !_world.IsListed(c.Listing) || _until.ContainsKey(c.Listing)) continue;
                            if (Trade(c.Listing, TradeSide.Buy, SharesFor(c.Listing, Equity / 5))) _until[c.Listing] = _world.Today.DayNumber + 120;
                        }
                        break;
                    case Trick.BestYield:
                        if (hour != 11 || _world.Today.Month == _month) break;
                        _month = _world.Today.Month;
                        Mix(Others.Where(i => _world.Assets.BondAt(i) != null).OrderByDescending(i => _world.Assets.YieldOf(_world.Assets.BondAt(i)!)).Take(4).Select(i => (i, 0.24)).ToArray());
                        break;
                    case Trick.RateNews:
                        if (hour == 10) CloseDue();
                        if (_plan == 0) break;
                        CloseAll();
                        foreach (string id in new[] { "government_30_a", "government_30_b" })
                        {
                            if (Trade(Id(id), _plan, SharesFor(Id(id), Equity * 0.45))) _until[Id(id)] = _world.Today.DayNumber + 7;
                        }
                        _plan = 0;
                        break;
                    case Trick.Joins:
                        if (hour != 9) break;
                        CloseDue();
                        foreach ((int company, TradeSide side) in _moves)
                        {
                            if (Trade(company, side, SharesFor(company, Equity / 5))) _until[company] = _world.Today.DayNumber + 7;
                        }
                        _moves.Clear();
                        break;
                    case Trick.ShortDaily:
                        if (hour != 11 || _world.Today.DayNumber / 7 == _week) break;
                        _week = _world.Today.DayNumber / 7;
                        Mix((Id("growth_20_triple"), -0.12), (Id("big_30_double"), -0.10), (Id("big_30_inverse"), -0.55));
                        break;
                    case Trick.TripleTrend:
                        if (hour != 11 || _index.Count < 50) break;
                        bool up = _index[^1] > _index.TakeLast(50).Average();
                        if (_bought && up == _up) break;
                        (_bought, _up) = (true, up);
                        Mix((Id("growth_20_triple"), up ? 0.96 : 0), (Id("government_bond_fund"), up ? 0 : 0.96));
                        break;
                    case Trick.PumpFund:
                        if (hour != 10 && hour != 14) break;
                        PumpFund();
                        break;
                    case Trick.Pump:
                        // One of the smaller companies, where $20 billion goes a long way.
                        const int Target = 40;
                        if (hour != 10 && hour != 14) break;
                        bool buying = _world.Today.DayNumber / 7 % 3 == 0;
                        if (buying) Trade(Target, TradeSide.Buy, Math.Min(Listings[Target].NormalVolume, SharesFor(Target, _world.Broker.BuyingPower(Mine).Cents / 104.0)));
                        else Trade(Target, TradeSide.Sell, Math.Min(Listings[Target].NormalVolume / 2, _world.Broker.SharesOf(Mine, Target)));
                        break;
                }
            }

            /// <summary>Decides what to do about one headline of a story. Orders go out at nine.</summary>
            private void Read(CompanyNews news)
            {
                int at = news.Listing;
                Story? story = _world.Companies.At(at)?.Story;
                if (story == null) return;
                StorySettings kind = _world.Companies.StoryKind(story.Kind)!;
                if (story.IsOver)
                {
                    _moves.Remove(at);
                    if (_until.ContainsKey(at) && _trick is Trick.Takeovers or Trick.Reader or Trick.EveryStory) _until[at] = 0;
                    if (news.Kind == CompanyNewsKind.BeingBought || _trick is Trick.Takeovers or Trick.Reader or Trick.EveryStory) return;
                }
                bool good = news.Size > Fix.Zero;
                switch (_trick)
                {
                    case Trick.Headlines: _moves[at] = good ? TradeSide.Buy : TradeSide.Short; break;
                    case Trick.AgainstHeadlines: _moves[at] = good ? TradeSide.Short : TradeSide.Buy; break;
                    case Trick.Takeovers when kind.Effect == StoryEffect.Deal && story.Lines.Count == 1: _moves[at] = TradeSide.Buy; break;
                    case Trick.EveryStory when story.Lines.Count == 1: _moves[at] = TradeSide.Buy; break;
                    case Trick.Reader when story.Lines.Count > 1:
                        string other = story.Rival < 0 ? "" : _world.NameOf(story.Rival), name = _world.NameOf(at);
                        bool report = kind.GoodReport.Concat(kind.BadReport).Any(text => text.Replace("{0}", name).Replace("{1}", other).Replace("s's ", "s' ") == news.Text);
                        _moves[at] = good == report ? TradeSide.Buy : TradeSide.Short;
                        break;
                }
            }

            /// <summary>What was seen of each event: headlines, the crowd's belief, and whether it had happened.</summary>
            private readonly Dictionary<int, (int Lines, Fix Chance, bool Struck)> _seen = new();

            /// <summary>Which way this player bets on each event, and until when. Above zero is for a yes.</summary>
            private readonly SortedDictionary<int, (int Side, long Until)> _bets = new();

            private void ReadEvents(int hour)
            {
                if (hour != 9) return;
                bool changed = !_bought || _world.Today.Month != _month;
                foreach (WorldEvent item in _world.WorldEvents)
                {
                    bool known = _seen.TryGetValue(item.Number, out (int Lines, Fix Chance, bool Struck) seen);
                    if (known && seen.Lines == item.Lines.Count) continue;
                    _seen[item.Number] = (item.Lines.Count, item.Chance, item.HasStruck);
                    bool struck = item.HasStruck && !(known && seen.Struck), hint = known && !struck && !item.IsOver, yes = item.Chance > seen.Chance;
                    int side = 0;
                    long days = 21;
                    if (hint && _trick is Trick.EventNews or Trick.AgainstEventNews) side = yes == (_trick == Trick.EventNews) ? 1 : -1;
                    if (hint && _trick == Trick.EventReader)
                    {
                        EventSettings kind = _world.EventKind(item.Kind)!;
                        EventStageSettings stage = item.HasStruck ? kind.Course : kind.Signs!;
                        string place = _world.PlaceOf(item);
                        bool report = stage.YesReport.Concat(stage.NoReport).Any(text => text.Replace("{0}", place).Equals(item.Lines[^1].Text, StringComparison.OrdinalIgnoreCase));
                        (side, days) = (yes == report ? 1 : -1, 400);
                    }
                    if (_trick == Trick.EventSigns && !known && !item.HasStruck) (side, days) = (1, 400);

                    // A strike trades the hit itself: 2 stands for the way shares went that day.
                    if (_trick == Trick.EventStrikes && struck) (side, days) = (2, 180);
                    if (side != 0) _bets[item.Number] = (side, _world.Today.DayNumber + days);
                    else if (item.IsOver || (struck && _trick != Trick.EventStrikes))
                    {
                        if (_trick != Trick.EventStrikes) _bets.Remove(item.Number);
                    }
                    changed = true;
                }
                foreach (int number in _bets.Where(bet => bet.Value.Until <= _world.Today.DayNumber).Select(bet => bet.Key).ToArray()) changed |= _bets.Remove(number);
                if (!changed) return;
                (_bought, _month) = (true, _world.Today.Month);
                var wanted = new SortedDictionary<int, double> { [Id("whole_market_fund")] = 0.6 };
                foreach ((int number, (int side, long _)) in _bets)
                {
                    WorldEvent? item = _world.WorldEvents.FirstOrDefault(found => found.Number == number);
                    if (item == null) continue;
                    foreach (EventTarget target in _world.EventKind(item.Kind)!.Targets)
                    {
                        Sector? sector = target.Picked ? item.Sector : target.Sector;
                        double part = 0.35 * (side == 2 ? target.Hit > Fix.Zero ? 1 : -1 : side * ((item.HasStruck ? target.Swing : target.Hit) > Fix.Zero ? 1 : -1));
                        if (sector == null)
                        {
                            wanted[Id("whole_market_fund")] += part;
                            continue;
                        }
                        int[] shares = _world.Companies.Companies.Where(c => c.State == CompanyState.Listed && c.Listing < _parts.Length && c.Settings.Sector == sector && _world.IsListed(c.Listing)).Take(6).Select(c => c.Listing).ToArray();
                        foreach (int share in shares) wanted[share] = wanted.GetValueOrDefault(share) + part / shares.Length;
                    }
                }
                double all = Equity;
                foreach (int i in Enumerable.Range(0, Listings.Count)) if (_world.Broker.SharesOf(Mine, i) != 0 && !wanted.ContainsKey(i)) Close(i);
                foreach (bool selling in new[] { true, false })
                {
                    foreach ((int listing, double part) in wanted)
                    {
                        long now = _world.Broker.SharesOf(Mine, listing), aim = SharesFor(listing, Math.Abs(part) * all) * Math.Sign(part), change = aim - now;
                        if (now != 0 && Math.Sign(now) != Math.Sign(aim))
                        {
                            Close(listing);
                            change = aim;
                        }
                        if (change < 0 != selling || Math.Abs(change) < Math.Abs(aim) / 20) continue;
                        Trade(listing, change < 0 ? aim < 0 ? TradeSide.Short : TradeSide.Sell : aim < 0 ? TradeSide.Cover : TradeSide.Buy, Math.Abs(change));
                    }
                }
            }

            private decimal _rate = -1;
            private TradeSide _plan;
            private long _week;
            private bool _up;
            private readonly Dictionary<int, TradeSide> _moves = new();

            /// <summary>Every fund and bond.</summary>
            private IEnumerable<int> Others => Enumerable.Range(_yesterday.Length, Listings.Count - _yesterday.Length).Where(i => _world.Assets.FundAt(i) != null || _world.Assets.BondAt(i) != null);
            private int Id(string id) => _world.Assets.Find(id);

            /// <summary>Moves to these parts of what the player has, selling first. A part below zero is a short.</summary>
            private void Mix(params (int Listing, double Part)[] parts)
            {
                double all = Equity;
                foreach (int i in Others)
                {
                    if (!parts.Any(part => part.Listing == i)) Close(i);
                }
                foreach (bool selling in new[] { true, false })
                {
                    foreach ((int listing, double part) in parts)
                    {
                        long now = _world.Broker.SharesOf(Mine, listing), wanted = SharesFor(listing, Math.Abs(part) * all) * Math.Sign(part), change = wanted - now;
                        if (change < 0 != selling || Math.Abs(change) < Math.Abs(wanted) / 20) continue;
                        Trade(listing, change < 0 ? wanted < 0 ? TradeSide.Short : TradeSide.Sell : now < 0 ? TradeSide.Cover : TradeSide.Buy, Math.Abs(change));
                    }
                }
            }

            private void PumpFund()
            {
                int triple = Id("growth_20_triple");
                Tycoon.Sim.Assets.Fund fund = _world.Assets.FundAt(triple)!;
                int[] inside = fund.Companies.Select(c => (int)c).OrderBy(c => Exchange.Cost(Listings[c].Last, Listings[c].Shares).Cents).Take(6).ToArray();
                double power = _world.Broker.BuyingPower(Mine).Cents / 104.0;
                switch (_world.Today.DayNumber / 7 % 3)
                {
                    case 0: // Quietly fill up on the fund.
                        Trade(triple, TradeSide.Buy, Math.Min(Listings[triple].NormalVolume, SharesFor(triple, power / 2)));
                        break;
                    case 1: // Push what is inside.
                        foreach (int i in inside) Trade(i, TradeSide.Buy, Math.Min(Listings[i].NormalVolume, SharesFor(i, power / 7)));
                        break;
                    default: // Sell the fund first, then the shares.
                        long held = _world.Broker.SharesOf(Mine, triple);
                        if (held > 0) Trade(triple, TradeSide.Sell, held);
                        else for (int i = 0; i < _yesterday.Length; i++) Trade(i, TradeSide.Sell, Math.Min(Listings[i].NormalVolume, _world.Broker.SharesOf(Mine, i)));
                        break;
                }
            }

            private void BalanceWild()
            {
                _month = _world.Today.Month;
                Rebalance(Enumerable.Range(0, _closes.Length).Where(i => _world.IsListed(i) && _world.Companies.At(i)!.Settings.Hype > Fix.Zero).ToArray());
            }

            private void BuySlumps()
            {
                const int Lookback = 85, Picks = 12;
                _month = _world.Today.Month;
                if (_index.Count < Lookback + 5) return;
                double market = _index[^1] / _index[^Lookback];
                int[] picks = Enumerable.Range(0, _closes.Length).Where(_world.IsListed).OrderBy(i => _closes[i][^1] / _closes[i][^Lookback] / market).Take(Picks).ToArray();
                Rebalance(picks);
            }

            private void Rebalance(int[] picks)
            {
                double each = Equity * 0.98 / picks.Length;
                for (int i = 0; i < _closes.Length; i++)
                {
                    long extra = _world.Broker.SharesOf(Mine, i) - (picks.Contains(i) ? SharesFor(i, each) : 0);
                    if (extra > 0) Trade(i, TradeSide.Sell, extra);
                }
                foreach (int i in picks) Trade(i, TradeSide.Buy, SharesFor(i, each) - _world.Broker.SharesOf(Mine, i));
            }

            private void CloseDue()
            {
                foreach (int company in _until.Where(item => item.Value <= _world.Today.DayNumber).Select(item => item.Key).ToArray())
                {
                    _until.Remove(company);
                    Close(company);
                }
            }

            private void CloseAll()
            {
                for (int i = 0; i < Listings.Count; i++) Close(i);
            }

            private void Close(int company)
            {
                long shares = _world.Broker.SharesOf(Mine, company);
                Trade(company, shares > 0 ? TradeSide.Sell : TradeSide.Cover, Math.Abs(shares));
            }
        }

        private static double[] Moves(List<double> prices) => prices.Zip(prices.Skip(1), (a, b) => Math.Log(b / a)).ToArray();

        /// <summary>How much a price moves in a normal year.</summary>
        private static double Swing(List<double> prices)
        {
            double[] moves = Moves(prices);
            double mean = moves.Average();
            return Math.Sqrt(moves.Average(m => (m - mean) * (m - mean)) * 252);
        }

        /// <summary>From -1 to 1: how much of one day's move carries into the next.</summary>
        private static double Echo(List<double> prices)
        {
            double[] moves = Moves(prices);
            double mean = moves.Average(), all = moves.Sum(m => (m - mean) * (m - mean));
            return moves.Zip(moves.Skip(1), (a, b) => (a - mean) * (b - mean)).Sum() / all;
        }

        private static double Mean(Game[] games, Trick trick) => games.Where(g => g.Trick == trick).Average(g => g.YearlyReturn);
        private static double Middle(Game[] games, Func<Game, double> pick) => games.Select(pick).Order().ElementAt(games.Length / 2);
        private static bool Within(double value, double low, double high) => value >= low && value <= high;

        private static void Print(string name, Game[] games, Func<Game, double> pick) =>
            Console.WriteLine($"{name,-26}{games.Min(pick),9:P1}{Middle(games, pick),9:P1}{games.Max(pick),9:P1}");
    }
}
