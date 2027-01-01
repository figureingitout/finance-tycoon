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
    /// <summary>Pictures of goods between countries: what pays, one good everywhere, buying, sending, and loads on the map of the world.</summary>
    internal static class TradePictures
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
                foreach (string label in press) await Press(label);
                await shoot(name, Tall);
            }
            async Task Press(string label)
            {
                var frame = await app.PageAsync();
                PageButton button = (frame.Sheet ?? frame.Page).AllButtons().FirstOrDefault(item => item.Label == label) ?? throw new InvalidOperationException("No button is called \"" + label + "\".");
                await button.Run();
            }
            async Task Do(Command command)
            {
                CommandResult result = await game.SubmitAsync(command);
                if (!result.Accepted) throw new InvalidOperationException(result.Message);
            }
            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(3_000_000)));
            await Show("shipping", "trade-start");
            await Show("good:motors", "trade-good");
            await Show("goodabroad:motors", "trade-good-all");
            await Show("goodabroad:grain", "trade-good-sell", "Sell there");
            await Show("import:motors:DEU", "trade-buy", "$50,000");
            await Show("state:" + (await game.GetCountryAsync()).States.First(state => state.Id == "JPN").Index, "trade-country");

            async Task Import(string good, string country, string region, string way, int dollars)
            {
                ImportView view = (await game.GetImportAsync(good, country, region, way, 0))!;
                await Do(new BuyAbroad(good, region, country, way, dollars * 100_000L / view.Price.Cents));
            }
            async Task Buy(string good, string region, int dollars) => await Do(new BuyGoods(good, region, dollars * 100_000L / (await game.GetKeepAsync(good, region, 0))!.Price.Cents));
            await Buy("grain", "south", 60_000);
            await Buy("chips", "west", 80_000);
            await Import("motors", "CHN", "west", "ship", 90_000);
            await Import("coffee", "BRA", "south", "ship", 40_000);
            await Show("kept:grain:south", "trade-send", "Sell in another country");
            await Do(new SendAbroad("grain", "south", "JPN", "ship", (await game.GetKeepAsync("grain", "south", 0))!.Kept));
            Pass(5);
            await Import("motors", "DEU", "east", "ship", 70_000);
            await Import("aluminum", "ARE", "east", "ship", 50_000);
            Pass(4);
            await Do(new SendAbroad("chips", "west", "IND", "plane", (await game.GetKeepAsync("chips", "west", 0))!.Kept));
            FirmQuote? mine = (await game.GetFirmsAsync()).Mine.FirstOrDefault();
            if (mine != null)
            {
                foreach (MaterialView material in (await game.GetFirmAsync(mine.Number))!.Materials)
                {
                    if (!material.CanOrder) continue;
                    await Show("firmorder:" + mine.Number + ":" + material.Good, "trade-order", "Other countries");
                    break;
                }
            }
            Pass(3);
            await Show("shipping", "trade-loads");
            await Show("shipping", "trade-loads-europe", "Europe");
            await Show("shipping", "trade-loads-americas", "The Americas");
            await Show("freight", "trade-freight");

            void Pass(int days)
            {
                for (int tick = 0; tick < days * GameClock.TicksPerDay; tick++) world.Tick();
            }
        }
    }
}
