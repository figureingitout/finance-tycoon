using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;

namespace Tycoon.Content
{
    /// <summary>Reads and checks what lenders offer: terms for each score band, cards and loans.</summary>
    internal static class CreditPack
    {
        private static readonly string[] BandNames = { "poor", "fair", "good", "very_good", "exceptional" };

        public static CreditSettings? Read(IPackFiles files, string name, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var credit = new CreditSettings();
            FieldReader? rules = file.Section("rules");
            if (rules != null)
            {
                credit.MostOfMonth = rules.Rate("most_of_month", 0.05m, 0.80m);
                credit.WealthAsIncome = rules.Rate("wealth_as_income", 0m, 0.10m);
                credit.CashFee = rules.Rate("cash_fee", 0m, 0.10m);
                credit.MinimumPayment = rules.Rate("minimum_payment", 0.005m, 0.25m);
                credit.LowestPayment = rules.Amount("lowest_payment", 1, 1_000);
                credit.Protected = rules.Amount("protected", 1, 1_000_000);
                credit.YearsBetween = rules.WholeNumber("years_between", 0, 10);
                credit.YearsSecuredOnly = rules.WholeNumber("years_secured_only", 0, 10);
                rules.RejectUnknownFields();
            }

            List<FieldReader> bands = file.Items("bands", BandNames.Length, BandNames.Length);
            for (int i = 0; i < bands.Count; i++)
            {
                FieldReader item = bands[i];
                if (i < BandNames.Length && item.Text("band") != BandNames[i]) item.Problem("band", "must be \"" + BandNames[i] + "\", because bands go from worst to best");
                var terms = new BandTerms
                {
                    LoanSpread = item.Rate("loan_spread", 0m, 0.50m), MostOfIncome = item.Rate("most_of_income", 0m, 2m), BrokerSpread = item.Rate("broker_spread", 0m, 0.20m),
                };
                if (credit.Bands.Count > 0)
                {
                    BandTerms worse = credit.Bands[credit.Bands.Count - 1];
                    if (terms.LoanSpread > worse.LoanSpread || terms.BrokerSpread > worse.BrokerSpread || terms.MostOfIncome < worse.MostOfIncome)
                        item.Problem("band", "has worse terms than the band below it");
                }
                item.RejectUnknownFields();
                credit.Bands.Add(terms);
            }

            var ids = new HashSet<string>();
            bool open = false;
            foreach (FieldReader item in file.Items("cards", 1, 20))
            {
                var card = new CardProduct
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), About = item.Text("about"), Secured = item.Has("secured") && item.Flag("secured"),
                    Spread = item.Rate("spread", 0m, 0.50m), LowestLimit = item.Amount("lowest_limit", 10, 1_000_000), HighestLimit = item.Amount("highest_limit", 10, 100_000_000),
                };
                if (!card.Secured)
                {
                    card.LowestScore = item.WholeNumber("lowest_score", 300, 850);
                    card.LimitOfIncome = item.Rate("limit_of_income", 0.01m, 2m);
                }
                if (card.HighestLimit < card.LowestLimit) item.Problem("highest_limit", "is below lowest_limit");
                open |= card.Secured;
                item.RejectUnknownFields();
                credit.Cards.Add(card);
            }
            if (!open) file.Problem("cards", "needs at least one with \"secured\": true, so everyone can rebuild their score");

            foreach (FieldReader item in file.Items("loans", 1, 20))
            {
                var loan = new LoanProduct
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), About = item.Text("about"), Starter = item.Has("starter_spread"),
                    Lowest = item.Amount("lowest", 10, 1_000_000), Highest = item.Amount("highest", 10, 1_000_000_000),
                };
                if (loan.Starter) loan.StarterSpread = item.Rate("starter_spread", 0m, 0.50m);
                if (loan.Highest < loan.Lowest) item.Problem("highest", "is below lowest");
                foreach (int months in item.WholeNumbers("months", 1, 10, 1, 480)) loan.Months.Add(months);
                item.RejectUnknownFields();
                credit.Loans.Add(loan);
            }
            file.RejectUnknownFields();
            return credit;
        }
    }
}
