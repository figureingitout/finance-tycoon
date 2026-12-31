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
    /// <summary>Lets five kinds of landlord play for years, to see that care pays and that nothing is free money.</summary>
    internal static class MassLandlords
    {
        private const long OneMillion = 1_000_000, TwentyMillion = 20_000_000;
        private const int Office = 5;
        private static readonly string[] Styles = { "Careless", "Careful", "Flipper", "Auctions", "Upgrader", "Office" };

        public static int Run(EraPack pack, int seeds, int years)
        {
            var ends = new double[Styles.Length, seeds];
            var worst = new double[Styles.Length, seeds];
            var lots = new int[Styles.Length, seeds];
            Parallel.For(0, seeds * Styles.Length, i => Play(pack, i / Styles.Length, i % Styles.Length, years, ends, worst, lots));
            Console.WriteLine($"{seeds} games of {years} years for each style, starting with ${OneMillion:N0}, or ${TwentyMillion:N0} for the one with an office. Yearly growth of net worth after inflation.");
            Console.WriteLine($"{"Style",-12}{"5%",10}{"Middle",10}{"95%",10}{"Worst fall",12}{"Lots",8}{"Broke",8}");
            var middle = new double[Styles.Length];
            for (int s = 0; s < Styles.Length; s++)
            {
                double[] all = Enumerable.Range(0, seeds).Select(i => ends[s, i]).Order().ToArray(), fall = Enumerable.Range(0, seeds).Select(i => worst[s, i]).Order().ToArray();
                middle[s] = all[seeds / 2];
                Console.WriteLine($"{Styles[s],-12}{all[seeds / 20],10:0.0%}{middle[s],10:0.0%}{all[seeds * 95 / 100],10:0.0%}{fall[seeds / 2],12:0%}{Enumerable.Range(0, seeds).Average(i => lots[s, i]),8:0.0}{all.Count(x => x < -0.15),8}");
            }
            bool good = middle[1] > middle[0] && middle[1] > 0.02 && middle[4] > middle[1] - 0.005 && middle.Max() < 0.30;
            Console.WriteLine(good ? "Property pays for care and for upgrades in the right places, and is no free money." : "PROBLEM: the styles do not come out as they should.");
            return good ? 0 : 1;
        }

        private static void Play(EraPack pack, int seed, int style, int years, double[,] ends, double[,] worst, int[,] lots)
        {
            WorldSettings settings = pack.Settings.WithoutMarket();
            long StartMoney = style == Office ? TwentyMillion : OneMillion;
            var world = new GameWorld((ulong)seed + 1, settings, new RunRules { StartingCash = Money.FromUnits(StartMoney), Surprises = false });
            var choices = new Random(seed * 31 + style);
            Estate estate = world.Estate;
            long number = 0;
            double top = StartMoney, first = (double)world.Macro.PriceLevel.Raw;
            CommandCode Do(Command command) => world.Submit(world.Player, ++number, command).Code;
            Money Cash() => world.GetAccount(world.PlayerCash).Balance;
            GameDate last = world.Today;
            string state = settings.Map!.StateOf(world.PlayerPerson.City).Id;
            if (style == Office)
            {
                Do(new OpenOffice(settings.Map.Cities[world.PlayerPerson.City].Id, -1));
                Do(new StaffOffice(state, OfficeJob.Scout, 3));
                Do(new StaffOffice(state, OfficeJob.DealMaker, 3));
            }
            Do(new ChooseLiving("housing", "studio"));
            while (world.Today.Year < settings.Start.Year + years)
            {
                world.Tick();
                if (world.Today == last) continue;
                last = world.Today;
                world.TakeEvents();
                if (last.Day != 2) continue;
                double worth = world.NetWorthOf(world.PlayerPerson).Cents / 100.0 / (world.Macro.PriceLevel.Raw / first);
                top = Math.Max(top, worth);
                worst[style, seed] = Math.Max(worst[style, seed], 1 - worth / top);
                List<Holding> mine = estate.Holdings.Where(x => x.Owner == world.Player).ToList();
                lots[style, seed] = Math.Max(lots[style, seed], mine.Count);
                foreach (Holding lot in mine)
                {
                    if (style == 4 && lot.Building >= 0)
                    {
                        // Looks after its buildings like the careful one, and makes them nicer where that pays.
                        List<Job> jobs = world.JobsOn(lot.Lot);
                        foreach (Job job in jobs)
                        {
                            if (job.State == JobState.Choosing) Do(new ChooseBuilder(lot.Lot, Enumerable.Range(0, job.Bids.Count).OrderBy(i => job.Bids[i].Price.Cents).First(), job.Number));
                        }
                        Money bound = Money.Zero;
                        foreach (Job job in jobs) bound += Money.Max(job.Price, world.Firms.UsualPrice(job)) - job.Paid;
                        if (BestUpgrade(world, lot, Cash() - bound - Money.FromUnits(40_000)) is (JobWork work, int goal)) Do(new UpgradeLot(lot.Lot, work, goal));
                    }
                    if (style is 2 or 3 or Office && lot.Asking <= Money.Zero) Do(new SellLot(lot.Lot, Estate.Rounded(estate.ValueOf(lot) * Fix.Ratio(99, 100))));
                    else if (style is 2 or 3 or Office && last.Month % 3 == 0) Do(new SellLot(lot.Lot, Estate.Rounded(estate.ValueOf(lot) * Fix.Ratio(97, 100))));
                    if (style is 1 or 4 && !lot.Letting && lot.Building >= 0) Do(new SetLetting(lot.Lot, true, Fix.One, Care.Full, true));
                    if (style == 0 && !lot.Letting && lot.Building >= 0) Do(new SetLetting(lot.Lot, true, Fix.Ratio(110, 100), Care.None, true));
                }
                Money cash = Cash(), kept = Money.FromUnits(60_000);
                foreach (Holding lot in mine)
                {
                    foreach (Job job in world.JobsOn(lot.Lot)) kept += Money.Max(job.Price, world.Firms.UsualPrice(job)) - job.Paid;
                }
                if (cash <= kept) continue;
                if (style == Office)
                {
                    // Buys everything the scout finds with as much borrowed money as a bank gives, and sells it again.
                    foreach (ScoutFind find in world.Offices.Count == 0 ? new List<ScoutFind>() : world.FindsOf(world.Offices[0]))
                    {
                        Tycoon.Sim.Life.CreditOffer loan = world.MortgageFor(world.PlayerPerson, find.Lot, find.Try, 30, false);
                        Money borrow = loan.Approved ? Money.Min(loan.Most, find.Try) : Money.Zero;
                        if (find.Try * Fix.Ratio(104, 100) - borrow < Cash() - kept - Money.FromUnits(200_000)) Do(new BuyLot(find.Lot.Lot, find.Try, borrow, 30, false));
                    }
                    continue;
                }
                if (style == 3)
                {
                    // Flies to the state with the most lots it can pay for, and bids there.
                    Money free = cash - kept;
                    bool Fits(Auction auction) => estate.Find(auction.Lot)!.Owner == null && auction.Start * Fix.Ratio(103, 100) < free;
                    var goal = estate.Auctions.Where(Fits).GroupBy(auction => settings.Map.Cities[estate.CityOf(auction.Lot)].State).OrderByDescending(group => group.Count()).ThenBy(group => group.Key).FirstOrDefault();
                    if (goal == null) continue;
                    int city = estate.CityOf(goal.First().Lot);
                    if (!world.IsInStateOf(world.PlayerPerson, city))
                    {
                        Do(new TakeTrip(settings.Map.Cities[city].Id, Tycoon.Sim.Life.TripWay.Fly, 1));
                        for (int hour = 0; hour < 24 && !world.IsInStateOf(world.PlayerPerson, city); hour++) world.Tick();
                    }
                    foreach (Auction auction in estate.Auctions)
                    {
                        Holding lot = estate.Find(auction.Lot)!;
                        Money most = Estate.Rounded(estate.ValueOf(lot) * Fix.Ratio(86, 100));
                        if (lot.Owner == null && most >= auction.Start && most * Fix.Ratio(103, 100) < cash - kept) Do(new BidAtAuction(auction.Lot, most));
                    }
                    continue;
                }

                // Looks around in eight neighborhoods a month.
                Holding? best = null;
                double score = 0;
                for (int i = 0; i < 8; i++)
                {
                    foreach (Lot ground in estate.Lots.In(choices.Next(estate.Map.Neighborhoods.Count)))
                    {
                        Holding lot = estate.Of(ground);
                        if (lot.Owner != null || lot.Building < 0 || estate.AuctionOf(lot.Lot) != null) continue;
                        Listing sign = estate.ListingOf(lot);
                        if (!sign.ForSale || sign.Asking * Fix.Ratio(30, 100) > cash - kept) continue;
                        double value = estate.ValueOf(lot).Cents, asked = sign.Asking.Cents;
                        double left = (estate.FullRent(lot) * (Fix.One - estate.EmptyAt(lot, Fix.One)) - estate.MonthlyKeep(lot) - estate.MonthlyTax(lot)).Cents * 12.0;
                        double mark = style == 0 ? choices.NextDouble() + 0.01 : style is 1 or 4 ? left / asked + (value / asked - 1) * 0.3 : value / asked - 0.97;
                        if (mark <= score) continue;
                        score = mark;
                        best = lot;
                    }
                }
                if (best == null) continue;
                Listing found = estate.ListingOf(best);
                Money offer = style == 0 ? found.Asking : Estate.Rounded(found.Asking * Fix.Ratio(95, 100));
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    Tycoon.Sim.Life.CreditOffer loan = world.MortgageFor(world.PlayerPerson, best, offer, 30, false);
                    Money borrow = loan.Approved ? Money.Min(loan.Most, offer) : Money.Zero;
                    if (style is 1 or 4) borrow = Money.Min(borrow, offer * Fix.Ratio(60, 100));
                    if (offer * Fix.Ratio(104, 100) - borrow > cash - kept) break;
                    Do(new BuyLot(best.Lot, offer, borrow, 30, false));
                    if (estate.Find(best.Lot)!.Owner != null) break;
                    offer = estate.PriceNow(estate.ListingOf(best));
                }
            }
            double end = Math.Max(1, world.NetWorthOf(world.PlayerPerson).Cents / 100.0 / (world.Macro.PriceLevel.Raw / first));
            ends[style, seed] = Math.Pow(end / StartMoney, 1.0 / years) - 1;
            if (world.LedgerSum() != Money.Zero) throw new InvalidOperationException("Money does not add up.");
        }

        /// <summary>The finish, the floors or the thing to add that brings the most above its cost and a good rent for it, or nothing.</summary>
        private static (JobWork, int)? BestUpgrade(GameWorld world, Holding lot, Money free)
        {
            Estate estate = world.Estate;
            (JobWork, int)? best = null;
            Money most = Money.Zero;
            Holding now = Estate.Plain(lot);
            void Look(JobWork work, int goal, Money cost, Holding then)
            {
                if (world.IsPlanned(lot, work, goal)) return;
                Money above = estate.ValueOf(then) - estate.ValueOf(now) - cost, year = (estate.FullRent(then) - estate.FullRent(now) - estate.MonthlyKeep(then) + estate.MonthlyKeep(now)) * Fix.FromInt(12);
                if (cost * Fix.Ratio(115, 100) > free || above <= most || year < cost * Fix.Ratio(7, 100)) return;
                most = above;
                best = (work, goal);
            }
            for (int finish = Estate.FinishOf(lot) + 1; finish < Estate.Finishes; finish++)
            {
                Holding then = Estate.Plain(lot);
                estate.Improve(then, finish, Fix.One, Fix.One);
                Look(JobWork.Renovation, finish, world.RenovationPrice(lot, finish), then);
            }
            for (int floors = 1; floors <= estate.FloorsLeft(lot); floors++)
            {
                Holding then = Estate.Plain(lot);
                estate.RaiseHigher(then, floors);
                Look(JobWork.Floors, floors, world.FloorPrice(lot, floors) + world.FloorFee(lot, floors), then);
            }
            for (int i = 0; i < estate.Map.Extras.Count; i++)
            {
                if (!estate.CanAdd(lot, i)) continue;
                Holding then = Estate.Plain(lot);
                estate.Attach(then, i);
                Look(estate.Map.Extras[i].Outside ? JobWork.Addition : JobWork.Fitting, i, world.ExtraPrice(lot, i) + world.ExtraFee(lot, i), then);
            }
            return best;
        }
    }
}
