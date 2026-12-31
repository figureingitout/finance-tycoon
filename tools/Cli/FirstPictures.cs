using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>What a new player sees in the first ten minutes, with every page once as the phone shows it and once in full length.</summary>
    internal static class FirstPictures
    {
        private static readonly LayoutOptions Long = new LayoutOptions { Width = 440, Height = 3_400, Safe = new Edges(59, 0, 34, 0) };

        public static async Task ShootAsync(AppScreens app, GameSession session, Func<string, LayoutOptions?, Task> shoot)
        {
            int number = 0;
            async Task Both(string name)
            {
                await shoot((++number).ToString("00") + "-" + name, null);
                await shoot(number.ToString("00") + "-" + name + "-long", Long);
            }
            async Task Tap(string label)
            {
                AppFrame frame = await app.BuildAsync();
                PageButton button = (frame.Sheet ?? frame.Page).AllButtons().FirstOrDefault(item => item.Label == label || item.Spoken == label) ?? throw new InvalidOperationException("No button " + label + " on " + (frame.Sheet ?? frame.Page).Screen);
                string answer = await button.Run();
                Console.WriteLine(label + ": " + answer);
            }

            await Both("start");
            foreach (string sheet in new[] { "beginnings", "howtoplay", "copies" })
            {
                app.ShowSheet(sheet);
                await Both(sheet);
                app.HideSheets();
            }
            await Tap("Start playing");
            LocalGameService game = session.Game!;
            await Both("begun");
            foreach (string tab in new[] { "market", "property", "companies", "news", "profile" })
            {
                app.Show(tab);
                await Both("tab-" + tab);
            }
            app.Show("work");
            await Both("work");
            JobView job = (await game.GetJobsAsync()).Where(item => item.Chance > Fix.Zero).OrderByDescending(item => item.Chance).First();
            CommandResult applied = await game.SubmitAsync(new ApplyForJob(job.Id));
            Console.WriteLine("apply: " + applied.Message);
            game.Pass(24 * 6);
            app.Show("portfolio");
            await Both("hired");
            game.Pass(24 * 20);
            Console.WriteLine("account: " + (await game.SubmitAsync(new OpenBrokerage(Money.FromUnits(200)))).Message);
            app.Show("portfolio");
            await Both("with-account");
            app.Show("market");
            await Both("market-ready");
            app.Show("company:" + game.World.Companies.Companies[0].Settings.Id);
            await Both("company");
            await Tap("Buy");
            await Both("order");
            Console.WriteLine("net worth " + (await game.GetLifeAsync()).Cash + ", " + game.World.Today.Words);
            foreach (string place in new[] { "town:0", "credit", "study", "living" })
            {
                app.Show(place);
                await Both(place.Split(':')[0]);
            }
        }
    }
}
