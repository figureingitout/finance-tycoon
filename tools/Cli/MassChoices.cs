using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Whether any choice is a way to get rich by itself, and how often players see them.</summary>
    internal static class MassChoices
    {
        public static int Run(EraPack pack, int seeds, int years)
        {
            ChoicesSettings all = pack.Settings.Choices!;
            Console.WriteLine(all.Stories.Count + " stories. What every way with a cost brings back on average, after how many days:");
            foreach (ChoiceStory story in all.Stories)
            {
                foreach (ChoiceOption option in story.Options)
                {
                    if (option.Cost == null) continue;
                    (double back, double days) = Worth(all, option);
                    double yearly = back <= 0 ? -1 : Math.Pow(back, 365.25 / Math.Max(days, 60)) - 1;
                    Console.WriteLine($"  {story.Id,-16} {option.Label,-34} x{back:0.00} after {days,5:0} days, {yearly,6:P0} a year");
                }
            }
            foreach ((string name, long cash) in new[] { ("a beginner", -1L), ("with $100,000", 100_000L), ("with $5 million", 5_000_000L) })
            {
                for (int way = 0; way < 3; way++)
                {
                    int option = way;
                    var told = new List<string>[seeds];
                    var kept = new double[seeds];
                    Parallel.For(0, seeds, new ParallelOptions { MaxDegreeOfParallelism = 4 }, seed => (told[seed], kept[seed]) = Play(pack.Settings.OnlyStories(), (ulong)seed + 1, years, cash, option));
                    Console.WriteLine($"{name}, always way {way + 1}: {told.Average(list => list.Count) / years:0.0} choices a year, {told.SelectMany(list => list).Distinct().Count()} different ones, money in and out of them {kept.Average():P1} of their fortune");
                }
            }
            return 0;
        }

        /// <summary>How many times the cost comes back, counting what a story that goes on brings at its best.</summary>
        private static (double Back, double Days) Worth(ChoicesSettings all, ChoiceOption option)
        {
            double back = 0, days = 0;
            foreach (ChoiceEnd end in option.Ends)
            {
                double chance = (double)end.Chance.ToDecimal(), wait = (end.DaysFrom + end.DaysTo) / 2.0;
                if (end.Then.Length == 0)
                {
                    back += chance * (double)end.Back.ToDecimal();
                    days += chance * wait;
                    continue;
                }
                (double later, double more) = all.Find(end.Then)!.Options.Where(next => next.Cost == null).Select(next => Worth(all, next)).DefaultIfEmpty().Max();
                back += chance * later;
                days += chance * (wait + more);
            }
            return (back, days);
        }

        private static (List<string>, double) Play(WorldSettings settings, ulong seed, int years, long cash, int way)
        {
            var rules = new RunRules { Surprises = true, Aging = false };
            if (cash > 0) rules.StartingCash = Money.FromUnits(cash);
            var world = new GameWorld(seed, settings, rules);
            var told = new List<string>();
            long number = 0;
            Money flow = Money.Zero;
            int last = 0;
            for (long end = world.CurrentTick + years * 365L * 24; world.CurrentTick < end;)
            {
                world.Tick();
                if (world.Hour != 12) continue;
                foreach (Choice choice in world.Choices)
                {
                    if (choice.IsOver && choice.Picked >= 0 && choice.Due == world.Today) flow += world.StoryOf(choice).Options[choice.Picked].Ends is { Count: > 0 } ends && choice.End >= 0 && ends[choice.End].Bill != null ? -choice.Amount : choice.Amount;
                }
                if (world.OpenChoice is not Choice open) continue;
                if (open.Number != last)
                {
                    told.Add(open.Story);
                    last = open.Number;
                }
                int option = Math.Min(way, world.StoryOf(open).Options.Count - 1);
                if (world.Submit(world.Player, ++number, new Decide(open.Number, option)).Accepted) flow += open.GainOf(option) - open.CostOf(option);
            }
            // Somebody who never works ends up in debt, so a small fortune is the least to compare with.
            decimal worth = Math.Max(Math.Max(2_000_000m, (decimal)rules.StartingCash.Cents), (decimal)world.NetWorthOf(world.PlayerPerson).Cents);
            return (told, (double)(flow.Cents / worth));
        }
    }
}
