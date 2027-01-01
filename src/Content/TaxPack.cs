using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Tax;

namespace Tycoon.Content
{
    /// <summary>Reads and checks an era's tax rules.</summary>
    internal static class TaxPack
    {
        public static TaxRules? Read(IPackFiles files, string name, List<PackProblem> problems)
        {
            int before = problems.Count;
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            const decimal most = 1_000_000_000_000m;
            decimal highest = TaxRules.HighestRate.ToDecimal();
            var tax = new TaxRules();
            ReadBrackets(file, "income", tax.Income);
            ReadBrackets(file, "long_term_gains", tax.LongTermGains);
            tax.StandardDeduction = file.Amount("standard_deduction", 0, most);
            tax.LocalIncome = file.Rate("local_income", 0m, highest);
            tax.SocialSecurity = file.Rate("social_security", 0m, highest);
            tax.SocialSecurityLimit = file.Amount("social_security_limit", 0, most);
            tax.Medicare = file.Rate("medicare", 0m, highest);
            tax.ExtraMedicare = file.Rate("extra_medicare", 0m, highest);
            tax.ExtraMedicareFrom = file.Amount("extra_medicare_from", 0, most);
            tax.Sales = file.Rate("sales", 0m, highest);
            tax.Corporate = file.Rate("corporate", 0m, highest);
            tax.Property = file.Rate("property", 0m, highest);
            tax.Estate = file.Rate("estate", 0m, highest);
            tax.EstateExemption = file.Amount("estate_exemption", 0, most);
            tax.GiftAllowance = file.Amount("yearly_gift_allowance", 0, most);
            tax.RetirementLimit = file.Amount("retirement_limit", 0, most);
            FieldReader? gifts = file.Section("gifts");
            if (gifts != null)
            {
                tax.GiftLimit = gifts.Rate("most_of_income", 0m, 1m);
                tax.GiftFloor = gifts.Rate("counts_above", 0m, 0.1m);
                tax.GiftsAtMost = gifts.Rate("saves_at_most", 0m, highest);
                tax.GiftsForAll = gifts.Amount("for_everybody", 0, most);
                gifts.RejectUnknownFields();
            }
            tax.LossLimit = file.Amount("investment_loss_limit", 0, most);
            tax.QuarterlyFrom = file.Amount("quarterly_payments_from", 0, most);
            tax.LateFeePerMonth = file.Rate("late_fee_per_month", 0m, 0.05m);
            tax.LateInterestSpread = file.Rate("late_interest_above_base_rate", 0m, 0.20m);
            file.RejectUnknownFields();
            if (problems.Count == before && tax.CombinedTopRate() > TaxRules.HighestCombinedRate)
                file.Problem("income", "and the other rates add up to " + tax.CombinedTopRate() + " of an extra dollar. Keep the total at or below "
                    + TaxRules.HighestCombinedRate + ", so that earning more always leaves people with more");
            return tax;
        }

        private static void ReadBrackets(FieldReader file, string field, List<TaxBracket> brackets)
        {
            foreach (FieldReader item in file.Items(field, 1, 20))
            {
                Money from = item.Amount("from", 0, 1_000_000_000_000m);
                if (brackets.Count == 0 && from != Money.Zero) item.Problem("from", "must be 0 for the first bracket");
                if (brackets.Count > 0 && from <= brackets[brackets.Count - 1].From) item.Problem("from", "must be above the bracket before it");
                brackets.Add(new TaxBracket(from, item.Rate("rate", 0m, TaxRules.HighestRate.ToDecimal())));
                item.RejectUnknownFields();
            }
        }
    }
}
