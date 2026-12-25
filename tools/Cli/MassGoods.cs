using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Goods;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Lets the goods markets run for many years in many games and checks that prices stay believable.</summary>
    internal static class MassGoods
    {
        private sealed class Track
        {
            public readonly List<double> Prices = new List<double>(), YearMoves = new List<double>(), Spread = new List<double>();
            public double Made, Imported, Exported;
            public long Missing;
        }

        public static int Run(EraPack pack, int seeds, int years)
        {
            var timer = Stopwatch.StartNew();
            var games = new Track[seeds][];
            Parallel.For(0, seeds, i => games[i] = Play(pack, (ulong)i + 1, years));
            GoodsSettings settings = pack.Settings.Goods!.Settings;
            Console.WriteLine($"{seeds} games of {years} years in {timer.Elapsed.TotalSeconds:0.0} s. Prices against normal, without inflation.");
            Console.WriteLine($"{"",-20}{"lowest",8}{"5%",8}{"middle",8}{"95%",8}{"highest",8}{"a year",8}{"regions",8}{"import",8}{"export",8}");
            bool counted = true, near = true, tame = true, moves = true, home = true;
            for (int g = 0; g < settings.Goods.Count; g++)
            {
                double[] prices = games.SelectMany(game => game[g].Prices).Order().ToArray();
                double yearly = Math.Sqrt(games.SelectMany(game => game[g].YearMoves).Average(move => move * move));
                double made = games.Sum(game => game[g].Made), imported = games.Sum(game => game[g].Imported) / made, exported = games.Sum(game => game[g].Exported) / made;
                double At(double share) => prices[(int)(share * (prices.Length - 1))];
                Console.WriteLine($"{settings.Goods[g].Name,-20}{prices[0],8:0.00}{At(0.05),8:0.00}{At(0.5),8:0.00}{At(0.95),8:0.00}{prices[^1],8:0.00}{yearly,8:0%}{games.Average(game => game[g].Spread.Average()),8:0%}{imported,8:0.0%}{exported,8:0.0%}");
                counted &= games.All(game => game[g].Missing == 0);
                near &= At(0.5) > 0.85 && At(0.5) < 1.15;
                tame &= prices[0] > 0.3 && prices[^1] < 3;
                moves &= yearly > 0.02 && yearly < 0.4;
                home &= imported < 0.15 && exported < 0.15;
            }
            Console.WriteLine();
            var checks = new List<(string Name, bool Passed)>
            {
                ("Every unit made or imported was used, exported or is in store", counted),
                ("The middle price of every good is within 15% of normal", near),
                ("No price ever falls below a third of normal or passes three times normal", tame),
                ("Every price moves from 2% to 40% in a usual year", moves),
                ("Imports and exports each stay below 15% of what is made", home),
            };
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(check => check.Passed) ? 0 : 1;
        }

        private static Track[] Play(EraPack pack, ulong seed, int years)
        {
            var world = new GameWorld(seed, pack.Settings.WithoutMarket());
            var tracks = world.Goods.Goods.Select(_ => new Track()).ToArray();
            int last = world.Today.Year + years;
            while (world.Today.Year < last)
            {
                world.Tick();
                if (world.Hour != 5) continue;
                world.TakeEvents();
                bool month = world.Today.Day == 1;
                foreach (Good good in world.Goods.Goods)
                {
                    Track track = tracks[good.Index];
                    if (!month) continue;
                    double price = (double)good.RealPrice.ToDecimal();
                    if (track.Prices.Count >= 12) track.YearMoves.Add(price / track.Prices[^12] - 1);
                    track.Prices.Add(price);
                    double[] places = Enumerable.Range(0, good.Markets.Count).Select(r => (double)world.Goods.PriceIndex(good.Index, r).ToDecimal()).ToArray();
                    track.Spread.Add(places.Max() / places.Min() - 1);
                }
            }
            foreach (Good good in world.Goods.Goods)
            {
                Track track = tracks[good.Index];
                track.Made = good.TotalMade;
                track.Imported = good.TotalImported;
                track.Exported = good.TotalExported;
                track.Missing = good.Missing;
            }
            return tracks;
        }
    }
}
