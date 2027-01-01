using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Sends orders of every size into every kind of market, by day, at night and on a weekend, and measures how far each one
    /// moves the price, what is left of it an hour and a day later, and what buying and selling it all again costs.
    /// </summary>
    internal static class OrderCheck
    {
        /// <summary>Without a limit more and more games run at once, until the computer has no memory left.</summary>
        private static readonly ParallelOptions AtOnce = new() { MaxDegreeOfParallelism = Environment.ProcessorCount };

        private static readonly double[] Sizes = { 0.0001, 0.001, 0.01, 0.1, 1, 5, 19 };
        private static readonly (string Name, int Day, int Hour)[] Times = { ("day", 2, 11), ("night", 2, 2), ("weekend", 6, 14) };

        private sealed record Found(string Id, string Name, int Time, double Size, double Dollars, double Swing, double Moved, double AfterHour, double AfterDay, double Paid, double Back, double Lost, bool Done);

        /// <param name="part">1 for how far orders move prices, 2 for ways to push a price and gain from it.</param>
        public static int Run(EraPack pack, int seeds, int part, int first = 0, int last = 99)
        {
            if (part == 2 || part == 4) return Push(pack, seeds, part == 4, first, last) ? 0 : 1;
            if (part == 3) return Unload(pack, seeds);
            var world = Start(pack, 1);
            var ids = new List<string>();
            foreach (var contract in world.Contracts.Contracts.Where(c => c.Slot == 0)) ids.Add(contract.Id);
            ids.AddRange(world.Assets.Funds.Take(12).Select(f => world.IdOf(f.Listing)));
            ids.AddRange(world.Assets.Bonds.Take(6).Select(b => world.IdOf(b.Listing)));
            ids.AddRange(world.Companies.Companies.Where(c => world.IsListed(c.Listing)).OrderByDescending(c => (double)world.Exchange.Listings[c.Listing].Last * c.Shares).Where((_, i) => i is 0 or 20 or 100 or 200).Select(c => world.IdOf(c.Listing)));
            foreach (string id in ids)
            {
                var games = new List<(int Time, double Size, int Seed)>();
                for (int t = 0; t < Times.Length; t++) foreach (double size in Sizes) for (int s = 1; s <= seeds; s++) games.Add((t, size, s));
                var all = new Found[games.Count];
                Parallel.For(0, games.Count, AtOnce, i => all[i] = Play(pack, id, games[i].Time, games[i].Size, games[i].Seed));
                Found some = all.First(f => f.Id == id);
                Console.WriteLine();
                Console.WriteLine($"{some.Name} ({id}): {all.First(f => f.Id == id && f.Size == 1).Dollars / 1e9:N2}B a normal day, moves {some.Swing:P2} a day");
                Console.WriteLine($"  {"",-9}{"of a day",9}{"$ million",14}{"moves",9}{"an hour",9}{"a day",9}{"paid",9}{"back moves",12}{"round trip",12}");
                foreach (var group in all.Where(f => f.Id == id).GroupBy(f => (f.Time, f.Size)))
                {
                    double Of(Func<Found, double> what) => group.Average(what);
                    Console.WriteLine($"  {Times[group.Key.Time].Name,-9}{group.Key.Size,9:P2}{Of(f => f.Dollars) / 1e6,14:N2}{Of(f => f.Moved),9:P2}{Of(f => f.AfterHour),9:P2}{Of(f => f.AfterDay),9:P2}{Of(f => f.Paid),9:P2}{Of(f => f.Back),12:P2}{Of(f => f.Lost),12:P2}{(group.All(f => f.Done) ? "" : "  not all sold")}");
                }
            }
            return 0;
        }

        // ---- Selling a lot ---------------------------------------------------------------------------------

        private const long Lot = 25_000_000;

        /// <summary>
        /// Somebody owns 25 million shares and sells them in several orders. Shows how far each order takes the price and how much
        /// of that is back before the next one.
        /// </summary>
        private static int Unload(EraPack pack, int seeds)
        {
            GameWorld first = Start(pack, 1);
            double Size(Sim.Companies.Company c) => (double)first.Exchange.Listings[c.Listing].Last * c.Shares / 10_000;
            var ranked = first.Companies.Companies.Where(c => first.IsListed(c.Listing) && c.Shares >= 3 * Lot).OrderByDescending(Size).ToList();
            foreach (int place in new[] { 0, 10, 40, 80, 120, ranked.Count - 1 })
            {
                Sim.Companies.Company company = ranked[Math.Min(place, ranked.Count - 1)];
                string id = first.IdOf(company.Listing);
                Listing book = first.Exchange.Listings[company.Listing];
                Console.WriteLine();
                Console.WriteLine($"{company.Settings.Name}: worth ${Size(company) / 1e9:N2}B, {company.Shares / 1e6:N0} million shares at ${book.Last / 1e4:N2}, {book.NormalVolume / 1e6:N2} million trade a day. {Lot / 1e6:N0} million are {(double)Lot / company.Shares:P1} of it and {(double)Lot / book.NormalVolume:N1} days");
                foreach ((string when, int hour, int orders, int minutes) in new[] { ("at once, 11 AM", 11, 1, 0), ("5 orders, a minute apart, 11 AM", 11, 5, 1), ("5 orders, an hour apart, 10 AM", 10, 5, 60), ("10 orders, a day apart, 11 AM", 11, 10, 1440), ("at once, 2 AM", 2, 1, 0), ("5 orders, a minute apart, 2 AM", 2, 5, 1) })
                {
                    var runs = new string[seeds];
                    Parallel.For(0, seeds, AtOnce, s => runs[s] = Sold(pack, s + 1, id, hour, orders, minutes));
                    foreach (string run in runs) Console.WriteLine($"  {when,-34}{run}");
                }
            }
            return 0;
        }

        private static string Sold(EraPack pack, int seed, string id, int hour, int orders, int minutes)
        {
            GameWorld world = Start(pack, seed);
            Money money = Money.FromUnits(20_000_000_000_000);
            world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, money));
            CommandResult Do(Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);
            Do(new OpenBrokerage(money));
            int listing = world.FindListing(id);
            Listing book = world.Exchange.Listings[listing];

            // They come in slowly, and then the market has a month to forget it.
            long Held() => world.Broker.SharesOf(world.PlayerBroker!, listing);
            for (int hours = 0; Held() < Lot && hours < 3_000; hours++)
            {
                if (world.Session == MarketSession.Main) Do(new PlaceOrder(id, TradeSide.Buy, TradeType.Market, Math.Min(Lot - Held(), Math.Max(1, Lot / 60)), 0, false));
                world.Tick();
            }
            for (int hours = 0; hours < 24 * 30; hours++) world.Tick();
            while (world.Today.IsWeekend || world.Hour != hour || book.IsHalted) world.Tick();
            Do(new WatchMarket(new[] { (long)listing }));
            long have = Held();
            double start = book.Last, before = world.Broker.Equity(world.PlayerBroker!).Cents;
            var steps = new List<string>();
            for (int i = 0; i < orders; i++)
            {
                CommandResult result = Do(new PlaceOrder(id, TradeSide.Sell, TradeType.Market, i == orders - 1 ? Held() : have / orders, 0, false));
                double after = book.Last / start - 1;
                world.PassMinutes(Math.Max(1, minutes));
                steps.Add($"{after:P1} then {book.Last / start - 1:P1}" + (result.Accepted ? "" : " (" + result.Message + ")") + (book.IsHalted ? " halted" : ""));
            }
            double last = book.Last / start - 1;
            for (int i = 0; i < 24; i++) world.PassMinutes(60);
            return $"{string.Join(" | ", steps)}; a day later {book.Last / start - 1:P1}; got {1 + (world.Broker.Equity(world.PlayerBroker!).Cents - before) / 100 / (have * start / 1e4):P1} of the price; {Held():N0} left";
        }

        // ---- Pushing ---------------------------------------------------------------------------------------

        private sealed record Way(string Name, double Clip, int Times, bool OutAtOnce, bool Through);

        /// <summary>
        /// Somebody with trillions buys in one way and gets out in another, minute by minute, and the same the other way round, so
        /// that what the market does by itself cancels out. Whatever is left is what the pushing earned, and it may never be a gain.
        /// </summary>
        private static bool Push(EraPack pack, int seeds, bool onlyShares, int first, int last)
        {
            var ways = new List<Way>();
            foreach (double clip in new[] { 0.02, 0.1, 0.3, 1, 3 })
            {
                foreach (int times in new[] { 1, 5, 18 })
                {
                    if (clip * times > 18) continue;
                    ways.Add(new Way("in steps, out at once", clip, times, true, false));
                    if (times == 1) continue;
                    ways.Add(new Way("at once, out in steps", clip, times, false, false));
                    ways.Add(new Way("back and forth", clip, times, true, true));
                }
            }
            ways = ways.GetRange(Math.Min(first, ways.Count - 1), Math.Min(last + 1, ways.Count) - Math.Min(first, ways.Count - 1));
            (string Name, int Hour)[] when = { ("10 AM", 10), ("3 PM", 15), ("2 AM", 2) };
            bool good = true;
            string[] shares = { ShareAt(pack, 10), ShareAt(pack, 120) }, wide = { "market_future_1", "crude_oil_future_1", "florin", "base_rate_future_1", "whole_market_fund", "government_10_a" };
            foreach (string id in onlyShares ? shares : wide.Concat(shares))
            {
                var all = new double[when.Length, ways.Count, seeds];
                Parallel.For(0, when.Length * ways.Count * seeds, AtOnce, i =>
                {
                    int seed = i % seeds, way = i / seeds % ways.Count, at = i / seeds / ways.Count;
                    all[at, way, seed] = (Pushed(pack, seed + 1, id, when[at].Hour, ways[way], 1) + Pushed(pack, seed + 1, id, when[at].Hour, ways[way], -1)) / 2;
                });
                Console.WriteLine();
                Console.WriteLine($"{id,-55}" + string.Join("", when.Select(w => $"{w.Name,12}")));
                for (int way = 0; way < ways.Count; way++)
                {
                    // A price also moves by itself, so a gain only counts when it is more than luck.
                    double[] mean = new double[when.Length];
                    bool gains = false;
                    for (int at = 0; at < when.Length; at++)
                    {
                        double[] games = Enumerable.Range(0, seeds).Select(seed => all[at, way, seed]).Where(gain => !double.IsNaN(gain)).ToArray();
                        mean[at] = games.Length == 0 ? double.NaN : games.Average();
                        double luck = games.Length < 2 ? 0 : Math.Sqrt(games.Sum(gain => (gain - mean[at]) * (gain - mean[at])) / (games.Length - 1) / games.Length);
                        gains |= mean[at] > Math.Max(0.0002, 5 * luck);
                    }
                    good &= !gains;
                    Console.WriteLine($"  {ways[way].Name,-24}{ways[way].Clip,8:P0} of a day x {ways[way].Times,2}   " + string.Join("", mean.Select(m => $"{m,12:P3}")) + (gains ? "  GAINS" : ""));
                }
            }
            Console.WriteLine((good ? "PASS  " : "FAIL  ") + "Nobody gains from pushing a price back and forth");
            return good;
        }

        private static string ShareAt(EraPack pack, int place)
        {
            GameWorld world = Start(pack, 1);
            return world.Companies.Companies.Where(c => world.IsListed(c.Listing)).OrderByDescending(c => (double)world.Exchange.Listings[c.Listing].Last * c.Shares).Skip(place).First().Settings.Id;
        }

        /// <summary>What it earned, as a part of all that was traded.</summary>
        private static double Pushed(EraPack pack, int seed, string id, int hour, Way way, int side)
        {
            GameWorld world = Start(pack, seed);
            while (world.Today.IsWeekend || world.Hour != hour) world.Tick();
            Money money = Money.FromUnits(20_000_000_000_000);
            world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, money));
            bool Do(Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command).Accepted;
            Do(new OpenBrokerage(money));
            int listing = world.FindListing(id);
            Do(new WatchMarket(new[] { (long)listing }));
            Listing book = world.Exchange.Listings[listing];
            double traded = 0;
            double start = world.Broker.Equity(world.PlayerBroker!).Cents;
            void Trade(long count)
            {
                long held = world.Broker.SharesOf(world.PlayerBroker!, listing);
                if (count > 0 && held < 0) Order(TradeSide.Cover, Math.Min(count, -held));
                if (count < 0 && held > 0) Order(TradeSide.Sell, Math.Min(-count, held));
                long left = count - (world.Broker.SharesOf(world.PlayerBroker!, listing) - held);
                if (left > 0 && count > 0) Order(TradeSide.Buy, left);
                if (left < 0 && count < 0) Order(TradeSide.Short, -left);
            }
            void Order(TradeSide which, long count)
            {
                traded += count * (double)book.Last / 100 * (book.Terms?.Size ?? 1);
                Do(new PlaceOrder(id, which, TradeType.Market, count, 0, false));
            }
            long clip = Math.Max(1, (long)(book.NormalVolume * way.Clip)) * side;
            if (way.Through)
            {
                for (int i = 0; i < way.Times; i++)
                {
                    Trade(i == 0 ? clip : i % 2 == 0 ? 2 * clip : -2 * clip);
                    world.PassMinutes(1);
                }
            }
            else if (way.OutAtOnce)
            {
                for (int i = 0; i < way.Times; i++)
                {
                    Trade(clip);
                    world.PassMinutes(1);
                }
            }
            else
            {
                Trade(clip * way.Times);
                world.PassMinutes(1);
                for (int i = 1; i < way.Times; i++)
                {
                    Trade(-clip);
                    world.PassMinutes(1);
                }
            }
            Trade(-world.Broker.SharesOf(world.PlayerBroker!, listing));
            for (int i = 0; i < 3; i++) world.PassMinutes(1);
            if (world.Broker.SharesOf(world.PlayerBroker!, listing) != 0) return double.NaN;
            return (world.Broker.Equity(world.PlayerBroker!).Cents - start) / Math.Max(1, traded);
        }

        private static GameWorld Start(EraPack pack, int seed)
        {
            var world = new GameWorld((ulong)seed, pack.Settings, new RunRules { Surprises = false });
            for (int hour = 0; hour < 3 * GameClock.TicksPerDay; hour++) world.Tick();
            return world;
        }

        private static Found Play(EraPack pack, string id, int time, double size, int seed)
        {
            GameWorld world = Start(pack, seed);
            (_, int day, int hour) = Times[time];
            while (world.Today.IsWeekend != (day == 6) || world.Hour != hour) world.Tick();
            Money money = Money.FromUnits(20_000_000_000_000);
            void Do(Command command)
            {
                CommandResult result = world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);
                if (!result.Accepted) throw new InvalidOperationException(id + " " + size + ": " + result.Message);
            }
            world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, money));
            Do(new OpenBrokerage(money));
            int listing = world.FindListing(id);
            Listing book = world.Exchange.Listings[listing];
            double start = book.Last;
            long count = Math.Max(1, (long)(book.NormalVolume * size));
            int each = book.Terms?.Size ?? 1;
            double dollars = count * start / 10_000 * each;
            var contract = world.Contracts.At(listing);
            double swing = contract != null ? (double)Sim.Contracts.ContractEngine.DailySwing(contract.Settings).ToDecimal() : 0;
            double equity = world.Broker.Equity(world.PlayerBroker!).Cents;
            Do(new PlaceOrder(id, TradeSide.Buy, TradeType.Market, count, 0, false));
            long held = world.Broker.SharesOf(world.PlayerBroker!, listing);
            double moved = book.Last / start - 1;
            double paid = 1 - world.Broker.Equity(world.PlayerBroker!).Cents / equity;
            world.Tick();
            double hourLater = book.Last / start - 1;

            // Straight back again.
            double before = book.Last;
            if (held > 0 && !book.IsHalted) Do(new PlaceOrder(id, TradeSide.Sell, TradeType.Market, held, 0, false));
            double back = book.Last / before - 1;
            world.Tick();
            double lost = (world.Broker.Equity(world.PlayerBroker!).Cents - equity) / 100 / Math.Max(1, dollars);
            for (int i = 0; i < 23; i++) world.Tick();
            if (book.IsHalted) held = 0;
            return new Found(id, world.NameOf(listing), time, size, dollars, swing, moved, hourLater, book.Last / start - 1, paid * equity / 100 / Math.Max(1, dollars), back, lost, held == count);
        }
    }
}
