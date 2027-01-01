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
    /// <summary>The cheapest and the dearest shares, in lists, on charts, in orders and in the portfolio.</summary>
    internal static class StockPictures
    {
        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot)
        {
            var tall = new LayoutOptions { Width = 440, Height = 2_400, Safe = new Edges(59, 0, 34, 0) };
            GameWorld world = game.World;
            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(3_000_000)));
            game.Step();
            CommandResult moved = await game.SubmitAsync(new MoveBrokerageCash(Money.FromUnits(2_500_000), true));
            if (!moved.Accepted) throw new InvalidOperationException(moved.Message);
            app.Show("market");
            foreach (string choice in new[] { "Largest", "Busy", "More", "Under $5" })
            {
                await (await app.BuildAsync()).Page.Items.OfType<ChipsItem>().SelectMany(chips => chips.Choices).First(button => button.Label == choice).Run();
                await shoot("stocks-" + choice.Replace("$", "").Replace(" ", "-").ToLowerInvariant(), tall);
            }
            List<QuoteView> shares = (await game.GetMarketAsync()).Quotes.FindAll(quote => quote.Kind == AssetKind.Share && quote.Halt.Length == 0 && !quote.NotOpenYet);
            QuoteView cheap = shares.OrderBy(quote => quote.Price).First(), dear = shares.OrderByDescending(quote => quote.Price).First();
            while ((await game.GetClockAsync()).Session != MarketSession.Main) game.Step();
            PageButton? goal = (await app.BuildAsync()).Sheet?.AllButtons().FirstOrDefault(button => button.Label == "Keep playing");
            if (goal != null) await goal.Run();
            foreach ((QuoteView quote, string name, long count) in new[] { (cheap, "cheap", 25_000L), (dear, "dear", 2L) })
            {
                app.Show("company:" + quote.Id);
                await shoot("stocks-" + name, tall);
                app.ShowSheet("order:" + quote.Id + ":buy");
                await shoot("stocks-" + name + "-order", new LayoutOptions { Width = 440, Height = 1_500, Safe = new Edges(59, 0, 34, 0) });
                CommandResult bought = await game.SubmitAsync(new PlaceOrder(quote.Id, TradeSide.Buy, TradeType.Market, count, 0, false));
                if (!bought.Accepted) throw new InvalidOperationException(quote.Name + ": " + bought.Message);
                app.Show("chart:" + quote.Id);
                await shoot("stocks-" + name + "-chart", null);
                await shoot("stocks-" + name + "-chart-side", new LayoutOptions { Width = 956, Height = 440, Safe = new Edges(0, 59, 21, 59) });
                await shoot("stocks-" + name + "-chart-small", new LayoutOptions { Width = 844, Height = 390, Safe = new Edges(0, 47, 21, 47) });
            }
            for (int hour = 0; hour < 30; hour++) game.Step();
            app.Show("portfolio");
            await shoot("stocks-owned", tall);
        }
    }
}
