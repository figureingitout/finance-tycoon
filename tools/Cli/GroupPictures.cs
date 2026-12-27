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
    /// <summary>Pictures of businesses that own shares and each other, and of ordering with too little money at the broker.</summary>
    internal static class GroupPictures
    {
        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot)
        {
            GameWorld world = game.World;
            var tall = new LayoutOptions { Width = 440, Height = 2000, Safe = new Edges(59, 0, 34, 0) };
            async Task Show(string start, string place, string name, LayoutOptions? size = null)
            {
                app.Show(start);
                if (place.Length > 0) app.Show(place);
                await shoot(name, size);
            }
            async Task Send(Command command)
            {
                CommandResult result = await game.SubmitAsync(command);
                if (!result.Accepted) throw new InvalidOperationException(command.Kind + ": " + result.Message);
            }
            void Days(int days)
            {
                game.Speed = GameSpeed.Normal;
                for (int hours = days * 24; hours > 0 && !game.IsStopped;) hours -= game.Update(100);
            }
            async Task<Firm> Buy()
            {
                Firm firm = world.Firms.Firms.Where(item => item.IsForSale && item.TalksFrom <= world.Today && item.Asking > Money.FromUnits(200_000) && item.Asking < Money.FromUnits(6_000_000) && item.LastYear(report => report.Profit) > Money.Zero).OrderBy(item => item.Asking).First();
                await Send(new BuyFirm(firm.Number, firm.Asking));
                return firm;
            }

            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(40_000_000)));
            Days(3);
            app.Show("profile");
            if ((await app.BuildAsync()).Sheet is { } result) await result.Help!.Run();
            Firm parent = await Buy(), child = await Buy(), third = await Buy();
            await Send(new MoveFirmMoney(parent.Number, Money.FromUnits(3_000_000), true));
            await Send(new MoveFirm(child.Number, parent.Number));
            while (!world.IsStockMarketOpen || world.Hour != 11) game.Update(100);
            QuoteView[] picks = (await game.GetMarketAsync()).Quotes.Where(quote => quote.Price > 0).Take(3).ToArray();
            foreach (QuoteView pick in picks) await Send(new PlaceOrder(pick.Id, TradeSide.Buy, TradeType.Market, Money.FromUnits(700_000).Cents * 100 / pick.Price, 0, false, parent.Number));
            Days(100);
            app.Show("companies");
            await Show("companies", "firm:" + parent.Number, "group-firm", tall);
            await Show("companies", "firmshares:" + parent.Number, "group-shares");
            await Show("companies", "firmowner:" + third.Number, "group-owner", tall);
            await Show("companies", "firmmoney:" + parent.Number, "group-money", tall);
            await Send(new PlanChild(true, "Theo", "Nadia"));
            for (int week = 0; week < 80 && world.FamilyOf(world.Player).Children().Count == 0; week++) Days(7);
            await Send(new OpenTrust("College and beyond", "mix", Money.FromUnits(1_000_000)));
            await Send(new MoveFirm(third.Number, -world.FamilyOf(world.Player).Trusts[0].Number));
            await Show("companies", "firmowner:" + third.Number, "group-trust", tall);
            while (!world.IsStockMarketOpen || world.Hour != 11) game.Update(100);
            app.Show("market");
            app.Show("company:" + picks[0].Id);
            app.ShowSheet("order:" + picks[0].Id + ":buy");
            (await app.BuildAsync()).Sheet!.Items.OfType<FieldItem>().First().Typed("2000");
            await shoot("group-order", tall);
            for (int week = 0; week < 60 && world.Launches.Count == 0; week++) Days(7);
            Launch? open = world.Launches.FirstOrDefault();
            if (open != null) await Show("market", "launch:" + open.Number, "group-launch", tall);
            app.Show("profile");
            app.Show("settings");
            app.ShowSheet("feedback");
            await shoot("feedback", null);
            await Show("profile", "versions", "group-versions", tall);
        }
    }

    /// <summary>A phone without the internet: notes wait.</summary>
    internal sealed class NoMail : IFeedbackSender
    {
        public Task<int> SendAsync(string json) => Task.FromResult(0);
    }
}
