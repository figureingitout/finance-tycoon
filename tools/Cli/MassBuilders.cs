using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Runs construction companies and orders buildings in several ways, to see that prices, time and materials matter.</summary>
    internal static class MassBuilders
    {
        private enum Way { NoJobs, Cheap, Usual, Dear, Contractor, Developer, OwnCrews }

        private sealed record Result(double Growth, int Won, int Lost, int Finished, int Late, int Failed, int Built, double Busy, bool Balanced, string? Wrong);

        public static int Run(EraPack pack, int seeds, int years)
        {
            Way[] ways = Enum.GetValues<Way>();
            var results = new Result[ways.Length, seeds];
            Parallel.For(0, ways.Length * seeds, i => results[i / seeds, i % seeds] = Play(pack, (ulong)(i % seeds) + 1, years, ways[i / seeds]));
            Console.WriteLine($"{seeds} games of {years} years for each way. Yearly growth of net worth after inflation.");
            Console.WriteLine($"{"",-12}{"5%",9}{"middle",9}{"95%",9}{"won",8}{"lost",8}{"finished",10}{"late",7}{"closed",8}{"built",7}{"busy",7}");
            var middle = new Dictionary<Way, double>();
            foreach (Way way in ways)
            {
                Result[] all = Enumerable.Range(0, seeds).Select(i => results[(int)way, i]).ToArray();
                double[] growth = all.Select(item => item.Growth).Order().ToArray();
                double At(double share) => growth[(int)(share * (growth.Length - 1))];
                middle[way] = At(0.5);
                Console.WriteLine($"{way,-12}{At(0.05),9:0.0%}{At(0.5),9:0.0%}{At(0.95),9:0.0%}{all.Average(x => x.Won),8:0.0}{all.Average(x => x.Lost),8:0.0}{all.Average(x => x.Finished),10:0.0}{all.Average(x => x.Late),7:0.0}{all.Average(x => x.Failed),8:0.00}{all.Average(x => x.Built),7:0.0}{all.Average(x => x.Busy),7:0%}");
            }
            Result[] every = results.Cast<Result>().ToArray();
            foreach (string wrong in every.Where(item => item.Wrong != null).Select(item => item.Wrong!).Distinct().Take(5)) Console.WriteLine(wrong);
            var checks = new List<(string Name, bool Passed)>
            {
                ("Every quarter's accounts balance", every.All(item => item.Wrong == null)),
                ("Money is conserved in every game", every.All(item => item.Balanced)),
                ("Jobs pay better than small repairs alone", middle[Way.Usual] > middle[Way.NoJobs]),
                ("A usual price beats working for nothing and asking too much", middle[Way.Usual] > middle[Way.Cheap] && middle[Way.Usual] > middle[Way.Dear]),
                ("Building on own land earns more than it costs, and is no free money", middle[Way.Developer] > 0.01 && middle[Way.Developer] < 0.30),
                ("A good builder grows 5% to 40% a year", middle[Way.Usual] > 0.05 && middle[Way.Usual] < 0.40 && middle[Way.OwnCrews] < 0.40),
            };
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(check => check.Passed) ? 0 : 1;
        }

        private static double Real(GameWorld world) => world.NetWorthOf(world.PlayerPerson).Cents / 100.0 / (double)world.Macro.PriceLevel.ToDecimal();

        private static Result Play(EraPack pack, ulong seed, int years, Way way)
        {
            int start = way == Way.Contractor ? 12_000_000 : 2_000_000;
            var world = new GameWorld(seed, pack.Settings.WithoutMarket(), new RunRules { StartingCash = Money.FromUnits(start), Surprises = false });
            var choices = new Random((int)seed * 17 + (int)way);
            double before = Real(world), busy = 0;
            int last = world.Today.Year + years, won = 0, lost = 0, finished = 0, late = 0, failed = 0, built = 0, quarters = 0;
            long number = 0;
            string? wrong = null;
            bool builds = way != Way.Developer, develops = way is Way.Developer or Way.OwnCrews;
            CommandResult Do(Command command) => world.Submit(world.Player, ++number, command);
            Money Cash() => world.GetAccount(world.PlayerCash).Balance;
            while (world.Today.Year < last)
            {
                world.Tick();
                foreach (GameEvent item in world.TakeEvents())
                {
                    if (item.Kind != GameEventKind.Personal) continue;
                    won += item.Message.Contains("won a job") ? 1 : 0;
                    lost += item.Message.Contains("did not get this job") ? 1 : 0;
                    finished += item.Message.Contains("finished a job") ? 1 : 0;
                    late += item.Message.Contains("finished a job") && item.Message.Contains("late:") ? 1 : 0;
                    failed += item.Message.Contains("is closed. ") ? 1 : 0;
                    built += item.Message.Contains(" is finished. You paid") ? 1 : 0;
                }
                if (world.Hour != 9) continue;
                Firm? firm = world.Firms.Firms.FirstOrDefault(x => x.Owner == world.Player);
                if (firm != null) wrong ??= MassFirms.Check(firm);
                if (builds && firm == null && failed < 3 && world.Today.Day == 3)
                {
                    FirmKind kind = world.Firms.Settings.Find(way == Way.Contractor ? "contractor" : "home_builder")!;
                    (Money site, Money papers, Money reserve) = world.Firms.StartCosts(kind);
                    Money put = Money.Max(site + reserve, (Cash() - papers) * Fix.Ratio(way == Way.OwnCrews ? 40 : 80, 100));
                    if (put + papers > Cash() || !Do(new FoundFirm(kind.Id, world.Goods.Settings.Regions[(int)(seed % 4)].Id, "Mine", put, 30)).Accepted) continue;
                    firm = world.Firms.Firms.First(x => x.Owner == world.Player);
                    Do(new SetJobMargin(firm.Number, way == Way.NoJobs ? -Fix.One : way == Way.Cheap ? Fix.Zero : way == Way.Dear ? Fix.Ratio(20, 100) : Fix.Ratio(8, 100)));
                }
                if (firm != null && world.Today.Day == 8 && world.Today.Month % 3 == 2 && firm.Reports.Count > 0)
                {
                    FirmReport q = firm.Reports[^1];
                    busy += (double)q.Busy.ToDecimal();
                    quarters++;
                    FirmPlan plan = firm.NextPlan;
                    plan.Staff = Fix.Clamp(q.Busy * plan.Staff + Fix.Ratio(12, 100), Fix.Ratio(60, 100), Fix.One);
                    plan.Payout = Fix.Zero;
                    Do(new SetFirmPlan(firm.Number, plan, false));
                    if (FirmEngine.HoursNeeded(firm) <= 45) Do(new SetFirmBoss(firm.Number, 0, FirmEngine.HoursNeeded(firm)));
                    else if (firm.RunByOwner) Do(new SetFirmBoss(firm.Number, 2, 0));
                    Money site = world.Firms.SiteCostNow(firm.Kind), reserve = world.Firms.DailyCosts(firm) * Fix.FromInt(75);
                    if (q.Busy > Fix.Ratio(85, 100) && world.Firms.CashOf(firm) > site + reserve && firm.Opening.Count == 0) Do(new OpenFirmSites(firm.Number, 1));
                }
                if (develops && world.Today.Day == 5) Develop(world, choices, firm, Do, Cash);
            }
            return new Result(Math.Pow(Math.Max(Real(world), 1) / before, 1.0 / years) - 1, won, lost, finished, late, failed, built, quarters == 0 ? 0 : busy / quarters, world.LedgerSum() == Money.Zero, wrong);
        }

        /// <summary>Buys land, has the building with the best return put up, and sells it.</summary>
        private static void Develop(GameWorld world, Random choices, Firm? firm, Func<Command, CommandResult> act, Func<Money> cash)
        {
            Estate estate = world.Estate;
            Money busy = Money.Zero;
            foreach (Holding lot in estate.Holdings.Where(x => x.Owner == world.Player).ToList())
            {
                Job? job = world.JobOn(lot.Lot);
                if (job != null) busy += Money.Max(job.Price, world.Firms.UsualPrice(job)) - job.Paid;
                if (job?.State == JobState.Choosing)
                {
                    int best = Enumerable.Range(0, job.Bids.Count).OrderBy(i => job.Bids[i].Price.Cents / (0.7 + 0.3 * (double)job.Bids[i].Standing.ToDecimal())).First();
                    act(new ChooseBuilder(lot.Lot, best));
                }
                else if (job == null && lot.Building >= 0) act(new SellLot(lot.Lot, Estate.Rounded(estate.ValueOf(lot) * Fix.Ratio(99, 100))));
            }
            Money free = cash() - busy - Money.FromUnits(60_000);
            Holding? pick = null;
            int plan = -1;
            double score = 0.10;
            for (int i = 0; i < 12; i++)
            {
                int place = choices.Next(estate.Map.Neighborhoods.Count);
                if (firm != null && estate.Map.Cities[estate.Map.Neighborhoods[place].City].Region != firm.Region) continue;
                foreach (Lot ground in estate.Lots.In(place))
                {
                    Holding lot = estate.Of(ground);
                    if (lot.Owner != null || lot.Building >= 0 || estate.AuctionOf(lot.Lot) != null || world.JobOn(lot.Lot) != null) continue;
                    Listing sign = estate.ListingOf(lot);
                    if (!sign.ForSale) continue;
                    for (int kind = 0; kind < estate.Map.Buildings.Count; kind++)
                    {
                        if (!estate.MayBuild(ground, kind)) continue;
                        Money cost = world.BuildPrice(lot, kind) + sign.Asking * Fix.Ratio(102, 100);
                        if (cost * Fix.Ratio(110, 100) > free) continue;
                        double worth = estate.Market.Of(place, estate.Map.Buildings[kind].Use).Price.Raw / 1e9 * estate.Map.Buildings[kind].Area * 100 * 0.93;
                        double gain = worth / cost.Cents - 1;
                        if (gain <= score) continue;
                        score = gain;
                        pick = lot;
                        plan = kind;
                    }
                }
            }
            if (pick == null) return;
            act(new BuyLot(pick.Lot, estate.ListingOf(pick).Asking, Money.Zero, 0, false));
            act(new OrderBuilding(pick.Lot, plan));
        }
    }
}
