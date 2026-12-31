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
    /// <summary>Private investors, hedge funds, and a hedge fund of the player's own from the first day on.</summary>
    internal static class InvestorPictures
    {
        /// <summary>What they own in the cities, and who sells to whom.</summary>
        private static async Task HomesAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot, Func<int, LayoutOptions> tall)
        {
            GameWorld world = game.World;
            int city = world.PlayerPerson.City;
            app.Show("city:" + city);
            await shoot("buyers-city", tall(1_300));
            app.Show("citysales:" + city);
            await shoot("buyers-sales", tall(2_600));
            OwnedLot Some(Predicate<OwnedLot> wanted) => world.Buyers.Owned.First(item => wanted(item));
            app.Show("lot:" + Some(item => item.Sign != 0 && item.Why == LotReason.Gain && HomeBuyers.IsPerson(item.Who)).Lot);
            await shoot("buyers-lot", tall(2_300));
            if (world.Buyers.Owned.Any(item => item.Sign != 0 && (item.Why == LotReason.Fear || item.Why == LotReason.Broke)))
            {
                app.Show("lot:" + Some(item => item.Sign != 0 && (item.Why == LotReason.Fear || item.Why == LotReason.Broke)).Lot);
                await shoot("buyers-hurry", tall(2_300));
            }
            app.Show("investor:" + HomeBuyers.PersonOf(world.Buyers.Owned.Where(item => HomeBuyers.IsPerson(item.Who)).GroupBy(item => item.Who).First(all => all.Count() == 4).Key));
            await shoot("buyers-investor", tall(1_500));
            app.Show("hedgefund:" + HomeBuyers.FundOf(Some(item => HomeBuyers.IsFund(item.Who)).Who));
            await shoot("buyers-fund", tall(3_600));
        }

        public static async Task ShootAsync(AppScreens app, GameSession session, Func<string, LayoutOptions?, Task> shoot)
        {
            LocalGameService game = session.Game!;
            GameWorld world = game.World;
            LayoutOptions Tall(int height) => new LayoutOptions { Width = 440, Height = height, Safe = new Edges(59, 0, 34, 0) };
            var large = new LayoutOptions { Width = 390, Height = 2_600, TextScale = 1.9f, Safe = new Edges(50, 0, 34, 0) };
            var small = new LayoutOptions { Width = 375, Height = 667, Safe = new Edges(20, 0, 0, 0) };
            async Task Do(Command command)
            {
                CommandResult result = await game.SubmitAsync(command);
                if (!result.Accepted) throw new InvalidOperationException(result.Message);
            }
            async Task Press(string label)
            {
                AppFrame frame = await app.BuildAsync();
                string said = await (frame.Sheet ?? frame.Page).AllButtons().First(button => button.Label == label).Run();
                Console.WriteLine(label + ": " + said);
            }

            app.Show("myfund");
            await shoot("fund-too-early", null);
            world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(40_000_000)));
            game.Pass(24 * 40);
            app.Show("market");
            await shoot("market", Tall(1_300));
            app.Show("investors");
            await shoot("investors", Tall(1_500));
            await Press("Kinds of investors");
            await shoot("investors-kinds", Tall(1_500));
            await Press("Best results");
            await shoot("investors-best", Tall(1_300));
            InvestorsView all = await game.GetInvestorsAsync();
            app.Show("investor:" + all.Best[0].Number);
            await shoot("investor", null);
            app.Show("hedgefund:" + all.Funds[0].Number);
            await shoot("hedgefund", Tall(1_700));
            await shoot("hedgefund-large-text", large);
            app.Show("company:hartwick");
            await shoot("owners", Tall(3_000));
            app.Show("traders:peach");
            await shoot("traders", Tall(1_500));

            await HomesAsync(app, game, shoot, Tall);

            app.Show("myfund");
            await shoot("fund-start", Tall(1_300));
            await Do(new StartFund("Silver Lantern", Money.FromUnits(10_000_000)));
            app.Show("myfund");
            await shoot("fund-new", Tall(1_500));
            List<QuoteView> shares = (await game.GetMarketAsync()).Quotes.FindAll(quote => quote.Kind == AssetKind.Share && quote.Halt.Length == 0 && !quote.NotOpenYet && quote.Price > 200_000 && quote.Price < 900_000);
            for (int i = 0; i < 6; i++) await Do(new PlaceOrder(shares[i].Id, i < 5 ? TradeSide.Buy : TradeSide.Short, TradeType.Market, 12_000_000_000 / shares[i].Price, 0, false, GameWorld.FundNumber));
            app.Show("myfund");
            await Press("Trade at your desk");
            await shoot("fund-desk", null);
            await shoot("fund-desk-side", new LayoutOptions { Width = 956, Height = 440, Safe = new Edges(0, 59, 21, 59) });
            await shoot("fund-desk-small", small);
            await shoot("fund-desk-large-text", new LayoutOptions { Width = 440, Height = 956, TextScale = 1.6f, Safe = new Edges(59, 0, 34, 0) });
            world.Submit(world.CentralBank, 2, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(1)));
            await Do(new OpenBrokerage((await game.GetLifeAsync()).BrokerageMinimum));
            await Press("Fund, today");
            await shoot("fund-desk-self", null);
            app.ShowSheet("order:" + shares[0].Id + ":buy:-1");
            await shoot("fund-order", null);
            game.Pass(24 * 420);
            app.Show("myfund");
            await shoot("fund-later", Tall(2_300));
            await shoot("fund-later-large-text", large);
            app.ShowSheet("fundmoney");
            await shoot("fund-money", null);
            app.Show("portfolio");
            await shoot("fund-portfolio", Tall(1_700));
            app.Show("profile");
            await shoot("fund-profile", Tall(1_500));
        }
    }
}
