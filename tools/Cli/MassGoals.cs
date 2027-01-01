using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Plays whole runs toward a goal with simple computer players, to see how long the goals on offer take. None of
    /// them times the market, runs a listed company or borrows, so a person who plays well gets there sooner.
    /// </summary>
    internal static class MassGoals
    {
        private enum Plan
        {
            /// <summary>Works, studies, and puts what is left into a fund every month.</summary>
            Investor = 0,

            /// <summary>The same, but buys up to five small businesses first.</summary>
            Owner = 1,

            /// <summary>Buys every business that earns well, and the fund with the rest.</summary>
            Builder = 2,
        }

        private static readonly long[] Goals = { 100_000, 1_000_000, 10_000_000, 100_000_000, 1_000_000_000 };

        private sealed class Game
        {
            public Plan Plan;
            public readonly double[] Reached = Goals.Select(_ => -1.0).ToArray();
            public double Worth, WonAfter = -1;
            public long Place;
            public int Firms, Earned;
            public bool Sound = true, Honest = true;
            public string Title = "";
        }

        public static int Run(EraPack pack, int seeds, int years, int first)
        {
            var timer = Stopwatch.StartNew();
            Plan[] plans = Enum.GetValues<Plan>();
            var games = new Game[seeds * plans.Length];
            Parallel.For(0, games.Length, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i => games[i] = Play(pack, (ulong)(first + i / plans.Length), plans[i % plans.Length], years));
            Console.WriteLine($"{games.Length} runs of {years} years in {timer.Elapsed.TotalSeconds:0.0} s");
            foreach (Plan plan in plans)
            {
                Game[] mine = games.Where(g => g.Plan == plan).ToArray();
                Console.WriteLine($"{plan,-9} ends with ${Middle(mine.Select(g => g.Worth)):N0} (${mine.Min(g => g.Worth):N0} to ${mine.Max(g => g.Worth):N0}), place {Middle(mine.Select(g => (double)g.Place)):N0}, {mine.Average(g => g.Firms):0} businesses, {mine.Average(g => g.Earned):0} achievements, {string.Join(", ", mine.GroupBy(g => g.Title).Select(g => g.Key + " " + g.Count()))}");
                for (int i = 0; i < Goals.Length; i++)
                {
                    double[] when = mine.Where(g => g.Reached[i] >= 0).Select(g => g.Reached[i]).Order().ToArray();
                    if (when.Length > 0) Console.WriteLine($"          ${Goals[i],13:N0} in {when.Length,3} of {mine.Length}, after {when[0]:0.0} to {when[^1]:0.0} years, middle {when[when.Length / 2]:0.0}");
                }
            }
            Game[] Of(Plan plan) => games.Where(g => g.Plan == plan).ToArray();
            double Ends(Plan plan) => Middle(Of(plan).Select(g => g.Worth));
            var checks = new List<(string Name, bool Passed)>
            {
                ("Money adds up in every run", games.All(g => g.Sound)),
                ("A goal counts exactly when it is reached, and the result never changes after that", games.All(g => g.Honest)),
                ("Steady saving alone makes a million in most runs of 30 years", years < 30 || Of(Plan.Investor).Count(g => g.Reached[1] >= 0) > seeds / 2),

                // Somebody who starts right before a few very good years on the stock market is a little faster: 4.8 years in one of 45 runs.
                ("The first million usually takes at least 5 years without borrowing or luck in trading", Enum.GetValues<Plan>().All(plan => Middle(Of(plan).Select(g => g.Reached[1] < 0 ? years : g.Reached[1])) > 5)),
                ("It takes at least 4 years in every run", games.All(g => g.Reached[1] is < 0 or > 4)),
                ("Neither saving nor owning businesses leaves the other far behind", years < 20 || (Ends(Plan.Builder) / Ends(Plan.Investor) is > 0.5 and < 4 && Ends(Plan.Owner) / Ends(Plan.Investor) is > 0.5 and < 4)),
            };
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(c => c.Passed) ? 0 : 1;
        }

        private static double Middle(IEnumerable<double> values)
        {
            double[] sorted = values.Order().ToArray();
            return sorted[sorted.Length / 2];
        }

        private static Game Play(EraPack pack, ulong seed, Plan plan, int years)
        {
            string[] starts = pack.Settings.Life.Starts.Select(s => s.Id).ToArray();
            var world = new GameWorld(seed, pack.Settings, new RunRules { Mode = GameMode.WealthTarget, Target = Money.FromUnits(1_000_000), Start = starts[(int)(seed % (ulong)starts.Length)] });
            var life = new LifePlayer(world, plan == Plan.Owner ? PlayStyle.Owner : PlayStyle.Skilled);
            var game = new Game { Plan = plan };
            var marks = new RunMarks();
            GameDate first = world.Today;
            CommandResult Do(Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);
            Money won = Money.Zero;
            while (world.Today.DayNumber < first.DayNumber + years * 365L)
            {
                Money before = world.Hour == 23 ? world.NetWorthOf(world.PlayerPerson) : Money.Zero;
                world.Tick();
                life.Act();
                if (world.Hour == 11 && world.Today.Day <= 7 && world.Today.Weekday == 2) Invest(world, plan, Do);
                if (world.Hour != 0) continue;
                foreach (GameEvent _ in world.TakeEvents()) { }
                double at = (world.Today.DayNumber - first.DayNumber) / 365.0;
                Money worth = world.NetWorthOf(world.PlayerPerson);
                marks.Look(world, worth);
                for (int i = 0; i < Goals.Length; i++) if (game.Reached[i] < 0 && worth >= Money.FromUnits(Goals[i])) game.Reached[i] = at;
                if (world.Goal.IsDone && game.WonAfter < 0)
                {
                    game.WonAfter = at;
                    won = world.Goal.Worth;
                    game.Honest &= won >= world.Rules.Target;
                }
                game.Honest &= world.Goal.IsDone == game.Reached[1] >= 0 && (!world.Goal.IsDone || world.Goal.Worth == won);
            }
            Money end = world.NetWorthOf(world.PlayerPerson);
            game.Worth = end.Cents / 100.0;
            game.Place = world.PlaceOf(end);
            game.Firms = world.HasFirms ? world.Firms.OwnedBy(world.Player) : 0;
            game.Earned = marks.Earned.Count;
            game.Title = Honors.TitleOf(end);
            game.Sound = world.LedgerSum() == Money.Zero;
            return game;
        }

        /// <summary>Once a month: buy a business that is worth it, then put what is left over into a fund of large companies.</summary>
        private static void Invest(GameWorld world, Plan plan, Func<Command, CommandResult> act)
        {
            if (!world.PlayerPerson.HasBrokerage || world.PlayerBroker == null) return;
            Money Cash() => world.GetAccount(world.PlayerCash).Balance;
            Money kept = world.Life.MonthlySpending(world.PlayerPerson) * Fix.FromInt(4);
            int owned = world.Firms.OwnedBy(world.Player);
            if (plan == Plan.Builder)
            {
                for (int round = 0; round < 3; round++)
                {
                    Money most = (Cash() - kept) * Fix.Ratio(85, 100);
                    Firm? best = null;
                    Fix bestReturn = Fix.Ratio(12, 100);
                    foreach (Firm firm in world.Firms.Firms)
                    {
                        if (firm.Owner != null || !firm.IsForSale || firm.IsAbroad || firm.Asking > most || firm.TalksFrom > world.Today) continue;
                        Money earns = firm.LastYear(q => q.Profit) - (firm.RunByOwner ? world.Firms.Managers(firm)[0].YearlyPay : Money.Zero);
                        Fix part = Fix.Ratio(earns.Cents, firm.Asking.Cents);
                        if (part <= bestReturn) continue;
                        best = firm;
                        bestReturn = part;
                    }
                    if (best == null || !act(new BuyFirm(best.Number, best.Asking)).Accepted) break;
                    act(new SetFirmPlan(best.Number, best.NextPlan, true));
                }
            }
            if (plan == Plan.Builder)
            {
                // Saves on for a business that is within reach, rather than putting everything into the fund.
                Money reach = (Cash() - kept) * Fix.FromInt(3);
                foreach (Firm firm in world.Firms.Firms)
                {
                    if (firm.Owner != null || !firm.IsForSale || firm.IsAbroad || firm.Asking > reach) continue;
                    Money earns = firm.LastYear(q => q.Profit) - (firm.RunByOwner ? world.Firms.Managers(firm)[0].YearlyPay : Money.Zero);
                    if (Fix.Ratio(earns.Cents, firm.Asking.Cents) > Fix.Ratio(12, 100)) return;
                }
            }

            // Someone who still wants to buy businesses keeps saving for the next one.
            if (plan != Plan.Investor && owned < 5) return;
            Money spare = Cash() - kept;
            if (spare > Money.FromUnits(500)) act(new MoveBrokerageCash(spare, true));
            int fund = world.Assets.Find("whole_market_fund");
            long price = world.Exchange.Listings[fund].Last, shares = (long)((decimal)world.Broker.Cash(world.PlayerBroker).Cents * 97m / price);
            if (shares > 0) act(new PlaceOrder("whole_market_fund", TradeSide.Buy, TradeType.Market, shares, 0, false));
        }
    }
}
