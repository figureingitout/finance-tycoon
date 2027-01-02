using System;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Casinos to play in and to own.</summary>
    internal static class CasinoPictures
    {
        public static async Task ShootAsync(AppScreens app, GameSession session, Func<string, LayoutOptions?, Task> shoot)
        {
            LocalGameService game = session.Game!;
            GameWorld world = game.World;
            LayoutOptions Tall(int height) => new LayoutOptions { Width = 440, Height = height, Safe = new Edges(59, 0, 34, 0) };
            var small = new LayoutOptions { Width = 375, Height = 812, Safe = new Edges(50, 0, 34, 0) };
            foreach (CasinoPlace place in world.Settings.Casinos!.Places)
            {
                int town = world.GroundOf(place)!.Value.Neighborhood;
                app.Show("casino:" + place.Id);
                await (await app.BuildAsync()).Page.AllButtons().First(button => button.Label == "Map").Run();
                await shoot("map-" + place.Id, null);
                app.Show("city:" + world.Estate.Map.Neighborhoods[town].City);
                await shoot("city-" + place.Id, Tall(1_900));
                app.Show("town:" + town);
                await shoot("town-" + place.Id, null);
            }
            game.Pass(13);
            foreach (CasinoPlace place in world.Settings.Casinos!.Places)
            {
                app.Show("casino:" + place.Id);
                await shoot("door-" + place.Id, null);
                await (await app.BuildAsync()).Page.AllButtons().First(button => button.Label == "Map").Run();
                await shoot("day-" + place.Id, null);
            }
            app.Show("casinos");
            await shoot("casinos-new", Tall(3_700));
            app.Show("casino:midnight_orchard");
            await shoot("casino-closed", null);
            world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(4_000_000_000)));
            app.Show("casino:midnight_orchard");
            await shoot("nolimit-door", null);
            await game.SubmitAsync(new VisitCasino("midnight_orchard"));
            foreach (string table in new[] { "blackjack", "roulette", "slots", "holdem" })
            {
                app.Show(table);
                if ((await app.BuildAsync()).Page.AllButtons().FirstOrDefault(button => button.Label == "Everything") is PageButton all) await all.Run();
                await shoot("nolimit-" + table, Tall(1_300));
            }
            await game.SubmitAsync(new DealBlackjack(world.BetsFor(world.GuestOf(world.Player)!).Highest));
            while (world.GuestOf(world.Player)!.IsPlaying) await game.SubmitAsync(new PlayBlackjack(BlackjackMove.Stand));
            app.Show("blackjack");
            await shoot("nolimit-after", Tall(1_300));
            await game.SubmitAsync(new LeaveCasino());
            if (world.GetAccount(world.PlayerCash).Balance < Money.FromUnits(4_000_000_000)) world.Submit(world.CentralBank, 2, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(4_000_000_000)));
            app.Show("casino:brass_magpie");
            await shoot("casino-door", null);
            await game.SubmitAsync(new VisitCasino("brass_magpie"));
            await shoot("casino-inside", null);
            app.Show("blackjack");
            await shoot("blackjack-new", null);
            Money bet = Money.FromUnits(500);
            CasinoGuest guest = world.GuestOf(world.Player)!;
            do
            {
                while (guest.IsPlaying) await game.SubmitAsync(new PlayBlackjack(BlackjackMove.Stand));
                await game.SubmitAsync(new DealBlackjack(bet));
            }
            while (!world.CanSplit(guest));
            await shoot("blackjack-hand", null);
            await game.SubmitAsync(new PlayBlackjack(BlackjackMove.Split));
            await shoot("blackjack-split", null);
            while (guest.IsPlaying) await game.SubmitAsync(new PlayBlackjack(BlackjackMove.Hit));
            await shoot("blackjack-done", Tall(1_300));
            await shoot("blackjack-small", small);
            await shoot("blackjack-large-text", new LayoutOptions { Width = 390, Height = 2_000, TextScale = 1.9f, Safe = new Edges(50, 0, 34, 0) });
            app.Show("roulette");
            await shoot("roulette-new", Tall(1_700));
            do await game.SubmitAsync(new SpinRoulette(new RouletteBet(RouletteSpot.Red, 0, bet), new RouletteBet(RouletteSpot.Number, 17, bet)));
            while (guest.Paid <= guest.Staked);
            await shoot("roulette-spun", null);
            app.Show("slots");
            await shoot("slots-new", Tall(1_300));
            foreach (string name in new[] { "bell", "brick", "candle", "diamond" })
            {
                int symbol = world.Settings.Casinos!.Symbols.FindIndex(item => item.Id == name);
                do await game.SubmitAsync(new PullSlots(Money.FromUnits(50)));
                while (guest.Reels.Count(reel => reel == symbol) < 2);
                await shoot("slots-" + name, small);
            }

            // Poker: before, on turn with bets on the table, and after open cards.
            app.Show("holdem");
            await shoot("holdem-new", Tall(1_900));
            async Task Until(Money blind, Func<PokerTable, bool> good)
            {
                for (int hand = 0; hand < 600; hand++)
                {
                    await game.SubmitAsync(new DealHoldem(blind));
                    while (true)
                    {
                        if (good(guest.Poker!)) return;
                        if (!guest.IsPlaying) break;
                        await game.SubmitAsync(new PlayHoldem(PokerMove.Call));
                    }
                }
            }
            Money big = Money.FromUnits(10);
            await Until(big, table => !table.IsOver && table.Board.Count == 0 && table.ToCall(0) > 0);
            await shoot("holdem-first", null);
            await Until(big, table => !table.IsOver && table.Board.Count == 4 && table.ToCall(0) > 0 && table.CanRaise(0));
            await shoot("holdem-turn", Tall(1_300));
            await shoot("holdem-small", small);
            await shoot("holdem-large-text", new LayoutOptions { Width = 390, Height = 2_000, TextScale = 1.9f, Safe = new Edges(50, 0, 34, 0) });
            await Until(big, table => table.IsShown && table.Guest.Won > 0 && table.Seats.Count(seat => !seat.Folded) >= 3);
            await shoot("holdem-won", Tall(1_900));
            app.TablesMove = true;
            app.Show("holdem");
            async Task Watch(string name, string begins, int every, int frames)
            {
                await (await app.BuildAsync()).Page.AllButtons().First(button => button.Label.StartsWith(begins, StringComparison.Ordinal) || button.Label == "Sit down").Run();
                for (int i = 0; i < frames; i++)
                {
                    app.Played(every);
                    await shoot("moving-" + name + "-" + (i + 1), small);
                }
                app.Played(60_000);
            }
            await Watch("holdem-deal", "Next hand", 350, 12);
            if (guest.IsPlaying) await Watch("holdem-call", guest.Poker!.ToCall(0) > 0 ? "Call" : "Check", 450, 12);
            while (guest.IsPlaying) await game.SubmitAsync(new PlayHoldem(PokerMove.Call));
            app.TablesMove = false;

            // The same tables while they move.
            app.TablesMove = true;
            async Task Moments(string page, string name, string begins, params int[] steps)
            {
                app.Show(page);
                await (await app.BuildAsync()).Page.AllButtons().First(button => button.Label.StartsWith(begins, StringComparison.Ordinal)).Run();
                for (int i = 0; i < steps.Length; i++)
                {
                    app.Played(steps[i]);
                    await shoot("moving-" + name + "-" + (i + 1), small);
                }
                app.Played(20_000);
            }
            app.Show("blackjack");
            await Moments("blackjack", "deal", "Deal for", 150, 260, 200, 260, 390, 400);
            if (guest.IsPlaying) await Moments("blackjack", "stand", "Stand", 60, 80, 300, 250, 400, 600);
            app.Show("roulette");
            await (await app.BuildAsync()).Page.AllButtons().First(button => button.Label == "Red").Run();
            await Moments("roulette", "wheel", "Spin for", 30, 900, 1_500, 1_000, 350, 1_300);
            await Moments("slots", "reels", "Pull for", 60, 300, 500, 400, 600, 600);
            app.TablesMove = false;
            await game.SubmitAsync(new LeaveCasino());
            app.Show("casinos");
            await shoot("casinos-after", null);
            app.Show("founding:casino");
            await shoot("founding-casino", Tall(2_000));
            await game.SubmitAsync(new FoundFirm("casino", "west", "Copperfield Palace", Money.FromUnits(200_000_000), 0, city: "neonmere"));
            Firm firm = world.Firms.OwnersFirms(world.Player).First();
            await game.SubmitAsync(new SetFirmBoss(firm.Number, 2, 0));
            CasinoGround ground = world.GroundsOf(firm.Number)[0];
            string door = "casinolot:" + (ground.Neighborhood * LotMaker.NumbersPerPlace + ground.Block * 4);
            foreach ((string name, int days) in new[] { ("begun", 20), ("halfway", firm.Kind.DaysToOpen / 2), ("open", firm.Kind.DaysToOpen / 2) })
            {
                game.Pass(24 * days);
                app.Show("casinos");
                await app.BuildAsync();
                app.Show(name == "open" ? "casino:own-" + firm.Number : door);
                if (name != "open") await shoot("own-" + name, null);
                await (await app.BuildAsync()).Page.AllButtons().First(button => button.Label is "Map" or "Show it on the map").Run();
                await shoot("own-map-" + name, null);
            }
            game.Pass(24 * 700);
            await game.SubmitAsync(new SetTableLimits(firm.Number, TableLimits.High));
            app.Show("firm:" + firm.Number);
            await shoot("casino-own", Tall(2_000));
            app.Show("firmtables:" + firm.Number);
            await shoot("casino-limits", null);
            app.Show("casinos");
            await shoot("casinos-own", null);
        }
    }
}
