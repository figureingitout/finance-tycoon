using System;
using System.Collections.Generic;
using System.Globalization;

namespace Tycoon.Charts
{
    public readonly struct ChartCandle
    {
        public readonly string Label;
        public readonly double Open, High, Low, Close, Volume;

        public ChartCandle(string label, double open, double high, double low, double close, double volume)
        {
            Label = label;
            Open = open;
            High = high;
            Low = low;
            Close = close;
            Volume = volume;
        }
    }

    public sealed class ChartLine
    {
        public ChartLine(string name, Ink ink, IReadOnlyList<double> values)
        {
            Name = name;
            Ink = ink;
            Values = values;
        }

        public string Name { get; }
        public Ink Ink { get; }
        public IReadOnlyList<double> Values { get; }
    }

    /// <summary>Lays out charts for any size of screen. Text size is a setting, so larger system text works.</summary>
    public static class ChartBuilder
    {
        /// <param name="visible">How many of the newest candles to show. Earlier ones only feed the averages.</param>
        /// <param name="period">What the shown change covers, such as "past day".</param>
        public static Drawing Candles(string title, string period, IReadOnlyList<ChartCandle> candles, int visible, float width, float height, float textSize)
        {
            RequireSize(width, height, textSize);
            int first = Math.Max(0, candles.Count - Math.Max(1, visible));
            int count = candles.Count - first;
            if (count == 0) return Empty(title, width, height, textSize);

            var closes = new double[candles.Count];
            var highs = new double[candles.Count];
            var lows = new double[candles.Count];
            for (int i = 0; i < candles.Count; i++)
            {
                closes[i] = candles[i].Close;
                highs[i] = candles[i].High;
                lows[i] = candles[i].Low;
            }
            double?[] slow = Indicators.Sma(closes, 20);
            double?[] fast = Indicators.Ema(closes, 9);
            double?[] rsi = Indicators.Rsi(closes, 14);
            (double? support, double? resistance) = Indicators.Levels(
                new ArraySegment<double>(highs, first, count), new ArraySegment<double>(lows, first, count), closes[closes.Length - 1], 3);

            double low = double.MaxValue, high = double.MinValue, busiest = 0;
            for (int i = first; i < candles.Count; i++)
            {
                low = Math.Min(low, lows[i]);
                high = Math.Max(high, highs[i]);
                foreach (double? average in new[] { slow[i], fast[i] })
                {
                    if (average == null) continue;
                    low = Math.Min(low, average.Value);
                    high = Math.Max(high, average.Value);
                }
                busiest = Math.Max(busiest, candles[i].Volume);
            }

            var drawing = new Drawing(width, height, Describe(title, period, candles, first, rsi[rsi.Length - 1], support, resistance));
            float gap = textSize;
            float axis = textSize * 4.2f;
            float left = gap, right = width - axis;
            float headerBottom = gap + textSize * 5.4f;
            float bottom = height - gap - textSize * 1.4f;
            float body = bottom - headerBottom;
            var price = new Scale(low, high, headerBottom, headerBottom + body * 0.66f);
            float volumeTop = headerBottom + body * 0.73f, volumeBottom = headerBottom + body * 0.82f;
            var strength = new Scale(0, 100, headerBottom + body * 0.89f, bottom - textSize * 0.4f);

            drawing.Boxes.Add(new BoxShape(0, 0, width, height, Ink.Panel));
            Header(drawing, title, period, candles, first, left, gap, textSize);
            Grid(drawing, price, left, right, textSize);

            float slot = (right - left) / count;
            float bar = Math.Max(1f, slot * 0.62f);
            for (int i = first; i < candles.Count; i++)
            {
                ChartCandle candle = candles[i];
                float x = left + slot * (i - first + 0.5f);
                Ink ink = candle.Close >= candle.Open ? Ink.UpCandle : Ink.DownCandle;
                float bodyTop = price.Y(Math.Max(candle.Open, candle.Close));
                float bodyBottom = price.Y(Math.Min(candle.Open, candle.Close));
                drawing.Lines.Add(new LineShape(x, price.Y(candle.High), x, bodyTop, 1.25f, ink));
                drawing.Lines.Add(new LineShape(x, bodyBottom, x, price.Y(candle.Low), 1.25f, ink));
                drawing.Boxes.Add(new BoxShape(x - bar / 2, bodyTop, bar, Math.Max(1.25f, bodyBottom - bodyTop), ink));
                if (busiest > 0)
                {
                    float size = (float)(candle.Volume / busiest) * (volumeBottom - volumeTop);
                    drawing.Boxes.Add(new BoxShape(x - bar / 2, volumeBottom - size, bar, size, Ink.Volume));
                }
            }

            Average(drawing, slow, first, left, slot, price, Ink.SlowAverage);
            Average(drawing, fast, first, left, slot, price, Ink.FastAverage);
            if (support != null) Level(drawing, "Support", support.Value, price, left, right, textSize, 1f);
            if (resistance != null) Level(drawing, "Resistance", resistance.Value, price, left, right, textSize, -1f);

            foreach (double mark in new[] { 30.0, 70.0 })
            {
                drawing.Lines.Add(new LineShape(left, strength.Y(mark), right, strength.Y(mark), 1, Ink.Grid, true));
                drawing.Labels.Add(new LabelShape(right + textSize * 0.5f, strength.Y(mark), textSize * 0.85f,
                    mark.ToString("0", CultureInfo.InvariantCulture), Ink.QuietText, TextAlign.Left));
            }
            Average(drawing, rsi, first, left, slot, strength, Ink.LineA);
            drawing.Labels.Add(new LabelShape(left, volumeTop - textSize * 0.8f, textSize * 0.85f, "Volume", Ink.QuietText, TextAlign.Left));
            drawing.Labels.Add(new LabelShape(left, strength.Top - textSize * 0.8f, textSize * 0.85f, "RSI 14", Ink.QuietText, TextAlign.Left));
            TimeLabels(drawing, count, i => candles[first + i].Label, left, right, slot, height - gap, textSize);
            return drawing;
        }

