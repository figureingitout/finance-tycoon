using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Tycoon.Content;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    internal static class PeopleTrial
    {
        public static int Run(EraPack pack, ulong seed, int people, int days)
        {
            var world = new GameWorld(seed, pack.Settings);
            for (int i = 0; i < 40 * 24; i++) world.Tick();
            var timer = Stopwatch.StartNew();
            if (people > 0) world.StartTrial(people);
            Console.WriteLine($"{people} people begin in {timer.Elapsed.TotalMilliseconds:0} ms");
            var hours = new List<double>();
            for (int i = 0; i < days * 24; i++) { timer.Restart(); world.Tick(); hours.Add(timer.Elapsed.TotalMilliseconds); }
            double week = hours.Chunk(168).Skip(1).Select(h => h.Sum()).Order().ToArray()[^2];
            hours.Sort();
            Console.WriteLine($"{people}: hour {hours[hours.Count / 2]:0.00} ms, slowest in a hundred {hours[hours.Count * 99 / 100]:0.0} ms, slowest in a thousand {hours[hours.Count - 1 - hours.Count / 1000]:0.0} ms, week {week:0} ms, looks a day {(world.Trial?.Looks ?? 0) / days}, trades a day {(world.Trial?.Trades ?? 0) / days}, differs {world.Trial?.Difference()}");
            Console.WriteLine(world.Trial?.Report());
            return 0;
        }
    }
}
