using System;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Pictures of world events: warning signs, a recession, a boom in a city, the news, and the switch that turns them off.</summary>
    internal static class EventPictures
    {
        public static async Task ShootStartAsync(AppScreens app, Func<string, LayoutOptions?, Task> shoot)
        {
            await (await app.BuildAsync()).Page.AllButtons().First(button => button.Label == "Sandbox").Run();
            await shoot("event-switch", new LayoutOptions { Width = 440, Height = 1500, Safe = new Edges(59, 0, 34, 0) });
        }

        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, LayoutOptions?, Task> shoot)
        {
            GameWorld world = game.World;
            var tall = new LayoutOptions { Width = 440, Height = 1600, Safe = new Edges(59, 0, 34, 0) };
            async Task Show(string start, string place, string name, LayoutOptions? size = null)
            {
                app.Show(start);
                if (place.Length > 0) app.Show(place);
                await shoot(name, size);
            }
            WorldEvent Start(string kind, string place, bool atOnce)
            {
                WorldEvent? open = world.WorldEvents.FirstOrDefault(item => item.Kind == kind && !item.IsOver);
                if (open != null) return open;
                CommandResult result = world.Submit(world.GameOwner, world.Actors.LastNumber(world.GameOwner) + 1, new OwnerAction(OwnerReason.Test, new StartEvent(kind, place, atOnce)));
                if (!result.Accepted) throw new InvalidOperationException(kind + ": " + result.Message);
                return world.WorldEvents[^1];
            }
            void Days(int days)
            {
                game.Speed = GameSpeed.Normal;
                for (int hours = days * 24; hours > 0 && !game.IsStopped;) hours -= game.Update(100);
            }

            WorldEvent slump = Start("recession", "", false);
            for (int day = 0; day < 80 && slump.Lines.Count < 2 && !slump.IsOver; day++) Days(1);
            await Show("news", "event:" + slump.Number, "event-signs", tall);
            WorldEvent boom = Start("property_boom", "", true);
            Days(1);
            WorldEvent films = Start("writing_machines", "", true);
            for (int day = 0; day < 200 && !slump.IsOver && !slump.HasStruck; day++) Days(1);
            if (slump.IsOver) slump = Start("recession", "", true);
            Days(50);
            await Show("news", "event:" + slump.Number, "event-recession", tall);
            await Show("news", "event:" + boom.Number, "event-boom", tall);
            await Show("news", "event:" + films.Number, "event-films", tall);
            await Show("news", "world", "event-list");
            app.Show("news");
            await (await app.BuildAsync()).Page.AllButtons().First(button => button.Label == "Economy and goods").Run();
            await shoot("event-news", null);
            await Show("market", "", "event-market");
            await Show("market", "economy", "event-economy");
            app.Show("news");
            app.ShowSheet("term:world_event");
            await shoot("event-help", null);
            await Show("profile", "owner", "event-owner-menu");
            app.Show("ownerevents");
            await shoot("event-owner", tall);
            app.Show("ownerevent:property_crash");
            await shoot("event-owner-one", null);
        }
    }
}
