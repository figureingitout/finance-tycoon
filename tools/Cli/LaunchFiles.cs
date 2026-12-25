using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Tycoon.Content;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Checks and tries out files with new companies.</summary>
    internal static class LaunchFiles
    {
        public static LaunchPack? Check(EraPack pack, string path)
        {
            var problems = new List<PackProblem>();
            string full = Path.GetFullPath(path);
            LaunchPack? found = LaunchPack.Read(new FolderPackFiles(Path.GetDirectoryName(full)!), Path.GetFileName(full), pack.Settings.Goods!.Settings, problems);
            foreach (PackProblem problem in problems) Console.WriteLine(problem);
            Console.WriteLine(found == null ? problems.Count + " problem(s) found." : found.Entries.Count + " companies, no problems.");
            return found;
        }

        public static int Preview(EraPack pack, string path, ulong seed)
        {
            LaunchPack? found = Check(pack, path);
            if (found == null) return 1;
            foreach (LaunchEntry e in found.Entries)
                Console.WriteLine($"{e.Date}  {e.Ticker,-5} {e.Name,-28} {e.Sector,-22} worth {e.Valuation,24}  sells {e.Sold.ToDecimal():P0}  sales {e.Revenue}  margin {e.NetMargin.ToDecimal():P1}");

            // Two years after the last one is listed show whether any of them breaks the game.
            var world = new GameWorld(seed, pack.Settings, new RunRules { Surprises = false });
            CommandResult added = world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, new AddLaunches(found.Name, found.Entries));
            Console.WriteLine(added.Message);
            var ids = found.Entries.Select(e => e.Id).ToHashSet();
            long last = Math.Max(found.Entries.Max(e => e.Date.DayNumber), world.Today.DayNumber + 30L * found.Entries.Count) + 730;
            while (world.Today.DayNumber < last)
            {
                world.Tick();
                world.TakeEvents();
            }
            foreach (LaunchEntry e in found.Entries)
            {
                Company? company = world.Companies.Find(e.Id) ?? world.Companies.FindGone(e.Id);
                Console.WriteLine(company == null ? $"{e.Ticker,-5} called off its launch, or its name or ticker was taken" : $"{e.Ticker,-5} {company.State}, last price {world.Exchange.Listings[company.Listing].Last / 10_000m:C2}, rated {company.Rating}");
            }
            bool sound = world.LedgerSum() == Money.Zero && world.Companies.Companies.All(c => world.Exchange.CountShares(c.Listing) == c.Shares);
            Console.WriteLine(sound ? "The books add up." : "THE BOOKS DO NOT ADD UP.");
            return sound ? 0 : 1;
        }
    }
}
