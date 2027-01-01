using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;

namespace Tycoon.Sim.Contracts
{
    public enum ForeignNewsKind
    {
        RateUp = 1,
        RateDown = 2,

        /// <summary>The currency lost a large part of its value overnight.</summary>
        Crash = 3,
    }

    public readonly struct ForeignNews
    {
        public readonly int Country;
        public readonly ForeignNewsKind Kind;

        /// <summary>The new rate, or the part of its value that a currency lost.</summary>
        public readonly Fix Size;

        public ForeignNews(int country, ForeignNewsKind kind, Fix size)
        {
            Country = country;
            Kind = kind;
            Size = size;
        }
    }

    /// <summary>One other country: a small economy with its own Central Bank and its own money.</summary>
    public sealed class Country
    {
        internal Country(int index, CountrySettings settings)
        {
            Index = index;
            Settings = settings;
            BaseRate = settings.BaseRate;
            Inflation = PublicInflation = settings.Inflation;
            Expected = settings.Inflation;
            TradeBalance = PublicTradeBalance = settings.TradeBalance;
        }

        public int Index { get; }
        public CountrySettings Settings { get; }
        public Fix BaseRate { get; internal set; }

        /// <summary>The newest published yearly price rise.</summary>
        public Fix PublicInflation { get; internal set; }
        public Fix PublicTradeBalance { get; internal set; }
        public GameDate LastRateChange { get; internal set; }

        // Today's true figures, which nobody can see yet.
        internal Fix Inflation, Expected, Gap, TradeBalance, PublicGap;

        /// <summary>The price level since the start of the era, as a natural logarithm.</summary>
        internal Fix Prices;

        /// <summary>The price level against the start of the era.</summary>
        public Fix PriceLevel => FixMath.Exp(Prices);

        /// <summary>How much more or less than usual the country makes, as last published.</summary>
        public Fix PublishedGap => PublicGap;

        /// <summary>The currency's price in dollars since the start of the era, as a natural logarithm.</summary>
        internal Fix Log;
        internal Fix FromCrash;

        internal void Sync(StateSync s)
        {
            BaseRate = s.Value("base_rate", BaseRate);
            PublicInflation = s.Value("public_inflation", PublicInflation);
            PublicTradeBalance = s.Value("public_trade", PublicTradeBalance);
            LastRateChange = s.Value("last_rate_change", LastRateChange);
            Inflation = s.Value("inflation", Inflation);
            Expected = s.Value("expected", Expected);
            Gap = s.Value("gap", Gap);
            TradeBalance = s.Value("trade", TradeBalance);
            PublicGap = s.Value("public_gap", PublicGap);
            Prices = s.Value("prices", Prices);
            Log = s.Value("log", Log);
            FromCrash = s.Value("from_crash", FromCrash);
        }
    }

    /// <summary>
    /// The other countries. Their economies move once a month, their Central Banks meet every second month, and their
    /// currencies move all day with news, interest rates, trade and the mood of the world.
    /// </summary>
    public sealed class ForeignEngine
    {
        public const int DecisionHour = 10;
        private const int DaysInYear = 365;

        // The economies, per month.
        private static readonly Fix GapStays = Fix.Ratio(94, 100);
        private static readonly Fix FollowsHome = Fix.Ratio(30, 100);
        private static readonly Fix RateDrag = Fix.Ratio(5, 100);
        private static readonly Fix DemandShock = Fix.Ratio(35, 10_000);
        private static readonly Fix PriceShock = Fix.Ratio(20, 10_000);
        private static readonly Fix ToExpected = Fix.Ratio(10, 100);
        private static readonly Fix GapToPrices = Fix.Ratio(3, 100);
        private static readonly Fix ExpectedToInflation = Fix.Ratio(4, 100);
        private static readonly Fix ExpectedToTarget = Fix.Ratio(4, 100);
        private static readonly Fix PolicySpeed = Fix.Ratio(35, 100);
        private static readonly Fix QuarterPoint = Fix.BasisPoints(25);
        private static readonly Fix LargestMove = Fix.Ratio(1, 100);
        private static readonly Fix HighestRate = Fix.Ratio(75, 100);
        private static readonly Fix LargestGap = Fix.Ratio(15, 100);
        private static readonly Fix LowestInflation = Fix.Ratio(-3, 100);
        private static readonly Fix HighestInflation = Fix.Ratio(60, 100);
        private static readonly Fix TradeSpeed = Fix.Ratio(15, 100);
        private static readonly Fix TradeNoise = Fix.Ratio(2, 1000);
        private static readonly Fix TradePerPrice = Fix.Ratio(12, 100);

