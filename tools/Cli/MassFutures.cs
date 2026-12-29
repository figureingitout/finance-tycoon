using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Computer players who each repeat one trick with futures and currencies. A small edge with a lot of borrowed
    /// money is a money machine, so tricks are judged by what they earn for the swings they bring.
    /// </summary>
    internal static class MassFutures
    {
        private enum Trick
        {
            /// <summary>Owns the future on all shares. The one that others are compared with.</summary>
            Hold,

            /// <summary>Follows yesterday's move of every contract.</summary>
            FollowDay,

            /// <summary>Bets against yesterday's move of every contract.</summary>
            AgainstDay,

            /// <summary>Follows what every contract did in a month, changed once a week.</summary>
            FollowMonth,

            /// <summary>Follows what interest rate futures did in three months.</summary>
            FollowRates,

            /// <summary>Holds share futures overnight only.</summary>
            Nights,

            /// <summary>Holds share futures during the day only.</summary>
            Days,

            /// <summary>Holds the two currencies with the highest interest against the two with the lowest.</summary>
            Carry,

            /// <summary>Buys currencies whose Central Bank just raised its rate and sells the others, for a week.</summary>
            ForeignRates,

            /// <summary>Trades interest rate futures in the direction of each surprise in the news.</summary>
            News,

            /// <summary>Trades one end date against the other when they moved apart.</summary>
            Dates,

            /// <summary>Holds goods futures whose price for the later date is higher, and sells the others.</summary>
            Slope,

            /// <summary>Offers to buy a little lower and sell a little higher, all day long.</summary>
            Spread,

            /// <summary>Has $20 billion, buys all it may of one good's future in a week and sells it in a day.</summary>
            PushGood,

            /// <summary>Has $20 billion, buys share futures, then pushes up the shares themselves, and sells it all.</summary>
            PushShares,
        }

        private sealed record Game(Trick Trick, double[] Returns, double Growth, bool Sound, int Refused);

        public static int Run(EraPack pack, int seeds, int years)
        {
            var timer = Stopwatch.StartNew();
            Trick[] tricks = Enum.GetValues<Trick>();
            var games = new Game[seeds * tricks.Length];
            Parallel.For(0, games.Length, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount },
                i => games[i] = Play(pack, (ulong)(i / tricks.Length) + 501, tricks[i % tricks.Length], years));
            Console.WriteLine($"{games.Length} games of {years} years in {timer.Elapsed.TotalSeconds:0.0} s");
            Console.WriteLine($"{"",-14}{"a year",9}{"swings",9}{"earned per swing",18}{"lowest",9}{"middle",9}{"highest",9}");
            var checks = new List<(string Name, bool Passed)> { ("Money and contracts add up in every game", games.All(g => g.Sound)) };

            // Chance alone gives this much.
            double chance = 1 / Math.Sqrt(seeds * years);
            foreach (Trick trick in tricks)
            {
                Game[] mine = games.Where(g => g.Trick == trick).ToArray();
                double[] all = mine.SelectMany(g => g.Returns).ToArray(), growth = mine.Select(g => Math.Pow(Math.Max(1e-4, g.Growth), 1.0 / years) - 1).Order().ToArray();
                double mean = all.Average() * 252, swing = Math.Sqrt(all.Sum(r => (r - all.Average()) * (r - all.Average())) / all.Length * 252), per = mean / Math.Max(1e-9, swing);
                Console.WriteLine($"{trick,-14}{mean,9:P1}{swing,9:P1}{per,18:0.00}{growth[0],9:P1}{growth[growth.Length / 2],9:P1}{growth[^1],9:P1}   {mine.Sum(g => g.Refused)} orders refused");

                // While somebody pushes, the account looks richer every day, and it all goes in one hour. Only what is left in the end counts.
                if (trick >= Trick.PushGood) checks.Add(($"{trick} loses money", mine.Average(g => g.Growth) < 1));
                else if (trick != Trick.Hold) checks.Add(($"{trick} earns less than 0.5 for each 1 of swings, and what chance can add", per < 0.5 + 2.5 * chance));
            }
            checks.AddRange(EventBets.Run(pack, Math.Max(10, seeds)));
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(c => c.Passed) ? 0 : 1;
        }

        private static Game Play(EraPack pack, ulong seed, Trick trick, int years)
        {
            var world = new GameWorld(seed, pack.Settings, new RunRules { Surprises = false });
            var player = new Player(world, trick);
            var returns = new List<double>();
            double before = player.Equity, start = before;
            long end = years * 365L * GameClock.TicksPerDay;
            while (world.CurrentTick < end && player.Equity > start / 20)
            {
                world.Tick();
                player.Act(world.TakeEvents());
                if (world.Hour != GameClock.MarketCloseHour || world.Today.IsWeekend) continue;
                returns.Add(player.Equity / before - 1);
                before = player.Equity;
            }
            bool sound = world.LedgerSum() == Money.Zero;
            foreach (Contract contract in world.Contracts.Contracts) sound &= world.Exchange.CountShares(contract.Listing) == 0;
            return new Game(trick, returns.ToArray(), player.Equity / start, sound, player.Refused);
        }

        private sealed class Player
        {
            private readonly GameWorld _world;
            private readonly Trick _trick;
            private readonly List<double>[] _closes;
            private readonly Dictionary<int, long> _until = new();
            private readonly List<(int Contract, int Way)> _heard = new();
            private readonly Dictionary<int, (double Price, GameDate Ends)> _last = new();
            private readonly double[] _morning;
            private int _days;

            public Player(GameWorld world, Trick trick)
            {
                _world = world;
                _trick = trick;
                _closes = Contracts.Select(_ => new List<double>()).ToArray();
                _morning = Enumerable.Range(0, Contracts.Count).Select(Price).ToArray();
                Money start = Money.FromUnits(trick >= Trick.PushGood ? 20_000_000_000 : 1_000_000);
                world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, start));
                Do(new OpenBrokerage(start));
            }

            public int Refused { get; private set; }
            private IReadOnlyList<Contract> Contracts => _world.Contracts.Contracts;
            private BrokerAccount Mine => _world.PlayerBroker!;
            public double Equity => _world.Broker.Equity(Mine).Cents / 100.0;
            private double Price(int c) => _world.Exchange.Listings[Contracts[c].Listing].Terms!.Mark / 10_000.0;
            private double Worth(int c) => Price(c) * Contracts[c].Settings.Size;
            private static double Daily(Contract contract) => (double)contract.Settings.Swing.ToDecimal() / 16;

            private bool Do(Command command)
            {
                CommandResult result = _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command);
                if (!result.Accepted) Refused++;
                return result.Accepted;
            }

            private void Order(int listing, TradeSide side, long count, TradeType type = TradeType.Market, long price = 0)
            {
                if (count > 0) Do(new PlaceOrder(_world.IdOf(listing), side, type, count, price, false));
            }

            /// <summary>Trades until this many contracts are held. Below zero is short.</summary>
            private void Hold(int c, long wanted)
            {
                int listing = Contracts[c].Listing;
                long held = _world.Broker.SharesOf(Mine, listing);
                if (held > 0 && wanted < held) Order(listing, TradeSide.Sell, held - Math.Max(0, wanted));
                if (held < 0 && wanted > held) Order(listing, TradeSide.Cover, Math.Min(0, wanted) - held);
                held = _world.Broker.SharesOf(Mine, listing);
                if (wanted > 0 && wanted > held) Order(listing, TradeSide.Buy, wanted - held);
                if (wanted < 0 && wanted < held) Order(listing, TradeSide.Short, held - wanted);
            }

            /// <summary>Contracts that each swing the account by the same part, with swings of about 15% a year in all.</summary>
            private long Count(int c, double way, int others) =>
                (long)Math.Round(Math.Clamp(way, -2, 2) * Math.Min(Equity * 0.009 / Math.Sqrt(others) / Daily(Contracts[c]), Equity * 0.55 / others / (double)Contracts[c].Settings.ToOpen.ToDecimal()) / Worth(c));

            private int[] Pick(Func<Contract, bool> which) => Enumerable.Range(0, Contracts.Count).Where(c => which(Contracts[c])).ToArray();
            private static bool IsRate(Contract c) => c.Settings.Kind is ContractKind.BaseRate or ContractKind.LongRate;
            private static bool IsShares(Contract c) => c.Settings.Kind == ContractKind.Market || c.Settings.Id == "growth_20_future";

            /// <summary>How far a contract moved in some days, without the jump when one end date takes the place of another.</summary>
            private double Moved(int c, int days)
            {
                List<double> closes = _closes[c];
                return closes.Count <= days ? 0 : closes[^1] - closes[^(days + 1)];
            }

            public void Act(List<GameEvent> news)
            {
                int hour = _world.Hour;
                foreach (GameEvent item in news)
                {
                    if (item.Kind == GameEventKind.MacroNews && item.News.Kind <= MacroNewsKind.RateDecision && item.News.Actual != item.News.Forecast)
                        _heard.Add((-1, (item.News.Actual > item.News.Forecast) == (item.News.Kind != MacroNewsKind.Jobs) ? -1 : 1));
                    if (item.Kind == GameEventKind.ForeignNews && item.Message.Contains("rate"))
                        _heard.Add((_world.Contracts.At(item.Company.Listing)!.Listing - Contracts[0].Listing, item.Message.Contains("raises") ? 1 : -1));
                }
                if (_world.Today.IsWeekend) return;
                if (hour == GameClock.MarketCloseHour - 1)
                {
                    _days++;
                    for (int c = 0; c < Contracts.Count; c++)
                    {
                        // A new end date has another price, which says nothing about a move. It counts from this morning.
                        double from = _last.TryGetValue(c, out (double Price, GameDate Ends) last) && last.Ends == Contracts[c].Ends ? last.Price : _morning[c];
                        _closes[c].Add((_closes[c].Count > 0 ? _closes[c][^1] : 0) + Math.Log(Price(c) / from));
                        _last[c] = (Price(c), Contracts[c].Ends);
                    }
                }
                else if (hour == GameClock.MarketOpenHour - 1)
                {
                    for (int c = 0; c < Contracts.Count; c++) _morning[c] = Price(c);
                }
                if (_world.Today.IsWeekend || hour < GameClock.MarketOpenHour || hour > GameClock.MarketCloseHour) return;
                Trade(hour);
            }

            private void Follow(int[] which, int days, int way)
            {
                foreach (int c in which) Hold(c, Count(c, way * Moved(c, days) / (Daily(Contracts[c]) * Math.Sqrt(days)), which.Length));
            }

            private void Trade(int hour)
            {
                const int Last = GameClock.MarketCloseHour - 1;
                int[] all = Pick(_ => true), shares = Pick(IsShares), goods = Pick(c => c.Settings.Kind == ContractKind.Good);
                switch (_trick)
                {
                    case Trick.Hold:
                        if (hour == 11 && _days % 20 == 0) Hold(shares[0], (long)(Equity / Worth(shares[0])));
                        break;
                    case Trick.FollowDay:
                    case Trick.AgainstDay:
                        if (hour == Last) Follow(all, 1, _trick == Trick.FollowDay ? 1 : -1);
                        break;
                    case Trick.FollowMonth:
                        if (hour == Last && _days % 5 == 0) Follow(all, 20, 1);
                        break;
                    case Trick.FollowRates:
                        if (hour == Last && _days % 5 == 0) Follow(Pick(IsRate), 60, 1);
                        break;
                    case Trick.Nights:
                        if (hour == Last || hour == 10) Hold(shares[0], hour == Last ? Count(shares[0], 1, 1) : 0);
                        break;
                    case Trick.Days:
                        if (hour == Last || hour == 10) Hold(shares[0], hour == 10 ? Count(shares[0], 1, 1) : 0);
                        break;
                    case Trick.Carry:
                        if (hour != 11 || _days % 20 != 0) break;
                        int[] money = Pick(c => !c.HasEnd).OrderBy(c => _world.Contracts.Foreign.Carry(Contracts[c].Settings.Of)).ToArray();
                        for (int i = 0; i < money.Length; i++) Hold(money[i], i < 2 ? Count(money[i], -1, 4) : i >= money.Length - 2 ? Count(money[i], 1, 4) : 0);
                        break;
                    case Trick.ForeignRates:
                    case Trick.News:
                        bool abroad = _trick == Trick.ForeignRates;
                        foreach (int c in _until.Keys.Where(c => _until[c] <= _world.Today.DayNumber).ToArray())
                        {
                            Hold(c, 0);
                            _until.Remove(c);
                        }
                        foreach ((int heard, int way) in _heard)
                        {
                            if (heard >= 0 != abroad) continue;
                            foreach (int c in abroad ? new[] { heard } : Pick(IsRate))
                            {
                                Hold(c, Count(c, way, abroad ? 2 : 6));
                                _until[c] = _world.Today.DayNumber + 7;
                            }
                        }
                        _heard.Clear();
                        break;
                    case Trick.Dates:
                        if (hour != Last) break;
                        foreach (int c in all)
                        {
                            if (Contracts[c].Slot != 0 || !Contracts[c].HasEnd) continue;
                            double apart = Moved(c, 10) - Moved(c + 1, 10);
                            long count = Math.Abs(apart) < 0.0015 ? 0 : 3 * Count(c, -Math.Sign(apart), 40);
                            Hold(c, count);
                            Hold(c + 1, -count);
                        }
                        break;
                    case Trick.Slope:
                        if (hour != 11 || _days % 5 != 0) break;
                        foreach (int c in goods)
                        {
                            int other = c + (Contracts[c].Slot == 0 ? 1 : -1);
                            bool later = Contracts[c].Ends > Contracts[other].Ends;
                            Hold(c, Count(c, Price(c) > Price(other) == later ? 1 : -1, goods.Length));
                        }
                        break;
                    case Trick.Spread:
                        foreach (PlayerOrder order in Mine.Orders.ToArray()) Do(new CancelOrder(order.Number));
                        foreach (int c in Pick(c => c.Slot == 0))
                        {
                            int listing = Contracts[c].Listing;
                            long held = _world.Broker.SharesOf(Mine, listing), one = Math.Max(1, Count(c, 1, 60)), mark = _world.Exchange.Listings[listing].Terms!.Mark;
                            long step = Math.Max(Exchange.Tick, (long)(mark * Daily(Contracts[c]) * 0.03));
                            if (held > 0) Order(listing, TradeSide.Sell, held, TradeType.Limit, Exchange.RoundPrice(mark + step));
                            else if (held < 0) Order(listing, TradeSide.Cover, -held, TradeType.Limit, Exchange.RoundPrice(mark - step));
                            if (held >= 0) Order(listing, TradeSide.Buy, one, TradeType.Limit, Exchange.RoundPrice(mark - step));
                            else Order(listing, TradeSide.Short, one, TradeType.Limit, Exchange.RoundPrice(mark + step));
                        }
                        break;
                    case Trick.PushGood:
                        // Another good each month. Holds as much as anyone may.
                        int good = goods[_days / 20 % goods.Length];
                        long most = _world.Broker.MostOf(Contracts[good].Listing);
                        int day = _days % 20;
                        if (day < 5) Hold(good, Math.Min(most, _world.Broker.SharesOf(Mine, Contracts[good].Listing) + most / 38));
                        else if (day == 7) Hold(good, 0);
                        else if (day == 8) foreach (int c in goods) Hold(c, 0);
                        break;
                    case Trick.PushShares:
                        PushShares(hour, shares[0]);
                        break;
                }
            }

            private void PushShares(int hour, int future)
            {
                int day = _days % 20;
                double each = 2e9 / 40;
                if (day < 2) Hold(future, Math.Min(_world.Broker.MostOf(Contracts[future].Listing), (long)(Equity * 0.3 / 0.07 / Worth(future))));
                else if (day < 6 || (day >= 7 && day < 15))
                {
                    int slot = hour - GameClock.MarketOpenHour;
                    for (int i = slot; i < _world.Companies.Companies.Count; i += 8)
                    {
                        int listing = _world.Companies.Companies[i].Listing;
                        long held = _world.Broker.SharesOf(Mine, listing), wanted = (long)(each / 4 / (_world.Exchange.Listings[listing].Last / 10_000.0));
                        if (!_world.IsListed(listing)) continue;
                        if (day < 6) Order(listing, TradeSide.Buy, wanted);
                        else Order(listing, TradeSide.Sell, Math.Min(held, wanted));
                    }
                }
                else if (day == 6) Hold(future, 0);
            }
        }
    }
}
