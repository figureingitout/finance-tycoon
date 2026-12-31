using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Property;

namespace Tycoon.Cli
{
    /// <summary>Lets the property markets of all countries run for many years in many games, and compares what buildings there bring in dollars with those at home.</summary>
    internal static class MassAbroad
    {
        /// <summary>One building in one game: what it brought in dollars, how far it fell, and what the country's money did.</summary>
        private readonly record struct Run(int Nation, double Return, double Fall, double Money, double Empty, double Yield, bool Lost);

        public static int Check(EraPack pack, int seeds, int years)
        {
            MapSettings map = pack.Settings.Map!;
            var timer = Stopwatch.StartNew();
            var games = new List<Run>[seeds];
            Parallel.For(0, seeds, i => games[i] = Play(pack, (ulong)i + 1, years));
            ILookup<int, Run> runs = games.SelectMany(game => game).ToLookup(run => run.Nation);
            Console.WriteLine($"{seeds} games of {years} years in {timer.Elapsed.TotalSeconds:0.0} s. What buildings bring a year in dollars before tax on rent and loans, rent and price together, after inflation at home.");
            Console.WriteLine();
            Console.WriteLine($"{"",-22}{"5%",8}{"middle",8}{"95%",8}{"mean",8}{"lost",7}{"worst fall",12}{"money",8}{"empty",7}{"rent",7}");
            double home = 0;
            bool good = true;
            for (int nation = -1; nation < map.Nations.Count; nation++)
            {
                double Middle(Func<Run, double> of, double share = 0.5)
                {
                    double[] all = runs[nation].Select(of).Order().ToArray();
                    return all[(int)(share * (all.Length - 1))];
                }
                double middle = Middle(run => run.Return), mean = runs[nation].Average(run => run.Return), lost = runs[nation].Average(run => run.Lost ? 1 : 0), empty = Middle(run => run.Empty);
                if (nation < 0) home = middle;
                bool fits = nation < 0 || (middle > home - 0.035 && middle < home + 0.04 && empty < 0.25 && Middle(run => run.Return, 0.05) < home);
                good &= fits;
                string name = nation < 0 ? "United States" : map.States[map.Nations[nation].State].Name;
                Console.WriteLine($"{name,-22}{Middle(run => run.Return, 0.05),8:0.0%}{middle,8:0.0%}{Middle(run => run.Return, 0.95),8:0.0%}{mean,8:0.0%}{lost,7:0%}{Middle(run => run.Fall),12:0%}{Middle(run => run.Money),8:0.00}{empty,7:0%}{Middle(run => run.Yield),7:0.0%}{(fits ? "" : "  not believable")}");
            }
            Console.WriteLine();
            Console.WriteLine(good ? "Other countries are neither a gift nor a trap." : "PROBLEM: some of these numbers are not believable.");
            return good ? 0 : 1;
        }

        private static double Of(Fix value) => (double)value.Raw / Fix.Scale;

        private static List<Run> Play(EraPack pack, ulong seed, int years)
        {
            MapSettings map = pack.Settings.Map!;
            var macro = new MacroEngine(pack.Settings.Macro, Rng.ForStream(seed, "macro"), pack.Settings.Start);
            var foreign = new ForeignEngine(pack.Settings.Contracts!, macro, Rng.ForStream(seed, "foreign"));
            int[] moneyOf = map.Nations.Select(nation => Enumerable.Range(0, foreign.Countries.Count).First(i => foreign.Countries[i].Settings.Id == nation.Money)).ToArray();
            Outlook Now(int nation)
            {
                Country country = foreign.Countries[moneyOf[nation]];
                return new Outlook(foreign.Level(country.Index), country.PriceLevel, country.PublishedGap, country.PublicInflation, country.BaseRate, country.Settings.InflationTarget + country.Settings.NeutralRealRate, country.Settings.NeutralRealRate);
            }
            var market = new CityMarket(map, macro, Rng.ForStream(seed, "cities"), Rng.ForStream(seed, "cities abroad"), Now);
            var clock = new GameClock(pack.Settings.Start);
            var news = new List<MacroNews>();
            var foreignNews = new List<ForeignNews>();
            int uses = map.Uses.Count, spaces = map.Neighborhoods.Count * uses;
            double[] first = new double[spaces], income = new double[spaces], top = new double[spaces], fall = new double[spaces], empty = new double[spaces], yield = new double[spaces];
            double firstLevel = Of(macro.PriceLevel);
            int months = 0;
            GameDate last = clock.Today;
            while (clock.Today.Year < pack.Settings.Start.Year + years)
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
                if (last.Day != 1) continue;
                market.Follow();
                market.StepMonth(last);
                double level = Of(macro.PriceLevel) / firstLevel;
                for (int n = 0; n < map.Neighborhoods.Count; n++)
                {
                    double costs = Of(market.PropertyTaxIn(map.Neighborhoods[n].City)) + Of(map.Insurance);
                    for (int u = 0; u < uses; u++)
                    {
                        Space space = market.Of(n, u);
                        int at = n * uses + u;
                        double price = Of(space.Price) / level;
                        if (months == 0) first[at] = price;

                        // Owners put what is left at the end of each month into more of the same.
                        double brings = (Of(space.Rent) * (1 - Of(space.Empty)) - Of(market.UpkeepOf(n, u))) / Of(space.Price) - costs;
                        if (months > 0) income[at] += Math.Log(1 + brings / 12);
                        double worth = price * Math.Exp(income[at]);
                        top[at] = Math.Max(top[at], price);
                        fall[at] = Math.Max(fall[at], 1 - price / top[at]);
                        empty[at] += Of(space.Empty);
                        yield[at] += Of(space.RentYield);
                        if (last.Year == pack.Settings.Start.Year + years) income[at] = Math.Pow(worth / first[at], 1.0 / years) - 1;
                    }
                }
                months++;
            }
            var runs = new List<Run>();
            for (int at = 0; at < spaces; at++)
            {
                Economy economy = market.EconomyOf(map.Neighborhoods[at / uses].City);
                int nation = economy.Nation?.Index ?? -1;
                runs.Add(new Run(nation, income[at], fall[at], Of(economy.Rate), empty[at] / months, yield[at] / months, income[at] < 0));
            }
            return runs;
        }
    }
}
