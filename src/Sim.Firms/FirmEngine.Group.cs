using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.Firms
{
    /// <summary>Businesses that own shares and other businesses: who holds what, the tax on it, and what goes along in a sale.</summary>
    public sealed partial class FirmEngine
    {
        /// <summary>A business that owns one that owns one that owns one. Deeper than that nobody keeps track.</summary>
        public const int MostLevels = 4;
        public const int DaysUntilAllSold = 30;

        /// <summary>What the shares of a business are worth today, with its cash at the broker, and what they cost. The world knows.</summary>
        public Func<Firm, (Money Worth, Money Cost)>? AskShares { get; set; }

        /// <summary>With its cash at the broker.</summary>
        public (Money Worth, Money Cost) SharesOf(Firm firm) => firm.Brokerage.Value < 0 || AskShares == null ? default : AskShares(firm);

        public bool HasShares(Firm firm) => SharesOf(firm).Worth > Money.Zero;
        public Firm? ParentOf(Firm firm) => firm.Parent == 0 ? null : Find(firm.Parent);

        /// <summary>Everything that a person decides about.</summary>
        public List<Firm> OwnersFirms(ActorId owner) => _firms.FindAll(firm => firm.Owner == owner);
        public List<Firm> OwnedBy(Firm firm) => _firms.FindAll(other => other.Parent == firm.Number);

        /// <summary>The one at the top, which a person or a trust holds.</summary>
        public Firm TopOf(Firm firm)
        {
            while (ParentOf(firm) is Firm parent) firm = parent;
            return firm;
        }

        public bool GroupHasShares(Firm firm) => HasShares(firm) || OwnedBy(firm).Exists(GroupHasShares);

        private int LevelsAbove(Firm firm) => ParentOf(firm) is Firm parent ? 1 + LevelsAbove(parent) : 0;

        private int LevelsBelow(Firm firm)
        {
            int most = 0;
            foreach (Firm other in OwnedBy(firm)) most = Math.Max(most, 1 + LevelsBelow(other));
            return most;
        }

        private Money InvestmentsAtCost(Firm firm)
        {
            Money total = SharesOf(firm).Cost;
            if (firm.Owner != null) foreach (Firm other in _firms) if (other.Parent == firm.Number) total += Basis(other);
            return total;
        }

        private static FirmOutcome SharesFirst(Firm firm, out string message)
        {
            message = "Shares do not go along with a business. Sell the ones that " + firm.Name + " and its businesses hold first, and wait until the evening, when the money is back at its bank.";
            return FirmOutcome.NotAvailable;
        }

        /// <summary>Whether a business can put money into something else now.</summary>
        /// <param name="levels">How many levels of businesses would come below it. None for shares.</param>
        public bool MayInvest(Firm firm, int levels, out string message)
        {
            Firm? late = firm;
            while (late != null && late.Bills == Money.Zero) late = ParentOf(late);
            message = late != null ? late.Name + " has unpaid bills. They come first."
                : firm.Emergency > Money.Zero ? firm.Name + " must repay the Central Bank first."
                : LevelsAbove(firm) + levels >= MostLevels ? "Businesses can own each other in at most " + MostLevels + " levels." : "";
            return message.Length == 0;
        }

        /// <summary>From now on payouts go to this account. A business that another one or a trust holds pays its own tax.</summary>
        private static void Hold(Firm firm, AccountId account, Firm? parent, long trust = -1)
        {
            firm.OwnerAccount = parent?.Account ?? account;
            firm.Parent = parent?.Number ?? 0;
            firm.Trust = trust;
            if (!firm.IsHeldDirectly) firm.PassesThrough = firm.PassesNextYear = false;
        }

        // ---- Tax -------------------------------------------------------------------------------------------

        /// <summary>What counts as income for tax, and the losses on investments that are left for later gains.</summary>
        private static (Money Income, Money Losses) Taxable(Firm firm, FirmReport q)
        {
            Money gains = q.Gains - firm.GainLosses, losses = Money.Max(Money.Zero, -gains);
            Money income = q.OperatingProfit - q.Interest - q.OneTime + q.Dividends + q.FromOwned + Money.Max(Money.Zero, gains);
            return (firm.PassesThrough ? income : income - q.Untaxed, losses);
        }

        private Money TaxOn(Firm firm, Money income) => Money.Max(Money.Zero, income - firm.TaxLosses) * TaxRateOf(firm);

        /// <summary>What is taken of the profit of a business that pays its own tax.</summary>
        public Fix TaxRateOf(Firm firm) => firm.IsAbroad ? Around!(firm.Country).Tax : _profitTax();

        /// <summary>The tax that a quarter costs so far, for a business that pays its own.</summary>
        public Money TaxSoFar(Firm firm) => firm.PassesThrough || firm.Owner == null ? Money.Zero : TaxOn(firm, Taxable(firm, firm.Current).Income);

        /// <summary>Pays the tax on a quarter, or hands the income on to the owner. Returns what the business paid.</summary>
        private Money Assess(Firm firm, FirmReport q, GameDate day)
        {
            (Money income, Money losses) = Taxable(firm, q);
            firm.GainLosses = losses;
            if (firm.PassesThrough && firm.Owner != null)
            {
                firm.TaxedProfit += income;
                Events.Add(new FirmEvent(firm, FirmEventKind.PassedOn, income, income));
                return Money.Zero;
            }
            Money tax = TaxOn(firm, income);
            firm.TaxLosses = Money.Max(Money.Zero, firm.TaxLosses - income);
            PayTax(firm, tax, day);
            return tax;
        }

        // ---- Investments -----------------------------------------------------------------------------------

        /// <summary>Money went to the broker, or came back with an amount below zero.</summary>
        public void MovedToBroker(Firm firm, Money amount) => firm.Current.AddedInvestments += amount;

        /// <summary>A dividend or interest. It is still at the broker.</summary>
        /// <param name="ofCompany">Half of what a company pays is free of tax, because the company paid tax on it already.</param>
        public void CountDividend(Firm firm, Money amount, bool ofCompany)
        {
            firm.Current.Dividends += amount;
            if (ofCompany && amount > Money.Zero) firm.Current.Untaxed += amount * Half;
            firm.Current.AddedInvestments += amount;
        }

        /// <summary>Shares were sold. The money is still at the broker.</summary>
        public void CountGain(Firm firm, Money amount)
        {
            firm.Current.Gains += amount;
            firm.Current.AddedInvestments += amount;
        }

        private static void CountSale(Firm firm, Firm parent, Money price)
        {
            Money basis = Basis(firm);
            parent.Current.Gains += price - basis;
            parent.Current.AddedInvestments -= basis;
        }

        /// <summary>Sells every business it owns at once, for what a quick sale brings.</summary>
        private void SellOwned(Firm firm, GameDate today)
        {
            foreach (Firm other in OwnedBy(firm))
            {
                Money price = QuickPrice(other);
                if (price > Money.Zero) HandOver(other, price, today);
                else Close(other, today, Fix.Ratio(5, 10), Fix.Ratio(35, 100), FirmEventKind.Failed);
            }
        }

        /// <summary>The new owner takes over the bank balance along with the loans, and everything it owns. Tax so far is paid first.</summary>
        private void GoAlong(Firm firm, GameDate today)
        {
            foreach (Firm other in OwnedBy(firm))
            {
                GoAlong(other, today);
                Remove(other);
            }
            firm.Current.Tax = Assess(firm, firm.Current, today);
            Money cash = CashOf(firm);
            if (cash > Money.Zero) _ledger.Transfer(firm.Account, _outside, cash);
        }

        // ---- Changing hands inside the family --------------------------------------------------------------

        public bool MayPutUnder(Firm firm, Firm parent, out string message)
        {
            for (Firm? above = parent; above != null; above = ParentOf(above))
            {
                if (above != firm) continue;
                message = above == parent ? "A business cannot own itself." : firm.Name + " already owns " + parent.Name + ".";
                return false;
            }
            return MayInvest(parent, 1 + LevelsBelow(firm), out message);
        }

        /// <summary>Puts a business of the owner under another one of theirs. Nothing is sold, so nothing is taxed.</summary>
        public FirmOutcome PutUnder(Firm firm, Firm parent, out string message)
        {
            if (!MayPutUnder(firm, parent, out message)) return FirmOutcome.NotAvailable;
            Money basis = Basis(firm);
            Hold(firm, default, parent);

            // In the books it goes down from the top, so every business in between puts it into the next one.
            for (Firm? at = parent; at != null; at = ParentOf(at))
            {
                if (basis > Money.Zero) at.PutIn += basis;
                else at.Bought += basis;
                at.Current.PaidIn += basis;
                at.Current.AddedInvestments += basis;
            }
            firm.Asking = Money.Zero;
            message = firm.Name + " now belongs to " + parent.Name + ". What it pays out goes there.";
            return FirmOutcome.Done;
        }

        /// <summary>What handing a business up would cost its parent in tax, before losses are counted.</summary>
        public Money GainInside(Firm firm) => ValueOf(firm) - Basis(firm);

        /// <summary>Hands a business from the one that owns it to whoever holds that one. It counts as a sale at today's value and a payout.</summary>
        public FirmOutcome HandUp(Firm firm, GameDate today, out string message)
        {
            Firm parent = ParentOf(firm)!;
            if (parent.Bills > Money.Zero || parent.Emergency > Money.Zero)
            {
                message = parent.Name + " has bills or a loan from the Central Bank to pay first.";
                return FirmOutcome.NotAvailable;
            }
            Money value = ValueOf(firm);
            if (NetOf(parent, Fix.One) < value)
            {
                message = "Without " + firm.Name + ", " + parent.Name + " would owe more than it is worth. Pay some of its debts first.";
                return FirmOutcome.NotAvailable;
            }
            CountSale(firm, parent, value);
            Firm? above = ParentOf(parent);
            Hold(firm, parent.OwnerAccount, above, parent.Trust);
            firm.Bought = value;
            firm.PutIn = firm.TaxedProfit = Money.Zero;
            firm.OwnedSince = today;
            firm.Asking = Money.Zero;
            CountPayout(parent, value, FirmEventKind.HandedOver);
            if (above != null) above.Current.AddedInvestments += value;
            message = firm.Name + " no longer belongs to " + parent.Name + ".";
            return FirmOutcome.Done;
        }

        /// <summary>A gift to a trust, or back out of one. What it cost stays the same for tax.</summary>
        public void GiveTo(Firm firm, AccountId account, long trust)
        {
            Hold(firm, account, null, trust);
            firm.Asking = Money.Zero;
        }
    }
}
