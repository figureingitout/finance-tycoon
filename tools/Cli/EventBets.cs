using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Buys every future, currency and bond fund the day after an event is in the news, in many games, and compares it
    /// with the same game without the event. If prices held all that is known, nothing earns or loses on average.
    /// </summary>
    internal static class EventBets
    {
        private const int FirstDay = 120;
        private static readonly int[] Days = { 20, 60, 120, 180 };

        public static List<(string Name, bool Passed)> Run(EraPack pack, int seeds)
        {
            string[] kinds = pack.Settings.Events!.Kinds.Where(kind => kind.Pulls != null).Select(kind => kind.Id).ToArray();
            (string Name, bool AtOnce)[] arms = kinds.Select(kind => (kind, true)).Prepend(("", true)).Concat(kinds.Select(kind => (kind, false))).ToArray();
            var games = new SortedDictionary<string, double[]>[seeds, arms.Length];
            Parallel.For(0, seeds * arms.Length, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount },
                i => games[i / arms.Length, i % arms.Length] = Play(pack, (ulong)(701 + i / arms.Length), arms[i % arms.Length].Name, arms[i % arms.Length].AtOnce));
            var checks = new List<(string, bool)>();
            for (int a = 1; a < arms.Length; a++)
            {
                Console.WriteLine($"{arms[a].Name}, {(arms[a].AtOnce ? "bought the day after it happened" : "bought the day after the first sign")}. Moves after {string.Join(", ", Days)} days, with what chance alone gives in brackets, for the easiest bets:");
                double worst = 0;
                string worstName = "";
                foreach (string id in games[0, 0].Keys)
                {
                    double swing = games[0, 0][id][^1];
                    double most = 0;
                    var words = new List<string>();
                    for (int d = 0; d < Days.Length; d++)
                    {
                        double[] moves = Enumerable.Range(0, seeds).Select(s => games[s, a][id][d] - games[s, 0][id][d]).Where(x => !double.IsNaN(x)).ToArray();
                        if (moves.Length < seeds / 2) continue;
                        double mean = moves.Average(), luck = Math.Sqrt(moves.Sum(x => (x - mean) * (x - mean)) / Math.Max(1, moves.Length - 1) / moves.Length), usual = swing * Math.Sqrt(Days[d] / 365.0);
                        double sure = Math.Max(0, Math.Abs(mean) - 2 * luck) / usual;
                        words.Add($"{mean,7:P1} ({luck:P1})");
                        most = Math.Max(most, sure);
                        if (sure > worst) (worst, worstName) = (sure, id + " after " + Days[d] + " days");
                    }
                    if (most > 0.03) Console.WriteLine($"    {id,-26}{string.Join("  ", words)}");
                }
                Console.WriteLine($"    Easiest bet beyond chance: {worst:0.00} of a usual swing{(worst > 0 ? ", " + worstName : "")}");
                checks.Add(($"{arms[a].Name}, {(arms[a].AtOnce ? "after it happened" : "after the first sign")}: no bet earns more than half a usual swing", worst < 0.5));
            }
            return checks;
        }

        /// <summary>By name: the move after each number of days, and last the usual swing in a year.</summary>
        private static SortedDictionary<string, double[]> Play(EraPack pack, ulong seed, string kind, bool atOnce)
        {
            var world = new GameWorld(seed, pack.Settings, new RunRules { Mode = GameMode.Sandbox, Surprises = false, WorldEvents = false });
            long first = world.Today.DayNumber + FirstDay + (long)(seed * 17 % 90);
            var start = new SortedDictionary<string, (double Price, GameDate Ends)>(StringComparer.Ordinal);
            var moves = new SortedDictionary<string, double[]>(StringComparer.Ordinal);
            while (true)
            {
                world.Tick();
                world.TakeEvents();
                long day = world.Today.DayNumber - first;
                if (world.Hour != 12 || day < 0) continue;
                if (day == 0 && kind.Length > 0)
                {
                    CommandResult result = world.Submit(world.GameOwner, world.Actors.LastNumber(world.GameOwner) + 1, new OwnerAction(OwnerReason.Test, new StartEvent(kind, "", atOnce)));
                    if (!result.Accepted) throw new InvalidOperationException(result.Message);
                }
                if (day == 1)
                {
                    foreach ((string id, double price, GameDate ends, double swing) in Prices(world))
                    {
                        start[id] = (price, ends);
                        moves[id] = Days.Select(_ => double.NaN).Append(swing).ToArray();
                    }
                }
                int at = Array.IndexOf(Days, (int)day - 1);
                if (at < 0) continue;
                foreach ((string id, double price, GameDate ends, double _) in Prices(world)) if (ends == start[id].Ends) moves[id][at] = Math.Log(price / start[id].Price);
                if (at == Days.Length - 1) return moves;
            }
        }

        private static IEnumerable<(string Id, double Price, GameDate Ends, double Swing)> Prices(GameWorld world)
        {
            foreach (Contract contract in world.Contracts.Contracts)
            {
                if (contract.Settings.Kind is ContractKind.Market or ContractKind.Fund) continue;
                yield return (contract.Id, contract.Value, contract.Ends, (double)contract.Settings.Swing.ToDecimal());
            }
            foreach (Fund fund in world.Assets.Funds)
            {
                if (fund.Settings.Kind == FundKind.Shares) continue;
                double swing = fund.Settings.Kind == FundKind.Gold ? 0.15 : 0.01 * (double)fund.Settings.Reach.ToDecimal();
                yield return (fund.Settings.Id, fund.Value, default, Math.Max(0.01, swing));
            }
        }
    }
}
