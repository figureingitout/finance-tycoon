using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Tax;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Lists what is due in the next weeks. Only uses dates the player could know. Never changes the world.</summary>
    internal static class ComingUpReader
    {
        public const int DaysAhead = 45;

        public static List<ComingUpView> Read(GameWorld world)
        {
            var found = new List<ComingUpView>();
            GameDate today = world.Today;
            Person person = world.PlayerPerson;
            AddWork(world, person, found);
            AddBills(world, person, found);
            foreach (TaxBill bill in world.Taxes.FileOf(world.Player).Bills)
            {
                bool late = today > bill.Due;
                found.Add(new ComingUpView { Date = late ? today : bill.Due, Topic = NoticeTopic.Taxes, Text = late ? "Late tax bill" : "Tax bill", Amount = bill.Owed, IsPayment = true });
            }
            Money refund = world.Taxes.FileOf(world.Player).Refund;
            if (refund > Money.Zero)
            {
                GameDate day = GameDate.Of(today.Year, 2, TaxOffice.DueDay);
                found.Add(new ComingUpView { Date = day >= today ? day : GameDate.Of(today.Year + 1, 2, TaxOffice.DueDay), Topic = NoticeTopic.Taxes, Text = "Tax refund", Amount = refund });
            }
            BrokerAccount? account = world.PlayerBroker;
            if (account != null) AddShares(world, account, found);

            found.RemoveAll(item => item.Date.DayNumber - today.DayNumber > DaysAhead);
            Sort(found);
            return found;
        }

        private static void AddWork(GameWorld world, Person person, List<ComingUpView> found)
        {
            // Everything of a day happens at six in the morning, so today only counts before that.
            GameDate day = FirstDay(world);
            if (person.Job.Length > 0)
            {
                while (!LifeEngine.IsPayday(day)) day = day.AddDays(1);
                found.Add(new ComingUpView { Date = day, Topic = NoticeTopic.Work, Text = "Payday, before tax", Amount = person.YearlyPay * Fix.Ratio(1, LifeEngine.PaysPerYear) });
            }
            foreach (Application item in person.Applications)
                found.Add(new ComingUpView { Date = item.Day, Topic = NoticeTopic.Work, Text = "Answer about " + world.Life.Settings.FindJob(item.Job)!.Title });
        }

        private static void AddBills(GameWorld world, Person person, List<ComingUpView> found)
        {
            LifeSettings life = world.Life.Settings;
            for (int i = 0; i < life.Living.Count; i++)
            {
                LivingKind kind = life.Living[i];
                LivingOption option = kind.Find(person.Living[i])!;
                Money cost = world.Life.MonthlyCost(option);
                if (kind.Weekly || cost <= Money.Zero) continue;
                Money tax = kind.SalesTaxed ? cost * world.Taxes.Rules.Sales : Money.Zero;
                found.Add(new ComingUpView { Date = NextDay(world, kind.Day), Topic = NoticeTopic.Living, Text = kind.Name, Amount = cost + tax, IsPayment = true });
            }
            foreach (CreditAccount account in person.Credit.Accounts)
            {
                // A card's next payment is known once its statement is out.
                Money due = account.IsCard ? account.PaysInFull ? account.StatementLeft : Money.Min(account.StatementLeft, world.Life.MonthlyPayment(account)) : world.Life.MonthlyPayment(account);
                if (account.IsClosed || due <= Money.Zero) continue;
                found.Add(new ComingUpView { Date = NextDay(world, account.IsCard ? LifeEngine.CardDueDay : LifeEngine.DebtDay), Topic = NoticeTopic.Debts, Text = account.Name, Amount = due, IsPayment = true });
            }
        }

        private static void AddShares(GameWorld world, BrokerAccount account, List<ComingUpView> found)
        {
            GameDate today = world.Today;
            if (account.State == MarginState.Called)
                found.Add(new ComingUpView { Date = account.Deadline, Topic = NoticeTopic.Margin, Text = "Margin call runs out", IsPayment = true });
            for (int i = 0; i < world.Companies.Companies.Count; i++)
            {
                long shares = world.Broker.SharesOf(account, i);
                if (shares == 0) continue;
                Company company = world.Companies.Companies[i];
                GameDate results = world.Companies.NextResultsDay(i, today);
                found.Add(new ComingUpView { Date = results, Topic = NoticeTopic.Other, Company = company.Settings.Id, Text = company.Settings.Name + " results" });

                // Results can still change a later dividend, so only a declared one is listed.
                if (company.Dividend <= 0 || company.NextDividend >= results) continue;
                Money amount = Money.FromCents(WideMath.MulDiv(System.Math.Abs(shares), company.Dividend, Exchange.Tick));
                found.Add(new ComingUpView
                {
                    Date = company.NextDividend, Topic = NoticeTopic.Dividends, Company = company.Settings.Id, Amount = amount, IsPayment = shares < 0,
                    Text = company.Settings.Name + (shares < 0 ? " dividend you owe" : " dividend"),
                });
            }
        }

        private static GameDate FirstDay(GameWorld world) => world.Hour < LifeEngine.StepHour ? world.Today : world.Today.AddDays(1);

        private static GameDate NextDay(GameWorld world, int dayOfMonth)
        {
            GameDate day = FirstDay(world);
            while (day.Day != dayOfMonth) day = day.AddDays(1);
            return day;
        }

        // Keeps the order of items that share a day, which List.Sort does not promise.
        private static void Sort(List<ComingUpView> items)
        {
            for (int i = 1; i < items.Count; i++)
            {
                ComingUpView item = items[i];
                int at = i;
                for (; at > 0 && items[at - 1].Date > item.Date; at--) items[at] = items[at - 1];
                items[at] = item;
            }
        }
    }
}
