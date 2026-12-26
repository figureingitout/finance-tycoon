using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Credit
{
    public enum CreditBand
    {
        Poor = 1,
        Fair = 2,
        Good = 3,
        VeryGood = 4,
        Exceptional = 5,
    }

    public enum CreditFactor
    {
        Payments = 1,
        AmountsOwed = 2,
        Length = 3,
        NewCredit = 4,
        Mix = 5,
    }

    /// <summary>
    /// Turns a credit file into a score from 300 to 850, with the same five weights for everyone. It changes nothing.
    /// Time played is not part of it, only what is on file.
    /// </summary>
    public sealed class CreditScore
    {
        public const int Lowest = 300;
        public const int Highest = 850;

        private static readonly Fix[] Weights = { Fix.Ratio(35, 100), Fix.Ratio(30, 100), Fix.Ratio(15, 100), Fix.Ratio(10, 100), Fix.Ratio(10, 100) };
        private static readonly Fix Half = Fix.Ratio(1, 2);

        /// <summary>Payment history before there is any: neither good nor bad.</summary>
        private static readonly Fix Unproven = Fix.Ratio(72, 100);
        private const int MonthsToProve = 36;
        private static readonly Fix OwesNothing = Fix.Ratio(55, 100);

        /// <summary>Using up to this share of all card limits does no harm.</summary>
        public static readonly Fix FreeUse = Fix.Ratio(20, 100);
        private static readonly Fix OverdueCost = Fix.Ratio(20, 100);
        private const int DaysInYear = 365;
        private const int OldestCounts = 10 * DaysInYear;
        private const int AverageCounts = 6 * DaysInYear;
        private const int EventDays = 30;
        private static readonly Fix EventCost = Fix.Ratio(35, 100);

        private readonly Fix[] _factors;

        private CreditScore(Fix[] factors, int correction)
        {
            _factors = factors;
            Fix total = Fix.Zero;
            for (int i = 0; i < factors.Length; i++) total += factors[i] * Weights[i];
            Value = Math.Max(Lowest, Math.Min(Highest, Lowest + (int)WideMath.MulDiv(total.Raw, Highest - Lowest, Fix.Scale) + correction));
        }

        public int Value { get; }
        public CreditBand Band => BandOf(Value);

        /// <summary>From 0 to 1.</summary>
        public Fix Of(CreditFactor factor) => _factors[(int)factor - 1];
        public static Fix WeightOf(CreditFactor factor) => Weights[(int)factor - 1];

        public static CreditBand BandOf(int score) => score >= 800 ? CreditBand.Exceptional : score >= 740 ? CreditBand.VeryGood
            : score >= 670 ? CreditBand.Good : score >= 580 ? CreditBand.Fair : CreditBand.Poor;

        /// <param name="overdue">True if a bill or payment is unpaid right now.</param>
        public static CreditScore Of(CreditFile file, GameDate today, bool overdue) =>
            new CreditScore(new[] { Payments(file, today), Owed(file, overdue), Length(file, today), NewCredit(file, today), Mix(file) }, file.Correction);

        private static Fix Payments(CreditFile file, GameDate today)
        {
            Fix proven = Fix.Min(Fix.One, Fix.Ratio(file.MonthsOnTime, MonthsToProve));
            Fix result = Unproven + (Fix.One - Unproven) * proven;
            foreach (CreditMark mark in file.Marks) result -= WeightOf(mark, today);
            return Fix.Max(Fix.Zero, result);
        }

        /// <summary>What a mark still takes off payment history. It fades in a straight line.</summary>
        public static Fix WeightOf(CreditMark mark, GameDate today)
        {
            Fix weight;
            int years = YearsToFade(mark.Kind);
            switch (mark.Kind)
            {
                case MarkKind.Late30: weight = Fix.Ratio(15, 100); break;
                case MarkKind.Late60: weight = Fix.Ratio(30, 100); break;
                case MarkKind.Default: weight = Fix.Ratio(50, 100); break;
                case MarkKind.Shortfall: weight = Fix.Ratio(40, 100); break;
                default: weight = Fix.Ratio(85, 100); break;
            }
            return Fix.Max(Fix.Zero, weight * (Fix.One - Fix.Ratio(today.DayNumber - mark.Date.DayNumber, years * DaysInYear)));
        }

        public static int YearsToFade(MarkKind kind) => kind == MarkKind.Late30 ? 3 : kind == MarkKind.Late60 ? 4 : kind == MarkKind.Bankruptcy ? 7 : 5;

        /// <summary>The share of all card limits used on the last statements, or below zero without cards.</summary>
        public static Fix CardUseOf(CreditFile file)
        {
            Money used = Money.Zero, limits = Money.Zero;
            foreach (CreditAccount account in file.Accounts)
            {
                if (account.IsClosed || !account.IsCard) continue;
                used += account.Statement;
                limits += account.Limit;
            }
            return limits <= Money.Zero ? -Fix.One : Fix.Ratio(used.Cents, limits.Cents);
        }

        private static Fix Owed(CreditFile file, bool overdue)
        {
            Money left = Money.Zero, borrowed = Money.Zero;
            foreach (CreditAccount account in file.Accounts)
            {
                if (account.IsClosed || account.IsCard) continue;
                left += account.Balance;
                borrowed += account.Borrowed;
            }
            Fix use = CardUseOf(file);
            Fix cards = Fix.One - Fix.Clamp((use - FreeUse) / (Fix.One - FreeUse), Fix.Zero, Fix.One);
            Fix loans = borrowed <= Money.Zero ? Fix.Zero : Fix.One - Fix.Clamp(Fix.Ratio(left.Cents, borrowed.Cents), Fix.Zero, Fix.One) * Fix.Ratio(60, 100);
            Fix result;
            if (use >= Fix.Zero && borrowed > Money.Zero) result = cards * Fix.Ratio(70, 100) + loans * Fix.Ratio(30, 100);
            else if (use >= Fix.Zero) result = cards * Fix.Ratio(92, 100);
            else if (borrowed > Money.Zero) result = Fix.Ratio(35, 100) + loans * Half;
            else result = OwesNothing;
            return Fix.Max(Fix.Zero, overdue ? result - OverdueCost : result);
        }

        /// <summary>A closed account counts only for the days it was open, so opening and closing accounts gains nothing.</summary>
        private static Fix Length(CreditFile file, GameDate today)
        {
            if (file.Accounts.Count == 0) return Fix.Zero;
            long oldest = 0, total = 0;
            foreach (CreditAccount account in file.Accounts)
            {
                long days = (account.IsClosed ? account.Closed : today).DayNumber - account.Opened.DayNumber;
                if (days > oldest) oldest = days;
                total += days;
            }
            long average = total / file.Accounts.Count;
            return Fix.Min(Fix.One, Fix.Ratio(oldest, OldestCounts)) * Half + Fix.Min(Fix.One, Fix.Ratio(average, AverageCounts)) * Half;
        }

        /// <summary>Several applications close together count as one, so comparing lenders is not punished.</summary>
        private static Fix NewCredit(CreditFile file, GameDate today)
        {
            Fix result = Fix.One;
            var started = new List<long>();
            foreach (CreditInquiry inquiry in file.Inquiries)
            {
                long day = inquiry.Date.DayNumber;
                if (started.Count > 0 && day - started[started.Count - 1] <= EventDays) continue;
                started.Add(day);
                result -= EventCost * Fix.Max(Fix.Zero, Fix.One - Fix.Ratio(today.DayNumber - day, DaysInYear));
            }
            return Fix.Max(Fix.Zero, result);
        }

        private static Fix Mix(CreditFile file)
        {
            bool card = false, loan = false;
            foreach (CreditAccount account in file.Accounts)
            {
                // A card or loan has to be kept for half a year before it says anything.
                if (account.OnTime < 6) continue;
                if (account.IsCard) card = true;
                else loan = true;
            }
            return (card ? Half : Fix.Zero) + (loan ? Half : Fix.Zero);
        }
    }
}
