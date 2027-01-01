using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>How often rivals speak, trade places and give up, for a player who gets nowhere and for one who gets rich quickly.</summary>
    internal static class MassRivals
    {
        public static int Run(EraPack pack, int seeds, int years, bool talk)
        {
            foreach (int growth in new[] { 0, 40, 120 })
            {
                var causes = new SortedDictionary<RivalCause, int>();
                int past = 0, beaten = 0, lots = 0, ahead = 0, people = 0, seen = 0;
                for (int seed = 1; seed <= seeds; seed++)
                {
                    var world = new GameWorld((ulong)seed, pack.Settings);
                    long number = 0;
                    var last = new Dictionary<int, GameDate>();
                    for (long hour = 0; hour < years * 365L * 24; hour++)
                    {
                        world.Tick();
                        if (hour % 24 != 0) continue;
                        if (world.Today.Day == 1 && growth > 0)
                        {
                            // Money that grows on its own, so that the race moves.
                            Money add = Money.Max(Money.FromUnits(3_000), world.NetWorthOf(world.PlayerPerson) * Fix.Ratio(growth, 1_200));
                            world.Submit(world.CentralBank, ++number, new TransferMoney(world.MoneyIssuer, world.PlayerCash, add));
                        }
                        foreach (GameEvent item in world.TakeEvents())
                        {
                            if (item.Kind != GameEventKind.Personal || item.Notice.Topic != NoticeTopic.Rival) continue;
                            seen++;
                            if (talk && seed == 1) Console.WriteLine(item.Date.Words + "  " + world.NetWorthOf(world.PlayerPerson).Said + "  " + item.Notice.Text);
                        }
                        foreach (Rival rival in world.Rivals)
                        {
                            if (rival.Remarks.Count == 0) continue;
                            RivalRemark said = rival.Remarks[rival.Remarks.Count - 1];
                            if (last.TryGetValue(rival.Number, out GameDate then) && then == said.On) continue;
                            last[rival.Number] = said.On;
                            causes[said.Cause] = causes.GetValueOrDefault(said.Cause) + 1;
                        }
                    }
                    past += world.PastRivals.Count;
                    beaten += world.PastRivals.Count(item => item.Beaten);
                    people += world.Rivals.Count;
                    lots += world.Rivals.Sum(item => item.Lots.Count);
                    ahead += world.Rivals.Count(item => item.IsAhead);
                    if (talk && seed == 1) foreach (Rival item in world.Rivals) Console.WriteLine("  " + item.Name + ", place " + item.Place + ", rich " + item.Rich + ", " + world.WorthOf(item).Said + ", " + item.Lots.Count + " lots");
                }
                Console.WriteLine("Player grows " + growth + "% a year: " + ((double)seen / seeds / years).ToString("0.0") + " remarks a year, " + ((double)past / seeds).ToString("0.0") + " races over (" + beaten + " of " + past + " won), " + ((double)people / seeds).ToString("0.0") + " rivals at the end, " + ahead + " of " + people + " ahead, " + ((double)lots / Math.Max(1, people)).ToString("0.0") + " buildings each");
                Console.WriteLine("  " + string.Join(", ", causes.Select(item => item.Key + " " + item.Value)));
            }
            return Auctions(pack, seeds, years);
        }

        /// <summary>The same bids at the same auctions, with rivals and without. They should win some, and not make it hopeless.</summary>
        private static int Auctions(EraPack pack, int seeds, int years)
        {
            var results = new List<(int Bids, int Won, double Paid)>();
            foreach ((bool race, int mood) in new[] { (false, 0), (true, 0), (true, -100), (true, 100) })
            {
                int bids = 0, won = 0, lostToRival = 0, remarks = 0;
                double paid = 0;
                for (int seed = 1; seed <= seeds; seed++)
                {
                    var world = new GameWorld((ulong)seed, pack.Settings);
                    long number = 0;
                    world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(400_000_000)));
                    if (!race) world.Submit(world.Player, ++number, new RaceRivals(false));
                    for (long hour = 0; hour < years * 365L * 24; hour++)
                    {
                        world.Tick();
                        if (hour % 24 != 0) continue;
                        foreach (GameEvent item in world.TakeEvents())
                        {
                            if (item.Kind != GameEventKind.Personal) continue;
                            if (item.Notice.Topic == NoticeTopic.Rival) remarks++;
                            if (item.Notice.Text.Contains(" won the auction of ") && !item.Notice.Text.StartsWith("You", StringComparison.Ordinal)) lostToRival++;
                            if (!item.Notice.Text.StartsWith("You won the auction", StringComparison.Ordinal)) continue;
                            won++;
                            paid += (double)item.Notice.Amount.Cents / world.Estate.ValueOf(world.Estate.Find(item.Notice.Listing)!).Cents;
                        }
                        foreach (Rival rival in world.Rivals)
                            if (mood != 0 && rival.Open(world.Today) != null) world.Submit(world.Player, ++number, new AnswerRival(rival.Number, mood > 0 ? RivalAnswer.Kind : RivalAnswer.Tease));
                        if (world.Today.Day != 2) continue;
                        foreach (Tycoon.Sim.Property.Auction auction in world.Estate.Auctions)
                        {
                            if (!world.CanBidIn(world.PlayerPerson, world.Estate.CityOf(auction.Lot))) continue;
                            Money most = Tycoon.Sim.Property.Estate.Rounded(world.Estate.ValueOf(world.Estate.Find(auction.Lot)!) * Fix.Ratio(97, 100));
                            if (world.Submit(world.Player, ++number, new BidAtAuction(auction.Lot, most)).Accepted) bids++;
                        }
                    }
                }
                Console.WriteLine((race ? mood == 0 ? "With rivals" : mood > 0 ? "With rivals, always kind" : "With rivals, always teasing" : "Without rivals") + $": {won} of {bids} auctions won, {lostToRival} lost to a rival, paid {paid / Math.Max(1, won):P1} of the value, {(double)remarks / seeds / years:0.0} remarks a year");
                results.Add((bids, won, paid / Math.Max(1, won)));
            }
            return 0;
        }
    }
}
