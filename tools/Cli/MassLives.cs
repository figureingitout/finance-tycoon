using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Plays many lives with a simple computer player and checks the early game: nobody gets stuck, effort pays,
    /// and the first goal comes at a good time. Amounts are in starting-year dollars.
    /// </summary>
    internal static class MassLives
    {
        private sealed record Life(PlayStyle Style, string Start, double[] Worth, double Pay, int BrokerageDays, int LongestBroke, int LongestJobless, int Score, int Bankruptcies, string Job, bool Conserved);

        // Lives with businesses need the whole goods market and take much longer, so there are fewer of them.
        private const int OwnerSeeds = 40;

        public static int Run(EraPack pack, int seeds, int years)
        {
            var timer = Stopwatch.StartNew();
            string[] starts = pack.Settings.Life.Starts.Select(s => s.Id).ToArray();
            PlayStyle[] styles = Enum.GetValues<PlayStyle>();
            var plans = (from seed in Enumerable.Range(1, seeds) from start in starts from style in styles
                         where style != PlayStyle.Owner || seed <= OwnerSeeds select (Seed: (ulong)seed, Start: start, Style: style)).ToArray();
            var lives = new Life[plans.Length];
            Parallel.For(0, lives.Length, i => lives[i] = Play(pack, plans[i].Seed, plans[i].Start, plans[i].Style, years));
            Console.WriteLine($"{lives.Length} lives of {years} years in {timer.Elapsed.TotalSeconds:0.0} s");
            Console.WriteLine($"{"",-26}{"after 1 yr",12}{"5 yrs",12}{"low 5%",12}{"end",12}{"high 5%",12}{"end pay",12}{"brokerage",12}{"broke",8}{"score",8}{"failed",8}");
            foreach (string start in starts)
            foreach (PlayStyle style in styles)
            {
                Life[] group = lives.Where(l => l.Style == style && l.Start == start).ToArray();
                double[] end = Sorted(group, l => l.Worth[^1]);
                Console.WriteLine($"{start + " " + style,-26}{Middle(group, l => l.Worth[Math.Min(1, years)]),12:N0}{Middle(group, l => l.Worth[Math.Min(5, years)]),12:N0}"
                    + $"{At(end, 0.05),12:N0}{At(end, 0.5),12:N0}{At(end, 0.95),12:N0}{Middle(group, l => l.Pay),12:N0}"
                    + $"{Middle(group, l => l.BrokerageDays),8:0} days{group.Max(l => l.LongestBroke),6} d{Middle(group, l => l.Score),8:0}{group.Average(l => l.Bankruptcies),8:0.0}");
            }
            foreach (PlayStyle style in styles)
            {
                Console.WriteLine(style + " jobs at the end: " + string.Join(", ", lives.Where(l => l.Style == style).GroupBy(l => l.Job.Length == 0 ? "none" : l.Job)
                    .OrderByDescending(g => g.Count()).Take(6).Select(g => g.Key + " " + g.Count())));
            }
            Console.WriteLine();

            Life[] Of(PlayStyle style) => lives.Where(l => l.Style == style).ToArray();
            double End(PlayStyle style) => Middle(Of(style), l => l.Worth[^1]);
            var checks = new List<(string Name, bool Passed)>
            {
                ("Money is conserved in every life", lives.All(l => l.Conserved)),
                ("Nobody who lives within their means is out of money for more than 60 days", lives.Where(l => l.Style is not (PlayStyle.Careless or PlayStyle.Defaulter)).All(l => l.LongestBroke <= 60)),
                ("Anyone who looks for work finds it within 60 days", lives.All(l => l.LongestJobless <= 60)),
                ("Everyone who works and plans opens a brokerage account", lives.Where(l => l.Style >= PlayStyle.Average).All(l => l.BrokerageDays >= 0)),
                ("Skilled players do so in 14 to 120 days", Within(Middle(Of(PlayStyle.Skilled), l => l.BrokerageDays), 14, 120)),
                ("Skill pays: skilled ends above average, average above careless", End(PlayStyle.Skilled) > End(PlayStyle.Average) * 1.5 && End(PlayStyle.Average) > End(PlayStyle.Careless)),
                ("Going bankrupt on purpose does not pay", End(PlayStyle.Defaulter) < End(PlayStyle.Saver)),
                ("Nobody goes bankrupt who pays their bills", lives.Where(l => l.Style is PlayStyle.Average or PlayStyle.Skilled or PlayStyle.Saver or PlayStyle.Idle or PlayStyle.Owner).All(l => l.Bankruptcies == 0)),
                ("Running a business beats skill alone, but at most doubles it", years < 5 || Within(End(PlayStyle.Owner) / End(PlayStyle.Skilled), 1, 2)),
                ("Skilled players reach a very good score", years < 5 || Middle(Of(PlayStyle.Skilled), l => l.Score) >= 740),
                ("Wages alone do not make a million in five years", years < 5 || Of(PlayStyle.Skilled).All(l => l.Worth[5] < 1_000_000)),
            };
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(c => c.Passed) ? 0 : 1;
        }

        private static Life Play(EraPack pack, ulong seed, string start, PlayStyle style, int years)
        {
            var world = new GameWorld(seed, style == PlayStyle.Owner ? pack.Settings.WithoutMarket() : pack.Settings.OnlyPeople(), new RunRules { Start = start });
            var player = new LifePlayer(world, style);
            GameDate first = world.Today;
            var worth = new List<double> { Worth(world) };
            int bankruptcies = 0, known = 0, broke = 0, longest = 0, jobless = 0, longestJobless = 0;
            while (world.Today.Year < first.Year + years)
            {
                int year = world.Today.Year;
                world.Tick();
                player.Act();
                if (world.Hour != 0) continue;
                world.TakeEvents();
                int now = world.PlayerPerson.Credit.Bankruptcies.Count == 0 ? 0 : (int)world.PlayerPerson.Credit.Bankruptcies[^1].Date.DayNumber;
                if (now > known) bankruptcies++;
                known = Math.Max(known, now);
                broke = world.GetAccount(world.PlayerCash).Balance <= Money.Zero ? broke + 1 : 0;
                longest = Math.Max(longest, broke);
                jobless = world.PlayerPerson.Job.Length == 0 ? jobless + 1 : 0;
                longestJobless = Math.Max(longestJobless, jobless);
                if (world.Today.Year != year) worth.Add(Worth(world));
            }
            return new Life(style, start, worth.ToArray(), Real(world, world.PlayerPerson.YearlyPay),
                player.BrokerageOpened is GameDate day ? (int)(day.DayNumber - first.DayNumber) : -1, longest, longestJobless, world.Life.ScoreOf(world.PlayerPerson, world.Today).Value, bankruptcies, world.PlayerPerson.Job, world.LedgerSum() == Money.Zero);
        }

        private static double Worth(GameWorld world) => Real(world, world.NetWorthOf(world.PlayerPerson));
        private static double Real(GameWorld world, Money amount) => (double)(amount.Cents / 100m / world.Macro.PriceLevel.ToDecimal());
        private static double[] Sorted(IEnumerable<Life> lives, Func<Life, double> pick) => lives.Select(pick).Order().ToArray();
        private static double Middle(IEnumerable<Life> lives, Func<Life, double> pick) => At(Sorted(lives, pick), 0.5);
        private static double At(double[] sorted, double share) => sorted[(int)(share * (sorted.Length - 1))];
        private static bool Within(double value, double low, double high) => value >= low && value <= high;
    }
}
