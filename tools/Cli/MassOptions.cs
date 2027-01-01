using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    internal static class MassOptions
    {
        /// <summary>How far prices went against how far the makers of options expect them to go.</summary>
        public static int Moves(EraPack pack, int seeds, int years, bool details)
        {
            int[] spans = { 1, 5, 21, 63, 250 };
            var all = new List<(string Kind, double Expected, double Real, double Up)>[seeds];
            var paid = new Dictionary<string, double[]>[seeds];
            Parallel.For(0, seeds, new ParallelOptions { MaxDegreeOfParallelism = 4 }, seed =>
            {
                var list = all[seed] = new List<(string, double, double, double)>();
                var bought = paid[seed] = new Dictionary<string, double[]>();
                var world = new GameWorld((ulong)seed + 1, pack.Settings, new RunRules { Surprises = false });
                while (world.Hour != 15) world.Tick();
                var open = new List<(int Listing, GameDate Last, double Price, SwingAhead Swing, string[] Kinds, List<(string Name, bool Call, double Strike, double Cost)> Options)>();
                for (int day = 0; day < years * 365; day++)
                {
                    for (int hour = 0; hour < 24; hour++)
                    {
                        world.Tick();
                        if (world.Hour != 16) continue;
                        for (int i = open.Count - 1; i >= 0; i--)
                        {
                            var bet = open[i];
                            if (world.Today < bet.Last) continue;
                            open.RemoveAt(i);
                            if (!world.IsListed(bet.Listing) || world.Exchange.Resized.Count > 1_000_000) continue;
                            double now = Now(world, bet.Listing) / bet.Price, real = Math.Log(now), chance = D(bet.Swing.WildChance), m = D(bet.Swing.WildMove);
                            if (now <= 0) continue;
                            double wildMean = Math.Log(1 + m), usualMean = chance >= 1 ? 0 : Math.Log((1 - chance * (1 + m)) / (1 - chance));
                            double expected = (1 - chance) * (Math.Pow(D(bet.Swing.Usual), 2) + usualMean * usualMean) + chance * (Math.Pow(D(bet.Swing.Wild), 2) + wildMean * wildMean);
                            if (details) foreach (string kind in bet.Kinds) list.Add((kind, expected, real * real, now - 1));
                            foreach (var option in bet.Options)
                            {
                                double worth = Math.Max(0, option.Call ? now - option.Strike : option.Strike - now);
                                foreach (string kind in bet.Kinds.Take(2))
                                {
                                    string name = option.Name + " " + kind;
                                    if (!bought.TryGetValue(name, out double[]? sums)) bought[name] = sums = new double[4];
                                    sums[0]++;
                                    sums[1] += option.Cost;
                                    sums[2] += worth;
                                    if (worth > option.Cost) sums[3]++;
                                }
                            }
                        }
                    }
                    GameDate today = world.Today;
                    if (today.IsWeekend) continue;
                    foreach (int listing in world.Companies.Companies.Where(c => c.State == CompanyState.Listed && !c.InCourt).Select(c => c.Listing).Concat(world.Assets.Funds.Where(f => f.Settings.Kind is Tycoon.Sim.Assets.FundKind.Shares or Tycoon.Sim.Assets.FundKind.Gold).Select(f => f.Listing)))
                    {
                        if (world.Exchange.Listings[listing].Last < 50_000) continue;
                        Company? c = world.Companies.At(listing);
                        for (int s = 0; s < spans.Length; s++)
                        {
                            if (s > 0 && (day + listing) % (s * 4) != 0) continue;
                            GameDate last = today.AddDays(spans[s] == 1 ? 1 : spans[s] == 5 ? 7 : spans[s] == 21 ? 30 : spans[s] == 63 ? 91 : 364).NextWorkday();
                            OptionLife life = world.LifeOf(listing, last);
                            if (life.Swing.Usual <= Fix.Zero) continue;
                            double live = D(world.Companies.Liveliness);
                            var kinds = new List<string> { (c == null ? "fund" : "share") };
                            if (c == null) kinds.Add("fund " + world.IdOf(listing));
                            else
                            {
                                bool reports = c.NextReport <= last && c.NextReport > today || c.NextReport == today && CompanyEngine.ReportsLate(c);
                                kinds.Add("share " + (c.IsHot ? "hot" : reports ? "reports" : c.Settings.Hype > Fix.Zero ? "wild" : "plain"));
                                if (!c.IsHot && !reports && c.Settings.Hype <= Fix.Zero)
                                {
                                    kinds.Add("share story " + (c.Story == null || c.Story.IsOver ? "none" : "beats" + Math.Min(5, c.Story.Lines.Count)));
                                    double stir = D(c.Stir);
                                    kinds.Add("share stir " + (stir < 1.1 ? "1" : stir < 1.6 ? "1.3" : stir < 2.3 ? "2" : "3"));
                                    BigEvent ahead = world.Companies.StoryAhead(c, today, last.DayNumber - today.DayNumber);
                                    if (ahead.Chance > Fix.Zero) kinds.Add("share storychance " + (int)(D(ahead.Chance) * 3.99));
                                    kinds.Add("share price " + (world.Exchange.Listings[listing].Last < 150_000 ? "low" : "high"));
                                }
                            }
                            kinds.Add(kinds[0] + " live" + (live < 0.7 ? "0.6" : live < 1 ? "0.85" : live < 1.4 ? "1.2" : "1.8"));
                            bool news = Enumerable.Range(1, (int)(last.DayNumber - today.DayNumber)).Any(i => News(today.AddDays(i)));
                            if (spans[s] == 1) kinds.Add(kinds[0] + (news ? " news" : " nonews"));
                            open.Add((listing, last, Now(world, listing), life.Swing, kinds.Select(k => $"{k,-28} {spans[s],4}").ToArray(), Choose(world, listing, life)));
                        }
                    }
                }
            });
            if (!details)
            {
                foreach (string name in paid.SelectMany(world => world.Keys).Distinct().OrderBy(name => name, StringComparer.Ordinal))
                {
                    double[][] rows = paid.Where(world => world.ContainsKey(name)).Select(world => world[name]).ToArray();
                    double Sum(int i) => rows.Sum(row => row[i]);
                    Console.WriteLine($"{name}{Sum(0),9}  cost {Sum(1) / Sum(0),7:P2}, worth {Sum(2) / Sum(1),6:P0} of it at the end, {Sum(3) / Sum(0),5:P0} win, by world {string.Join(" ", rows.Select(row => (row[2] / row[1]).ToString("P0")))}");
                }
                return 0;
            }
            foreach (var group in all.SelectMany(x => x).GroupBy(x => x.Kind).OrderBy(g => g.Key))
            {
                double[] ratios = group.Select(x => Math.Sqrt(x.Real / x.Expected)).OrderBy(x => x).ToArray();
                double At(double part) => ratios[(int)(ratios.Length * part)];
                Console.WriteLine($"{group.Key}{ratios.Length,9} rms/expected {Math.Sqrt(group.Sum(x => x.Real) / group.Sum(x => x.Expected)),6:0.00} own {Math.Sqrt(ratios.Select(x => Math.Min(400, x * x)).Average()),6:0.00} median {At(0.5) / 0.6745,6:0.00} 95% {At(0.95) / 1.96,6:0.00} 99.5% {At(0.995) / 2.807,6:0.00} up {group.Average(x => x.Up),7:P2}");
            }
            return 0;

            static bool News(GameDate day) => day == Tycoon.Sim.Macro.MacroCalendar.InflationDay(day.Year, day.Month) || day == Tycoon.Sim.Macro.MacroCalendar.JobsDay(day.Year, day.Month)
                || Tycoon.Sim.Macro.MacroCalendar.HasGdpRelease(day.Month) && day == Tycoon.Sim.Macro.MacroCalendar.GdpDay(day.Year, day.Month) || Tycoon.Sim.Macro.MacroCalendar.HasRateDecision(day.Month) && day == Tycoon.Sim.Macro.MacroCalendar.RateDecisionDay(day.Year, day.Month);
        }

        /// <summary>How far funds and shares go from each hour of a day to its closing bell, against what the makers of options expect.</summary>
        public static int LastDay(EraPack pack, int seeds, int years)
        {
            var sums = new double[seeds, 2, 24, 3];
            Parallel.For(0, seeds, new ParallelOptions { MaxDegreeOfParallelism = 4 }, seed =>
            {
                var world = new GameWorld((ulong)seed + 1, pack.Settings, new RunRules { Surprises = false });
                var open = new List<(int Listing, int Kind, int Hour, double Price, double Expected)>();
                for (long hour = 0; hour < years * 365L * 24; hour++)
                {
                    world.Tick();
                    if (world.Today.IsWeekend) continue;
                    if (world.Hour == 16)
                    {
                        foreach (var item in open)
                        {
                            double move = Math.Log(Now(world, item.Listing) / item.Price);
                            sums[seed, item.Kind, item.Hour, 0]++;
                            sums[seed, item.Kind, item.Hour, 1] += item.Expected * item.Expected;
                            sums[seed, item.Kind, item.Hour, 2] += move * move;
                        }
                        open.Clear();
                    }
                    if (world.Hour is < 6 or > 15) continue;
                    for (int listing = 0; listing < world.Exchange.Listings.Count; listing++)
                    {
                        if (world.NoOptionsBecause(listing).Length > 0) continue;
                        Company? company = world.Companies.At(listing);
                        if (company == null ? !world.OptionDays(listing).Contains(world.Today) : company.IsHot || listing % 5 != 0) continue;
                        open.Add((listing, company == null ? 0 : 1, world.Hour, Now(world, listing), D(world.LifeOf(listing, world.Today).Swing.Typical)));
                    }
                }
            });
            for (int kind = 0; kind < 2; kind++)
                for (int hour = 6; hour < 16; hour++)
                {
                    double Sum(int what) => Enumerable.Range(0, seeds).Sum(seed => sums[seed, kind, hour, what]);
                    Console.WriteLine($"{(kind == 0 ? "funds" : "shares"),-7} from {hour,2} o'clock: expected {Math.Sqrt(Sum(1) / Sum(0)),7:P3}, went {Math.Sqrt(Sum(2) / Sum(0)),7:P3}, {Math.Sqrt(Sum(2) / Sum(1)),5:0.00} of it");
                }
            return 0;
        }

        private static List<(string, bool, double, double)> Choose(GameWorld world, int listing, OptionLife life)
        {
            var list = new List<(string, bool, double, double)>();
            long price = world.Exchange.Listings[listing].Last;
            double typical = D(life.Swing.Typical);
            foreach (bool call in new[] { true, false })
            foreach ((string name, double steps) in new[] { ("deep", -1.0), ("near", 0.0), ("far", 1.0), ("very far", 2.0) })
            {
                double strike = Math.Exp(typical * steps * (call ? 1 : -1));
                long at = Math.Max(1, (long)(price * strike));
                double cost = OptionMath.Value(call, price, at, life).Price / (double)price;
                if (cost > 0.0001) list.Add(((call ? "call " : "put  ") + name.PadRight(8), call, (double)at / price, cost));
            }
            return list;
        }

        /// <summary>How hot shares do on average, by how long the craze has run or is over.</summary>
        public static int Crazes(EraPack pack, int seeds, int years)
        {
            int[] spans = { 1, 5, 21, 63 };
            var sums = new Dictionary<string, double[]>[seeds];
            Parallel.For(0, seeds, new ParallelOptions { MaxDegreeOfParallelism = 4 }, seed =>
            {
                var mine = sums[seed] = new Dictionary<string, double[]>();
                var world = new GameWorld((ulong)seed + 1, pack.Settings, new RunRules { Surprises = false });
                var ended = new Dictionary<int, int>();
                var began = new Dictionary<int, int>();
                var bets = new List<(int Day, int Listing, double Price, string Name, double Left)>();
                int days = 0;
                for (long hour = 0; hour < years * 365L * 24; hour++)
                {
                    world.Tick();
                    foreach (GameEvent item in world.TakeEvents())
                    {
                        if (item.Kind != GameEventKind.CompanyNews) continue;
                        if (item.Company.Kind == CompanyNewsKind.CrazeEnded) (ended[item.Company.Listing], began[item.Company.Listing]) = (days, -1000);
                        if (item.Company.Kind == CompanyNewsKind.CrazeBegan) (began[item.Company.Listing], ended[item.Company.Listing]) = (days, -1000);
                    }
                    if (world.Hour != 16 || world.Today.IsWeekend) continue;
                    days++;
                    for (int i = bets.Count - 1; i >= 0; i--)
                    {
                        var bet = bets[i];
                        if (days < bet.Day) continue;
                        bets.RemoveAt(i);
                        if (!world.IsListed(bet.Listing)) continue;
                        if (!mine.TryGetValue(bet.Name, out double[]? sum)) mine[bet.Name] = sum = new double[4];
                        double got = Now(world, bet.Listing) / bet.Price - 1;
                        sum[0]++;
                        sum[1] += got;
                        sum[2] += got * got;
                        sum[3] += bet.Left - 1;
                    }
                    foreach (Company c in world.Companies.Companies)
                    {
                        if (c.State != CompanyState.Listed || c.InCourt || c.Settings.Hype <= Fix.Zero) continue;
                        int since = days - began.GetValueOrDefault(c.Listing, -1000), over = days - ended.GetValueOrDefault(c.Listing, -1000);
                        string name = c.IsHot ? "hot " + (since <= 1 ? "a first day" : since <= 5 ? "b week" : since <= 21 ? "c month" : "d long") : "cold " + (over <= 1 ? "a first day" : over <= 5 ? "b week" : over <= 21 ? "c month" : over <= 63 ? "d quarter" : "e long");
                        foreach (int span in spans)
                        {
                            world.Companies.CrazeAhead(c, span, out _, out Fix left, out _);
                            bets.Add((days + span, c.Listing, Now(world, c.Listing), $"{name,-18}{span,4}", D(left)));
                        }
                    }
                }
            });
            foreach (string name in sums.SelectMany(x => x.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
            {
                double[][] rows = sums.Where(x => x.ContainsKey(name)).Select(x => x[name]).ToArray();
                double n = rows.Sum(x => x[0]), mean = rows.Sum(x => x[1]) / n;
                Console.WriteLine($"{name}{n,9} {mean,8:P2} expected {rows.Sum(x => x[3]) / n,8:P2} swing {Math.Sqrt(rows.Sum(x => x[2]) / n - mean * mean),7:P1}");
            }
            return 0;
        }

        private static double D(Fix x) => (double)x.Raw / Fix.Scale;

        /// <summary>The price as it would be if shares had never been split, measured by what they are worth in all.</summary>
        private static double Now(GameWorld world, int listing) => (double)world.Exchange.Listings[listing].Last * (world.Companies.At(listing) == null ? 1 : world.Exchange.Listings[listing].Shares);
    }
}
