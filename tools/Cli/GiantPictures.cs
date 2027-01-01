using System;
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
    /// <summary>Giant projects from the plan to the last step, and where they lie on the maps.</summary>
    internal static class GiantPictures
    {
        public static async Task ShootAsync(AppScreens app, GameSession session, Func<string, LayoutOptions?, Task> shoot)
        {
            LocalGameService game = session.Game!;
            GameWorld world = game.World;
            LayoutOptions Tall(int height) => new LayoutOptions { Width = 440, Height = height, Safe = new Edges(59, 0, 34, 0) };
            void Pay() => world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(900_000_000_000)));
            Giant? Of(string kind) => world.GiantOf(world.Player, kind);
            async Task Look(string kind, string name, int height)
            {
                app.Show("giant:" + Of(kind)!.Number);
                await shoot(name, Tall(height));
            }
            app.Show("giants");
            await shoot("giants-new", Tall(2_000));
            async Task KeepPlaying()
            {
                // Somebody this rich has reached every goal, and the result would cover the pages.
                AppFrame frame = await app.BuildAsync();
                if (frame.Sheet?.Footer.Find(button => button.Label == "Keep playing") is PageButton close) await close.Run();
            }
            foreach (string kind in new[] { "island", "team" })
            {
                app.Show("giantstart:" + kind);
                await shoot("start-" + kind, Tall(2_500));
            }
            app.ShowSheet("giantcity:island");
            await shoot("start-city", null);
            app.Show("giants");
            for (int i = 0; i < 5; i++) Pay();
            string city = world.Estate.Map.Cities[0].Id;
            await game.SubmitAsync(new BeginGiant("island", "Long Shallows", "flamingrove", 0));
            await game.SubmitAsync(new BeginGiant("space", "Farther Out", "flamingrove", 0));
            await game.SubmitAsync(new BeginGiant("team", "New York Mudhammers", city, 0, "football", 1, 11));
            await game.SubmitAsync(new BeginGiant("district", "North Meadows", city, 0));
            await Look("district", "district-begin", 2_200);
            await Look("team", "team-new", 2_200);
            await game.SubmitAsync(new BuildGiant(Of("team")!.Number, 0));
            bool trouble = false, stadium = false;
            int seen = 0, began = world.Today.Year;
            while (world.Today.Year < began + 24 && world.Giants.Any(giant => world.StepOf(giant) != null))
            {
                game.Pass(24 * 28);
                await KeepPlaying();
                if (world.GetAccount(world.PlayerCash).Balance < Money.FromUnits(900_000_000_000)) Pay();
                foreach (Giant giant in world.Giants.ToArray())
                {
                    if (giant.Trouble.Length > 0)
                    {
                        if (!trouble) await Look(giant.Kind, "trouble", 2_000);
                        trouble = true;
                        await game.SubmitAsync(new AnswerGiant(giant.Number, 0));
                    }
                    if (giant.Kind == "team" && giant.IsBuilding && giant.Done > Fix.Ratio(1, 2) && !stadium)
                    {
                        stadium = true;
                        app.Show("town:" + world.StadiumOf(giant)!.Neighborhood);
                        await shoot("town-site", Tall(1_100));
                    }
                    if (!giant.IsBuilding && world.StepOf(giant) != null) await game.SubmitAsync(new BuildGiant(giant.Number, 0));
                }
                Giant district = Of("district")!;
                int stage = district.Parts.Count * 2 + (district.IsBuilding && district.Done > Fix.Ratio(1, 2) ? 1 : 0);
                if (stage <= seen) continue;
                seen = stage;
                await Look("district", "district-" + stage, 2_400);
                if (stage % 2 == 1) continue;
                app.Show("city:0");
                await shoot("city-" + stage, Tall(1_500));
            }
            app.Show("giants");
            await shoot("giants-mine", Tall(2_200));
            foreach (string kind in new[] { "island", "space", "team" }) await Look(kind, kind + "-done", 2_200);
            app.Show("giantteam:" + Of("team")!.Number);
            await shoot("team", Tall(4_600));
            await shoot("team-large-text", new LayoutOptions { Width = 390, Height = 7_000, TextScale = 1.9f, Safe = new Edges(50, 0, 34, 0) });
            StadiumGround ground = world.StadiumOf(Of("team")!)!;
            app.Show("stadium:" + (ground.Neighborhood * LotMaker.NumbersPerPlace + ground.Block * 4));
            await shoot("stadium", null);
            app.Show("townmap:" + ground.Neighborhood);
            await shoot("townmap", null);
            app.Show("property");
            await shoot("property", Tall(1_500));
            app.Show("city:0");
            await shoot("city-done", Tall(2_600));
            app.Show("portfolio");
            await shoot("portfolio", Tall(1_500));
            app.Show("profile");
            await shoot("profile", Tall(1_700));
            await Look("island", "island-large-text", 1_000);
            app.Show("giant:" + Of("island")!.Number);
            await shoot("island-large-text", new LayoutOptions { Width = 390, Height = 4_200, TextScale = 1.9f, Safe = new Edges(50, 0, 34, 0) });
        }
    }
}
