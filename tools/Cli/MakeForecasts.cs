using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Plays many games and finds out what public facts say about prices and interest rates to come. Futures are priced
    /// with the result. Without it a player could read tomorrow's price from today's stores and trade on it for free.
    /// Run it again after any change to goods, freight or the economy.
    /// </summary>
    internal static class MakeForecasts
    {
        private const int Every = 3, FirstGoodDay = 40;
        private const int Hours = GameClock.TicksPerDay;

        private sealed class Game
        {
            public readonly List<double[]> Rates = new();
            public readonly List<double> BaseRates = new(), LongRates = new();
            public readonly List<int> Decisions = new();
            public readonly Dictionary<int, (List<double[]> Facts, List<double> Prices)> Goods = new();

            /// <summary>By place among the contracts: the two facts and the level for every hour of trading, and the levels at the close.</summary>
            public readonly SortedDictionary<int, (List<(float Value, float Lately)> Facts, List<double> Levels, List<double> Closes)> Shares = new();
        }

        private sealed class Sums
        {
            private readonly int _size;
            private readonly double[,] _a;
            private readonly double[] _b;
            private double _squares;
            private long _count;

            public Sums(int size)
            {
                _size = size;
                _a = new double[size, size];
                _b = new double[size];
            }

            public void Add(double[] x, double y)
            {
                for (int i = 0; i < _size; i++)
                {
                    _b[i] += x[i] * y;
                    for (int j = 0; j < _size; j++) _a[i, j] += x[i] * x[j];
                }
                _squares += y * y;
                _count++;
            }

            /// <summary>Least squares, with a trace of damping for facts that never change.</summary>
            public double[] Solve()
            {
                var a = new double[_size, _size + 1];
                for (int i = 0; i < _size; i++)
                {
                    for (int j = 0; j < _size; j++) a[i, j] = _a[i, j];
                    a[i, i] += _a[i, i] * 1e-9 + 1e-9;
                    a[i, _size] = _b[i];
                }
                for (int i = 0; i < _size; i++)
                {
                    int pivot = Enumerable.Range(i, _size - i).OrderByDescending(r => Math.Abs(a[r, i])).First();
                    for (int j = 0; j <= _size; j++) (a[i, j], a[pivot, j]) = (a[pivot, j], a[i, j]);
                    for (int r = 0; r < _size; r++)
                    {
                        if (r == i) continue;
                        double times = a[r, i] / a[i, i];
                        for (int j = i; j <= _size; j++) a[r, j] -= times * a[i, j];
                    }
                }
                return Enumerable.Range(0, _size).Select(i => a[i, _size] / a[i, i]).ToArray();
            }

            /// <summary>The average squared miss of some weights, and of guessing no change at all.</summary>
            public (double Miss, double Guess) Test(double[] w)
            {
                double miss = _squares;
                for (int i = 0; i < _size; i++)
                {
                    miss -= 2 * w[i] * _b[i];
                    for (int j = 0; j < _size; j++) miss += w[i] * _a[i, j] * w[j];
                }
                return (miss / _count, _squares / _count);
            }
        }

        public static int Run(EraPack pack, string file, int seeds, int years)
        {
            var games = new Game[seeds];
            string folder = file + ".games";
            if (Directory.Exists(folder))
            {
                for (int i = 0; i < seeds; i++) games[i] = Read(Path.Combine(folder, i + ".game"));
            }
            else Parallel.For(0, seeds, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i => games[i] = Play(pack, (ulong)(10_001 + i), years));
            ContractsSettings settings = pack.Settings.Contracts!;
            var text = new StringBuilder("{\n  \"goods\": {\n");
            var parts = new List<string>();
            foreach (ContractSettings item in settings.Contracts.Where(c => c.Kind == ContractKind.Good))
            {
                string id = pack.Settings.Goods!.Settings.Goods[item.Of].Id;
                var lines = new List<string>();
                foreach (int days in ForecastTables.GoodDays)
                {
                    double[] w = Fit(id + " " + days, games, ForecastTables.GoodFacts, (game, add) =>
                    {
                        (List<double[]> facts, List<double> prices) = game.Goods[item.Of];
                        for (int d = FirstGoodDay; d + days < prices.Count; d += Every) add(facts[d], prices[d + days] - prices[d]);
                    }, out double miss);

                    // The average of a price is a little above the price of the average.
                    w[0] += miss / 2;
                    lines.Add(Line("days_" + days, w));
                }
                parts.Add("    \"" + id + "\": {\n  " + string.Join(",\n  ", lines) + "\n    }");
            }
            text.Append(string.Join(",\n", parts)).Append("\n  },\n  \"shares\": {\n");
            parts.Clear();
            foreach (int c in games[0].Shares.Keys)
            {
                // How much the index rises on a normal day is what holders earn. Only the rest is a passing gap.
                double rise = games.Average(game => (game.Shares[c].Closes[^1] - game.Shares[c].Closes[0]) / (game.Shares[c].Closes.Count - 1));
                var lines = new List<string>();
                for (int hour = 0; hour < Hours; hour++)
                {
                    int now = hour;
                    double[] w = Fit(settings.Contracts[c].Id + " " + hour, games, ForecastTables.ShareFacts, (game, add) =>
                    {
                        (List<(float Value, float Lately)> facts, List<double> levels, List<double> closes) = game.Shares[c];
                        var x = new double[ForecastTables.ShareFacts];
                        x[0] = 1;
                        for (int d = 0; d + 1 < closes.Count; d++)
                        {
                            double change = closes[d + 1] - levels[d * Hours + now] - rise;
                            (x[1], x[2]) = facts[d * Hours + now];
                            if (Math.Abs(change) < 0.1) add(x, change);
                        }
                    }, out _);
                    lines.Add(Line("hour_" + hour, w));
                }
                parts.Add("    \"" + settings.Contracts[c].Id + "\": {\n  " + string.Join(",\n  ", lines) + "\n    }");
            }
            text.Append(string.Join(",\n", parts)).Append("\n  },\n  \"base_rate\": {\n");
            parts.Clear();
            for (int n = 1; n <= ForecastTables.MostMeetings; n++)
            {
                int ahead = n;
                parts.Add(Line("decisions_" + n, Fit("base rate " + n, games, ForecastTables.RateFacts, (game, add) =>
                {
                    int next = 0;
                    for (int d = 0; d < game.BaseRates.Count; d++)
                    {
                        while (next < game.Decisions.Count && game.Decisions[next] <= d) next++;
                        if (next + ahead - 1 >= game.Decisions.Count) break;
                        if (d % Every == 0) add(game.Rates[d], game.BaseRates[game.Decisions[next + ahead - 1]]);
                    }
                }, out _)));
            }
            text.Append(string.Join(",\n", parts)).Append("\n  },\n  \"long_rate\": {\n");
            parts.Clear();
            foreach (int days in ForecastTables.LongRateDays)
            {
                parts.Add(Line("days_" + days, Fit("long rate " + days, games, ForecastTables.RateFacts, (game, add) =>
                {
                    for (int d = 0; d + days < game.LongRates.Count; d += Every) add(game.Rates[d], game.LongRates[d + days] - game.LongRates[d]);
                }, out _)));
            }
            text.Append(string.Join(",\n", parts)).Append("\n  }\n}\n");
            File.WriteAllText(file, text.ToString());
            return 0;
        }

        /// <summary>
        /// Plays some of the games and writes down what is read from them, so that several computers can share the work.
        /// With all files in the folder FILE.games, <see cref="Run"/> reads them and does not play.
        /// </summary>
        public static int PlayPart(EraPack pack, string folder, int seeds, int years, int part, int parts)
        {
            if (part > parts) throw new ArgumentException("There is no part " + part + " of " + parts + ".");
            Directory.CreateDirectory(folder);
            int[] mine = Enumerable.Range(0, seeds).Where(i => i % parts == part - 1).ToArray();
            Parallel.ForEach(mine, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i =>
            {
                Write(Play(pack, (ulong)(10_001 + i), years), Path.Combine(folder, i + ".game"));
                Console.WriteLine("Game " + i + " is done.");
            });
            return 0;
        }

        private static void Write(Game game, string file)
        {
            using var to = new BinaryWriter(new GZipStream(File.Create(file), CompressionLevel.Fastest));
            void Row(IReadOnlyCollection<double> row)
            {
                to.Write(row.Count);
                foreach (double x in row) to.Write(x);
            }
            void Rows(List<double[]> rows)
            {
                to.Write(rows.Count);
                foreach (double[] row in rows) Row(row);
            }
            Rows(game.Rates);
            Row(game.BaseRates);
            Row(game.LongRates);
            to.Write(game.Decisions.Count);
            foreach (int day in game.Decisions) to.Write(day);
            to.Write(game.Goods.Count);
            foreach ((int good, (List<double[]> facts, List<double> prices)) in game.Goods)
            {
                to.Write(good);
                Rows(facts);
                Row(prices);
            }
            to.Write(game.Shares.Count);
            foreach ((int contract, (List<(float Value, float Lately)> facts, List<double> levels, List<double> closes)) in game.Shares)
            {
                to.Write(contract);
                to.Write(facts.Count);
                foreach ((float value, float lately) in facts)
                {
                    to.Write(value);
                    to.Write(lately);
                }
                Row(levels);
                Row(closes);
            }
        }

        private static Game Read(string file)
        {
            using var from = new BinaryReader(new GZipStream(File.OpenRead(file), CompressionMode.Decompress));
            List<double> Row()
            {
                var row = new List<double>(from.ReadInt32());
                for (int i = row.Capacity; i > 0; i--) row.Add(from.ReadDouble());
                return row;
            }
            List<double[]> Rows()
            {
                var rows = new List<double[]>();
                for (int i = from.ReadInt32(); i > 0; i--) rows.Add(Row().ToArray());
                return rows;
            }
            var game = new Game();
            game.Rates.AddRange(Rows());
            game.BaseRates.AddRange(Row());
            game.LongRates.AddRange(Row());
            for (int i = from.ReadInt32(); i > 0; i--) game.Decisions.Add(from.ReadInt32());
            for (int i = from.ReadInt32(); i > 0; i--) game.Goods[from.ReadInt32()] = (Rows(), Row());
            for (int i = from.ReadInt32(); i > 0; i--)
            {
                int contract = from.ReadInt32();
                var facts = new List<(float, float)>();
                for (int n = from.ReadInt32(); n > 0; n--) facts.Add((from.ReadSingle(), from.ReadSingle()));
                game.Shares[contract] = (facts, Row(), Row());
            }
            return game;
        }

        private static string Line(string name, double[] w) => "    \"" + name + "\": [" + string.Join(", ", w.Select(x => Math.Round(x, 6).ToString("0.######", CultureInfo.InvariantCulture))) + "]";

        /// <summary>The weights come from all games. How well they work is measured with weights from two thirds of the games on the last third.</summary>
        private static double[] Fit(string name, Game[] games, int size, Action<Game, Action<double[], double>> read, out double miss)
        {
            Sums all = new(size), first = new(size), last = new(size);
            for (int i = 0; i < games.Length; i++)
            {
                Sums part = i % 3 == 2 ? last : first;
                read(games[i], (x, y) =>
                {
                    all.Add(x, y);
                    part.Add(x, y);
                });
            }
            (double wrong, double guess) = last.Test(first.Solve());
            double[] weights = all.Solve();
            miss = all.Test(weights).Miss;
            Console.WriteLine($"{name,-22} misses by {Math.Sqrt(wrong):0.0000}, and guessing no change by {Math.Sqrt(guess):0.0000}");
            return weights;
        }

        private static Game Play(EraPack pack, ulong seed, int years)
        {
            var world = new GameWorld(seed, pack.Settings, new RunRules { Surprises = false });
            var game = new Game();
            int[] goods = pack.Settings.Contracts!.Contracts.Where(c => c.Kind == ContractKind.Good).Select(c => c.Of).ToArray();
            foreach (int good in goods) game.Goods[good] = (new List<double[]>(), new List<double>());
            List<ContractSettings> contracts = pack.Settings.Contracts.Contracts;
            for (int c = 0; c < contracts.Count; c++)
            {
                if (pack.Settings.Contracts.Forecasts.Shares[c].Count > 0) game.Shares[c] = (new List<(float, float)>(), new List<double>(), new List<double>());
            }
            int firstWorkday = int.MaxValue; // Whole days only, so that every hour has as many entries.
            for (int day = 0; day < years * 365; day++)
            {
                for (int hour = 0; hour < 24; hour++)
                {
                    world.Tick();
                    if (world.Today.IsWeekend || (world.Hour > 0 && day < firstWorkday)) continue;
                    if (world.Hour == 0) firstWorkday = Math.Min(firstWorkday, day);
                    foreach (int c in game.Shares.Keys)
                    {
                        (Fix value, Fix lately) = world.Contracts.ShareFacts!(contracts[c].FundId);
                        double level = Math.Log(world.Contracts.Spot(contracts[c]));
                        game.Shares[c].Facts.Add(((float)value.ToDecimal(), (float)lately.ToDecimal()));
                        game.Shares[c].Levels.Add(level);
                        if (world.Hour == GameClock.MarketCloseHour) game.Shares[c].Closes.Add(level);
                    }
                }
                foreach (GameEvent item in world.TakeEvents())
                {
                    // Facts are written down before the next day's news, so a decision counts from the day it was made.
                    if (item.Kind == GameEventKind.MacroNews && item.News.Kind == Sim.Macro.MacroNewsKind.RateDecision) game.Decisions.Add(day);
                }
                game.Rates.Add(day % Every == 0 ? Numbers(world.Contracts.RateFacts()) : Array.Empty<double>());
                game.BaseRates.Add((double)world.Macro.BaseRate.ToDecimal());
                game.LongRates.Add((double)world.Macro.Yield10Year.ToDecimal());
                foreach (int good in goods)
                {
                    double[] facts = Numbers(world.Contracts.FactsOf(good));
                    // Only the days that are read later are kept, or hundreds of games would not fit in memory.
                    game.Goods[good].Facts.Add(day >= FirstGoodDay && (day - FirstGoodDay) % Every == 0 ? facts : Array.Empty<double>());
                    game.Goods[good].Prices.Add(facts[1]);
                }
            }
            return game;
        }

        private static double[] Numbers(Fix[] facts) => facts.Select(x => (double)x.ToDecimal()).ToArray();
    }
}
