using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Price alerts and notifications, with what a phone would show while the app is closed.</summary>
    internal static class AlertPictures
    {
        public static async Task ShootAsync(AppScreens app, LocalGameService game, DeviceSettings settings, PretendPhone phone, string folder, Func<string, LayoutOptions?, Task> shoot)
        {
            var tall = new LayoutOptions { Width = 440, Height = 1500, Safe = new Edges(59, 0, 34, 0) };
            app.Show("market");
            PositionView held = (await game.GetPortfolioAsync()).Positions.First(position => position.Quote.Kind == AssetKind.Share);
            string company = held.Quote.Id;
            app.Show("company:" + company);
            await shoot("alert-company", tall);
            app.ShowSheet("alert:" + company);
            await (await app.BuildAsync()).Sheet!.AllButtons().First(button => button.Label == "+10%").Run();
            await shoot("alert-sheet", null);
            string answer = await (await app.BuildAsync()).Sheet!.Footer.Single().Run();
            if ((await game.GetPriceAlertsAsync()).Count != 1) throw new InvalidOperationException(answer);
            await game.AddPriceAlertAsync("peach", (await game.GetCompanyAsync("peach"))!.Quote.Price * 8 / 10);
            await game.AddPriceAlertAsync("good:structural_steel", (await game.GetGoodAsync("structural_steel"))!.Quote.Price.Cents * 110);
            app.Show("alerts");
            await shoot("alert-list", null);
            app.Show("settings");
            await shoot("alert-settings", tall);
            app.Show("notifications");
            await shoot("notes-off", null);
            settings.Notes = true;
            await shoot("notes-waits", tall);
            game.CatchUpAllowed = true;
            settings.Tell(NoteKind.Money, true);
            await shoot("notes-on", tall);
            app.ShowSheet("widgets");
            await shoot("notes-widgets", null);

            app.Show("portfolio");

            // Close enough that it happens while the app is closed.
            settings.Tell(NoteKind.Money, false);
            await game.AddPriceAlertAsync(company, (await game.GetCompanyAsync(company))!.Quote.Price * 1005 / 1000);
            await app.LeaveAsync(phone.Now);
            var text = new StringBuilder();
            foreach (PhoneNote note in phone.Planned) text.Append(TimeSpan.FromMilliseconds(note.At - phone.Now)).Append(note.Quiet ? " quiet" : "").Append('\n').Append(note.Title).Append('\n').Append(note.Text).Append('\n').Append(note.Opens).Append("\n\n");
            File.WriteAllText(Path.Combine(folder, "notifications.txt"), text.ToString());
            File.WriteAllText(Path.Combine(folder, "widget.json"), phone.Shown);
            phone.Now += 9 * 3_600_000L;
            app.ComeBack();
            await shoot("notes-away", null);
        }

        /// <summary>A phone that writes down what it is told.</summary>
        internal sealed class PretendPhone : IPhoneNotes, IPhoneWidget
        {
            public long Now = 1_798_200_000_000;
            public IReadOnlyList<PhoneNote> Planned = Array.Empty<PhoneNote>();
            public string Shown = "";

            public NotePermission Permission => NotePermission.Allowed;
            public void Ask() { }
            public void OpenSettings() { }
            public void Plan(IReadOnlyList<PhoneNote> notes) => Planned = notes;
            public void Show(string data) => Shown = data;
            void IPhoneNotes.Clear() => Planned = Array.Empty<PhoneNote>();
            void IPhoneWidget.Clear() => Shown = "";
        }
    }
}
