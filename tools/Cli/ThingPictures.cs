using System;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Boats, cars and art, for sale and owned.</summary>
    internal static class ThingPictures
    {
        public static async Task ShootAsync(AppScreens app, GameSession session, Func<string, LayoutOptions?, Task> shoot)
        {
            LocalGameService game = session.Game!;
            GameWorld world = game.World;
            LayoutOptions Tall(int height) => new LayoutOptions { Width = 440, Height = height, Safe = new Edges(59, 0, 34, 0) };
            app.Show("things");
            await shoot("things-new", null);
            app.Show("thing:megayacht");
            await shoot("thing-too-dear", Tall(1_100));
            world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(3_000_000_000)));
            foreach (string id in new[] { "superyacht", "longjet", "rarewatch", "abstract", "supercar" }) await game.SubmitAsync(new BuyThing(id));
            game.Pass(24 * 95);
            app.Show("things");
            await shoot("things-mine", Tall(1_700));
            foreach (string label in new[] { "Cars", "Aircraft", "Watches", "Jewelry", "Art" })
            {
                await (await app.PageAsync()).Page.AllButtons().First(button => button.Label == label).Run();
                await shoot("things-" + label.ToLowerInvariant(), Tall(2_300));
            }
            foreach (string id in new[] { "superyacht", "longjet", "rarewatch", "abstract", "bluediamond" })
            {
                app.Show("thing:" + id);
                await shoot("thing-" + id, Tall(1_250));
            }
            await shoot("thing-large-text", new LayoutOptions { Width = 390, Height = 2_600, TextScale = 1.9f, Safe = new Edges(50, 0, 34, 0) });
            app.Show("things");
            await shoot("things-small", new LayoutOptions { Width = 375, Height = 812, Safe = new Edges(50, 0, 34, 0) });
            app.Show("profile");
            await shoot("profile", Tall(1_500));
        }
    }
}