        /// <summary>One to three lines over time, such as inflation against the base rate. Values are fractions: 0.04 is 4%.</summary>
        public static Drawing Percentages(string title, IReadOnlyList<string> labels, IReadOnlyList<ChartLine> lines, float width, float height, float textSize)
        {
            RequireSize(width, height, textSize);
            int count = labels.Count;
            if (count == 0 || lines.Count == 0) return Empty(title, width, height, textSize);
            double low = 0, high = 0.01;
            var words = new List<string>();
            foreach (ChartLine line in lines)
            {
                if (line.Values.Count != count) throw new ArgumentException("Every line needs one value per label.", nameof(lines));
                foreach (double value in line.Values)
                {
                    low = Math.Min(low, value);
                    high = Math.Max(high, value);
                }
                words.Add(line.Name + " " + Percent(line.Values[0]) + " to " + Percent(line.Values[count - 1]));
            }

            string summary = title + ", " + labels[0] + " to " + labels[count - 1] + ". " + string.Join(". ", words) + ".";
            var drawing = new Drawing(width, height, summary);
            float gap = textSize;
            float left = gap, right = width - textSize * 4.2f;
            var scale = new Scale(low, high, gap + textSize * (3.2f + 1.5f * lines.Count), height - gap - textSize * 1.8f);
            drawing.Boxes.Add(new BoxShape(0, 0, width, height, Ink.Panel));
            drawing.Labels.Add(new LabelShape(left, gap + textSize * 0.6f, textSize * 1.25f, title, Ink.Text, TextAlign.Left));
            foreach (double mark in Marks(scale))
            {
                drawing.Lines.Add(new LineShape(left, scale.Y(mark), right, scale.Y(mark), 1, Ink.Grid));
                drawing.Labels.Add(new LabelShape(right + textSize * 0.5f, scale.Y(mark), textSize * 0.85f, Percent(mark), Ink.QuietText, TextAlign.Left));
            }

            float step = count == 1 ? 0 : (right - left) / (count - 1);
            for (int l = 0; l < lines.Count; l++)
            {
                ChartLine line = lines[l];
                float legendY = gap + textSize * (2.6f + 1.5f * l);
                drawing.Lines.Add(new LineShape(left, legendY, left + textSize * 1.4f, legendY, 2.5f, line.Ink));
                drawing.Labels.Add(new LabelShape(left + textSize * 1.9f, legendY, textSize, line.Name + "  " + Percent(line.Values[count - 1]), Ink.Text, TextAlign.Left));
                for (int i = 1; i < count; i++)
                {
                    drawing.Lines.Add(new LineShape(left + step * (i - 1), scale.Y(line.Values[i - 1]), left + step * i, scale.Y(line.Values[i]), 2f, line.Ink));
                }
            }
            TimeLabels(drawing, count, i => labels[i], left, right, (right - left) / count, height - gap, textSize);
            return drawing;
        }

