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
    /// <summary>Pictures of the ranch country outside a few cities, and of buying a ranch and animals for it.</summary>
    internal static class RanchPictures
    {
        private const int FilmSeconds = 14;

        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot)
        {
            GameWorld world = game.World;
            var tall = new LayoutOptions { Width = 440, Height = 2300, Safe = new Edges(59, 0, 34, 0) };
            async Task Show(string place, string name, LayoutOptions? size = null)
            {
                app.Show("property");
                if (place != "property") app.Show(place);

                // A goal that was reached in between opens by itself.
                if ((await app.BuildAsync()).Sheet?.Help is PageButton close) await close.Run();
                await shoot(name, size);
            }
            async Task Sheet(string sheet, string name)
            {
                app.ShowSheet(sheet);
                await shoot(name, tall);
                await (await app.BuildAsync()).Sheet!.Help!.Run();
            }
            async Task Do(Command command)
            {
                CommandResult result = await game.SubmitAsync(command);
                if (!result.Accepted) throw new InvalidOperationException(result.Message);
            }

            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(400_000_000)));
            game.Pass(16);
            CountryView country = await game.GetCountryAsync();
            await Show("property", "ranch-property", tall);
            await Show("ranches", "ranch-list");
            var wide = new LayoutOptions { Width = 1500, Height = 1000, Safe = new Edges(59, 0, 34, 0) };
            foreach (string state in new[] { "TX", "KY", "AZ", "MT", "CO", "GA" })
            {
                if (country.Cities.Find(item => item.StateId == state) is not CityQuote city) continue;
                CityView view = (await game.GetCityAsync(city.Index))!;
                await Show("city:" + city.Index, "ranch-city-" + state, tall);
                await Show("town:" + view.Outside!.Index, "ranch-land-" + state);
                await Show("townmap:" + view.Outside.Index, "ranch-map-" + state, wide);
            }

            CityView texas = (await game.GetCityAsync(country.Cities.Find(item => item.StateId == "TX")!.Index))!;
            TownView land = (await game.GetTownAsync(texas.Outside!.Index))!;
            LotQuote lot = land.Lots.Where(item => item.Building.StartsWith("ranch", StringComparison.Ordinal) && !item.HasAuction).OrderByDescending(item => item.FieldsWide * item.FieldsDeep).First();
            await Show("lot:" + lot.Number, "ranch-offer", tall);
            await Do(new BuyLot(lot.Number, (await game.GetLotAsync(lot.Number))!.PriceNow, Money.Zero, 0, true));
            await Show("lot:" + lot.Number, "ranch-empty", tall);
            await Sheet("animals:" + lot.Number, "ranch-animals");
            RanchView ranch = (await game.GetLotAsync(lot.Number))!.Ranch!;
            await Do(new BuyAnimals(lot.Number, "cattle", ranch.Animals[0].Fed * 6 / 10));
            await Do(new BuyAnimals(lot.Number, "horses", Math.Min(8, (await game.GetLotAsync(lot.Number))!.Ranch!.Animals.Find(item => item.Id == "horses")!.Fed)));
            await Sheet("herd:" + lot.Number + "-cattle", "ranch-herd");
            await Sheet("herd:" + lot.Number + "-goats", "ranch-goats");
            void Until(int month, int day)
            {
                while (world.Today.Month != month || world.Today.Day < day) game.Pass(24);
            }
            Until(4, 3);
            await Show("lot:" + lot.Number, "ranch-own", tall);
            await Show("property", "ranch-property-own", tall);
            MapWriter.Film = FilmSeconds * 30;
            await Show("townmap:" + land.Quote.Index, "ranch-film");
            await Show("lot:" + lot.Number, "ranch-film-own");
            MapWriter.Film = 0;
            Until(6, 3);
            await Show("townmap:" + land.Quote.Index, "ranch-summer");
            Until(10, 3);
            await Show("lot:" + lot.Number, "ranch-fall", tall);
            Until(1, 15);
            CityView snow = (await game.GetCityAsync(country.Cities.Find(item => item.StateId == "CO")!.Index))!;
            await Show("townmap:" + snow.Outside!.Index, "ranch-map-winter", wide);
        }
    }
}
