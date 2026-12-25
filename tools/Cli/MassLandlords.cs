using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Lets three kinds of landlord play for years, to see that care pays and that nothing is free money.</summary>
    internal static class MassLandlords
    {
        private const long StartMoney = 1_000_000;
        private static readonly string[] Styles = { "Careless", "Careful", "Flipper", "Auctions" };

        public static int Run(EraPack pack, int seeds, int years)
        {
            var ends = new double[Styles.Length, seeds];
            var worst = new double[Styles.Length, seeds];
            var lots = new int[Styles.Length, seeds];
            Parallel.For(0, seeds * Styles.Length, i => Play(pack, i / Styles.Length, i % Styles.Length, years, ends, worst, lots));
            Console.WriteLine($"{seeds} games of {years} years for each style, starting with ${StartMoney:N0}. Yearly growth of net worth after inflation.");
            Console.WriteLine($"{"Style",-12}{"5%",10}{"Middle",10}{"95%",10}{"Worst fall",12}{"Lots",8}{"Broke",8}");
            var middle = new double[Styles.Length];
            for (int s = 0; s < Styles.Length; s++)
            {
                double[] all = Enumerable.Range(0, seeds).Select(i => ends[s, i]).Order().ToArray(), fall = Enumerable.Range(0, seeds).Select(i => worst[s, i]).Order().ToArray();
                middle[s] = all[seeds / 2];
                Console.WriteLine($"{Styles[s],-12}{all[seeds / 20],10:0.0%}{middle[s],10:0.0%}{all[seeds * 95 / 100],10:0.0%}{fall[seeds / 2],12:0%}{Enumerable.Range(0, seeds).Average(i => lots[s, i]),8:0.0}{all.Count(x => x < -0.15),8}");
            }
            bool good = middle[1] > middle[0] && middle[1] > 0.02 && middle.Max() < 0.30;
            Console.WriteLine(good ? "Property pays for care, and is no free money." : "PROBLEM: the styles do not come out as they should.");
            return good ? 0 : 1;
        }

        private static void Play(EraPack pack, int seed, int style, int years, double[,] ends, double[,] worst, int[,] lots)
        {
            WorldSettings settings = pack.Settings.WithoutMarket();
            var world = new GameWorld((ulong)seed + 1, settings, new RunRules { StartingCash = Money.FromUnits(StartMoney), Surprises = false });
            var choices = new Random(seed * 31 + style);
            Estate estate = world.Estate;
            long number = 0;
            double top = StartMoney, first = (double)world.Macro.PriceLevel.Raw;
            CommandCode Do(Command command) => world.Submit(world.Player, ++number, command).Code;
            Money Cash() => world.GetAccount(world.PlayerCash).Balance;
            GameDate last = world.Today;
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
                    if (style is 2 or 3 && lot.Asking <= Money.Zero) Do(new SellLot(lot.Lot, Estate.Rounded(estate.ValueOf(lot) * Fix.Ratio(99, 100))));
                    else if (style is 2 or 3 && last.Month % 3 == 0) Do(new SellLot(lot.Lot, Estate.Rounded(estate.ValueOf(lot) * Fix.Ratio(97, 100))));
                    if (style == 1 && !lot.Letting && lot.Building >= 0) Do(new SetLetting(lot.Lot, true, Fix.One, Care.Full, true));
                    if (style == 0 && !lot.Letting && lot.Building >= 0) Do(new SetLetting(lot.Lot, true, Fix.Ratio(110, 100), Care.None, true));
                }
                Money cash = Cash(), kept = Money.FromUnits(60_000);
                if (cash <= kept) continue;
                if (style == 3)
                {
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
                        double mark = style == 0 ? choices.NextDouble() + 0.01 : style == 1 ? left / asked + (value / asked - 1) * 0.3 : value / asked - 0.97;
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
                    if (style == 1) borrow = Money.Min(borrow, offer * Fix.Ratio(60, 100));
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
    }
}
