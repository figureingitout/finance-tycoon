using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Pictures of the grand streets, the list of luxury buildings, and living in a mansion.</summary>
    internal static class GrandPictures
    {
        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot)
        {
            GameWorld world = game.World;
            var tall = new LayoutOptions { Width = 440, Height = 2000, Safe = new Edges(59, 0, 34, 0) };
            async Task Show(string place, string name, LayoutOptions? size = null)
            {
                app.Show("property");
                if (place != "property") app.Show(place);
                await shoot(name, size);
            }
            async Task OnMap(LotQuote lot, string name)
            {
                await Show("lot:" + lot.Number, name + "-lot", tall);
                await (await app.BuildAsync()).Page.AllButtons().First(button => button.Label == "Show it on the map").Run();
                await shoot(name + "-map", null);
            }

            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(9_000_000_000)));
            await Show("property", "grand-property");
            await Show("grand", "grand-list");
            await Show("ranches", "grand-ranches");
            IReadOnlyList<LotQuote> all = await game.GetGrandAsync();
            foreach (string kind in new[] { "villa", "mansion", "estate", "skyscraper", "grand_hotel", "resort", "luxury_tower", "gallery", "residence", "grand_mall", "ranch", "ranch_house" })
            {
                LotQuote? lot = all.FirstOrDefault(item => item.Building == kind && !item.HasAuction);
                if (lot != null) await OnMap(lot, "grand-" + kind);
            }
            foreach (int city in new[] { 0, 7, 14, 22 })
            {
                foreach (TownQuote town in (await game.GetCityAsync(city))!.Towns) await shootTown(town.Index);
            }
            async Task shootTown(int town)
            {
                await Show("townmap:" + town, "grand-town-" + town, new LayoutOptions { Width = 1000, Height = 1500, Safe = new Edges(59, 0, 34, 0) });
            }
            LotQuote home = all.First(item => (item.Building == "mansion" || item.Building == "estate") && !item.HasAuction && item.Leaseback.Length == 0);
            CommandResult result = await game.SubmitAsync(new BuyLot(home.Number, (await game.GetLotAsync(home.Number))!.PriceNow, Money.Zero, 0, true));
            if (!result.Accepted) throw new InvalidOperationException(result.Message);
            await Show("home", "grand-home");
            await Show("lot:" + home.Number, "grand-own", tall);
        }
    }
}
