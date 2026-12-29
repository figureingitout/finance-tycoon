using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>What someone gets who buys a fund, keeps it and puts every payout back in, before tax, in games with everything that can happen.</summary>
    internal static class FundCheck
    {
        private const string Market = "whole_market_fund";

        private sealed class Held
        {
            public double Worth = 1;
            public readonly List<double> Years = new List<double>();
            public long Value, Collected, Units;
            public GameDate Next;
        }

        public static int Run(EraPack pack, int seeds, int years)
        {
            var worlds = new Dictionary<string, Held>[seeds];
            var prices = new double[seeds];
            int done = 0;
            Parallel.For(0, seeds, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, seed =>
            {
                worlds[seed] = Play(pack, (ulong)seed + 1, years, out prices[seed]);
                Console.Error.WriteLine($"{Interlocked.Increment(ref done)} of {seeds}");
            });
            Console.WriteLine($"{seeds} games of {years} years. Prices of things to buy rise by {prices.Average() - 1:P1} a year.");
            Console.WriteLine($"{"",-30}{"a year",9}{"worst game",12}{"best game",11}{"worst year",12}{"best year",11}{"down years",12}");
            double market = 0;
            foreach (FundSettings fund in pack.Settings.Assets!.Funds)
            {
                double[] yearly = worlds.Select(world => Math.Pow(world[fund.Id].Worth, 1.0 / years) - 1).ToArray();
                double[] single = worlds.SelectMany(world => world[fund.Id].Years).ToArray();
                if (fund.Id == Market) market = yearly.Average();
                Console.WriteLine($"{fund.Name,-30}{yearly.Average(),9:P1}{yearly.Min(),12:P1}{yearly.Max(),11:P1}{single.Min(),12:P1}{single.Max(),11:P1}{single.Count(year => year < 0) / (double)single.Length,12:P0}");
            }
            bool fair = market is >= 0.07 and <= 0.10;
            Console.WriteLine((fair ? "PASS  " : "FAIL  ") + $"The whole market grows 7% to 10% a year on average, with payouts put back in: {market:P1}");
            return fair ? 0 : 1;
        }

        private static Dictionary<string, Held> Play(EraPack pack, ulong seed, int years, out double inflation)
        {
            var world = new GameWorld(seed, pack.Settings, new RunRules());
            var held = world.Assets.Funds.ToDictionary(fund => fund.Settings.Id, fund => new Held { Value = fund.Value, Collected = fund.Collected, Units = fund.UnitsAtStart, Next = fund.NextPayout });
            double level = (double)world.Macro.PriceLevel.ToDecimal();
            for (int year = 0; year < years; year++)
            {
                var before = held.ToDictionary(pair => pair.Key, pair => pair.Value.Worth);
                GameDate end = world.Today.AddDays(365);
                while (world.Today < end)
                {
                    world.Tick();
                    world.TakeEvents();
                    foreach (Fund fund in world.Assets.Funds)
                    {
                        Held one = held[fund.Settings.Id];
                        double paid = fund.NextPayout == one.Next ? 0 : Math.Max(0, one.Collected - fund.Collected);
                        // Units are split when they get expensive, and put together when they get cheap.
                        one.Worth *= (fund.Value + paid) / one.Value * ((double)fund.UnitsAtStart / one.Units);
                        one.Value = fund.Value;
                        one.Collected = fund.Collected;
                        one.Units = fund.UnitsAtStart;
                        one.Next = fund.NextPayout;
                    }
                }
                foreach (KeyValuePair<string, Held> pair in held) pair.Value.Years.Add(pair.Value.Worth / before[pair.Key] - 1);
            }
            inflation = Math.Pow((double)world.Macro.PriceLevel.ToDecimal() / level, 1.0 / years);
            return held;
        }
    }
}
