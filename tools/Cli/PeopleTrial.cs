using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Tycoon.Content;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Companies;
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
            int closed = 0;
            var counted = new HashSet<string>();
            for (int i = 0; i < days * 24; i++)
            {
                timer.Restart();
                world.Tick();
                hours.Add(timer.Elapsed.TotalMilliseconds);
                if (world.Hour == 23) trades += world.Investors.TradesToday;
                if (days >= 700)
                {
                    foreach (FundNews news in world.HedgeFunds.News) if (news.Kind == FundNewsKind.Closing && counted.Add(world.HedgeFunds.NameOf(news.Fund))) closed++;
                    if (world.Hour == 23 && world.Today.Month == 12 && world.Today.Day == 31) Year(world, closed);
                }
                foreach (GameEvent item in world.TakeEvents())
                    if (days <= 120 && item.Kind == GameEventKind.CompanyNews && item.Company.Kind == CompanyNewsKind.Fund) Console.WriteLine($"{item.Date}  {item.Message}");
                foreach (FundNews news in world.HedgeFunds.News)
                    if (days <= 3) Console.WriteLine($"{world.Today} {world.HedgeFunds.NameOf(news.Fund)} {news.Kind} {(news.Listing >= 0 ? world.Companies.At(news.Listing)?.Settings.Name : "")} {news.Part.ToDecimal():0.0%}");
            }
            double week = hours.Chunk(168).Skip(1).Select(h => h.Sum()).Order().ToArray()[^2];
            hours.Sort();
            Console.WriteLine($"hour {hours[hours.Count / 2]:0.00} ms, slowest in a hundred {hours[hours.Count * 99 / 100]:0.0} ms, slowest in a thousand {hours[hours.Count - 1 - hours.Count / 1000]:0.0} ms, week {week:0} ms, trades a day {trades / days}");
            Report(world, "at the end");
            return 0;
        }

        /// <summary>One line for a year: how large the market is, what the funds have together, and the largest of them.</summary>
        private static void Year(GameWorld world, int closed)
        {
            decimal market = 0, all = 0, together = 0;
            foreach (var company in world.Companies.Companies) market += Tycoon.Sim.Markets.Exchange.Cost(world.Exchange.Listings[company.Listing].Last, company.Shares).Cents / 100_000_000_000m;
            var open = world.HedgeFunds.Funds.Where(fund => fund.IsOpen).OrderByDescending(fund => world.HedgeFunds.WorthOf(fund).Cents).ToList();
            foreach (HedgeFund fund in open) all += world.HedgeFunds.WorthOf(fund).Cents / 100_000_000_000m;
            foreach (HedgeFund fund in open) foreach (FundBet bet in fund.Bets) together += Tycoon.Sim.Markets.Exchange.Cost(world.Exchange.Listings[bet.Listing].Last, Math.Abs(world.HedgeFunds.SharesOf(fund, bet.Listing))).Cents / 100_000_000_000m;
            decimal most = 0;
            string where = "";
            foreach (var company in world.Companies.Companies)
            {
                decimal part = (decimal)world.HedgeFunds.HeldTogether(company.Listing) / company.Shares;
                if (Math.Abs(part) > Math.Abs(most)) (most, where) = (part, company.Settings.Name);
            }
            Console.WriteLine($"{world.Today.Year}  they own at most {most:0%} of {where}  market {market:0}B  funds {all:0}B in {open.Count}, bets {together:0}B, closed so far {closed}  largest " + string.Join(", ", open.Take(4).Select(fund => $"{world.HedgeFunds.WorthOf(fund).Cents / 100_000_000_000m:0}B {world.HedgeFunds.StyleOf(fund).Kind} ({fund.Dollar.ToDecimal():0.0}x since {fund.Since.Year})")));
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
                Console.WriteLine($"   {kind.Name,-20} {count,5}  worth {worth / 1_000_000,9:0.0}M  put in {put / 1_000_000,9:0.0}M  {worth / put - 1,7:0.0%}  {(double)ahead / count,5:0%} ahead  made {people.ResultOf(world.Settings.Investors.Kinds.IndexOf(kind)).InAll.ToDecimal():0.0%}");
            }
            foreach (HedgeFund fund in world.HedgeFunds.Funds)
            {
                if (!fund.IsOpen) continue;
                int up = fund.Bets.Count(bet => bet.Target > 0), down = fund.Bets.Count(bet => bet.Target < 0);
                Console.WriteLine($"   {world.HedgeFunds.NameOf(fund),-26} {world.HedgeFunds.StyleOf(fund).Kind,-30} {world.HedgeFunds.WorthOf(fund).Cents / 100_000_000_000m,8:0.00}B  a dollar is {fund.Dollar.ToDecimal():0.00}  {up} up {down} down{(fund.IsClosing ? "  closing" : "")}");
            }
        }
    }
}