        private static void Header(Drawing drawing, string title, string period, IReadOnlyList<ChartCandle> candles, int first, float left, float top, float textSize)
        {
            double start = candles[first].Open, last = candles[candles.Count - 1].Close;
            double change = last - start;
            string sign = change >= 0 ? "\u25B2 +" : "\u25BC -";
            string text = sign + Math.Abs(change).ToString("0.00", CultureInfo.InvariantCulture) + " (" + Percent(Math.Abs(change) / start) + ") " + period;
            drawing.Labels.Add(new LabelShape(left, top + textSize * 0.5f, textSize, title, Ink.QuietText, TextAlign.Left));
            drawing.Labels.Add(new LabelShape(left, top + textSize * 2.2f, textSize * 1.9f, Price(last), Ink.Text, TextAlign.Left));
            drawing.Labels.Add(new LabelShape(left, top + textSize * 3.9f, textSize, text, change >= 0 ? Ink.Up : Ink.Down, TextAlign.Left));
            float x = drawing.Width - textSize;
            drawing.Labels.Add(new LabelShape(x, top + textSize * 2.2f, textSize * 0.9f, "EMA 9", Ink.FastAverage, TextAlign.Right));
            drawing.Labels.Add(new LabelShape(x, top + textSize * 3.6f, textSize * 0.9f, "SMA 20", Ink.SlowAverage, TextAlign.Right));
        }

        private static void Grid(Drawing drawing, Scale scale, float left, float right, float textSize)
        {
            foreach (double mark in Marks(scale))
            {
                drawing.Lines.Add(new LineShape(left, scale.Y(mark), right, scale.Y(mark), 1, Ink.Grid));
                drawing.Labels.Add(new LabelShape(right + textSize * 0.5f, scale.Y(mark), textSize * 0.85f, Price(mark), Ink.QuietText, TextAlign.Left));
            }
        }

        private static void Average(Drawing drawing, double?[] values, int first, float left, float slot, Scale scale, Ink ink)
        {
            for (int i = first + 1; i < values.Length; i++)
            {
                if (values[i - 1] == null || values[i] == null) continue;
                drawing.Lines.Add(new LineShape(left + slot * (i - first - 0.5f), scale.Y(values[i - 1]!.Value),
                    left + slot * (i - first + 0.5f), scale.Y(values[i]!.Value), 1.75f, ink));
            }
        }

        private static void Level(Drawing drawing, string name, double value, Scale scale, float left, float right, float textSize, float side)
        {
            float y = scale.Y(value);
            drawing.Lines.Add(new LineShape(left, y, right, y, 1.25f, Ink.Level, true));
            drawing.Labels.Add(new LabelShape(left, y + side * textSize * 0.75f, textSize * 0.85f, name + " " + Price(value), Ink.Level, TextAlign.Left, true));
        }

