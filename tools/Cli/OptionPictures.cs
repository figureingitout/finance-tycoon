using System;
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
    /// <summary>Options: the list, orders of every kind, the player's own and what became of them.</summary>
    internal static class OptionPictures
    {
        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot)
        {
            const string Share = "peach", Fund = "whole_market_fund";
            var tall = new LayoutOptions { Width = 440, Height = 2_400, Safe = new Edges(59, 0, 34, 0) };
            var middle = new LayoutOptions { Width = 440, Height = 1_700, Safe = new Edges(59, 0, 34, 0) };
            GameWorld world = game.World;
            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(3_000_000)));
            game.Step();
            await Do(new MoveBrokerageCash(Money.FromUnits(2_000_000), true));
            await To(11);
            app.Show("options:" + Share);
            await shoot("options-list", tall);
            await Press("The price falls");
            await shoot("options-puts", tall);
            await Press("The price rises");
            OptionChainView chain = (await game.GetOptionsAsync(Share, true, default))!;
            int near = chain.Lines.FindIndex(line => line.Strike > chain.Quote.Price);
            string call = "option:" + Share + ":call:" + chain.Lines[near].Strike + ":" + chain.Day.DayNumber, put = call.Replace(":call:", ":put:");
            app.ShowSheet(call);
            await Press("10");
            await shoot("options-buy", middle);
            await Press("Buy 10 contracts");
            await shoot("options-warning", null);
            await Press("Buy options");
            app.ShowSheet(call);
            await Press("Another strike");
            await shoot("options-spread", middle);
            app.ShowSheet(put);
            await Press("The call");
            await shoot("options-both", middle);
            app.ShowSheet(put);
            await Press("Sell");
            await Press("At my price");
            await shoot("options-sell", middle);

            await Do(new PlaceOrder(Share, TradeSide.Buy, TradeType.Market, 500, 0, false));
            await Do(new TradeOptions(Share, 5, null, false).Add(true, chain.Lines[near + 3].Strike, chain.Day, -1));
            await Do(new TradeOptions(Share, 2, null, false).Add(false, chain.Lines[near - 2].Strike, chain.Day, 1));
            await Do(new TradeOptions(Share, 2, Money.FromUnits(20), true).Add(true, chain.Lines[near].Strike, chain.Day, 1).Add(true, chain.Lines[near + 2].Strike, chain.Day, -1));
            OptionChainView fund = (await game.GetOptionsAsync(Fund, true, default))!;
            await Do(new TradeOptions(Fund, 3, null, false).Add(true, fund.Lines.First(line => line.Strike > fund.Quote.Price).Strike, fund.Days[0].Date, 1));
            await shoot("options-list-held", tall);
            app.Show("options:" + Fund);
            await shoot("options-fund", tall);
            for (int day = 0; day < 6; day++) await To(12);
            app.Show("company:" + Share);
            await shoot("options-company", tall);
            app.ShowSheet(call.Replace("option:", "optionown:"));
            await shoot("options-own", middle);
            app.Show("portfolio");
            await shoot("options-portfolio", tall);
            app.Show("worth");
            await shoot("options-worth", tall);
            app.Show("orders");
            await shoot("options-orders", null);
            app.Show("coming");
            await shoot("options-coming", null);
            app.Show("optionpast");
            await shoot("options-past", null);
            await To(20);
            app.Show("options:" + Share);
            await shoot("options-closed", middle);

            async Task To(int hour)
            {
                do game.Step(); while (world.Hour != hour || world.Today.IsWeekend);
                PageButton? goal = (await app.BuildAsync()).Sheet?.AllButtons().FirstOrDefault(button => button.Label == "Keep playing");
                if (goal != null) await goal.Run();
            }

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
