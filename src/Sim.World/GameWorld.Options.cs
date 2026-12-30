using System;
using System.Collections.Generic;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// Options on shares and funds. Professionals make a price for every one of them, from what the share really did in the
    /// last year and from what everybody knows is coming.
    /// </summary>
    public sealed partial class GameWorld
    {
        /// <summary>A share needs this many days of trading before anybody can say how far it swings.</summary>
        public const int FewestDaysForOptions = 40;
        private const int SwingDays = 250;

        // How far prices usually go, counted in the share's own ordinary day. Measured with "tycoon options".
        private static readonly Fix CalmPart = Fix.Ratio(75, 100), LivelyPart = Fix.Ratio(75, 100), LivelyStays = Fix.Ratio(85, 100);
        private static readonly Fix SurpriseEachDay = Fix.Ratio(4, 100), SurpriseSize = Fix.Ratio(6, 1);

        // Results usually move a share this far, and now and then much further.
        private static readonly Fix ResultsSize = Fix.Ratio(40, 10), ShockSize = Fix.Ratio(85, 10), ShockChance = Fix.Ratio(15, 100);
        private static readonly Fix WeekendPart = Fix.Ratio(158, 1000);

        // The same for funds, which follow the mood of the whole market and the economy's own news.
        private static readonly Fix FundCalmPart = Fix.Ratio(42, 100), FundLivelyPart = Fix.Ratio(100, 100), FundNews = Fix.Ratio(2, 1);
        private static readonly Fix FundSurpriseEachDay = Fix.Ratio(2, 100), FundSurpriseSize = Fix.Ratio(45, 10), GoldMoves = Fix.Ratio(145, 100), FundSlips = Fix.Ratio(80, 100), MostlyUsual = Fix.Ratio(50, 100);

        // News keeps moving prices the same way for a while, so a month goes further than its days alone say: the part of a
        // squared move that counts at once, and the part that comes with time.
        private static readonly Fix AtOnce = Fix.Ratio(66, 100), WithTime = Fix.Ratio(30, 100), TrendStays = Fix.Ratio(85, 100), FundTrend = Fix.Ratio(75, 100), FundTrendStays = Fix.Ratio(90, 100);

        // The biggest moves of a day come in its morning, and the last hours are quieter than their share of it: the part of an
        // expected squared move that is left once the morning's news is out, for shares, and for funds, where it shrinks to the bell.
        private const int NewsIsOut = 7;
        private static readonly Fix RestOfDay = Fix.Ratio(83, 100), FundRestOfDay = Fix.Ratio(70, 100), FundLastMinutes = Fix.Ratio(42, 100), FundRestGrows = Fix.Ratio(65, 100);

        /// <summary>A craze usually keeps a share this many days in the wildest trading.</summary>
        private static readonly Fix HotFor = Fix.FromInt(12);

        /// <summary>The ordinary day of a share, by its place on the exchange, and the day it was worked out for. Can be worked out again at any time.</summary>
        private readonly List<(GameDate Day, Fix Squared)> _usualMoves = new List<(GameDate, Fix)>();

        /// <summary>The usual squared move of a day without big news, over up to a year. Zero if it has not traded for long enough.</summary>
        private Fix UsualSquared(int listing)
        {
            while (_usualMoves.Count <= listing) _usualMoves.Add(default);
            if (_usualMoves[listing].Day == Today) return _usualMoves[listing].Squared;
            IReadOnlyList<Candle> days = Exchange.Listings[listing].Candles.Daily;
            int end = days.Count;
            while (end > 0 && days[end - 1].Date >= Today) end--;
            int count = Math.Min(SwingDays, end - 1);
            Fix result = Fix.Zero;
            if (count >= FewestDaysForOptions)
            {
                var moves = new long[count];
                for (int i = 0; i < count; i++)
                {
                    Candle before = days[end - count + i - 1], day = days[end - count + i];
                    Fix move = Fix.Ratio(day.Close - before.Close, before.Close);
                    moves[i] = (move * move).Raw;
                }
                Array.Sort(moves);

                // The biggest tenth are days with news, and those are counted on their own.
                int kept = count * 9 / 10;
                long sum = 0;
                for (int i = 0; i < kept; i++) sum += moves[i];
                result = Fix.FromRaw(Math.Max(1, sum / kept));
            }
            _usualMoves[listing] = (Today, result);
            return result;
        }

        /// <summary>Workdays from now to the closing bell of a day, counted in how far prices move in them.</summary>
        private Fix SwingDaysTo(GameDate day)
        {
            Fix now = MarketHours.SwingBefore(Today.IsWeekend, Hour, Minute), end = MarketHours.SwingBefore(day.IsWeekend, MarketHours.CloseHour, 0);
            if (day <= Today) return Fix.Max(Fix.Zero, end - now);
            long between = day.DayNumber - Today.DayNumber - 1, weekends = between / 7 * 2;
            for (long i = 1; i <= between % 7; i++) if (Today.AddDays(i).IsWeekend) weekends++;
            return (Today.IsWeekend ? WeekendPart : Fix.One) - now + Fix.FromInt(between - weekends) + WeekendPart * Fix.FromInt(weekends) + end;
        }

        /// <summary>How many workdays begin after today, up to and with a day.</summary>
        private int WorkdaysTo(GameDate day)
        {
            long days = Math.Max(0, day.DayNumber - Today.DayNumber), count = days / 7 * 5;
            for (long i = 1; i <= days % 7; i++) if (!Today.AddDays(i).IsWeekend) count++;
            return (int)count;
        }

        /// <summary>The average of something that is this far from normal now, and comes closer to it every day.</summary>
        private static Fix Fading(Fix now, Fix normal, Fix stays, Fix days)
            => normal + (now - normal) * (Fix.One - Grown(days, stays));

        /// <summary>From 0 for a single day to nearly 1 for many.</summary>
        private static Fix Grown(Fix days, Fix stays) =>
            days <= Fix.One ? Fix.Zero : Fix.Max(Fix.Zero, Fix.One - (Fix.One - FixMath.Exp(FixMath.Ln(stays) * days)) / ((Fix.One - stays) * days));

        /// <summary>What lies ahead for a share or a fund up to the closing bell of a day, as far as anybody can know.</summary>
        public OptionLife LifeOf(int listing, GameDate last)
        {
            SwingAhead swing = SwingTo(listing, last);
            Fix interest = InterestTo(last);
            long dividends = 0, newest = 0;
            GameDate newestDay = default;
            if (Companies.At(listing) is Company company)
            {
                if (company.Dividend > 0 && company.State == CompanyState.Listed && !company.PaysNothingOut)
                {
                    for (GameDate day = company.NextDividend; day <= last; day = day.AddDays(91).NextWorkday()) Pay(day, company.Dividend);
                }
            }
            else if (_assets?.FundAt(listing) is Fund fund && fund.PaysOut)
            {
                long quarter = WideMath.MulDiv(fund.Value, _assets.YieldOf(fund).Raw / 4, Fix.Scale);
                for (GameDate day = fund.NextPayout; day <= last; day = day.AddDays(91).NextWorkday()) Pay(day, quarter);
            }
            if (newest == 0) return new OptionLife(swing, interest);
            GameDate eve = newestDay.AddDays(-1);
            return new OptionLife(swing, interest, dividends, SwingTo(listing, eve), InterestTo(eve), newest);

            void Pay(GameDate day, long amount)
            {
                if (day <= Today || amount <= 0) return;
                dividends += amount;
                newest = amount;
                newestDay = day;
            }
        }

        private Fix InterestTo(GameDate day) => _macro.BaseRate * Fix.Ratio(Math.Max(0, day.DayNumber - Today.DayNumber), 365);

        private SwingAhead SwingTo(int listing, GameDate last)
        {
            Fix days = SwingDaysTo(last), usual = UsualSquared(listing);
            long calendar = Math.Max(0, last.DayNumber - Today.DayNumber);
            if (days <= Fix.Zero || usual <= Fix.Zero) return default;
            if (last <= Today && Hour >= NewsIsOut) usual *= Companies.At(listing) != null ? RestOfDay : Fix.Min(FundRestOfDay, FundLastMinutes + FundRestGrows * days);
            Fix lively = Companies.Liveliness * Companies.Liveliness;
            if (!(Companies.At(listing) is Company company))
            {
                Fix ordinary = _assets?.FundAt(listing)?.Settings.Kind == FundKind.Gold ? days * GoldMoves :
                    (days * (FundCalmPart + FundLivelyPart * Fading(lively, Fix.One, LivelyStays, days)) + FundNews * Fix.FromInt(NewsTo(last))) * (Fix.One + FundTrend * Grown(days, FundTrendStays));
                Fix jumps = Fix.Min(MostlyUsual, CompanyEngine.Within(FundSurpriseEachDay, days)), each = jumps <= Fix.Zero ? Fix.Zero : FundSurpriseSize * FundSurpriseSize * FundSurpriseEachDay * days / jumps;
                return new SwingAhead(FixMath.Sqrt(usual * ordinary), FixMath.Sqrt(usual * (ordinary + each)), jumps, jumps <= Fix.Zero ? Fix.Zero : -FundSlips * FixMath.Sqrt(usual) * FundSurpriseEachDay * days / jumps);
            }
            if (company.State != CompanyState.Listed || company.InCourt) return new SwingAhead(FixMath.Sqrt(usual * days));

            Fix steady = days * (CalmPart + LivelyPart * Fading(lively, Fix.One, LivelyStays, days)) + CompanyEngine.ExtraStir(company) * Fix.Min(days, Fix.One + Fix.Ratio(1, 2));
            if (company.IsHot) steady += CompanyEngine.HotStir * Fix.Min(days, HotFor);
            int results = 0;
            for (GameDate day = company.NextReport; day <= last && results < 12; day = day.AddDays(91))
            {
                // Results after the closing bell of the last day come too late.
                if (day == last && CompanyEngine.ReportsLate(company)) break;
                if (day > Today || (day == Today && CompanyEngine.ReportsLate(company) && Hour < InterestHour)) results++;
            }
            steady += ResultsSize * ResultsSize * Fix.FromInt(results);

            // Everything else that may happen, seen as one big event.
            Fix none = Fix.One, wild = Fix.Zero, move = Fix.Zero;
            Fix ordinaryMove = FixMath.Sqrt(usual);
            Fix surprised = CompanyEngine.Within(SurpriseEachDay, days);
            if (surprised > Fix.Zero) Add(new BigEvent(surprised, SurpriseSize * ordinaryMove * FixMath.Sqrt(Fix.Max(Fix.One, SurpriseEachDay * days / surprised)), Fix.Zero));
            if (results > 0) Add(new BigEvent(CompanyEngine.Within(ShockChance, Fix.FromInt(results)), ShockSize * ordinaryMove, Fix.Zero));
            Add(CompanyEngine.CrazeAhead(company, WorkdaysTo(last), out Fix climbs, out Fix left, out _));
            Add(CompanyEngine.CrazeBegins(company, days));
            Add(Companies.StoryAhead(company, Today, calendar));
            Fix chance = Fix.One - none, trend = AtOnce + WithTime * Grown(days, TrendStays), normal = usual * steady * trend;
            wild *= trend;
            if (chance <= Fix.Zero) return new SwingAhead(FixMath.Sqrt(normal));

            // Several of them may come true together, and then their squares add up.
            Fix far = FixMath.Sqrt(normal + wild / chance);
            return company.IsHot ? SwingAhead.Losing(FixMath.Sqrt(normal), far, chance, climbs, left) : new SwingAhead(FixMath.Sqrt(normal), far, chance, move / chance);

            void Add(BigEvent item)
            {
                none *= Fix.One - item.Chance;
                wild += item.Chance * item.Size * item.Size;
                move += item.Chance * item.Move;
            }
        }

        /// <summary>How many times the economy makes news from now to a day: prices, jobs, growth and the base rate.</summary>
        private int NewsTo(GameDate last)
        {
            int count = 0;
            for (GameDate month = GameDate.Of(Today.Year, Today.Month, 1); month <= last; month = GameDate.Of(month.Month == 12 ? month.Year + 1 : month.Year, month.Month % 12 + 1, 1))
            {
                Count(MacroCalendar.InflationDay(month.Year, month.Month), MacroCalendar.ReleaseHour);
                Count(MacroCalendar.JobsDay(month.Year, month.Month), MacroCalendar.ReleaseHour);
                if (MacroCalendar.HasGdpRelease(month.Month)) Count(MacroCalendar.GdpDay(month.Year, month.Month), MacroCalendar.ReleaseHour);
                if (MacroCalendar.HasRateDecision(month.Month)) Count(MacroCalendar.RateDecisionDay(month.Year, month.Month), MacroCalendar.RateDecisionHour);
            }
            return count;

            void Count(GameDate day, int hour)
            {
                if (day <= last && (day > Today || (day == Today && Hour < hour))) count++;
            }
        }
    }
}
