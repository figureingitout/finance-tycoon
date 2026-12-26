using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;

namespace Tycoon.Sim.Life
{
    /// <summary>What a bank looks at before it lends on a building or on land.</summary>
    public struct MortgageAsk
    {
        /// <summary>The lower of the price and the value.</summary>
        public Money Worth;
        public bool IsHome;
        public bool IsLand;

        /// <summary>What a month of rent leaves after costs. Zero for a home.</summary>
        public Money RentLeft;

        /// <summary>For a home: a month of property tax, insurance and upkeep.</summary>
        public Money Costs;
        public int Years;

        /// <summary>The largest part of the worth, for each band of credit score.</summary>
        public IReadOnlyList<Fix> Shares;

        /// <summary>Added to the ten-year government bond before the part for a weak score.</summary>
        public Fix Spread;
        public Fix ScoreShare;
        public Fix MostOfIncome;
        public Fix RentCover;

        /// <summary>The number of a mortgage that this one pays off, or 0.</summary>
        public int Replaces;
    }

    /// <summary>Owning a home, and borrowing for property.</summary>
    public sealed partial class LifeEngine
    {
        public const string OwnHomeId = "own_home";
        private const int OwnHomeHours = 7;
        private const int DaysBetweenHomes = 365;

        private static LivingOption OwnHome(Person person) => new LivingOption { Id = OwnHomeId, Name = "Your own home", Comfort = person.HomeComfort, WeeklyHours = OwnHomeHours };

        /// <summary>Moves someone from a rented home into their own.</summary>
        public void MoveIntoOwnHome(Person person, int lot, Fix comfort)
        {
            ReturnRentDeposit(person);
            person.Living[HousingIndex] = _settings.Living[HousingIndex].Options[0].Id;
            person.HomeLot = lot;
            person.HomeComfort = comfort;
            ShrinkPlans(person);
        }

        /// <summary>The home was sold. The person sleeps on a friend's couch until they choose something.</summary>
        public void LeaveOwnHome(Person person)
        {
            person.HomeLot = -1;
            ShrinkPlans(person);
        }

        /// <summary>Pays a bill at once, or puts it with the overdue ones.</summary>
        public bool PayBill(Person person, string name, Money amount, GameDate today, List<Notice> notices) => Charge(person, name, "", amount, Money.Zero, today, notices);

        public CreditOffer OfferFor(Person person, in MortgageAsk ask, GameDate today)
        {
            CreditScore score = ScoreOf(person, today);
            Fix rate = _macro.Yield10Year + ask.Spread + SpreadFor(person, _settings.Credit.Of(score.Band).LoanSpread) * ask.ScoreShare;
            string refusal = RefusalFor(person, today);
            if (refusal.Length > 0) return new CreditOffer(refusal, Money.Zero, rate);
            foreach (CreditAccount account in person.Credit.Accounts)
            {
                if (ask.IsHome && account.Kind == CreditKind.Mortgage && !account.IsClosed && account.Number != ask.Replaces && account.Product == HomeLoan && today.DayNumber - account.Opened.DayNumber < DaysBetweenHomes)
                    return new CreditOffer("You took a mortgage for another home less than a year ago.", Money.Zero, rate);
            }

            Money room = YearlyIncome(person) * (ask.MostOfIncome * Twelfth);
            foreach (CreditAccount account in person.Credit.Accounts)
            {
                if (!account.IsClosed && account.Number != ask.Replaces) room -= MonthlyPayment(account);
            }
            if (ask.IsHome) room -= ask.Costs;
            else room = Money.Max(Money.Zero, room) * Fix.Ratio(1, 2) + Money.Max(Money.Zero, ask.RentLeft) * (Fix.One / ask.RentCover);
            if (room <= Money.Zero) return new CreditOffer("Your income does not leave enough for the payments.", Money.Zero, rate);
            Fix share = ask.Shares[(int)score.Band - 1];
            Money most = Money.Min(ask.Worth * (ask.IsLand ? share * Fix.Ratio(2, 3) : share), room * PaymentsWorth(rate, ask.Years * 12));
            most = Money.FromCents(most.Cents / 100_000 * 100_000);
            return most <= Money.Zero ? new CreditOffer("The bank would lend you less than its smallest mortgage.", Money.Zero, rate) : new CreditOffer("", most, rate);
        }

