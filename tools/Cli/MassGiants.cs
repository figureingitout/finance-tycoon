using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>What giant projects cost, how long they take and what they bring, for owners who answer trouble in different ways.</summary>
    internal static class MassGiants
    {
        private const int Years = 40;

        private sealed class Result
        {
            public double[] Cost = new double[4], Months = new double[4];
            public double Spent, Profit, Worth, Gain, Troubles;
            public int Titles, Seasons, Playoffs;
            public bool Done;
        }

        public static int Run(EraPack pack, int seeds, int firstSeed)
        {
            foreach (GiantKind kind in pack.Settings.Giants!.Kinds)
            {
                foreach (int way in kind.IsTeam ? new[] { 0, 1, 2, 3 } : new[] { 0, 1, 2 })
                {
                    var all = new Result[seeds];
                    Parallel.For(0, seeds, i => all[i] = Play(pack, kind, way, (ulong)(firstSeed + i)));
                    string how = kind.IsTeam ? "pay level " + way : way == 0 ? "always pays" : way == 1 ? "takes every risk" : "always waits";
                    Console.WriteLine(kind.Name + ", " + how + ": " + all.Count(item => item.Done) + " of " + seeds + " finished");
                    for (int i = 0; i < kind.Steps.Count; i++)
                        Console.WriteLine("  " + kind.Steps[i].Name.PadRight(26) + " $" + all.Average(item => item.Cost[i]).ToString("N1") + "B (planned " + (kind.Steps[i].Price.Cents / 1e11).ToString("N1") + "), " + (all.Average(item => item.Months[i]) / 12).ToString("N1") + " years (planned " + (kind.Steps[i].Months / 12.0).ToString("N1") + ")");
                    Console.WriteLine("  In the prices of the start: spent $" + all.Average(item => item.Spent).ToString("N1") + "B, worth $" + all.Average(item => item.Worth).ToString("N1") + "B after " + Years + " years, profit $" + all.Average(item => item.Profit).ToString("N2") + "B a year ("
                        + (100 * all.Average(item => item.Profit) / all.Average(item => item.Spent)).ToString("N1") + "%), real return " + (100 * all.Average(item => item.Gain)).ToString("N1") + "% a year, trouble " + all.Average(item => item.Troubles).ToString("N1") + " times");
                    if (kind.IsTeam) Console.WriteLine("  " + all.Average(item => item.Seasons).ToString("N1") + " seasons, " + all.Average(item => item.Playoffs).ToString("N1") + " playoffs, " + all.Average(item => item.Titles).ToString("N2") + " titles");
                }
            }
            return 0;
        }

        private static Result Play(EraPack pack, GiantKind kind, int way, ulong seed)
        {
            var world = new GameWorld(seed, pack.Settings.OnlyGiants());
            long number = 0;
            var result = new Result();
            void Do(Command command) => world.Submit(world.Player, ++number, command);
            world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(20_000_000_000_000)));
            Do(new BeginGiant(kind.Id, "Test", kind.NeedsSea ? "new_yarrow" : world.Estate.Map.Cities[10].Id, 0, "hockey"));
            var flows = new List<double>();
            Money spent = Money.Zero, earned = Money.Zero;
            for (int day = 0; day < Years * 365; day++)
            {
                for (int hour = 0; hour < 24; hour++) world.Tick();
                world.TakeEvents();
                Giant giant = world.Giants[0];
                if (!giant.IsBuilding && world.StepOf(giant) != null) Do(new BuildGiant(giant.Number, 0));
                if (kind.IsTeam && giant.Team!.Pay != way) Do(new RunTeam(giant.Number, way, 1));
                if (world.TroubleOf(giant) is GiantTrouble trouble)
                {
                    result.Troubles++;
                    int risky = trouble.Answers.FindIndex(answer => answer.Risk > Fix.Zero), last = trouble.Answers.Count - 1;
                    Do(new AnswerGiant(giant.Number, kind.IsTeam ? last : way == 0 ? 0 : way == 1 && risky >= 0 ? risky : last));
                }
                if (giant.IsBuilding) result.Months[giant.Parts.Count] += 12 / 365.0;
                if (world.Today.Day != 2) continue;
                double level = (double)world.Macro.PriceLevel.ToDecimal();
                double paid = (giant.Spent - spent).Cents / 1e11 / level, got = (giant.Earned - earned).Cents / 1e11 / level;
                (spent, earned) = (giant.Spent, giant.Earned);
                result.Spent += paid;
                flows.Add(got - paid);
            }
            Giant end = world.Giants[0];
            double prices = (double)world.Macro.PriceLevel.ToDecimal();
            for (int i = 0; i < end.Parts.Count; i++) result.Cost[i] = end.Parts[i].Paid.Cents / 1e11;
            result.Done = world.StepOf(end) == null;
            result.Profit = world.YearlyProfit(end).Cents / 1e11 / prices;
            result.Worth = world.WorthOf(end).Cents / 1e11 / prices;
            flows.Add(world.SalePriceOf(end).Cents / 1e11 / prices);
            result.Gain = YearlyReturn(flows);
            if (end.Team == null) return result;
            result.Seasons = end.Team.Seasons.Count;
            result.Playoffs = end.Team.Seasons.Count(item => item.Place <= pack.Settings.Giants!.League.Last);
            result.Titles = end.Team.Titles;
            return result;
        }

        /// <summary>The yearly return at which everything paid is worth as much as everything that came back.</summary>
        private static double YearlyReturn(List<double> months)
        {
            double low = -0.5, high = 0.5;
            for (int round = 0; round < 60; round++)
            {
                double middle = (low + high) / 2, sum = 0;
                for (int i = 0; i < months.Count; i++) sum += months[i] / Math.Pow(1 + middle, i / 12.0);
                if (sum > 0) low = middle;
                else high = middle;
            }
            return (low + high) / 2;
        }
    }
}
