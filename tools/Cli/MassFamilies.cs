using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Lives through many whole lifetimes with aging, over several generations, and checks that families stay believable.</summary>
    internal static class MassFamilies
    {
        private sealed class Saga
        {
            public int Married = -1, Generations;
            public bool Conserved = true, Over;
            public List<int> Deaths { get; } = new();
            public List<int> HeirAges { get; } = new();
            public List<double> Closeness { get; } = new();
            public List<double> Energy { get; } = new();
            public List<double> Worth { get; } = new();
            public List<double> HeirPay { get; } = new();
            public List<string> HeirJobs { get; } = new();
            public int Largest;
        }

        public static int Run(EraPack pack, int seeds, int years)
        {
            var timer = Stopwatch.StartNew();
            var checks = new List<(string Name, bool Passed)>();
            foreach ((string name, int wanted) in new[] { ("alone", 0), ("one child", 1), ("three children", 3) })
            {
                var sagas = new Saga[seeds];
                Parallel.For(0, seeds, i => sagas[i] = Live(pack, (ulong)i + 1, wanted, years));
                int[] deaths = sagas.SelectMany(s => s.Deaths).Order().ToArray();
                Console.WriteLine($"{name}: {seeds} families of {years} years, {timer.Elapsed.TotalSeconds:0} s so far");
                Console.WriteLine($"  generations {sagas.Average(s => s.Generations):0.0}, runs over {sagas.Count(s => s.Over)}, died at {At(deaths, 0.05)}/{At(deaths, 0.5)}/{At(deaths, 0.95)}, heirs aged {At(sagas.SelectMany(s => s.HeirAges).Order().ToArray(), 0.05)}/{At(sagas.SelectMany(s => s.HeirAges).Order().ToArray(), 0.5)}/{At(sagas.SelectMany(s => s.HeirAges).Order().ToArray(), 0.95)}");
                Console.WriteLine($"  first wedding after {At(sagas.Where(s => s.Married >= 0).Select(s => s.Married).Order().ToArray(), 0.5)} days (never: {sagas.Count(s => s.Married < 0)}), closeness {Average(sagas, s => s.Closeness):0}, energy {Average(sagas, s => s.Energy):0}, largest family {sagas.Max(s => s.Largest)}");
                Console.WriteLine($"  worth at death {string.Join(" ", sagas.SelectMany(s => s.Worth).Order().Where((_, i) => i % Math.Max(1, deaths.Length / 6) == 0).Select(w => w.ToString("N0")))}, heirs earn {At(sagas.SelectMany(s => s.HeirPay).Order().ToArray(), 0.5):N0}");
                Console.WriteLine("  heirs work as " + string.Join(", ", sagas.SelectMany(s => s.HeirJobs).GroupBy(j => j).OrderByDescending(g => g.Count()).Take(7).Select(g => g.Key + " " + g.Count())));
                checks.Add((name + ": money is conserved", sagas.All(s => s.Conserved)));
                checks.Add((name + ": nobody dies before 65, and half reach 78", deaths.Length > 0 && deaths[0] >= 65 && At(deaths, 0.5) is >= 78 and <= 88));
                if (wanted == 0) checks.Add(("alone: the run ends with the first life", sagas.All(s => s.Generations == 1 && (s.Over || years < 90))));
                else checks.Add((name + ": at least nine families in ten carry on", years < 100 || sagas.Count(s => s.Over) <= seeds / 10));
                if (wanted > 0) checks.Add((name + ": closeness and energy stay good for somebody who makes time", Average(sagas, s => s.Closeness) >= 60 && Average(sagas, s => s.Energy) >= 45));
            }
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(c => c.Passed) ? 0 : 1;
        }

        private static Saga Live(EraPack pack, ulong seed, int children, int years)
        {
            var world = new GameWorld(seed, pack.Settings.OnlyPeople(), new RunRules { Aging = true, PlayerName = "Ada Quill" });
            var life = new LifePlayer(world, seed % 2 == 0 ? PlayStyle.Skilled : PlayStyle.Average);
            var family = new FamilyPlayer(world, children, seed % 3 == 0);
            GameDate first = world.Today;
            var saga = new Saga();
            Family mine = world.FamilyOf(world.Player);
            while (world.Today.Year < first.Year + years && !mine.IsOver)
            {
                world.Tick();
                if (mine.IsWaiting || mine.IsOver)
                {
                    saga.Deaths.Add(world.PlayerPerson.AgeOn(world.Today));
                    saga.Worth.Add((double)(mine.Ancestors[^1].Worth.Cents / 100m / world.Macro.PriceLevel.ToDecimal()));
                    if (mine.IsOver) break;
                    world.Tick();
                    saga.HeirAges.Add(world.PlayerPerson.AgeOn(world.Today));
                    if (!world.PlayerPerson.IsMinor)
                    {
                        saga.HeirPay.Add((double)(world.PlayerPerson.YearlyPay.Cents / 100m / world.Life.WageLevel.ToDecimal()));
                        saga.HeirJobs.Add(world.PlayerPerson.Job.Length == 0 ? "none" : world.PlayerPerson.Job);
                    }
                }
                if (!world.PlayerPerson.IsMinor) life.Act();
                if (children > 0) family.Act();
                if (world.Hour != 0 || world.Today.Day != 1) continue;
                world.TakeEvents();
                if (world.LedgerSum() != Money.Zero) saga.Conserved = false;
                if (saga.Married < 0 && mine.WasMarried) saga.Married = (int)(world.Today.DayNumber - first.DayNumber);
                foreach (Relative item in mine.Relatives) if (item.Tie == FamilyTie.Child || item.Tie == FamilyTie.Married) saga.Closeness.Add((double)item.Closeness.ToDecimal());
                saga.Energy.Add((double)world.PlayerPerson.Energy.ToDecimal());
                saga.Largest = Math.Max(saga.Largest, mine.Relatives.Count);
            }
            saga.Generations = mine.Generation;
            saga.Over = mine.IsOver;
            return saga;
        }

        private static double Average(Saga[] sagas, Func<Saga, List<double>> pick) => sagas.SelectMany(pick).DefaultIfEmpty(0).Average();
        private static T? At<T>(T[] sorted, double share) => sorted.Length == 0 ? default : sorted[(int)(share * (sorted.Length - 1))];
    }
}
