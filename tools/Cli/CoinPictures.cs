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
    /// <summary>Crypto: the list, a dear, a cheap and a small coin, orders, charts, the wallet and the portfolio.</summary>
    internal static class CoinPictures
    {
        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot)
        {
            var tall = new LayoutOptions { Width = 440, Height = 2_400, Safe = new Edges(59, 0, 34, 0) };
            var middle = new LayoutOptions { Width = 440, Height = 1_500, Safe = new Edges(59, 0, 34, 0) };
            GameWorld world = game.World;
            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(3_000_000)));
            game.Step();
            await Do(new MoveBrokerageCash(Money.FromUnits(2_500_000), true));
            app.Show("market");
            await Press("Crypto");
            await shoot("coins-list", tall);
            await Press("Small coins");
            await shoot("coins-small-list", tall);
            PageButton? goal = (await app.BuildAsync()).Sheet?.AllButtons().FirstOrDefault(button => button.Label == "Keep playing");
            if (goal != null) await goal.Run();
            List<QuoteView> coins = (await game.GetMarketAsync()).Quotes.FindAll(quote => quote.IsCoin && !quote.IsDead);
            QuoteView small = coins.Where(quote => quote.IsSmall).OrderByDescending(quote => quote.Worth.Cents).First();
            foreach ((string id, string name) in new[] { ("bytenugget", "dear"), ("vaporloom", "paying"), ("wobblegoose", "cheap"), (small.Id, "small") })
            {
                QuoteView quote = coins.First(item => item.Id == id);
                app.Show("company:" + id);
                await shoot("coins-" + name, tall);
                app.ShowSheet("order:" + id + ":buy");
                await Press("$1,000");
                await shoot("coins-" + name + "-order", middle);
                await Do(new PlaceOrder(id, TradeSide.Buy, TradeType.Market, Exchange.Affordable(Money.FromUnits(20_000), quote.Price), 0, false));
                app.Show("chart:" + id);
                await shoot("coins-" + name + "-chart", null);
                await Press("4D");
                await shoot("coins-" + name + "-chart-side", new LayoutOptions { Width = 956, Height = 440, Safe = new Edges(0, 59, 21, 59) });
                await Press("1Y");
            }
            long held = world.Broker.SharesOf(world.PlayerBroker!, world.Coins.Find("vaporloom")!.Listing);
            await Do(new MoveCoins("vaporloom", CoinMove.ToWallet, held * 3 / 4));
            await Do(new MoveCoins("vaporloom", CoinMove.Lock, held / 2));
            for (int hour = 0; hour < 24 * 15; hour++) game.Step();
            goal = (await app.BuildAsync()).Sheet?.AllButtons().FirstOrDefault(button => button.Label == "Keep playing");
            if (goal != null) await goal.Run();
            await Do(new MoveCoins("vaporloom", CoinMove.Unlock, held / 5));
            app.Show("company:vaporloom");
            await shoot("coins-wallet", tall);
            app.ShowSheet("wallet:vaporloom");
            await Press("Lock up");
            await Press("Half");
            await shoot("coins-wallet-sheet", null);
            app.Show("company:wobblegoose");
            app.ShowSheet("alert:wobblegoose");
            await Press("+10%");
            await shoot("coins-alert", null);
            app.Show("desk:bytenugget");
            await shoot("coins-desk", null);
            app.ShowSheet("book:wobblegoose");
            await shoot("coins-book", null);
            app.Show("portfolio");
            await shoot("coins-owned", tall);
            app.Show("worth");
            await shoot("coins-worth", tall);
            app.Show("journal");
            await shoot("coins-journal", null);
            world.RobVault(Fix.Ratio(24, 100));
            game.Step();
            app.Show("news");
            await shoot("coins-news", null);

            async Task Press(string label)
            {
                AppFrame frame = await app.BuildAsync();
                await (frame.Sheet ?? frame.Page).AllButtons().First(button => button.Label == label).Run();
            }

            async Task Do(Command command)
            {
                CommandResult result = await game.SubmitAsync(command);
                if (!result.Accepted) throw new InvalidOperationException(command.Kind + ": " + result.Message);
            }
        }
    }
}
