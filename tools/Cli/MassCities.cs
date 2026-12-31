using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Property;

namespace Tycoon.Cli
{
    /// <summary>Lets the property market run for many years in many games and checks that rents, prices and empty space stay believable.</summary>
    internal static class MassCities
    {
        private sealed class Track
        {
            public readonly List<double> Price = new(), Rent = new(), Empty = new(), Yield = new(), Moves = new(), Built = new(), Fall = new(), Spread = new(), Return = new();
        }

        public static int Run(EraPack pack, int seeds, int years)
        {
            MapSettings map = pack.Settings.Map!;
            var timer = Stopwatch.StartNew();
            var games = new Track[seeds][];
            Parallel.For(0, seeds, i => games[i] = Play(pack, (ulong)i + 1, years));
            Console.WriteLine($"{seeds} games of {years} years in {timer.Elapsed.TotalSeconds:0.0} s. Prices and rents without inflation, against the first day.");
            bool good = true;
            for (int u = 0; u < map.Uses.Count; u++)
            {
                Console.WriteLine();
                Console.WriteLine($"{map.Uses[u].Name,-24}{"lowest",9}{"5%",9}{"middle",9}{"95%",9}{"highest",9}");
                double[] Line(string name, Func<Track, List<double>> of, string format)
                {
                    double[] all = games.SelectMany(game => of(game[u])).Order().ToArray();
                    double At(double share) => all[(int)(share * (all.Length - 1))];
                    var line = new[] { all[0], At(0.05), At(0.5), At(0.95), all[^1] };
                    Console.WriteLine($"{name,-24}{string.Concat(line.Select(x => x.ToString(format).PadLeft(9)))}");
                    return line;
                }
                double[] price = Line("Price", t => t.Price, "0.00"), rent = Line("Rent", t => t.Rent, "0.00"), empty = Line("Empty", t => t.Empty, "0.0%");
                double[] yield = Line("Rent as part of price", t => t.Yield, "0.0%"), moves = Line("Price move in a year", t => t.Moves, "0.0%");
                Line("Space", t => t.Built, "0.00");
                double[] fall = Line("Worst fall of a city", t => t.Fall, "0%"), spread = Line("Cities apart", t => t.Spread, "0%"), returns = Line("Total return a year", t => t.Return, "0.0%");
                good &= price[0] > 0.15 && price[4] < 8 && price[2] > 0.7 && price[2] < 2 && rent[1] > 0.55 && rent[3] < 2.2 && empty[2] < 0.2 && yield[1] > 0.03 && yield[3] < 0.35 && fall[2] > 0.12 && spread[2] > 0.08
                    && moves[1] > -0.2 && moves[3] < 0.25 && returns[2] > 0.03 && returns[2] < 0.10;
            }
            Console.WriteLine();
            Console.WriteLine(good ? "The property market is stable." : "PROBLEM: some of these numbers are not believable.");
            return good ? 0 : 1;
        }

        private static Track[] Play(EraPack pack, ulong seed, int years)
        {
            MapSettings map = pack.Settings.Map!;
            var macro = new MacroEngine(pack.Settings.Macro, Rng.ForStream(seed, "macro"), pack.Settings.Start);
            var market = new CityMarket(map, macro, Rng.ForStream(seed, "cities"), Rng.ForStream(seed, "cities abroad"), nation => Outlook.Still);
            var clock = new GameClock(pack.Settings.Start);
            var news = new List<MacroNews>();
            Track[] tracks = map.Uses.Select(_ => new Track()).ToArray();
            int places = map.Neighborhoods.Count;
            static double Of(Fix value) => (double)value.Raw / Fix.Scale;
            var lastYear = new double[places * map.Uses.Count];
            var top = new double[map.Cities.Count, map.Uses.Count];
            var fall = new double[map.Cities.Count, map.Uses.Count];
            double firstLevel = Of(macro.PriceLevel);
            GameDate last = clock.Today;
            while (clock.Today.Year < pack.Settings.Start.Year + years)
            {
                clock.Advance();
                macro.Step(clock, news);
                news.Clear();
                if (clock.Today == last) continue;
                last = clock.Today;
                if (last.Day != 1) continue;
                market.StepMonth(last);
                double level = Of(macro.PriceLevel) / firstLevel;
                for (int u = 0; u < map.Uses.Count; u++)
                {
                    var cities = new List<double>();
                    for (int c = 0; c < map.Cities.Count; c++)
                    {
                        double index = Of(market.Index(c, u, false)) / level;
                        cities.Add(index);
                        top[c, u] = Math.Max(top[c, u], index);
                        fall[c, u] = Math.Max(fall[c, u], 1 - index / top[c, u]);
                    }
                    if (last.Month != 1) continue;
                    double mean = cities.Average();
                    tracks[u].Spread.Add(Math.Sqrt(cities.Average(x => (x - mean) * (x - mean))) / mean);
                    for (int c = 0; c < map.Cities.Count; c++) tracks[u].Rent.Add(Of(market.Index(c, u, true)) / level);
                    tracks[u].Price.AddRange(cities);
                    for (int n = 0; n < places; n++)
                    {
                        Space space = market.Of(n, u);
                        double price = Of(space.Price) / level;
                        tracks[u].Empty.Add(Of(space.Empty));
                        tracks[u].Yield.Add(Of(space.RentYield));
                        tracks[u].Built.Add(Of(space.Built));
                        int at = n * map.Uses.Count + u;
                        if (lastYear[at] > 0)
                        {
                            double move = price / lastYear[at] - 1;
                            tracks[u].Moves.Add(move);
                            double income = Of(space.Rent) * (1 - Of(space.Empty)) - Of(market.UpkeepOf(n, u));
                            tracks[u].Return.Add(move + income / Of(space.Price) - Of(market.PropertyTaxIn(map.Neighborhoods[n].City)) - Of(map.Insurance));
                        }
                        lastYear[at] = price;
                    }
                }
            }
            for (int u = 0; u < map.Uses.Count; u++)
                for (int c = 0; c < map.Cities.Count; c++) tracks[u].Fall.Add(fall[c, u]);
            return tracks;
        }
    }
}
