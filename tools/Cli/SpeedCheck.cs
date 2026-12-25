using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Measures what a player waits for: skipping a quarter, saving, opening a saved game and drawing the maps. A phone is
    /// slower than a computer, so read the times with a wide margin.
    /// </summary>
    internal static class SpeedCheck
    {
        /// <summary>What one quarter may take here at most. An iPhone 12 gets 5 seconds, and this leaves it four times as long.</summary>
        private const double WorstQuarter = 1.25;

        public static async Task<int> RunAsync(EraPack pack, GuideBook guide, ulong seed, int years)
        {
            string folder = Path.Combine(Path.GetTempPath(), "tycoon-speed-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var timer = Stopwatch.StartNew();
                var session = new GameSession(pack, new SaveStore(Path.Combine(folder, "saves")), "speed", () => 1_798_200_000_000, folder);
                var app = new AppScreens(session, new DeviceSettings { Tips = false }, guide, new AppTools { NewSeed = () => seed, Version = "speed", SelfTest = () => "" });
                session.Start(seed, new RunRules { Start = "graduate", PlayerName = "Alex Reed" });
                LocalGameService game = session.Game!;
                Console.WriteLine($"New game in {timer.Elapsed.TotalSeconds:0.00} s");

                double worst = 0;
                for (int decade = 0; decade * 10 < years; decade++)
                {
                    var times = new List<double>();
                    for (int quarter = 0; quarter < Math.Min(10, years - decade * 10) * 4; quarter++)
                    {
                        timer.Restart();
                        game.SkipToNextQuarter();
                        times.Add(timer.Elapsed.TotalSeconds);
                    }
                    times.Sort();
                    worst = Math.Max(worst, times[^1]);
                    Console.WriteLine($"Years {decade * 10 + 1} to {Math.Min(years, decade * 10 + 10)}: a quarter takes {times[times.Count / 2]:0.00} s, {times[^1]:0.00} s at worst");
                }

                var header = new SaveHeader { RunId = "speed", PlayerName = "Alex Reed", EraId = pack.Id, EraName = pack.Name, Seed = game.World.Seed, GameDate = game.World.Today };
                var store = new SaveStore(Path.Combine(folder, "own"));
                timer.Restart();
                store.Save(1, SaveFile.Create(header, game.World, new RunRecord(), false));
                double saving = timer.Elapsed.TotalSeconds;
                long size = new FileInfo(Path.Combine(folder, "own", "slot-1.save")).Length;
                timer.Restart();
                bool same = store.Load(1).File.Restore(pack).StateHash() == game.World.StateHash();
                Console.WriteLine($"The game takes {size / 1e6:0.0} MB, saves in {saving:0.00} s and opens in {timer.Elapsed.TotalSeconds:0.00} s");

                MapSettings map = game.World.Estate.Map;
                var layout = new PageLayout(new LayoutOptions { Width = 440, Height = 956, Safe = new Edges(59, 0, 34, 0) });
                foreach ((string kind, int count) in new[] { ("city", map.Cities.Count), ("town", map.Neighborhoods.Count) })
                {
                    var times = new List<double>();
                    for (int i = 0; i < count; i++)
                    {
                        app.Show(kind + ":" + i);
                        timer.Restart();
                        layout.Screen(await app.BuildAsync(), "");
                        times.Add(timer.Elapsed.TotalSeconds * 1000);
                    }
                    times.Sort();
                    Console.WriteLine($"A {kind} map takes {times[times.Count / 2]:0} ms, {times[^1]:0} ms at worst");
                }

                Console.WriteLine((worst <= WorstQuarter ? "PASS  " : "FAIL  ") + $"No quarter takes more than {WorstQuarter} s here");
                Console.WriteLine((same ? "PASS  " : "FAIL  ") + "The opened game is the saved game");
                return worst <= WorstQuarter && same ? 0 : 1;
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