        /// <summary>Marks a mortgage given for a home to live in.</summary>
        public const string HomeLoan = "home";

        /// <summary>Pays out a mortgage that a bank has said yes to. Returns its number.</summary>
        public int OpenMortgage(Person person, string name, Money amount, Fix rate, int years, bool isHome, GameDate today)
        {
            CreditAccount account = person.Credit.Add(new CreditAccount
            {
                Kind = CreditKind.Mortgage, Product = isHome ? HomeLoan : "", Name = name, Opened = today, Balance = amount, Borrowed = amount, Rate = rate, Payment = PaymentFor(amount, rate, years * 12),
            });
            person.Credit.Inquiries.Add(new CreditInquiry(today, "Mortgage"));
            _ledger.Transfer(_outside, person.Cash, amount);
            return account.Number;
        }

        /// <summary>A loan from the person's own bank. The caller has checked everything and taken the money out of that bank.</summary>
        public int OpenBankLoan(Person person, string name, Money amount, Fix rate, int months, GameDate today)
        {
            CreditAccount account = person.Credit.Add(new CreditAccount { Kind = CreditKind.BankLoan, Name = name, Opened = today, Balance = amount, Borrowed = amount, Rate = rate, Payment = PaymentFor(amount, rate, months) });
            _ledger.Transfer(_outside, person.Cash, amount);
            return account.Number;
        }

        /// <summary>The interest that will be added to a loan if this is its payment day.</summary>
        public static Money InterestDue(Person person, int number, GameDate today)
        {
            CreditAccount? loan = person.Credit.Find(number);
            return loan == null || loan.IsClosed || person.Credit.Filing || today.Day != DebtDay || today.DayNumber - loan.Opened.DayNumber < DaysBeforeFirstPayment ? Money.Zero : loan.Balance * (loan.Rate * Twelfth);
        }

        /// <summary>What is still owed on a loan, with the payments that were missed.</summary>
        public static Money OwedOn(Person person, int number)
        {
            CreditAccount? account = person.Credit.Find(number);
            Money total = account == null ? Money.Zero : account.Balance;
            if (number == 0) return Money.Zero;
            foreach (OverdueBill bill in person.Overdue)
            {
                if (bill.Account == number) total += bill.Owed;
            }
            return total;
        }

        /// <summary>Days since the oldest missed payment on a loan, or 0.</summary>
        public static long DaysLate(Person person, int number, GameDate today)
        {
            long most = 0;
            foreach (OverdueBill bill in person.Overdue)
            {
                if (number != 0 && bill.Account == number) most = System.Math.Max(most, today.DayNumber - bill.Since.DayNumber);
            }
            return most;
        }

        /// <summary>Clears a mortgage when its lot is sold. What cash does not cover stays as a debt. Returns that part.</summary>
        public Money ClearMortgage(Person person, int number, GameDate today)
        {
            Money owed = OwedOn(person, number);
            if (person.Credit.Find(number) is CreditAccount account)
            {
                account.Balance = Money.Zero;
                Close(person, account, today);
            }
            person.Overdue.RemoveAll(bill => number != 0 && bill.Account == number);
            Money pay = Money.Min(owed, _ledger.Get(person.Cash).Balance);
            if (pay > Money.Zero) Spend(person, pay, Money.Zero);
            AddDebt(person, CreditKind.PropertyDebt, "Property debt", owed - pay, _macro.BaseRate + Fix.Ratio(5, 100), today);
            return owed - pay;
        }
    }
}
