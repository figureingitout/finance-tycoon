using System;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Pictures of a family from the first evening out to the child who carries on.</summary>
    internal static class FamilyPictures
    {
        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot)
        {
            GameWorld world = game.World;
            Family family = world.FamilyOf(world.Player);
            var tall = new LayoutOptions { Width = 440, Height = 2000, Safe = new Edges(59, 0, 34, 0) };
            async Task Show(string place, string name, LayoutOptions? size = null)
            {
                app.Show("profile");
                app.Show(place);
                await shoot(name, size);
            }
            void Days(int days)
            {
                game.Speed = GameSpeed.Normal;
                for (int hours = days * 24; hours > 0 && !game.IsStopped;) hours -= game.Update(100);
            }
            void Age(int years) => world.Submit(world.GameOwner, world.Actors.LastNumber(world.GameOwner) + 1, new OwnerAction(OwnerReason.Test, new AgeFamily(world.Player, years)));

            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(40_000_000)));
            Days(3);
            app.Show("profile");
            if ((await app.BuildAsync()).Sheet is { } result) await result.Help!.Run();
            await shoot("profile", null);
            await Show("family", "family-alone", tall);
            while (family.Partner == null)
            {
                if (family.Candidates.Count > 0) await game.SubmitAsync(new AskOut(family.Candidates[0].Number));
                else Days(20);
            }
            await game.SubmitAsync(new SetFamilyHours(10));
            Days(20);
            await Show("partner", "partner-dating", tall);
            while (world.WhyNotMarry(family).Length > 0)
            {
                await game.SubmitAsync(new GoOut("dinner"));
                Days(7);
            }
            await Show("partner", "partner-marry", tall);
            await game.SubmitAsync(new Marry("friends"));
            foreach (string name in new[] { "Wren", "Theo" })
            {
                app.Show("family");
                app.ShowSheet("newchild");
                if (name == "Wren") await shoot("newchild", null);
                await game.SubmitAsync(new PlanChild(false, name, name == "Wren" ? "Elena" : "Nadia"));
                Days(300);
            }
            await Show("family", "family", tall);
            Age(9);
            await Show("relative:" + family.Children()[0].Number, "child", tall);
            await Show("trusts", "trusts-none");
            app.ShowSheet("newtrust");
            await shoot("newtrust", null);
            await game.SubmitAsync(new OpenTrust("College and beyond", "mix", Money.FromUnits(2_000_000)));
            Days(40);
            await Show("trusts", "trusts");
            await Show("trust:" + family.Trusts[0].Number, "trust", tall);
            await Show("passing", "passing", tall);
            Age(20);
            await Show("family", "family-later", tall);
            Age(20);
            Age(20);
            Age(12);
            for (int month = 0; month < 200 && !game.IsStopped; month++) Days(30);
            app.Show("profile");
            await shoot("farewell", null);
            await game.SubmitAsync(new ContinueAs(family.Children()[1].Number));
            await Show("family", "family-next", tall);
            await Show("records", "records");
            await Show("settings", "settings", tall);
            await Show("versions", "versions", tall);
        }
    }
}
