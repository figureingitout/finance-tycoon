using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Pictures of the map of the world, a country, its cities, and buildings and an office there.</summary>
    internal static class AbroadPictures
    {
        private static readonly LayoutOptions Tall = new LayoutOptions { Width = 440, Height = 1700, Safe = new Edges(59, 0, 34, 0) };

        private static async Task Press(AppScreens app, string label)
        {
            var frame = await app.PageAsync();
            PageButton? button = (frame.Sheet ?? frame.Page).AllButtons().FirstOrDefault(item => item.Label == label);
            if (button == null) throw new InvalidOperationException("No button is called \"" + label + "\".");
            await button.Run();
        }

        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot)
        {
            GameWorld world = game.World;
            async Task Show(string place, string name, LayoutOptions? size = null)
            {
                app.Show("property");
                if (place != "property") app.Show(place);
                await shoot(name, size);
            }
            async Task Do(Command command)
            {
                CommandResult result = await game.SubmitAsync(command);
                if (!result.Accepted) throw new InvalidOperationException(result.Message);
            }

            CountryView country = await game.GetCountryAsync();
            CityQuote City(string place) => country.Cities.First(item => item.Place == place);
            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(400_000_000)));
            await Show("city:" + City("Munich, Germany").Index, "abroad-city-new", Tall);
            var mine = new List<int>();
            foreach (string place in new[] { "Munich, Germany", "Tokyo, Japan", "Dubai, United Arab Emirates", "S\u00E3o Paulo, Brazil", "Istanbul, Turkey" })
            {
                foreach (TownQuote town in (await game.GetCityAsync(City(place).Index))!.Towns)
                {
                    TownView view = (await game.GetTownAsync(town.Index))!;
                    LotQuote? lot = view.Lots.FirstOrDefault(item => !item.Mine && item.Building.Length > 0 && item.Asking > Money.FromUnits(400_000) && !item.HasAuction && item.Asking < Money.FromUnits(20_000_000));
                    if (lot == null) continue;
                    if (mine.Count == 0)
                    {
                        await Show("lot:" + lot.Number, "abroad-offer", new LayoutOptions { Width = 440, Height = 2600, Safe = new Edges(59, 0, 34, 0) });
                        await Show("buylot:" + lot.Number, "abroad-buy", Tall);
                    }
                    await Do(new BuyLot(lot.Number, (await game.GetLotAsync(lot.Number))!.PriceNow, Money.Zero, 0, false));
                    mine.Add(lot.Number);
                    break;
                }
            }
            CityQuote munich = City("Munich, Germany");
            await Do(new OpenOffice(munich.Id, -1));
            await Do(new StaffOffice(munich.StateId, OfficeJob.DealMaker, 2));
            await Do(new StaffOffice(munich.StateId, OfficeJob.Scout, 3));
            await Show("property", "abroad-home", Tall);
            foreach (string view in new[] { "World", "Europe", "Asia and Australia", "The Americas" })
            {
                app.Show("property");
                await Press(app, view);
                await shoot("abroad-map-" + view.Split(' ')[^1].ToLowerInvariant(), Tall);
            }
            await Show("nations", "abroad-list", Tall);
            foreach (string id in new[] { "DEU", "CHN", "ARE", "SGP", "RUS", "IDN" }) await Show("state:" + country.States.First(state => state.Id == id).Index, "abroad-one-" + id, Tall);
            await Show("lot:" + mine[0], "abroad-mine", Tall);
            await Show("office:" + munich.State, "abroad-office", Tall);
            await Show("trip:" + munich.Index, "abroad-trip", Tall);
            foreach (string place in new[] { "Tokyo, Japan", "Paris, France", "Dubai, United Arab Emirates" })
            {
                CityView city = (await game.GetCityAsync(City(place).Index))!;
                await Show("townmap:" + city.Towns[0].Index, "abroad-town-" + city.Quote.Id);
            }
            await Show("countries", "abroad-money", Tall);
            await Do(new TakeTrip(munich.Id, TripWay.Fly, 3));
            for (int tick = 0; tick < 10 * GameClock.TicksPerDay && !(await game.GetTravelAsync()).IsThere; tick++) world.Tick();
            await Show("travel", "abroad-there", Tall);
            app.Show("property");
            await Press(app, "Europe");
            await shoot("abroad-map-you", Tall);
        }
    }
}
