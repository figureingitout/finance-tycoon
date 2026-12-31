using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>The desk with nothing held, with a position both ways, and with a future, on every size of phone and text.</summary>
    internal static class DeskPictures
    {
        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot)
        {
            var sizes = new (string Name, LayoutOptions Options)[]
            {
                ("", new LayoutOptions { Width = 440, Height = 956, Safe = new Edges(59, 0, 34, 0) }),
                ("-side", new LayoutOptions { Width = 956, Height = 440, Safe = new Edges(0, 59, 21, 59) }),
                ("-small", new LayoutOptions { Width = 375, Height = 667, Safe = new Edges(20, 0, 0, 0) }),
                ("-small-side", new LayoutOptions { Width = 844, Height = 390, Safe = new Edges(0, 47, 21, 47) }),
                ("-large-text", new LayoutOptions { Width = 440, Height = 956, TextScale = 1.6f, Safe = new Edges(59, 0, 34, 0) }),
                ("-typing", new LayoutOptions { Width = 440, Height = 620, Safe = new Edges(59, 0, 0, 0) }),
            };
            async Task All(string name)
            {
                foreach ((string size, LayoutOptions options) in sizes) await shoot("trade-" + name + size, options);
            }
            async Task Press(string label)
            {
                string said = await ((await app.BuildAsync()) is { Sheet: { } sheet } ? sheet : (await app.BuildAsync()).Page).AllButtons().First(button => button.Label == label).Run();
                Console.WriteLine(label + ": " + said);
            }
            async Task Do(Command command)
            {
                CommandResult result = await game.SubmitAsync(command);
                if (!result.Accepted) throw new InvalidOperationException(result.Message);
            }
            async Task Hours(int hours)
            {
                do game.Pass(1); while (--hours > 0 || (await game.GetClockAsync()).Session != MarketSession.Main);
            }
            GameWorld world = game.World;
            for (int quarter = 0; quarter < 2; quarter++) game.SkipToNextQuarter();
            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(300_000)));
            game.Pass(1);
            await Do(new OpenBrokerage((await game.GetLifeAsync()).BrokerageMinimum));
            await Do(new MoveBrokerageCash(Money.FromUnits(250_000), true));
            await Do(new SetMargin(true));
            List<QuoteView> shares = (await game.GetMarketAsync()).Quotes.FindAll(quote => quote.Kind == AssetKind.Share && quote.Held == 0 && quote.Halt.Length == 0 && !quote.NotOpenYet && quote.Price > 200_000 && quote.Price < 900_000);
            string one = shares[0].Id, other = shares[1].Id;
            await Hours(1);
            app.Show("desk:" + one);
            AppFrame frame = await app.BuildAsync();
            if (frame.Sheet != null) await frame.Sheet.Help!.Run();
            await All("none");
            await Press("1K");
            await Press("Buy");
            await Hours(3);
            await Press("100");
            await All("owned");
            await Press("Sell");
            await Press("Sell all");
            app.Show("desk:" + other);
            await Press("Sell short");
            await Hours(26);
            await All("short");
            app.Show("company:" + other);
            await shoot("trade-page", null);
            app.Show("chart:" + other);
            await shoot("trade-chart", null);
            long price = (await game.GetCompanyAsync(one))!.Quote.Price, low = price / 10 * 9 / 100 * 100;
            await Do(new PlaceOrder(one, TradeSide.Buy, TradeType.Limit, 100, low, true, 0, low / 10 * 9 / 100 * 100, price / 10 * 11 / 100 * 100));
            app.Show("orders");
            await shoot("trade-orders", null);
            await Press("Change");
            await shoot("trade-change", null);
            await shoot("trade-change-small", sizes[2].Options);
            await (await app.BuildAsync()).Sheet!.Help!.Run();
            app.Show("desk:market_future_1");
            await Press("Buy");
            await Hours(2);
            await All("future");
        }
    }
}
