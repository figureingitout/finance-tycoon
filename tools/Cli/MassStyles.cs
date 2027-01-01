using System;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Lets owners choose careful, balanced or aggressive and then leave their bank alone, to see that each choice is what it says.</summary>
    internal static class MassStyles
    {
        private const long StartMoney = 150_000_000;

        private sealed class Result
        {
            public double Yearly, Usual, Worst = 1, Foreseen;
            public int Warned, Runs, Fines, Failed, Lost, Years, LossYears;
        }

        public static int Run(EraPack pack, int seeds, int years, int first)
        {
            Console.WriteLine($"{seeds} games of {years} years for each choice. The owner chooses once and then leaves it alone, or puts money in when it is asked to. All against the bank's own money.");
            Console.WriteLine($"{"Choice, its owner",-26}{"Usual",9}{"Average",9}{"5%",9}{"95%",9}{"Worst",9}{"Loss yrs",9}{"Foreseen",10}{"Warned",8}{"Runs",7}{"Fines",7}{"Failed",8}{"Gone",7}");
            var middle = new double[4];
            var worst = new double[4];
            bool good = true;
            foreach (bool helps in new[] { false, true })
            foreach (BankStyle style in BankEngine.Styles)
            {
                var all = new Result[seeds];
                Parallel.For(0, seeds, i => all[i] = Play(pack, (ulong)(first + i), style, helps, years));
                double Mean(Func<Result, double> what) => all.Average(what);
                double At(Func<Result, double> what, int percent) => all.Select(what).Order().ElementAt(Math.Min(seeds - 1, seeds * percent / 100));
                Console.WriteLine($"{style + (helps ? ", helps" : ", left alone"),-26}{Mean(r => r.Usual),9:0.0%}{Mean(r => r.Yearly),9:0.0%}{At(r => r.Yearly, 5),9:0.0%}{At(r => r.Yearly, 95),9:0.0%}{Mean(r => r.Worst),9:0.0%}{all.Sum(r => r.LossYears) / (double)Math.Max(1, all.Sum(r => r.Years)),9:0%}{Mean(r => r.Foreseen),10:0.0%}{Mean(r => r.Warned),8:0.00}{Mean(r => r.Runs),7:0.00}{Mean(r => r.Fines),7:0.00}{Mean(r => r.Failed),8:0.00}{Mean(r => r.Lost),7:0.00}");
                middle[(int)style] = Mean(r => r.Usual);
                if (!helps) worst[(int)style] = Mean(r => r.Worst);
                good &= Mean(r => r.Lost) < (helps ? 0.1 : style == BankStyle.Aggressive ? 0.35 : 0.15) && Math.Abs(Mean(r => r.Usual) - Mean(r => r.Foreseen)) < 0.025;
                if (style == BankStyle.Aggressive) good &= middle[1] < middle[2] && middle[2] < middle[3] && worst[1] > worst[2] && worst[2] > worst[3];
            }
            Console.WriteLine(good ? "More risk pays more in most years and hurts more in bad ones." : "PROBLEM: the choices do not come out as they should.");
            return good ? 0 : 1;
        }

        private static Result Play(EraPack pack, ulong seed, BankStyle style, bool helps, int years)
        {
            WorldSettings settings = pack.Settings.OnlyBanks();
            var world = new GameWorld(seed, settings, new RunRules { StartingCash = Money.FromUnits(StartMoney), Surprises = false });
            BankEngine banks = world.Banks;
            var result = new Result();
            bool Do(Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command).Accepted;
            Bank? mine = null;
            GameDate last = world.Today;
            double sum = 0, owned = 0;
            var each = new System.Collections.Generic.List<double>();
            int ended = 0;
            BankStage stage = BankStage.Sound;
            bool ran = false, failed = false;
            while (world.Today.Year < settings.Start.Year + years)
            {
                world.Tick();
                if (world.Today == last) continue;
                last = world.Today;
                world.TakeEvents();
                if (mine == null)
                {
                    mine = banks.Banks.FirstOrDefault(bank => bank.Owner == world.Player);
                    if (mine != null)
                    {
                        if (!Do(new SetBankStyle(mine.Number, style))) throw new InvalidOperationException("The choice was refused.");
                        ended = last.Year + 1;
                    }
                    else if (last.Day == 2 && banks.Applications.Count == 0)
                    {
                        Money cash = Money.FromUnits(StartMoney) * Fix.Ratio(95, 100);
                        Bank? best = banks.Banks.Where(bank => banks.WantedFor(bank) > Money.Zero && banks.WantedFor(bank) < cash).OrderByDescending(bank => banks.WantedFor(bank)).FirstOrDefault();
                        if (best != null) Do(new ApplyToBuyBank(best.Number, banks.WantedFor(best)));
                    }
                    continue;
                }
                if (!banks.Banks.Contains(mine))
                {
                    result.Lost++;
                    break;
                }
                if (mine.Stage != BankStage.Sound && stage == BankStage.Sound) result.Warned++;
                stage = mine.Stage;
                if (helps && stage != BankStage.Sound && last.Day == 2) Do(new MoveBankMoney(mine.Number, Money.Min(banks.MissingFor(mine, banks.NeededBy(mine) + Fix.Ratio(1, 100)), world.GetAccount(world.PlayerCash).Balance * Fix.Ratio(9, 10)), true));
                bool runs = mine.Trust < BankEngine.RunBelow;
                if (runs && !ran) result.Runs++;
                ran = runs;
                bool fails = mine.HasStress && mine.StressRatio < BankEngine.StressPass;
                if (fails && !failed) result.Failed++;
                failed = fails;
                if (last.Day == 2 && last.Month % 3 == 1 && mine.Reports[^1].Fines > Money.Zero) result.Fines++;
                if (last.Day != 2 || last.Month != 1 || last.Year <= ended) continue;

                // One whole year has ended.
                double own = Math.Max(1, mine.Reports[^1].Capital.Cents), made = mine.LastYear(report => report.Profit).Cents / own;
                sum += made * own;
                owned += own;
                each.Add(made);
                result.Years++;
                if (made < 0) result.LossYears++;
                result.Worst = Math.Min(result.Worst, made);
                result.Foreseen += banks.OutlookOf(mine, banks.PlanFor(mine, style), style).Normal.Cents / own;
            }
            if (world.LedgerSum() != Money.Zero) throw new InvalidOperationException("Money does not add up.");
            result.Yearly = result.Years == 0 ? 0 : sum / owned;
            result.Usual = each.Count == 0 ? 0 : each.Order().ElementAt(each.Count / 2);
            result.Foreseen /= Math.Max(1, result.Years);
            return result;
        }
    }
}
