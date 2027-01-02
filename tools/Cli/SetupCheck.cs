using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Content;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Tries chart setups on years of daily prices of every share in many worlds, and compares them with getting in on any day.
    /// The few that crazes form around stay out, because one that rises tenfold would hide what all others do.
    /// A setup should be worth something, or the tools on the chart would be decoration, and not so much that nobody needs anything else.
    /// </summary>
    internal static class SetupCheck
    {
        /// <summary>After this many days of trading a trade ends at the price of the day.</summary>
        private const int LongestTrade = 60;

        private const int MostAtOnce = 5;

        /// <summary>How many people try each setup in each world.</summary>
        private const int People = 200;

        /// <summary>The strategy the player asked about: trend, value and timing at once.</summary>
        private const string Best = "Stretch & Snap";

        /// <param name="Gap">Half the distance between the price to buy at and the price to sell at, as a part of the price. Small companies have wide ones.</param>
        private readonly record struct Bar(int Day, double Open, double High, double Low, double Close, bool IsPenny, double Gap);

        /// <param name="Gain">Part of the price won or lost, with costs.</param>
        /// <param name="Beyond">The same, less what all shares did on average in those days.</param>
        /// <param name="Risks">The same, counted in what was risked: 2 for a full target, -1 for a stop-loss.</param>
        private readonly record struct Trade(int Day, double Gain, double Beyond, double Risks, int Days, bool Won);

        private sealed record Setup(string Name, Func<ChartStudy, double[], int, int> Finds, double Target = 2);

        /// <summary>Everything the tools know of one share, each for all days. The channel is worked out only when asked for.</summary>
        private static readonly Setup[] Setups =
        {
            new("Any day", (study, slopes, i) => i % 7 == 0 ? 1 : 0),
            new("Averages cross", (study, slopes, i) => Cross(study, i)),
            new("At a band", (study, slopes, i) => Band(study, i)),
            new("Channel slopes", (study, slopes, i) => i % 7 == 0 ? Math.Sign(slopes[i]) : 0),
            new("Slope and band", (study, slopes, i) => Band(study, i) is int band && band == Math.Sign(slopes[i]) ? band : 0),
            new("Slope and cross", (study, slopes, i) => Cross(study, i) is int cross && cross == Math.Sign(slopes[i]) ? cross : 0),
            new(Best, (study, slopes, i) => Cross(study, i) is int cross && cross != 0 && cross == Math.Sign(slopes[i]) && Enumerable.Range(i - 14, 15).Any(day => Touch(study, day) == cross) ? cross : 0),
        };

        /// <summary>1 if the short average rose above the long one on this day, -1 if it fell below.</summary>
        private static int Cross(ChartStudy study, int i)
        {
            double fast = study.Average(ChartTool.FirstAverage)[i]!.Value - study.Average(ChartTool.SecondAverage)[i]!.Value;
            double before = study.Average(ChartTool.FirstAverage)[i - 1]!.Value - study.Average(ChartTool.SecondAverage)[i - 1]!.Value;
            return fast > 0 && before <= 0 ? 1 : fast < 0 && before >= 0 ? -1 : 0;
        }

        /// <summary>1 at the lower band, where a price looks cheap, and -1 at the upper one.</summary>
        private static int Touch(ChartStudy study, int i) => study.Candles[i].Low <= study.LowerBand[i] ? 1 : study.Candles[i].High >= study.UpperBand[i] ? -1 : 0;

        /// <summary>The first day back inside a band after closing outside of it.</summary>
        private static int Band(ChartStudy study, int i)
        {
            double close = study.Closes[i], before = study.Closes[i - 1];
            return before < study.LowerBand[i - 1] && close >= study.LowerBand[i] ? 1 : before > study.UpperBand[i - 1] && close <= study.UpperBand[i] ? -1 : 0;
        }

        public static int Run(EraPack pack, int seeds, int years)
        {
            var timer = Stopwatch.StartNew();
            var worlds = new List<Bar>[seeds][];
            var markets = new Market[seeds];
            Parallel.For(0, seeds, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i =>
            {
                worlds[i] = Play(pack, (ulong)i + 1, years);
                markets[i] = new Market(worlds[i]);
            });
            Console.WriteLine($"{seeds} worlds of {years} years in {timer.Elapsed.TotalSeconds:0} s. Each setup risks up to the 50-day average, or 5% where that lies on the wrong side, and aims for twice as much.");
            List<double> yearly = markets.SelectMany(market => market.Years()).OrderBy(gain => gain).ToList();
            Console.WriteLine($"Kept for a year, the average share gained {yearly.Average():P1}, and the one in the middle {yearly[yearly.Count / 2]:P1}.");
            double[] gaps = worlds.SelectMany(shares => shares).SelectMany(days => days).Where(bar => !bar.IsPenny).Select(bar => bar.Gap * 2).ToArray();
            Console.WriteLine($"Buying a share and selling it again costs {gaps.Average():P2} of its price on average.");
            Console.WriteLine($"{"",-20}{"trades",8}{"won",8}{"per risk",10}{"gain",9}{"beyond",9}{"days",6}{"a year",9}{"  worlds ahead",14}");
            var checks = new List<(string Name, bool Passed, string Found)>();
            foreach (int side in new[] { 1, -1 })
            {
                foreach (Setup setup in Setups)
                {
                    List<Trade>[] each = worlds.AsParallel().AsOrdered().Select((shares, world) => shares.SelectMany(days => Try(days, markets[world], setup, side)).ToList()).ToArray();
                    List<Trade> all = each.SelectMany(list => list).ToList();
                    if (all.Count == 0) continue;
                    Console.WriteLine($"{(side > 0 ? "Buy: " : "Short: ") + setup.Name,-20}{all.Count,8}{all.Count(t => t.Won) / (double)all.Count,8:P0}{all.Average(t => t.Risks),10:0.00}{all.Average(t => t.Gain),9:P2}{all.Average(t => t.Beyond),9:P2}{all.Average(t => t.Days),6:0}{each.Average(list => Yearly(list, years)),9:P1}"
                        + $"{each.Count(list => list.Count > 0 && list.Average(t => t.Beyond) > 0),8} of {seeds}");
                    string name = (side > 0 ? "Buying on " : "Selling short on ") + setup.Name;
                    double beyond = all.Average(t => t.Beyond), won = all.Count(t => t.Won) / (double)all.Count;
                    double[] earned = each.AsParallel().AsOrdered().Select(list => Yearly(list, years)).ToArray();
                    double extra = earned.Average() - yearly.Average();
                    double chance = Math.Sqrt(earned.Sum(part => Math.Pow(part - earned.Average(), 2)) / Math.Max(1, earned.Length - 1) / earned.Length);
                    if (setup.Name == Best) checks.Add((name + " is worth something: 0.3% to 2.5% a trade more than the average share", beyond is > 0.003 and < 0.025, $"{beyond:P2}"));
                    if (setup.Name == Best) checks.Add((name + " is never a sure thing: 33% to 60% of the trades win", won is > 0.33 and < 0.60, $"{won:P0}"));
                    if (setup.Name != Setups[0].Name) checks.Add((name + " earns at most 12% a year more than keeping the average share", extra < 0.12, $"{extra:P1}, give or take {chance:P1}"));
                }
            }
            Console.WriteLine();
            foreach ((string name, bool passed, string found) in checks) Console.WriteLine($"{(passed ? "PASS" : "FAIL")}  {name}: {found}");
            return checks.TrueForAll(check => check.Passed) ? 0 : 1;
        }

        /// <summary>
        /// What someone earns in a year who puts a fifth of their money into each trade, and has at most five at a time.
        /// There are far more chances than five, so which ones they take is luck. This is the average of many people who each pick others.
        /// </summary>
        private static double Yearly(List<Trade> trades, int years)
        {
            int last = trades.Count == 0 ? 0 : trades.Max(trade => trade.Day);
            var days = new List<Trade>[last + 1];
            foreach (Trade trade in trades) (days[trade.Day] ??= new List<Trade>()).Add(trade);
            double sum = 0;
            for (int person = 0; person < People; person++) sum += Yearly(days, years, new Random(person + 1));
            return sum / People;
        }

        private static double Yearly(List<Trade>[] days, int years, Random luck)
        {
            var open = new List<Trade>();
            double money = 1;
            foreach (List<Trade>? chances in days)
            {
                if (chances == null) continue;
                foreach (Trade done in open.FindAll(old => old.Day + old.Days <= chances[0].Day))
                {
                    money *= 1 + done.Gain / MostAtOnce;
                    open.Remove(done);
                }
                int free = Math.Min(MostAtOnce - open.Count, chances.Count);
                for (int i = 0; i < free; i++)
                {
                    int pick = luck.Next(i, chances.Count);
                    (chances[i], chances[pick]) = (chances[pick], chances[i]);
                    open.Add(chances[i]);
                }
            }
            foreach (Trade done in open) money *= 1 + done.Gain / MostAtOnce;
            return Math.Pow(money, 1.0 / years) - 1;
        }

        private static IEnumerable<Trade> Try(List<Bar> days, Market market, Setup setup, int side)
        {
            const int Before = 140;
            if (days.Count < Before + 5) yield break;
            ChartCandle[] candles = days.Select(day => new ChartCandle("", day.Open, day.High, day.Low, day.Close, 0)).ToArray();
            var study = new ChartStudy(candles, 0, ChartTools.Default.With(ChartTool.Signs, default).With(ChartTool.Channel, default));
            var slopes = new double[days.Count];
            for (int i = Before; i < days.Count; i++) slopes[i] = Indicators.Channel(new ArraySegment<double>(study.Closes, i - 89, 90), 90, 2)!.Slope / study.Closes[i];
            for (int i = Before; i < days.Count - 1; i++)
            {
                if (days[i].IsPenny || setup.Finds(study, slopes, i) != side) continue;

                // The next morning, with the stop-loss at the average of 50 days.
                double entry = days[i + 1].Open, stop = study.Average(ChartTool.SecondAverage)[i]!.Value;
                double risk = (entry - stop) * side / entry;
                if (risk < 0.01 || risk > 0.3) risk = 0.05;
                stop = entry * (1 - side * risk);
                double target = entry * (1 + side * risk * setup.Target), exit = 0;
                int day = i + 1;
                bool won = false;
                for (; day < days.Count && day < i + 1 + LongestTrade; day++)
                {
                    Bar bar = days[day];

                    // On a day that reaches both, the worse one counts. A gap past the stop-loss costs more than planned.
                    if (side > 0 ? bar.Low <= stop : bar.High >= stop)
                    {
                        exit = side > 0 ? Math.Min(stop, bar.Open) : Math.Max(stop, bar.Open);
                        break;
                    }
                    if (side > 0 ? bar.High < target : bar.Low > target) continue;
                    exit = side > 0 ? Math.Max(target, day == i + 1 ? 0 : bar.Open) : Math.Min(target, day == i + 1 ? double.MaxValue : bar.Open);
                    won = true;
                    break;
                }
                if (exit == 0) exit = days[Math.Min(day, days.Count - 1)].Close;
                
                // Getting in costs half the gap between both prices. So does getting out, except at the target, where an order waits.
                double costs = days[i + 1].Gap * (won ? 1 : 2);
                double gain = (exit / entry - 1) * side - costs;
                double all = market.Gain(days[i].Day, days[Math.Min(day, days.Count - 1)].Day);
                yield return new Trade(days[i].Day, gain, gain - side * all, gain / risk, day - i, won || (gain > 0));
            }
        }

        /// <summary>What the average share of a world did between two days, each bought and sold at the close.</summary>
        private sealed class Market
        {
            private readonly double[][] _closes;
            private readonly Dictionary<(int, int), double> _known = new();

            public Market(List<Bar>[] shares)
            {
                int days = shares.Max(share => share.Count == 0 ? 0 : share[^1].Day + 1);
                _closes = shares.Where(share => share.Count > 0).Select(share =>
                {
                    var closes = new double[days];
                    foreach (Bar bar in share) closes[bar.Day] = bar.IsPenny ? -bar.Close : bar.Close;
                    return closes;
                }).ToArray();
            }

            public double Gain(int from, int to)
            {
                if (_known.TryGetValue((from, to), out double known)) return known;
                double sum = 0;
                int count = 0;
                foreach (double[] closes in _closes)
                {
                    if (closes[from] <= 0 || closes[to] == 0) continue;
                    sum += Math.Abs(closes[to]) / closes[from] - 1;
                    count++;
                }
                return _known[(from, to)] = count == 0 ? 0 : sum / count;
            }

            /// <summary>What every share did in a year from a day, for all days a year apart.</summary>
            public IEnumerable<double> Years()
            {
                for (int from = 0; from + 261 < _closes[0].Length; from += 261)
                {
                    foreach (double[] closes in _closes)
                    {
                        if (closes[from] > 0 && closes[from + 261] != 0) yield return Math.Abs(closes[from + 261]) / closes[from] - 1;
                    }
                }
            }
        }

        /// <summary>The daily candles of every share, with splits taken out.</summary>
        private static List<Bar>[] Play(EraPack pack, ulong seed, int years)
        {
            var world = new GameWorld(seed, pack.Settings, new RunRules { Surprises = false });
            int count = world.Companies.Companies.Count, today = -1;
            var days = Enumerable.Range(0, count).Select(_ => new List<Bar>()).ToArray();
            var parts = Enumerable.Repeat(1.0, count).ToArray();
            long end = years * 365L * GameClock.TicksPerDay;
            while (world.CurrentTick < end)
            {
                world.Tick();
                foreach (GameEvent item in world.TakeEvents())
                {
                    if (item.Kind != GameEventKind.CompanyNews || item.Company.Listing < 0 || item.Company.Listing >= count) continue;
                    if (item.Company.Kind == CompanyNewsKind.Merged) parts[item.Company.Listing] /= (double)item.Company.Size.ToDecimal();
                    if (item.Company.Kind == CompanyNewsKind.Split) parts[item.Company.Listing] *= (double)item.Company.Size.ToDecimal();
                }

                if (world.Hour != GameClock.MarketCloseHour || world.Today.IsWeekend) continue;
                today++;
                for (int i = 0; i < count; i++)
                {
                    if (!world.IsListed(i) || world.Companies.At(i) is not { } company || company.Settings.Hype > Fix.Zero) continue;
                    CandleSeries series = world.Exchange.Listings[i].Candles;
                    int last = series.Daily.Count - 1;

                    // Whatever trades after the bell already belongs to the next day.
                    if (last > 0 && series.Daily[last].Date > world.Today) last--;
                    if (last < 0 || series.Daily[last].Date != world.Today) continue;
                    Candle day = series.Daily[last];
                    double part = parts[i] / 10_000;
                    days[i].Add(new Bar(today, day.Open * part, day.High * part, day.Low * part, day.Close * part, day.Close < 2 * 10_000, (double)world.GapOf(i).ToDecimal()));
                }
            }
            return days;
        }
    }
}
