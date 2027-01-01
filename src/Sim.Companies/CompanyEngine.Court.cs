using System;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Companies
{
    /// <summary>What a company that cannot pay is worth in each way out, and what each way does to its books.</summary>
    public sealed partial class CompanyEngine
    {
        /// <summary>For three years after a bankruptcy a company does not borrow to grow.</summary>
        private const int CautiousDays = 3 * DaysInYear;
        private const int QuartersToRepay = 12;

        // What a quick sale brings.
        private static readonly Fix QuickStock = Fix.Ratio(35, 100), QuickProperty = Fix.Ratio(30, 100);

        /// <summary>What the last four published quarters earned before interest, tax and wear.</summary>
        public static Money EarnsBeforeWear(Company c)
        {
            Money total = Money.Zero;
            for (int i = Math.Max(0, c.Statements.Count - 4); i < c.Statements.Count; i++) total += c.Statements[i].UsualProfit + c.Statements[i].Depreciation;
            return total;
        }

        /// <summary>The most debt that a business can live with: three years of earnings, or as much as profit covers twice.</summary>
        public Money CanCarry(Company c)
        {
            Money earns = Money.Max(Money.Zero, EarnsBeforeWear(c)), profit = Money.Zero;
            for (int i = Math.Max(0, c.Statements.Count - 4); i < c.Statements.Count; i++) profit += c.Statements[i].UsualProfit;
            Fix rate = _macro.Yield10Year + RatingMath.SpreadOf(CreditRating.B) * SpreadLevel;
            return Money.Max(earns * Fix.Ratio(1, 2), Money.Min(earns * Fix.FromInt(3), Money.Max(Money.Zero, profit) * (Fix.Ratio(1, 2) / rate)));
        }

        /// <summary>What its cash, stock and buildings would bring if they had to be sold in weeks.</summary>
        public Money QuickSale(Company c) =>
            Money.Max(Money.Zero, _ledger.Get(c.Account).Balance) + Money.Max(Money.Zero, c.WorkingCapital) * QuickStock + c.Property * QuickProperty;

        /// <summary>A year of what it pays its people and its suppliers.</summary>
        public Money YearlyWages(Company c) => Sum(c, q => q.Wages);
        public Money YearlyMaterials(Company c) => Sum(c, q => q.Materials);

        private static Money Sum(Company c, Func<Statement, Money> part)
        {
            Money total = Money.Zero;
            for (int i = Math.Max(0, c.Statements.Count - 4); i < c.Statements.Count; i++) total += part(c.Statements[i]);
            return total;
        }

        /// <summary>What the market would pay for the whole company if it owed this much instead.</summary>
        public Money WorthOwing(Company c, Money debt, Money emergency, Fix emergencyRate, GameDate today)
        {
            (Money oldDebt, Fix oldRate, Money oldEmergency, Fix oldEmergencyRate, CreditRating oldRating, GameDate until) = (c.Debt, c.DebtRate, c.Emergency, c.EmergencyRate, c.Rating, c.CourtUntil);
            (c.Debt, c.Emergency, c.EmergencyRate, c.Rating, c.CourtUntil) = (debt + Unpublished(c, today), emergency, emergencyRate, CreditRating.B, default);
            c.DebtRate = RateFor(c);
            long value = ValueNow(c, today);
            (c.Debt, c.DebtRate, c.Emergency, c.EmergencyRate, c.Rating, c.CourtUntil) = (oldDebt, oldRate, oldEmergency, oldEmergencyRate, oldRating, until);
            return Money.FromCents(WideMath.MulDiv(value, c.Shares, 100));
        }

        /// <summary>From now until the given day a court or the Central Bank settles its debts. Everybody knows what a share will be worth then.</summary>
        public void GoToCourt(Company c, GameDate until, long perShare, bool rescue, GameDate today)
        {
            c.CourtUntil = until;
            c.CourtValue = c.Value = Math.Max(1, perShare);
            c.LastCase = today;
            if (rescue) c.LastRescue = today;
            c.Dividend = 0;
            c.BuybackBudget = Money.Zero;
            c.Heat = c.HeatSpeed = Fix.Zero;
        }

        /// <summary>
        /// The debt is what was agreed, and there are so many new shares that each is worth what was announced. Returns how
        /// many new ones. The caller hands them out.
        /// </summary>
        public long LeaveCourt(Company c, Money debt, Money emergency, Fix emergencyRate, Fix jobsLost, GameDate today)
        {
            Money before = c.AllDebt;
            c.Debt = debt;
            c.Rating = CreditRating.B;
            c.DebtRate = RateFor(c);
            Lend(c, emergency, emergencyRate, QuartersToRepay);
            c.CourtUntil = default;
            if (c.Waiting != null)
            {
                c.Waiting.Debt = Money.Max(Money.Zero, c.Waiting.Debt - (before - c.AllDebt));
                c.Waiting.Equity = c.Waiting.Assets - c.Waiting.Debt;
            }
            if (jobsLost > Fix.Zero) _hired -= WideMath.MulDiv(StaffOf(c), jobsLost.Raw, Fix.Scale);
            long alone = ValueNow(c, today), old = c.Shares;
            long all = Math.Max(old, WideMath.MulDiv(old, alone, Math.Max(1, c.CourtValue)));
            c.Shares = all;
            c.Value = ValueNow(c, today);
            return all - old;
        }

        /// <summary>Writes down a loan from the Central Bank in place of the one there was.</summary>
        public void Lend(Company c, Money amount, Fix rate, int quarters)
        {
            c.Emergency = amount;
            c.EmergencyRate = rate;
            c.EmergencyPart = Money.FromCents(amount.Cents / Math.Max(1, quarters) + 1);
            if (amount <= Money.Zero) return;
            c.Dividend = 0;
            c.BuybackBudget = Money.Zero;
        }

        /// <summary>The Central Bank's loan pays off a part of the ordinary debt.</summary>
        public void Refinance(Company c, Money amount, Fix rate)
        {
            amount = Money.Min(amount, c.Debt);
            c.Debt -= amount;
            Lend(c, c.Emergency + amount, rate, QuartersToRepay);
        }

        /// <summary>What goes back to the Central Bank this quarter: the agreed part, and half of the cash that is not needed.</summary>
        private static Money PartDue(Company c, Money cash, Money needed)
        {
            if (c.Emergency <= Money.Zero) return Money.Zero;
            return Money.Min(c.Emergency, c.EmergencyPart + Money.Max(Money.Zero, cash - needed) * Half);
        }

        /// <summary>A company pays its loan from the Central Bank at once, with money from ordinary lenders.</summary>
        public void RepayNow(Company c)
        {
            c.Debt += c.Emergency;
            c.Emergency = Money.Zero;
        }

        /// <summary>A company goes by another name from now on.</summary>
        public void Rename(Company c, string name, string ticker)
        {
            CompanySettings copy = c.Settings.Copy();
            copy.Name = name;
            copy.Ticker = ticker;
            c.Settings = copy;
            c.OwnSettings = true;
        }
    }
}
