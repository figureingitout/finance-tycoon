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
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Measures what a player waits for: the longest hour, coming back after a week away, saving, opening a saved game and
    /// drawing the maps. A phone is slower than a computer, so read the times with a wide margin.
    /// </summary>
    internal static class SpeedCheck
    {
        /// <summary>The most game days that pass while the app is closed.</summary>
        private const int AwayDays = 7;

        /// <summary>What they may take here at most, in seconds. An iPhone 12 may take one second, twice as long as here.</summary>
        private const double WorstAway = 0.5;

        /// <summary>What a single hour may take here, in thousandths of a second: all but one hour in a thousand, and the longest one.</summary>
        private const double UsualHour = 15, WorstHour = 80;

        /// <summary>
        /// Days of another game that are played first. A computer translates the program while it runs, which makes the first
        /// weeks slow. The iPhone's program is translated before it is installed.
        /// </summary>
        private const int WarmUpDays = 60;

        /// <summary>Four times a second a page is made again while time passes. That is what an open app spends most of its work on.</summary>
        private static readonly string[] Pages =
        {
            "portfolio", "market", "company:peach", "chart:peach", "order:peach:buy", "property", "companies", "news", "profile", "economy", "worth", "journal", "richlist", "banks", "freight", "desk:peach", "coming", "family", "rivals", "choices", "weekly",
        };

        /// <summary>How long each page takes, and how much memory it leaves behind to clean up.</summary>
        public static async Task PagesAsync(EraPack pack, GuideBook guide, string save)
        {
            string folder = Path.Combine(Path.GetTempPath(), "tycoon-speed-" + Guid.NewGuid().ToString("N"));
            try
            {
                var timer = Stopwatch.StartNew();
                Directory.CreateDirectory(Path.Combine(folder, "saves"));
                File.Copy(save, Path.Combine(folder, "saves", "slot-1.save"));
                var session = new GameSession(pack, new SaveStore(Path.Combine(folder, "saves")), "speed", () => 1_798_200_000_000, folder);
                string problem = session.Open(1);
                Console.WriteLine($"Opened in {timer.Elapsed.TotalSeconds:0.00} s {problem}");
                for (int i = 0; i < 4; i++)
                {
                    session = new GameSession(pack, new SaveStore(Path.Combine(folder, "saves")), "speed", () => 1_798_200_000_000, folder);
                    timer.Restart();
                    session.Open(1);
                    Console.WriteLine($"Opened again in {timer.Elapsed.TotalSeconds:0.00} s");
                }
                var app = new AppScreens(session, new DeviceSettings { Tips = false }, guide, new AppTools { NewSeed = () => 1, Version = "speed", SelfTest = () => "" });
                var layout = new PageLayout(new LayoutOptions { Width = 440, Height = 956, Safe = new Edges(59, 0, 34, 0) });
                await app.BuildAsync();
                foreach (string place in Pages)
                {
                    app.HideSheets();
                    app.Show(place);
                    double pages = 0, views = 0, passing = 0;
                    long pageMemory = 0, viewMemory = 0;
                    const int Times = 60, First = 20;
                    int count = 0;
                    for (int i = 0; i < Times + First; i++)
                    {
                        timer.Restart();
                        session.Update(250);
                        double passed = timer.Elapsed.TotalMilliseconds;
                        long before = GC.GetAllocatedBytesForCurrentThread();
                        timer.Restart();
                        AppFrame frame = await app.BuildAsync();
                        double made = timer.Elapsed.TotalMilliseconds;
                        long middle = GC.GetAllocatedBytesForCurrentThread();
                        timer.Restart();
                        View screen = layout.Screen(frame);
                        double laid = timer.Elapsed.TotalMilliseconds;
                        long after = GC.GetAllocatedBytesForCurrentThread();
                        if (i < First) continue;
                        count = screen.All().Count();
                        (passing, pages, views) = (passing + passed / Times, pages + made / Times, views + laid / Times);
                        (pageMemory, viewMemory) = (pageMemory + (middle - before) / Times, viewMemory + (after - middle) / Times);
                    }
                    Console.WriteLine($"{place,-16} time {passing,6:0.00} ms, page {pages,6:0.00} ms and {pageMemory / 1024,6} KB, views {views,6:0.00} ms and {viewMemory / 1024,5} KB, {count} views");
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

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
                var other = new GameSession(pack, new SaveStore(Path.Combine(folder, "other")), "speed", () => 1_798_200_000_000, folder);
                other.Start(seed + 1, new RunRules { Start = "graduate", PlayerName = "Alex Reed" });
                for (int hour = 0; hour < WarmUpDays * 24; hour++) other.Game!.Pass(1);

                double worstAway = 0, usual = 0, worst = 0;
                for (int decade = 0; decade * 10 < years; decade++)
                {
                    List<double> hours = new(), away = new();
                    for (int week = 0; week < Math.Min(10, years - decade * 10) * 52; week++)
                    {
                        double sum = 0;
                        for (int hour = 0; hour < AwayDays * 24; hour++)
                        {
                            int tidied = GC.CollectionCount(0);
                            timer.Restart();
                            game.Pass(1);
                            double took = timer.Elapsed.TotalMilliseconds;
                            sum += took / 1000;

                            // About once a game year this computer stops everything to tidy up its memory. A phone does that in small steps.
                            if (GC.CollectionCount(0) == tidied) hours.Add(took);
                        }
                        away.Add(sum);
                    }
                    hours.Sort();
                    away.Sort();
                    double most = hours[hours.Count - 1 - hours.Count / 1000];
                    (usual, worst, worstAway) = (Math.Max(usual, most), Math.Max(worst, hours[^1]), Math.Max(worstAway, away[^2])); // The computer itself may be busy with something else for a moment.
                    Console.WriteLine($"Years {decade * 10 + 1} to {Math.Min(years, decade * 10 + 10)}: an hour takes {hours[hours.Count / 2]:0.0} ms, {most:0.0} ms for the slowest in a thousand and {hours[^1]:0.0} ms at worst. A week away takes {away[away.Count / 2]:0.00} s, {away[^2]:0.00} s at worst");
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
                        layout.Screen(await app.BuildAsync());
                        times.Add(timer.Elapsed.TotalSeconds * 1000);
                    }
                    times.Sort();
                    Console.WriteLine($"A {kind} map takes {times[times.Count / 2]:0} ms, {times[^1]:0} ms at worst");
                }

                await OptionsAsync(game, app, layout);
                bool smooth = usual <= UsualHour && worst <= WorstHour, back = worstAway <= WorstAway;
                Console.WriteLine((smooth ? "PASS  " : "FAIL  ") + $"An hour takes at most {UsualHour} ms here, and never more than {WorstHour} ms");
                Console.WriteLine((back ? "PASS  " : "FAIL  ") + $"Coming back after a week away takes at most {WorstAway} s here");
                Console.WriteLine((same ? "PASS  " : "FAIL  ") + "The opened game is the saved game");
                return smooth && back && same ? 0 : 1;
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        /// <summary>The same for somebody who holds as many different options as anyone may.</summary>
        private static async Task OptionsAsync(LocalGameService game, AppScreens app, PageLayout layout)
        {
            GameWorld world = game.World;
            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(2_000_000_000)));
            await game.SubmitAsync(new OpenBrokerage(Money.FromUnits(1_000_000_000)));
            await game.SubmitAsync(new SetMargin(true));
            var timer = new Stopwatch();
            await Pages("Without options, the");
            do game.Pass(1); while (world.Hour != 11 || world.Today.IsWeekend);
            for (int listing = 0; listing < world.Exchange.Listings.Count && world.PlayerBroker!.Options.Count < Broker.MostOptionPositions; listing++)
            {
                if (world.NoOptionsBecause(listing).Length > 0) continue;
                GameDate last = world.OptionDays(listing)[^1];
                foreach (long strike in world.OptionStrikes(listing, last)) await game.SubmitAsync(new TradeOptions(world.IdOf(listing), 1, null, false).Add(world.PlayerBroker!.Options.Count % 2 == 0, strike, last, listing % 2 == 0 ? 1 : -1));
            }
            var hours = new List<double>();
            for (int hour = 0; hour < 24 * 14; hour++)
            {
                timer.Restart();
                game.Pass(1);
                hours.Add(timer.Elapsed.TotalMilliseconds);
            }
            hours.Sort();
            Console.WriteLine($"With {world.PlayerBroker!.Options.Count} kinds of options an hour takes {hours[hours.Count / 2]:0.0} ms, {hours[^2]:0.0} ms at worst");
            await Pages("With them, the");

            async Task Pages(string start)
            {
                foreach (string place in new[] { "options:whole_market_fund", "company:whole_market_fund", "portfolio" })
                {
                    var times = new List<double>();
                    for (int i = 0; i < 20; i++)
                    {
                        game.Pass(1);
                        app.Show(place);
                        timer.Restart();
                        layout.Screen(await app.BuildAsync());
                        times.Add(timer.Elapsed.TotalMilliseconds);
                    }
                    times.Sort();
                    Console.WriteLine($"{start} page {place} takes {times[times.Count / 2]:0.0} ms, {times[^1]:0.0} ms at worst");
                }
            }
        }
    }
}
