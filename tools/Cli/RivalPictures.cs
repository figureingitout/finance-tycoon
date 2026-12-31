using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>The people who race the player: the list, one of them, what they say on the first page, and their names on roofs.</summary>
    internal static class RivalPictures
    {
        public static async Task ShootAsync(AppScreens app, GameSession session, Func<string, LayoutOptions?, Task> shoot)
        {
            LocalGameService game = session.Game!;
            GameWorld world = game.World;
            LayoutOptions Tall(int height) => new LayoutOptions { Width = 440, Height = height, Safe = new Edges(59, 0, 34, 0) };
            app.Show("rivals");
            await shoot("rivals-none", null);
            app.Show("portfolio");
            world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(48_000_000)));
            for (int day = 0; day < 700; day++)
            {
                game.Pass(24);
                RivalsView now = await game.GetRivalsAsync();
                RivalView? waiting = now.All.Find(rival => rival.Remarks.Count > 0 && rival.Remarks[0].CanAnswer);
                if (now.All.Count == 3 && waiting != null && now.All.TrueForAll(rival => rival.Remarks.Count > 1) && world.Today.Day > 3 && world.Today.Day < 12) break;
                if (waiting != null && day % 3 == 0) await game.SubmitAsync(new AnswerRival(waiting.Number, (RivalAnswer)(1 + waiting.Number % 3)));
            }
            RivalsView rivals = await game.GetRivalsAsync();
            await shoot("rival-card", Tall(1_300));
            app.Show("rivals");
            await shoot("rivals", null);
            await shoot("rivals-long", Tall(2_000));
            await shoot("rivals-small", new LayoutOptions { Width = 375, Height = 812, Safe = new Edges(50, 0, 34, 0) });
            await shoot("rivals-large-text", new LayoutOptions { Width = 390, Height = 2_600, TextScale = 1.9f, Safe = new Edges(50, 0, 34, 0) });
            foreach (RivalView rival in rivals.All)
            {
                app.ShowSheet("rival:" + rival.Number);
                await shoot("rival-" + rival.Place + "-" + rival.StyleIndex + (rival.Rich > 0 ? "-rich" : ""), Tall(1_700));
                app.HideSheets();
            }
            LotQuote? sign = rivals.All.SelectMany(rival => rival.Lots).OrderByDescending(lot => lot.Value).FirstOrDefault(lot => lot.Sign.Length > 0) ?? rivals.All.SelectMany(rival => rival.Lots).FirstOrDefault();
            if (sign != null)
            {
                app.Show("property");
                app.Show("lot:" + sign.Number);
                await shoot("rival-lot", Tall(2_000));
                int town = (await game.GetLotAsync(sign.Number))!.TownIndex;
                game.Pass(12); // By day.
                app.Show("property");
                app.Show("lot:" + sign.Number);
                await (await app.PageAsync()).Page.AllButtons().First(button => button.Label == "Show it on the map").Run();
                await shoot("rival-map", Tall(956));
                await shoot("rival-map-wide", new LayoutOptions { Width = 1_200, Height = 1_300 });
            }
            foreach (Auction auction in world.Estate.Auctions.ToList())
            {
                Holding holding = world.Estate.Find(auction.Lot)!;
                if (!world.CanBidIn(world.PlayerPerson, world.Estate.CityOf(auction.Lot))) continue;
                await game.SubmitAsync(new BidAtAuction(auction.Lot, Money.Max(auction.Start, world.Estate.ValueOf(holding))));
                if (world.RivalsAt(auction).Count == 0) continue;
                app.Show("property");
                app.Show("lot:" + auction.Lot);
                await shoot("rival-auction", Tall(1_800));
                app.ShowSheet("bidlot:" + auction.Lot);
                await shoot("rival-bid", Tall(1_300));
                app.HideSheets();
                break;
            }
            app.Show("profile");
            await shoot("rivals-profile", null);
        }
    }
}
