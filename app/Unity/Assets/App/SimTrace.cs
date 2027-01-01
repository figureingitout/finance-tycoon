using System;
using System.Collections.Generic;
using System.Reflection;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.App
{
    /// <summary>Plays the same first day on every kind of computer and writes down what it comes to.</summary>
    public static class SimTrace
    {
        private static GameWorld WorldOf(LocalGameService game) => (GameWorld)typeof(LocalGameService).GetProperty("World", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(game)!;

        public static void Day(EraPack pack, bool watched, int frame, Action<string> log)
        {
            var game = new LocalGameService(1, pack, new RunRules { Start = "graduate", PlayerName = "Alex Reed", StartingCash = Money.FromUnits(50_000) });
            GameWorld world = WorldOf(game);
            log("day, watched " + watched + ", frame " + frame + ", pack " + pack.Settings.ContentVersion);
            log("  start " + world.StateHash().ToString("x16"));
            log("  " + game.SubmitAsync(new OpenBrokerage(Money.FromUnits(20_000))).Result.Message);
            log("  " + game.SubmitAsync(new PlaceOrder("halewright", TradeSide.Buy, TradeType.Market, 5, 0, false)).Result.Message);
            if (watched) game.Watch("halewright");
            int hour = -1;
            var seen = new HashSet<string>();
            while (world.Hour < 12)
            {
                game.Update(frame);
                Movers(game, world, seen, log);
                if (world.Hour == hour) continue;
                hour = world.Hour;
                log("  " + hour + ":" + world.Minute + " " + world.StateHash().ToString("x16"));
            }
        }

        /// <summary>Says when something has moved by a quarter since the last close.</summary>
        public static void Movers(LocalGameService game, GameWorld? world, HashSet<string> seen, Action<string> log)
        {
            world ??= WorldOf(game);
            foreach (QuoteView quote in game.GetMarketAsync().Result.Quotes)
            {
                if (quote.PreviousClose <= 0 || quote.Price * 4 > quote.PreviousClose * 3 || !seen.Add(quote.Id)) continue;
                log("  FELL " + world.Today.Words + " " + world.Hour + ":" + world.Minute + " " + quote.Id + " " + quote.PreviousClose + " to " + quote.Price + " watched " + world.Watched.Count);
            }
        }
    }
}
