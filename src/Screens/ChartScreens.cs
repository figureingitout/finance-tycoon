using System.Collections.Generic;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;

namespace Tycoon.Screens
{
    /// <summary>Turns game data into chart drawings. Shared by the phone app and the command-line renderer.</summary>
    public static class ChartScreens
    {
        /// <summary>From a Friday to the next Monday.</summary>
        private const int DaysToFriday = 3;
        private static readonly string[] MonthNames = { "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };

        /// <param name="bare">True for a chart on a monitor that says the name and the price itself.</param>
        public static Drawing Price(string title, CandleSeries series, ChartRange range, ChartTools tools, float width, float height, float textSize, bool bare = false, PositionView? own = null, float slid = 0) =>
            Price(title, range, Study(series, range, tools), width, height, textSize, bare, own, slid);

        /// <summary>The same, for a chart that is drawn many times while a finger slides it.</summary>
        public static Drawing Price(string title, ChartRange range, ChartStudy study, float width, float height, float textSize, bool bare = false, PositionView? own = null, float slid = 0) =>
            ChartBuilder.Candles(title, Period(range, study.AroundTheClock), study, width, height, textSize, ToolWords.Latest(study), bare, Own(own), slid);

        /// <summary>What the chosen tools make of a chart.</summary>
        public static ChartStudy Study(CandleSeries series, ChartRange range, ChartTools tools)
        {
            List<ChartCandle> candles = Read(series, range, out int shown);
            return new ChartStudy(candles, candles.Count - shown, tools) { AroundTheClock = series.AroundTheClock };
        }

        /// <summary>The simpler chart on a company's own page.</summary>
        public static Drawing Everyday(string title, CandleSeries series, ChartRange range, float width, float height, float textSize, PositionView? own = null, float slid = 0) =>
            Everyday(title, range, Study(series, range, Plain), width, height, textSize, own, slid);

        /// <summary>The same, for a chart that is drawn many times while a finger slides it.</summary>
        /// <param name="study">Made with <see cref="Plain"/>.</param>
        public static Drawing Everyday(string title, ChartRange range, ChartStudy study, float width, float height, float textSize, PositionView? own = null, float slid = 0) =>
            ChartBuilder.Simple(title, Period(range, study.AroundTheClock), study.Candles, study.Candles.Count - study.First, width, height, textSize, Own(own), slid);

        /// <summary>No tools at all.</summary>
        public static readonly ChartTools Plain = ChartTools.Read("0,0,0;0,0,0;0,0,0;0,0,0;0,0,0;0,0,0;0,0,0;0,0,0;0,0,0");

        /// <summary>What the player paid on average, or got for what they sold short.</summary>
        private static PriceMark? Own(PositionView? own) => own == null || own.Shares == 0 ? (PriceMark?)null : new PriceMark("Your average", own.AveragePrice / (10_000 * System.Math.Pow(10, own.Quote.Power)), own.GainNow >= Money.Zero);

        private static string Period(ChartRange range, bool always) => range == ChartRange.All ? "all time" : range == ChartRange.Quarter ? "past 3 months" : range == ChartRange.TenDays ? always ? "past 4 days" : "past 10 trading days" : "past " + range.ToString().ToLowerInvariant();

        private static List<ChartCandle> Read(CandleSeries series, ChartRange range, out int shown)
        {
            // Earlier candles feed the averages, so lines start at the left edge when there is enough history.
            IReadOnlyList<Candle> wanted = series.For(range);
            shown = wanted.Count;
            IReadOnlyList<Candle> all = range == ChartRange.All ? wanted : range == ChartRange.Year ? series.Weekly : range >= ChartRange.Month ? series.Daily : range == ChartRange.TenDays ? series.Halves : range == ChartRange.Week ? series.Hourly : series.Fine;
            bool hourly = range < ChartRange.Month, halves = range == ChartRange.TenDays, weekly = range >= ChartRange.Year;
            var candles = new List<ChartCandle>(all.Count);
            double unit = 10_000 * System.Math.Pow(10, series.Power);
            bool always = series.AroundTheClock;

            // Evenings and weekends belong to the next day of trading, which may still be to come.
            GameDate today = series.Hourly.Count > 0 ? series.Hourly[series.Hourly.Count - 1].Date : GameDate.FromDayNumber(int.MaxValue);
            for (int i = 0; i < all.Count; i++)
            {
                Candle c = all[i];
                GameDate day = c.Date > today ? today : c.Date;
                string time = range == ChartRange.Day ? Words.Minute(c.Hour / CandleSeries.SlotsPerHour, c.Hour % CandleSeries.SlotsPerHour * CandleSeries.MinutesInSlot) : halves ? Words.Minute(c.Hour / 2, c.Hour % 2 * 30) : Words.Hour(c.Hour);
                string label = range == ChartRange.Day ? time : Label(day, weekly), from = halves && c.Hour == 0 && !always ? "Since the closing bell" : hourly ? c.Date.Words + ", " + time : day.Words;

                // A longer candle ends on the last day of trading before the next one begins on a Monday.
                string when = !weekly ? from : (i + 1 < all.Count ? all[i + 1].Date.AddDays(always ? -1 : -DaysToFriday) : LastDay(series, today)).Words;
                candles.Add(new ChartCandle(label, c.Open / unit, c.High / unit, c.Low / unit, c.Close / unit, c.Volume, when, from, hourly, hourly && (i == 0 || all[i - 1].Date != c.Date)));
            }
            return candles;
        }

        private static GameDate LastDay(CandleSeries series, GameDate today)
        {
            GameDate last = series.Daily[series.Daily.Count - 1].Date;
            return last > today ? today : last;
        }

        /// <summary>The end of each stretch of a chart as a line, for the space under a big figure.</summary>
        public static ReadableLine Closes(CandleSeries series, ChartRange range)
        {
            var values = new List<double>();
            var when = new List<string>();
            List<ChartCandle> candles = Read(series, range, out int shown);
            for (int i = candles.Count - shown; i < candles.Count; i++)
            {
                values.Add(candles[i].Close);
                when.Add(candles[i].When);
            }
            return new ReadableLine(values, when, value => Words.Points((long)System.Math.Round(value * 10000)), ReadableLine.InPercent);
        }

        /// <summary>Net worth on each of these days.</summary>
        /// <param name="now">Added at the end as today's, if there is one.</param>
        public static ReadableLine Worth(IEnumerable<WorthPoint> points, Money? now)
        {
            var values = new List<double>();
            var when = new List<string>();
            foreach (WorthPoint point in points)
            {
                values.Add(point.Worth.Cents / 100.0);
                when.Add(point.Date.Words);
            }
            if (now is Money today)
            {
                values.Add(today.Cents / 100.0);
                when.Add("Today");
            }
            return new ReadableLine(values, when, Dollars, (from, to) => from == to ? "" : Dollars(System.Math.Abs(to - from)));
        }

        /// <summary>The credit score at the start of each month.</summary>
        public static ReadableLine Score(IReadOnlyList<ScorePoint> points, int now)
        {
            var values = new List<double>();
            var when = new List<string>();
            foreach (ScorePoint point in points)
            {
                values.Add(point.Score);
                when.Add(point.Date.Words);
            }
            values.Add(now);
            when.Add("Today");
            return new ReadableLine(values, when, value => Words.Number((long)value));
        }

        private static string Dollars(double value) => Words.Money(Money.FromCents((long)System.Math.Round(value * 100)));

        /// <summary>Net worth at the start of each month, or each day while there are only a few months.</summary>
        public static Drawing Worth(WorthView worth, float width, float height, float textSize)
        {
            bool months = worth.Months.Count > 4;
            var labels = new List<string>();
            List<WorthPoint> points = months ? worth.Months : worth.Days;
            foreach (WorthPoint point in points) labels.Add(Label(point.Date, months));
            labels.Add("Today");
            return ChartBuilder.Dollars("Net worth", labels, Worth(points, worth.Now), width, height, textSize);
        }

        /// <summary>A good's price in dollars: one entry for each week, or for each day.</summary>
        /// <param name="last">The day of the last price.</param>
        public static Drawing Goods(string title, IReadOnlyList<double> prices, bool weekly, GameDate last, float width, float height, float textSize)
        {
            var labels = new List<string>(prices.Count);
            var when = new List<string>(prices.Count);
            for (int i = 0; i < prices.Count; i++)
            {
                GameDate date = weekly ? EndOfWeek(last, prices.Count - 1 - i) : last.AddDays(i + 1 - prices.Count);
                labels.Add(Label(date, weekly));
                when.Add(date.Words);
            }
            return ChartBuilder.Dollars(title, labels, new ReadableLine(prices, when, Dollars, ReadableLine.InPercent), width, height, textSize);
        }

        /// <summary>The price of freight on a route at the end of each week, in percent of normal.</summary>
        /// <param name="last">The day of the last price.</param>
        public static Drawing Freight(IReadOnlyList<double> weeks, GameDate last, float width, float height, float textSize)
        {
            var labels = new List<string>(weeks.Count);
            var when = new List<string>(weeks.Count);
            var line = new List<double>(weeks.Count);
            for (int i = 0; i < weeks.Count; i++)
            {
                // The last one is today's.
                GameDate date = i == weeks.Count - 1 ? last : EndOfWeek(last, weeks.Count - 2 - i);
                labels.Add(Label(date, true));
                when.Add(date.Words);
                line.Add(weeks[i] / 100);
            }
            return ChartBuilder.Percentages("Price of freight", labels, new[] { new ChartLine("Against the usual price", Ink.LineA, line) }, width, height, textSize, when);
        }

        /// <summary>The last Sunday up to a day, or one that is some weeks before it. Prices are kept at the end of a Sunday.</summary>
        private static GameDate EndOfWeek(GameDate day, int before) => day.AddDays(-(day.Weekday % 7) - before * 7);

        /// <summary>Home prices and rents of a city each quarter, against the first day of the run.</summary>
        public static Drawing Homes(IReadOnlyList<double> prices, IReadOnlyList<double> rents, GameDate started, GameDate today, float width, float height, float textSize)
        {
            var labels = new List<string>(prices.Count);
            var when = new List<string>(prices.Count);
            var price = new List<double>(prices.Count);
            var rent = new List<double>(prices.Count);
            int first = System.Math.Max(0, prices.Count - 80);
            for (int i = first; i < prices.Count; i++)
            {
                GameDate date = i == prices.Count - 1 ? today : StartOfQuarter(today, prices.Count - 2 - i);
                if (date < started) date = started;
                labels.Add(Label(date, true));
                when.Add(date.Words);
                price.Add(prices[i] / 100);
                rent.Add(rents[i] / 100);
            }
            return ChartBuilder.Percentages("Home prices and rents against the first day", labels, new[] { new ChartLine("Prices", Ink.LineA, price), new ChartLine("Rents", Ink.LineB, rent) }, width, height, textSize, when);
        }

        /// <summary>What a dollar in an ETF and in the whole market gained or lost since the first day.</summary>
        public static Drawing Against(string title, string name, IReadOnlyList<GameDate> dates, IReadOnlyList<double> own, IReadOnlyList<double> market, float width, float height, float textSize)
        {
            bool years = dates[dates.Count - 1].DayNumber - dates[0].DayNumber > 300;
            var labels = new List<string>(dates.Count);
            var when = new List<string>(dates.Count);
            var mine = new List<double>(dates.Count);
            var all = new List<double>(dates.Count);
            for (int i = 0; i < dates.Count; i++)
            {
                labels.Add(Label(dates[i], years));
                when.Add(dates[i].Words);
                mine.Add(own[i] - 1);
                all.Add(market[i] - 1);
            }
            return ChartBuilder.Percentages(title, labels, new[] { new ChartLine(name, Ink.LineA, mine), new ChartLine("The whole market", Ink.LineB, all) }, width, height, textSize, when);
        }

        private static GameDate StartOfQuarter(GameDate day, int before)
        {
            int quarter = day.Year * 4 + day.Quarter - 1 - before;
            return GameDate.Of(quarter / 4, quarter % 4 * 3 + 1, 1);
        }

        /// <summary>Inflation, unemployment and the base rate at the start of each month, as the public knew them.</summary>
        public static Drawing Economy(GameDate today, IReadOnlyList<PublishedFigure> rates, IReadOnlyList<PublishedFigure> inflation, IReadOnlyList<PublishedFigure> jobs,
            float width, float height, float textSize)
        {
            var labels = new List<string>();
            var when = new List<string>();
            var inflationLine = new List<double>();
            var jobsLine = new List<double>();
            var rateLine = new List<double>();
            GameDate month = inflation[0].Date;
            while (month.DayNumber <= today.DayNumber)
            {
                labels.Add(Label(month, true));
                when.Add(month.Words);
                inflationLine.Add(KnownOn(inflation, month));
                jobsLine.Add(KnownOn(jobs, month));
                rateLine.Add(KnownOn(rates, month));
                month = month.Month == 12 ? GameDate.Of(month.Year + 1, 1, 1) : GameDate.Of(month.Year, month.Month + 1, 1);
            }
            return ChartBuilder.Percentages("Economy", labels, new[]
            {
                new ChartLine("Base rate", Ink.LineA, rateLine),
                new ChartLine("Inflation", Ink.LineB, inflationLine),
                new ChartLine("Unemployment", Ink.LineC, jobsLine),
            }, width, height, textSize, when);
        }

        private static double KnownOn(IReadOnlyList<PublishedFigure> figures, GameDate day)
        {
            int i = figures.Count - 1;
            while (i > 0 && figures[i].Date.DayNumber > day.DayNumber) i--;
            return (double)figures[i].Value.ToDecimal();
        }

        private static string Label(GameDate date, bool withYear) =>
            withYear ? MonthNames[date.Month - 1] + " " + date.Year : MonthNames[date.Month - 1] + " " + date.Day;
    }
}
