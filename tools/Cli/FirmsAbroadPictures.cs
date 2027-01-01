using System;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Pictures of businesses in other countries: comparing them, starting and buying one, and running it.</summary>
    internal static class FirmsAbroadPictures
    {
        private static readonly LayoutOptions Tall = new LayoutOptions { Width = 440, Height = 1900, Safe = new Edges(59, 0, 34, 0) };

        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot)
        {
            GameWorld world = game.World;
            async Task Show(string place, string name, params string[] press)
            {
                app.Show("market");
                app.Show(place);
                if ((await app.PageAsync()).Sheet is { } result) await (result.AllButtons().FirstOrDefault(item => item.Label == "Keep playing")?.Run() ?? Task.FromResult(""));
                app.Show(place);
                foreach (string label in press)
                {
                    var frame = await app.PageAsync();
                    PageButton button = (frame.Sheet ?? frame.Page).AllButtons().FirstOrDefault(item => item.Label == label) ?? throw new InvalidOperationException("No button is called \"" + label + "\".");
                    await button.Run();
                }
                await shoot(name, Tall);
            }
            async Task Do(Command command)
            {
                CommandResult result = await game.SubmitAsync(command);
                if (!result.Accepted) throw new InvalidOperationException(result.Message);
            }
            void Pass(int days)
            {
                for (int tick = 0; tick < days * GameClock.TicksPerDay; tick++) world.Tick();
            }
            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(60_000_000)));
            await Show("firmnations", "firms-abroad-all");
            await Show("firmnation:JPN", "firms-abroad-country");
            await Show("founding:JPN", "firms-abroad-start");
            await Show("founding:JPN:coffee_shop", "firms-abroad-found");
            FirmQuote offer = (await game.GetFirmNationAsync("DEU"))!.ForSale[0];
            await Show("firm:" + offer.Number, "firms-abroad-offer");
            await Show("firms", "firms-abroad-sale");

            async Task Start(string kind, string country, string name)
            {
                StartKindView start = (await game.GetStartsAsync(country)).Kinds.First(item => item.Id == kind);
                await Do(new FoundFirm(kind, country, name, start.SiteCost + start.Reserve + Money.FromUnits(400_000), 0));
            }
            await Start("coffee_shop", "JPN", "Kumo Coffee");
            await Start("bakery", "FRA", "Maison Claire");
            await Start("furniture_maker", "IND", "Banyan Furniture");
            await Do(new BuyFirm(offer.Number, offer.Asking));
            Pass(540);
            FirmQuote mine = (await game.GetFirmsAsync()).Mine.First(firm => firm.Name == "Maison Claire");
            await Show("firm:" + mine.Number, "firms-abroad-mine");
            await Show("firmmoney:" + mine.Number, "firms-abroad-money");
            await Show("firmboss:" + mine.Number, "firms-abroad-boss");
            await Show("firmnation:FRA", "firms-abroad-country-mine");
            await Show("companies", "firms-abroad-list");
            await Show("property", "firms-abroad-map", "World");
            await Show("state:" + (await game.GetCountryAsync()).Abroad.First(state => state.Id == "FRA").Index, "firms-abroad-state");
        }
    }
}
