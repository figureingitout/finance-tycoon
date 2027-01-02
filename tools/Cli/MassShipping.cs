using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Property;

namespace Tycoon.Cli
{
    /// <summary>
    /// Traders who look at every deal with every country every day and take the best one. They may not get rich without effort,
    /// and more money must not mean the same pace forever.
    /// </summary>
    internal static class MassShipping
    {
        private static readonly long[] Purses = { 100_000, 10_000_000, 1_000_000_000 };

        private sealed class Game
        {
            /// <summary>Yearly growth before tax for each purse, with other countries and at home alone.</summary>
            public readonly double[] Abroad = new double[Purses.Length], Home = new double[Purses.Length];
            public readonly List<double> UsualIn = new List<double>(), UsualOut = new List<double>(), Plain = new List<double>(), Best = new List<double>(), Saved = new List<double>();
            public int Trips, Imports, Planes;
            public long Missing;
            public readonly Dictionary<string, double> Kinds = new Dictionary<string, double>();
        }

        private sealed class Load
        {
            public int Good, Country = -1, Region;
            public bool IsExport;
            public long Amount;
            public GameDate Arrives;
        }

        public static int Run(EraPack pack, int seeds, int years)
        {
            var timer = Stopwatch.StartNew();
            var games = new Game[seeds];
            Parallel.For(0, seeds, i => games[i] = Play(pack, (ulong)i + 1, years));
            Console.WriteLine($"{seeds} games of {years} years in {timer.Elapsed.TotalSeconds:0.0} s. What each trip would bring after all costs, and how fast traders grow who take the best deal every day.");
            void Line(string name, Func<Game, List<double>> of)
            {
                double[] all = games.SelectMany(of).Order().ToArray();
                double At(double share) => all[(int)(share * (all.Length - 1))];
                Console.WriteLine($"{name,-46}5% {At(0.05),7:0.0%}   middle {At(0.5),7:0.0%}   95% {At(0.95),7:0.0%}   {all.Average(x => x > 0 ? 1 : 0),4:0%} pay");
            }
            Line("From a country that makes it, cheapest trip", game => game.UsualIn);
            Line("To a country that needs it, cheapest trip", game => game.UsualOut);
            Line("Any other good and country, either way", game => game.Plain);
            Line("The best of all on a day", game => game.Best);
            Line("Materials for a business, best country", game => game.Saved);
            var grows = new double[Purses.Length];
            for (int p = 0; p < Purses.Length; p++)
            {
                double Middle(Func<Game, double> of) => games.Select(of).Order().ElementAt(seeds / 2);
                grows[p] = Middle(game => game.Abroad[p]);
                Console.WriteLine($"With ${Purses[p],-14:#,0} a year: {grows[p]:0%} with other countries, from {games.Min(game => game.Abroad[p]):0%} to {games.Max(game => game.Abroad[p]):0%}. At home alone {Middle(game => game.Home[p]):0%}.");
            }
            Console.WriteLine($"{games.Sum(game => game.Trips)} trips, {games.Sum(game => game.Imports) / (double)Math.Max(1, games.Sum(game => game.Trips)):0%} of them to the United States, {games.Sum(game => game.Planes) / (double)Math.Max(1, games.Sum(game => game.Trips)):0%} by plane.");
            foreach (var kind in games.SelectMany(game => game.Kinds).GroupBy(pair => pair.Key).Select(group => (group.Key, Sum: group.Sum(pair => pair.Value), Count: group.Count())).OrderByDescending(item => item.Sum).Take(14)) Console.WriteLine($"    {kind.Key,-60}{kind.Sum,7:0%} in {kind.Count} games");
            var checks = new List<(string Name, bool Passed)>
            {
                ("Every unit is accounted for", games.All(game => game.Missing == 0)),
                ("A usual trip does not pay by itself", games.SelectMany(game => game.UsualIn).Average() < 0.0 && games.SelectMany(game => game.UsualOut).Average() < 0.0),
                ("There is a deal worth taking on most days", games.SelectMany(game => game.Best).Average(x => x > 0.01 ? 1 : 0) > 0.5),
                ("The hardest-working small trader grows at most 60% a year", grows[0] < 0.60),
                ("A billion grows far slower", grows[2] < 0.15 && grows[2] < grows[0]),
            };
            Console.WriteLine();
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(check => check.Passed) ? 0 : 1;
        }

        private static double Of(Fix value) => (double)value.Raw / Fix.Scale;

