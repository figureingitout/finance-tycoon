using System.Collections.Generic;
using System.Threading.Tasks;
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
            // Earlier candles feed the averages, so lines start at the left edge when there is enough history.
            IReadOnlyList<Candle> shown = series.For(range);
            IReadOnlyList<Candle> all = range == ChartRange.Year ? series.Weekly : range == ChartRange.Month ? series.Daily : series.Hourly;
            var candles = new List<ChartCandle>(all.Count);
            foreach (Candle c in all)
            {
                string label = range == ChartRange.Day ? c.Hour + ":00" : Label(c.Date, range == ChartRange.Year);
                candles.Add(new ChartCandle(label, c.Open / 10000.0, c.High / 10000.0, c.Low / 10000.0, c.Close / 10000.0, c.Volume));
            }
            string period = "past " + range.ToString().ToLowerInvariant();
            return ChartBuilder.Candles(title, period, candles, shown.Count, width, height, textSize);
        }

        /// <summary>Inflation, unemployment and the base rate at the start of each month, as the public knew them.</summary>
        public static async Task<Drawing> EconomyAsync(IGameService game, float width, float height, float textSize)
        {
            ClockView clock = await game.GetClockAsync();
            IReadOnlyList<PublishedFigure> inflation = await game.GetPublishedAsync(MacroNewsKind.Inflation);
            IReadOnlyList<PublishedFigure> jobs = await game.GetPublishedAsync(MacroNewsKind.Jobs);
            IReadOnlyList<PublishedFigure> rates = await game.GetPublishedAsync(MacroNewsKind.RateDecision);

            var labels = new List<string>();
            var inflationLine = new List<double>();
            var jobsLine = new List<double>();
            var rateLine = new List<double>();
            GameDate month = inflation[0].Date;
            while (month.DayNumber <= clock.Date.DayNumber)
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
