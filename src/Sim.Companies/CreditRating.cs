using System;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Companies
{
    /// <summary>From safest to not paying. Separate from the scores people have.</summary>
    public enum CreditRating
    {
        AAA = 1,
        AA = 2,
        A = 3,
        BBB = 4,
        BB = 5,
        B = 6,
        CCC = 7,
        CC = 8,
        C = 9,
        D = 10,
    }

    /// <summary>
    /// Rates a company from its last four published quarters: debt against yearly profit before wear, how many times
    /// profit covers interest, profit margin, and cash against debt.
    /// </summary>
    public static class RatingMath
    {
        /// <summary>Points needed for each rating from AAA to C, out of 100.</summary>
        private static readonly int[] Needed = { 90, 80, 68, 54, 42, 30, 20, 12, 5 };
        private const int Slack = 3;

        private static readonly Fix[] DebtSteps = { Fix.Zero, Fix.One, Fix.FromInt(2), Fix.FromInt(3), Fix.FromInt(4), Fix.FromInt(6), Fix.FromInt(8), Fix.FromInt(12) };
        private static readonly int[] DebtPoints = { 100, 88, 74, 60, 48, 30, 15, 0 };
        private static readonly Fix[] CoverSteps = { Fix.Zero, Fix.One, Fix.FromInt(2), Fix.FromInt(3), Fix.FromInt(5), Fix.FromInt(8), Fix.FromInt(15), Fix.FromInt(30) };
        private static readonly int[] CoverPoints = { 0, 14, 32, 45, 60, 73, 87, 100 };
        private static readonly Fix[] MarginSteps = { Fix.Zero, Fix.Ratio(3, 100), Fix.Ratio(8, 100), Fix.Ratio(15, 100), Fix.Ratio(30, 100) };
        private static readonly int[] MarginPoints = { 0, 40, 62, 80, 100 };
        private static readonly Fix[] CashSteps = { Fix.Zero, Fix.Ratio(1, 10), Fix.Ratio(3, 10), Fix.Ratio(7, 10), Fix.One };
        private static readonly int[] CashPoints = { 10, 40, 65, 85, 100 };

        private static readonly Fix[] LoanSteps = { Fix.Ratio(20, 100), Fix.Ratio(50, 100), Fix.Ratio(70, 100), Fix.Ratio(90, 100) };
        private static readonly int[] LoanPoints = { 90, 75, 62, 0 };

        /// <summary>From 0 to 100.</summary>
        /// <param name="secured">What landlords and power companies own. Their buildings and networks earn a steady income for
        /// decades and could be sold, so lenders look at how much of them is borrowed, and not at a few years' profit.</param>
        public static int Points(Money operatingProfit, Money wear, Money revenue, Money debt, Money cash, Fix debtRate, Money secured = default)
        {
            if (debt <= Money.Zero) return 100;
            Money beforeWear = operatingProfit + wear, net = Money.Max(Money.Zero, debt - cash);
            int fromDebt = beforeWear <= Money.Zero ? 0 : Between(DebtSteps, DebtPoints, Ratio(net, beforeWear));
            int fromCover = Between(CoverSteps, CoverPoints, Ratio(operatingProfit, debt * debtRate));
            if (secured > Money.Zero && operatingProfit > Money.Zero)
            {
                int fromLoan = Between(LoanSteps, LoanPoints, Ratio(net, secured));
                fromDebt = Math.Max(fromDebt, fromLoan);
                fromCover = Math.Max(fromCover, (fromCover + fromLoan) / 2);
            }
            int fromMargin = Between(MarginSteps, MarginPoints, Ratio(operatingProfit, revenue));
            int fromCash = Between(CashSteps, CashPoints, Ratio(cash, debt));
            int points = (fromDebt * 35 + fromCover * 35 + fromMargin * 20 + fromCash * 10) / 100;

            // A young company that loses money is still good for its debts while it could pay them all after another such year.
            return cash + beforeWear >= debt ? Math.Max(points, Needed[(int)CreditRating.B - 1] + Slack) : points;
        }

        public static CreditRating For(int points)
        {
            for (int i = 0; i < Needed.Length; i++)
            {
                if (points >= Needed[i]) return (CreditRating)(i + 1);
            }
            return CreditRating.D;
        }

        /// <summary>Raters move one step at a time and only when the figures are clearly past the line.</summary>
        public static CreditRating Next(CreditRating now, int points)
        {
            if (For(points - Slack) < now) return now - 1;
            if (For(points + Slack) > now) return now + 1;
            return now;
        }

        /// <summary>What lenders want above a safe government bond in normal times.</summary>
        public static Fix SpreadOf(CreditRating rating)
        {
            int[] points = { 45, 60, 90, 150, 280, 450, 800, 1_200, 1_600, 2_500 };
            return Fix.BasisPoints(points[(int)rating - 1]);
        }

        private static Fix Ratio(Money part, Money whole)
        {
            const int Most = 1_000;
            if (whole <= Money.Zero) return part > Money.Zero ? Fix.FromInt(Most) : Fix.Zero;
            // Billions in cash against a last few cents of debt is more than a ratio can hold, so the limit comes before the division.
            long top = part.Cents / 100, bottom = Math.Max(1, whole.Cents / 100);
            if (top / bottom >= Most) return Fix.FromInt(Most);
            if (top / bottom <= -Most) return -Fix.FromInt(Most);
            return Fix.Ratio(top, bottom);
        }

        private static int Between(Fix[] steps, int[] points, Fix value)
        {
            if (value <= steps[0]) return points[0];
            for (int i = 1; i < steps.Length; i++)
            {
                if (value >= steps[i]) continue;
                Fix part = (value - steps[i - 1]) / (steps[i] - steps[i - 1]);
                return points[i - 1] + (int)((points[i] - points[i - 1]) * part.Raw / Fix.Scale);
            }
            return points[points.Length - 1];
        }
    }
}
