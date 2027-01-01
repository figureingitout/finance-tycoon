using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Tax
{
    /// <summary>One person's income and tax payments in one calendar year.</summary>
    public sealed class TaxYear
    {
        public int Year;

        /// <summary>Pay before anything is taken off.</summary>
        public Money Wages;
        public Money RetirementPaidIn;
        public Money RetirementTakenOut;
        public Money BusinessIncome;
        public Money BusinessCosts;

        /// <summary>Profit of the person's own companies that is taxed as their income. It carries no payroll tax.</summary>
        public Money PassedProfit;
        public Money Interest;
        public Money Dividends;

        /// <summary>Gain or loss on things held for a year or less.</summary>
        public Money ShortGains;

        /// <summary>Gain or loss on things held for more than a year.</summary>
        public Money LongGains;
        public Money LossCarriedIn;

        /// <summary>Won less lost in casinos. Losses count against winnings of the same year and nothing else.</summary>
        public Money Winnings;

        /// <summary>Given this year to hospitals, schools and other good causes.</summary>
        public Money Gifts;

        /// <summary>Gifts of earlier years that were too large for the income then. The first is the oldest, and is lost after this year.</summary>
        public Money[] GiftsCarriedIn = new Money[YearsToCarry];
        public const int YearsToCarry = 5;

        /// <summary>Income and payroll tax already taken from pay.</summary>
        public Money Withheld;

        /// <summary>Quarterly payments asked for so far, whether or not they have been paid.</summary>
        public Money Billed;
        public Money SalesTax;

        /// <summary>Tax on this year's income that a bankruptcy cleared.</summary>
        public Money Cleared;

        /// <summary>The part of the profit and of the gains above that was earned in other countries, and what those took of it.</summary>
        public Money AbroadProfit, AbroadProfitTax, AbroadShortGains, AbroadLongGains, AbroadGainsTax;
        public Money AbroadTax => AbroadProfitTax + AbroadGainsTax;

        /// <summary>The income tax of the places where the person lived this year, weighted by days, compared with the country's average.</summary>
        public Fix LocalShare = Fix.One;

        public TaxYear Copy() => (TaxYear)MemberwiseClone();

        public void Sync(StateSync s)
        {
            Year = s.Value("year", Year);
            Wages = s.Value("wages", Wages);
            RetirementPaidIn = s.Value("retirement_paid_in", RetirementPaidIn);
            RetirementTakenOut = s.Value("retirement_taken_out", RetirementTakenOut);
            BusinessIncome = s.Value("business_income", BusinessIncome);
            BusinessCosts = s.Value("business_costs", BusinessCosts);
            PassedProfit = s.Value("passed_profit", PassedProfit);
            Interest = s.Value("interest", Interest);
            Dividends = s.Value("dividends", Dividends);
            ShortGains = s.Value("short_gains", ShortGains);
            LongGains = s.Value("long_gains", LongGains);
            LossCarriedIn = s.Value("loss_carried_in", LossCarriedIn);
            Winnings = s.Value("winnings", Winnings);
            Gifts = s.Value("gifts", Gifts);
            if (s.Loading) GiftsCarriedIn = new Money[YearsToCarry];
            for (int i = 0; i < YearsToCarry; i++) GiftsCarriedIn[i] = s.Value("gifts_carried_" + i, GiftsCarriedIn[i]);
            Withheld = s.Value("withheld", Withheld);
            Billed = s.Value("billed", Billed);
            SalesTax = s.Value("sales_tax", SalesTax);
            Cleared = s.Value("cleared", Cleared);
            LocalShare = s.Value("local_share", LocalShare);
            AbroadProfit = s.Value("abroad_profit", AbroadProfit);
            AbroadProfitTax = s.Value("abroad_profit_tax", AbroadProfitTax);
            AbroadShortGains = s.Value("abroad_short_gains", AbroadShortGains);
            AbroadLongGains = s.Value("abroad_long_gains", AbroadLongGains);
            AbroadGainsTax = s.Value("abroad_gains_tax", AbroadGainsTax);
        }
    }

    /// <summary>A worked-out tax return.</summary>
    public readonly struct TaxResult
    {
        /// <summary>Everything earned, before tax and before deductions other than business costs.</summary>
        public readonly Money Income;
        public readonly Money Taxable;
        public readonly Money Federal;
        public readonly Money Local;

        /// <summary>Social Security and Medicare.</summary>
        public readonly Money Payroll;
        public readonly Money LossCarriedOut;

        /// <summary>What gifts take off the income on which tax is paid, beyond what everybody may take off.</summary>
        public readonly Money GiftsUsed;

        /// <summary>Gifts that wait for the next years, the oldest first.</summary>
        public readonly Money[] GiftsCarriedOut;

        public TaxResult(Money income, Money taxable, Money federal, Money local, Money payroll, Money lossCarriedOut, Money giftsUsed, Money[] giftsCarriedOut)
        {
            Income = income;
            Taxable = taxable;
            Federal = federal;
            Local = local;
            Payroll = payroll;
            LossCarriedOut = lossCarriedOut;
            GiftsUsed = giftsUsed;
            GiftsCarriedOut = giftsCarriedOut;
        }

        public Money Total => Federal + Local + Payroll;
    }

    /// <summary>Works out tax from the rules. It changes nothing, so it can also answer "what if" questions.</summary>
    public static class TaxMath
    {
        // The self-employed pay both halves, on profit less the half an employer would have covered.
        private static readonly Fix SelfEmployedShare = Fix.Ratio(9_235, 10_000);
        private static readonly Fix Two = Fix.FromInt(2);
        private static readonly Fix Half = Fix.Ratio(1, 2);

        /// <param name="rules">Rules already scaled to the year's prices.</param>
        public static TaxResult Work(TaxRules rules, TaxYear year)
        {
            TaxResult all = WorkAtHome(rules, year);
            Money credit = CreditFor(rules, year, all);
            return credit == Money.Zero ? all : new TaxResult(all.Income, all.Taxable, all.Federal - credit, all.Local, all.Payroll, all.LossCarriedOut, all.GiftsUsed, all.GiftsCarriedOut);
        }

        /// <summary>
        /// Tax paid in other countries counts against the federal tax on that same income, and against no more than that.
        /// Nobody pays twice, and a country with high taxes does not lower the tax on what is earned at home.
        /// </summary>
        public static Money CreditFor(TaxRules rules, TaxYear year) => CreditFor(rules, year, WorkAtHome(rules, year));

        private static Money CreditFor(TaxRules rules, TaxYear year, TaxResult all)
        {
            if (year.AbroadTax <= Money.Zero) return Money.Zero;
            TaxYear without = year.Copy();
            without.PassedProfit -= year.AbroadProfit;
            without.ShortGains -= year.AbroadShortGains;
            without.LongGains -= year.AbroadLongGains;
            return Money.Max(Money.Zero, Money.Min(year.AbroadTax, all.Federal - WorkAtHome(rules, without).Federal));
        }

        private static TaxResult WorkAtHome(TaxRules rules, TaxYear year)
        {
            Money profit = year.BusinessIncome - year.BusinessCosts;
            Money selfEmployed = Money.Max(Money.Zero, profit) * SelfEmployedShare;
            Money socialSecurityLeft = Money.Max(Money.Zero, rules.SocialSecurityLimit - year.Wages);
            Money selfTax = Money.Min(selfEmployed, socialSecurityLeft) * (rules.SocialSecurity * Two) + selfEmployed * (rules.Medicare * Two);
            Money payroll = PayrollOnWages(rules, year.Wages) + selfTax + ExtraMedicare(rules, year.Wages + selfEmployed);

            NetGains(rules, year, out Money shortGains, out Money longGains, out Money lossUsed, out Money lossLeft);
            Money ordinary = year.Wages - year.RetirementPaidIn + year.RetirementTakenOut + profit - selfTax * Half + year.PassedProfit + year.Interest
                + shortGains - lossUsed + Money.Max(Money.Zero, year.Winnings);
            Money longIncome = longGains + year.Dividends;
            Money deduction = Deduct(rules, year, Money.Max(Money.Zero, ordinary + longIncome), out Money[] giftsLeft);
            ordinary -= deduction;
            Money taxableOrdinary = Money.Max(Money.Zero, ordinary);

            // Deductions left over after ordinary income reduce gains and dividends.
            Money taxableLong = Money.Max(Money.Zero, longIncome + Money.Min(Money.Zero, ordinary));

            Money federal = Bracketed(rules.Income, Money.Zero, taxableOrdinary) + Bracketed(rules.LongTermGains, taxableOrdinary, taxableLong);
            Money taxable = taxableOrdinary + taxableLong;
            Money income = year.Wages + profit + year.PassedProfit + year.RetirementTakenOut + year.Interest + year.Dividends + year.ShortGains + year.LongGains + Money.Max(Money.Zero, year.Winnings);
            return new TaxResult(income, taxable, federal, taxable * rules.LocalRate(year.LocalShare), payroll, lossLeft, deduction - rules.StandardDeduction, giftsLeft);
        }

        /// <summary>
        /// Everybody may take the same fixed amount off, and a little for gifts. Whoever gave more than that takes off the gifts
        /// instead, up to a part of the income. What is above that part waits for the next five years.
        /// </summary>
        private static Money Deduct(TaxRules rules, TaxYear year, Money income, out Money[] left)
        {
            Money most = income * rules.GiftLimit, used = Money.Zero;
            left = new Money[TaxYear.YearsToCarry];
            Money all = year.Gifts;
            foreach (Money carried in year.GiftsCarriedIn) all += carried;
            Money withNone = rules.StandardDeduction + Money.Min(year.Gifts, rules.GiftsForAll);
            if (all <= Money.Zero) return withNone;
            Money itemized = Money.Max(Money.Zero, Money.Min(all, most) - income * rules.GiftFloor);

            // The highest rate counts for less on gifts than on income.
            Fix top = rules.Income[rules.Income.Count - 1].Rate;
            if (itemized > Money.Zero && top > rules.GiftsAtMost)
            {
                Money high = Money.Max(Money.Zero, income - rules.Income[rules.Income.Count - 1].From);
                itemized -= Money.Min(itemized, high) * ((top - rules.GiftsAtMost) / top);
            }
            bool itemizes = itemized > withNone;

            // This year's gifts come first, then the oldest ones.
            used = Money.Min(year.Gifts, most);
            Money room = itemizes ? most - used : Money.Zero;
            for (int i = 0; i < TaxYear.YearsToCarry; i++)
            {
                Money take = Money.Min(room, year.GiftsCarriedIn[i]);
                room -= take;
                if (i > 0) left[i - 1] = year.GiftsCarriedIn[i] - take;
            }
            left[TaxYear.YearsToCarry - 1] = year.Gifts - used;
            return itemizes ? itemized : withNone;
        }

        /// <summary>Social Security and Medicare on pay, without the extra rate for high earners.</summary>
        public static Money PayrollOnWages(TaxRules rules, Money wages) =>
            Money.Min(wages, rules.SocialSecurityLimit) * rules.SocialSecurity + wages * rules.Medicare;

        public static Money ExtraMedicare(TaxRules rules, Money earned) =>
            Money.Max(Money.Zero, earned - rules.ExtraMedicareFrom) * rules.ExtraMedicare;

        /// <summary>Taxes <paramref name="amount"/> stacked on top of <paramref name="below"/>.</summary>
        private static Money Bracketed(List<TaxBracket> brackets, Money below, Money amount)
        {
            Money tax = Money.Zero, top = below + amount;
            for (int i = 0; i < brackets.Count; i++)
            {
                Money from = Money.Max(brackets[i].From, below);
                Money to = i + 1 < brackets.Count ? Money.Min(brackets[i + 1].From, top) : top;
                if (to > from) tax += (to - from) * brackets[i].Rate;
            }
            return tax;
        }

        /// <summary>Sets losses against gains, then up to the yearly limit against other income. The rest carries forward.</summary>
        private static void NetGains(TaxRules rules, TaxYear year, out Money shortGains, out Money longGains, out Money lossUsed, out Money lossLeft)
        {
            shortGains = year.ShortGains - year.LossCarriedIn;
            longGains = year.LongGains;
            if (shortGains < Money.Zero && longGains > Money.Zero)
            {
                Money covered = Money.Min(-shortGains, longGains);
                shortGains += covered;
                longGains -= covered;
            }
            else if (longGains < Money.Zero && shortGains > Money.Zero)
            {
                Money covered = Money.Min(-longGains, shortGains);
                shortGains -= covered;
                longGains += covered;
            }
            Money loss = -(Money.Min(Money.Zero, shortGains) + Money.Min(Money.Zero, longGains));
            lossUsed = Money.Min(loss, rules.LossLimit);
            lossLeft = loss - lossUsed;
            shortGains = Money.Max(Money.Zero, shortGains);
            longGains = Money.Max(Money.Zero, longGains);
        }
    }
}
