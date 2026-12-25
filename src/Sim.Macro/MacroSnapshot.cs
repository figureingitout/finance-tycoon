using Tycoon.Sim.Core;

namespace Tycoon.Sim.Macro
{
    /// <summary>The economy at one moment. Rates are yearly fractions, so 4% is 0.04.</summary>
    public readonly struct MacroSnapshot
    {
        public readonly GameDate Date;
        public readonly Fix BaseRate;
        public readonly Fix Yield2Year;
        public readonly Fix Yield10Year;
        public readonly Fix CreditSpread;
        public readonly Fix Inflation;
        public readonly Fix ExpectedInflation;
        public readonly Fix Unemployment;
        public readonly Fix WageGrowth;

        /// <summary>How far output is above (+) or below (-) what the economy can sustain.</summary>
        public readonly Fix OutputGap;

        /// <summary>Real growth over the last 12 months, or since the start if the run is younger.</summary>
        public readonly Fix RealGrowth;
        public readonly Money AnnualGdp;

        /// <summary>Prices compared with the start of the run, which is 1.</summary>
        public readonly Fix PriceLevel;

        /// <summary>From 0 to 200, where 100 is normal.</summary>
        public readonly Fix Confidence;
        public readonly bool InRecession;

        public MacroSnapshot(GameDate date, Fix baseRate, Fix yield2Year, Fix yield10Year, Fix creditSpread, Fix inflation,
            Fix expectedInflation, Fix unemployment, Fix wageGrowth, Fix outputGap, Fix realGrowth, Money annualGdp,
            Fix priceLevel, Fix confidence, bool inRecession)
        {
            Date = date;
            BaseRate = baseRate;
            Yield2Year = yield2Year;
            Yield10Year = yield10Year;
            CreditSpread = creditSpread;
            Inflation = inflation;
            ExpectedInflation = expectedInflation;
            Unemployment = unemployment;
            WageGrowth = wageGrowth;
            OutputGap = outputGap;
            RealGrowth = realGrowth;
            AnnualGdp = annualGdp;
            PriceLevel = priceLevel;
            Confidence = confidence;
            InRecession = inRecession;
        }

        public static MacroSnapshot Sync(StateSync s, MacroSnapshot m) => new MacroSnapshot(
            s.Value("date", m.Date), s.Value("base_rate", m.BaseRate), s.Value("yield_2y", m.Yield2Year), s.Value("yield_10y", m.Yield10Year),
            s.Value("credit_spread", m.CreditSpread), s.Value("inflation", m.Inflation), s.Value("expected_inflation", m.ExpectedInflation),
            s.Value("unemployment", m.Unemployment), s.Value("wage_growth", m.WageGrowth), s.Value("output_gap", m.OutputGap),
            s.Value("real_growth", m.RealGrowth), s.Value("annual_gdp", m.AnnualGdp), s.Value("price_level", m.PriceLevel),
            s.Value("confidence", m.Confidence), s.Value("in_recession", m.InRecession));
    }

    public enum MacroNewsKind
    {
        Inflation = 1,
        Jobs = 2,
        Gdp = 3,
        RateDecision = 4,
        RecessionBegan = 5,
        RecessionEnded = 6,
    }

    /// <summary>A scheduled release or economic turning point. Markets react to actual minus forecast.</summary>
    public readonly struct MacroNews
    {
        public readonly MacroNewsKind Kind;
        public readonly Fix Actual;
        public readonly Fix Forecast;
        public readonly Fix Previous;

        public MacroNews(MacroNewsKind kind, Fix actual, Fix forecast, Fix previous)
        {
            Kind = kind;
            Actual = actual;
            Forecast = forecast;
            Previous = previous;
        }

        public Fix Surprise => Actual - Forecast;
    }

    /// <summary>A figure the public has seen, and the day it came out.</summary>
    public readonly struct PublishedFigure
    {
        public readonly MacroNewsKind Kind;
        public readonly GameDate Date;
        public readonly Fix Value;

        public PublishedFigure(MacroNewsKind kind, GameDate date, Fix value)
        {
            Kind = kind;
            Date = date;
            Value = value;
        }

        public static PublishedFigure Sync(StateSync s, PublishedFigure f) =>
            new PublishedFigure((MacroNewsKind)s.Value("kind", (int)f.Kind), s.Value("date", f.Date), s.Value("value", f.Value));
    }

    public enum MacroShockKind
    {
        /// <summary>Spending rises (+) or falls (-). Size is the total push to output.</summary>
        Demand = 1,

        /// <summary>Costs rise (+) or fall (-). Size is the push to yearly inflation.</summary>
        Supply = 2,
    }
}
