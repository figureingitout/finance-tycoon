using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Core;

namespace Tycoon.Cli
{
    /// <summary>What coins are worth in many games: how far they swing, what a buyer earns, and what becomes of small ones.</summary>
    internal static class MassCoins
    {
        private sealed class Tally
        {
            public readonly List<double> Days = new(), Years = new(), Falls = new();
        }

        public static int Run(EraPack pack, int seeds, int years)
        {
            CoinsSettings settings = pack.Settings.Coins ?? throw new InvalidOperationException("This era has no coins.");
            var mains = settings.Coins.Select(_ => new Tally()).ToArray();
            var small = new List<(double Best, double End, int Days, bool Dead)>();
            var crashes = new int[seeds];
            int grown = 0;
            var gate = new object();
            Parallel.For(0, seeds, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, seed =>
            {
                var engine = new CoinEngine(settings, Rng.ForStream((ulong)seed + 1, "coins"));
                var other = new Random(seed);
                GameDate today = pack.Settings.Start;
                engine.Begin(today);
                var news = new List<CoinNews>();
                var log = new List<double>();
                double[] Total() => engine.Coins.Select(coin => engine.PriceOf(coin) * Math.Pow(10, -coin.UnitPower - 4.0)).ToArray();
                var history = new List<double[]>();
                var born = new Dictionary<int, (double Price, double Best, int Day)>();
                double shares = 1e9;
                for (int day = 0; day < years * 365; day++, today = today.AddDays(1))
                {
                    news.Clear();
                    engine.StepDay(today, news);
                    for (int hour = 0; hour < 24; hour++)
                    {
                        if (!today.IsWeekend && hour is > 8 and < 17) shares *= Math.Exp((other.NextDouble() + other.NextDouble() + other.NextDouble() - 1.5) * 2 * 0.19 / Math.Sqrt(252 * 8) + 0.055 / 252 / 8);
                        engine.Step(today, hour, 60, day * 24 + hour, (long)shares, news);
                    }
                    foreach (Coin coin in engine.Coins)
                    {
                        int by = engine.WantsUnits(coin);
                        if (by != 0) engine.ChangeUnits(coin, by);
                    }
                    double[] now = Total();
                    history.Add(now);
                    foreach (Coin coin in engine.Coins.Skip(settings.Coins.Count))
                    {
                        double price = now[coin.Index];
                        born[coin.Index] = born.TryGetValue(coin.Index, out var was) ? (was.Price, Math.Max(was.Best, price), was.Day) : (price, price, day);
                    }
                    lock (gate)
                    {
                        crashes[seed] += news.Count(item => item.Kind == CoinNewsKind.Crash);
                        grown += news.Count(item => item.Kind == CoinNewsKind.GrownUp);
                    }
                }
                lock (gate)
                {
                    for (int c = 0; c < mains.Length; c++)
                    {
                        double top = 0;
                        for (int day = 0; day < history.Count; day++)
                        {
                            top = Math.Max(top, history[day][c]);
                            if (day > 0) mains[c].Days.Add(Math.Log(history[day][c] / history[day - 1][c]));
                            if (day >= 365 && day % 365 == 0) mains[c].Years.Add(history[day][c] / history[day - 365][c] - 1);
                        }
                        mains[c].Falls.Add(1 - history[^1][c] / top);
                    }
                    foreach ((int index, (double price, double best, int day)) in born)
                        small.Add((best / price, history[^1][index] / price, history.Count - day, engine.Coins[index].State == CoinState.Dead));
                }
            });
            for (int c = 0; c < mains.Length; c++)
            {
                Tally tally = mains[c];
                double daily = Math.Sqrt(tally.Days.Average(move => move * move));
                tally.Years.Sort();
                tally.Days.Sort();
                Console.WriteLine($"{settings.Coins[c].Name,-14} usual day {Middle(tally.Days.Select(Math.Abs)):0.0%}  year {daily * Math.Sqrt(365):0%}  worst day {tally.Days[0]:0%}  average year {tally.Years.Average():0%}  middle year {tally.Years[tally.Years.Count / 2]:0%}  best {tally.Years[^1]:0%}  years above double {tally.Years.Count(year => year > 1) / (double)tally.Years.Count:0%}  below half {tally.Years.Count(year => year < -0.5) / (double)tally.Years.Count:0%}");
            }
            Console.WriteLine($"Crashes a year {crashes.Sum() / (double)(seeds * years):0.00}");
            Console.WriteLine($"Small coins: {small.Count / (double)(seeds * years):0.0} made a year, {small.Count(item => item.Dead) / (double)small.Count:0%} dead, {small.Count(item => item.Best >= 3) / (double)small.Count:0%} tripled at some time, {small.Count(item => item.Best >= 10) / (double)small.Count:0%} went up ten times, {small.Count(item => item.Best >= 100) / (double)small.Count:0.0%} a hundred times, {grown} grew into main coins, {Middle(small.Where(item => item.Dead).Select(item => (double)item.Days)):0} days from birth to the end of the game for the usual dead one");
            return 0;
        }

        private static double Middle(IEnumerable<double> values)
        {
            double[] sorted = values.OrderBy(value => value).ToArray();
            return sorted[sorted.Length / 2];
        }
    }
}
