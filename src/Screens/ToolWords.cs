using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Charts;
using Tycoon.Sim.Markets;

namespace Tycoon.Screens
{
    /// <summary>What the tools on a chart say right now, in plain words. They describe the past and never tell anyone what to do.</summary>
    public static class ToolWords
    {
        /// <summary>Within this part of the way between the bands, a price is at one of them.</summary>
        private const double AtBand = 0.1;

        public static string Name(ChartTool tool)
        {
            switch (tool)
            {
                case ChartTool.FirstAverage: return "First average line";
                case ChartTool.SecondAverage: return "Second average line";
                case ChartTool.ThirdAverage: return "Third average line";
                case ChartTool.Bands: return "Bollinger Bands";
                case ChartTool.Vwap: return "VWAP";
                case ChartTool.Channel: return "Regression channel";
                case ChartTool.VolumeAverage: return "Average volume";
                case ChartTool.Levels: return "Support and resistance";
                case ChartTool.Signs: return "Signs";
                default: throw new ArgumentOutOfRangeException(nameof(tool));
            }
        }

        /// <summary>What a tool that is off would show.</summary>
        public static string About(ChartTool tool)
        {
            switch (tool)
            {
                case ChartTool.Bands: return "Where the price usually is, going by its latest swings.";
                case ChartTool.Vwap: return "What everyone paid on average.";
                case ChartTool.Channel: return "Which way the price leans, as a straight line with two edges.";
                case ChartTool.VolumeAverage: return "How much usually trades.";
                case ChartTool.Levels: return "Prices where it turned around before.";
                case ChartTool.Signs: return "Marks where two averages cross and where the price reaches a band.";
                default: return "The average price of the last candles, as a line.";
            }
        }

        /// <summary>One candle in words, such as "a day".</summary>
        public static string Candle(ChartRange range) =>
            range == ChartRange.Day ? "five minutes" : range == ChartRange.Week ? "one hour" : range == ChartRange.TenDays ? "half an hour" : range <= ChartRange.Quarter ? "one day" : range == ChartRange.Year ? "one week" : "one week or longer";

        /// <summary>The newest crossing and the newest visit to a band on the chart, or empty.</summary>
        public static string Latest(ChartStudy study)
        {
            string cross = "", touch = "";
            for (int i = study.Signs.Count - 1; i >= 0 && (cross.Length == 0 || touch.Length == 0); i--)
            {
                ChartSign sign = study.Signs[i];
                if (sign.Index < study.First) break;
                if (sign.Kind <= SignKind.CrossDown && cross.Length == 0) cross = Cross(study, sign);
                if (sign.Kind >= SignKind.LowerBand && touch.Length == 0)
                    touch = "The price last reached the " + (sign.Kind == SignKind.LowerBand ? "lower" : "upper") + " band on " + study.Candles[sign.Index].From + ".";
            }
            return cross.Length == 0 ? touch : touch.Length == 0 ? cross : cross + " " + touch;
        }

        private static string Cross(ChartStudy study, ChartSign sign)
        {
            (ChartTool Short, ChartTool Long) = study.Pair()!.Value;
            return study.Tools.ShortName(Short) + (sign.Kind == SignKind.CrossUp ? " rose above " : " fell below ") + study.Tools.ShortName(Long) + " on " + study.Candles[sign.Index].From + ".";
        }

        /// <summary>What one tool says about the newest price.</summary>
        public static string Says(ChartStudy study, ChartTool tool, ChartRange range, bool aroundTheClock = false)
        {
            if (!study.Tools.Shows(tool)) return About(tool);
            int now = study.Closes.Length - 1;
            if (now < 0) return "No data yet.";
            double last = study.Closes[now];
            const string TooEarly = "This chart does not go back far enough for it yet.";
            switch (tool)
            {
                case ChartTool.FirstAverage:
                case ChartTool.SecondAverage:
                case ChartTool.ThirdAverage:
                    return study.Average(tool)[now] is double average ? Price(average) + ". The price is " + Away(last, average) + " it." : TooEarly;
                case ChartTool.Bands:
                {
                    if (!(study.LowerBand[now] is double low) || !(study.UpperBand[now] is double high)) return TooEarly;
                    double way = high > low ? (last - low) / (high - low) : 0.5;
                    return "From " + Price(low) + " to " + Price(high) + ". The price is " + (way < 0 ? "below the lower band, which is rare." : way > 1 ? "above the upper band, which is rare." : way <= AtBand ? "at the lower band."
                        : way >= 1 - AtBand ? "at the upper band." : way < 0.5 ? "in the lower half." : "in the upper half.");
                }
                case ChartTool.Vwap:
                    return study.Vwap[now] is double paid ? Price(paid) + " is what everyone paid on average " + (range <= ChartRange.Week || (aroundTheClock && range == ChartRange.TenDays) ? "since midnight" : range == ChartRange.TenDays ? "since the opening bell" : "since the start of this chart") + ". The price is " + Away(last, paid) + " that." : "Nothing has traded yet.";
                case ChartTool.Channel:
                {
                    if (study.Channel == null) return TooEarly;
                    double middle = study.Channel.At(now), slope = middle > 0 ? study.Channel.Slope / middle : 0, side = study.Channel.Half > 0 ? (last - middle) / study.Channel.Half : 0;
                    string each = range == ChartRange.Day ? "every five minutes" : range == ChartRange.Week ? "an hour" : range == ChartRange.TenDays ? "every half hour" : range <= ChartRange.Quarter ? "a day" : range == ChartRange.Year ? "a week" : "with each candle";
                    string way = Math.Abs(slope) < 0.00005 ? "It runs level" : "It " + (slope > 0 ? "rises " : "falls ") + Percent(Math.Abs(slope), 2) + " " + each;
                    return way + ". The price is " + (side > 1 ? "above its upper edge." : side < -1 ? "below its lower edge." : side >= 0 ? "in its upper half." : "in its lower half.");
                }
                case ChartTool.VolumeAverage:
                {
                    if (!(study.VolumeAverage[now] is double usual) || usual <= 0) return TooEarly;
                    return "The newest candle has " + (study.Candles[now].Volume / usual).ToString("0.0", CultureInfo.InvariantCulture) + " times the usual volume so far.";
                }
                case ChartTool.Levels:
                {
                    var said = new List<string>();
                    if (study.Support is double floor) said.Add("Support at " + Price(floor) + ".");
                    if (study.Resistance is double ceiling) said.Add("Resistance at " + Price(ceiling) + ".");
                    return said.Count == 0 ? "The price has not turned around on this chart." : string.Join(" ", said);
                }
                default:
                {
                    string latest = Latest(study);
                    return "An arrow marks where two averages cross, and a ring where the price reaches a band. " + (latest.Length == 0 ? "There are none on this chart." : latest);
                }
            }
        }

        private static string Price(double value) => Math.Abs(value) > 0 && Math.Abs(value) < ChartBuilder.Tiny ? "$" + ChartBuilder.TinyWords(value) : Words.Price((long)Math.Round(value * 10_000));

        private static string Away(double last, double line)
        {
            double part = line == 0 ? 0 : last / line - 1;
            return Math.Abs(part) < 0.0005 ? "right at" : Percent(Math.Abs(part), 1) + (part > 0 ? " above" : " below");
        }

        private static string Percent(double part, int digits) => (part * 100).ToString(digits == 1 ? "0.0" : "0.00", CultureInfo.InvariantCulture) + "%";
    }
}
