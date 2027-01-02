using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Opens the same business in every country and at home, runs all of them the same way, and compares. No country may be a gift or a trap.</summary>
    internal static class MassFirmsAbroad
    {
        private sealed record Result(string Kind, string Place, double Growth, bool Closed, string? Wrong, bool Balanced);

        public static int Run(EraPack pack, int seeds, int years)
        {
            var timer = Stopwatch.StartNew();
            FirmKind[] kinds = pack.Settings.Firms!.Kinds.Where(FirmEngine.CanGoAbroad).ToArray();
            var found = new List<Result>[seeds];
            Parallel.For(0, seeds, i => found[i] = Play(pack, (ulong)i + 1, years, kinds[i % kinds.Length]));
            List<Result> all = found.SelectMany(list => list).ToList();
            double Middle(IEnumerable<Result> some) { double[] list = some.Select(item => item.Growth).Order().ToArray(); return list.Length == 0 ? 0 : list[list.Length / 2]; }
            Console.WriteLine($"{kinds.Length} kinds of business in {all.Select(item => item.Place).Distinct().Count()} places, {seeds} games of {years} years, in {timer.Elapsed.TotalSeconds:0.0} s. Yearly growth of the money put in, above inflation.");
            Console.WriteLine($"{"",-12}{"5%",9}{"middle",9}{"95%",9}{"closed",9}");
            var against = new Dictionary<string, double>();
            foreach (IGrouping<string, Result> place in all.GroupBy(item => item.Place).OrderByDescending(Middle))
            {
                double[] list = place.Select(item => item.Growth).Order().ToArray();
                against[place.Key] = list[list.Length / 2];
                Console.WriteLine($"{place.Key,-12}{list[(int)(0.05 * (list.Length - 1))],9:0.0%}{list[list.Length / 2],9:0.0%}{list[(int)(0.95 * (list.Length - 1))],9:0.0%}{place.Average(item => item.Closed ? 1.0 : 0),9:0.00}");
            }
            Console.WriteLine($"{"kind",-20}{"home",9}{"abroad",9}{"lowest",16}{"highest",16}");
            double worst = 0;
            foreach (IGrouping<string, Result> kind in all.GroupBy(item => item.Kind))
            {
                var places = kind.Where(item => item.Place != "home").GroupBy(item => item.Place).Select(group => (Place: group.Key, Growth: Middle(group))).OrderBy(item => item.Growth).ToList();
                double home = Middle(kind.Where(item => item.Place == "home")), abroad = Middle(kind.Where(item => item.Place != "home"));
                worst = Math.Max(worst, Math.Abs(home - abroad));
                Console.WriteLine($"{kind.Key,-20}{home,9:0.0%}{abroad,9:0.0%}{places[0].Place,7}{places[0].Growth,9:0.0%}{places[^1].Place,7}{places[^1].Growth,9:0.0%}");
            }
            foreach (string wrong in all.Where(item => item.Wrong != null).Select(item => item.Wrong!).Distinct().Take(5)) Console.WriteLine(wrong);
            double at = against["home"];
            var rest = against.Where(item => item.Key != "home").ToList();
            var checks = new List<(string, bool)>
            {
                ("Every quarter's accounts balance", all.All(item => item.Wrong == null)),
                ("Money is conserved in every game", all.All(item => item.Balanced)),
                ("No country is a gift: at most 6 points a year above home", rest.All(item => item.Value < at + 0.06)),
                ("No country is a trap: at most 8 points a year below home", rest.All(item => item.Value > at - 0.08)),
                ("In the middle, abroad is within 4 points of home", Math.Abs(rest.Select(item => item.Value).Order().ElementAt(rest.Count / 2) - at) < 0.04),
                ("No kind is far better or worse abroad than at home (12 points)", worst < 0.12),
            };
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(check => check.Item2) ? 0 : 1;
        }

        private static List<Result> Play(EraPack pack, ulong seed, int years, FirmKind like)
        {
            var world = new GameWorld(seed, pack.Settings.WithoutMarket(), new RunRules { StartingCash = Money.FromUnits(20_000_000_000), Surprises = false });
            long number = 0;
            string? wrong = null;
            CommandResult Do(Command command) => world.Submit(world.Player, ++number, command);
            FirmKind kind = world.Firms.Settings.Find(like.Id)!;
            var put = new List<(string Place, int Firm, double Real)>();
            double level = (double)world.Macro.PriceLevel.ToDecimal();
            void Open(string where, string place, int country)
            {
                (Money site, Money papers, Money reserve) = world.Firms.StartCosts(kind, country);
                if (country < 0) reserve += world.Firms.ManagerPay(kind, -1, 1, Fix.Ratio(35, 100)) * Fix.Ratio(kind.DaysToOpen + 90, 365);
                CommandResult done = Do(new FoundFirm(kind.Id, where, "Mine in " + where + put.Count, site + reserve, 0));
                if (!done.Accepted) throw new InvalidOperationException(where + ": " + done.Message);
                Firm firm = world.Firms.Firms[^1];
                if (country < 0) Do(new SetFirmBoss(firm.Number, 1, 0));
                put.Add((place, firm.Number, (site + papers + reserve).Cents / level));
            }
            foreach (var region in world.Goods.Settings.Regions) Open(region.Id, "home", -1);
            for (int c = 0; c < world.Trade!.Settings.Countries.Count; c++) Open(world.Trade.Settings.Countries[c].Id, world.Trade.Settings.Countries[c].Id, c);
            int last = world.Today.Year + years;
            while (world.Today.Year < last)
            {
                world.Tick();
                if (world.Hour != 9 || world.Today.Day != 8) continue;
                foreach (Firm firm in world.Firms.Firms.Where(firm => firm.Owner == world.Player).ToList())
                {
                    wrong ??= MassFirms.Check(firm);
                    if (world.Today.Month % 3 == 2) MassFirms.Manage(world, firm, MassFirms.Way.Starter, Do);
                }
            }
            level = (double)world.Macro.PriceLevel.ToDecimal();
            var results = new List<Result>();
            foreach ((string place, int firm, double real) in put)
            {
                Firm? now = world.Firms.Find(firm);
                double worth = now == null ? 0 : world.Firms.ValueOf(now).Cents / level;
                results.Add(new Result(kind.Id, place, Math.Pow(Math.Max(worth / real, 0.01), 1.0 / years) - 1, now == null, wrong, world.LedgerSum() == Money.Zero));
            }
            return results;
        }
    }
}
