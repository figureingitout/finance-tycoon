using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Follows every listed company for many years with nobody at the controls: who grows, who fails and who joins.</summary>
    internal static class MassCompanies
    {
        private sealed class Life
        {
            public string Id = "";
            public bool Small, Began;
            public double Years, Multiple = 1, WorstCase = 1;
            public CompanyState State;
            public int Weak, FailedWhenWeak;
        }

        private sealed record Game(List<Life> Lives, int Listed, bool Sound);

        public static int Run(EraPack pack, int seeds, int years, int first)
        {
            var timer = Stopwatch.StartNew();
            var games = new Game[seeds];
            Parallel.For(0, seeds, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i => games[i] = Play(pack, (ulong)(first + i), years));
            Console.WriteLine($"{seeds} games of {years} years in {timer.Elapsed.TotalSeconds:0.0} s");
            List<Life> all = games.SelectMany(g => g.Lives).ToList();
            foreach (IGrouping<string, Life> group in all.Where(l => l.Small && l.Began).GroupBy(l => l.Id))
            {
                Life[] lives = group.ToArray();
                double[] ends = lives.Select(l => l.Multiple).Order().ToArray();
                Console.WriteLine($"{group.Key,-16} failed {lives.Count(l => l.State == CompanyState.Failed),3}  bought {lives.Count(l => l.State == CompanyState.Bought),3}  "
                    + $"share price x{ends[0]:0.00} to x{ends[ends.Length / 2]:0.00} to x{ends[^1]:0.0}, mean x{ends.Average():0.00}");
            }
            foreach (bool small in new[] { true, false })
            {
                Life[] lives = all.Where(l => l.Small == small).ToArray();
                double lived = Math.Max(0.01, lives.Sum(l => l.Years));
                Console.WriteLine($"{(small ? "Small" : "Large")} companies: {lives.Count(l => l.State == CompanyState.Failed) / lived:P2} fail a year, {lives.Count(l => l.State == CompanyState.Bought) / lived:P2} are bought, "
                    + $"{lives.Count(l => !l.Began) / (double)seeds / years:0.0} join a year, failing within a year of the weakest rating {lives.Sum(l => l.FailedWhenWeak) / (double)Math.Max(1, lives.Sum(l => l.Weak)):P0} of {lives.Sum(l => l.Weak)}, "
                    + $"mean yearly price change {Math.Pow(lives.Where(l => l.Began).Average(l => l.Multiple), 1.0 / years) - 1:P1}");
            }
            Console.WriteLine($"Listed at the end: {games.Min(g => g.Listed)} to {games.Max(g => g.Listed)}, middle {games.Select(g => g.Listed).Order().ElementAt(seeds / 2)}");
            var checks = new List<(string Name, bool Passed)>
            {
                ("Money, shares and company books add up in every game", games.All(g => g.Sound)),
            };
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(c => c.Passed) ? 0 : 1;
        }

        private static Game Play(EraPack pack, ulong seed, int years)
        {
            var world = new GameWorld(seed, pack.Settings, new RunRules { Surprises = false });
            var lives = new Dictionary<int, Life>();
            var start = new Dictionary<int, double>();
            var weakSince = new Dictionary<int, long>();
            bool sound = true;
            void Meet(Company c, bool began)
            {
                lives[c.Listing] = new Life { Id = c.Settings.Id, Began = began, Small = Worth(world, c) < 2e9 * (double)world.Macro.PriceLevel.ToDecimal() };
                start[c.Listing] = world.Exchange.Listings[c.Listing].Last;
            }
            foreach (Company c in world.Companies.Companies) Meet(c, true);
            long end = years * 365L * GameClock.TicksPerDay;
            while (world.CurrentTick < end)
            {
                world.Tick();
                foreach (GameEvent item in world.TakeEvents())
                {
                    if (item.Kind != GameEventKind.CompanyNews) continue;
                    int at = item.Company.Listing;
                    if (item.Company.Kind == CompanyNewsKind.Split) start[at] /= (double)item.Company.Size.ToDecimal();
                    if (item.Company.Kind == CompanyNewsKind.Merged) start[at] *= (double)item.Company.Size.ToDecimal();
                }
                if (world.Hour != GameClock.MarketCloseHour || world.Today.IsWeekend) continue;
                foreach (Company c in world.Companies.Companies)
                {
                    if (!lives.ContainsKey(c.Listing)) Meet(c, false);
                    Life life = lives[c.Listing];
                    life.Years += 7 / 5.0 / 365;
                    life.Multiple = (double)world.Exchange.Listings[c.Listing].Last / start[c.Listing];
                    if (c.Rating >= CreditRating.CCC && weakSince.TryAdd(c.Listing, world.Today.DayNumber)) life.Weak++;
                    if (c.Rating < CreditRating.CCC) weakSince.Remove(c.Listing);
                }
                int one = (int)world.Today.DayNumber % world.Exchange.Listings.Count;
                sound &= world.Exchange.CountShares(one) == world.Exchange.Listings[one].Shares;
                if (world.Companies.At(one) is Company any) sound &= any.Shares == world.Exchange.Listings[one].Shares && any.Statements.All(s => s.Equity == s.Assets - s.Debt);
            }
            foreach (Company c in world.Companies.Gone)
            {
                Life life = lives[c.Listing];
                life.State = c.State;
                if (c.State == CompanyState.Failed) life.Multiple = 0;
                if (c.State == CompanyState.Failed && weakSince.TryGetValue(c.Listing, out long since) && c.Ends.DayNumber - since < 380) life.FailedWhenWeak++;
            }
            sound &= world.LedgerSum() == Money.Zero;
            return new Game(lives.Values.ToList(), world.Companies.Companies.Count, sound);
        }

        private static double Worth(GameWorld world, Company c) => (double)world.Exchange.Listings[c.Listing].Last * c.Shares / 10_000;
    }
}