        // The currencies.

        /// <summary>The part of the interest gap that holders keep on average, for the danger they carry. The rest is lost to a falling price.</summary>
        private static readonly Fix KeptOfGap = Fix.Ratio(30, 100);

        /// <summary>How much of a gap in prices between two countries closes in a year.</summary>
        private static readonly Fix PricePull = Fix.Ratio(10, 100);
        private static readonly Fix RootWorkdays = Fix.FromRaw(16_124_515_497);
        private static readonly Fix PerRateSurprise = Fix.FromInt(4);
        private static readonly Fix PerPriceSurprise = Fix.One;
        private static readonly Fix PerTradeSurprise = Fix.One;
        private static readonly Fix RecessionFear = Fix.Ratio(8, 100);
        private static readonly Fix MostLog = Fix.FromInt(4);
        private static readonly Fix Half = Fix.Ratio(1, 2);
        private static readonly Fix Quarter = Fix.Ratio(1, 4);
        private static readonly Fix TenthOfPercent = Fix.Ratio(1, 1000);
        private static readonly Fix SmallestCrash = Fix.Ratio(15, 100);
        private const int CrashRange = 26;
        private static readonly Fix UsualTarget = Fix.Ratio(2, 100);

        /// <summary>The average crash as a natural logarithm, which careful buyers count on.</summary>
        private static readonly Fix AverageCrash = Fix.Ratio(33, 100);

        private readonly List<Country> _countries = new List<Country>();
        private readonly List<CountrySettings> _settings;
        private readonly MacroEngine _home;
        private readonly Rng _rng;
        private Fix _homeGap;
        private Fix _homePrices;

        public ForeignEngine(ContractsSettings settings, MacroEngine home, Rng rng)
        {
            _settings = settings.Countries;
            _home = home;
            _rng = rng;
            _homeGap = home.OutputGap;
            _homePrices = FixMath.Ln(home.PriceLevel);
            foreach (CountrySettings country in settings.Countries) _countries.Add(new Country(_countries.Count, country));
        }

        public IReadOnlyList<Country> Countries => _countries;

        /// <summary>How often a Central Bank meets: every second month, each on a day of its own.</summary>
        public static GameDate NextDecision(int country, GameDate after)
        {
            for (int month = after.Year * 12 + after.Month - 1; ; month++)
            {
                if (month % 2 != country % 2) continue;
                GameDate day = GameDate.Of(month / 12, month % 12 + 1, 5 + country * 3 % 20).NextWorkday();
                if (day > after) return day;
            }
        }

        /// <summary>How dear the country is compared with the player's own, against the start of the era. 0.1 means 10% dearer.</summary>
        public Fix Dearness(Country country) => FixMath.Exp(Gap(country)) - Fix.One;

        private Fix Gap(Country country) => Fix.Clamp(country.Log + country.Prices - _homePrices, -Fix.FromInt(3), Fix.FromInt(3));

        /// <summary>The currency's price against the start of the era.</summary>
        public Fix Level(int country) => _countries[country].Settings.FollowsDollar ? Fix.One : FixMath.Exp(_countries[country].Log + (Pulls?.Currency(country) ?? Fix.Zero));

        /// <summary>What events are expected to do.</summary>
        public PublicPulls? Pulls { get; set; }

        /// <summary>What a holder earns a year on the full amount: the interest there less the interest at home. Below zero for a cost.</summary>
        public Fix Carry(int country) => _countries[country].BaseRate - _home.BaseRate;

        // ---- Every day -------------------------------------------------------------------------------------

