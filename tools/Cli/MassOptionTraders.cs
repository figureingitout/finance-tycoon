using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Computer players who each repeat one trick with options. The careful ones are too small to move a price, so they all
    /// trade on paper in the same worlds, at the prices a player would pay and get. The rich ones who push prices play for
    /// real, each in worlds of their own.
    /// </summary>
    internal static class MassOptionTraders
    {
        private enum Trick
        {
            /// <summary>Owns the fund of the whole market. The one that others are compared with.</summary>
            HoldFund,

            /// <summary>Always has calls, puts, or both on many shares, bought about a month ahead.</summary>
            BuyCalls, BuyPuts, BuyBoth,

            /// <summary>Always sells them instead.</summary>
            SellCalls, SellPuts, SellBoth,

            /// <summary>Sells calls and puts that are far away, for a small sum that is nearly always kept.</summary>
            SellFar, BuyFar,

            /// <summary>Bets on a large move on the day of results, or against one.</summary>
            BuyResults, SellResults,

            /// <summary>Trades options on shares with a craze around them.</summary>
            HotCalls, HotPuts, SellHotCalls, SellHotPuts,

            /// <summary>After a day three times as wild as usual: with the move, against it, for more of it, or for quiet.</summary>
            FollowMove, AgainstMove, BuyAfterMove, SellAfterMove,

            /// <summary>Over the weekend or the night only, on funds and shares.</summary>
            BuyWeekend, SellWeekend, BuyNight, SellNight,

            /// <summary>On the last day of options on the broadest funds, from the opening to the closing bell.</summary>
            BuyLastDay, SellLastDay,

            /// <summary>For the longest time on offer.</summary>
            BuyLong, SellLong,

            // ---- From here on they are rich and play for real ----

            /// <summary>Buys calls, pushes the share up with $500 million, and sells the calls and then the shares.</summary>
            PushUp,

            /// <summary>Buys puts, sells shares short to push the price down, and sells the puts.</summary>
            PushDown,

            /// <summary>Buys shares, then so many calls that others must buy shares too, and sells the shares into it.</summary>
            PushByCalls,

            /// <summary>Sells puts and calls on a small share and buys or sells it before the bell so that they end worthless.</summary>
            PinLastDay,
        }

        private const Trick FirstRich = Trick.PushUp;
        private const double Paper = 1e6;

        private sealed record Result(Trick Trick, List<double> Returns, double Growth, bool Sound, int Trades, int PerYear);

        public static int Run(EraPack pack, int seeds, int years, int part)
        {
            var timer = Stopwatch.StartNew();
            var results = new List<Result>();
            Trick[] rich = Enum.GetValues<Trick>().Where(trick => trick >= FirstRich).ToArray();
            int papers = part == 3 ? 0 : seeds, games = part == 2 ? 0 : seeds * rich.Length;
            Parallel.For(0, papers + games, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i =>
            {
                List<Result> found = i < papers ? OnPaper(pack, (ulong)i + 801, years) : new List<Result> { ForReal(pack, (ulong)((i - papers) / rich.Length) + 901, rich[(i - papers) % rich.Length], years) };
                lock (results) results.AddRange(found);
            });
            Console.WriteLine($"{papers} worlds on paper and {games} for real, of {years} years, in {timer.Elapsed.TotalSeconds:0.0} s");
            Console.WriteLine($"{"",-14}{"a year",9}{"swings",9}{"earned per swing",18}{"lowest",9}{"highest",9}{"trades",9}");
            var checks = new List<(string Name, bool Passed)> { ("Money and shares add up in every game", results.All(result => result.Sound)) };
            double chance = 1 / Math.Sqrt(Math.Max(1, seeds * years));
            foreach (var group in results.GroupBy(result => result.Trick).OrderBy(group => group.Key))
            {
                double[] all = group.SelectMany(result => result.Returns).ToArray(), growth = group.Select(result => result.Growth).Order().ToArray();
                double mean = all.Average() * group.First().PerYear, swing = Math.Sqrt(all.Sum(r => (r - all.Average()) * (r - all.Average())) / all.Length * group.First().PerYear), per = mean / Math.Max(1e-9, swing);
                Console.WriteLine($"{group.Key,-14}{mean,9:P1}{swing,9:P1}{per,18:0.00}{growth[0],9:P1}{growth[^1],9:P1}{group.Sum(result => result.Trades),9}");
                if (group.Key >= FirstRich) checks.Add(($"{group.Key} does not pay more than chance can add", mean < 2 * swing * chance));
                else checks.Add(($"{group.Key} earns less than 0.6 for each 1 of swings, and what chance can add", per < 0.6 + 2.5 * chance));
            }
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(check => check.Passed) ? 0 : 1;
        }

        // ---- On paper ---------------------------------------------------------------------------------------

        private sealed class Bet
        {
            public OptionSeries Series;

            /// <summary>In shares, below zero for options sold.</summary>
            public double Units;
            public GameDate Ends;
            public int EndHour;
            public long Outstanding;
            public double Worth;
        }

        private sealed class Book
        {
            public double Cash = Paper;
            public double Before = Paper;
            public int Trades;
            public readonly List<Bet> Bets = new();
            public readonly List<double> Returns = new();
        }

        private static List<Result> OnPaper(EraPack pack, ulong seed, int years)
        {
            var world = new GameWorld(seed, pack.Settings, new RunRules { Surprises = false });
            Trick[] tricks = Enum.GetValues<Trick>().Where(trick => trick < FirstRich).ToArray();
            var books = tricks.ToDictionary(trick => trick, _ => new Book());
            var closes = new Dictionary<int, List<double>>();
            var lives = new Dictionary<(int, GameDate), OptionLife>();
            int fund = world.FindListing("whole_market_fund");
            double fundStart = 0;
            for (long hour = 0; hour < years * 365L * 24; hour++)
            {
                world.Tick();
                lives.Clear();
                if (world.Today.IsWeekend || world.Hour is not (10 or 11 or 15 or 16)) continue;
                foreach (Book book in books.Values) Settle(book);
                if (world.Hour == 16)
                {
                    for (int i = 0; i < world.Exchange.Listings.Count; i++)
                    {
                        if (!closes.ContainsKey(i)) closes[i] = new List<double>();
                        closes[i].Add(world.Exchange.Listings[i].Last);
                    }
                    foreach (Trick trick in tricks)
                    {
                        Book book = books[trick];
                        double now = trick == Trick.HoldFund ? Paper * (fundStart == 0 ? 1 : Price(fund) / fundStart) : book.Cash + book.Bets.Sum(Mark);
                        if (trick == Trick.HoldFund && fundStart == 0) fundStart = Price(fund);

                        // Everything is counted against the same sum, so that one bad year does not make later ones look small.
                        book.Returns.Add((now - book.Before) / Paper);
                        book.Before = now;
                    }
                    continue;
                }
                if (closes.Count == 0 || closes[fund].Count < 60) continue;
                foreach (int listing in Offered()) Think(listing);
            }
            return tricks.Select(trick => new Result(trick, books[trick].Returns, (books[trick].Before / Paper - 1) / years, true, books[trick].Trades, 261)).ToList();

            double Price(int listing) => world.Exchange.Listings[listing].Last / 10_000.0;
            OptionLife Life(int listing, GameDate day)
            {
                if (!lives.TryGetValue((listing, day), out OptionLife life)) lives[(listing, day)] = life = world.LifeOf(listing, day);
                return life;
            }
            OptionQuote Quote(OptionSeries series) => world.QuoteOption(series, world.Exchange.Listings[series.Listing].Last, Life(series.Listing, series.LastDay));
            double Mark(Bet bet) => bet.Worth = bet.Units * Quote(bet.Series).Value / 10_000.0;

            IEnumerable<int> Offered() => world.Companies.Companies.Select(company => company.Listing).Concat(world.Assets.Funds.Select(item => item.Listing)).Where(listing => world.NoOptionsBecause(listing).Length == 0 && !world.Exchange.Listings[listing].IsHalted);

            void Settle(Book book)
            {
                for (int i = book.Bets.Count - 1; i >= 0; i--)
                {
                    Bet bet = book.Bets[i];
                    Listing listing = world.Exchange.Listings[bet.Series.Listing];
                    double change = (double)listing.Shares / Math.Max(1, bet.Outstanding);
                    if (change is > 1.4 or < 0.7 || !world.IsListed(bet.Series.Listing))
                    {
                        // A split or the end of a company. Paper does not follow that, so it counts as closed the evening before.
                        book.Cash += bet.Worth;
                        book.Bets.RemoveAt(i);
                    }
                    else if (world.Today >= bet.Series.LastDay && world.Hour >= 16)
                    {
                        book.Cash += bet.Units * OptionMath.UsedNow(bet.Series.Call, listing.Last, bet.Series.Strike) / 10_000.0;
                        book.Bets.RemoveAt(i);
                    }
                    else if (world.Hour < 16 && (world.Today > bet.Ends || world.Today == bet.Ends && world.Hour >= bet.EndHour) && !listing.IsHalted)
                    {
                        OptionQuote quote = Quote(bet.Series);
                        book.Cash += bet.Units * (bet.Units > 0 ? Broker.BidOf(quote) : Broker.AskOf(quote)) / 10_000.0;
                        book.Bets.RemoveAt(i);
                    }
                }
            }

            /// Bets a part of the money on a share. The part is the price of the shares that the options are for.
            void Bet(Trick trick, int listing, bool call, double away, int days, double part, GameDate? until = null, int untilHour = 0)
            {
                List<GameDate> on = world.OptionDays(listing);
                GameDate last = on.Find(day => day.DayNumber - world.Today.DayNumber >= days);
                if (last.DayNumber == 0) last = on[^1];
                long price = world.Exchange.Listings[listing].Last, wanted = (long)(price * away), strike = world.OptionStrikes(listing, last).MinBy(item => Math.Abs(item - wanted));
                var series = new OptionSeries(listing, call, strike, last);
                OptionQuote quote = Quote(series);
                double units = Paper * part / (price / 10_000.0);
                long each = units > 0 ? Broker.AskOf(quote) : Broker.BidOf(quote);
                if (each == 0) return;
                Book book = books[trick];
                book.Cash -= units * each / 10_000.0;
                var bet = new Bet { Series = series, Units = units, Ends = until ?? last, EndHour = until == null ? 99 : untilHour, Outstanding = world.Exchange.Listings[listing].Shares };
                Mark(bet);
                book.Bets.Add(bet);
                book.Trades++;
            }

            void Both(Trick buy, Trick sell, int listing, double away, int days, double part, GameDate? until = null, int untilHour = 0)
            {
                foreach (bool call in new[] { true, false })
                {
                    double at = call ? 1 + away : 1 / (1 + away);
                    Bet(buy, listing, call, at, days, part, until, untilHour);
                    Bet(sell, listing, call, at, days, -part, until, untilHour);
                }
            }

            void Think(int listing)
            {
                Company? company = world.Companies.At(listing);
                GameDate today = world.Today, tomorrow = today.AddDays(1).NextWorkday();
                bool busy = company == null || listing % 4 == world.Today.DayNumber / 7 % 4;
                if (world.Hour == 11)
                {
                    // A quarter of all shares each week, on one of its days, so that about as many are always open.
                    if (listing % 5 == today.Weekday - 1 && busy)
                    {
                        Bet(Trick.BuyCalls, listing, true, 1, 28, 0.02);
                        Bet(Trick.SellCalls, listing, true, 1, 28, -0.02);
                        Bet(Trick.BuyPuts, listing, false, 1, 28, 0.02);
                        Bet(Trick.SellPuts, listing, false, 1, 28, -0.02);
                        Both(Trick.BuyBoth, Trick.SellBoth, listing, 0, 28, 0.02);
                        Both(Trick.BuyFar, Trick.SellFar, listing, 0.2, 28, 0.02);
                        if (listing % 40 == today.DayNumber % 40) Both(Trick.BuyLong, Trick.SellLong, listing, 0, 360, 0.04);
                    }
                    if (company != null && company.IsHot && listing % 5 == today.Weekday - 1)
                    {
                        Bet(Trick.HotCalls, listing, true, 1.1, 14, 0.03);
                        Bet(Trick.HotPuts, listing, false, 0.9, 14, 0.03);
                        Bet(Trick.SellHotCalls, listing, true, 1.1, 14, -0.03);
                        Bet(Trick.SellHotPuts, listing, false, 0.9, 14, -0.03);
                    }
                    return;
                }
                if (world.Hour == 10)
                {
                    if (company == null && world.OptionDays(listing)[0] == today) Both(Trick.BuyLastDay, Trick.SellLastDay, listing, 0, 0, 0.1);
                    List<double> past = closes.TryGetValue(listing, out List<double>? found) ? found : new List<double>();
                    if (company == null || past.Count < 42) return;
                    double usual = Math.Sqrt(Enumerable.Range(past.Count - 41, 40).Average(i => Math.Pow(Math.Log(past[i] / past[i - 1]), 2))), move = Math.Log(past[^1] / past[^2]);
                    if (Math.Abs(move) < 3 * usual || Math.Abs(move) > 0.69) return;
                    GameDate later = today.AddDays(3).NextWorkday();
                    Bet(Trick.FollowMove, listing, move > 0, 1, 10, 0.05, later, 11);
                    Bet(Trick.AgainstMove, listing, move < 0, 1, 10, 0.05, later, 11);
                    Both(Trick.BuyAfterMove, Trick.SellAfterMove, listing, 0, 10, 0.05, later, 11);
                    return;
                }
                if (world.Hour != 15) return;
                if (company != null && world.Companies.NextResultsDay(company, today) is GameDate results && results == tomorrow)
                    Both(Trick.BuyResults, Trick.SellResults, listing, 0, (int)(results.DayNumber - today.DayNumber) + 1, 0.05, results.AddDays(1).NextWorkday(), 10);
                if (company == null || listing % 10 == 0)
                {
                    bool friday = today.Weekday == 5;
                    if (friday) Both(Trick.BuyWeekend, Trick.SellWeekend, listing, 0, 5, 0.05, tomorrow, 10);
                    else if (listing % 5 == today.Weekday - 1) Both(Trick.BuyNight, Trick.SellNight, listing, 0, 5, 0.05, tomorrow, 10);
                }
            }
        }

        // ---- For real ---------------------------------------------------------------------------------------

        private static Result ForReal(EraPack pack, ulong seed, Trick trick, int years)
        {
            const long Rich = 1_000_000_000;
            var world = new GameWorld(seed, pack.Settings, new RunRules { StartingCash = Money.FromUnits(2 * Rich), Surprises = false });
            int trades = 0;
            Do(new OpenBrokerage(Money.FromUnits(2 * Rich - 1_000)));
            Do(new SetMargin(true));
            BrokerAccount account = world.PlayerBroker!;
            var random = new Random((int)seed);
            var returns = new List<double>();
            double gained = 0;
            while (world.CurrentTick < 70 * 24) world.Tick();
            for (int round = 0; round < years * 12; round++)
            {
                To(10);

                // Shares that are easy to push, but have enough trade for many options.
                int[] all = world.Companies.Companies.Where(company => world.NoOptionsBecause(company.Listing).Length == 0 && !company.IsHot && !world.Exchange.Listings[company.Listing].IsHalted).Select(company => company.Listing).ToArray();
                int listing = all[random.Next(all.Length)];
                string id = world.IdOf(listing);
                Listing book = world.Exchange.Listings[listing];
                double before = Equity();
                long usual = book.NormalVolume, many = Math.Max(1, usual / 100 / 2);
                GameDate last = world.OptionDays(listing).First(day => day.DayNumber - world.Today.DayNumber >= 7);
                long strike = world.OptionStrikes(listing, last).MinBy(item => Math.Abs(item - book.Last));
                switch (trick)
                {
                    case Trick.PushUp:
                    case Trick.PushDown:
                        bool up = trick == Trick.PushUp;
                        Slices(up, strike, last, many, 1);
                        for (int i = 0; i < 3; i++)
                        {
                            Do(new PlaceOrder(id, up ? TradeSide.Buy : TradeSide.Short, TradeType.Market, Math.Max(1, usual / 3), 0, false));
                            world.Tick();
                        }
                        Slices(up, strike, last, many, -1);
                        GetOut();
                        break;
                    case Trick.PushByCalls:
                        Do(new PlaceOrder(id, TradeSide.Buy, TradeType.Market, Math.Max(1, usual / 4), 0, false));
                        world.Tick();
                        Slices(true, strike, last, many, 1);
                        GetOut();
                        To(11);
                        Slices(true, strike, last, many, -1);
                        break;
                    case Trick.PinLastDay:
                        while (world.Today.DayNumber < last.DayNumber) To(10);
                        if (world.NoOptionsBecause(listing).Length > 0) break;
                        strike = world.OptionStrikes(listing, last).MinBy(item => Math.Abs(item - book.Last));
                        long sold = Math.Max(1, many / 2);
                        Do(new TradeOptions(id, sold, null, false).Add(true, strike, last, -1).Add(false, strike, last, -1));
                        for (int i = 0; i < 5; i++)
                        {
                            world.Tick();
                            if (world.Hour < 14 || account.Options.Count == 0) continue;
                            long held = world.Broker.SharesOf(account, listing), more = Math.Max(1, usual / 5);
                            if (book.Last > strike) Do(new PlaceOrder(id, held > 0 ? TradeSide.Sell : TradeSide.Short, TradeType.Market, held > 0 ? held : more, 0, false));
                            else Do(new PlaceOrder(id, held < 0 ? TradeSide.Cover : TradeSide.Buy, TradeType.Market, held < 0 ? -held : more, 0, false));
                        }
                        break;
                }
                for (int day = 0; day < 9; day++)
                {
                    To(12);
                    GetOut();
                    foreach (OptionPosition item in account.Options.ToArray())
                        Do(new TradeOptions(world.IdOf(item.Series.Listing), Math.Abs(item.Contracts), null, false).Add(item.Series.Call, item.Series.Strike, item.Series.LastDay, item.Contracts > 0 ? -1 : 1));
                    if (day > 1 && account.Options.Count == 0 && world.Broker.HeldValue(account) == Money.Zero) break;
                }
                double result = (Equity() - before) / Rich;
                gained += result;
                returns.Add(result);

                void Slices(bool call, long at, GameDate end, long contracts, int side)
                {
                    for (int i = 0; i < 4; i++) Do(new TradeOptions(id, Math.Max(1, contracts / 4), null, false).Add(call, at, end, side));
                }

                void GetOut()
                {
                    for (int i = 0; i < world.Exchange.Listings.Count; i++)
                    {
                        long held = world.Broker.SharesOf(account, i);
                        if (held != 0) Do(new PlaceOrder(world.IdOf(i), held > 0 ? TradeSide.Sell : TradeSide.Cover, TradeType.Market, Math.Abs(held), 0, false));
                    }
                }
            }
            bool sound = world.LedgerSum() == Money.Zero;
            for (int i = 0; i < world.Exchange.Listings.Count; i++) sound &= !world.IsListed(i) || world.Exchange.CountShares(i) == world.Exchange.Listings[i].Shares;
            return new Result(trick, returns, gained / years, sound, trades, 12);

            // The interest on money that waits belongs to nobody's trick, so there is none at the broker.
            double Equity() => world.Broker.Equity(account).Cents / 100.0;

            void To(int hour)
            {
                do world.Tick(); while (world.Hour != hour || world.Today.IsWeekend);
            }

            void Do(Command command)
            {
                if (world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command).Accepted) trades++;
            }
        }
    }
}
