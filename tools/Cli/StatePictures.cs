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
    /// <summary>Pictures of the map of the country, the states, a trip, moving, and an office with people.</summary>
    internal static class StatePictures
    {
        private static readonly LayoutOptions Tall = new LayoutOptions { Width = 440, Height = 1700, Safe = new Edges(59, 0, 34, 0) };

        public static async Task ShootStartAsync(AppScreens app, Func<string, LayoutOptions?, Task> shoot)
        {
            await Press(app, "Pick another state and city to live in");
            await shoot("states-start", null);
            await Press(app, "See the cities of Texas");
            await shoot("states-start-texas", null);
            await Press(app, "Live in Dallas, TX");
            await shoot("states-start-picked", Tall);
        }

        private static async Task Press(AppScreens app, string spoken)
        {
            var frame = await app.BuildAsync();
            PageButton? button = (frame.Sheet ?? frame.Page).AllButtons().FirstOrDefault(item => item.Spoken == spoken);
            if (button == null) throw new InvalidOperationException("No button says \"" + spoken + "\".");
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
            CityQuote texas = City("Dallas, TX"), away = City("New York, NY");
            await Show("property", "states-new", Tall);
            await Show("move:" + away.Index, "states-move", Tall);
            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(400_000_000)));
            EstateView estate = await game.GetEstateAsync();
            var bought = new HashSet<int>();
            foreach (string place in new[] { "Dallas, TX", "New York, NY", "Miami, FL", "Denver, CO", "Chicago, IL" })
            {
                CityQuote city = City(place);
                foreach (TownQuote town in (await game.GetCityAsync(city.Index))!.Towns)
                {
                    TownView view = (await game.GetTownAsync(town.Index))!;
                    LotQuote? lot = view.Lots.FirstOrDefault(item => !item.Mine && item.Asking > Money.Zero && !item.HasAuction && item.Leaseback.Length == 0 && item.Asking < Money.FromUnits(40_000_000));
                    if (lot == null || !bought.Add(city.Index)) continue;
                    await Do(new BuyLot(lot.Number, (await game.GetLotAsync(lot.Number))!.PriceNow, Money.Zero, 0, false));
                    break;
                }
            }
            await Do(new OpenOffice(away.Id, -1));
            await Do(new StaffOffice(away.StateId, OfficeJob.DealMaker, 2));
            await Do(new StaffOffice(away.StateId, OfficeJob.Scout, 3));
            await Do(new StaffOffice(away.StateId, OfficeJob.Manager, 1));
            await Show("property", "states-property", Tall);
            await Show("property", "states-phone");
            await Show("states", "states-list");
            foreach (string place in new[] { "New York, NY", "Dallas, TX", "Honolulu, HI", "Anchorage, AK", "Los Angeles, CA", "Boston, MA", "Washington, DC" })
            {
                CityQuote? city = country.Cities.FirstOrDefault(item => item.Place == place);
                if (city != null) await Show("state:" + city.State, "states-one-" + city.StateId, Tall);
            }
            await Show("city:" + away.Index, "states-city", Tall);
            await Show("office:" + texas.State, "states-office-closed", Tall);
            await Show("office:" + away.State, "states-office", new LayoutOptions { Width = 440, Height = 2600, Safe = new Edges(59, 0, 34, 0) });
            await Show("offices", "states-offices");
            await Show("travel", "states-travel");
            int there = country.Home == texas.Index ? away.Index : texas.Index;
            await Show("trip:" + there, "states-trip", Tall);
            await Do(new TakeTrip(country.Cities[there].Id, TripWay.Fly, 3));
            await Show("travel", "states-bound");
            for (int tick = 0; tick < 10 * GameClock.TicksPerDay && !(await game.GetTravelAsync()).IsThere; tick++) world.Tick();
            await Show("travel", "states-there");
            estate = await game.GetEstateAsync();
            if (estate.Auctions.Count > 0) await Show("lot:" + estate.Auctions[0].Number, "states-auction", Tall);
        }
    }
}
