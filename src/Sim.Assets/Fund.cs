using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Assets
{
    /// <summary>
    /// A fund on the exchange. Its value comes only from what it holds. Its price comes from trades, which stay close
    /// because market makers can swap units for the holdings at the end of each day.
    /// </summary>
    public sealed class Fund
    {
        /// <summary>Values are kept in hundred-millionths of a dollar, so that small daily fees are not lost to rounding.</summary>
        internal const long Fine = 10_000;

        /// <summary>Stands for cash among the holdings.</summary>
        public const int Cash = -1;

        public FundSettings Settings = null!;

        /// <summary>Its place on the exchange.</summary>
        public int Listing;
        internal long Core;
        internal long CoreAtClose;
        internal long Income;

        /// <summary>What the holdings were worth at the last close, in the fund's own scale.</summary>
        internal long BaseAtClose;
        internal Fix DividendsToday;
        internal Fix FairYield;

        /// <summary>Units when the fund opened. Money that comes in later is on top of this.</summary>
        public long UnitsAtStart { get; internal set; }
        internal GameDate LastClose;

        /// <summary>Companies held, by their place on the exchange, and how much of each. In a fund that a person made it can also be another fund, or <see cref="Cash"/>.</summary>
        public readonly List<long> Members = new List<long>();
        public readonly List<long> Amounts = new List<long>();

        /// <summary>When interest or dividends collected so far are paid out.</summary>
        public GameDate NextPayout { get; internal set; }

        /// <summary>What one unit's holdings are worth, in ten-thousandths of a dollar.</summary>
        public long Value => System.Math.Max(1, (Core + Income) / Fine);

        /// <summary>Collected for each unit and not paid out yet, in ten-thousandths of a dollar.</summary>
        public long Collected => Income / Fine;

        /// <summary>For a fund that a person made, everything that is special about it.</summary>
        public MadeFund? Made { get; internal set; }

        /// <summary>False once everyone was paid out and it is gone from the exchange.</summary>
        public bool IsListed => Made == null || !Made.IsOver;
        internal Track? Track;
        public bool PaysOut => Settings.Multiple == 1 && Settings.Kind != FundKind.Gold;
        public IReadOnlyList<long> Companies => Members;

        internal void Sync(StateSync s)
        {
            Listing = s.Value("listing", Listing);
            Core = s.Value("core", Core);
            CoreAtClose = s.Value("core_at_close", CoreAtClose);
            Income = s.Value("income", Income);
            BaseAtClose = s.Value("base_at_close", BaseAtClose);
            DividendsToday = s.Value("dividends_today", DividendsToday);
            FairYield = s.Value("fair_yield", FairYield);
            UnitsAtStart = s.Value("units_at_start", UnitsAtStart);
            LastClose = s.Value("last_close", LastClose);
            NextPayout = s.Value("next_payout", NextPayout);
            s.Packed("members", Members);
            s.Packed("amounts", Amounts);
        }
    }

    /// <summary>One bond. Each unit is a promise of interest twice a year and $100 at the end.</summary>
    public sealed class Bond
    {
        /// <summary>$100, in ten-thousandths of a dollar.</summary>
        public const long Face = 1_000_000;

        public BondSettings Settings = null!;
        public int Listing;

        /// <summary>The company's place on the exchange, or -1 for the government.</summary>
        public int Issuer = -1;

        /// <summary>Yearly interest as a share of $100. It never changes while the bond lives.</summary>
        public Fix Coupon { get; internal set; }
        public GameDate Issued { get; internal set; }
        public GameDate Matures { get; internal set; }
        public GameDate NextPayment { get; internal set; }
        public int PaymentsLeft { get; internal set; }

        /// <summary>What it is worth to a buyer, with the interest built up since the last payment.</summary>
        public long Value { get; internal set; } = Face;
        public bool IsGovernment => Issuer < 0;

        /// <summary>One payment for one unit, in ten-thousandths of a dollar.</summary>
        public long Payment => Coupon.Raw / 2 / (Fix.Scale / Face);

        internal void Sync(StateSync s)
        {
            Listing = s.Value("listing", Listing);
            Coupon = s.Value("coupon", Coupon);
            Issued = s.Value("issued", Issued);
            Matures = s.Value("matures", Matures);
            NextPayment = s.Value("next_payment", NextPayment);
            PaymentsLeft = s.Value("payments_left", PaymentsLeft);
            Value = s.Value("value", Value);
        }
    }

    /// <summary>What a bond is worth at a given yearly yield.</summary>
    public static class BondMath
    {
        private static readonly Fix Half = Fix.Ratio(1, 2);
        public static readonly Fix LowestYield = Fix.Ratio(5, 10_000);

        /// <param name="toNext">How much of the half year before the next payment is left, from 0 to 1.</param>
        public static long Price(Fix coupon, int paymentsLeft, Fix toNext, Fix yield)
        {
            Fix half = Fix.Max(yield, LowestYield) * Half;
            Fix step = Fix.One / (Fix.One + half), later = Fix.One, all = Fix.Zero;
            for (int i = 0; i < paymentsLeft; i++)
            {
                all += later;
                if (i < paymentsLeft - 1) later *= step;
            }
            Fix worth = (coupon * Half * all + later) / (Fix.One + half * toNext);
            return System.Math.Max(1, worth.Raw / (Fix.Scale / Bond.Face));
        }

        /// <summary>The yearly return of someone who buys at this price and keeps the bond to the end.</summary>
        public static Fix YieldAt(long price, Fix coupon, int paymentsLeft, Fix toNext)
        {
            Fix low = Fix.Zero, high = Fix.FromInt(2);
            for (int i = 0; i < 24; i++)
            {
                Fix middle = (low + high) * Half;
                if (Price(coupon, paymentsLeft, toNext, middle) > price) low = middle;
                else high = middle;
            }
            return high;
        }
    }
}
