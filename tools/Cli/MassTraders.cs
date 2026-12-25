using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Plays people who buy, keep, send and sell goods in different ways, to see that none of them has a money machine.</summary>
    internal static class MassTraders
    {
        private enum Way { Hoarder, Patient, RichPatient, Mover, Pusher }

        private readonly record struct Result(double Growth, bool Balanced, bool Counted, int Deals, double Stored);

        public static int Run(EraPack pack, int seeds, int years)
        {
            var timer = Stopwatch.StartNew();
            Way[] ways = Enum.GetValues<Way>();
            var results = new Result[ways.Length, seeds];
            Parallel.For(0, ways.Length * seeds, i => results[i / seeds, i % seeds] = Play(pack, (ulong)(i % seeds) + 1, years, ways[i / seeds]));
            Console.WriteLine($"{ways.Length} ways of trading goods, {seeds} games of {years} years each, in {timer.Elapsed.TotalSeconds:0.0} s. Yearly growth of net worth above inflation.");
            Console.WriteLine($"{"",-12}{"lowest",9}{"5%",9}{"middle",9}{"95%",9}{"highest",9}{"deals",9}{"in goods",10}");
            var middle = new Dictionary<Way, double>();
            foreach (Way way in ways)
            {
                Result[] all = Enumerable.Range(0, seeds).Select(i => results[(int)way, i]).ToArray();
                double[] growth = all.Select(item => item.Growth).Order().ToArray();
                double At(double share) => growth[(int)(share * (growth.Length - 1))];
                middle[way] = At(0.5);
                Console.WriteLine($"{way,-12}{growth[0],9:0.0%}{At(0.05),9:0.0%}{At(0.5),9:0.0%}{At(0.95),9:0.0%}{growth[^1],9:0.0%}{all.Average(item => item.Deals),9:0}{all.Average(item => item.Stored),10:0%}");
            }
            Result[] every = results.Cast<Result>().ToArray();
            Console.WriteLine();
            var checks = new List<(string Name, bool Passed)>
            {
                ("Money is conserved in every game", every.All(item => item.Balanced)),
                ("Every unit is accounted for, with what people keep", every.All(item => item.Counted)),
                ("Waiting for low prices pays more than buying anything at any time", middle[Way.Patient] > middle[Way.Hoarder]),
                ("Waiting for low prices earns from 0% to 15% a year", middle[Way.Patient] > 0 && middle[Way.Patient] < 0.15),
                ("Sending goods where they are dear earns less than 15% a year", middle[Way.Mover] < 0.15),
                ("No single game lets sending goods earn more than 25% a year", Enumerable.Range(0, seeds).All(i => results[(int)Way.Mover, i].Growth < 0.25)),
                ("Pushing a price up with a fortune loses money", middle[Way.Pusher] < 0),
            };
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(check => check.Passed) ? 0 : 1;
        }

        private static Result Play(EraPack pack, ulong seed, int years, Way way)
        {
            bool rich = way is Way.RichPatient or Way.Pusher;
            var world = new GameWorld(seed, pack.Settings.WithoutMarket(), new RunRules { StartingCash = Money.FromUnits(rich ? 300_000_000 : 1_000_000), Surprises = false });
            var choices = new Random((int)seed);
            GoodsEngine goods = world.Goods;
            StorageOffice storage = world.Storage;
            GoodsSettings all = goods.Settings;
            ActorId me = world.Player;
            double before = Real(world), stored = 0;
            int last = world.Today.Year + years, deals = 0, days = 0, pushed = -1, step = 0;
            long number = 0;
            void Do(Command command) => deals += world.Submit(me, ++number, command).Accepted ? 1 : 0;
            long For(int good, int region, Money budget) => budget <= Money.Zero ? 0 : Math.Min(storage.MostToBuy(world.Player, good, region), WideMath.MulDiv(budget.Cents, 900, Math.Max(1, goods.PriceOf(good, region).Cents)));
            void SellAt(int good, int region, long amount)
            {
                amount = Math.Min(amount, goods.LeftToSell(good, region));
                if (amount > 0) Do(new SellGoods(all.Goods[good].Id, all.Regions[region].Id, amount));
            }

            while (world.Today.Year < last)
            {
                world.Tick();
                if (world.Hour != 9) continue;
                world.TakeEvents();
                days++;
                Money cash = world.GetAccount(world.PlayerCash).Balance, worth = world.NetWorthOf(world.PlayerPerson);
                stored += Math.Min(1, (double)world.GoodsWorth(world.PlayerPerson).Cents / Math.Max(1, worth.Cents));
                Money spare = cash - Money.FromUnits(60_000) * world.Macro.PriceLevel;
                List<(int Region, int Good, long Amount)> mine = storage.Rooms.Where(room => room.Owner == me).SelectMany(room => room.Goods.Select(item => (room.Region, item.Good, item.Amount))).ToList();
                if (way == Way.Pusher)
                {
                    // Buys one good for twelve days, then sells it for as long as it takes.
                    if (pushed < 0) pushed = choices.Next(40);
                    if (all.Goods[pushed].Moves != GoodMoves.Loads) { pushed = -1; continue; }
                    if (step < 12)
                    {
                        long amount = Math.Min(For(pushed, 1, spare), goods.Goods[pushed].Markets[1].Used);
                        if (amount > 0) Do(new BuyGoods(all.Goods[pushed].Id, all.Regions[1].Id, amount));
                        step++;
                    }
                    else if (mine.Count == 0) { pushed = -1; step = 0; }
                    else foreach (var item in mine) SellAt(item.Good, item.Region, Math.Min(item.Amount, goods.Goods[item.Good].Markets[1].Used * 3 / 2));
                    continue;
                }
                if (world.Today.Weekday != 2) continue;
                foreach (var item in mine)
                {
                    if (way == Way.Mover || (way is Way.Patient or Way.RichPatient && goods.PriceIndex(item.Good, item.Region) / world.Macro.PriceLevel > Fix.Ratio(104, 100))) SellAt(item.Good, item.Region, item.Amount);
                }
                if (spare < worth * Fix.Ratio(1, 10)) continue;
                Money budget = Money.Min(spare, worth * Fix.Ratio(1, 4));
                if (way == Way.Hoarder)
                {
                    int good = choices.Next(40), region = choices.Next(4);
                    long amount = For(good, region, budget);
                    if (amount > 0) Do(new BuyGoods(all.Goods[good].Id, all.Regions[region].Id, amount));
                    continue;
                }
                if (way != Way.Mover)
                {
                    // The good that is furthest below normal once a year's rent and spoiling are counted.
                    var best = (from good in Enumerable.Range(0, 40)
                                where all.Goods[good].Moves == GoodMoves.Loads
                                from region in Enumerable.Range(0, 4)
                                let level = (double)(goods.PriceIndex(good, region) / world.Macro.PriceLevel).ToDecimal()
                                let rent = (double)(all.Goods[good].Weight * Fix.FromInt(365)).ToDecimal() * goods.StoragePrice(region).Cents / goods.PriceOf(good, region).Cents
                                orderby level * (1 + rent * 0.7 + (double)all.Goods[good].Spoils.ToDecimal() * 0.7)
                                select (Good: good, Region: region, Cost: level * (1 + rent * 0.7 + (double)all.Goods[good].Spoils.ToDecimal() * 0.7))).First();
                    long amount = For(best.Good, best.Region, budget);
                    if (best.Cost < 0.86 && amount > 0) Do(new BuyGoods(all.Goods[best.Good].Id, all.Regions[best.Region].Id, amount));
                    continue;
                }

                // Buys where a good is cheap and sends it where it is dear, when that pays for the trip and both fees.
                double most = 0.03;
                (int Good, int From, Route? Route, int To, long Amount) trip = default;
                foreach (int good in Enumerable.Range(0, 40).Where(good => all.Goods[good].Moves == GoodMoves.Loads))
                {
                    foreach (Route route in goods.Routes)
                    {
                        foreach ((int from, int to) in new[] { (route.Settings.From, route.Settings.To), (route.Settings.To, route.Settings.From) })
                        {
                            long amount = For(good, from, budget);
                            if (amount <= 0 || !goods.Fits(route, good, amount)) continue;
                            double paid = storage.CostOf(good, from, amount).Cents + goods.CostToSend(good, route, amount).Cents;
                            double gain = storage.SaleOf(good, to, amount).Cents / paid - 1;
                            if (gain > most) (most, trip) = (gain, (good, from, route, to, amount));
                        }
                    }
                }
                if (trip.Route == null) continue;
                Do(new BuyGoods(all.Goods[trip.Good].Id, all.Regions[trip.From].Id, trip.Amount));
                Do(new SendGoods(all.Goods[trip.Good].Id, all.Regions[trip.From].Id, all.Regions[trip.To].Id, all.Freight.Ways[trip.Route.Settings.Way].Id, trip.Amount));
            }
            bool counted = goods.Goods.All(good => good.Missing == 0 && good.Kept == storage.Rooms.SelectMany(room => room.Goods).Where(item => item.Good == good.Index).Sum(item => item.Amount)
                + goods.Sent.Where(load => load.Firm == 0 && load.Good == good.Index).Sum(load => load.Amount));
            return new Result(Math.Pow(Math.Max(Real(world), 1) / before, 1.0 / years) - 1, world.LedgerSum() == Money.Zero, counted, deals, stored / days);
        }

        private static double Real(GameWorld world) => world.NetWorthOf(world.PlayerPerson).Cents / 100.0 / (double)world.Macro.PriceLevel.ToDecimal();
    }
}
