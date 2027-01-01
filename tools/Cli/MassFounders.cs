using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Rich players buy a private business, make it large enough, and take it to the stock market.</summary>
    internal static class MassFounders
    {
        private enum Style
        {
            /// <summary>Opens places of work as fast as the business allows.</summary>
            Builder = 0,

            /// <summary>Leaves the business alone and fills it with idle money.</summary>
            Stuffer = 1,

            /// <summary>Leaves the business alone with the money it needs, to show what the idle money of a stuffer adds.</summary>
            Keeper = 2,
        }

        private sealed record Game(Style Style, double Largest, double YearsNeeded, double Counted, double FirstDay, double Month, double Year, double Savings, string Why, bool Sound);

        public static int Run(EraPack pack, int seeds, int years)
        {
            var timer = Stopwatch.StartNew();
            var games = new Game[seeds * 3];
            Parallel.For(0, games.Length, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i => games[i] = Play(pack, (ulong)(i / 3) + 1, (Style)(i % 3), years));
            Console.WriteLine($"{games.Length} games of up to {years} years in {timer.Elapsed.TotalSeconds:0.0} s");
            foreach (Style style in Enum.GetValues<Style>())
            {
                Game[] mine = games.Where(g => g.Style == style).ToArray(), listed = mine.Where(g => g.FirstDay > 0).ToArray();
                Console.WriteLine($"{style,-8} went public in {listed.Length} of {mine.Length} games" + (listed.Length == 0 ? "" : $", after {listed.Average(g => g.YearsNeeded):0.0} years, counted ${listed.Average(g => g.Counted) / 1e6:0}M. Shares were worth x{listed.Average(g => g.FirstDay):0.00} of the business on the first day, x{listed.Average(g => g.Month):0.00} after a month and x{listed.Average(g => g.Year):0.00} after a year"));
                foreach (IGrouping<string, Game> why in mine.Where(g => g.Why.Length > 0).GroupBy(g => g.Why)) Console.WriteLine($"         {why.Count()} never: {why.Key}");
                Console.WriteLine($"         largest counted ${mine.Average(g => g.Largest) / 1e6:0.0}M on average, ${mine.Max(g => g.Largest) / 1e6:0.0}M at most");
            }
            Game[] all = games.Where(g => g.FirstDay > 0).ToArray();
            double Mean(Style style, Func<Game, double> pick) => all.Where(g => g.Style == style).Select(pick).DefaultIfEmpty(1).Average();
            // The same world with and without the idle money: markets move both alike, so the difference is what the money itself became.
            (Game Full, Game Bare)[] pairs = Enumerable.Range(0, seeds).Select(i => (games[i * 3 + 1], games[i * 3 + 2])).Where(p => p.Item1.FirstDay > 0 && p.Item2.FirstDay > 0).ToArray();
            double Idle(Func<Game, double> pick) => pairs.Sum(p => pick(p.Full) * p.Full.Counted - pick(p.Bare) * p.Bare.Counted) / pairs.Sum(p => p.Full.Counted - p.Bare.Counted);
            // A dollar in the bank would have earned interest for that year, so shares may too.
            double inBank = 1 + pairs.Select(p => p.Bare.Savings).DefaultIfEmpty(0).Average();
            Console.WriteLine($"In {pairs.Length} pairs of games each idle dollar was worth ${Idle(g => g.FirstDay):0.00} on the first day, ${Idle(g => g.Month):0.00} after a month and ${Idle(g => g.Year):0.00} after a year. In the bank it would be ${inBank:0.00} by then");
            var checks = new List<(string Name, bool Passed)>
            {
                ("Money and shares add up in every game", games.All(g => g.Sound)),
                ("A builder with money can take a business public", all.Count(g => g.Style == Style.Builder) > seeds / 2),
                ("Listing a business is worth something, but no jackpot", Mean(Style.Builder, g => g.Month) is > 0.95 and < 1.4),
                ("Putting idle money in is no free money", Idle(g => g.Month) < 1.03 && Idle(g => g.Year) < 1.03 * inBank),
            };
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(c => c.Passed) ? 0 : 1;
        }

        private static Game Play(EraPack pack, ulong seed, Style style, int years)
        {
            var world = new GameWorld(seed, pack.Settings, new RunRules { Surprises = false, StartingCash = Money.FromUnits(400_000_000) });
            CommandResult Do(Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);
            Do(new OpenBrokerage(Money.FromUnits(10_000)));
            void Days(int days)
            {
                for (int hour = 0; hour < days * GameClock.TicksPerDay; hour++) { world.Tick(); foreach (GameEvent _ in world.TakeEvents()) { } }
            }
            Firm? firm = null;
            while (firm == null)
            {
                Days(30);
                firm = world.Firms.Firms.Where(f => f.IsForSale && !f.IsAbroad && f.Asking > Money.FromUnits(2_000_000) && f.LastYear(q => q.Profit) > f.Asking * Fix.Ratio(8, 100)).OrderByDescending(f => f.Asking).FirstOrDefault();
            }
            Do(new BuyFirm(firm.Number, firm.Asking));
            Do(new SetFirmBoss(firm.Number, 3, 0));
            FirmPlan plan = firm.NextPlan;
            Do(new SetFirmPlan(firm.Number, plan, true));
            double largest = 0, before = 0, back = 0;
            long began = world.Today.DayNumber, end = began + years * 365;
            Company? company = null;
            while (world.Today.DayNumber < end && company == null && firm.Owner == world.Player)
            {
                Money sales = firm.LastYear(q => q.Sales), cash = world.Firms.CashOf(firm);
                Money kept = style == Style.Stuffer ? Money.Min(sales * Fix.FromInt(10), cash + world.GetAccount(world.PlayerCash).Balance) : sales;
                if (cash < kept) Do(new MoveFirmMoney(firm.Number, kept - cash, true));
                if (style == Style.Builder) Do(new OpenFirmSites(firm.Number, 1));
                largest = Math.Max(largest, world.WorthForLaunch(firm).Cents / 100.0);
                if (world.WhyNotPublic(firm) == null)
                {
                    before = world.Firms.ValueOf(firm).Cents / 100.0;
                    back = world.SpareForLaunch(firm).Cents / 100.0;
                    if (Do(new GoPublic(firm.Number, "MINE", Fix.Ratio(25, 100), 0)).Accepted)
                    {
                        while (world.LaunchOf(firm) != null) Days(1);
                        company = world.Companies.Find("own_" + firm.Number);
                    }
                }
                if (company == null) Days(10);
            }
            string why = company != null ? "" : firm.Owner != world.Player ? "The business closed" : world.WhyNotPublic(firm) is { } reason ? reason.Split(' ')[0] + " " + reason.Split(' ')[1] + " " + reason.Split(' ')[2] : "Investors did not bid enough";
            if (company == null) return new Game(style, largest, 0, 0, 0, 0, 0, 0, why, world.LedgerSum() == Money.Zero);
            double needed = (world.Today.DayNumber - began) / 365.0;
            double Shares() => (back + world.Broker.SharesOf(world.PlayerBroker!, company.Listing) * (double)world.Exchange.Listings[company.Listing].Last / 10_000) / before;
            double savings = (double)world.Macro.BaseRate.ToDecimal();
            Days(1);
            double first = Shares();
            Days(30);
            double month = Shares();
            Days(335);
            return new Game(style, largest, needed, before, first, month, Shares(), savings, "", world.LedgerSum() == Money.Zero && world.Exchange.CountShares(company.Listing) == company.Shares);
        }
    }
}
