using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Computer players who each repeat one trick with coins. Coins swing so far that luck looks like skill, so tricks are
    /// judged by what they earn for the swings they bring, next to somebody who simply owns the main coins.
    /// </summary>
    internal static class MassCoinTraders
    {
        private enum Trick
        {
            /// <summary>Owns all main coins alike. The one that others are compared with.</summary>
            Hold,

            /// <summary>Follows yesterday's move of every main coin.</summary>
            FollowDay,

            /// <summary>Bets against yesterday's move of every main coin.</summary>
            AgainstDay,

            /// <summary>Follows what every main coin did in a month, changed once a week.</summary>
            FollowMonth,

            /// <summary>Owns coins from Friday evening to Monday morning only.</summary>
            Weekends,

            /// <summary>Buys all main coins after a crash and keeps them for a month.</summary>
            AfterCrash,

            /// <summary>Trades in the direction of the news about a coin, for three days.</summary>
            News,

            /// <summary>Trades against the news about a coin, for three days.</summary>
            AgainstNews,

            /// <summary>Buys a coin while its network stands still and sells it a week later.</summary>
            Downs,

            /// <summary>Owns the oldest coin from three months before fewer new ones are made until half a year after.</summary>
            Halving,

            /// <summary>Offers to buy a little lower and sell a little higher, day and night.</summary>
            Spread,

            /// <summary>Buys every new small coin in its first hours and sells it three days later.</summary>
            NewSmall,

            /// <summary>Buys every new small coin and keeps it until it is worth ten times as much, or nothing.</summary>
            KeepSmall,

            /// <summary>Sells every small coin short that is two weeks old, as most of them die.</summary>
            ShortSmall,

            /// <summary>Has $2 billion, pushes one of the lesser main coins up for two days and then sells.</summary>
            PushMain,

            /// <summary>Has $20 million and pushes up a small coin each month in the hope that others follow.</summary>
            PushSmall,
        }

        private sealed record Game(Trick Trick, double[] Returns, double Growth, double Pushed, bool Sound, int Refused);

        public static int Run(EraPack pack, int seeds, int years)
        {
            var timer = Stopwatch.StartNew();
            Trick[] tricks = Enum.GetValues<Trick>();
            var games = new Game[seeds * tricks.Length];
            Parallel.For(0, games.Length, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount },
                i => games[i] = Play(pack, (ulong)(i / tricks.Length) + 701, tricks[i % tricks.Length], years));
            Console.WriteLine($"{games.Length} games of {years} years in {timer.Elapsed.TotalSeconds:0.0} s");
            Console.WriteLine($"{"",-14}{"a year",9}{"swings",9}{"earned per swing",18}{"lowest",9}{"middle",9}{"highest",9}");
            var checks = new List<(string Name, bool Passed)> { ("Money and coins add up in every game", games.All(g => g.Sound)) };

            // Chance alone gives this much.
            double chance = 1 / Math.Sqrt(seeds * years);
            foreach (Trick trick in tricks)
            {
                Game[] mine = games.Where(g => g.Trick == trick).ToArray();
                double[] all = mine.SelectMany(g => g.Returns).ToArray(), growth = mine.Select(g => Math.Pow(Math.Max(1e-4, g.Growth), 1.0 / years) - 1).Order().ToArray();
                double mean = all.Average() * 365, swing = Math.Sqrt(all.Sum(r => (r - all.Average()) * (r - all.Average())) / all.Length * 365), per = mean / Math.Max(1e-9, swing);
                Console.WriteLine($"{trick,-14}{mean,9:P1}{swing,9:P1}{per,18:0.00}{growth[0],9:P1}{growth[growth.Length / 2],9:P1}{growth[^1],9:P1}   {mine.Sum(g => g.Refused)} orders refused");
                if (trick >= Trick.PushMain) 
                {
                    // Coins swing on their own while they are held. What the pushing itself brings is all that luck does not explain.
                    Console.WriteLine($"{"",-14}{mine.Average(g => g.Pushed),9:P1} of the money at the start came from pushing, worst {mine.Max(g => g.Pushed):P1}");
                    checks.Add(($"{trick} loses money by pushing", mine.All(g => g.Pushed < 0)));
                }
                else checks.Add(($"{trick} earns less than 0.5 for each 1 of swings, and what chance can add", per < 0.5 + 2.5 * chance));
            }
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
                if (world.Hour != 23) continue;
                returns.Add(player.Equity / before - 1);
                before = player.Equity;
            }
            bool sound = world.LedgerSum() == Money.Zero;
            foreach (Coin coin in world.Coins.Coins) sound &= coin.State == CoinState.Dead || world.Exchange.CountShares(coin.Listing) == world.Exchange.Listings[coin.Listing].Shares;
            return new Game(trick, returns.ToArray(), player.Equity / start, (player.Equity - start - player.Fair) / start, sound, player.Refused);
        }

        private sealed class Player
        {
            private readonly GameWorld _world;
            private readonly Trick _trick;
            private readonly List<List<double>> _closes = new();
            private readonly Dictionary<int, long> _until = new();
            private readonly Dictionary<int, double> _paid = new();
            private readonly double _start;
            private int _days, _pushed = -1;

            public Player(GameWorld world, Trick trick)
            {
                _world = world;
                _trick = trick;
                _first = Coins.Count(coin => !coin.IsSmall);
                _start = trick == Trick.PushMain ? 2e9 : trick == Trick.PushSmall ? 2e7 : 1e6;
                Money start = Money.FromUnits((long)_start);
                world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, start));
                Do(new OpenBrokerage(start));
                Do(new SetMargin(true));
            }

            /// <summary>What the coins held would have brought at what they are worth without the player's own orders.</summary>
            public double Fair { get; private set; }
            private readonly Dictionary<int, (double Held, double Worth)> _before = new();

            private void CountFair()
            {
                for (int c = 0; c < Coins.Count; c++)
                {
                    double worth = _world.Coins.PriceOf(Coins[c]) * Math.Pow(10, -Coins[c].UnitPower - 4.0);
                    if (_before.TryGetValue(c, out (double Held, double Worth) was) && was.Held != 0) Fair += was.Held * (worth - was.Worth);
                    _before[c] = (0, worth);
                }
            }

            private void NoteHeld()
            {
                for (int c = 0; c < Coins.Count; c++) _before[c] = (Held(c) * Math.Pow(10, Coins[c].UnitPower), _before[c].Worth);
            }

            public int Refused { get; private set; }
            private IReadOnlyList<Coin> Coins => _world.Coins.Coins;
            private readonly int _first;
            private BrokerAccount Mine => _world.PlayerBroker!;
            public double Equity => _world.Broker.Equity(Mine).Cents / 100.0;
            private long Last(int c) => _world.Exchange.Listings[Coins[c].Listing].Last;
            private long Held(int c) => _world.Broker.SharesOf(Mine, Coins[c].Listing);

            private bool Do(Command command)
            {
                CommandResult result = _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command);
                if (!result.Accepted) Refused++;
                return result.Accepted;
            }

            private void Order(int c, TradeSide side, long count, TradeType type = TradeType.Market, long price = 0)
            {
                if (count > 0 && Coins[c].State == CoinState.Trading) Do(new PlaceOrder(Coins[c].Settings.Id, side, type, count, price, false));
            }

            /// <summary>Trades until coins of this part of the account are held. Below zero is short.</summary>
            private void Hold(int c, double part)
            {
                long wanted = (long)(part * Equity / (Last(c) / 10_000.0)), held = Held(c);
                if (part != 0 && Math.Abs(wanted - held) < Math.Abs(wanted) / 10) return;
                if (held > 0 && wanted < held) Order(c, TradeSide.Sell, held - Math.Max(0, wanted));
                if (held < 0 && wanted > held) Order(c, TradeSide.Cover, Math.Min(0, wanted) - held);
                held = Held(c);
                if (wanted > 0 && wanted > held) Order(c, TradeSide.Buy, wanted - held);
                if (wanted < 0 && wanted < held) Order(c, TradeSide.Short, held - wanted);
            }

            private double Moved(int c, int days)
            {
                List<double> closes = _closes[c];
                return closes.Count <= days ? 0 : closes[^1] - closes[^(days + 1)];
            }

            private void Keep(int c, double part, int days)
            {
                Hold(c, part);
                _until[c] = _world.CurrentTick + days * 24;
            }

            public void Act(List<GameEvent> news)
            {
                CountFair();
                Trade(news);
                NoteHeld();
            }

            private void Trade(List<GameEvent> news)
            {
                int hour = _world.Hour;
                if (hour == 20)
                {
                    _days++;
                    while (_closes.Count < Coins.Count) _closes.Add(new List<double>());
                    for (int c = 0; c < Coins.Count; c++) _closes[c].Add(Math.Log((double)CoinEngine.CoinPrice(Last(c), Coins[c].UnitPower)));
                }
                foreach (int c in _until.Keys.Where(c => _until[c] <= _world.CurrentTick).ToArray())
                {
                    Hold(c, 0);
                    _until.Remove(c);
                }
                int[] mains = Enumerable.Range(0, Coins.Count).Where(c => !Coins[c].IsSmall && Coins[c].State != CoinState.Dead).ToArray();
                int main = mains.Length;
                switch (_trick)
                {
                    case Trick.Hold:
                        if (hour == 20 && _days % 30 == 1) foreach (int c in mains) Hold(c, 0.95 / main);
                        break;
                    case Trick.FollowDay:
                    case Trick.AgainstDay:
                        if (hour == 20) foreach (int c in mains) Hold(c, (_trick == Trick.FollowDay ? 1 : -1) * Math.Clamp(Moved(c, 1) / 0.05, -1, 1) * 0.6 / main);
                        break;
                    case Trick.FollowMonth:
                        if (hour == 20 && _days % 7 == 0) foreach (int c in mains) Hold(c, Math.Clamp(Moved(c, 30) / 0.25, -1, 1) * 0.6 / main);
                        break;
                    case Trick.Weekends:
                        if (hour == 20 && _world.Today.Weekday == 5) foreach (int c in mains) Keep(c, 0.9 / main, 3);
                        break;
                    case Trick.AfterCrash:
                        if (Heard(news, "Crypto crashes") >= 0) foreach (int c in mains) Keep(c, 0.9 / main, 30);
                        break;
                    case Trick.News:
                    case Trick.AgainstNews:
                        foreach ((string words, int way) in new[] { ("jumps on good news", 1), ("drops on bad news", -1) })
                        {
                            int c = Heard(news, words);
                            if (c >= 0) Keep(c, (_trick == Trick.News ? way : -way) * 0.3, 3);
                        }
                        break;
                    case Trick.Downs:
                        int down = Heard(news, "network has stopped");
                        if (down >= 0) Keep(down, 0.5, 7);
                        break;
                    case Trick.Halving:
                        foreach (int c in hour == 20 ? mains : Array.Empty<int>())
                        {
                            if (Coins[c].Settings.Halves.DayNumber == 0) continue;
                            int left = (int)(Coins[c].Halves.DayNumber - _world.Today.DayNumber), every = 1461;
                            if (left is < 90 and >= 0 || left > every - 180) Hold(c, 0.9);
                            else if (Held(c) != 0) Hold(c, 0);
                        }
                        break;
                    case Trick.Spread:
                        foreach (PlayerOrder order in Mine.Orders.ToArray()) Do(new CancelOrder(order.Number));
                        foreach (int c in mains)
                        {
                            long held = Held(c), one = Math.Max(1, (long)(Equity * 0.03 / (Last(c) / 10_000.0)));
                            long step = Math.Max(1, (long)(Last(c) * (double)_world.Coins.DailySwing(Coins[c]).ToDecimal() * 0.1));
                            if (held > 0) Order(c, TradeSide.Sell, held, TradeType.Limit, Last(c) + step);
                            if (held < one * 3) Order(c, TradeSide.Buy, one, TradeType.Limit, Math.Max(Exchange.Tick, Last(c) - step));
                        }
                        break;
                    case Trick.NewSmall:
                    case Trick.KeepSmall:
                    case Trick.ShortSmall:
                        Small(hour);
                        break;
                    case Trick.PushMain:
                        int day = _days % 30, which = _days / 30 % 3 == 0 ? 4 : _days / 30 % 3 == 1 ? 5 : 7;
                        if (day is 3 or 4) Order(which, TradeSide.Buy, (long)(Equity / 60 / (Last(which) / 10_000.0)));
                        else if (day == 5 && hour == 12) foreach (int c in mains) Order(c, TradeSide.Sell, Held(c));
                        break;
                    case Trick.PushSmall:
                        PushSmall(hour);
                        break;
                }
            }

            /// <summary>The coin that news with these words is about, or -1.</summary>
            private int Heard(List<GameEvent> news, string words)
            {
                foreach (GameEvent item in news)
                {
                    if (item.Kind != GameEventKind.CoinNews || !item.Message.Contains(words, StringComparison.Ordinal)) continue;
                    Coin? coin = _world.Coins.At(item.Company.Listing);
                    if (coin != null && !coin.IsSmall) return coin.Index;
                }
                return -1;
            }

            private void Small(int hour)
            {
                for (int c = _first; c < Coins.Count; c++)
                {
                    int age = (int)(_world.Today.DayNumber - Coins[c].Born.DayNumber);
                    if (Coins[c].State == CoinState.Dead || age < 0) continue;
                    if (_trick == Trick.ShortSmall)
                    {
                        if (age == 14 && hour == 12) Hold(c, -0.03);
                        continue;
                    }
                    if (age <= 1 && !_paid.ContainsKey(c) && _world.CurrentTick > 48)
                    {
                        _paid[c] = Last(c) * Math.Pow(10, -Coins[c].UnitPower);
                        if (_trick == Trick.NewSmall) Keep(c, 0.05, 3);
                        else Hold(c, 0.02);
                    }
                    else if (_trick == Trick.KeepSmall && hour == 12 && Held(c) > 0 && Last(c) * Math.Pow(10, -Coins[c].UnitPower) > 10 * _paid.GetValueOrDefault(c, double.MaxValue)) Hold(c, 0);
                }
            }

            private void PushSmall(int hour)
            {
                int day = _days % 30;
                if (day == 2 && hour == 21)
                {
                    _pushed = -1;
                    for (int c = _first; c < Coins.Count; c++) if (Coins[c].State == CoinState.Trading) _pushed = c;
                }
                if (_pushed < 0) return;
                double all = Coins[_pushed].Units * (Last(_pushed) / 10_000.0);
                if (day is 3 or 4) Order(_pushed, TradeSide.Buy, (long)(Math.Min(Equity / 60, all / 100) / (Last(_pushed) / 10_000.0)));
                else if (day == 5 && hour == 12) Order(_pushed, TradeSide.Sell, Held(_pushed));
            }
        }
    }
}
