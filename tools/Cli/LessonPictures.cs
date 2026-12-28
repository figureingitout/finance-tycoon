using System;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Plays every lesson the way it asks to be played, with a picture of every step.</summary>
    internal static class LessonPictures
    {
        public static async Task ShootAsync(AppScreens app, LocalGameService game, GuideBook guide, Func<string, LayoutOptions?, Task> shoot)
        {
            GameWorld world = game.World;
            void Give(long amount) => world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(amount)));
            app.Show("portfolio");
            await shoot("lesson-offer", null);
            await PlayAsync(app, game, guide.Lesson("look_around")!, shoot);
            await PlayAsync(app, game, guide.Lesson("first_job")!, shoot);
            app.Show("market");
            Give(2_000);
            await game.SubmitAsync(new OpenBrokerage(Money.FromUnits(1_000)));
            Hours(world, 24);
            await PlayAsync(app, game, guide.Lesson("first_share")!, shoot);
            app.Show("market");
            await shoot("lesson-offer-fund", null);
            Give(800_000);
            await game.SubmitAsync(new FoundFirm("coffee_shop", world.Goods.Settings.Regions[0].Id, "Harbor Cup", Money.FromUnits(600_000), 20));
            Hours(world, 24 * 200);
            foreach (GuideLesson lesson in guide.Lessons)
            {
                if (lesson.Id is "look_around" or "first_job" or "first_share") continue;
                await PlayAsync(app, game, lesson, shoot);
            }
            app.Show("lessons");
            await shoot("lesson-list", new LayoutOptions { Width = 440, Height = 1700, Safe = new Edges(59, 0, 34, 0) });
        }

        private static void Hours(GameWorld world, int hours)
        {
            for (int tick = 0; tick < hours * GameClock.TicksPerDay / 24; tick++) world.Tick();
        }

        private static async Task PlayAsync(AppScreens app, LocalGameService game, GuideLesson lesson, Func<string, LayoutOptions?, Task> shoot)
        {
            app.Show("lessons");
            string answer = await (await app.BuildAsync()).Page.Items.First(item => item.Key == "lesson " + lesson.Id).Buttons.First().Run();
            if (answer.Length > 0) throw new InvalidOperationException(lesson.Id + ": " + answer);
            string last = "";
            for (int turn = 0; turn < 80; turn++)
            {
                AppFrame frame = await app.BuildAsync();
                LessonBar? bar = frame.Lesson;
                if (bar == null)
                {
                    if (frame.Sheet == null) return;
                    await frame.Sheet.Help!.Run();
                    continue;
                }
                int number = int.Parse(bar.Step.Split(' ')[1]);
                string name = "lesson-" + lesson.Id + "-" + (number + 1);
                if (name != last) await shoot(name, null);
                last = name;
                GuideLessonStep step = lesson.Steps[number];
                Page front = frame.Sheet ?? frame.Page;
                PageButton? go = bar.Buttons.Find(button => button.Label is "Next" or "Done" or "Take me there");
                if (go != null) await go.Run();
                else if (step.Runs)
                {
                    if (lesson.Id == "first_job" && turn % 4 == 0) await front.Items.OfType<RowItem>().First(row => row.Key.StartsWith("job ", StringComparison.Ordinal) && row.Tap != null).Tap!.Run();
                    Hours(game.World, 24);
                }
                else if (step.Until == "did:PlaceOrder")
                {
                    ((FieldItem)front.Items.First(item => item.Key == bar.Points)).Typed("1");
                    await (await app.BuildAsync()).Sheet!.Footer.Last().Run();
                }
                else if (step.At == "town")
                {
                    PanelItem? panel = front.Items.OfType<PanelItem>().FirstOrDefault();
                    if (panel != null) await panel.About.Items.OfType<RowItem>().First().Tap!.Run();
                    else
                    {
                        await front.Items.OfType<MapItem>().First().Buttons.First(button => !button.Spoken.Contains("mpty")).Run();
                        await shoot(name + "b", null);
                    }
                }
                else if (bar.Points == "@footer") await front.Footer.First(button => button.Label.StartsWith(step.Text.Contains("Sell") ? "Sell" : "Buy", StringComparison.Ordinal)).Run();
                else if (bar.Points == "@clock") await frame.Clock!.Buttons[1].Run();
                else
                {
                    string wanted = step.Until.Substring(step.Until.IndexOf(':') + 1);
                    await front.Items.First(item => item.Key == bar.Points).Buttons.First(button => step.Until.StartsWith("chosen:", StringComparison.Ordinal) ? button.Label == wanted : button.Label != "What it means").Run();
                }
            }
            throw new InvalidOperationException(lesson.Id + " never ends");
        }
    }
}
