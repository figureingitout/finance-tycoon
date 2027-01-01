using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Choices with a story, before and after, and the weekly goals.</summary>
    internal static class ChoicePictures
    {
        private const int MostStories = 9;

        public static async Task ShootAsync(AppScreens app, GameSession session, Func<string, LayoutOptions?, Task> shoot)
        {
            LocalGameService game = session.Game!;
            GameWorld world = game.World;
            LayoutOptions Tall(int height) => new LayoutOptions { Width = 440, Height = height, Safe = new Edges(59, 0, 34, 0) };
            app.Show("weekly");
            await shoot("weekly-new", null);
            app.Show("choices");
            await shoot("choices-none", null);
            app.Show("portfolio");
            world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(3_000_000)));
            var shown = new HashSet<int>();
            for (int day = 0; day < 1_500 && shown.Count < MostStories; day++)
            {
                game.Pass(24);
                if (world.OpenChoice is not Choice open || !shown.Add(open.Number)) continue;
                if (shown.Count == 1)
                {
                    await shoot("choice-card", Tall(1_300));
                    app.Show("choices");
                    await shoot("choices-first", null);
                }
                app.ShowSheet("choice:" + open.Number);
                await shoot("choice-" + open.Number, Tall(1_050));
                if (shown.Count == 2)
                {
                    await shoot("choice-small", new LayoutOptions { Width = 375, Height = 812, Safe = new Edges(50, 0, 34, 0) });
                    await shoot("choice-large-text", new LayoutOptions { Width = 390, Height = 2_600, TextScale = 1.9f, Safe = new Edges(50, 0, 34, 0) });
                }
                PageButton pick = (await app.PageAsync()).Sheet!.AllButtons().First(button => button.Label == "Choose this");
                await pick.Run();
                await shoot("choice-" + open.Number + "-after", Tall(1_050));
                app.HideSheets();
            }
            foreach (Choice over in world.Choices.Where(choice => choice.IsOver && choice.End >= 0).Take(4).ToList())
            {
                app.ShowSheet("choice:" + over.Number);
                await shoot("choice-" + over.Number + "-end", Tall(1_100));
                app.HideSheets();
            }
            app.Show("choices");
            await shoot("choices", Tall(1_300));
            app.Show("weekly");
            await shoot("weekly", null);
            await shoot("weekly-large-text", new LayoutOptions { Width = 390, Height = 2_600, TextScale = 1.9f, Safe = new Edges(50, 0, 34, 0) });
            await (await app.PageAsync()).Page.AllButtons().First(button => button.Label == "Pick this").Run();
            await shoot("weekly-picked", null);
            app.Show("portfolio");
            await shoot("weekly-row", Tall(1_300));
            app.Show("profile");
            await shoot("choices-profile", Tall(1_700));
        }
    }
}
