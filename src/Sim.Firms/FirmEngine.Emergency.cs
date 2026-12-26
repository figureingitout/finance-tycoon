using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Firms
{
    /// <summary>Loans from the Central Bank to private businesses, and customers that do not pay.</summary>
    public sealed partial class FirmEngine
    {
        public const int EmergencyMonths = 24;
        private const int DaysCovered = 90;

        /// <summary>What closed businesses could not pay back to the Central Bank. The world clears it.</summary>
        public List<(int Firm, Money Paid)> Settled { get; } = new List<(int, Money)>();

        /// <summary>Enough for about three months of costs, with half of its stock and machines standing behind the loan. Dearer than any ordinary one.</summary>
        public FirmLoanOffer EmergencyOffer(Firm firm)
        {
            Money behind = (firm.Property + firm.StockValue) * Half - firm.Debt - firm.Emergency, needs = DailyCosts(firm) * Fix.FromInt(DaysCovered) + firm.Bills - firm.Emergency;
            Money most = ValueOf(firm) > Money.Zero ? Rounded(Money.Max(Money.Zero, Money.Min(behind, needs))) : Money.Zero;
            return new FirmLoanOffer(most, Fix.Max(_macro.BaseRate + Fix.Ratio(5, 100), LoanFor(firm, false).Rate + Fix.Ratio(1, 100)).RoundTo(Fix.Ratio(1, 1_000)));
        }

        /// <summary>The caller has checked the amount. Unpaid bills are paid with it at once.</summary>
        public void TakeEmergencyLoan(Firm firm, Money amount, Fix rate, GameDate today)
        {
            firm.Emergency += amount;
            firm.EmergencyRate = rate;
            firm.EmergencyPayment = Money.FromCents(firm.Emergency.Cents / EmergencyMonths + 1);
            firm.Current.Borrowed += amount;
            _ledger.Transfer(_outside, firm.Account, amount);
            PayBills(firm, today);
        }

        private void PayEmergency(Firm firm, GameDate today)
        {
            if (firm.Emergency == Money.Zero) return;
            Money due = Money.Min(firm.Emergency, firm.EmergencyPayment);

            // What is missing becomes a bill like any other. Someone else has then paid the Central Bank.
            firm.Emergency -= due;
            firm.Current.Borrowed -= due;
            Pay(firm, due, today);
        }

        private FirmOutcome RepayEmergency(Firm firm, Money amount, out string message)
        {
            amount = Money.Min(amount, firm.Emergency);
            if (amount > CashOf(firm))
            {
                message = "The business has " + CashOf(firm) + ".";
                return FirmOutcome.NotEnoughMoney;
            }
            _ledger.Transfer(firm.Account, _outside, amount);
            firm.Emergency -= amount;
            firm.Current.Borrowed -= amount;
            message = "Paid back " + amount + (firm.Emergency == Money.Zero ? ". The loan from the Central Bank is gone." : " to the Central Bank. " + firm.Emergency + " is left.");
            return FirmOutcome.Done;
        }

        /// <summary>The Central Bank wants its money now. What the business does not have becomes an unpaid bill.</summary>
        public void CallEmergency(Firm firm, GameDate today)
        {
            Money due = firm.Emergency;
            firm.Emergency = Money.Zero;
            firm.Current.Borrowed -= due;
            Pay(firm, due, today);
        }

        /// <summary>When a business closes, the Central Bank is paid before anyone else. The world hands the money on.</summary>
        private void SettleEmergency(Firm firm)
        {
            if (firm.Emergency == Money.Zero) return;
            Money paid = Money.Min(CashOf(firm), firm.Emergency);
            if (paid > Money.Zero) _ledger.Transfer(firm.Account, _outside, paid);
            firm.Emergency = Money.Zero;
            Settled.Add((firm.Number, paid));
        }

        /// <summary>What it sold on an average day of the last quarter.</summary>
        public static Money DailySales(Firm firm) => firm.Reports.Count == 0 ? Money.Zero : Money.FromCents(firm.Reports[firm.Reports.Count - 1].Sales.Cents / 91);

        /// <summary>A customer went bankrupt and will never pay for what it got.</summary>
        public void LoseBill(Firm firm, Money lost, GameDate today)
        {
            firm.Current.Sales -= lost;
            Pay(firm, lost, today);
        }
    }
}