        private static Game Play(EraPack pack, ulong seed, int years)
        {
            var game = new Game();
            MapSettings map = pack.Settings.Map!;
            GoodsSettings settings = pack.Settings.Goods!.Settings;
            TradeSettings abroad = settings.Trade!;
            var macro = new MacroEngine(pack.Settings.Macro, Rng.ForStream(seed, "macro"), pack.Settings.Start);
            var foreign = new ForeignEngine(pack.Settings.Contracts!, macro, Rng.ForStream(seed, "foreign"));
            var goods = new GoodsEngine(pack.Settings.Goods, Rng.ForStream(seed, "goods"), macro, pack.Settings.Start);
            var trade = new TradeEngine(goods, abroad, macro, Rng.ForStream(seed, "goods abroad"));
            int[] moneyOf = abroad.Countries.Select(item => Enumerable.Range(0, foreign.Countries.Count).First(i => foreign.Countries[i].Settings.Id == map.Nations[item.Nation].Money)).ToArray();
            var clock = new GameClock(pack.Settings.Start);
            var news = new List<MacroNews>();
            var foreignNews = new List<ForeignNews>();
            var goodsNews = new List<GoodsNews>();
            int regions = settings.Regions.Count;

            // The purses take turns, so that they do not push each other's prices: each one has the market for itself for a whole number of years.
            int purses = Purses.Length * 2;
            var cash = new double[purses];
            var loads = new List<Load>[purses];
            for (int p = 0; p < purses; p++)
            {
                cash[p] = Purses[p % Purses.Length];
                loads[p] = new List<Load>();
            }
            int days = 0;
            GameDate last = clock.Today;
            double firstLevel = Of(macro.PriceLevel);
            Fix buys = Fix.One + StorageOffice.DealersFee, sells = Fix.One - StorageOffice.DealersFee;
            int span = years * 365 / purses;
            var worthThen = new double[purses];
            while (days < span * purses)
            {
                clock.Advance();
                macro.Step(clock, news);
                foreign.Hear(clock.Today, clock.Hour, news, foreignNews);
                news.Clear();
                foreignNews.Clear();
                if (clock.Today == last) continue;
                last = clock.Today;
                foreign.StepDay(last, good => Fix.Zero, foreignNews);
                if (!last.IsWeekend) foreign.Step(FixMath.Sqrt(Fix.One - MarketHours.MorningMotion * MarketHours.MorningMotion));
                goods.StepDay(last, goodsNews);
                goodsNews.Clear();
                for (int c = 0; c < moneyOf.Length; c++) trade.SetMoney(c, foreign.Level(moneyOf[c]) * foreign.Countries[moneyOf[c]].PriceLevel / macro.PriceLevel);
                trade.StepDay(last);
                trade.Troubled.Clear();
                int now = days / span;
                bool abroadToo = now < Purses.Length;
                bool ending = days % span == span - 1;
                days++;

                // Loads that have arrived are sold at the price of the day.
                foreach (Load load in loads[now].ToArray())
                {
                    if (last < load.Arrives && !ending) continue;
                    if (load.IsExport)
                    {
                        cash[now] += (double)(trade.SaleOf(load.Country, load.Good, load.Amount) * sells).Cents / 100;
                        trade.Sold(load.Country, load.Good, load.Amount);
                    }
                    else
                    {
                        long fits = Math.Min(load.Amount, goods.LeftToSell(load.Good, load.Region));
                        cash[now] += (double)(goods.SaleOf(load.Good, load.Region, load.Amount) * sells).Cents / 100;
                        goods.GiveBack(load.Good, load.Region, fits);
                        goods.Spoil(load.Good, load.Amount - fits);
                    }
                    loads[now].Remove(load);
                }
                if (ending) continue;
                double bestSeen = 0;
                bool looks = days % 30 == 0;
                double purse = Math.Min(cash[now], Purses[now % Purses.Length]);

                // Tries five sizes, because large deals push the price.
                (double Pace, double Gain, long Amount, int Good, int Country, int Region, int From, int Way, bool Export) best = default;
                if (cash[now] > 5_000 || looks)
                {
                    for (int g = 0; g < settings.Goods.Count; g++)
                    {
                        if (!trade.Moves(g)) continue;
                        Money price = settings.Goods[g].Price * macro.PriceLevel;
                        foreach (double part in now % Purses.Length == 2 ? new[] { 1.0, 0.3, 0.1, 0.03, 0.01 } : now % Purses.Length == 1 ? new[] { 1.0, 0.2 } : new[] { 1.0 })
                        {
                            long amount = (long)(Math.Max(50_000, purse * 0.9) * part / ((double)price.Cents / 100) * 1_000);
                            if (amount < 1) continue;
                            var saleHome = new double[regions];
                            var costHome = new double[regions];
                            for (int r = 0; r < regions; r++)
                            {
                                saleHome[r] = amount > goods.LeftToSell(g, r) ? 0 : (double)(goods.SaleOf(g, r, amount) * sells).Cents / 100;
                                costHome[r] = amount > Math.Min(goods.LeftToBuy(g, r), goods.Goods[g].Markets[r].Stock / 2) ? 1e18 : (double)(goods.CostOf(g, r, amount) * buys).Cents / 100;
                            }
                            if (abroadToo)
                            {
                                double saved = double.MinValue;
                                for (int c = 0; c < abroad.Countries.Count; c++)
                                {
                                    Money there = trade.CostOf(c, g, amount);
                                    double costThere = amount > trade.LeftToBuy(c, g) ? 1e18 : (double)(there * buys + trade.DutyOn(g, there)).Cents / 100, saleThere = amount > trade.LeftToSell(c, g) ? 0 : (double)(trade.SaleOf(c, g, amount) * sells).Cents / 100;
                                    double bestIn = double.MinValue, bestOut = double.MinValue;
                                    for (int w = 0; w < abroad.Ways.Count; w++)
                                    {
                                        if (!trade.Goes(c, w)) continue;
                                        for (int r = 0; r < regions; r++)
                                        {
                                            double trip = (double)trade.TripOf(c, r, w, g, amount).Cents / 100, time = trade.DaysOf(c, r, w, last) + 1;
                                            double gainIn = saleHome[r] / (costThere + trip) - 1, gainOut = saleThere / (costHome[r] + trip) - 1;
                                            bestIn = Math.Max(bestIn, gainIn);
                                            bestOut = Math.Max(bestOut, gainOut);
                                            if (part == 1.0 && looks) saved = Math.Max(saved, 1 - ((double)(there + trade.DutyOn(g, there)).Cents / 100 + trip) / ((double)goods.CostOf(g, r, amount).Cents / 100));
                                            foreach (bool export in new[] { false, true })
                                            {
                                                double gain = export ? gainOut : gainIn, cost = (export ? costHome[r] : costThere) + trip;
                                                double pace = gain * cost / time;
                                                bestSeen = Math.Max(bestSeen, gain);
                                                if (gain > 0.01 && cost <= cash[now] && pace > best.Pace) best = (pace, gain, amount, g, c, r, -1, w, export);
                                            }
                                        }
                                    }
                                    if (!looks || part < 1.0 || now % Purses.Length != 0) continue;
                                    int makes = abroad.Countries[c].Makes[g];
                                    (makes > 0 ? game.UsualIn : game.Plain).Add(bestIn);
                                    (makes < 0 ? game.UsualOut : game.Plain).Add(bestOut);
                                }
                                if (looks && part == 1.0 && now == 0) game.Saved.Add(saved);
                            }
                            else
                            {
                                foreach (Route route in goods.Routes)
                                {
                                    foreach (bool back in new[] { false, true })
                                    {
                                        int from = back ? route.Settings.To : route.Settings.From, to = back ? route.Settings.From : route.Settings.To;
                                        if (!goods.Fits(route, g, amount)) continue;
                                        double cost = costHome[from] + (double)goods.CostToSend(g, route, amount).Cents / 100, gain = saleHome[to] / cost - 1, pace = gain * cost / (goods.DaysOn(route, last) + 1);
                                        if (gain > 0.01 && cost <= cash[now] && pace > best.Pace) best = (pace, gain, amount, g, -1, to, from, route.Index, false);
                                    }
                                }
                            }
                        }
                    }
                }
                if (looks && now == 0) game.Best.Add(bestSeen);
                if (best.Pace <= 0 || cash[now] <= 5_000) continue;
                Load sent = new Load { Good = best.Good, Country = best.Country, Region = best.Region, IsExport = best.Export, Amount = best.Amount };
                if (best.Country < 0)
                {
                    Route route = goods.Routes[best.Way];
                    cash[now] -= (double)(goods.CostOf(best.Good, best.From, best.Amount) * buys + goods.CostToSend(best.Good, route, best.Amount)).Cents / 100;
                    goods.TakeToKeep(best.Good, best.From, best.Amount);
                    sent.Arrives = last.AddDays(goods.DaysOn(route, last));
                }
                else
                {
                    game.Trips++;
                    string kind = (now + 1) + " " + (best.Export ? "to   " : "from ") + map.Nations[abroad.Countries[best.Country].Nation].Money + ", " + settings.Goods[best.Good].Name + ", " + abroad.Ways[best.Way].Name;
                    game.Kinds[kind] = game.Kinds.GetValueOrDefault(kind) + best.Gain;
                    game.Imports += best.Export ? 0 : 1;
                    game.Planes += abroad.Ways[best.Way].PerTon > Money.Zero ? 1 : 0;
                    Money trip = trade.TripOf(best.Country, best.Region, best.Way, best.Good, best.Amount);
                    sent.Arrives = last.AddDays(trade.DaysOf(best.Country, best.Region, best.Way, last));
                    if (best.Export)
                    {
                        cash[now] -= (double)(goods.CostOf(best.Good, best.Region, best.Amount) * buys + trip).Cents / 100;
                        goods.TakeToKeep(best.Good, best.Region, best.Amount);
                        goods.TakeOut(best.Good, best.Amount);
                    }
                    else
                    {
                        Money there = trade.CostOf(best.Country, best.Good, best.Amount);
                        cash[now] -= (double)(there * buys + trade.DutyOn(best.Good, there) + trip).Cents / 100;
                        trade.Bought(best.Country, best.Good, best.Amount);
                        goods.BringIn(best.Good, best.Amount, true);
                    }
                }
                loads[now].Add(sent);
            }
            for (int p = 0; p < purses; p++)
            {
                double grew = Math.Pow(Math.Max(1, cash[p]) / Purses[p % Purses.Length], 365.0 / span) - 1;
                if (p < Purses.Length) game.Abroad[p] = grew;
                else game.Home[p - Purses.Length] = grew;
            }
            foreach (Good good in goods.Goods) game.Missing += Math.Abs(good.Missing);
            return game;
        }
    }
}
