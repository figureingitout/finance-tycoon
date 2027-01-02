using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Plays every challenge with players who try and players who do not, to see that each can be won, can be lost, and never wins itself.</summary>
    internal static class ChallengeCheck
    {
        private enum Way { Tries, TriesHarder, Waits, GivesUp }

        private sealed record Result(bool Won, ChallengeLoss Loss, int Days, Medal Medal, double Worth, string Note);

        public static int Run(EraPack pack, int seeds, int years, ChallengeInfo challenge)
        {
            Way[] ways = Enum.GetValues<Way>();
            var results = new Result[ways.Length, seeds];
            Parallel.For(0, ways.Length * seeds, i => results[i / seeds, i % seeds] = Play(pack, challenge, (ulong)(i % seeds) + 1, years, ways[i / seeds]));
            Console.WriteLine($"{challenge.Name}: {seeds} games of up to {years} years. Gold within {challenge.GoldDays / 365.0:0.0} years, silver within {challenge.SilverDays / 365.0:0.0}.");
            Console.WriteLine($"{"",-12}{"won",6}{"lost",6}{"open",6}{"fast 10%",10}{"middle",8}{"slow 10%",10}   gold/silver/bronze   net worth at the end");
            foreach (Way way in ways)
            {
                Result[] all = Enumerable.Range(0, seeds).Select(i => results[(int)way, i]).ToArray();
                double[] took = all.Where(item => item.Won).Select(item => item.Days / 365.0).Order().ToArray();
                string At(double share) => took.Length == 0 ? "-" : took[(int)(share * (took.Length - 1))].ToString("0.0");
                Console.WriteLine($"{way,-12}{took.Length,6}{all.Count(item => item.Loss != ChallengeLoss.None),6}{all.Count(item => !item.Won && item.Loss == ChallengeLoss.None),6}{At(0.1),10}{At(0.5),8}{At(0.9),10}   "
                    + $"{all.Count(item => item.Medal == Medal.Gold)}/{all.Count(item => item.Medal == Medal.Silver)}/{all.Count(item => item.Medal == Medal.Bronze)}   {all.Select(item => item.Worth).Order().ElementAt(seeds / 2):N0}  {all[0].Note}");
            }
            int Won(Way way) => Enumerable.Range(0, seeds).Count(i => results[(int)way, i].Won);
            bool fine = Math.Max(Won(Way.Tries), Won(Way.TriesHarder)) * 10 >= seeds * 7 && Won(Way.Waits) == 0 && Won(Way.GivesUp) == 0 && Enumerable.Range(0, seeds).All(i => results[(int)Way.GivesUp, i].Loss != ChallengeLoss.None);
            Console.WriteLine(fine ? "PASS  It can be won and lost, and never wins itself." : "FAIL  It should be won by most who try, never by those who wait, and lost by those who give up.");
            return fine ? 0 : 1;
        }

        private static Result Play(EraPack pack, ChallengeInfo challenge, ulong seed, int years, Way way)
        {
            var world = new GameWorld(seed, pack.Settings.WithoutMarket(), RunRules.ForChallenge(challenge.Id));
            var life = new LifePlayer(world, way == Way.Waits ? PlayStyle.Idle : PlayStyle.Skilled);
            var choices = new Random((int)seed * 31 + (int)way);
            string note = "";
            if (world.ChallengeFirm is Firm begins) note = "began: " + string.Join(" ", begins.Reports.Select(q => q.OwnProfit.Said)) + ", sales " + begins.Reports[^1].Sales.Said + ", till " + world.Firms.CashOf(begins).Said + ", loan " + begins.Debt.Said;
            CommandResult Do(Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);
            while (!world.Goal.IsDone && world.Today.Year < world.Started.Year + years)
            {
                world.Tick();
                life.Act();
                if (world.Hour != 9) continue;
                world.TakeEvents();
                if (way == Way.GivesUp && world.Today.DayNumber - world.Started.DayNumber == 40)
                {
                    if (world.ChallengeFirm is Firm firm) Do(new CloseFirm(firm.Number));
                    else if (challenge.Goal == ChallengeGoal.ClearDebt) Do(new FileBankruptcy());
                    else return new Result(false, ChallengeLoss.Bankrupt, 0, Medal.None, 0, "nothing to give up");
                }
                if (way != Way.Tries && way != Way.TriesHarder) continue;
                switch (challenge.Goal)
                {
                    case ChallengeGoal.ClearDebt: PayOff(world, way, Do); break;
                    case ChallengeGoal.TurnAround: if (world.ChallengeFirm is Firm firm) Mend(world, firm, way, Do); break;
                    default: Invest(world, choices, way, Do); break;
                }
            }
            if (world.LedgerSum() != Money.Zero) throw new InvalidOperationException("Money does not add up.");
            if (world.ChallengeFirm is Firm ends && seed == 1) note += " | " + string.Join(" ", ends.Reports.TakeLast(12).Select(q => q.OwnProfit.Said)) + ", loan " + ends.Debt.Said;
            return new Result(world.Goal.IsDone && world.Goal.Loss == ChallengeLoss.None, world.Goal.Loss, (int)(world.Goal.DoneOn.DayNumber - world.Started.DayNumber), world.Goal.Medal, world.NetWorthOf(world.PlayerPerson).Cents / 100.0, note);
        }

        private static Money Spare(GameWorld world, int months) => world.GetAccount(world.PlayerCash).Balance - world.Life.MonthlySpending(world.PlayerPerson) * Fix.FromInt(months);

        private static void PayOff(GameWorld world, Way way, Func<Command, CommandResult> act)
        {
            if (world.Today.Day != 3 || !(world.ChallengeDebt is { } debt)) return;
            Money spare = Spare(world, 2);

            // The one pays as it goes, the other leaves the cheap debt alone until it can pay it all.
            if (way == Way.Tries ? spare > Money.FromUnits(500) : spare > debt.Balance) act(new PayDebt(debt.Number, spare));
        }

        private static void Mend(GameWorld world, Firm firm, Way way, Func<Command, CommandResult> act)
        {
            if (way == Way.Tries)
            {
                // Says yes to whatever the manager suggests, and puts in what the business needs to get through.
                if (firm.HasIdea && !firm.IdeaSite) act(new AnswerFirmIdea(firm.Number, true));
            }
            else
            {
                if (firm.RunByOwner == false && world.Today.DayNumber - world.Started.DayNumber < 5) act(new SetFirmBoss(firm.Number, 2, 0));
                bool first = world.Today.DayNumber - world.Started.DayNumber == 3, quarter = world.Today.Day == 8 && world.Today.Month % 3 == 2;
                if (first || quarter)
                {
                    FirmPlan plan = firm.NextPlan;
                    FirmReport q = firm.Reports[^1];
                    plan.Price = Fix.Ratio(firm.Quality < Fix.Ratio(95, 100) ? 97 : 102, 100);
                    plan.Staff = Fix.Clamp(q.Busy * firm.Plan.Staff + Fix.Ratio(14, 100), Fix.Ratio(70, 100), Fix.One);
                    plan.Pay = Fix.Ratio(firm.Morale < Fix.Ratio(95, 100) ? 104 : 100, 100);
                    plan.Research = Fix.Ratio(25, 1_000);
                    plan.Marketing = Fix.Ratio(4, 100);
                    plan.Payout = Fix.Zero;
                    act(new SetFirmPlan(firm.Number, plan, false));
                }
            }
            if (firm.Bills > Money.Zero || world.Firms.CashOf(firm) < world.Firms.DailyCosts(firm) * Fix.FromInt(10))
            {
                Money spare = Spare(world, 1);
                if (spare > Money.FromUnits(1_000)) act(new MoveFirmMoney(firm.Number, spare, true));
            }
            if (world.Today.Day != 5) return;
            Money over = world.Firms.CashOf(firm) - world.Firms.DailyCosts(firm) * Fix.FromInt(30);
            if (over > Money.FromUnits(1_000) && firm.Debt > Money.Zero && firm.Reports[^1].OwnProfit > Money.Zero) act(new RepayFirmLoan(firm.Number, over));
        }

        private static void Invest(GameWorld world, Random choices, Way way, Func<Command, CommandResult> act)
        {
            if (world.Today.Day != 2) return;
            Estate estate = world.Estate;
            List<Holding> mine = estate.Holdings.Where(lot => lot.Owner == world.Player).ToList();
            Money kept = world.Life.MonthlySpending(world.PlayerPerson) * Fix.FromInt(2), cash = world.GetAccount(world.PlayerCash).Balance;
            foreach (Holding lot in mine) foreach (Job job in world.JobsOn(lot.Lot)) kept += Money.Max(job.Price, world.Firms.UsualPrice(job)) - job.Paid;
            foreach (Holding lot in mine)
            {
                if (way == Way.TriesHarder && lot.Building >= 0)
                {
                    foreach (Job job in world.JobsOn(lot.Lot)) if (job.State == JobState.Choosing) act(new ChooseBuilder(lot.Lot, Enumerable.Range(0, job.Bids.Count).OrderBy(i => job.Bids[i].Price.Cents).First(), job.Number));
                    if (MassLandlords.BestUpgrade(world, lot, cash - kept) is (JobWork work, int goal)) act(new UpgradeLot(lot.Lot, work, goal));
                }
                if (!lot.Letting && lot.Building >= 0) act(new SetLetting(lot.Lot, true, Fix.One, Care.Full, true));
            }
            cash = world.GetAccount(world.PlayerCash).Balance;
            if (cash - kept < Money.FromUnits(20_000)) return;
            Holding? best = null;
            double score = 0;
            for (int i = 0; i < 8; i++)
            {
                foreach (Lot ground in estate.Lots.In(choices.Next(estate.Map.HomeNeighborhoods)))
                {
                    Holding lot = estate.Of(ground);
                    if (lot.Owner != null || lot.Building < 0 || estate.AuctionOf(lot.Lot) != null) continue;
                    Listing sign = estate.ListingOf(lot);
                    if (!sign.ForSale || sign.Asking * Fix.Ratio(28, 100) > cash - kept) continue;
                    double value = estate.ValueOf(lot).Cents, asked = sign.Asking.Cents;
                    double left = (estate.FullRent(lot) * (Fix.One - estate.EmptyAt(lot, Fix.One)) - estate.MonthlyKeep(lot) - estate.MonthlyTax(lot)).Cents * 12.0;
                    double mark = left / asked + (value / asked - 1) * 0.3;
                    if (mark <= score) continue;
                    score = mark;
                    best = lot;
                }
            }
            if (best == null) return;
            Money offer = Estate.Rounded(estate.ListingOf(best).Asking * Fix.Ratio(95, 100));
            for (int attempt = 0; attempt < 2; attempt++)
            {
                Tycoon.Sim.Life.CreditOffer loan = world.MortgageFor(world.PlayerPerson, best, offer, 30, false);
                Money borrow = loan.Approved ? Money.Min(loan.Most, offer) : Money.Zero;
                if (offer * Fix.Ratio(104, 100) - borrow > cash - kept) break;
                act(new BuyLot(best.Lot, offer, borrow, 30, false));
                if (estate.Find(best.Lot)!.Owner != null) break;
                offer = estate.PriceNow(estate.ListingOf(best));
            }
        }
    }
}
