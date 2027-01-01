using System;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Giving, names on walls, and what people think of somebody.</summary>
    internal static class GivingPictures
    {
        public static async Task ShootAsync(AppScreens app, GameSession session, Func<string, LayoutOptions?, Task> shoot)
        {
            LocalGameService game = session.Game!;
            GameWorld world = game.World;
            LayoutOptions Tall(int height) => new LayoutOptions { Width = 440, Height = height, Safe = new Edges(59, 0, 34, 0) };
            var small = new LayoutOptions { Width = 390, Height = 2_600, TextScale = 1.9f, Safe = new Edges(50, 0, 34, 0) };
            app.Show("giving");
            await shoot("giving-new", Tall(2_200));
            app.Show("reputation");
            await shoot("reputation-new", Tall(1_700));
            world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(3_000_000_000)));
            string home = world.Estate.Map.Cities[world.PlayerPerson.City].Id;
            foreach (CauseKind cause in world.Giving.Causes)
            {
                app.Show("cause:" + cause.Id);
                await shoot("cause-" + cause.Id, Tall(2_000));
            }
            app.Show("gift:hospital:building");
            await shoot("gift-building", Tall(1_500));
            app.Show("gift:school:country");
            await shoot("gift-country", Tall(1_500));
            app.ShowSheet("give:library");
            await shoot("give-money", null);
            app.ShowSheet("givecity");
            await shoot("give-city", null);

            // Some deals, good ones and a bad one.
            foreach (CauseKind cause in world.Giving.Causes)
            {
                GiftKind building = cause.Gifts.First(gift => gift.IsBuilding);
                await game.SubmitAsync(new GiveNamed(cause.Id, building.Id, home, world.Actors.NameOf(world.Player), cause.Id == "museum"));
                game.Pass(24 * 15);
                await Buy(game, 100);
            }
            await Buy(game, 10);
            NamedGift first = world.NamedGifts[0];
            app.Show("named:" + first.Number);
            await shoot("named-building", Tall(1_400));
            await ToMap(app);
            await shoot("map-works", null);
            for (int quarter = 0; quarter < 12; quarter++)
            {
                game.SkipToNextQuarter();
                await Buy(game, 100);
            }
            app.Show("giving");
            await shoot("giving-names", Tall(2_600));
            await shoot("giving-large-text", small);
            app.Show("reputation");
            await shoot("reputation-trusted", Tall(3_200));
            foreach (NamedGift gift in world.NamedGifts)
            {
                app.Show("named:" + gift.Number);
                await shoot("named-" + gift.Cause, Tall(1_400));
                await ToMap(app);
                await shoot("map-" + gift.Cause, null);
                if (gift == first) app.Show("city:" + gift.City);
                if (gift == first) await shoot("city", Tall(1_900));
            }
            game.Pass(13);
            foreach (NamedGift gift in world.NamedGifts)
            {
                app.Show("named:" + gift.Number);
                await ToMap(app);
                await shoot("day-" + gift.Cause, null);
            }
            app.Show("profile");
            await shoot("profile", Tall(2_200));
            app.Show("taxes");
            await shoot("taxes", Tall(2_200));
            for (int deal = 0; deal < 8; deal++)
            {
                await Buy(game, 100);
                game.Pass(24 * 15);
            }
            for (int month = 0; month < 40 && !world.Estate.Calls.Any(call => world.Estate.CallOf(call.Lot) == call); month++) game.Pass(24 * 15);
            if (world.Estate.Calls.Count == 0) return;
            app.Show("lot:" + world.Estate.Calls[^1].Lot);
            await shoot("called-first", Tall(2_000));
        }

        private static async Task ToMap(AppScreens app) => await (await app.BuildAsync()).Page.AllButtons().First(button => button.Label.Contains("map", StringComparison.OrdinalIgnoreCase)).Run();

        /// <summary>Offers this much of what the owner of the cheapest building at home asks.</summary>
        private static async Task Buy(LocalGameService game, int percent)
        {
            Estate estate = game.World.Estate;
            int first = estate.Map.Cities[game.World.PlayerPerson.City].First;
            Holding? best = null;
            for (int n = first; n < first + MapSettings.PerCity; n++)
                foreach (Lot ground in estate.Lots.In(n))
                {
                    Holding lot = estate.Of(ground);
                    if (lot.Building < 0 || lot.Owner != null || !estate.ListingOf(lot).ForSale || estate.AuctionOf(lot.Lot) != null) continue;
                    if (best == null || estate.ValueOf(lot) < estate.ValueOf(best)) best = lot;
                }
            if (best != null) await game.SubmitAsync(new BuyLot(best.Lot, estate.ListingOf(best).Asking * Fix.Ratio(percent, 100), Money.Zero, 30, false));
        }
    }
}
