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
    /// <summary>An asset manager of the player's own, from the first day to ETFs that others have put money in.</summary>
    internal static class EtfPictures
    {
        public static async Task ShootAsync(AppScreens app, GameSession session, Func<string, LayoutOptions?, Task> shoot)
        {
            LocalGameService game = session.Game!;
            GameWorld world = game.World;
            LayoutOptions Tall(int height) => new LayoutOptions { Width = 440, Height = height, Safe = new Edges(59, 0, 34, 0) };
            var large = new LayoutOptions { Width = 390, Height = 2_600, TextScale = 1.9f, Safe = new Edges(50, 0, 34, 0) };
            var small = new LayoutOptions { Width = 375, Height = 667, Safe = new Edges(20, 0, 0, 0) };
            async Task<Page> Open() { AppFrame frame = await app.BuildAsync(); return frame.Sheet ?? frame.Page; }
            async Task Press(string label, int which = 0)
            {
                string said = await (await Open()).AllButtons().Where(button => button.Label == label).ElementAt(which).Run();
                Console.WriteLine(label + ": " + said);
            }
            async Task Type(string key, string text) => ((FieldItem)(await Open()).Items.First(item => item.Key == key)).Typed(text);

            world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(12_000_000)));
            await game.SubmitAsync(new OpenBrokerage((await game.GetLifeAsync()).BrokerageMinimum));
            game.Pass(24 * 9 + 2);
            app.Show("assetmanager");
            await Type("name", "Quillfeather Funds");
            await shoot("etf-start", Tall(1_150));
            await Press("Start it for $" + (world.ManagerSetup.Cents / 100m).ToString("N0", System.Globalization.CultureInfo.InvariantCulture));
            app.Show("assetmanager");
            await shoot("etf-house-new", Tall(1_500));
            await Press("Make your first ETF");
            await shoot("etf-build-empty", null);
            await Press("Best of the year");
            await shoot("etf-build-ready", Tall(3_300));
            await Press("Start over");
            await Press("Choose them yourself");
            for (int i = 0; i < 4; i++) await Press("Add", i);
            await Press("Technology");
            await Press("Add", 2);
            await Press("Gold and bonds");
            await Press("Add");
            await shoot("etf-pick", Tall(1_300));
            await Press("Largest");
            await shoot("etf-pick-largest", null);
            await Press("Done, 6 chosen");
            await Press("I choose");
            for (int i = 0; i < 12; i++) await Press("+");
            for (int i = 0; i < 6; i++) await Press("-", 5);
            await Type("name", "Quillfeather Steady Six");
            await Press("The least");
            await shoot("etf-build", Tall(2_500));
            await shoot("etf-build-large-text", large);
            await shoot("etf-build-small", small);
            await Press("Take it public");
            await shoot("etf-warning", null);
            await Press("Take it public");
            await shoot("etf-new", Tall(1_700));
            game.Pass(24 * 200);
            app.Show("etfbuild");
            await Press("20 largest");
            await Type("name", "Quillfeather Giants");
            await Press("$1 million");
            await Press("Take it public");
            await Press("Take it public");
            game.Pass(24 * 420);
            app.Show("assetmanager");
            await shoot("etf-house", Tall(1_700));
            await shoot("etf-house-large-text", large);
            string id = (await game.GetManagerAsync()).Etfs[0].Quote.Id;
            app.Show("etf:" + id);
            await shoot("etf-manage", Tall(2_200));
            await shoot("etf-manage-large-text", large);
            app.ShowSheet("etffee:" + id);
            await shoot("etf-fee", null);
            app.Show("etfbuild:" + id);
            await shoot("etf-change", Tall(1_800));
            app.Show("company:" + id);
            await shoot("etf-market", Tall(2_300));
            app.ShowSheet("managermoney");
            await shoot("etf-money", null);
            app.Show("market");
            await shoot("etf-on-market", Tall(1_500));
            app.Show("portfolio");
            await shoot("etf-portfolio", Tall(1_700));
            app.Show("worth");
            await shoot("etf-worth", Tall(1_300));
            app.Show("profile");
            await shoot("etf-profile", Tall(1_500));
        }
    }
}
