using System;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Pictures of futures and currencies: the lists, one of each, an order, what is held, and a margin call.</summary>
    internal static class ContractPictures
    {
        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot)
        {
            GameWorld world = game.World;
            async Task Show(string place, string name)
            {
                app.Show("market");
                app.Show(place);
                await shoot(name, null);
            }
            async Task Press(string label)
            {
                AppFrame frame = await app.PageAsync();
                await (frame.Sheet ?? frame.Page).AllButtons().First(button => button.Label == label).Run();
            }
            async Task Do(Command command)
            {
                CommandResult result = await game.SubmitAsync(command);
                if (!result.Accepted) throw new InvalidOperationException(result.Message);
            }
            void Hours(int hours)
            {
                game.Pass(hours);
            }
            void Open()
            {
                while (!world.IsStockMarketOpen || world.Hour != 11) Hours(1);
            }
            Task Buy(string id, TradeSide side, long count) => Do(new PlaceOrder(id, side, TradeType.Market, count, 0, false));

            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(250_000)));
            await Do(new MoveBrokerageCash(Money.FromUnits(200_000), true));
            Open();
            app.Show("market");
            await Press("Futures");
            await shoot("futures", null);
            await Press("Currencies");
            await shoot("currencies", null);
            await Show("countries", "countries");
            await Show("company:crude_oil_future_1", "future-oil");
            await Show("company:base_rate_future_2", "future-rate");
            app.Show("company:market_future_1");
            await Press("10D");
            await shoot("future-index", new LayoutOptions { Width = 440, Height = 1900, Safe = new Edges(59, 0, 34, 0) });
            app.ShowSheet("order:market_future_1:buy");
            await Press("1");
            await shoot("order-index", null);
            app.Show("company:crude_oil_future_1");
            await Press("1Y");
            await Show("company:euro", "currency-euro");
            await Show("company:turkish_lira", "currency-turkish_lira");
            await Show("good:crude_oil", "good-expected");
            await Show("economy", "economy-expected");
            app.Show("company:crude_oil_future_1");
            app.ShowSheet("order:crude_oil_future_1:buy");
            await shoot("order-empty", null);
            await Press("10");
            await shoot("order-future", null);
            await shoot("order-future-tall", new LayoutOptions { Width = 440, Height = 1700, Safe = new Edges(59, 0, 34, 0) });
            await shoot("order-future-large-text", new LayoutOptions { Width = 375, Height = 1700, TextScale = 1.9f, Safe = new Edges(50, 0, 34, 0) });
            await Press("Buy 10 contracts");
            await shoot("contract-warning", null);
            app.Show("market");
            await Buy("crude_oil_future_1", TradeSide.Buy, 10);
            await Buy("turkish_lira", TradeSide.Buy, 100);
            await Buy("yen", TradeSide.Short, 60);
            await Buy("base_rate_future_2", TradeSide.Buy, 5);
            app.Show("company:crude_oil_future_1");
            app.ShowSheet("order:crude_oil_future_1:sell");
            await Press("All");
            await Press("At my price");
            await shoot("order-own-price", null);
            await shoot("order-own-price-large-text", new LayoutOptions { Width = 375, Height = 1700, TextScale = 1.9f, Safe = new Edges(50, 0, 34, 0) });
            await shoot("order-own-price-keyboard", new LayoutOptions { Width = 440, Height = 956 - 336, Safe = new Edges(59, 0, 0, 0) });
            Hours(24 * 17);
            Open();
            await Show("portfolio", "portfolio-contracts");
            await shoot("portfolio-contracts-tall", new LayoutOptions { Width = 440, Height = 2600, Safe = new Edges(59, 0, 34, 0) });
            await Show("company:turkish_lira", "currency-held");
            await Show("coming", "coming-contracts");
            app.Show("chart:turkish_lira");
            await shoot("chart-turkish_lira", null);

            // As much as the broker allows, until it calls.
            for (int week = 0; week < 200 && world.PlayerBroker!.State < MarginState.Called; week++)
            {
                Open();
                foreach (string id in new[] { "crude_oil_future_2", "turkish_lira" })
                {
                    CompanyView view = (await game.GetCompanyAsync(id))!;
                    long most = Math.Min(view.Contract!.Most - view.Quote.Held, (view.BuyingPower * Fix.Ratio(45, 100)).Cents / Math.Max(1, view.Contract.Full.Cents));
                    if (view.Quote.Held >= 0 && most > 0) await game.SubmitAsync(new PlaceOrder(id, TradeSide.Buy, TradeType.Market, most, 0, false));
                }
                for (int day = 0; day < 7 && world.PlayerBroker!.State < MarginState.Called; day++) Hours(24);
            }
            await Show("portfolio", "portfolio-call");
            await Show("news", "news-contracts");
            JournalEntry? done = (await game.GetJournalAsync()).Entries.Find(entry => entry.HasResult && entry.Kind >= AssetKind.Future);
            if (done == null) return;
            app.ShowSheet("trade:" + done.Id);
            await shoot("trade-contract", null);
        }
    }
}