        /// <param name="goodsMoved">How far news moved what buyers expect a good to cost.</param>
        public void StepDay(GameDate today, Func<int, Fix> goodsMoved, List<ForeignNews> news)
        {
            if (today.Day == 1) StepMonth();
            Fix mood = today.IsWeekend ? Fix.Zero : _rng.NextNormal();
            foreach (Country country in _countries)
            {
                CountrySettings settings = country.Settings;
                Fix chance = settings.CrashChance * (_home.InRecession ? Fix.FromInt(2) : Fix.One) / Fix.FromInt(DaysInYear);
                Fix yearly = -Carry(country.Index) * (Fix.One - KeptOfGap) - Gap(country) * PricePull;
                Fix move = yearly / Fix.FromInt(DaysInYear) + chance * AverageCrash;
                foreach (GoodLink link in settings.Goods) move += link.Share * goodsMoved(link.Good);
                if (!today.IsWeekend) move += Noise(settings, mood, MarketHours.MorningMotion);
                Shift(country, move);
                if (_rng.Chance(chance)) Crash(country, today, news);
                Publish(country, today);
            }
        }

        /// <summary>Some minutes of a stretch of trading.</summary>
        public void Step(Fix motion)
        {
            Fix mood = _rng.NextNormal();
            foreach (Country country in _countries) Shift(country, Noise(country.Settings, mood, motion));
        }

        private Fix Noise(CountrySettings settings, Fix mood, Fix part)
        {
            Fix own = FixMath.Sqrt(Fix.One - settings.Worry * settings.Worry);
            return (_rng.NextNormal() * own - mood * settings.Worry) * settings.Swing * part / RootWorkdays;
        }

        private static void Shift(Country country, Fix move)
        {
            if (!country.Settings.FollowsDollar) country.Log = Fix.Clamp(country.Log + move, -MostLog, MostLog);
        }

        /// <summary>The other Central Banks decide, and what happens at home moves every currency.</summary>
        public void Hear(GameDate today, int hour, IReadOnlyList<MacroNews> home, List<ForeignNews> news)
        {
            foreach (MacroNews item in home)
            {
                Fix push = item.Kind == MacroNewsKind.RateDecision ? -item.Surprise * PerRateSurprise : item.Kind == MacroNewsKind.Inflation ? -item.Surprise * PerPriceSurprise : Fix.Zero;
                foreach (Country country in _countries)
                {
                    if (item.Kind == MacroNewsKind.RecessionBegan) push = -RecessionFear * country.Settings.Worry;
                    Shift(country, push);
                }
            }
            if (hour != DecisionHour || today.IsWeekend) return;
            foreach (Country country in _countries)
            {
                if (NextDecision(country.Index, today.AddDays(-1)) == today) Decide(country, today, news);
            }
        }

        private void Decide(Country country, GameDate today, List<ForeignNews> news)
        {
            if (country.Settings.FollowsDollar)
            {
                country.BaseRate = _home.BaseRate;
                return;
            }
            Fix expected = Move(country, country.PublicInflation, country.PublicGap), move = Move(country, country.Inflation, country.Gap);
            Shift(country, (move - expected) * PerRateSurprise);
            if (move == Fix.Zero) return;
            country.BaseRate += move;
            country.LastRateChange = today;
            news.Add(new ForeignNews(country.Index, move > Fix.Zero ? ForeignNewsKind.RateUp : ForeignNewsKind.RateDown, country.BaseRate));
        }

        /// <summary>The same rule as at home: part of the way in quarter points.</summary>
        private static Fix Move(Country country, Fix inflation, Fix gap)
        {
            CountrySettings s = country.Settings;
            Fix wanted = s.NeutralRealRate + inflation + (inflation - s.InflationTarget) * Half + gap * Half;
            Fix step = Fix.Clamp(((wanted - country.BaseRate) * PolicySpeed).RoundTo(QuarterPoint), -LargestMove, LargestMove);
            return Fix.Clamp(country.BaseRate + step, Fix.Zero, HighestRate) - country.BaseRate;
        }

