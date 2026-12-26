using System;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Lets several kinds of bank owners play for years, to see that care pays and that a bank is no endless source of money.</summary>
    internal static class MassBankers
    {
        private const long StartMoney = 150_000_000;
        private static readonly string[] Styles = { "Keeps cash", "Buys, trusts boss", "Buys, best boss", "Opens one", "Bold", "Careless", "Borrows, keeps", "Bank after bank", "Takes and quits", "Flipper" };

        public static int Run(EraPack pack, int seeds, int years, int first)
        {
            var ends = new double[Styles.Length, seeds];
            var lost = new int[Styles.Length, seeds];
            var most = new double[Styles.Length, seeds];
            var banks = new int[Styles.Length, seeds];
            Parallel.For(0, seeds * Styles.Length, i => Play(pack, i / Styles.Length, first, i % Styles.Length, years, ends, lost, most, banks));
            Console.WriteLine($"{seeds} games of {years} years for each style, starting with ${StartMoney:N0}. Yearly growth of net worth after inflation.");
            Console.WriteLine($"{"Style",-20}{"Lowest",10}{"5%",10}{"Middle",10}{"95%",10}{"Highest",10}{"Banks",8}{"Lost",8}{"Owed, most",12}");
            var middle = new double[Styles.Length];
            var top = new double[Styles.Length];
            for (int s = 0; s < Styles.Length; s++)
            {
                double[] all = Enumerable.Range(0, seeds).Select(i => ends[s, i]).Order().ToArray();
                middle[s] = all[seeds / 2];
                top[s] = all[seeds * 95 / 100];
                Console.WriteLine($"{Styles[s],-20}{all[0],10:0.0%}{all[seeds / 20],10:0.0%}{middle[s],10:0.0%}{top[s],10:0.0%}{all[^1],10:0.0%}{Enumerable.Range(0, seeds).Average(i => banks[s, i]),8:0.0}{Enumerable.Range(0, seeds).Average(i => lost[s, i]),8:0.0}{Enumerable.Range(0, seeds).Max(i => most[s, i]) / 1e6,11:#,0}M");
            }
            bool good = middle[2] > middle[0] && middle[2] > middle[5] && middle[8] < middle[2] && middle.Max() < 0.20 && top.Max() < 0.30;
            Console.WriteLine(good ? "A well-run bank pays, and no way of using one is free money." : "PROBLEM: the styles do not come out as they should.");
            return good ? 0 : 1;
        }

        private static void Play(EraPack pack, int game, int from, int style, int years, double[,] ends, int[,] lost, double[,] most, int[,] count)
        {
            WorldSettings settings = pack.Settings.OnlyBanks();
            var world = new GameWorld((ulong)(from + game), settings, new RunRules { StartingCash = Money.FromUnits(StartMoney), Surprises = false });
            BankEngine banks = world.Banks;
            var person = world.PlayerPerson;
            double first = (double)world.Macro.PriceLevel.Raw;
            bool Do(Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command).Accepted;
            Money Cash() => world.GetAccount(world.PlayerCash).Balance;
            bool waiting = false, quit = false;
            int had = 0;
            var known = new System.Collections.Generic.HashSet<int>();
            GameDate last = world.Today;
            while (world.Today.Year < settings.Start.Year + years)
            {
                world.Tick();
                if (world.Today == last) continue;
                last = world.Today;
                world.TakeEvents();
                if (last.Day != 2 || style == 0 || quit) continue;
                var mine = banks.Banks.Where(bank => bank.Owner == world.Player).ToList();
                if (mine.Count < had) lost[style, game] += had - mine.Count;
                if (mine.Count > had) count[style, game] += mine.Count - had;
                had = mine.Count;
                waiting = banks.Applications.Any(item => item.Person == world.Player);
                Money owed = Money.Zero;
                foreach (Bank bank in mine)
                {
                    owed += bank.OwnerLoans;
                    int number = bank.Number;
                    if (known.Add(number)) Settle(bank);
                    if (style is 6 or 7 or 8)
                    {
                        Money room = banks.MostToOwner(bank) * Fix.Ratio(98, 100);
                        if (room > Money.FromUnits(1_000_000)) Do(new BorrowFromBank(number, room, 120));
                    }
                    // Careful owners put money in when the Central Bank asks for it. The one who trusts the boss does nothing at all.
                    if (style is 2 or 3 or 4 && bank.Stage != BankStage.Sound) Do(new MoveBankMoney(number, Money.Min(banks.MissingFor(bank, banks.NeededBy(bank) + Fix.Ratio(1, 100)), Cash() * Fix.Ratio(9, 10)), true));
                    Money spare = banks.MostOut(bank);
                    if (style is 5 or 8 && spare > Money.FromUnits(100_000)) Do(new MoveBankMoney(number, spare, false));
                    if (style == 9 && bank.Asking == Money.Zero) Do(new OfferBank(number, banks.ValueOf(bank)));
                }
                most[style, game] = Math.Max(most[style, game], owed.Cents / 100.0);
                if (style == 8 && mine.Count > 0 && last.Year >= settings.Start.Year + 2)
                {
                    quit = Do(new FileBankruptcy());
                    continue;
                }
                if (waiting || (mine.Count > 0 && style is not (7 or 9)) || (style == 8 && count[style, game] > 0)) continue;
                Money cash = Cash() * Fix.Ratio(95, 100);
                if (style == 3)
                {
                    BankSize size = banks.Settings.Sizes[0];
                    Money capital = banks.CapitalFor(size, world.BankPointsOf(person));
                    Do(new ApplyForBank(size.Id, settings.Banks!.RegionIds[game % 4], "Test Bank " + last.Year, Money.Max(capital, Money.Min(capital * Fix.FromInt(3), cash * Fix.Ratio(8, 10)))));
                    continue;
                }
                Bank? best = banks.Banks.Where(bank => banks.WantedFor(bank) > Money.Zero && banks.WantedFor(bank) < cash).OrderByDescending(bank => banks.WantedFor(bank)).FirstOrDefault();
                if (best == null) continue;
                foreach (int percent in new[] { 85, 88, 91, 94, 97, 100 }) if (Do(new ApplyToBuyBank(best.Number, banks.WantedFor(best) * Fix.Ratio(percent, 100)))) break;
            }
            double end = Math.Max(1, world.NetWorthOf(person).Cents / 100.0 / (world.Macro.PriceLevel.Raw / first));
            ends[style, game] = Math.Pow(end / StartMoney, 1.0 / years) - 1;
            if (world.LedgerSum() != Money.Zero) throw new InvalidOperationException("Money does not add up.");

            void Settle(Bank bank)
            {
                if (style is 2 or 3) Do(new SetBankBoss(bank.Number, 3));
                if (style == 3)
                {
                    Do(new SetBankPlan(bank.Number, bank.Plan, true));
                    Do(new ChangeBranches(bank.Number, 5));
                }
                if (style is not (4 or 5)) return;
                BankPlan plan = BankPlan.Usual;
                plan.Lend = Fix.Ratio(90, 100);
                plan.Payout = style == 4 ? Fix.Ratio(20, 100) : Fix.One;
                plan.LowestBand = style == 4 ? 2 : 1;
                plan.Mortgage = 20;
                plan.Personal = 35;
                plan.Business = 40;
                plan.Margin = 5;
                plan.BondYears = 10;
                if (style == 5)
                {
                    plan.Controls = Fix.Ratio(3, 10);
                    plan.Staff = Fix.Ratio(5, 10);
                    plan.Fees = Fix.FromInt(2);
                }
                Do(new SetBankBoss(bank.Number, 0));
                Do(new SetBankPlan(bank.Number, plan, false));
            }
        }
    }
}