        private static void TimeLabels(Drawing drawing, int count, Func<int, string> label, float left, float right, float slot, float y, float textSize)
        {
            drawing.Labels.Add(new LabelShape(left, y, textSize * 0.85f, label(0), Ink.QuietText, TextAlign.Left));
            if (count > 2) drawing.Labels.Add(new LabelShape(left + slot * (count / 2 + 0.5f), y, textSize * 0.85f, label(count / 2), Ink.QuietText, TextAlign.Center));
            if (count > 1) drawing.Labels.Add(new LabelShape(right, y, textSize * 0.85f, label(count - 1), Ink.QuietText, TextAlign.Right));
        }

        private static Drawing Empty(string title, float width, float height, float textSize)
        {
            var drawing = new Drawing(width, height, title + ". No data yet.");
            drawing.Boxes.Add(new BoxShape(0, 0, width, height, Ink.Panel));
            drawing.Labels.Add(new LabelShape(width / 2, height / 2, textSize, "No data yet", Ink.QuietText, TextAlign.Center));
            return drawing;
        }

        private static string Describe(string title, string period, IReadOnlyList<ChartCandle> candles, int first, double? rsi, double? support, double? resistance)
        {
            ChartCandle start = candles[first], end = candles[candles.Count - 1];
            double low = double.MaxValue, high = double.MinValue;
            for (int i = first; i < candles.Count; i++)
            {
                low = Math.Min(low, candles[i].Low);
                high = Math.Max(high, candles[i].High);
            }
            double change = (end.Close - start.Open) / start.Open;
            string direction = change > 0 ? "up " : change < 0 ? "down " : "unchanged, ";
            string text = title + ", " + start.Label + " to " + end.Label + ". Last price " + Price(end.Close) + ", " + direction
                + Percent(Math.Abs(change)) + ", " + period + ". Low " + Price(low) + ", high " + Price(high) + ".";
            if (support != null) text += " Support near " + Price(support.Value) + ".";
            if (resistance != null) text += " Resistance near " + Price(resistance.Value) + ".";
            if (rsi != null) text += " RSI " + rsi.Value.ToString("0", CultureInfo.InvariantCulture) + ".";
            return text;
        }

        private static IEnumerable<double> Marks(Scale scale)
        {
            double rough = (scale.High - scale.Low) / 4;
            double size = Math.Pow(10, Math.Floor(Math.Log10(rough)));
            double step = rough / size >= 5 ? size * 5 : rough / size >= 2 ? size * 2 : size;
            for (double mark = Math.Ceiling(scale.Low / step) * step; mark <= scale.High + step * 1e-6; mark += step) yield return mark;
        }

        private static string Price(double value) => "$" + value.ToString("#,##0.00", CultureInfo.InvariantCulture);

        private static string Percent(double fraction)
        {
            string text = (fraction * 100).ToString("0.0", CultureInfo.InvariantCulture);
            return (text == "-0.0" ? "0.0" : text) + "%";
        }

        private static void RequireSize(float width, float height, float textSize)
        {
            if (!(width > 0) || !(height > 0) || !(textSize > 0)) throw new ArgumentOutOfRangeException(nameof(width), "A chart needs a positive size.");
        }

        private readonly struct Scale
        {
            public readonly double Low, High;
            public readonly float Top, Bottom;

            public Scale(double low, double high, float top, float bottom)
            {
                // A flat line still needs some height to be drawn in.
                double pad = Math.Max((high - low) * 0.05, Math.Max(Math.Abs(high) * 0.0005, 0.001));
                bool isIndex = low == 0 && high == 100;
                Low = isIndex ? low : low - pad;
                High = isIndex ? high : high + pad;
                Top = top;
                Bottom = bottom;
            }

            public float Y(double value) => (float)(Bottom - (value - Low) / (High - Low) * (Bottom - Top));
        }
    }
}
