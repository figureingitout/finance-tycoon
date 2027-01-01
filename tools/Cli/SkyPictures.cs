using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>The city by day and by night, in rain and snow and in autumn, with the player's name on a few roofs.</summary>
    internal static class SkyPictures
    {
        public static async Task ShootAsync(AppScreens app, GameSession session, Func<string, LayoutOptions?, Task> shoot)
        {
            LocalGameService game = session.Game!;
            GameWorld world = game.World;
            world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(3_000_000_000)));
            game.Pass(1);
            int city = world.Estate.Map.Cities.FindIndex(item => item.State >= 0 && world.Estate.Map.States[item.State].Id == "NY");
            TownView town = (await game.GetTownAsync((await game.GetCityAsync(city))!.Towns[0].Index))!;

            // Some buildings of different heights get the name of their owner.
            string[] names = { "MILLER", "MILLER TOWER", "THE MILLER", "MILLER & CO.", "GRAND MILLER", "M" };
            var signed = new List<int>();
            foreach (string kind in new[] { "skyscraper", "office_tower", "hotel", "apartments", "office_block", "home_tower", "grand_hotel", "shop_row" })
            {
                foreach (LotQuote lot in town.Lots.Where(item => item.Building == kind && !item.Mine).Take(1))
                {
                    LotView view = (await game.GetLotAsync(lot.Number))!;
                    CommandResult bought = await game.SubmitAsync(new BuyLot(lot.Number, view.PriceNow, Money.Zero, 0, false));
                    string? stands = bought.Accepted ? await game.PutSignAsync(lot.Number, names[signed.Count % names.Length]) : null;
                    Console.WriteLine(kind + " " + lot.Address + ": " + bought.Message + " " + stands);
                    if (stands != null) signed.Add(lot.Number);
                }
            }
            string map = "townmap:" + town.Quote.Index;
            var tall = new LayoutOptions { Width = 440, Height = 956, Safe = new Edges(59, 0, 34, 0) };
            SkyPlace place = town.Quote.Sky;

            async Task Find(string name, Func<Sky, GameDate, int, bool> fits, int most = 24 * 420)
            {
                for (int i = 0; i < most; i++)
                {
                    if (fits(Sky.Over(place, world.Today, world.Hour, 0), world.Today, world.Hour))
                    {
                        app.Show("property");
                        app.Show(map);
                        await shoot("sky-" + name, tall);
                        await shoot("sky-" + name + "-wide", new LayoutOptions { Width = 1_200, Height = 1_300 });
                        app.Show("city:" + city);
                        await shoot("sky-" + name + "-city", tall);
                        Console.WriteLine(name + ": " + world.Today.Words + " " + world.Hour + ":00 " + Sky.Over(place, world.Today, world.Hour, 0).Words);
                        return;
                    }
                    game.Pass(1);
                }
                Console.WriteLine("No " + name);
            }

            await Find("snow-day", (sky, day, hour) => sky.Snow > 0.8f && sky.Night == 0 && sky.Weather == Weather.Snow);
            await Find("snow-night", (sky, day, hour) => sky.Snow > 0.6f && sky.Night == 1 && sky.Weather == Weather.Clear);
            await Find("spring-dawn", (sky, day, hour) => day.Month >= 5 && sky.Glow > 0.85f && sky.Clouds < 0.2f && hour < 9);
            await Find("summer-day", (sky, day, hour) => day.Month == 6 && hour == 13 && sky.Weather == Weather.Clear);
            await Find("summer-night", (sky, day, hour) => sky.Night == 1 && sky.Weather == Weather.Clear);
            await Find("rain-evening", (sky, day, hour) => sky.Weather == Weather.Rain && sky.Strength > 0.6f && sky.Night > 0.2f && sky.Night < 0.7f);
            await Find("autumn-day", (sky, day, hour) => sky.Autumn > 0.95f && sky.Night == 0 && sky.Weather == Weather.Clear && hour == 14);
            await Find("autumn-dusk", (sky, day, hour) => sky.Autumn > 0.95f && sky.Glow > 0.8f && hour > 14 && sky.Clouds < 0.3f);
            await Find("winter-plain", (sky, day, hour) => sky.Winter > 0.95f && sky.Snow == 0 && sky.Night == 0 && sky.Weather == Weather.Clear);
            if (signed.Count == 0) return;
            app.Show("property");
            app.Show("lot:" + signed[0]);
            await shoot("sign-lot", new LayoutOptions { Width = 440, Height = 2_600, Safe = new Edges(59, 0, 34, 0) });
            app.ShowSheet("sign:" + signed[0]);
            await shoot("sign-sheet", null);
            app.HideSheets();
            app.Show("profile");
            app.Show("settings");
            await shoot("sky-settings", new LayoutOptions { Width = 440, Height = 2_600, Safe = new Edges(59, 0, 34, 0) });
        }

        /// <summary>The look back at a year that was played like any other.</summary>
        public static async Task ShootYearsAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot)
        {
            int year = game.World.Today.Year;
            while (game.World.Today.Year == year) game.Pass(24);
            app.HideSheets();
            app.Show("portfolio");
            await shoot("year-card", new LayoutOptions { Width = 440, Height = 1_300, Safe = new Edges(59, 0, 34, 0) });
            foreach (YearView past in await game.GetYearsAsync())
            {
                app.ShowSheet("year:" + past.Year);
                await shoot("year-" + past.Year, null);
            }
            app.ShowSheet("year:" + year);
            await shoot("year-small", new LayoutOptions { Width = 375, Height = 812, Safe = new Edges(50, 0, 34, 0) });
            await shoot("year-large-text", new LayoutOptions { Width = 390, Height = 844, TextScale = 1.9f, Safe = new Edges(50, 0, 34, 0) });
            app.HideSheets();
            app.Show("profile");
            await shoot("year-profile", null);
            app.Show("years");
            await shoot("years", null);
        }
    }
}
