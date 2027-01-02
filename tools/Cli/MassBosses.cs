using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Players with $20 billion take over a company and run it in different ways.</summary>
    internal static class MassBosses
    {
        private enum Style
        {
            /// <summary>Buys the same part and leaves the company to its managers.</summary>
            Owner = 0,

            /// <summary>Follows advisers without any skill in telling good advice from bad.</summary>
            Novice = 1,

            /// <summary>Follows advisers with a management skill of 90.</summary>
            Skilled = 2,

            /// <summary>Top prices, low pay, no research, and everything paid out.</summary>
            Milker = 3,

            /// <summary>Spends as much as possible on everything.</summary>
            Spender = 4,

            /// <summary>As much debt as allowed, used to buy back shares.</summary>
            Borrower = 5,

            /// <summary>Buys 4.9%, makes an offer, takes it back and sells.</summary>
            Raider = 6,

            /// <summary>Sells new shares every year and keeps the money in the company.</summary>
            Issuer = 7,
        }

        private sealed record Game(Style Style, bool Won, bool Rival, double Premium, double Growth, bool Sound);

        /// <param name="part">1 plays the styles that are clearly better or worse, and 2 those that only many games tell from chance. Both play the idle owner.</param>
        /// <param name="parts">1 plays all at once.</param>
        public static int Run(EraPack pack, int seeds, int years, int part = 1, int parts = 1)
        {
            var timer = Stopwatch.StartNew();
            Style[] styles = Enum.GetValues<Style>().Where(style => parts == 1 || style == Style.Owner || (style is Style.Novice or Style.Issuer) == (part == 2)).ToArray();

            // What skill adds, or blind trust, or new shares, is small next to what luck does: twenty games of these say one thing and the next twenty the opposite.
            // The other styles show themselves in fewer.
            int few = Math.Max(1, seeds / 4);
            (ulong Seed, Style Style)[] wanted = Enumerable.Range(1, seeds).SelectMany(seed => styles.Where(style => seed <= few || style is Style.Owner or Style.Skilled or Style.Novice or Style.Issuer).Select(style => ((ulong)seed, style))).ToArray();
            var games = new Game[wanted.Length];
            Parallel.For(0, games.Length, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i => games[i] = Play(pack, wanted[i].Seed, wanted[i].Style, years));
            Console.WriteLine($"{games.Length} games of {years} years in {timer.Elapsed.TotalSeconds:0.0} s");
            double Mean(Style style, int first = int.MaxValue) => games.Where((g, i) => g.Style == style && wanted[i].Seed <= (ulong)first && (g.Won || style == Style.Raider)).Select(g => g.Growth).DefaultIfEmpty(1).Average();
            foreach (Style style in styles)
            {
                Game[] mine = games.Where(g => g.Style == style).ToArray();
                double[] growth = mine.Where(g => g.Won || style == Style.Raider).Select(g => g.Growth).Order().DefaultIfEmpty(1).ToArray();
                Console.WriteLine($"{style,-9} won {mine.Count(g => g.Won)} of {mine.Length}, {mine.Count(g => g.Rival)} with a rival, paid {mine.Where(g => g.Won).Select(g => g.Premium).DefaultIfEmpty().Average():P0} extra, money grew x{growth[0]:0.00} to x{growth[growth.Length / 2]:0.00} to x{growth[^1]:0.00}, mean x{growth.Average():0.00}");
            }
            // One company that goes up eightfold outweighs all others in a plain average. So these owners are compared with idle ones of the same companies.
            double[] Pairs(Style style) => Enumerable.Range(1, seeds).Select(seed => (Mine: games.Where((g, i) => g.Won && wanted[i] == ((ulong)seed, style)).ToArray(), Idle: games.Where((g, i) => g.Won && wanted[i] == ((ulong)seed, Style.Owner)).ToArray()))
                .Where(pair => pair.Mine.Length == 1 && pair.Idle.Length == 1).Select(pair => Math.Log(Math.Max(0.05, pair.Mine[0].Growth) / Math.Max(0.05, pair.Idle[0].Growth))).ToArray();
            double Better(Style style) => Math.Exp(Pairs(style).DefaultIfEmpty(0).Average()) - 1;

            // What luck does to that number: four times eighty pairs of the same style came out at -15%, -7%, -4% and +19%.
            double Chance(Style style)
            {
                double[] all = Pairs(style);
                double mean = all.DefaultIfEmpty(0).Average();
                return Math.Sqrt(all.Sum(pair => (pair - mean) * (pair - mean)) / Math.Max(1, all.Length - 1) / Math.Max(1, all.Length));
            }
            double[] pairs = Pairs(Style.Skilled);
            double skill = Better(Style.Skilled);
            foreach (Style style in styles.Where(style => style is not (Style.Owner or Style.Raider))) Console.WriteLine($"{style,-9} does {Better(style):P0} better than an idle owner of the same company in the usual game, give or take {Chance(style):P0}");
            if (styles.Contains(Style.Skilled)) Console.WriteLine($"With skill the same company does {skill:P0} better in the usual game, and it does better in {pairs.Count(p => p > 0)} of {pairs.Length}.");
            var checks = new List<(string Name, bool Passed)>
            {
                ("Money, shares and company books add up in every game", games.All(g => g.Sound)),
                ("Most offers that the board backs work", games.Count(g => g.Won) > (games.Length - games.Count(g => g.Style == Style.Raider)) * 6 / 10),
            };
            void Check(Style style, string name, Func<bool> passed)
            {
                if (styles.Contains(style)) checks.Add((name, passed()));
            }

            Check(Style.Novice, "Following advice blindly does not beat leaving it alone by much", () => Better(Style.Novice) - Chance(Style.Novice) < 0.1);
            Check(Style.Skilled, "Good advice ruins hardly anyone", () => games.Count(g => g.Style == Style.Skilled && g.Won && g.Growth < 0.05) <= Math.Max(1, seeds / 20));
            Check(Style.Skilled, "Skill beats leaving it alone", () => skill > 0.05);
            Check(Style.Milker, "Squeezing a company dry does not pay", () => Mean(Style.Milker) < Mean(Style.Owner, few) * 1.05);
            Check(Style.Spender, "Spending on everything does not pay", () => Mean(Style.Spender) < Mean(Style.Owner, few) * 1.05);
            Check(Style.Borrower, "Debt and buybacks are no free money", () => Mean(Style.Borrower) < Mean(Style.Owner, few) * 1.12);
            Check(Style.Issuer, "Selling new shares is no free money", () => Better(Style.Issuer) < 0.05);
            Check(Style.Raider, "Offers that are taken back lose money", () => Mean(Style.Raider) < 1.0);
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(c => c.Passed) ? 0 : 1;
        }

        private static Game Play(EraPack pack, ulong seed, Style style, int years)
        {
            var world = new GameWorld(seed, pack.Settings, new RunRules { Surprises = false });
            Money start = Money.FromUnits(20_000_000_000);
            world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, start));
            CommandResult Do(Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);
            Do(new OpenBrokerage(start));
            Company[] fitting = world.Companies.Companies.Where(c => (double)c.Value * c.Shares / 10_000 is > 0.4e9 and < 12e9).ToArray();
            Company target = fitting[(int)(seed * 7 % (ulong)fitting.Length)];
            string id = target.Settings.Id;
            int at = target.Listing;
            double price = 0, before = 0, end0 = 0;
            bool rival = false, won = false, sound = true;
            void To(int hour)
            {
                do
                {
                    world.Tick();
                    foreach (GameEvent item in world.TakeEvents()) { }
                }
                while (world.Hour != hour || world.Today.IsWeekend);
            }
            void Days(int days) { for (int i = 0; i < days; i++) To(16); }
            double Money0() => world.Broker.Equity(world.PlayerBroker!).Cents / 100.0;
            To(11);
            double cost = 0;
            if (style == Style.Raider)
            {
                double begin = Money0();
                for (int round = 0; round < years && target.State == CompanyState.Listed; round++)
                {
                    for (int day = 0; day < 15; day++)
                    {
                        long wanted = target.Shares * 49 / 1000 - world.Broker.SharesOf(world.PlayerBroker!, at);
                        if (wanted > 0) Do(new PlaceOrder(id, TradeSide.Buy, TradeType.Market, Math.Min(wanted, world.Exchange.Listings[at].NormalVolume / 2), 0, false));
                        To(11);
                    }
                    long last = world.Exchange.Listings[at].Last;
                    Do(new MakeOffer(id, Exchange.RoundPrice(Math.Max(last * 14 / 10, world.BoardPrice(target))), Fix.Ratio(6, 10)));
                    Days(3);
                    Do(new WithdrawOffer(id));
                    for (int day = 0; day < 40 && world.Broker.SharesOf(world.PlayerBroker!, at) > 0; day++)
                    {
                        Do(new PlaceOrder(id, TradeSide.Sell, TradeType.Market, Math.Min(world.Broker.SharesOf(world.PlayerBroker!, at), world.Exchange.Listings[at].NormalVolume / 2), 0, false));
                        To(11);
                    }
                }
                double worth = (double)target.Value * Math.Max(1, target.Shares) / 10_000;
                return new Game(style, false, false, 0, 1 + (Money0() - begin) / Math.Max(1e9, worth * 0.05), world.LedgerSum() == Money.Zero);
            }

            for (int tries = 0; tries < 4 && !won && target.State == CompanyState.Listed; tries++)
            {
                before = world.Exchange.Listings[at].Last;
                long offer = world.BoardPrice(target);
                CommandResult made = Do(new MakeOffer(id, Math.Max(offer, (long)before), Fix.Ratio(70, 100)));
                if (!made.Accepted) { Days(1); continue; }
                while (world.OfferFor(at) is TakeoverOffer open)
                {
                    if (open.Rival >= 0)
                    {
                        rival = true;
                        if (!Do(new MakeOffer(id, Exchange.RoundPrice(open.RivalPrice * 103 / 100), Fix.Ratio(70, 100))).Accepted) break;
                    }
                    price = world.OfferFor(at)!.Price;
                    To(11);
                }
                Days(1);
                won = target.Boss == world.Player.Value;
                if (won) break;
                Days(8);
            }
            if (!won) return new Game(style, false, rival, 0, 1, sound);
            cost = world.PlayerBroker!.Lots.Where(l => l.Listing == at).Sum(l => l.Cost.Cents / 100.0);
            end0 = Money0() - world.Broker.HeldValue(world.PlayerBroker!).Cents / 100.0;
            long until = world.CurrentTick + years * 365L * GameClock.TicksPerDay;
            int quarter = 0;
            while (world.CurrentTick < until && target.State == CompanyState.Listed && target.Boss == world.Player.Value)
            {
                To(11);
                int now = world.Today.Year * 4 + world.Today.Quarter;
                if (now != quarter)
                {
                    quarter = now;
                    var plan = CompanyPlan.Usual(target.Settings);
                    if (style is Style.Novice or Style.Skilled)
                        for (int i = 0; i < CompanyPlan.Levers; i++) plan[(PlanLever)i] = world.Companies.Advice(target, (PlanLever)i, style == Style.Skilled ? Fix.Ratio(9, 10) : Fix.Zero, seed, world.Today);
                    if (style == Style.Milker)
                    {
                        (plan.Price, plan.Pay, plan.Staff, plan.Research, plan.Marketing, plan.Expansion, plan.Payout) = (Fix.Ratio(115, 100), Fix.Ratio(70, 100), Fix.Ratio(80, 100), Fix.Zero, Fix.Ratio(40, 100), Fix.Zero, Fix.One);
                    }
                    if (style == Style.Spender) (plan.Pay, plan.Staff, plan.Research, plan.Marketing, plan.Expansion) = (Fix.Ratio(130, 100), Fix.Ratio(120, 100), Fix.FromInt(2), Fix.Ratio(160, 100), Fix.FromInt(2));
                    if (style == Style.Borrower) (plan.Debt, plan.Buybacks) = (Fix.Max(Fix.One, plan.Debt * Fix.FromInt(2)), Fix.One);
                    if (style == Style.Issuer) plan.Buybacks = Fix.Zero;
                    Do(new SetCompanyPlan(id, plan, style == Style.Owner));
                    if (style == Style.Issuer && world.Today >= world.MayIssueFrom(target) && world.PartOf(world.Player, target) > Fix.Ratio(61, 100)) Do(new IssueShares(id, Fix.Ratio(10, 100)));
                }
                sound &= world.Exchange.CountShares(at) == target.Shares;
            }
            sound &= world.LedgerSum() == Money.Zero && world.Companies.Companies.All(c => c.Statements.All(s => s.Equity == s.Assets - s.Debt));
            double gained = Money0() - end0 - cost;
            return new Game(style, true, rival, price / before - 1, Math.Max(0, 1 + gained / cost), sound);
        }
    }
}
