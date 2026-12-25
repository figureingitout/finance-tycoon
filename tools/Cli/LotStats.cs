using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Prints what stands on the map of one run and what it costs.</summary>
    internal static class LotStats
    {
        public static int Run(EraPack pack, ulong seed)
        {
            var world = new GameWorld(seed, pack.Settings);
            Estate estate = world.Estate;
            MapSettings map = estate.Map;
            var all = new List<Holding>();
            var made = System.Diagnostics.Stopwatch.StartNew();
            for (int n = 0; n < map.Neighborhoods.Count; n++) all.AddRange(estate.Lots.In(n).Select(estate.Of));
            Console.WriteLine($"{all.Count} lots in {made.ElapsedMilliseconds} ms, {all.Count(x => x.Building < 0)} of them empty land. {estate.Auctions.Count} auctions this month.");
            made.Restart();
            int sale = all.Count(x => estate.ListingOf(x).ForSale);
            Console.WriteLine($"{sale} for sale, counted in {made.ElapsedMilliseconds} ms.");
            Console.WriteLine($"{"Kind",-24}{"Lots",8}{"5%",16}{"Middle",16}{"95%",18}{"Rent a month",16}");
            foreach (IGrouping<int, Holding> group in all.GroupBy(x => x.Building).OrderBy(x => x.Key))
            {
                Money[] values = group.Select(estate.ValueOf).Order().ToArray();
                Money rent = group.Select(estate.FullRent).Order().ElementAt(values.Length / 2);
                string name = group.Key < 0 ? "Empty land" : map.Buildings[group.Key].Name;
                Console.WriteLine($"{name,-24}{values.Length,8}{values[values.Length / 20],16}{values[values.Length / 2],16}{values[values.Length * 95 / 100],18}{rent,16}");
            }
            foreach (Holding x in all.Where((_, i) => i % 3700 == 5)) Console.WriteLine($"{x.Lot} {world.AddressOf(x)}, {world.CityOf(x)}: {(x.Building < 0 ? "land" : map.Buildings[x.Building].Name)}, {x.OwnerName}, {estate.ValueOf(x)}");
            return 0;
        }
    }
}
