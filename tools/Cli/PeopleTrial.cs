using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Tycoon.Content;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>How long the private investors and hedge funds take, and how they do.</summary>
    internal static class PeopleTrial
    {
        public static int Run(EraPack pack, ulong seed, int days)
        {
            var timer = Stopwatch.StartNew();
            var world = new GameWorld(seed, pack.Settings);
            Console.WriteLine($"{world.Investors.Count} investors and {world.HedgeFunds.Funds.Count} hedge funds, begins in {timer.Elapsed.TotalMilliseconds:0} ms");
            Report(world, "at the start");
            var hours = new List<double>();
            long trades = 0;
            for (int i = 0; i < days * 24; i++)
            {
                timer.Restart();
                world.Tick();
                hours.Add(timer.Elapsed.TotalMilliseconds);
                if (world.Hour == 23) trades += world.Investors.TradesToday;
                foreach (FundNews news in world.HedgeFunds.News)
                    if (days <= 120) Console.WriteLine($"{world.Today} {world.HedgeFunds.NameOf(news.Fund)} {news.Kind} {(news.Listing >= 0 ? world.Companies.At(news.Listing)?.Settings.Name : "")} {news.Part.ToDecimal():0.0%}");
                world.HedgeFunds.News.Clear();
                if (days >= 700 && world.Hour == 23 && world.Today.Month == 12 && world.Today.Day == 31) Report(world, world.Today.ToString());
            }
            double week = hours.Chunk(168).Skip(1).Select(h => h.Sum()).Order().ToArray()[^2];
            hours.Sort();
            Console.WriteLine($"hour {hours[hours.Count / 2]:0.00} ms, slowest in a hundred {hours[hours.Count * 99 / 100]:0.0} ms, slowest in a thousand {hours[hours.Count - 1 - hours.Count / 1000]:0.0} ms, week {week:0} ms, trades a day {trades / days}");
            Report(world, "at the end");
            return 0;
        }

        private static void Report(GameWorld world, string when)
        {
            Investors people = world.Investors;
            Console.WriteLine($"-- {when}: differs {people.Difference()}, gave up {people.GaveUp}");
            foreach (InvestorStyle kind in world.Settings.Investors!.Kinds)
            {
                int count = 0, ahead = 0;
                decimal worth = 0, put = 0;
                for (int i = 0; i < people.Count; i++)
                {
                    if (people.KindOf(i) != kind) continue;
                    count++;
                    Money has = people.WorthOf(i), gave = people.PutInBy(i);
                    if (has > gave) ahead++;
                    worth += has.Cents / 100m;
                    put += gave.Cents / 100m;
                }
                Console.WriteLine($"   {kind.Name,-20} {count,5}  worth {worth / 1_000_000,9:0.0}M  put in {put / 1_000_000,9:0.0}M  {worth / put - 1,7:0.0%}  {(double)ahead / count,5:0%} ahead");
            }
            foreach (HedgeFund fund in world.HedgeFunds.Funds)
            {
                if (!fund.IsOpen) continue;
                int up = fund.Bets.Count(bet => bet.Target > 0), down = fund.Bets.Count(bet => bet.Target < 0);
                Console.WriteLine($"   {world.HedgeFunds.NameOf(fund),-26} {world.HedgeFunds.StyleOf(fund).Name,-15} {world.HedgeFunds.WorthOf(fund).Cents / 100_000_000_000m,8:0.00}B  a dollar is {fund.Dollar.ToDecimal():0.00}  {up} up {down} down{(fund.IsClosing ? "  closing" : "")}");
            }
        }
    }
}
