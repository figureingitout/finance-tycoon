using System;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.AdminTools;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Pictures of banks: buying one, running it, borrowing from it, trouble, and the owner's tools.</summary>
    internal static class OwnBankPictures
    {
        public static async Task ShootAsync(AppScreens app, LocalGameService game, Func<string, Task> shoot)
        {
            GameWorld world = game.World;
            async Task Show(string place, string name)
            {
                app.Show("companies");
                app.Show(place);
                await shoot(name);
            }
            async Task Press(string label)
            {
                AppFrame frame = await app.BuildAsync();
                await (frame.Sheet?.AllButtons() ?? Enumerable.Empty<PageButton>()).Concat(frame.Page.AllButtons()).First(button => button.Label == label).Run(); // A goal that was just reached can lie on top.
            }
            void Order(Command command)
            {
                CommandResult result = new AdminConsole(game).Do(OwnerReason.Test, command);
                if (!result.Accepted) throw new InvalidOperationException(result.Message);
            }
            async Task Do(Command command)
            {
                CommandResult result = await game.SubmitAsync(command);
                if (!result.Accepted) throw new InvalidOperationException(result.Message);
            }
            void Give(Money amount) => world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, amount));
            void Days(int days)
            {
                game.Speed = GameSpeed.Normal;
                for (int hours = days * 24; hours > 0;) hours -= game.Update(100);
            }

            await Show("banks", "banks");
            await Show("openbank", "openbank");
            Give(Money.FromUnits(400_000_000));
            await Show("openbank:community", "openbank-community");
            BankQuote cheap = (await game.GetBanksAsync()).Others.Where(bank => bank.Wanted > Money.Zero).OrderBy(bank => bank.Wanted).First();
            await Show("bank:" + cheap.Number, "bank-offer");
            await Do(new ApplyToBuyBank(cheap.Number, cheap.Wanted));
            await Show("banks", "banks-waiting");
            Days(80);
            string mine = ":" + (await game.GetBanksAsync()).Mine[0].Number;
            int number = (await game.GetBanksAsync()).Mine[0].Number;
            await Do(new MoveBankMoney(number, Money.FromUnits(20_000_000), true));
            Days(200);
            await Show("companies", "companies-bank");
            await Show("bank" + mine, "bank");
            foreach (string page in new[] { "bankplan", "bankboss", "bankmoney", "bankbranches", "bankrules", "banksell" }) await Show(page + mine, page);
            await Show("bankloan" + mine, "bankloan-empty");
            await Press("Half");
            await shoot("bankloan");
            BankReport last = (await game.GetBankAsync(number))!.Reports[0];
            app.ShowSheet("bankbooks" + mine + ":" + last.Year + "-" + last.Quarter);
            await shoot("bankbooks");
            app.Show("companies");
            Bank other = world.Banks.Banks.Where(bank => bank.Owner == null && !bank.IsListed).OrderByDescending(bank => bank.Deposits).First();
            Order(new DecideBank(other.Number, BankStep.Close));
            await Show("banks", "banks-after");
            BankFailure failure = world.Banks.Failures[^1];
            app.ShowSheet("bankfailure:" + failure.Bank + ":" + failure.Date.DayNumber);
            await shoot("bankfailure");
            app.Show("companies");
            await Do(new BorrowFromBank(number, world.Banks.MostToOwner(world.Banks.Find(number)!) * Fix.Ratio(9, 10), 60));
            Days(3);
            Order(new SetBankRules(Fix.Ratio(16, 100), Fix.Ratio(3, 100), Fix.Ratio(5, 100), world.Banks.Rules.InsuredLimit, false));
            Days(12);
            await Show("bank" + mine, "bank-trouble");
            await Show("portfolio", "portfolio-alert");
            foreach (string page in new[] { "ownerbanks", "owneronebank" + mine }) await Show(page, page.Split(':')[0]);
        }
    }
}
