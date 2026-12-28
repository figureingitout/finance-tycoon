using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Macro
{
    /// <summary>
    /// One small economy that everything else reacts to. It moves on the first day of each month:
    /// high real rates cool spending, spending drives jobs and prices, and the AI Central Bank reacts.
    /// </summary>
    public sealed class MacroEngine
    {
        // How strongly each part reacts, per month. Tuned with the mass-simulation runner.
        private static readonly Fix GapPersistence = Fix.Ratio(95, 100);
        private static readonly Fix RateDrag = Fix.Ratio(5, 100);
        private static readonly Fix DemandFade = Fix.Ratio(80, 100);
        private static readonly Fix SupplyFade = Fix.Ratio(50, 100);
        private static readonly Fix InflationToExpected = Fix.Ratio(8, 100);
        private static readonly Fix GapToInflation = Fix.Ratio(2, 100);
        private static readonly Fix ExpectedToInflation = Fix.Ratio(4, 100);
        private static readonly Fix ExpectedToTarget = Fix.Ratio(3, 100);
        private static readonly Fix JobsSpeed = Fix.Ratio(15, 100);
        private static readonly Fix JobsPerGap = Fix.Ratio(50, 100);
        private static readonly Fix HiringFade = Fix.Ratio(8, 100);
        private static readonly Fix MostHired = Fix.Ratio(3, 100);
        private static readonly Fix WageSpeed = Fix.Ratio(12, 100);
        private static readonly Fix WagePerJobs = Fix.Ratio(40, 100);
        private static readonly Fix SpreadSpeed = Fix.Ratio(20, 100);
        private static readonly Fix SpreadPerSlump = Fix.Ratio(60, 100);
        private static readonly Fix TenthOfPercent = Fix.Ratio(1, 1000);
        private static readonly Fix Half = Fix.Ratio(1, 2);
        private static readonly Fix QuarterPoint = Fix.BasisPoints(25);
        private static readonly Fix LargestMove = Fix.BasisPoints(75);
        private static readonly Fix RecessionStartGap = Fix.Ratio(-2, 100);
        private static readonly Fix RecoveryGrowth = Fix.Ratio(1005, 1000);

        // Bonds the Central Bank holds beyond the usual, as a part of yearly output. Ten points more work about like a base rate 0.6 points lower.
        private static readonly Fix EasePerBonds = Fix.Ratio(6, 100);
        private static readonly Fix LongRatePerBonds = Fix.Ratio(4, 100);
        private static readonly Fix LowestLongRate = Fix.Ratio(4, 1000);

        // Hard limits, so extreme policy can hurt the economy but never break the math.
        private static readonly Fix LowestGap = Fix.Ratio(-20, 100);
        private static readonly Fix HighestGap = Fix.Ratio(12, 100);
        private static readonly Fix LowestInflation = Fix.Ratio(-10, 100);
        private static readonly Fix HighestInflation = Fix.Ratio(50, 100);
        private static readonly Fix LowestUnemployment = Fix.Ratio(1, 100);
        private static readonly Fix HighestUnemployment = Fix.Ratio(35, 100);
        private static readonly Fix LargestShock = Fix.Ratio(20, 100);
        private static readonly Fix LargestLevel = Fix.FromInt(10_000);
        private static readonly Fix SmallestLevel = Fix.Ratio(1, 10_000);
        private static readonly Fix LargestGdpGrowth = Fix.FromInt(500);

        private readonly MacroSettings _settings;
        private readonly Rng _rng;
        private readonly List<MacroSnapshot> _history = new List<MacroSnapshot>();
        private readonly List<Fix> _realLevels = new List<Fix>();
        private readonly List<PublishedFigure> _published = new List<PublishedFigure>();

        private Fix _demand;
        private Fix _supply;
        private Fix _potentialLevel = Fix.One;
        private Fix _inflationForecast;
        private Fix _unemploymentForecast;
        private Fix _growthForecast;
        private Fix _publicExpectation;
        private bool _recessionAnnounced;

        /// <summary>People that businesses hired beyond the usual, as a share of everyone who can work. Fades as others adjust.</summary>
        private Fix _hired;
        private Fix _extraBonds, _bondGoal;

        public MacroEngine(MacroSettings settings, Rng rng, GameDate start)
        {
            _settings = settings;
            _rng = rng;
            BaseRate = settings.BaseRate;
            Inflation = settings.Inflation;
            ExpectedInflation = settings.ExpectedInflation;
            Unemployment = settings.Unemployment;
            WageGrowth = settings.WageGrowth;
            OutputGap = settings.OutputGap;
            CreditSpread = settings.NormalCreditSpread;
            _inflationForecast = Inflation;
            _unemploymentForecast = Unemployment;
            _growthForecast = RealGrowth = settings.PotentialGrowth;
            _publicExpectation = ExpectedInflation;
            _published.Add(new PublishedFigure(MacroNewsKind.Inflation, start, Inflation));
            _published.Add(new PublishedFigure(MacroNewsKind.Jobs, start, Unemployment));
            _published.Add(new PublishedFigure(MacroNewsKind.Gdp, start, RealGrowth));
            _published.Add(new PublishedFigure(MacroNewsKind.RateDecision, start, BaseRate));
            _realLevels.Add(RealLevel);
            _history.Add(Snapshot(start));
        }

        public Fix BaseRate { get; private set; }
        public Fix Inflation { get; private set; }
        public Fix ExpectedInflation { get; private set; }
        public Fix Unemployment { get; private set; }
        public Fix WageGrowth { get; private set; }
        public Fix OutputGap { get; private set; }
        public Fix CreditSpread { get; private set; }
        public Fix PriceLevel { get; private set; } = Fix.One;
        public bool InRecession { get; private set; }

        /// <summary>True while the AI Central Bank sets the base rate.</summary>
        public bool AutomaticPolicy { get; private set; } = true;

        /// <summary>The true economy at the start and each month since. For testing and admin tools, not for players.</summary>
        public IReadOnlyList<MacroSnapshot> History => _history;

        /// <summary>Every figure released so far, oldest first.</summary>
        public IReadOnlyList<PublishedFigure> Published => _published;

        public Fix MinBaseRate => _settings.MinBaseRate;
        public Fix MaxBaseRate => _settings.MaxBaseRate;

        private Fix RealLevel => _potentialLevel * (Fix.One + OutputGap);

        /// <summary>
        /// Average of today's rate and where bond buyers think rates are heading. Both yields use only published
        /// figures, so they move when news comes out and never give away hidden numbers.
        /// </summary>
        public Fix Yield2Year => (BaseRate + PublicPolicyTarget()) * Half + _settings.TermPremium * Fix.Ratio(1, 4);

        /// <summary>Mostly long-run expectations, plus extra pay for lending longer.</summary>
        public Fix Yield10Year => Fix.Max(LowestLongRate, LongRate);

        private Fix LongRate => BaseRate * Fix.Ratio(3, 10) + (_settings.NeutralRealRate + _publicExpectation) * Fix.Ratio(7, 10)
            + _settings.TermPremium - Fix.Max(_extraBonds, _bondGoal) * LongRatePerBonds;

        /// <summary>The yearly price rise that people have come to expect, from published figures only.</summary>
        public Fix PublicInflation => _publicExpectation;

        /// <summary>How far the published jobs figure says the economy is above or below normal.</summary>
        public Fix PublicGap => (_settings.NaturalUnemployment - LastPublished(MacroNewsKind.Jobs)) * Fix.FromInt(2);

        /// <summary>The jobless rate the economy goes back to when nothing pushes it.</summary>
        public Fix NaturalUnemployment => _settings.NaturalUnemployment;

        public Fix PotentialGrowth => _settings.PotentialGrowth;
        public Fix NormalCreditSpread => _settings.NormalCreditSpread;

        /// <summary>The size of the economy in today's money, where 1 is the size at the start of the era.</summary>
        public Fix Size => Fix.Min(RealLevel * PriceLevel, LargestGdpGrowth);

        public Fix Confidence =>
            Fix.Clamp(Fix.FromInt(100) + OutputGap * Fix.FromInt(900) - (Inflation - _settings.InflationTarget) * Fix.FromInt(400)
                - (Unemployment - _settings.NaturalUnemployment) * Fix.FromInt(600), Fix.Zero, Fix.FromInt(200));

        /// <summary>Real growth over the last 12 months, or a yearly pace if the run is younger.</summary>
        public Fix RealGrowth { get; private set; }

        public Money AnnualGdp => _settings.AnnualGdp * Fix.Min(RealLevel * PriceLevel, LargestGdpGrowth);

        /// <summary>Runs one game hour. Adds anything newsworthy to <paramref name="news"/>.</summary>
        public void Step(GameClock clock, List<MacroNews> news)
        {
            GameDate today = clock.Today;
            if (clock.Hour == 0 && today.Day == 1) StepMonth(today);
            else if (clock.Hour == MacroCalendar.ReleaseHour) Publish(today, news);
            else if (clock.Hour == MacroCalendar.RateDecisionHour) DecideRate(today, news);
        }

        /// <summary>False when slumps come from world events, which bring them through <see cref="AddShock"/>.</summary>
        public bool MakesSlumps = true;

        /// <summary>How likely a slump is in a month. It is likelier when short rates are above long rates.</summary>
        public Fix SlumpChance => Yield2Year > Yield10Year ? _settings.RecessionChance * Fix.FromInt(3) : _settings.RecessionChance;

        /// <summary>Tells the economy how many bonds the Central Bank holds beyond the usual, as a part of yearly output, and how many it said it will hold.</summary>
        public void SetExtraBonds(Fix part, Fix goal)
        {
            _extraBonds = part;
            _bondGoal = goal;
        }

        public Fix ExtraBonds => _extraBonds;

        /// <summary>Where the published figures say the base rate is heading, and the move that the next decision should bring.</summary>
        public Fix PublicTarget => PublicPolicyTarget();
        public Fix ExpectedMove => Fix.Clamp(BaseRate + PolicyMove(PublicPolicyTarget()), _settings.MinBaseRate, _settings.MaxBaseRate) - BaseRate;

        /// <summary>Where the Central Bank would put the rate if it could go below its floor.</summary>
        public Fix WantedRate => Wanted(Inflation, OutputGap);

        public void SetPolicyMode(bool automatic) => AutomaticPolicy = automatic;

        /// <summary>Sets the rate by hand and announces it. The caller checks permission and range.</summary>
        public void SetBaseRate(Fix rate, GameDate today, List<MacroNews> news)
        {
            Fix before = BaseRate;
            BaseRate = Fix.Clamp(rate, _settings.MinBaseRate, _settings.MaxBaseRate);
            Release(MacroNewsKind.RateDecision, today, BaseRate, before, news);
        }

        /// <summary>Adds a shock that arrives over the next few months.</summary>
        public void AddShock(MacroShockKind kind, Fix size)
        {
            // Dividing by the total of a fading series makes the pushes add up to the requested size.
            if (kind == MacroShockKind.Demand) _demand = Fix.Clamp(_demand + size * (Fix.One - DemandFade), -LargestShock, LargestShock);
            else _supply = Fix.Clamp(_supply + size * (Fix.One - SupplyFade), -LargestShock, LargestShock);
        }

        /// <summary>Businesses hire people, or let them go when the number is below zero. The jobs figure follows over the next months.</summary>
        public void Hire(long people) => _hired = Fix.Clamp(_hired + Fix.Ratio(people, _settings.LaborForce), -MostHired, MostHired);

        /// <summary>The same for a part of everyone who can work.</summary>
        public void Hire(Fix part) => _hired = Fix.Clamp(_hired + part, -MostHired, MostHired);

        private void StepMonth(GameDate today)
        {
            _hired -= _hired * HiringFade;
            Fix demandNews = _rng.NextNormal() * _settings.DemandShockSize - DrawSlump();
            Fix supplyNews = _rng.NextNormal() * _settings.SupplyShockSize;
            _demand *= DemandFade;
            _supply *= SupplyFade;

            _potentialLevel = Fix.Clamp(_potentialLevel * (Fix.One + _settings.PotentialGrowth * Fix.Ratio(1, 12)), SmallestLevel, LargestLevel);

            // Forecasters know how the economy works but not this month's surprises.
            Fix expectedGap = NextGap(_demand);
            _inflationForecast = NextInflation(expectedGap, _supply);
            _unemploymentForecast = NextUnemployment(expectedGap);
            _growthForecast = GrowthTo(_potentialLevel * (Fix.One + expectedGap));

            _demand += demandNews;
            _supply += supplyNews;
            OutputGap = NextGap(_demand);
            Inflation = NextInflation(OutputGap, _supply);
            Unemployment = NextUnemployment(OutputGap);
            RealGrowth = GrowthTo(RealLevel);
            _realLevels.Add(RealLevel);

            ExpectedInflation += (Inflation - ExpectedInflation) * ExpectedToInflation
                + (_settings.InflationTarget - ExpectedInflation) * ExpectedToTarget;
            Fix wageTarget = ExpectedInflation + _settings.PotentialGrowth * Half
                - (Unemployment - _settings.NaturalUnemployment) * WagePerJobs;
            WageGrowth += (wageTarget - WageGrowth) * WageSpeed;
            Fix slump = Fix.Max(Fix.Zero, -OutputGap);
            CreditSpread += (_settings.NormalCreditSpread + slump * SpreadPerSlump - CreditSpread) * SpreadSpeed;
            PriceLevel = Fix.Clamp(PriceLevel * (Fix.One + Inflation * Fix.Ratio(1, 12)), SmallestLevel, LargestLevel);

            // A recession is a deep fall in output. It ends once output grows again, even if jobs still lag.
            Fix quarterAgo = _realLevels[System.Math.Max(0, _realLevels.Count - 4)];
            if (!InRecession) InRecession = OutputGap < RecessionStartGap && RealGrowth < Fix.Zero && RealLevel < quarterAgo;
            else InRecession = RealLevel < quarterAgo * RecoveryGrowth;
            _history.Add(Snapshot(today));
        }

        /// <summary>Sometimes a slump begins.</summary>
        private Fix DrawSlump()
        {
            bool slump = _rng.Chance(SlumpChance) && MakesSlumps;
            Fix depth = Fix.Ratio(3 + _rng.NextBelow(5), 100);
            return slump ? depth * (Fix.One - DemandFade) : Fix.Zero;
        }

        private Fix NextGap(Fix demand)
        {
            Fix tooTight = BaseRate - ExpectedInflation - _settings.NeutralRealRate - _extraBonds * EasePerBonds;
            return Fix.Clamp(OutputGap * GapPersistence - tooTight * RateDrag + demand, LowestGap, HighestGap);
        }

        private Fix NextInflation(Fix gap, Fix supply) =>
            Fix.Clamp(Inflation + (ExpectedInflation - Inflation) * InflationToExpected + gap * GapToInflation + supply,
                LowestInflation, HighestInflation);

        private Fix NextUnemployment(Fix gap)
        {
            Fix target = _settings.NaturalUnemployment - gap * JobsPerGap - _hired;
            return Fix.Clamp(Unemployment + (target - Unemployment) * JobsSpeed, LowestUnemployment, HighestUnemployment);
        }

        /// <summary>Yearly growth if output reaches the given level this month.</summary>
        private Fix GrowthTo(Fix level)
        {
            int months = _realLevels.Count < 12 ? _realLevels.Count : 12;
            return (level / _realLevels[_realLevels.Count - months] - Fix.One) * Fix.Ratio(12, months);
        }

        private void Publish(GameDate today, List<MacroNews> news)
        {
            if (today == MacroCalendar.InflationDay(today.Year, today.Month))
            {
                _publicExpectation = ExpectedInflation;
                Release(MacroNewsKind.Inflation, today, Inflation.RoundTo(TenthOfPercent), _inflationForecast.RoundTo(TenthOfPercent), news);
            }
            if (today == MacroCalendar.JobsDay(today.Year, today.Month))
                Release(MacroNewsKind.Jobs, today, Unemployment.RoundTo(TenthOfPercent), _unemploymentForecast.RoundTo(TenthOfPercent), news);
            if (MacroCalendar.HasGdpRelease(today.Month) && today == MacroCalendar.GdpDay(today.Year, today.Month))
            {
                Fix growth = RealGrowth.RoundTo(TenthOfPercent);
                Release(MacroNewsKind.Gdp, today, growth, _growthForecast.RoundTo(TenthOfPercent), news);

                // As in real life, a recession is only declared once the growth figures are out.
                if (InRecession != _recessionAnnounced)
                {
                    _recessionAnnounced = InRecession;
                    news.Add(new MacroNews(InRecession ? MacroNewsKind.RecessionBegan : MacroNewsKind.RecessionEnded, growth, growth, growth));
                }
            }
        }

        private void DecideRate(GameDate today, List<MacroNews> news)
        {
            if (!MacroCalendar.HasRateDecision(today.Month)) return;
            if (today != MacroCalendar.RateDecisionDay(today.Year, today.Month)) return;
            Fix expected = Fix.Clamp(BaseRate + PolicyMove(PublicPolicyTarget()), _settings.MinBaseRate, _settings.MaxBaseRate);
            if (AutomaticPolicy) BaseRate = Fix.Clamp(BaseRate + PolicyMove(PolicyTarget()), _settings.MinBaseRate, _settings.MaxBaseRate);
            Release(MacroNewsKind.RateDecision, today, BaseRate, expected, news);
        }

        private void Release(MacroNewsKind kind, GameDate today, Fix actual, Fix forecast, List<MacroNews> news)
        {
            news.Add(new MacroNews(kind, actual, forecast, LastPublished(kind)));
            _published.Add(new PublishedFigure(kind, today, actual));
        }

        /// <summary>A figure that was published some releases before the newest one, or the first one there was.</summary>
        public Fix PublishedBefore(MacroNewsKind kind, int releases)
        {
            Fix found = Fix.Zero;
            for (int i = _published.Count - 1; i >= 0; i--)
            {
                if (_published[i].Kind != kind) continue;
                found = _published[i].Value;
                if (releases-- == 0) break;
            }
            return found;
        }

        /// <summary>The newest figure the public has seen. Screens and AI traders use this, never the hidden live value.</summary>
        public Fix LastPublished(MacroNewsKind kind)
        {
            for (int i = _published.Count - 1; i >= 0; i--)
            {
                if (_published[i].Kind == kind) return _published[i].Value;
            }
            throw new System.ArgumentOutOfRangeException(nameof(kind), "That kind of news has no published figure.");
        }

        /// <summary>Where the Central Bank, which sees the live economy, thinks the rate should be.</summary>
        private Fix PolicyTarget() => PolicyTarget(Inflation, OutputGap);

        /// <summary>The same rule worked out from published inflation and jobs. Output is judged from unemployment.</summary>
        private Fix PublicPolicyTarget() => PolicyTarget(LastPublished(MacroNewsKind.Inflation),
            (_settings.NaturalUnemployment - LastPublished(MacroNewsKind.Jobs)) / JobsPerGap);

        private Fix PolicyTarget(Fix inflation, Fix gap) =>
            Fix.Clamp(Wanted(inflation, gap), _settings.MinBaseRate, _settings.MaxBaseRate);

        private Fix Wanted(Fix inflation, Fix gap) => _settings.NeutralRealRate + inflation + (inflation - _settings.InflationTarget) * Half + gap * Half;

        /// <summary>Moves part of the way in quarter-point steps, at most 0.75 points per meeting.</summary>
        private Fix PolicyMove(Fix target)
        {
            Fix step = ((target - BaseRate) * Fix.Ratio(35, 100)).RoundTo(QuarterPoint);
            return Fix.Clamp(step, -LargestMove, LargestMove);
        }

        private MacroSnapshot Snapshot(GameDate date) => new MacroSnapshot(date, BaseRate, Yield2Year, Yield10Year, CreditSpread,
            Inflation, ExpectedInflation, Unemployment, WageGrowth, OutputGap, RealGrowth, AnnualGdp, PriceLevel, Confidence, InRecession);

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            BaseRate = s.Value("base_rate", BaseRate);
            Inflation = s.Value("inflation", Inflation);
            ExpectedInflation = s.Value("expected_inflation", ExpectedInflation);
            Unemployment = s.Value("unemployment", Unemployment);
            WageGrowth = s.Value("wage_growth", WageGrowth);
            OutputGap = s.Value("output_gap", OutputGap);
            CreditSpread = s.Value("credit_spread", CreditSpread);
            PriceLevel = s.Value("price_level", PriceLevel);
            RealGrowth = s.Value("real_growth", RealGrowth);
            InRecession = s.Value("in_recession", InRecession);
            AutomaticPolicy = s.Value("automatic_policy", AutomaticPolicy);
            _demand = s.Value("demand", _demand);
            _supply = s.Value("supply", _supply);
            _hired = s.Value("hired", _hired);
            _extraBonds = s.Value("extra_bonds", _extraBonds);
            _bondGoal = s.Value("bond_goal", _bondGoal);
            _potentialLevel = s.Value("potential_level", _potentialLevel);
            _inflationForecast = s.Value("inflation_forecast", _inflationForecast);
            _unemploymentForecast = s.Value("unemployment_forecast", _unemploymentForecast);
            _growthForecast = s.Value("growth_forecast", _growthForecast);
            _publicExpectation = s.Value("public_expectation", _publicExpectation);
            _recessionAnnounced = s.Value("recession_announced", _recessionAnnounced);
            s.List("real_levels", _realLevels, (x, level) => x.Value("level", level));
            s.List("published", _published, PublishedFigure.Sync);
            s.List("history", _history, MacroSnapshot.Sync);
        }
    }
}
