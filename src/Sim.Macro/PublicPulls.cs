using System;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Macro
{
    /// <summary>
    /// What everybody already expects of the events that go on, beyond what the published figures say. Bonds, gold,
    /// currencies and futures hold it in their prices, so that a headline is no free money. The world keeps it current.
    /// </summary>
    public sealed class PublicPulls
    {
        /// <summary>Added to what the government pays for 2, 10 and 30 years, and to the extra that weaker borrowers pay, where 1 is normal.</summary>
        public Fix TwoYears, TenYears, ThirtyYears, Spread;

        /// <summary>Powers of e, for gold and for each currency by its place in the era's list.</summary>
        public Fix Gold;
        public Fix[] Currencies = Array.Empty<Fix>();

        /// <summary>How far the base rate, what the government pays for ten years, and the price of a good will move by some day, beyond what the figures say. Goods are powers of e.</summary>
        public Func<long, Fix>? BaseRate, LongRate;
        public Func<int, long, Fix>? Good;

        public Fix Currency(int country) => country < Currencies.Length ? Currencies[country] : Fix.Zero;

        /// <summary>The push on what the government pays for some number of years. Loans for a day follow the base rate alone.</summary>
        public Fix OnYield(Fix years)
        {
            Fix two = Fix.FromInt(2), ten = Fix.FromInt(10), thirty = Fix.FromInt(30);
            if (years <= two) return TwoYears * (years / two);
            if (years <= ten) return TwoYears + (TenYears - TwoYears) * ((years - two) / Fix.FromInt(8));
            return TenYears + (ThirtyYears - TenYears) * (Fix.Min(years, thirty) - ten) / Fix.FromInt(20);
        }
    }
}
