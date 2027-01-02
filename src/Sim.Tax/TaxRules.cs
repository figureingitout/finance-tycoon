using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Tax
{
    /// <summary>A rate that applies to income above <see cref="From"/>, up to the next bracket.</summary>
    public readonly struct TaxBracket
    {
        public readonly Money From;
        public readonly Fix Rate;

        public TaxBracket(Money from, Fix rate)
        {
            From = from;
            Rate = rate;
        }
    }

    public enum TaxRateKind
    {
        Income = 1,
        LongTermGains = 2,
        LocalIncome = 3,
        SocialSecurity = 4,
        Medicare = 5,
        ExtraMedicare = 6,
        Sales = 7,
        Corporate = 8,
        Property = 9,
        Estate = 10,
    }

    /// <summary>
    /// One era's tax rules, the same for everyone. Loaded from the era pack, then kept as part of the world
    /// because admins can change the rates. Dollar limits are in the prices of the era's first year.
    /// </summary>
    public sealed class TaxRules
    {
        /// <summary>No single rate can be set above this.</summary>
        public static readonly Fix HighestRate = Fix.Ratio(60, 100);

        /// <summary>All taxes on one extra dollar must stay below this, so earning more always leaves you with more.</summary>
        public static readonly Fix HighestCombinedRate = Fix.Ratio(90, 100);
        private static readonly Fix MostAboveAverage = Fix.Ratio(9, 100);

        public List<TaxBracket> Income { get; } = new List<TaxBracket>();
        public List<TaxBracket> LongTermGains { get; } = new List<TaxBracket>();
        public Money StandardDeduction;
        public Fix LocalIncome;

        /// <summary>The worker's half. Self-employed people pay both halves.</summary>
        public Fix SocialSecurity;
        public Money SocialSecurityLimit;
        public Fix Medicare;
        public Fix ExtraMedicare;
        public Money ExtraMedicareFrom;
        public Fix Sales;
        public Fix Corporate;
        public Fix Property;
        /// <summary>What is taken from a fortune above <see cref="EstateExemption"/> when its owner dies, or gives it away.</summary>
        public Fix Estate;
        public Money EstateExemption;

        /// <summary>What anyone can give to each child or grandchild in a year without using up the exemption.</summary>
        public Money GiftAllowance;
        public Money RetirementLimit;

        /// <summary>Gifts to good causes take at most this part of a year's income off it, and only what is above the second part counts.</summary>
        public Fix GiftLimit, GiftFloor;

        /// <summary>What a gift saves of tax on a dollar at most, also for somebody who pays a higher rate.</summary>
        public Fix GiftsAtMost;

        /// <summary>Gifts that everybody may take off on top of the fixed amount.</summary>
        public Money GiftsForAll;

        /// <summary>The most investment loss that can reduce other income in a year. The rest carries forward.</summary>
        public Money LossLimit;

        /// <summary>Below this, tax owed waits for the yearly return and no quarterly payments are needed.</summary>
        public Money QuarterlyFrom;
        public Fix LateFeePerMonth;

        /// <summary>Added to the base rate to get the yearly interest on late tax.</summary>
        public Fix LateInterestSpread;

        /// <summary>State income tax for someone who lives where it is this many times the country's average. Never more than nine points above that average.</summary>
        public Fix LocalRate(Fix share) => Fix.Min(LocalIncome * share, LocalIncome + MostAboveAverage);

        /// <summary>The largest share of one extra dollar that tax could take, for someone in an average state.</summary>
        public Fix CombinedTopRate()
        {
            Fix work = Highest(Income) + LocalIncome + (SocialSecurity + Medicare) * Fix.FromInt(2) + ExtraMedicare;

            // Wages can also push long-term gains into their next bracket.
            return work + Highest(LongTermGains);
        }

        public bool HasRate(TaxRateKind kind, int bracket)
        {
            if (kind == TaxRateKind.Income) return bracket >= 0 && bracket < Income.Count;
            if (kind == TaxRateKind.LongTermGains) return bracket >= 0 && bracket < LongTermGains.Count;
            return kind >= TaxRateKind.LocalIncome && kind <= TaxRateKind.Estate && bracket == 0;
        }

        public Fix GetRate(TaxRateKind kind, int bracket)
        {
            switch (kind)
            {
                case TaxRateKind.Income: return Income[bracket].Rate;
                case TaxRateKind.LongTermGains: return LongTermGains[bracket].Rate;
                case TaxRateKind.LocalIncome: return LocalIncome;
                case TaxRateKind.SocialSecurity: return SocialSecurity;
                case TaxRateKind.Medicare: return Medicare;
                case TaxRateKind.ExtraMedicare: return ExtraMedicare;
                case TaxRateKind.Sales: return Sales;
                case TaxRateKind.Corporate: return Corporate;
                case TaxRateKind.Estate: return Estate;
                default: return Property;
            }
        }

        /// <summary>The caller checks permission, that the rate exists, and the limits.</summary>
        public void SetRate(TaxRateKind kind, int bracket, Fix rate)
        {
            switch (kind)
            {
                case TaxRateKind.Income: Income[bracket] = new TaxBracket(Income[bracket].From, rate); break;
                case TaxRateKind.LongTermGains: LongTermGains[bracket] = new TaxBracket(LongTermGains[bracket].From, rate); break;
                case TaxRateKind.LocalIncome: LocalIncome = rate; break;
                case TaxRateKind.SocialSecurity: SocialSecurity = rate; break;
                case TaxRateKind.Medicare: Medicare = rate; break;
                case TaxRateKind.ExtraMedicare: ExtraMedicare = rate; break;
                case TaxRateKind.Sales: Sales = rate; break;
                case TaxRateKind.Corporate: Corporate = rate; break;
                case TaxRateKind.Property: Property = rate; break;
                case TaxRateKind.Estate: Estate = rate; break;
            }
        }

        public TaxRules Copy() => new TaxRules(this);

        /// <summary>
        /// The same rules with every dollar limit raised or lowered with prices, in steps of $25. Without this,
        /// decades of inflation would push ordinary pay into the top bracket.
        /// </summary>
        public TaxRules At(Fix priceLevel)
        {
            var scaled = new TaxRules(this);
            ScaleBrackets(scaled.Income, priceLevel);
            ScaleBrackets(scaled.LongTermGains, priceLevel);
            scaled.StandardDeduction = Scale(StandardDeduction, priceLevel);
            scaled.SocialSecurityLimit = Scale(SocialSecurityLimit, priceLevel);
            scaled.ExtraMedicareFrom = Scale(ExtraMedicareFrom, priceLevel);
            scaled.EstateExemption = Scale(EstateExemption, priceLevel);
            scaled.GiftAllowance = Scale(GiftAllowance, priceLevel);
            scaled.RetirementLimit = Scale(RetirementLimit, priceLevel);
            scaled.GiftsForAll = Scale(GiftsForAll, priceLevel);
            scaled.LossLimit = Scale(LossLimit, priceLevel);
            scaled.QuarterlyFrom = Scale(QuarterlyFrom, priceLevel);
            return scaled;
        }

        private static void ScaleBrackets(List<TaxBracket> brackets, Fix priceLevel)
        {
            for (int i = 0; i < brackets.Count; i++) brackets[i] = new TaxBracket(Scale(brackets[i].From, priceLevel), brackets[i].Rate);
        }

        private static Money Scale(Money limit, Fix priceLevel)
        {
            const long step = 2_500;
            return Money.FromCents(WideMath.MulDiv((limit * priceLevel).Cents, 1, step) * step);
        }

        public TaxRules() { }

        private TaxRules(TaxRules from)
        {
            Income.AddRange(from.Income);
            LongTermGains.AddRange(from.LongTermGains);
            StandardDeduction = from.StandardDeduction;
            LocalIncome = from.LocalIncome;
            SocialSecurity = from.SocialSecurity;
            SocialSecurityLimit = from.SocialSecurityLimit;
            Medicare = from.Medicare;
            ExtraMedicare = from.ExtraMedicare;
            ExtraMedicareFrom = from.ExtraMedicareFrom;
            Sales = from.Sales;
            Corporate = from.Corporate;
            Property = from.Property;
            Estate = from.Estate;
            EstateExemption = from.EstateExemption;
            GiftAllowance = from.GiftAllowance;
            RetirementLimit = from.RetirementLimit;
            GiftLimit = from.GiftLimit;
            GiftFloor = from.GiftFloor;
            GiftsAtMost = from.GiftsAtMost;
            GiftsForAll = from.GiftsForAll;
            LossLimit = from.LossLimit;
            QuarterlyFrom = from.QuarterlyFrom;
            LateFeePerMonth = from.LateFeePerMonth;
            LateInterestSpread = from.LateInterestSpread;
        }

        public void Sync(StateSync s)
        {
            s.List("income", Income, SyncBracket);
            s.List("long_term_gains", LongTermGains, SyncBracket);
            StandardDeduction = s.Value("standard_deduction", StandardDeduction);
            LocalIncome = s.Value("local_income", LocalIncome);
            SocialSecurity = s.Value("social_security", SocialSecurity);
            SocialSecurityLimit = s.Value("social_security_limit", SocialSecurityLimit);
            Medicare = s.Value("medicare", Medicare);
            ExtraMedicare = s.Value("extra_medicare", ExtraMedicare);
            ExtraMedicareFrom = s.Value("extra_medicare_from", ExtraMedicareFrom);
            Sales = s.Value("sales", Sales);
            Corporate = s.Value("corporate", Corporate);
            Property = s.Value("property", Property);
            Estate = s.Value("estate", Estate);
            EstateExemption = s.Value("estate_exemption", EstateExemption);
            GiftAllowance = s.Value("gift_allowance", GiftAllowance);
            RetirementLimit = s.Value("retirement_limit", RetirementLimit);
            GiftLimit = s.Value("gift_limit", GiftLimit);
            GiftFloor = s.Value("gift_floor", GiftFloor);
            GiftsAtMost = s.Value("gifts_at_most", GiftsAtMost);
            GiftsForAll = s.Value("gifts_for_all", GiftsForAll);
            LossLimit = s.Value("loss_limit", LossLimit);
            QuarterlyFrom = s.Value("quarterly_from", QuarterlyFrom);
            LateFeePerMonth = s.Value("late_fee_per_month", LateFeePerMonth);
            LateInterestSpread = s.Value("late_interest_spread", LateInterestSpread);
        }

        private static TaxBracket SyncBracket(StateSync s, TaxBracket b) => new TaxBracket(s.Value("from", b.From), s.Value("rate", b.Rate));

        private static Fix Highest(List<TaxBracket> brackets)
        {
            Fix highest = Fix.Zero;
            foreach (TaxBracket bracket in brackets) highest = Fix.Max(highest, bracket.Rate);
            return highest;
        }
    }
}
