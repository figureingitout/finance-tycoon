using System;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Pictures of the ways to play, the goal, the result, the rich list, achievements and best runs.</summary>
    internal static class GoalPictures
    {
        /// <summary>The start page for each way to play, before any run.</summary>
        public static async Task ShootStartAsync(AppScreens app, Func<string, LayoutOptions?, Task> shoot)
        {
            var tall = new LayoutOptions { Width = 440, Height = 1500, Safe = new Edges(59, 0, 34, 0) };
            foreach ((string mode, string name) in new[] { ("Years", "start-years"), ("Sandbox", "start-sandbox"), ("Money goal", "start-money") })
            {
                app.ShowSheet("howtoplay");
                await (await app.BuildAsync()).Sheet!.AllButtons().First(button => button.Label == mode).Run();
                await shoot(name, tall);
            }
            app.HideSheets();
        }

        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot)
        {
            GameWorld world = game.World;
            var tall = new LayoutOptions { Width = 440, Height = 2000, Safe = new Edges(59, 0, 34, 0) };
            async Task Show(string place, string name, LayoutOptions? size = null)
            {
                app.Show("portfolio");
                app.Show(place);
                await shoot(name, size);
            }
            void Give(long dollars) => world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(dollars)));
            void Days(int days)
            {
                game.Pass(days * 24);
            }

            await Show("portfolio", "goal-portfolio");
            await Show("goal", "goal");
            await Show("richlist", "richlist");
            await Show("rich:" + (await game.GetRichListAsync()).Rows.First(person => person.Number > 0).Number, "richlist-person");
            await Show("achievements", "achievements", tall);
            Give(900_000);
            for (int day = 0; day < 40 && !world.Goal.IsDone; day++) Days(1);
            if (!world.Goal.IsDone) throw new InvalidOperationException("The goal was not reached.");
            app.Show("portfolio");
            await shoot("result", null);
            await (await app.BuildAsync()).Sheet!.Help!.Run();
            await Show("records", "records");
            Give(6_000_000);
            Firm[] mine = world.Firms.Firms.Where(firm => firm.IsForSale && !firm.IsAbroad && firm.Asking < Money.FromUnits(1_500_000)).Take(3).ToArray();
            foreach (Firm firm in mine) await game.SubmitAsync(new BuyFirm(firm.Number, firm.Asking));
            for (int day = 0; day < 300 && mine.Count(firm => firm.HasIdea) < 2; day++) Days(1);
            Firm asks = mine.First(firm => firm.HasIdea);
            await Show("companies", "asking-list");
            await Show("firm:" + asks.Number, "asking");
            await Show("firmplan:" + asks.Number, "asking-plan", tall);
            await Show("ownerperson:" + world.Player.Value, "owner-money", tall);
            Give(30_000_000_000);
            Days(2);
            await Show("richlist", "richlist-you", tall);
            app.Show("profile");
            await shoot("goal-profile", null);
        }
    }
}