        private void Crash(Country country, GameDate today, List<ForeignNews> news)
        {
            Fix lost = SmallestCrash + Fix.Ratio(_rng.NextBelow(CrashRange), 100);
            Shift(country, FixMath.Ln(Fix.One - lost));
            country.FromCrash += lost * Quarter;
            country.BaseRate = Fix.Min(HighestRate, (country.BaseRate + lost * Quarter).RoundTo(QuarterPoint));
            country.LastRateChange = today;
            news.Add(new ForeignNews(country.Index, ForeignNewsKind.Crash, lost));
        }

        /// <summary>Prices on the 14th, trade on the 21st after each quarter.</summary>
        private void Publish(Country country, GameDate today)
        {
            if (today == GameDate.Of(today.Year, today.Month, 14).NextWorkday())
            {
                Fix now = country.Inflation.RoundTo(TenthOfPercent);
                Shift(country, Fix.Clamp((now - country.PublicInflation) * PerPriceSurprise * Quarter, -Fix.Ratio(2, 100), Fix.Ratio(2, 100)));
                country.PublicInflation = now;
                country.PublicGap = country.Gap;
            }
            if (today.Month % 3 == 1 && today == GameDate.Of(today.Year, today.Month, 21).NextWorkday())
            {
                Fix now = country.TradeBalance.RoundTo(TenthOfPercent);
                Shift(country, Fix.Clamp((now - country.PublicTradeBalance) * PerTradeSurprise * Half, -Fix.Ratio(2, 100), Fix.Ratio(2, 100)));
                country.PublicTradeBalance = now;
            }
        }

        private void StepMonth()
        {
            Fix homeMoved = _home.OutputGap - _homeGap;
            _homeGap = _home.OutputGap;
            _homePrices = FixMath.Ln(_home.PriceLevel);
            foreach (Country country in _countries)
            {
                CountrySettings s = country.Settings;
                Fix tight = country.BaseRate - country.Expected - s.NeutralRealRate;
                country.Gap = Fix.Clamp(country.Gap * GapStays + homeMoved * FollowsHome - tight * RateDrag + _rng.NextNormal() * DemandShock * s.Unrest, -LargestGap, LargestGap);

                // A crash makes everything from abroad dearer, a little each month.
                Fix push = country.FromCrash * Quarter;
                country.FromCrash -= push;
                country.Inflation = Fix.Clamp(country.Inflation + (country.Expected - country.Inflation) * ToExpected + country.Gap * GapToPrices + push + _rng.NextNormal() * PriceShock * s.Unrest,
                    LowestInflation, HighestInflation);

                // Without a price of its own for its money, a country's prices follow those in dollars.
                Fix target = s.FollowsDollar ? Fix.Clamp(_home.PublicInflation - Gap(country) * PricePull, LowestInflation, HighestInflation) : s.InflationTarget;
                country.Expected += (country.Inflation - country.Expected) * ExpectedToInflation + (target - country.Expected) * ExpectedToTarget;
                country.Prices += country.Inflation / Fix.FromInt(12);
                country.TradeBalance += (s.TradeBalance - Gap(country) * TradePerPrice - country.TradeBalance) * TradeSpeed + _rng.NextNormal() * TradeNoise * s.Unrest;
            }
        }

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            _homeGap = s.Value("home_gap", _homeGap);
            _homePrices = s.Value("home_prices", _homePrices);
            int count = _countries.Count, at = 0;
            s.List("countries", _countries, (x, country) =>
            {
                if (x.Loading)
                {
                    if (at >= count) throw new ArgumentException("This save has more countries than this version of the game.");
                    country = new Country(at, _settings[at]);
                    at++;
                }
                country.Sync(x);
                return country;
            });

            // Countries that joined the game after it was saved. Their money starts at the price that makes things cost the same as at home.
            for (; at < count; at++)
            {
                if (!s.Loading) break;
                var country = new Country(at, _settings[at]);
                country.Prices = _homePrices;
                if (!country.Settings.FollowsDollar)
                {
                    country.Prices = _homePrices * (country.Settings.InflationTarget / UsualTarget);
                    Shift(country, _homePrices - country.Prices);
                }
                _countries.Add(country);
            }
        }
    }
}
