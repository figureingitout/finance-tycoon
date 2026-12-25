using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Plays many games with nobody at the controls and checks that the economy stays believable.</summary>
    internal static class MassRun
    {
        private sealed record Game(ulong Seed, int Recessions, double RecessionShare, double[] Inflation, double[] Unemployment,
            double[] Rate, double RealGrowth, bool Conserved);

        public static int Run(EraPack pack, int seeds, int years, bool goods, int first = 1)
        {
            var timer = Stopwatch.StartNew();
            var games = new Game[seeds];
            Parallel.For(0, seeds, i => games[i] = Play(pack, (ulong)(first + i), years, goods));
            timer.Stop();

            double[] inflation = Sorted(games, g => g.Inflation);
            double[] jobs = Sorted(games, g => g.Unemployment);
            double[] rate = Sorted(games, g => g.Rate);
            double[] growth = games.Select(g => g.RealGrowth).Order().ToArray();
            double perDecade = games.Sum(g => g.Recessions) * 10.0 / ((double)seeds * years);
            double inRecession = games.Average(g => g.RecessionShare);

            Console.WriteLine($"{seeds} games of {years} years in {timer.Elapsed.TotalSeconds:0.0} s");
            Console.WriteLine($"{"",-14}{"lowest",9}{"5%",9}{"middle",9}{"95%",9}{"highest",9}");
            Print("Inflation", inflation);
            Print("Unemployment", jobs);
            Print("Base rate", rate);
            Print("Yearly growth", growth);
            Console.WriteLine($"Recessions: {perDecade:0.00} per decade, {inRecession * 120 / Math.Max(perDecade, 0.001):0} months long on average");
            Console.WriteLine();

            var checks = new List<(string Name, bool Passed)>
            {
                ("Money is conserved in every game", games.All(g => g.Conserved)),
                ("Middle inflation is 1% to 4%", Within(At(inflation, 0.5), 0.01, 0.04)),
                ("90% of months have inflation from -2% to 8%", At(inflation, 0.05) > -0.02 && At(inflation, 0.95) < 0.08),
                ("Inflation never passes 15%", inflation[^1] < 0.15),
                ("Middle unemployment is 3% to 6.5%", Within(At(jobs, 0.5), 0.03, 0.065)),
                ("Unemployment never passes 15%", jobs[^1] < 0.15),
                ("Recessions come 0.5 to 2.5 times per decade", Within(perDecade, 0.5, 2.5)),
                ("Under 25% of months are in recession", inRecession < 0.25),
                ("Middle real growth is 1% to 3.5% a year", Within(At(growth, 0.5), 0.01, 0.035)),
            };
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(c => c.Passed) ? 0 : 1;
        }

        private static Game Play(EraPack pack, ulong seed, int years, bool goods)
        {
            var world = new GameWorld(seed, goods ? pack.Settings.WithoutMarket() : pack.Settings.OnlyPeople());
            long end = (GameDate.Of(world.Today.Year + years, world.Today.Month, 1).DayNumber - world.Today.DayNumber) * GameClock.TicksPerDay;
            while (world.CurrentTick < end)
            {
                world.Tick();
                if (world.Hour == 0) world.TakeEvents();
            }
            IReadOnlyList<MacroSnapshot> months = world.Macro.History;
            int recessions = 0;
            for (int i = 1; i < months.Count; i++)
            {
                if (months[i].InRecession && !months[i - 1].InRecession) recessions++;
            }
            double growth = Math.Pow((double)(months[^1].AnnualGdp.Cents / (decimal)months[0].AnnualGdp.Cents / months[^1].PriceLevel.ToDecimal()), 1.0 / years) - 1;
            return new Game(seed, recessions, months.Count(m => m.InRecession) / (double)months.Count,
                months.Select(m => (double)m.Inflation.ToDecimal()).ToArray(), months.Select(m => (double)m.Unemployment.ToDecimal()).ToArray(),
                months.Select(m => (double)m.BaseRate.ToDecimal()).ToArray(), growth, world.LedgerSum() == Money.Zero);
        }

        private static double[] Sorted(Game[] games, Func<Game, double[]> pick) => games.SelectMany(pick).Order().ToArray();
        private static double At(double[] sorted, double share) => sorted[(int)(share * (sorted.Length - 1))];
        private static bool Within(double value, double low, double high) => value >= low && value <= high;

        private static void Print(string name, double[] sorted) => Console.WriteLine(
            $"{name,-14}{sorted[0],9:P1}{At(sorted, 0.05),9:P1}{At(sorted, 0.5),9:P1}{At(sorted, 0.95),9:P1}{sorted[^1],9:P1}");
    }
}
