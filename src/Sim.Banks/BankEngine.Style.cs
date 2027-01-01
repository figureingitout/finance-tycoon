using System;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.Banks
{
    /// <summary>What a way of running a bank leads to, as far as anyone can tell today.</summary>
    public struct BankOutlook
    {
        /// <summary>A year's profit after tax once the books have followed the plan, in a normal year and in a deep crisis.</summary>
        public Money Normal, Crisis;

        /// <summary>The part of all its money that is lent out then, and what is kept in cash and bonds.</summary>
        public Money Loans, Liquid;
    }

    /// <summary>One choice instead of many: careful, balanced or aggressive.</summary>
    public sealed partial class BankEngine
    {
        public static readonly BankStyle[] Styles = { BankStyle.Careful, BankStyle.Balanced, BankStyle.Aggressive };

        /// <summary>How much risk each style takes, in the same measure as the families of the other banks.</summary>
        private static Fix AppetiteOf(BankStyle style) => style == BankStyle.Careful ? Fix.Ratio(10, 100) : style == BankStyle.Aggressive ? Fix.Ratio(85, 100) : Half;

        /// <summary>The spending on controls that keeps them a little above what the yearly exam asks for.</summary>
        private static Fix ControlsToPass(Bank bank, BankPlan plan) =>
            (Fix.FromInt(LowControls + 4 - 25) - (bank.Skill - Half) * Fix.FromInt(25) - (plan.Staff - Fix.One) * Fix.FromInt(20)) / Fix.FromInt(42);

        public BankOutcome SetStyle(Bank bank, BankStyle style, out string message)
        {
            if (Array.IndexOf(Styles, style) < 0) return No("Choose careful, balanced or aggressive.", out message, BankOutcome.OutOfRange);
            if (bank.Stage == BankStage.Managed) return No("The Central Bank runs this bank now.", out message);
            bool asks = bank.Style != BankStyle.Own && bank.Control == PlanControl.Asks;
            bank.Plan = PlanFor(bank, style);
            bank.Style = style;
            bank.Appetite = AppetiteOf(style);
            bank.Control = asks ? PlanControl.Asks : PlanControl.Manager;
            bank.HasIdea = false;
            return No("Done. " + bank.Name + " is now run in " + (style == BankStyle.Careful ? "a careful" : style == BankStyle.Balanced ? "a balanced" : "an aggressive") + " way. The books follow month by month.", out message, BankOutcome.Done);
        }

        /// <summary>From now on the plan is the owner's own work.</summary>
        private static void LeaveStyle(Bank bank)
        {
            if (bank.Style == BankStyle.Own) return;
            bank.Style = BankStyle.Own;
            bank.Appetite = Half;
        }

        /// <summary>The plan that a style would bring today.</summary>
        public BankPlan PlanFor(Bank bank, BankStyle style) => Improve(bank, AppetiteOf(style), style);

        /// <summary>
        /// What a plan brings once the books have followed it and everybody near the branches knows the bank. Its own money stays
        /// as it is today, so this is about the way it is run and not about growing.
        /// </summary>
        public BankOutlook OutlookOf(Bank bank, BankPlan plan, BankStyle style)
        {
            Fix large = LargeLoss * (Half + (style == BankStyle.Own ? bank.Appetite : AppetiteOf(style))) * Fix.Ratio(54, 100);
            Money deposits = DepositsWanted(bank, plan, Fix.One, Fix.One), own = CountedCapital(bank), all = Money.Max(Money.Zero, deposits + own - bank.Property - bank.OwnerLoans), lend = all * plan.Lend;
            var lent = new Money[_settings.Loans.Count];
            Money weighted = bank.Property + bank.OwnerLoans * _settings.OwnerWeight, carries = own * (Fix.One / (NeededBy(bank) + Room)), risk = Money.Zero;
            foreach (LoanTerms terms in _settings.Loans)
            {
                lent[(int)terms.Kind] = Money.Min(lend * Fix.Ratio(plan.ShareOf(terms.Kind), 100), LoansWanted(bank, plan, terms.Kind, Fix.One));
                risk += lent[(int)terms.Kind] * terms.Weight;
            }
            Fix part = risk > Money.Zero ? Fix.Clamp(Ratio(carries - weighted, risk), Fix.Zero, Fix.One) : Fix.One, hard = _macro.NaturalUnemployment + StressJobs;
            Money loans = Money.Zero, earns = deposits * (FeeIncome * plan.Fees), normal = Money.Zero, crisis = Money.Zero;
            foreach (LoanTerms terms in _settings.Loans)
            {
                Money amount = lent[(int)terms.Kind] * part;
                Fix loss = NewLoss(plan, terms.Kind) * CareOf(bank);
                if (terms.Kind == LoanKind.Business) loss += large;
                loans += amount;
                earns += amount * (NewRate(plan, terms.Kind) - terms.Care + terms.Fee * plan.Fees * Fix.Ratio(12, terms.Months));
                normal += amount * loss;
                crisis += amount * Fix.Min(Fix.One, loss * CycleAt(terms.Kind, hard));
            }
            Money cash = deposits * Fix.Max(plan.Cash, Rules.Reserves), bonds = Money.Max(Money.Zero, all - loans - cash);
            earns += bonds * BondYield(Fix.FromInt(plan.BondYears)) + bank.OwnerLoans * _macro.BaseRate;
            earns -= deposits * (Fix.Max(Fix.Zero, MarketDepositRate + plan.DepositExtra) + _settings.Premium * (Fix.One - UninsuredPart(bank, plan))) + YearlyCosts(bank, plan);
            Money Left(Money before) => before > Money.Zero ? before * (Fix.One - _world.ProfitTax()) : before;
            return new BankOutlook { Normal = Left(earns - normal), Crisis = Left(earns - crisis), Loans = loans, Liquid = cash + bonds };
        }
    }
}
