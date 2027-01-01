using System;
using System.Collections.Generic;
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
    /// <summary>Pictures of the beaches in summer and winter, from every side, and of homes along them.</summary>
    internal static class BeachPictures
    {
        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot)
        {
            GameWorld world = game.World;
            MapSettings map = world.Estate.Map;
            var tall = new LayoutOptions { Width = 440, Height = 2000, Safe = new Edges(59, 0, 34, 0) };
            var wide = new LayoutOptions { Width = 1400, Height = 2100, Safe = new Edges(59, 0, 34, 0) };
            async Task Show(string place, string name, LayoutOptions? size = null)
            {
                app.Show("property");
                if (place != "property") app.Show(place);
                await shoot(name, size);
            }

            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(900_000_000)));
            List<int> places = Enumerable.Range(0, map.Neighborhoods.Count).Where(n => map.Neighborhoods[n].Shore >= 0).ToList();

            // At noon the beach is seen best.
            while (world.Hour != 13) game.Pass(1);
            for (int month = 0; world.Today.Month != 7 && month < 400; month++) game.Pass(24);
            await Show("property", "beach-property", tall);
            await Show("shore", "beach-list");
            foreach (int place in places)
            {
                string name = map.Neighborhoods[place].Name.ToLowerInvariant().Replace(' ', '-');
                await Show("townmap:" + place, "beach-" + name, wide);
                await Show("townmap:" + place, "beach-" + name + "-phone");
                await Show("town:" + place, "beach-" + name + "-list");
                await Show("city:" + map.Neighborhoods[place].City, "beach-" + name + "-city");
            }
            LotQuote home = (await game.GetShoreAsync()).First(lot => lot.Building == "beach_cottage" && lot.IsOceanfront && lot.ForSale);
            await Show("lot:" + home.Number, "beach-cottage", tall);
            CommandResult result = await game.SubmitAsync(new BuyLot(home.Number, (await game.GetLotAsync(home.Number))!.PriceNow, Money.Zero, 0, true));
            if (!result.Accepted) throw new InvalidOperationException(result.Message);
            await Show("lot:" + home.Number, "beach-own", tall);
            foreach (string building in new[] { "beach_shop", "villa", "hotel", "" })
            {
                LotQuote? lot = (await game.GetShoreAsync()).FirstOrDefault(item => item.Building == building && !item.HasAuction);
                if (lot != null) await Show("lot:" + lot.Number, "beach-lot-" + (building.Length == 0 ? "land" : building), tall);
            }

            // Once around, and then the other times of the day and the year.
            string miami = "townmap:" + places.First(n => map.Shores[map.Neighborhoods[n].Shore].Id == "strand"), north = "townmap:" + places.First(n => map.Cities[map.Neighborhoods[n].City].North > 4000);
            for (int turn = 1; turn < 4; turn++)
            {
                await Show(miami, "beach-before-" + turn, null);
                MapItem item = (await app.BuildAsync()).Page.Items.OfType<MapItem>().First();
                await item.Scene.TurnLeft!.Run();
                await Show(miami, "beach-turn-" + turn, wide);
            }
            await (await app.BuildAsync()).Page.Items.OfType<MapItem>().First().Scene.TurnLeft!.Run();
            while (world.Hour != 22) game.Pass(1);
            await Show(miami, "beach-night", wide);
            while (world.Hour != 13) game.Pass(1);
            for (int day = 0; world.Today.Month != 1 && day < 400; day++) game.Pass(24);
            for (int day = 0; Sky.Over((await game.GetTownAsync(int.Parse(north.Substring(8))))!.Quote.Sky, world.Today, world.Hour, 0).Snow < 0.6f && day < 60; day++) game.Pass(24);
            await Show(north, "beach-winter", wide);
        }
    }
}
