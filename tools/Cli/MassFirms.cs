using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Owns private businesses in several ways, from careful to careless, and compares how that ends.</summary>
    internal static class MassFirms
    {
        internal enum Way { Manager, Owner, Builder, Borrower, Squeezer, Dreamer, Flipper, Starter }

        private sealed record Result(double Growth, int Failed, bool Balanced, string? Wrong, double Millions, string Kind);

        /// <summary>
        /// The middle of 16 games says little about growth, because one owner buys a bakery and the next a builder of homes. Whatever
        /// changes the random numbers changes who buys what, so the growth of a good owner is the middle of this many times more games.
        /// </summary>
        private const int MoreForGrowth = 10;

        public static int Run(EraPack pack, int seeds, int years)
        {
            var timer = Stopwatch.StartNew();
            Way[] ways = Environment.GetEnvironmentVariable("WAY") is string one ? new[] { Enum.Parse<Way>(one) } : Enum.GetValues<Way>();
            var results = new Result[ways.Length, seeds];
            Parallel.For(0, ways.Length * seeds, i => results[i / seeds, i % seeds] = Play(pack, (ulong)(i % seeds) + 1, years, ways[i / seeds]));
            Console.WriteLine($"{ways.Length} ways of owning, {seeds} games of {years} years each, in {timer.Elapsed.TotalSeconds:0.0} s. Yearly growth of net worth above inflation.");
            Console.WriteLine($"{"",-10}{"lowest",9}{"5%",9}{"middle",9}{"95%",9}{"highest",9}{"richest",12}{"failed",9}");
            var middle = new Dictionary<Way, double>();
            foreach (Way way in ways)
            {
                Result[] all = Enumerable.Range(0, seeds).Select(i => results[Array.IndexOf(ways, way), i]).ToArray();
                double[] growth = all.Select(item => item.Growth).Order().ToArray();
                double At(double share) => growth[(int)(share * (growth.Length - 1))];
                middle[way] = At(0.5);
                Console.WriteLine($"{way,-10}{growth[0],9:0.0%}{At(0.05),9:0.0%}{At(0.5),9:0.0%}{At(0.95),9:0.0%}{growth[^1],9:0.0%}{all.Max(item => item.Millions),10:0.0} M{all.Average(item => item.Failed),9:0.00}");
            }
            Result[] every = results.Cast<Result>().ToArray();
            foreach (string wrong in every.Where(item => item.Wrong != null).Select(item => item.Wrong!).Distinct().Take(5)) Console.WriteLine(wrong);
            foreach (IGrouping<string, Result> kind in Enumerable.Range(0, seeds).Select(i => results[ways.Length - 1, i]).GroupBy(item => item.Kind).OrderBy(group => group.Key))
                Console.WriteLine($"  started {kind.Key,-18}{kind.Select(item => item.Growth).Order().ElementAt(kind.Count() / 2),8:0.0%} a year, closed {kind.Average(item => item.Failed):0.00} times");
            Console.WriteLine();
            if (ways.Length == 1) return 0;
            int played = Array.IndexOf(ways, Way.Builder);
            var grown = new Result[seeds * MoreForGrowth];
            Parallel.For(0, grown.Length, i => grown[i] = i < seeds ? results[played, i] : Play(pack, (ulong)i + 1, years, Way.Builder));
            double good = grown.Select(item => item.Growth).Order().ElementAt((grown.Length - 1) / 2);
            every = every.Concat(grown.Skip(seeds)).ToArray();
            Console.WriteLine($"A good owner over {grown.Length} games: {good:0.0%} a year in the middle, {grown.Count(item => item.Growth < 0) * 100 / grown.Length} % of them lose, at {timer.Elapsed.TotalSeconds:0} s");
            var checks = new List<(string Name, bool Passed)>
            {
                ("Every quarter's accounts balance", every.All(item => item.Wrong == null)),
                ("Money is conserved in every game", every.All(item => item.Balanced)),
                ("Building up a business beats leaving it alone", middle[Way.Builder] > middle[Way.Manager]),
                ("Running it badly loses to running it well", middle[Way.Squeezer] < middle[Way.Owner] && middle[Way.Dreamer] < middle[Way.Owner]),
                ("Buying and selling quickly does not beat running", middle[Way.Flipper] < middle[Way.Builder] && middle[Way.Flipper] < 0.10),
                ("Middle growth of a good owner is 5% to 35% a year", good > 0.05 && good < 0.35),
            };
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(check => check.Passed) ? 0 : 1;
        }

        private static Result Play(EraPack pack, ulong seed, int years, Way way)
        {
            var world = new GameWorld(seed, pack.Settings.WithoutMarket(), new RunRules { StartingCash = Money.FromUnits(1_000_000), Surprises = false });
            double before = Real(world);
            int last = world.Today.Year + years, failed = 0;
            long number = 0;
            string? wrong = null;
            string kindTried = "";
            CommandResult Do(Command command) => world.Submit(world.Player, ++number, command);
            while (world.Today.Year < last)
            {
                world.Tick();
                foreach (GameEvent item in world.TakeEvents()) failed += item.Kind == GameEventKind.Personal && item.Message.Contains("is closed") ? 1 : 0;
                if (world.Hour != 9) continue;
                List<Firm> mine = world.Firms.Firms.Where(firm => firm.Owner == world.Player).ToList();
                foreach (Firm firm in world.Firms.Firms) wrong ??= Check(firm);
                Money cash = world.GetAccount(world.PlayerCash).Balance;
                if (mine.Count == 0 && world.Today.Day % 5 == 0 && cash > Money.FromUnits(60_000))
                {
                    if (way == Way.Starter)
                    {
                        FirmKind[] kinds = world.Firms.Settings.Kinds.Where(kind => Needs(world, kind) < cash * Fix.Ratio(85, 100)).ToArray();
                        if (kinds.Length == 0) continue;
                        FirmKind start = kinds[seed % (ulong)kinds.Length];
                        Do(new FoundFirm(start.Id, world.Goods.Settings.Regions[(int)(seed % (ulong)world.Goods.Settings.Regions.Count)].Id, "Mine", Needs(world, start), 25));
                        kindTried = start.Id;
                        continue;
                    }
                    Firm? pick = world.Firms.Firms.Where(firm => firm.IsForSale && !firm.IsAbroad && firm.Asking > cash * Fix.Ratio(1, 3) && firm.Asking < cash * Fix.Ratio(85, 100) && firm.TalksFrom <= world.Today)
                        .OrderByDescending(firm => Worth(world, firm)).FirstOrDefault();
                    if (pick == null) continue;
                    if (!Do(new BuyFirm(pick.Number, pick.Asking * Fix.Ratio(94, 100))).Accepted) continue;
                    Take(world, pick, way, Do);
                }
                foreach (Firm firm in mine) if (world.Today.Day == 8 && world.Today.Month % 3 == 2) Manage(world, firm, way, Do);
            }
            double after = Real(world);
            return new Result(Math.Pow(Math.Max(after, 1) / before, 1.0 / years) - 1, failed, world.LedgerSum() == Money.Zero, wrong, after / 1e6, kindTried);
        }

        private static Money Needs(GameWorld world, FirmKind kind)
        {
            (Money site, _, Money reserve) = world.Firms.StartCosts(kind);
            return site + reserve;
        }

        /// <summary>Yearly profit against price, as a careful buyer would compare offers.</summary>
        private static double Worth(GameWorld world, Firm firm) => (double)firm.LastYear(q => q.OperatingProfit).Cents / firm.Asking.Cents;

        private static double Real(GameWorld world) => world.NetWorthOf(world.PlayerPerson).Cents / 100.0 / (double)world.Macro.PriceLevel.ToDecimal();

        internal static string? Check(Firm firm)
        {
            for (int i = 1; i < firm.Reports.Count; i++)
            {
                FirmReport was = firm.Reports[i - 1], now = firm.Reports[i];
                if (was.Cash + now.CashChange != now.Cash) return $"{firm.Kind.Id} {now.Year} Q{now.Quarter}: cash went from {was.Cash} to {now.Cash}, not by {now.CashChange}";
                if (was.Equity + now.Profit + now.PaidIn - now.PaidOut != now.Equity) return $"{firm.Kind.Id} {now.Year} Q{now.Quarter}: the balance sheet is off by {now.Equity - was.Equity - now.Profit - now.PaidIn + now.PaidOut}";
            }
            return null;
        }

        private static void Take(GameWorld world, Firm firm, Way way, Func<Command, CommandResult> act)
        {
            if (way is Way.Owner or Way.Builder or Way.Borrower) act(new SetFirmBoss(firm.Number, 0, Math.Min(45, FirmEngine.HoursNeeded(firm))));
            if (firm.Kind.Builds && (way is Way.Owner or Way.Builder or Way.Borrower)) PayIn(world, firm, act);
            if (way is Way.Manager) act(new SetFirmPlan(firm.Number, firm.NextPlan, true));
            if (way is Way.Flipper) act(new OfferFirm(firm.Number, firm.Bought * Fix.Ratio(103, 100)));
        }

        /// <summary>
        /// Crews and materials cost money long before a client pays, so a builder only gets jobs that its own money can carry.
        /// A careful owner keeps enough to live on and leaves the rest in the business.
        /// </summary>
        private static void PayIn(GameWorld world, Firm firm, Func<Command, CommandResult> act)
        {
            Money spare = world.GetAccount(world.PlayerCash).Balance - Money.FromUnits(60_000) * world.Macro.PriceLevel;
            if (spare > Money.FromUnits(10_000)) act(new MoveFirmMoney(firm.Number, spare, true));
        }

        /// <summary>The price that leaves the most after materials and advertising, when crews have time for every customer.</summary>
        private static Fix BestPrice(FirmKind kind)
        {
            Fix each = kind.OtherMaterials + Fix.Ratio(5, 100);
            foreach (GoodShare input in kind.Inputs) each += input.Share;
            return each * kind.Elasticity / (kind.Elasticity - Fix.One);
        }

        internal static void Manage(GameWorld world, Firm firm, Way way, Func<Command, CommandResult> act)
        {
            if (firm.Reports.Count == 0) return;
            FirmPlan plan = firm.NextPlan;
            FirmReport q = firm.Reports[^1];
            Money cash = world.Firms.CashOf(firm), site = world.Firms.SiteCostNow(firm), reserve = world.Firms.DailyCosts(firm) * Fix.FromInt(30);
            switch (way)
            {
                case Way.Owner:
                case Way.Builder:
                case Way.Borrower:
                case Way.Starter:
                    if (q.Busy > Fix.Ratio(92, 100)) plan.Price += Fix.Ratio(3, 100);
                    if (q.Busy < Fix.Ratio(78, 100)) plan.Price -= Fix.Ratio(2, 100);
                    plan.Staff = way == Way.Starter ? Fix.Clamp(q.Busy * plan.Staff + Fix.Ratio(12, 100), Fix.Ratio(60, 100), Fix.One) : Fix.Ratio(95, 100);
                    plan.Marketing = Fix.Ratio(3, 100);
                    plan.Research = Fix.Ratio(2, 100);
                    bool builds = firm.Kind.Builds && way != Way.Starter;
                    if (builds)
                    {
                        // Between jobs there is less to do, so it keeps only the crews it needs, and cheaper repairs would bring little.
                        plan.Price = Fix.One;
                        plan.Staff = Fix.Clamp(q.Busy * firm.Plan.Staff + Fix.Ratio(12, 100), Fix.Ratio(60, 100), Fix.One);
                        if (way != Way.Owner) PayIn(world, firm, act);
                        cash = world.Firms.CashOf(firm);
                    }
                    if (!builds && BestPrice(firm.Kind) is Fix best && best > Fix.One)
                    {
                        // Most of each sale goes to suppliers, so full crews with cheap sales earn next to nothing.
                        plan.Price = best;
                        plan.Staff = Fix.Clamp(q.Busy * firm.Plan.Staff + Fix.Ratio(12, 100), Fix.Ratio(60, 100), Fix.One);
                    }
                    plan.Payout = way == Way.Owner ? Fix.Ratio(8, 10) : Fix.Zero;
                    act(new SetFirmPlan(firm.Number, plan, false));
                    if (firm.RunByOwner && FirmEngine.HoursNeeded(firm) > 60) act(new SetFirmBoss(firm.Number, 2, 0));
                    else if (firm.RunByOwner) act(new SetFirmBoss(firm.Number, 0, FirmEngine.HoursNeeded(firm)));
                    if (way == Way.Owner) break;
                    if (way == Way.Borrower && q.Profit > Money.Zero && firm.Opening.Count == 0)
                    {
                        Money most = world.Firms.LoanFor(firm, true).Most;
                        if (most > site) act(new BorrowForFirm(firm.Number, most, true));
                        cash = world.Firms.CashOf(firm);
                    }
                    if (builds)
                    {
                        // Money for a new crew is no longer there for jobs.
                        if (q.Busy > Fix.Ratio(85, 100) && firm.Opening.Count == 0 && cash > site + world.Firms.DailyCosts(firm) * Fix.FromInt(75)) act(new OpenFirmSites(firm.Number, 1));
                        break;
                    }
                    int count = 0;
                    while (cash > site + reserve && count < Math.Max(2, firm.Sites) - firm.Opening.Count) { cash -= site; count++; }
                    if (count > 0 && q.Busy > Fix.Ratio(78, 100) && q.Profit > Money.Zero) act(new OpenFirmSites(firm.Number, count));
                    break;
                case Way.Squeezer:
                    plan.Price = Fix.Ratio(140, 100);
                    plan.Pay = Fix.Ratio(70, 100);
                    plan.Marketing = plan.Research = Fix.Zero;
                    plan.Payout = Fix.One;
                    act(new SetFirmPlan(firm.Number, plan, false));
                    break;
                case Way.Dreamer:
                    plan.Price = Fix.Ratio(80, 100);
                    plan.Pay = Fix.Ratio(140, 100);
                    plan.Marketing = plan.Research = Fix.Ratio(12, 100);
                    act(new SetFirmPlan(firm.Number, plan, false));
                    break;
            }
        }
    }
}
