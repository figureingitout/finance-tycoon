using System;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Pictures of picking a challenge, of each one under way, of what is closed, and of winning.</summary>
    internal static class ChallengePictures
    {
        public static async Task ShootAsync(AppScreens app, GameSession session, DeviceSettings settings, Func<string, LayoutOptions?, Task> shoot)
        {
            var tall = new LayoutOptions { Width = 440, Height = 1300, Safe = new Edges(59, 0, 34, 0) };
            settings.Tips = settings.Lessons = false;
            async Task Tap(string label, string key)
            {
                AppFrame frame = await app.BuildAsync();
                string problem = await (frame.Sheet ?? frame.Page).Items.Single(item => item.Key == key).Buttons.First(button => button.Label == label).Run();
                if (problem.Length > 0) throw new InvalidOperationException(problem);
            }
            async Task Show(string place, string name, LayoutOptions? size = null)
            {
                app.Show("portfolio");
                app.Show(place);
                await shoot(name, size);
            }
            async Task Begin(string id)
            {
                app.ShowSheet("challenges");
                await Tap("Pick", "challenge " + id);
                await shoot("pick-" + id, null);
                app.HideSheets();
                await shoot("start-" + id, null);
                await Tap("Start playing", "begin");
                await Show("portfolio", id + "-portfolio");
                await Show("goal", id + "-goal", tall);
            }

            await shoot("start", null);
            app.ShowSheet("challenges");
            await shoot("challenges", null);
            await Begin("failing_company");
            GameWorld world = session.Game!.World;
            await Show("firm:" + world.Goal.Firm, "failing_company-firm", tall);
            await Show("firmsell:" + world.Goal.Firm, "failing_company-sell");
            session.Close();
            await app.BuildAsync();
            await Begin("property_only");
            await Show("market", "property_only-market");
            await Show("property", "property_only-property");
            session.Close();
            await app.BuildAsync();
            await Begin("million_debt");
            LocalGameService game = session.Game!;
            world = game.World;
            await Show("debts", "million_debt-debts");
            void Give(long dollars) => world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(dollars)));
            Give(620_000);
            await game.SubmitAsync(new PayDebt(world.Goal.Debt, Money.FromUnits(600_000)));
            game.Pass(24 * 30);
            await Show("goal", "million_debt-later", tall);
            Give(600_000);
            await game.SubmitAsync(new PayDebt(world.Goal.Debt, Money.FromUnits(600_000)));
            game.Pass(48);
            app.Show("portfolio");
            await shoot("won", null);
            await (await app.BuildAsync()).Sheet!.Help!.Run();
            await Show("records", "records");
            await Show("goal", "won-goal", tall);
        }
    }
}
