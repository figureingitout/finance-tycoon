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
    /// <summary>Follows every share launch, with a few simple bidders who know only what the screens show.</summary>
    internal static class MassLaunches
    {
        private enum Style
        {
            /// <summary>Bids $2,000 for everything and sells the next evening.</summary>
            Small = 0,

            /// <summary>Bids all free cash, split over what is open, and sells the next evening.</summary>
            Large = 1,

            /// <summary>Bids all free cash on the last day, but only when the bank says there are many bids.</summary>
            Picky = 2,

            /// <summary>Like Small, but never sells.</summary>
            Keeper = 3,
        }

        private sealed record Outcome(double Worth, double PriceInRange, double FirstDay, double Granted);
        private sealed record Game(Style Style, double Growth, List<Outcome> Launches, int CalledOff, bool Sound);

        public static int Run(EraPack pack, int seeds, int years)
        {
            var timer = Stopwatch.StartNew();
            Style[] styles = Enum.GetValues<Style>();
            var games = new Game[seeds * styles.Length];
            Parallel.For(0, games.Length, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i => games[i] = Play(pack, (ulong)(i / styles.Length) + 1, styles[i % styles.Length], years));
            Console.WriteLine($"{games.Length} games of {years} years in {timer.Elapsed.TotalSeconds:0.0} s");
            List<Outcome> all = games.SelectMany(g => g.Launches).ToList();
            double[] first = all.Select(o => o.FirstDay).Order().ToArray(), worth = all.Select(o => o.Worth).Order().ToArray();
            double off = games.Sum(g => g.CalledOff) / (double)Math.Max(1, all.Count + games.Sum(g => g.CalledOff));
            Console.WriteLine($"{all.Count / (double)games.Length / years:0.0} launches a year, {off:P0} called off, worth ${worth[0] / 1e6:0} million to ${worth[worth.Length / 2] / 1e6:0} million to ${worth[^1] / 1e9:0} billion");
            Console.WriteLine($"First day: lowest {first[0]:P0}, a tenth below {first[first.Length / 10]:P0}, middle {first[first.Length / 2]:P1}, mean {first.Average():P1}, a tenth above {first[first.Length * 9 / 10]:P0}, highest {first[^1]:P0}, {first.Count(f => f < 0) / (double)first.Length:P0} fall");
            foreach (Style style in styles)
            {
                double[] results = games.Where(g => g.Style == style).Select(g => Math.Pow(Math.Max(0.0001, g.Growth), 1.0 / years) - 1).Order().ToArray();
                Outcome[] got = games.Where(g => g.Style == style).SelectMany(g => g.Launches).Where(o => o.Granted > 0).ToArray();
                Console.WriteLine($"{style,-8} return per year {results[0],7:P1} {results.Average(),7:P1} {results[^1],7:P1}, got {got.Select(o => o.Granted).DefaultIfEmpty().Average():P0} of each bid, weighted first day {got.Sum(o => o.Granted * o.FirstDay) / Math.Max(0.0001, got.Sum(o => o.Granted)):P1}");
            }
            double Mean(Style style) => games.Where(g => g.Style == style).Average(g => Math.Pow(Math.Max(0.0001, g.Growth), 1.0 / years) - 1);
            var checks = new List<(string Name, bool Passed)>
            {
                ("Money, shares and company books add up in every game", games.All(g => g.Sound)),
                ("Two to eight launches a year", all.Count / (double)games.Length / years is > 2 and < 8),
                ("Between 3% and 30% are called off", off is > 0.03 and < 0.30),
                ("The first day gains 2% to 20% on average, and at least one in five falls", first.Average() is > 0.02 and < 0.20 && first.Count(f => f < 0) > first.Length / 5),
                ("Bidding for everything with a lot of money earns less than 10% a year", Mean(Style.Large) < 0.10),
                ("Picking launches with many bids earns less than 14% a year", Mean(Style.Picky) < 0.14),
            };
            foreach ((string name, bool passed) in checks) Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name);
            return checks.All(c => c.Passed) ? 0 : 1;
        }

        private static Game Play(EraPack pack, ulong seed, Style style, int years)
        {
            var world = new GameWorld(seed, pack.Settings, new RunRules { Surprises = false });
            Money start = Money.FromUnits(style is Style.Small or Style.Keeper ? 50_000 : 2_000_000);
            world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, start));
            long number = 0;
            void Do(Command command)
            {
                CommandResult result = world.Submit(world.Player, ++number, command);
                if (result.Code != CommandCode.Accepted) throw new InvalidOperationException(result.Message);
            }
            Do(new OpenBrokerage(start));
            var outcomes = new List<Outcome>();
            var fresh = new Dictionary<int, (long Price, double Granted)>();
            var bids = new Dictionary<string, long>();
            int off = 0;
            bool sound = true;
            long end = years * 365L * GameClock.TicksPerDay;
            while (world.CurrentTick < end)
            {
                world.Tick();
                foreach (GameEvent item in world.TakeEvents())
                {
                    if (item.Kind != GameEventKind.CompanyNews) continue;
                    if (item.Company.Kind == CompanyNewsKind.LaunchCalledOff) off++;
                    if (item.Company.Kind != CompanyNewsKind.Launched) continue;
                    int at = item.Company.Listing;
                    long got = world.Broker.SharesOf(world.PlayerBroker!, at);
                    long asked = bids.GetValueOrDefault(world.Companies.At(at)!.Settings.Id);
                    fresh[at] = (world.Exchange.Listings[at].Last, asked == 0 ? 0 : got / (double)asked);
                }
                if (world.Hour != GameClock.MarketCloseHour - 1 || world.Today.IsWeekend) continue;
                foreach ((int at, (long price, double granted)) in fresh.ToArray())
                {
                    Listing listing = world.Exchange.Listings[at];
                    double worth = listing.Last / 10_000.0 * world.Companies.At(at)!.Shares;
                    outcomes.Add(new Outcome(worth, 0, listing.Last / (double)price - 1, granted));
                    fresh.Remove(at);
                    long held = world.Broker.SharesOf(world.PlayerBroker!, at);
                    if (held > 0 && style != Style.Keeper) Do(new PlaceOrder(world.IdOf(at), TradeSide.Sell, TradeType.Market, held, 0, false));
                    sound &= world.Exchange.CountShares(at) == listing.Shares && listing.Shares == world.Companies.At(at)!.Shares;
                }
                foreach (Launch launch in world.Launches)
                {
                    if (launch.Bids.Count > 0 || world.Today < launch.Closes.AddDays(-1)) continue;
                    if (style == Style.Picky && world.BidsSoFar(launch) < Fix.FromInt(2)) continue;
                    Money free = world.Broker.FreeCash(world.PlayerBroker!), spend = style is Style.Small or Style.Keeper ? Money.Min(free, Money.FromUnits(2_000)) : free;
                    long limit = launch.High * 11 / 10, shares = Math.Min(launch.Offered / 4, spend.Cents * 100 / limit);
                    if (shares <= 0) continue;
                    Do(new BidForLaunch(launch.Number, shares, limit));
                    bids[launch.Settings.Id] = shares;
                }
            }
            sound &= world.LedgerSum() == Money.Zero;
            double now = world.NetWorthOf(world.PlayerPerson).ToDecimalDouble() - 0;
            return new Game(style, now / start.ToDecimalDouble(), outcomes, off, sound);
        }

        private static double ToDecimalDouble(this Money amount) => amount.Cents / 100.0;
    }
}
