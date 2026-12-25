using System.Collections.Generic;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;

namespace Tycoon.Screens
{
    /// <summary>Turns game data into chart drawings. Shared by the phone app and the command-line renderer.</summary>
    public static class ChartScreens
    {
        private static readonly string[] MonthNames = { "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };

        public static Drawing Price(string title, CandleSeries series, ChartRange range, float width, float height, float textSize)
        {
            List<ChartCandle> candles = Read(series, range, out int shown);
            return ChartBuilder.Candles(title, Period(range), candles, shown, width, height, textSize);
        }

        /// <summary>The simpler chart on a company's own page.</summary>
        public static Drawing Everyday(string title, CandleSeries series, ChartRange range, float width, float height, float textSize)
        {
            List<ChartCandle> candles = Read(series, range, out int shown);
            return ChartBuilder.Simple(title, Period(range), candles, shown, width, height, textSize);
        }

        private static string Period(ChartRange range) => range == ChartRange.All ? "all time" : "past " + range.ToString().ToLowerInvariant();

        private static List<ChartCandle> Read(CandleSeries series, ChartRange range, out int shown)
        {
            // Earlier candles feed the averages, so lines start at the left edge when there is enough history.
            IReadOnlyList<Candle> wanted = series.For(range);
            shown = wanted.Count;
            IReadOnlyList<Candle> all = range == ChartRange.All ? wanted : range == ChartRange.Year ? series.Weekly : range == ChartRange.Month ? series.Daily : series.Hourly;
            var candles = new List<ChartCandle>(all.Count);
            foreach (Candle c in all)
            {
                string label = range == ChartRange.Day ? c.Hour + ":00" : Label(c.Date, range >= ChartRange.Year);
                candles.Add(new ChartCandle(label, c.Open / 10000.0, c.High / 10000.0, c.Low / 10000.0, c.Close / 10000.0, c.Volume));
            }
            return candles;
        }

        /// <summary>Net worth at the start of each month, or each day while there are only a few months.</summary>
        public static Drawing Worth(WorthView worth, float width, float height, float textSize)
        {
            bool months = worth.Months.Count > 4;
            var labels = new List<string>();
            var values = new List<double>();
            foreach (WorthPoint point in months ? worth.Months : worth.Days)
            {
                labels.Add(Label(point.Date, months));
                values.Add(point.Worth.Cents / 100.0);
            }
            labels.Add("Today");
            values.Add(worth.Now.Cents / 100.0);
            return ChartBuilder.Dollars("Net worth", labels, values, width, height, textSize);
        }

        /// <summary>A good's price in dollars: one entry for each week, or for each day.</summary>
        public static Drawing Goods(string title, IReadOnlyList<double> prices, bool weekly, GameDate today, float width, float height, float textSize)
        {
            var labels = new List<string>(prices.Count);
            for (int i = 0; i < prices.Count; i++) labels.Add(Label(today.AddDays((i + 1 - prices.Count) * (weekly ? 7 : 1)), weekly));
            return ChartBuilder.Dollars(title, labels, prices, width, height, textSize);
        }

        /// <summary>The price of freight on a route at the end of each week, in percent of normal.</summary>
        public static Drawing Freight(IReadOnlyList<double> weeks, GameDate today, float width, float height, float textSize)
        {
            var labels = new List<string>(weeks.Count);
            var line = new List<double>(weeks.Count);
            for (int i = 0; i < weeks.Count; i++)
            {
                labels.Add(Label(today.AddDays((i + 1 - weeks.Count) * 7), true));
                line.Add(weeks[i] / 100);
            }
            return ChartBuilder.Percentages("Price of freight", labels, new[] { new ChartLine("Against the usual price", Ink.LineA, line) }, width, height, textSize);
        }

        /// <summary>Home prices and rents of a city each quarter, against the first day of the run.</summary>
        public static Drawing Homes(IReadOnlyList<double> prices, IReadOnlyList<double> rents, GameDate today, float width, float height, float textSize)
        {
            var labels = new List<string>(prices.Count);
            var price = new List<double>(prices.Count);
            var rent = new List<double>(prices.Count);
            int first = System.Math.Max(0, prices.Count - 80);
            for (int i = first; i < prices.Count; i++)
            {
                labels.Add(Label(today.AddDays((i + 1 - prices.Count) * 91), true));
                price.Add(prices[i] / 100);
                rent.Add(rents[i] / 100);
            }
            return ChartBuilder.Percentages("Home prices and rents against the first day", labels, new[] { new ChartLine("Prices", Ink.LineA, price), new ChartLine("Rents", Ink.LineB, rent) }, width, height, textSize);
        }

        /// <summary>Inflation, unemployment and the base rate at the start of each month, as the public knew them.</summary>
        public static Drawing Economy(GameDate today, IReadOnlyList<PublishedFigure> rates, IReadOnlyList<PublishedFigure> inflation, IReadOnlyList<PublishedFigure> jobs,
            float width, float height, float textSize)
        {
            var labels = new List<string>();
            var inflationLine = new List<double>();
            var jobsLine = new List<double>();
            var rateLine = new List<double>();
            GameDate month = inflation[0].Date;
            while (month.DayNumber <= today.DayNumber)
            {
                labels.Add(Label(month, true));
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
            }, width, height, textSize);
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
