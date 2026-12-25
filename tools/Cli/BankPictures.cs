using System;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.AdminTools;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Pictures of the Central Bank, of bankruptcies and rescues, and of the owner's menu.</summary>
    internal static class BankPictures
    {
        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, Task> shoot)
        {
            GameWorld world = game.World;
            async Task Show(string place, string name)
            {
                app.Show(place);
                await shoot(name);
            }
            async Task Press(string label, string key = "")
            {
                AppFrame frame = await app.BuildAsync();
                Page page = frame.Sheet ?? frame.Page;
                string message = await (key.Length == 0 ? page.AllButtons() : page.Items.First(item => item.Key == key).Buttons).First(button => button.Label == label).Run();
                if (message.Contains("not", StringComparison.Ordinal)) throw new InvalidOperationException(message);
            }
            async Task Type(string key, string text) => ((FieldItem)(await app.BuildAsync()).Page.Items.First(item => item.Key == key)).Typed(text);
            void Order(Command command)
            {
                CommandResult result = new AdminConsole(game).Do(OwnerReason.Test, command);
                if (!result.Accepted) throw new InvalidOperationException(result.Message);
            }
            void Days(int days)
            {
                game.Speed = GameSpeed.Normal;
                for (int hours = days * 24; hours > 0;) hours -= game.Update(100);
            }

            Order(new DecideCompany("vantree", CompanyStep.Reorganize));
            Days(2);
            Order(new DecideCompany("quernhollow", CompanyStep.Close));
            Days(2);
            string rescued = world.Companies.Companies.Select(company => company.Settings.Id).First(id => new AdminConsole(game).Do(OwnerReason.Test, new DecideCompany(id, CompanyStep.Rescue)).Accepted);
            Days(3);
            app.Show("market");
            await Show("economy", "economy");
            await Show("reserve", "reserve");
            await Show("company:vantree", "company-court");
            await Show("company:" + rescued, "company-rescued");
            Days(400);
            await Show("cases", "cases");
            foreach (CaseView item in (await game.GetReserveAsync()).Cases.Take(3)) await Show("case:" + item.Case.Number, "case-" + item.CompanyId);
            app.Show("market");
            FirmsView firms = await game.GetFirmsAsync();
            await Show("askreserve:firm:" + firms.Mine[0].Number, "askreserve");
            await Show("settings", "settings");
            await Show("owner", "owner");
            await Show("ownerbank", "ownerbank");
            await Type("rate", "6");
            await Press("Set the rate");
            await shoot("ownerdo");
            await Press("Choose", "reason " + (int)OwnerReason.Stability);
            await shoot("ownerdo-chosen");
            await Press("Do it");
            foreach (string page in new[] { "ownerevents", "ownergood:chips", "ownertaxes", "ownercompanies", "ownercompany:moonbean", "ownerpeople", "ownerperson:" + world.Player.Value, "ownerlend:firm:" + firms.Mine[0].Number, "ownerback", "ownerlog" }) await Show(page, page.Split(':')[0]);
        }
    }
}
