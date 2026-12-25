using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Plays whole games, with the stock market and everything else, for a lifetime. The faster mass tests leave parts of
    /// the world out or stop after a few years, so only this one meets what decades of growth do to every part together.
    /// </summary>
    internal static class MassWorlds
    {
        private sealed record Game(bool Finished, bool Sound, string Words);

        public static int Run(EraPack pack, int seeds, int years, int first)
        {
            var timer = Stopwatch.StartNew();
            var games = new Game[seeds];
            Parallel.For(0, seeds, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i =>
            {
                games[i] = Play(pack, (ulong)(first + i), years);
                Console.WriteLine($"Seed {first + i}: {games[i].Words}");
            });
            Console.WriteLine($"{seeds} whole games of {years} years in {timer.Elapsed.TotalSeconds:0.0} s");
            var checks = new (string Name, bool Passed)[]
            {
                ("Every game reaches its last day", games.All(g => g.Finished)),
                ("Money and shares add up in every game", games.All(g => g.Sound)),
            };
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(c => c.Passed) ? 0 : 1;
        }

        private static Game Play(EraPack pack, ulong seed, int years)
        {
            var world = new GameWorld(seed, pack.Settings);
            string day = "the start";
            try
            {
                bool sound = true;
                for (int month = 0; month < years * 12; month++)
                {
                    day = world.Today.ToString();
                    int now = world.Today.Month;
                    while (world.Today.Month == now)
                    {
                        world.Tick();
                        world.TakeEvents();
                    }
                    sound &= world.LedgerSum() == Money.Zero;
                    for (int i = 0; i < world.Exchange.Listings.Count; i++) sound &= world.Exchange.CountShares(i) == world.Exchange.Listings[i].Shares;
                }
                long top = world.Companies.Companies.Max(c => WideMath.MulDiv(c.Value, c.Shares, 10_000));
                return new Game(true, sound, $"{world.Companies.Companies.Count} companies listed, prices x{(double)world.Macro.PriceLevel.ToDecimal():0.0}, the largest is worth ${top / 1e12:0.0} trillion");
            }
            catch (Exception error)
            {
                return new Game(false, true, "stopped in the month after " + day + "\n" + error);
            }
        }
    }
}
