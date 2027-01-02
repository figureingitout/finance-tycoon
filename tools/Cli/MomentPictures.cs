using System;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Pictures of the scenes for big moments, and of trades that made or lost a lot.</summary>
    internal static class MomentPictures
    {
        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot)
        {
            GameWorld world = game.World;
            var small = new LayoutOptions { Width = 390, Height = 844, Safe = new Edges(47, 0, 34, 0), TextScale = 1.9f, Bold = true };
            void Give(long dollars) => world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(dollars)));
            async Task Do(Command command)
            {
                CommandResult result = await game.SubmitAsync(command);
                if (!result.Accepted) throw new InvalidOperationException(result.Message);
            }
            async Task Scene(string name)
            {
                await shoot(name, null);
                await shoot(name + "-large", small);
                AppFrame frame = await app.BuildAsync();
                if (frame.Moment == null) throw new InvalidOperationException("There was no scene for " + name + ". Over the page: " + (frame.Sheet?.Screen ?? "nothing") + ".");
                await frame.Moment.Done.Run();
            }

            app.Show("portfolio");
            Give(1_006_000);
            game.Pass(24);
            await Scene("moment-million");
            await game.SeeResultAsync();

            Give(30_000_000);
            await Do(world.PlayerBroker == null ? new OpenBrokerage(Money.FromUnits(20_000_000)) : (Command)new MoveBrokerageCash(Money.FromUnits(20_000_000), true));
            // A share that goes up a lot, and one that goes down a lot.
            void ToNoon()
            {
                while (world.Today.IsWeekend || world.Hour != 12) game.Pass(1);
            }
            foreach (bool up in new[] { true, false })
            {
                ToNoon();
                string[] some = world.Companies.Companies.Skip(4).Take(6).Select(company => company.Settings.Id).ToArray();
                foreach (string one in some) await Do(new PlaceOrder(one, TradeSide.Buy, TradeType.Market, 2_000, 0, false));
                string? id = null;
                for (int day = 0; day < 700 && id == null; day++)
                {
                    game.Pass(24);
                    id = (await game.GetPortfolioAsync()).Positions.FirstOrDefault(item => some.Contains(item.Quote.Id) && (up ? item.Gain > item.Value * Fix.Ratio(20, 100) : item.Gain < item.Value * Fix.Ratio(-20, 100)))?.Quote.Id;
                }
                if (id == null) throw new InvalidOperationException("No share moved enough.");
                ToNoon();
                app.Show("company:" + id);
                await app.BuildAsync();
                await Do(new PlaceOrder(id, TradeSide.Sell, TradeType.Market, 2_000, 0, false));
                // A large order can take a while. The result comes when all of it is sold.
                for (int hour = 0; hour < 100 && world.PlayerBroker!.Orders.Count > 0; hour++) game.Pass(1);
                await shoot(up ? "result-win" : "result-loss", null);
            }

            Give(30_000_000_000);
            LotQuote? tower = null;
            for (int day = 0; day < 1_000 && tower == null; day++)
            {
                game.Pass(24);
                tower = (await game.GetGrandAsync()).FirstOrDefault(lot => lot.Building == "skyscraper" && lot.ForSale && !lot.HasAuction && lot.Leaseback.Length == 0);
            }
            if (tower == null) throw new InvalidOperationException("No skyscraper is for sale.");
            await Do(new BuyLot(tower.Number, (await game.GetLotAsync(tower.Number))!.PriceNow, Money.Zero, 0, false));
            await Scene("moment-tower");

            // Not every business grows large enough for the banks, so many try.
            Firm[] firms = world.Firms.Firms.Where(f => f.IsForSale && !f.IsAbroad && f.LastYear(q => q.Profit) > f.Asking * Fix.Ratio(12, 100)).OrderByDescending(f => f.Asking).Take(14).ToArray();
            foreach (Firm firm in firms)
            {
                await Do(new BuyFirm(firm.Number, firm.Asking));
                await Do(new SetFirmBoss(firm.Number, 3, 0));
                await Do(new MoveFirmMoney(firm.Number, firm.LastYear(q => q.Sales) * Fix.FromInt(3), true));
            }
            for (int day = 0; day < 2_500 && !firms.Any(firm => world.Companies.Find("own_" + firm.Number) != null); day++)
            {
                Firm? ready = firms.FirstOrDefault(firm => world.WhyNotPublic(firm) == null);
                if (ready != null) await Do(new GoPublic(ready.Number, "MINE", Fix.Ratio(30, 100), -1));
                game.Pass(24);
            }
            if (!firms.Any(firm => world.Companies.Find("own_" + firm.Number) != null))
            {
                Console.WriteLine("No business grew large enough to go public this time: " + world.WhyNotPublic(firms[0]));
                return;
            }
            app.Show("portfolio");
            await Scene("moment-public");
        }
    }
}
