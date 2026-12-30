using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Watches prices minute by minute for weeks, the way somebody does who trades all day, and measures how far they move and
    /// how much trades in half an hour. Without enough of both there is nothing to trade on between the bells.
    /// </summary>
    internal static class ActiveCheck
    {
        private const int Slots = 6, WarmUp = 120;

        private sealed record Bar(GameDate Day, int Half, double Open, double High, double Low, double Close, long Volume);
        private sealed record Found(string Name, double DayMove, double DayRange, double BarRange, double BarMove, double OpenBar, double QuietBar, double Volume, double OfNormal, double Even, double Dollars, double Prices, double Bars);

        /// <param name="part">2 for only the trades with bursts.</param>
        public static int Run(EraPack pack, int seeds, int days, int part)
        {
            if (part == 2) return Joins(pack, seeds, days * 3) ? 0 : 1;
            bool lively = Openings(pack, seeds, days * 3), traded = Show(pack, seeds, days, true);
            Show(pack, seeds, days, false);
            return Joins(pack, seeds, days * 3) & lively && traded ? 0 : 1;
        }

        private sealed record Joined(bool IsBurst, double Gain, int Size);

        /// <summary>
        /// Someone watches three shares and buys or sells short when one runs with many times the usual trading, in the direction it
        /// runs, for half an hour. That should win a bit more often than it loses, after paying the gap between buyers and sellers.
        /// </summary>
        private static bool Joins(EraPack pack, int seeds, int days)
        {
            int[] places = { 3, 15, 35, 65, 100, 140 };
            var trades = new List<Joined>[seeds * 4];
            Parallel.For(0, trades.Length, run =>
            {
                var all = trades[run] = new List<Joined>();
                var world = new GameWorld((ulong)(run / 4) + 1, pack.Settings, new RunRules { Surprises = false });
                for (int hour = 0; hour < WarmUp * GameClock.TicksPerDay; hour++) world.Tick();
                List<Company> shares = world.Companies.Companies.Where(c => c.State == CompanyState.Listed).OrderByDescending(c => (double)world.Exchange.Listings[c.Listing].Last * c.Shares).ToList();
                int[] watched = Enumerable.Range(0, 3).Select(i => shares[places[i * 2 + run % 2] + run % 4 * 4].Listing).ToArray();
                world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, new WatchMarket(watched.Select(i => (long)i).ToArray()));
                var moves = watched.Select(_ => new List<double>()).ToArray();
                var volumes = watched.Select(_ => new List<double>()).ToArray();
                var from = new double[watched.Length];
                var before = new long[watched.Length];
                var open = new (int Until, int Side, double Price, bool Burst)[watched.Length];
                for (int minute = 0; minute < days * GameClock.TicksPerDay * 60; minute++)
                {
                    world.PassMinutes(1);
                    if (world.Session != MarketSession.Main || world.Minute % Bursts.QuarterMinutes != 0) continue;
                    int now = world.Hour * 60 + world.Minute;
                    for (int i = 0; i < watched.Length; i++)
                    {
                        Listing book = world.Exchange.Listings[watched[i]];
                        if (!world.IsListed(watched[i]) || book.IsHalted) { open[i] = default; from[i] = 0; continue; }
                        long volume = book.VolumeToday - before[i];
                        before[i] = book.VolumeToday;
                        double move = from[i] > 0 ? Math.Log(book.Last / from[i]) : 0;
                        if (book.BuyOrders == 0 || book.SellOrders == 0) continue;
                        double Pays(int side) => side > 0 ? book.SellAt(0).Price : book.BuyAt(0).Price;
                        from[i] = book.Last;
                        double usual = moves[i].Count == 0 ? 0 : moves[i].Average(Math.Abs), normal = volumes[i].Count == 0 ? 0 : volumes[i].Average();
                        if (open[i].Side != 0 && now >= open[i].Until)
                        {
                            all.Add(new Joined(open[i].Burst, open[i].Side * Math.Log(Pays(-open[i].Side) / open[i].Price), i * 2 + run % 2));
                            open[i] = default;
                        }
                        if (moves[i].Count == 30 && now is >= 615 and <= 915 && open[i].Side == 0)
                        {
                            bool burst = volume > 2.5 * normal && Math.Abs(move) > 2.5 * usual;
                            if (burst || (minute / 15 + i) % 7 == 0)
                            {
                                int side = burst ? Math.Sign(move) : (minute / 105 + i) % 2 == 0 ? 1 : -1;
                                open[i] = (now + 30, side, Pays(side), burst);
                            }
                        }
                        if (now == 585) continue; // The opening bell itself.
                        moves[i].Add(move);
                        volumes[i].Add(volume);
                        if (moves[i].Count > 30) moves[i].RemoveAt(0);
                        if (volumes[i].Count > 30) volumes[i].RemoveAt(0);
                    }
                }
            });
            List<Joined> bursts = trades.SelectMany(t => t).Where(t => t.IsBurst).ToList(), others = trades.SelectMany(t => t).Where(t => !t.IsBurst).ToList();
            string Say(List<Joined> list) => $"{list.Count(t => t.Gain > 0) / (double)list.Count:P0} won, {list.Average(t => t.Gain):P2} for each trade (from {list.Select(t => t.Gain).Order().ElementAt(list.Count / 20):P1} to {list.Select(t => t.Gain).Order().ElementAt(list.Count * 19 / 20):P1}), {list.Count} trades";
            Console.WriteLine($"Joining a burst for half an hour: {Say(bursts)}, {bursts.Count / (double)trades.Length / 3 / (days * 5 / 7.0):0.0} a day in one share.");
            Console.WriteLine($"Joining at any other time: {Say(others)}.");
            for (int size = 0; size < 6; size++) Console.WriteLine($"  Share {size + 1} of 6, from large to small: {bursts.Where(t => t.Size == size).Average(t => t.Gain):P2} in a burst, {others.Where(t => t.Size == size).Average(t => t.Gain):P2} at any other time.");
            double won = bursts.Count(t => t.Gain > 0) / (double)bursts.Count, gain = bursts.Average(t => t.Gain);
            return Check(won is > 0.5 and < 0.6 && gain is > 0.0003 and < 0.004, "Joining a burst wins a bit more often than it loses, but is never sure");
        }

        /// <summary>How many shares a day make a move worth trading, counted against what each of them usually does in a day.</summary>
        private static bool Openings(EraPack pack, int seeds, int days)
        {
            var found = new double[seeds][];
            Parallel.For(0, seeds, seed =>
            {
                var world = new GameWorld((ulong)seed + 1, pack.Settings, new RunRules { Surprises = false });
                for (int hour = 0; hour < WarmUp * GameClock.TicksPerDay; hour++) world.Tick();
                var counts = new double[11];
                int workdays = 0;
                for (int day = 0; day < days; day++)
                {
                    for (int hour = 0; hour < GameClock.TicksPerDay; hour++) world.Tick();
                    GameDate today = world.Today.AddDays(-1);
                    if (today.IsWeekend) continue;
                    workdays++;
                    foreach (Company company in world.Companies.Companies)
                    {
                        CandleSeries candles = world.Exchange.Listings[company.Listing].Candles;
                        if (company.State != CompanyState.Listed || candles.Daily.Count < 70) continue;
                        double[] closes = candles.Daily.Where(c => c.Date < today).TakeLast(61).Select(c => (double)c.Close).ToArray();
                        double usual = Math.Sqrt(closes.Skip(1).Select((close, i) => Math.Pow(Math.Log(close / closes[i]), 2)).Average()), before = closes[^1];
                        List<Candle> main = candles.Fine.Where(c => c.Date == today && c.Hour >= 114 && c.Hour < 192).ToList();
                        if (main.Count == 0 || main[0].Hour >= 126 || usual <= 0) continue; // Trading may have been halted all morning.
                        double open = Math.Log(main[0].Open / before), half = Math.Log(main.Where(c => c.Hour < 120).DefaultIfEmpty(main[0]).Last().Close / before), high = main.Max(c => c.High), low = main.Min(c => c.Low);
                        counts[0]++;
                        if (Math.Abs(open) >= usual || Math.Abs(half) >= usual) counts[1]++;
                        if (Math.Abs(half) >= 2 * usual) counts[2]++;
                        if (Math.Abs(Math.Log(main[^1].Close / before)) >= 2 * usual) counts[3]++;
                        if (high / low - 1 >= 0.05) counts[4]++;
                        if (high / low - 1 >= 0.10) counts[5]++;
                        counts[6] += usual;
                        // What someone who waits for the bell can still trade: the way from the first price of the day, candle by candle.
                        List<Candle> hour = main.Where(c => c.Hour < 126).ToList();
                        double first = main[0].Open, up = Math.Log(hour.Max(c => c.High) / first), down = -Math.Log(hour.Min(c => c.Low) / first), end = Math.Log(hour[^1].Close / first);
                        if (Math.Max(up, down) >= usual)
                        {
                            counts[7]++;
                            if (Math.Abs(end) >= Math.Max(up, down) * 0.6) counts[8]++;
                            if (hour.Count(c => Math.Abs(Math.Log((double)c.Close / c.Open)) >= usual * 0.15) >= 2) counts[9]++;
                        }
                        if (Math.Max(up, down) >= 0.05) counts[10]++;
                    }
                }
                found[seed] = counts.Select((count, i) => i == 6 ? count / counts[0] : count / workdays).ToArray();
            });
            double Mean(int i) => found.Average(world => world[i]);
            Console.WriteLine($"Of {Mean(0):0} shares on an average day: {Mean(1):0.0} are a full usual day's move away by 10 AM, {Mean(2):0.0} two of them; {Mean(3):0.0} end the day two away; {Mean(4):0.0} swing 5% between the bells and {Mean(5):0.0} swing 10%. The usual day's move is {Mean(6):P2}.");
            Console.WriteLine($"After the opening price, {Mean(7):0.0} a day still move by a full usual day's move before 10:30 AM: {Mean(8):0.0} keep it, the others turn back, and {Mean(9):0.0} need several candles. {Mean(10):0.0} move by 5%.");
            double Part(int i) => Mean(i) / Mean(0);
            return Check(Part(1) is >= 0.07 and <= 0.3, $"On most days 7 to 30 of 100 shares are a full usual day's move away in the first half hour: {Part(1):P0}")
                & Check(Part(7) >= 0.025, $"At least one in 40 a day still makes a full usual day's move after the opening bell: {Part(7):P1}")
                & Check(Part(4) is >= 0.1 and <= 0.35 && Part(5) >= 0.02, $"10 to 35 of 100 shares a day swing 5%, some 10%, and all others stay calm: {Part(4):P0} and {Part(5):P1}")
                & Check(Mean(6) <= 0.045, "The usual share moves less than 4.5% a day");
        }

        private static bool Check(bool passed, string what)
        {
            Console.WriteLine((passed ? "PASS  " : "FAIL  ") + what);
            return passed;
        }

        private static bool Show(EraPack pack, int seeds, int days, bool watching)
        {
            string[] names = { "Index future", "Growth future", "Oil future", "Gold future", "Largest share", "Middle share", "Wildest share", "Index fund", "Main currency" };
            var all = new Found[names.Length, seeds];
            Parallel.For(0, seeds * 3, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, run =>
            {
                int first = run % 3 * 3;
                List<Found> found = Watch(pack, (ulong)(run / 3) + 1, days, first, names, watching);
                for (int i = 0; i < 3; i++) all[first + i, run / 3] = found[i];
            });
            bool wide = true, busy = true;
            Console.WriteLine($"{seeds} worlds, {days} days each, {(watching ? "watched minute by minute" : "with nobody watching")}. All figures are for 9:30 AM to 4 PM.");
            Console.WriteLine($"{"",-16}{"day move",10}{"day range",11}{"30m range",11}{"30m move",10}{"at open",9}{"at noon",9}{"30m units",13}{"of normal",11}{"middle bar",12}{"30m dollars",18}{"prices/30m",12}{"bars/day",10}");
            for (int i = 0; i < names.Length; i++)
            {
                Found[] row = Enumerable.Range(0, seeds).Select(seed => all[i, seed]).ToArray();
                double Mean(Func<Found, double> of) => row.Average(of);
                Console.WriteLine($"{names[i],-16}{Mean(f => f.DayMove),10:P2}{Mean(f => f.DayRange),11:P2}{Mean(f => f.BarRange),11:P2}{Mean(f => f.BarMove),10:P2}{Mean(f => f.OpenBar),9:P2}{Mean(f => f.QuietBar),9:P2}{Mean(f => f.Volume),13:N0}{Mean(f => f.OfNormal),11:P0}{Mean(f => f.Even),12:P0}{Mean(f => f.Dollars),18:N0}{Mean(f => f.Prices),12:0.0}{Mean(f => f.Bars),10:0.0}");
                wide &= Mean(f => f.BarRange) >= (i == names.Length - 1 ? 0.0012 : 0.002);
                busy &= Mean(f => f.OfNormal) >= 0.6 && Mean(f => f.Bars) >= 10;
            }
            return !watching || (Check(wide, "Every kind of thing to trade moves enough in half an hour") & Check(busy, "And trades in nearly every half hour"));
        }

        private static List<Found> Watch(EraPack pack, ulong seed, int days, int first, string[] names, bool watching)
        {
            var world = new GameWorld(seed, pack.Settings, new RunRules { Surprises = false });
            for (int hour = 0; hour < WarmUp * GameClock.TicksPerDay; hour++) world.Tick();
            List<Company> shares = world.Companies.Companies.Where(c => c.State == CompanyState.Listed).OrderByDescending(c => (double)world.Exchange.Listings[c.Listing].Last * c.Shares).ToList();
            int Future(string id) => world.Contracts.Contracts.First(c => c.Settings.Id == id).Listing;
            int[] places =
            {
                Future("market_future"), Future("growth_20_future"), Future("crude_oil_future"), Future("gold_future"), shares[0].Listing, shares[shares.Count / 2].Listing,
                shares.OrderByDescending(c => c.Settings.Risk).First().Listing, world.Assets.Funds[0].Listing, Future("florin"),
            };
            int[] watched = { places[first], places[first + 1], places[first + 2] };
            var bars = watched.Select(_ => new List<Bar>()).ToArray();
            var prices = new int[3];
            var last = new long[watched.Length];
            int minutes = 0;
            if (watching) world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, new WatchMarket(watched.Select(i => (long)i).ToArray()));
            for (int day = 0; day < days; day++)
            {
                for (int minute = 0; minute < GameClock.TicksPerDay * 60; minute++)
                {
                    world.PassMinutes(1);
                    if (world.Session != MarketSession.Main) continue;
                    minutes++;
                    for (int i = 0; i < watched.Length; i++)
                    {
                        long now = world.Exchange.Listings[watched[i]].Last;
                        if (now != last[i]) prices[i]++;
                        last[i] = now;
                    }
                }
                for (int i = 0; i < watched.Length; i++) Collect(world.Exchange.Listings[watched[i]].Candles.Fine, bars[i]);
            }
            var found = new List<Found>();
            for (int i = 0; i < watched.Length; i++)
            {
                Listing book = world.Exchange.Listings[watched[i]];
                List<Bar> main = bars[i].Where(bar => bar.Half >= 19 && bar.Half < 32 && !bar.Day.IsWeekend).ToList();
                var byDay = main.GroupBy(bar => bar.Day).Where(day => day.Count() >= 5).ToList();
                double one = world.Broker.ValueOf(watched[i], 1).Cents / 100.0, volume = main.Average(bar => bar.Volume);
                List<double> closes = byDay.Select(day => day.Last().Close).ToList();
                double moves = Math.Sqrt(closes.Skip(1).Select((close, at) => Math.Pow(Math.Log(close / closes[at]), 2)).Average());
                found.Add(new Found(names[first + i], moves, byDay.Average(day => day.Max(b => b.High) / day.Min(b => b.Low) - 1), main.Average(Range), main.Average(bar => Math.Abs(bar.Close / bar.Open - 1)),
                    main.Where(bar => bar.Half == 19).Select(Range).DefaultIfEmpty().Average(), main.Where(bar => bar.Half == 25).Select(Range).DefaultIfEmpty().Average(), volume, volume * 13 / book.NormalVolume, main.Select(bar => bar.Volume).OrderBy(units => units).ElementAt(main.Count / 2) / volume, volume * one, prices[i] * 30.0 / minutes, main.Count / (double)byDay.Count));
            }
            return found;
        }

        private static double Range(Bar bar) => bar.High / bar.Low - 1;

        private static void Collect(IReadOnlyList<Candle> fine, List<Bar> bars)
        {
            (GameDate Day, int Half) newest = bars.Count == 0 ? default : (bars[^1].Day, bars[^1].Half);
            foreach (IGrouping<(GameDate Date, int Half), Candle> half in fine.GroupBy(c => (c.Date, c.Hour / Slots)))
            {
                if (bars.Count > 0 && (half.Key.Date < newest.Day || (half.Key.Date == newest.Day && half.Key.Half <= newest.Half))) continue;
                // As on the chart of ten days, a candle begins where the last one ended.
                double open = bars.Count > 0 && bars[^1].Day == half.Key.Date && half.Key.Half > 19 ? bars[^1].Close : half.First().Open;
                bars.Add(new Bar(half.Key.Date, half.Key.Half, open, Math.Max(open, half.Max(c => c.High)), Math.Min(open, half.Min(c => c.Low)), half.Last().Close, half.Sum(c => c.Volume)));
            }
        }
    }
}
