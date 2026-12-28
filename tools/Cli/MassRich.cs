using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Follows the richest people in the world for many years: how fortunes grow, who falls off, and how often someone else is first.</summary>
    internal static class MassRich
    {
        private sealed class Year
        {
            public double First, Tenth, Last, Size;
            public int Changes, Left, Families;
        }

        private sealed class Game
        {
            public readonly List<Year> Years = new();
            public int Trillionaire = -1;
            public bool Sound = true, PlacesFall = true;
        }

        public static int Run(EraPack pack, int seeds, int years, int first)
        {
            var timer = Stopwatch.StartNew();
            var games = new Game[seeds];
            Parallel.For(0, seeds, i => games[i] = Play(pack, (ulong)(first + i), years, i == 0));
            Console.WriteLine($"{seeds} games of {years} years in {timer.Elapsed.TotalSeconds:0.0} s");
            for (int year = 0; year <= years; year += year < 5 ? 1 : 5)
            {
                Year[] at = games.Select(g => g.Years[year]).ToArray();
                Console.WriteLine($"year {year,3}  first {Middle(at.Select(y => y.First)):0} ({at.Min(y => y.First):0} to {at.Max(y => y.First):0})  tenth {Middle(at.Select(y => y.Tenth)):0}  last {Middle(at.Select(y => y.Last)):0.0} ({at.Min(y => y.Last):0.0} to {at.Max(y => y.Last):0.0})"
                    + $"  economy x{Middle(at.Select(y => y.Size)):0.00}  families {at.Average(y => y.Families):0}  names replaced {at.Average(y => y.Left):0.0}  new first {at.Average(y => y.Changes):0.00}");
            }
            int[] when = games.Where(g => g.Trillionaire >= 0).Select(g => g.Trillionaire).Order().ToArray();
            Console.WriteLine($"A trillionaire in {when.Length} of {seeds} games" + (when.Length == 0 ? "" : $", from year {when[0]}, middle {when[when.Length / 2]}"));
            double grown = games.Average(g => g.Years[^1].Last / g.Years[0].Last / g.Years[^1].Size), changes = games.Sum(g => g.Years.Sum(y => y.Changes)) * 10.0 / seeds / years;
            Console.WriteLine($"The way in has grown {grown:0.00} times as much as the economy. Someone else becomes first {changes:0.0} times in ten years");
            var checks = new List<(string Name, bool Passed)>
            {
                ("The list is always full, in order, and has no name twice", games.All(g => g.Sound)),
                ("More money never means a worse place in the world", games.All(g => g.PlacesFall)),
                ("The first fortune starts between $200 and $900 billion", games.All(g => g.Years[0].First is > 200 and < 900)),

                // Large fortunes grow somewhat faster than the economy: 1.99 and 2.05 times as much in 12 games of 40 years of two versions.
                // One game alone gives anything from about 1 to 3, so this needs at least 8 games.
                ("The way in keeps up with the economy and does not run away from it", grown is > 0.6 and < 2.7),
                ("Someone else becomes first now and then", changes is > 0.3 and < 8),
            };
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(c => c.Passed) ? 0 : 1;
        }

        private static double Middle(IEnumerable<double> values)
        {
            double[] sorted = values.Order().ToArray();
            return sorted[sorted.Length / 2];
        }

        private static double Billions(Money worth) => worth.Cents / 1e11;

        private static Game Play(EraPack pack, ulong seed, int years, bool show)
        {
            var world = new GameWorld(seed, pack.Settings, new RunRules { Surprises = false });
            var game = new Game();
            if (show) Show(world);
            List<RichPlace> places = world.RichList();
            game.Years.Add(Look(world, places, places));
            int changes = 0;
            for (int year = 1; year <= years; year++)
            {
                List<RichPlace> before = places;
                int now = world.Today.Year;
                while (world.Today.Year == now)
                {
                    world.Tick();
                    if (world.Hour != 0) continue;
                    foreach (GameEvent item in world.TakeEvents())
                    {
                        if (item.Kind != GameEventKind.RichNews) continue;
                        if (show) Console.WriteLine(item.Date.Words + ": " + item.Message);
                        if (item.Message.Contains("is now the richest")) changes++;
                    }
                    if (world.Today.Day != 2) continue;
                    places = world.RichList();
                    if (game.Trillionaire < 0 && Billions(places[0].Worth) >= 1000) game.Trillionaire = year;
                    game.Sound &= places.Count == world.RichListLength && places.Select(p => p.Person.Name).Distinct().Count() == places.Count;
                    for (int i = 1; i < places.Count; i++) game.Sound &= places[i].Worth <= places[i - 1].Worth;
                    long last = long.MaxValue;
                    for (decimal worth = -1_000_000; worth < 2_000_000_000_000m; worth = worth < 0 ? worth / 10 + 10 : worth * 1.7m + 10)
                    {
                        long place = world.PlaceOf(Money.FromCents((long)(worth * 100)));
                        game.PlacesFall &= place <= last && place >= 1 && place <= pack.Settings.Rich!.Adults;
                        last = place;
                    }
                }
                Year found = Look(world, places, before);
                found.Changes = changes;
                changes = 0;
                game.Years.Add(found);
            }
            if (show) Show(world);
            game.Sound &= world.LedgerSum() == Money.Zero;
            return game;
        }

        private static Year Look(GameWorld world, List<RichPlace> places, List<RichPlace> before) => new()
        {
            First = Billions(places[0].Worth), Tenth = Billions(places[9].Worth), Last = Billions(places[^1].Worth), Size = (double)world.Macro.Size.ToDecimal(),
            Left = before.Count(old => places.All(p => p.Person.Number != old.Person.Number)), Families = places.Select(p => p.Person.LastName).Distinct().Count(),
        };

        private static void Show(GameWorld world)
        {
            Console.WriteLine(world.Today.Words);
            int place = 0;
            foreach (RichPlace item in world.RichList()) Console.WriteLine($"  {++place,2} {item.Person.Name,-28} {item.Person.AgeOn(world.Today)}  {item.Worth.Said,-16} {item.Person.Source}, {item.Person.Stakes.Count} stakes, other {item.Person.Other.Said}");
            foreach (long worth in new[] { -5_000L, 0, 500, 20_000, 1_000_000, 50_000_000, 3_000_000_000, 15_000_000_000 }) Console.WriteLine($"  {worth,14:N0} dollars is place {world.PlaceOf(Money.FromUnits(worth)):N0}");
        }
    }
}
