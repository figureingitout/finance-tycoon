using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Finds out what an event does to interest rates, bonds, gold, currencies and goods, by playing each game twice: once
    /// with the event and once without. Prices hold the result from the first headline. Without it, a player could read of
    /// a recession and buy bonds that everybody knows will rise. Run it again after any change to the economy, goods, or
    /// what events do.
    /// </summary>
    internal static class MakePulls
    {
        private const int FirstDay = 200;

        private sealed class Path
        {
            /// <summary>By day since the event.</summary>
            public readonly List<double[]> Levels = new();

            /// <summary>By place in the table: what the public forecast then, by days ahead.</summary>
            public readonly List<double[][]> Forecasts = new();
            public double Size = 1;
        }

        public static int Run(EraPack pack, string file, int seeds)
        {
            EventsSettings events = pack.Settings.Events!;
            ContractsSettings contracts = pack.Settings.Contracts!;
            int[] goods = contracts.Contracts.Where(c => c.Kind == ContractKind.Good).Select(c => c.Of).Distinct().Order().ToArray();
            foreach (EventSettings kind in events.Kinds) kind.Pulls = null;
            List<EventSettings> kinds = events.Kinds.Where(kind => kind.IsRecession || kind.Costs != Fix.Zero || kind.Goods.Count > 0).ToList();
            var paths = new Path[seeds, kinds.Count + 1];
            Parallel.For(0, seeds * (kinds.Count + 1), new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i =>
            {
                int kind = i % (kinds.Count + 1);
                paths[i / (kinds.Count + 1), kind] = Play(pack, (ulong)(20_001 + i / (kinds.Count + 1)), kind == 0 ? "" : kinds[kind - 1].Id, goods);
            });

            var parts = new List<string>();
            for (int k = 1; k <= kinds.Count; k++)
            {
                int now = k;
                double size = Enumerable.Range(0, seeds).Average(i => paths[i, now].Size);
                double Level(int day, int what) => Enumerable.Range(0, seeds).Average(i => paths[i, now].Levels[day][what] - paths[i, 0].Levels[day][what]) / size;
                double Forecast(int mark, int what, int ahead) => Enumerable.Range(0, seeds).Average(i => paths[i, now].Forecasts[mark][what][ahead] - paths[i, 0].Forecasts[mark][what][ahead]) / size;

                // Forecasts are of the base rate, of the ten years' rate, and then of each good.
                double Missed(int mark, int ahead, int forecast, int level) => PullTable.Ahead[ahead] == 0 ? 0 : Level(PullTable.Days[mark] + PullTable.Ahead[ahead], level) - Forecast(mark, forecast, ahead);
                string Line(string name, IEnumerable<double> values) => "\"" + name + "\": [" + string.Join(", ", values.Select(x => Math.Round(x, 5).ToString("0.#####", CultureInfo.InvariantCulture))) + "]";
                string Levels(string name, int what) => Line(name, PullTable.Days.Select(day => Level(day, what)));
                string Misses(string name, int forecast, int level) => Line(name, Enumerable.Range(0, PullTable.Days.Length).SelectMany(mark => Enumerable.Range(0, PullTable.Ahead.Length).Select(ahead => Missed(mark, ahead, forecast, level))));
                int countries = contracts.Countries.Count, firstGood = 6 + countries;
                var text = new StringBuilder("  \"" + kinds[k - 1].Id + "\": {\n    ");
                text.Append(string.Join(",\n    ", Levels("base_rate", 0), Levels("two_years", 1), Levels("ten_years", 2), Levels("thirty_years", 3), Levels("spread", 4), Levels("gold", 5)));
                text.Append(",\n    \"currencies\": {\n      ").Append(string.Join(",\n      ", contracts.Countries.Select((country, i) => Levels(country.Id, 6 + i))));
                text.Append("\n    },\n    \"goods\": {\n      ").Append(string.Join(",\n      ", goods.Select((good, i) => Levels(pack.Settings.Goods!.Settings.Goods[good].Id, firstGood + i))));
                text.Append("\n    },\n    ").Append(Misses("base_rate_missed", 0, 0)).Append(",\n    ").Append(Misses("long_rate_missed", 1, 2));
                text.Append(",\n    \"goods_missed\": {\n      ").Append(string.Join(",\n      ", goods.Select((good, i) => Misses(pack.Settings.Goods!.Settings.Goods[good].Id, 2 + i, firstGood + i))));
                parts.Add(text.Append("\n    }\n  }").ToString());
                Console.WriteLine($"{kinds[k - 1].Id}: base rate after a year {Level(365, 0):P2}, ten years {Level(365, 2):P2}, gold {Level(365, 5):P1}");
            }
            File.WriteAllText(file, "{\n" + string.Join(",\n", parts) + "\n}\n");
            return 0;
        }

        private static Path Play(EraPack pack, ulong seed, string kind, int[] goods)
        {
            var world = new GameWorld(seed, pack.Settings, new RunRules { Mode = GameMode.Sandbox, Surprises = false, WorldEvents = false });
            var path = new Path();
            long first = world.Today.DayNumber + FirstDay + (long)(seed % 28);
            for (int mark = 0; ;)
            {
                world.Tick();
                world.TakeEvents();
                long day = world.Today.DayNumber - first;
                if (world.Hour != 12 || day < 0) continue;
                if (day == 0 && kind.Length > 0)
                {
                    CommandResult result = world.Submit(world.GameOwner, world.Actors.LastNumber(world.GameOwner) + 1, new OwnerAction(OwnerReason.Test, new StartEvent(kind, "", true)));
                    if (!result.Accepted) throw new InvalidOperationException(result.Message);
                    path.Size = (double)world.WorldEvents[^1].Size.ToDecimal();
                }
                path.Levels.Add(Levels(world, goods));
                if (mark < PullTable.Days.Length && day == PullTable.Days[mark])
                {
                    mark++;
                    path.Forecasts.Add(new[] { PullTable.Ahead.Select(ahead => Number(world.Contracts.BaseRateOn(world.Today.AddDays(ahead)))).ToArray(), PullTable.Ahead.Select(ahead => Number(world.Contracts.LongRateIn(ahead))).ToArray() }
                        .Concat(goods.Select(good => PullTable.Ahead.Select(ahead => Number(FixMath.Ln(world.Goods.Goods[good].RealPrice) + world.Contracts.GoodIn(good, ahead))).ToArray())).ToArray());
                }
                if (day == PullTable.LastDay + PullTable.Ahead[^1]) return path;
            }
        }

        private static double Number(Fix value) => (double)value.ToDecimal();

        private static double[] Levels(GameWorld world, int[] goods)
        {
            Fix Years(int years) => world.Assets.GovernmentYield(Fix.FromInt(years));
            return new[] { world.Macro.BaseRate, Years(2), Years(10), Years(30), world.Companies.SpreadLevel, FixMath.Ln(world.Assets.GoldLevel()) }
                .Concat(Enumerable.Range(0, world.Contracts.Foreign.Countries.Count).Select(country => FixMath.Ln(world.Contracts.Foreign.Level(country))))
                .Concat(goods.Select(good => FixMath.Ln(world.Goods.Goods[good].RealPrice))).Select(Number).ToArray();
        }
    }
}
