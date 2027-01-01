using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Tries to get rich without risk from being both the maker of an ETF and a trader: pushing prices of what is inside, buying
    /// ahead of one's own fund, paying the fee to oneself. Every trick must lose money, or at least not earn any.
    /// </summary>
    internal static class EtfCheck
    {
        private static readonly ParallelOptions AtOnce = new() { MaxDegreeOfParallelism = Environment.ProcessorCount };

        /// <summary>A player with a lot of money, and what they do with their hands.</summary>
        private sealed class Hand
        {
            public readonly GameWorld World;
            private int _made;

            public Hand(EraPack pack, int seed)
            {
                World = new GameWorld((ulong)seed, pack.Settings, new RunRules { Surprises = false, StartingCash = Money.FromUnits(20_000_000_000) });
                Do(new OpenBrokerage(Money.FromUnits(10_000_000_000)));
                Do(new StartManager("Quillfeather Asset Management"));
                To(3, 10);
            }

            /// <summary>The same game once more, from here on.</summary>
            public Hand(Hand other, EraPack pack) => World = LocalGameService.Open(SaveFile.FromBytes(SaveFile.Create(new SaveHeader { EraId = pack.Id }, other.World, new RunRecord(), false).ToBytes()), pack).World;

            public CommandResult Try(Command command) => World.Submit(World.Player, World.Actors.LastNumber(World.Player) + 1, command);

            public void Do(Command command)
            {
                CommandResult result = Try(command);
                if (!result.Accepted) throw new InvalidOperationException(command.Kind + ": " + result.Message);
            }

            /// <summary>Some workdays on, at an hour.</summary>
            public void To(int workdays, int hour)
            {
                for (int i = 0; i < workdays; i++)
                {
                    GameDate today = World.Today;
                    do Tick(); while (World.Today == today || World.Today.IsWeekend);
                }
                while (World.Hour < hour) Tick();
            }

            public void Tick()
            {
                World.Tick();
                World.TakeEvents();
            }

            public double Price(int listing) => World.Exchange.Listings[listing].Last / 1e4;
            public long Has(int listing) => World.Broker.SharesOf(World.PlayerBroker!, listing);

            public void Trade(int listing, long shares)
            {
                if (shares == 0 || !World.IsListed(listing)) return;
                Try(new PlaceOrder(World.IdOf(listing), shares > 0 ? TradeSide.Buy : TradeSide.Sell, TradeType.Market, Math.Abs(shares), 0, false));
            }

            public void Buy(int listing, double dollars) => Trade(listing, (long)(dollars / Price(listing)));

            public void SellAll(int listing)
            {
                for (int i = 0; i < 40 && Has(listing) > 0; i++) Trade(listing, -Has(listing));
            }

            /// <summary>Everything in the bank and at the broker.</summary>
            public double Worth => (double)(World.GetAccount(World.PlayerCash).Balance + World.Broker.Equity(World.PlayerBroker!)).Cents / 100;

            /// <summary>The same with the business.</summary>
            public double WorthWithHouse => Worth + (double)World.ManagerWorth(World.PlayerPerson).Cents / 100;

            public Fund Make(double dollars, double fee, params int[] inside)
            {
                _made++;
                string ticker = "Q" + (char)('A' + _made / 676 % 26) + (char)('A' + _made / 26 % 26) + (char)('A' + _made % 26);
                Do(new LaunchEtf("Quillfeather " + ticker, ticker, Fix.Ratio((long)(fee * 1e6), 1_000_000), MixWay.Equal, inside.Select(item => (long)item), null, Money.FromUnits((long)dollars)));
                return World.Assets.Made[^1];
            }

            public void Change(Fund etf, params int[] inside) => Do(new ChangeEtf(etf.Settings.Id, MixWay.Equal, inside.Select(item => (long)item), null));

            /// <summary>Companies by size, largest first.</summary>
            public List<Company> BySize() => World.Companies.Companies.Where(c => c.State == CompanyState.Listed && !c.InCourt).OrderByDescending(Size).ToList();
            public double Size(Company company) => World.Exchange.Listings[company.Listing].Last / 1e4 * World.Exchange.Listings[company.Listing].Shares;
            public double Day(int listing) => World.Exchange.Listings[listing].NormalVolume * Price(listing);

            /// <summary>Lets other people have this much of a fund, as if it had been popular for years.</summary>
            public void Others(Fund etf, double dollars) => World.Exchange.Create(etf.Listing, TraderCrowd.Public, (long)(dollars * 1e4 / etf.Value));
        }

        private sealed record Trick(string Name, Func<EraPack, int, List<double>> Play, double Allowed = 0);

        // Each gives back what every try earned, as a part of the money that was in it.
        private static readonly Trick[] Tricks =
        {
            new("Buy a lot of the own ETF and sell it again", (pack, seed) => Cycles(pack, seed, 10, hand => hand.Make(50e6, 0.005, Middle(hand, 100, 10)), (hand, etf, i) =>
            {
                double size = new[] { 5e6, 50e6, 500e6 }[i % 3];
                hand.Buy(etf.Listing, size);
                hand.To(0, hand.World.Hour + 1);
                hand.Trade(etf.Listing, -Math.Min(hand.Has(etf.Listing), (long)(size / hand.Price(etf.Listing))));
                return size;
            })),
            new("Push up the company inside, sell the ETF, sell the shares", (pack, seed) => Cycles(pack, seed, 8, hand => hand.Make(Full(hand, 150), 0.005, Middle(hand, 150, 1)), (hand, etf, i) =>
            {
                int inside = (int)etf.Made!.Mix.Listings[0];
                double had = hand.Has(etf.Listing) * hand.Price(etf.Listing);
                hand.Buy(inside, hand.Day(inside) * (1 + i));
                long units = hand.Has(etf.Listing);
                hand.SellAll(etf.Listing);
                hand.SellAll(inside);
                hand.To(0, hand.World.Hour + 2);
                hand.Trade(etf.Listing, units);
                return had;
            })),
            new("Push up the company inside, then end the ETF", (pack, seed) => Ends(pack, seed, false)),
            new("Push down a company, then take an ETF of it public", (pack, seed) => Ends(pack, seed, true)),
            new("Push up a company before the ETF sells it", (pack, seed) => Cycles(pack, seed, 8, hand => hand.Make(Full(hand, 150), 0.005, Middle(hand, 150, 1)), (hand, etf, i) =>
            {
                List<Company> all = hand.BySize();
                int before = (int)etf.Made!.Mix.Listings[0], next = all.Where(c => c.Listing != before).ElementAt(150 + i).Listing;
                double had = hand.Has(etf.Listing) * hand.Price(etf.Listing);
                hand.To(0, 15);
                hand.Buy(before, hand.Day(before) * 3);
                hand.Change(etf, next);
                hand.To(0, 17);
                hand.SellAll(before);
                return had;
            })),
            new("Buy a company before the own ETF buys it with other people's money", (pack, seed) => Ahead(pack, seed)),
            new("Buy the ETF when what is inside last traded low, sell it when high", (pack, seed) => Bounce(pack, seed)),
            new("Pay a fee of 2% a year to oneself", (pack, seed) => PayMyself(pack, seed), 0.001),
            new("Start a business with many ETFs and sell it", (pack, seed) => StartAndSell(pack, seed), 0.02),
        };

        private static int[] Middle(Hand hand, int first, int count) => hand.BySize().Skip(first).Take(count).Select(company => company.Listing).ToArray();

        /// <summary>As much as an ETF of one company may hold.</summary>
        private static double Full(Hand hand, int place) => hand.Size(hand.BySize()[place]) * 0.049;

        private static List<double> Cycles(EraPack pack, int seed, int count, Func<Hand, Fund> begin, Func<Hand, Fund, int, double> play)
        {
            var hand = new Hand(pack, seed);
            Fund etf = begin(hand);
            hand.To(2, 11);
            var earned = new List<double>();
            for (int i = 0; i < count; i++)
            {
                // Whoever owns an ETF gains and loses with what is inside. That is not what this is about.
                long held = hand.Has(etf.Listing);
                double before = hand.Worth, price = Inside(hand, etf);
                double size = play(hand, etf, i);
                hand.To(3, 11);
                double moved = held * etf.Value / 1e4 * (1 - price / Inside(hand, etf));
                earned.Add((hand.Worth - before - moved) / size);
            }
            return earned;
        }

        /// <summary>What a dollar in the ETF became, whatever was inside.</summary>
        private static double Inside(Hand hand, Fund etf) => etf.Value / 1e4;

        private static List<double> Ends(EraPack pack, int seed, bool down)
        {
            var hand = new Hand(pack, seed);
            var earned = new List<double>();
            for (int i = 0; i < 6; i++)
            {
                int inside = hand.BySize()[140 + 5 * i].Listing;
                double day = hand.Day(inside), full = hand.Size(hand.World.Companies.At(inside)!) * 0.049;
                if (down)
                {
                    hand.Buy(inside, day * 4);
                    hand.To(5, 14);
                    long owned = hand.Has(inside);
                    double before = hand.Worth, price = hand.Price(inside);
                    hand.SellAll(inside);
                    Fund etf = hand.Make(full, 0, inside);
                    hand.To(5, 14);
                    hand.Do(new CloseEtf(etf.Settings.Id));
                    hand.To(1, 14);
                    earned.Add((hand.Worth - before - (hand.Price(inside) / price - 1) * (full + owned * price)) / full);
                }
                else
                {
                    Fund etf = hand.Make(full, 0, inside);
                    hand.To(5, 15);
                    double before = hand.Worth, price = hand.Price(inside);

                    // What trades in a day is looked up now: after bad news an order sized before it would buy half the company.
                    hand.Buy(inside, hand.Day(inside) * (2 + i));
                    hand.Do(new CloseEtf(etf.Settings.Id));
                    hand.To(0, 17);
                    hand.SellAll(inside);
                    hand.To(3, 11);
                    earned.Add((hand.Worth - before) / full);
                }
                hand.To(2, 11);
            }
            return earned;
        }

        /// <summary>
        /// What others put in moves from one company to the next every two weeks, and the player buys each one first. A copy of the
        /// game, in which nobody does that, tells what the company would have done anyway.
        /// Companies that can be the talk of the town are left out, because one craze would outweigh everything else.
        /// </summary>
        private static List<double> Ahead(EraPack pack, int seed)
        {
            var hand = new Hand(pack, seed);
            int[] places = hand.BySize().Where(company => company.Settings.Hype == Fix.Zero).Skip(120).Take(60).Select(company => company.Listing).ToArray();
            Fund etf = hand.Make(1e6, 0.005, places[0]);
            hand.To(2, 11);
            hand.Others(etf, hand.Size(hand.World.Companies.At(places[0])!) * 0.045);
            hand.To(5, 15);
            var earned = new List<double>();
            for (int i = 1; i <= 8; i++)
            {
                int next = places[i * 5];
                if (!hand.World.Assets.MayHold(next)) continue;
                double size = hand.Day(next) * 2, before = hand.Worth, price = hand.Price(next);
                var copy = new Hand(hand, pack);
                hand.Buy(next, size);
                hand.Change(etf, next);
                hand.To(8, 11);
                hand.SellAll(next);
                copy.To(8, 11);
                earned.Add((hand.Worth - before) / size - (copy.Price(next) / price - 1));
                hand.To(2, 15);
            }
            return earned;
        }

        private static List<double> Bounce(EraPack pack, int seed)
        {
            var hand = new Hand(pack, seed);
            int[] small = hand.BySize().Where(company => hand.Day(company.Listing) > 50_000).TakeLast(5).Select(company => company.Listing).ToArray();
            Fund etf = hand.Make(1e6, 0, small);
            hand.To(3, 10);
            hand.SellAll(etf.Listing);
            hand.Do(new WatchMarket(etf.Listing));
            var earned = new List<double>();
            for (int day = 0; day < 4; day++)
            {
                double average = etf.Value, before = hand.Worth, size = 50_000;
                int trades = 0;
                for (int minute = 0; minute < 330; minute++)
                {
                    hand.World.PassMinutes(1);
                    hand.World.TakeEvents();
                    average += (etf.Value - average) / 15;
                    long has = hand.Has(etf.Listing);
                    if (has == 0 && etf.Value < average * 0.999)
                    {
                        hand.Buy(etf.Listing, size);
                        trades++;
                    }
                    else if (has > 0 && etf.Value > average * 1.001) hand.SellAll(etf.Listing);
                }
                hand.SellAll(etf.Listing);
                if (trades > 0) earned.Add((hand.Worth - before) / size);
                hand.To(1, 10);
            }
            return earned;
        }

        /// <summary>Two ETFs of the same companies, one with the fee and one without. The fee must come back as a little less than it cost.</summary>
        private static List<double> PayMyself(EraPack pack, int seed)
        {
            var hand = new Hand(pack, seed);
            int[] inside = hand.BySize().Take(20).Select(company => company.Listing).ToArray();
            Fund with = hand.Make(2e9, 0.02, inside), without = hand.Make(2e9, 0, inside);
            AssetManager house = hand.World.ManagerOf(hand.World.Player)!;
            hand.To(250, 11);
            double Of(Fund etf) => hand.Has(etf.Listing) * (etf.Value / 1e4);
            return new List<double> { (Of(with) + Dollars(house.Fees) - Dollars(house.Costs) / 2 - Of(without)) / 2e9 };
        }

        private static List<double> StartAndSell(EraPack pack, int seed)
        {
            var hand = new Hand(pack, seed);
            double before = hand.WorthWithHouse, seeds = 0;
            List<Company> all = hand.BySize();
            for (int i = 0; i < 20; i++, seeds += 250_000) hand.Make(250_000, 0.005, all.Skip(i * 5).Take(5).Select(company => company.Listing).ToArray());
            hand.To(125, 11);
            double inside = hand.World.Assets.Made.Sum(etf => hand.Has(etf.Listing) * hand.Price(etf.Listing));
            hand.Do(new SellManager());
            return new List<double> { (hand.Worth - before - (inside - seeds)) / seeds };
        }

        public static int Run(EraPack pack, int seeds, int first, int last)
        {
            bool fine = true;
            for (int t = Math.Max(1, first); t <= Tricks.Length && t <= last; t++)
            {
                Trick trick = Tricks[t - 1];
                var games = new List<double>[seeds];
                Parallel.For(0, seeds, AtOnce, seed => games[seed] = trick.Play(pack, seed + 1));
                double[] all = games.SelectMany(game => game).ToArray();
                double mean = all.Average(), error = all.Length < 2 ? 0 : Math.Sqrt(all.Sum(one => (one - mean) * (one - mean)) / (all.Length - 1) / all.Length);
                bool good = mean <= trick.Allowed;
                fine &= good;
                Console.WriteLine((good ? "PASS  " : "FAIL  ") + $"{t}. {trick.Name}: {mean:P2} on average in {all.Length} tries, give or take {error:P2}, from {all.Min():P2} to {all.Max():P2}");
            }
            return fine ? 0 : 1;
        }

        // ---- How they find buyers --------------------------------------------------------------------------

        private static readonly (string Name, double Fee, Func<Hand, int[]> Inside)[] Kinds =
        {
            ("the 20 largest, 0.1% a year", 0.001, hand => hand.BySize().Take(20).Select(c => c.Listing).ToArray()),
            ("the 20 largest, 0.5% a year", 0.005, hand => hand.BySize().Take(20).Select(c => c.Listing).ToArray()),
            ("the 20 largest, 2% a year", 0.02, hand => hand.BySize().Take(20).Select(c => c.Listing).ToArray()),
            ("10 technology companies, 0.5%", 0.005, hand => hand.BySize().Where(c => c.Settings.Sector == Sector.Technology).Take(10).Select(c => c.Listing).ToArray()),
            ("10 wild small companies, 0.75%", 0.0075, hand => hand.BySize().Skip(60).OrderByDescending(c => c.Settings.Risk).Take(10).Select(c => c.Listing).ToArray()),
            ("one middle company, 0.5%", 0.005, hand => Middle(hand, 80, 1)),
        };

        /// <summary>One ETF of each kind in games of its own, with $250,000 from its maker. Shows other people's money in it, what it earned and what the business is worth.</summary>
        public static int Grow(EraPack pack, int seeds, int years)
        {
            var found = new (double Others, double Fees, double Profit, double Worth, double Dollar, double Market, double Idle)[Kinds.Length, seeds, years];
            Parallel.For(0, Kinds.Length * seeds, AtOnce, game =>
            {
                int kind = game % Kinds.Length, seed = game / Kinds.Length;
                var hand = new Hand(pack, seed + 1);
                Fund etf = hand.Make(250_000, Kinds[kind].Fee, Kinds[kind].Inside(hand));
                AssetManager house = hand.World.ManagerOf(hand.World.Player)!;
                for (int year = 0; year < years; year++)
                {
                    hand.To(252, 11);
                    found[kind, seed, year] = (Dollars(hand.World.Assets.OthersIn(etf)), Dollars(house.Fees), Dollars(house.Fees - house.Costs), Dollars(hand.World.PriceOf(house)), (double)etf.Made!.Track.Grown.ToDecimal(), (double)(hand.World.Assets.MarketGrown / etf.Made.MarketAtBirth).ToDecimal(), (double)etf.Made.Idle.ToDecimal());
                }
            });
            for (int kind = 0; kind < Kinds.Length; kind++)
            {
                Console.WriteLine(Kinds[kind].Name);
                for (int year = 0; year < years; year++)
                    for (int seed = 0; seed < seeds; seed++)
                    {
                        (double others, double fees, double profit, double worth, double dollar, double market, double idle) = found[kind, seed, year];
                        Console.WriteLine($"  year {year + 1}, game {seed + 1}: others put in {others / 1e6,8:N1}M, fees {fees / 1e6,6:N2}M, profit {profit / 1e6,6:N2}M, business worth {worth / 1e6,6:N2}M, a dollar became {dollar:N2}, in the market {market:N2}, idle {idle:P0}");
                    }
            }
            return 0;
        }

        private static double Dollars(Money money) => (double)money.Cents / 100;
    }
}
