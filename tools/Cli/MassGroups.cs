using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Businesses that own shares and other businesses. One half looks for tricks: thousands of random moves of money, businesses
    /// and shares, none of which may make the family richer at once. The other half compares investing through a business with
    /// investing the same money yourself.
    /// </summary>
    internal static class MassGroups
    {
        private enum Way { Tricks, Yourself, ThroughBusiness, KeptInBusiness, Holding }

        private sealed record Result(double Growth, bool Balanced, string? Wrong, int Moves, Dictionary<string, int> Kinds);

        public static int Run(EraPack pack, int seeds, int years)
        {
            var timer = Stopwatch.StartNew();
            Way[] ways = Environment.GetEnvironmentVariable("WAY") is string one ? one.Split(',').Select(Enum.Parse<Way>).ToArray() : Enum.GetValues<Way>();
            var results = new Result[ways.Length, seeds];
            Parallel.For(0, ways.Length * seeds, i => results[i / seeds, i % seeds] = Play(pack, (ulong)(i % seeds) + 1, years, ways[i / seeds]));
            Console.WriteLine($"{ways.Length} ways, {seeds} games of {years} years each, in {timer.Elapsed.TotalSeconds:0.0} s. Yearly growth of net worth above inflation, after the tax due when all is sold.");
            var middle = new Dictionary<Way, double>();
            foreach (Way way in ways)
            {
                double[] growth = Enumerable.Range(0, seeds).Select(i => results[Array.IndexOf(ways, way), i].Growth).Order().ToArray();
                middle[way] = growth[seeds / 2];
                Console.WriteLine($"{way,-16} lowest {growth[0],7:0.0%}  middle {growth[seeds / 2],7:0.0%}  highest {growth[^1],7:0.0%}");
            }
            Result[] every = results.Cast<Result>().ToArray();
            foreach (string wrong in every.Where(item => item.Wrong != null).Select(item => item.Wrong!).Take(12)) Console.WriteLine("  " + wrong);
            Console.WriteLine("  moves that were allowed: " + string.Join(", ", every.SelectMany(item => item.Kinds).GroupBy(item => item.Key).Select(kind => kind.Key + " " + kind.Sum(item => item.Value))));
            if (ways.Length < 5) return 0;

            // Prices move so far in two years that the middles of a few games say little. The same game played both ways says more.
            (double Mean, double Chance) Beyond(Way way)
            {
                double[] gaps = Enumerable.Range(0, seeds).Select(i => results[Array.IndexOf(ways, way), i].Growth - results[Array.IndexOf(ways, Way.Yourself), i].Growth).ToArray();
                double mean = gaps.Average();
                return (mean, 2 * Math.Sqrt(gaps.Sum(gap => (gap - mean) * (gap - mean)) / (seeds - 1) / seeds));
            }
            (double Mean, double Chance) through = Beyond(Way.ThroughBusiness), holding = Beyond(Way.Holding);
            Console.WriteLine($"Against yourself in the same game: through a business {through.Mean:0.0%} (chance {through.Chance:0.0%}), through a holding {holding.Mean:0.0%} (chance {holding.Chance:0.0%})");
            var checks = new List<(string Name, bool Passed)>
            {
                ("Every quarter's accounts balance, and no move makes money out of nothing", every.All(item => item.Wrong == null)),
                ("Money is conserved in every game", every.All(item => item.Balanced)),
                ("Buying shares through a business is no more than 2% a year better than buying them yourself, and what chance can add", through.Mean - through.Chance < 0.02 && holding.Mean - holding.Chance < 0.02 && through.Mean < 0.04 && holding.Mean < 0.04),
                ("It is no more than 3% a year worse either", through.Mean > -0.03),
            };
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(check => check.Passed) ? 0 : 1;
        }

        private static Money Worth(GameWorld world)
        {
            Money total = world.NetWorthOf(world.PlayerPerson);
            foreach (Trust trust in world.FamilyOf(world.Player).Trusts) total += world.TrustWorth(trust);
            return total;
        }

        private static Result Play(EraPack pack, ulong seed, int years, Way way)
        {
            var world = new GameWorld(seed, pack.Settings, new RunRules { StartingCash = Money.FromUnits(way == Way.Tricks ? 30_000_000 : 4_000_000), Surprises = false });
            Rng rng = Rng.ForStream(seed, "groups");
            var kinds = new Dictionary<string, int>();
            double before = Real(world);
            int last = world.Today.Year + years, moves = 0;
            string? wrong = null;
            CommandResult Do(Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);
            Do(new OpenBrokerage(Money.FromUnits(1_000)));
            Firm? first = null, holding = null;
            while (world.Today.Year < last)
            {
                world.Tick();
                world.TakeEvents();
                if (world.Hour != 11) continue;
                if (world.Today.Day == 2) foreach (Firm firm in world.Firms.Firms) wrong ??= MassFirms.Check(firm);
                if (way == Way.Tricks)
                {
                    if (world.Today.Year == last - 1 && world.Today.Month == 12) continue;
                    if (world.FamilyOf(world.Player).Children().Count == 0 && world.Today.Day == 1) Do(new PlanChild(true, ""));
                    for (int i = 0; i < 6; i++)
                    {
                        Command? command = Any(world, rng, out Money allowed);
                        if (command == null) continue;
                        Money was = Worth(world);
                        CommandResult result = Do(command);
                        if (!result.Accepted) continue;
                        moves++;
                        kinds[command.Kind] = kinds.GetValueOrDefault(command.Kind) + 1;
                        Money gain = Worth(world) - was;
                        if (gain > allowed + Money.FromUnits(50)) wrong ??= $"seed {seed}, {world.Today}: {command.Kind} gained {gain}: {result.Message}";
                    }
                    continue;
                }
                // No builders: with more money at hand they take on larger jobs, and that would hide what is compared here.
                Money cash = world.GetAccount(world.PlayerCash).Balance;
                if (first == null || first.Owner != world.Player || world.Firms.Find(first.Number) == null)
                {
                    first = world.Firms.Firms.Where(firm => !firm.Kind.Builds && firm.IsForSale && !firm.IsAbroad && firm.Asking > Money.FromUnits(400_000) && firm.Asking < Money.FromUnits(1_500_000) && firm.TalksFrom <= world.Today && firm.LastYear(q => q.OperatingProfit) > firm.Asking * Fix.Ratio(1, 10)).OrderBy(firm => firm.Number).FirstOrDefault();
                    if (first == null || !Do(new BuyFirm(first.Number, first.Asking)).Accepted) { first = null; continue; }
                    FirmPlan plan = first.NextPlan;
                    plan.Payout = Fix.Zero;
                    Do(new SetFirmControl(first.Number, PlanControl.Owner));
                    Do(new SetFirmPlan(first.Number, plan, false));
                    if (way == Way.Holding)
                    {
                        holding = world.Firms.Firms.Where(firm => firm.IsForSale && !firm.IsAbroad && firm.Asking < world.GetAccount(world.PlayerCash).Balance * Fix.Ratio(1, 5) && firm.TalksFrom <= world.Today).OrderBy(firm => firm.Asking).FirstOrDefault();
                        if (holding != null && Do(new BuyFirm(holding.Number, holding.Asking)).Accepted) Do(new MoveFirm(first.Number, holding.Number));
                        else holding = null;
                        if (holding != null) Do(new SetFirmControl(holding.Number, PlanControl.Owner));
                    }
                    Do(new MoveFirmMoney(first.Number, Money.FromUnits(200_000), true));
                    if (way != Way.Yourself) Do(new MoveFirmMoney((holding ?? first).Number, world.GetAccount(world.PlayerCash).Balance - Money.FromUnits(20_000), true));
                    continue;
                }
                if (world.Today.Day != 9 || world.Today.IsWeekend) continue;
                int fund = world.Assets.Find("whole_market_fund");
                long price = world.Exchange.Listings[fund].Last;
                Firm? payer = way == Way.ThroughBusiness ? first : way == Way.Holding ? holding ?? first : null;
                if (payer != null)
                {
                    Money spare = world.Firms.CashOf(payer) - world.Firms.DailyCosts(payer) * Fix.FromInt(60) - (payer == first ? Money.FromUnits(200_000) : Money.Zero);
                    long shares = spare.Cents * 97 / 100 * Exchange.Tick / price;
                    if (shares <= 0) continue;
                    Do(new PlaceOrder("whole_market_fund", TradeSide.Buy, TradeType.Market, shares, 0, false, payer.Number));
                }
                else if (way == Way.Yourself)
                {
                    Money spare = cash - Money.FromUnits(20_000);
                    if (spare <= Money.FromUnits(5_000)) continue;
                    Do(new MoveBrokerageCash(spare, true));
                    Do(new PlaceOrder("whole_market_fund", TradeSide.Buy, TradeType.Market, spare.Cents * 97 / 100 * Exchange.Tick / price, 0, false));
                }
            }
            return new Result(Math.Pow(Math.Max(Real(world), 1) / before, 1.0 / years) - 1, world.LedgerSum() == Money.Zero, wrong, moves, kinds);
        }

        private static double Real(GameWorld world) => Worth(world).Cents / 100.0 / (double)world.Macro.PriceLevel.ToDecimal();

        /// <summary>Something an owner of a group could try. Buying below the asking price may gain a little, everything else nothing.</summary>
        private static Command? Any(GameWorld world, Rng rng, out Money allowed)
        {
            allowed = Money.Zero;
            List<Firm> mine = world.Firms.OwnersFirms(world.Player);
            List<Trust> trusts = world.FamilyOf(world.Player).Trusts;
            Firm? one = mine.Count == 0 ? null : mine[(int)rng.NextBelow(mine.Count)], other = mine.Count == 0 ? null : mine[(int)rng.NextBelow(mine.Count)];
            Money Part(Money of) => Money.Max(Money.FromUnits(1), of * Fix.Ratio(1 + rng.NextBelow(100), 100));
            long roll = rng.NextBelow(100);
            if (one == null || (roll < 6 && mine.Count < 12))
            {
                List<Firm> offers = world.Firms.Firms.Where(firm => firm.IsForSale && !firm.IsAbroad && firm.Asking < Money.FromUnits(6_000_000) && firm.TalksFrom <= world.Today).ToList();
                if (offers.Count == 0) return null;
                Firm pick = offers[(int)rng.NextBelow(offers.Count)];
                allowed = pick.Asking * Fix.Ratio(15, 100);
                return new BuyFirm(pick.Number, pick.Asking, one != null && rng.NextBelow(2) == 0 ? one.Number : 0);
            }
            if (roll < 24) return new MoveFirm(one.Number, other!.Number);
            if (roll < 38)
            {
                // Taking out one that lost value saves tax on the gains of the same quarter.
                allowed = Money.Max(Money.Zero, FirmEngine.Basis(one) - world.Firms.ValueOf(one)) * Fix.Ratio(30, 100);
                return new MoveFirm(one.Number, 0);
            }
            if (roll < 41 && trusts.Count > 0) return new MoveFirm(one.Number, -trusts[(int)rng.NextBelow(trusts.Count)].Number);
            if (roll < 42) return new OpenTrust("Trust " + trusts.Count, "cash", Money.FromUnits(20_000));
            if (roll < 54) return new MoveFirmMoney(one.Number, Part(world.GetAccount(world.PlayerCash).Balance * Fix.Ratio(1, 2)), true);
            if (roll < 66)
            {
                // Early in a year the tax still to come is estimated from a few days, and a payout moves that estimate a little.
                Money taken = Part(world.Firms.CashOf(one));
                allowed = Money.Min(taken * Fix.Ratio(30, 100), Money.FromUnits(1_000));
                return new MoveFirmMoney(one.Number, taken, false);
            }
            if (roll < 72) return new BorrowForFirm(one.Number, Part(world.Firms.LoanFor(one, rng.NextBelow(2) == 0).Most), rng.NextBelow(2) == 0);
            if (roll < 77) return new RepayFirmLoan(one.Number, Part(one.Debt));
            if (roll < 88)
            {
                // The last price moves between what buyers offer and what sellers ask, and with it the value of what is held.
                // After a large trade the two can be some percent apart. That is no money: whoever sells gets the lower one.
                string share = rng.NextBelow(2) == 0 ? "whole_market_fund" : "peach";
                Listing listing = world.Exchange.Listings[world.FindListing(share)];
                Money held = Money.Zero;
                foreach (Firm firm in mine) held += world.Firms.ValueOf(firm);
                // Right after news both have moved, but the last price is still the one from before, until somebody trades.
                long high = listing.Last, low = listing.Last;
                if (listing.SellOrders > 0) high = Math.Max(high, listing.SellAt(0).Price);
                if (listing.BuyOrders > 0) low = Math.Min(low, listing.BuyAt(0).Price);
                Fix apart = Fix.Ratio(high - low, low);
                allowed = Money.Max(world.NetWorthOf(world.PlayerPerson) * Fix.Ratio(1, 100), held * apart);
                return new PlaceOrder(share, rng.NextBelow(3) == 0 ? TradeSide.Sell : TradeSide.Buy, TradeType.Market, 1 + rng.NextBelow(3_000), 0, false, one.Number);
            }
            if (roll < 92) return new SetFirmTax(one.Number, rng.NextBelow(2) == 0);
            if (roll < 95) return new OfferFirm(one.Number, Part(world.Firms.ValueOf(one) * Fix.FromInt(2)));

            // So does selling or closing one at a loss.
            allowed = Money.Max(Money.Zero, FirmEngine.Basis(one) - world.Firms.QuickPrice(one)) * Fix.Ratio(30, 100);
            return roll < 98 ? new SellFirm(one.Number) : (Command)new CloseFirm(one.Number);
        }
    }
}
