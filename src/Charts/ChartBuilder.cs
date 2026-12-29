using System;
using System.Collections.Generic;
using System.Globalization;

namespace Tycoon.Charts
{
    public readonly struct ChartCandle
    {
        public readonly string Label;

        /// <summary>The exact time, for a finger that reads the chart.</summary>
        public readonly string When;

        /// <summary>When it began.</summary>
        public readonly string From;
        public readonly double Open, High, Low, Close, Volume;

        public ChartCandle(string label, double open, double high, double low, double close, double volume, string when = "", string from = "")
        {
            When = when.Length == 0 ? label : when;
            From = from.Length == 0 ? label : from;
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

    /// <summary>A line that a finger can read: the values, the exact time of each, and how to say them.</summary>
    public sealed class ReadableLine
    {
        /// <param name="moved">Says how far it is from one value to another, without the direction. Without it, that is not said.</param>
        public ReadableLine(IReadOnlyList<double> values, IReadOnlyList<string> when, Func<double, string> say, Func<double, double, string>? moved = null)
        {
            if (values.Count != when.Count) throw new ArgumentException("Every value needs its time.", nameof(when));
            Values = values;
            When = when;
            Say = say;
            Moved = moved ?? ((from, to) => "");
        }

        public IReadOnlyList<double> Values { get; }
        public IReadOnlyList<string> When { get; }
        public Func<double, string> Say { get; }
        public Func<double, double, string> Moved { get; }

        /// <summary>How far it is in percent.</summary>
        public static string InPercent(double from, double to) => ChartReader.Part(from, to);
    }

    /// <summary>Lays out charts for any size of screen. Text size is a setting, so larger system text works.</summary>
    public static class ChartBuilder
    {
        // A chart lower than the first and wider than the second, counted in text sizes, is drawn in its short form.
        private const float ShortChart = 32f, WideChart = 36f;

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
                busiest = Math.Max(busiest, candles[i].Volume);
            }
            KeepNear(ref low, ref high, first, slow, fast);

            var drawing = new Drawing(width, height, Describe(title, period, candles, first, rsi[rsi.Length - 1], support, resistance));
            float gap = textSize;
            float axis = textSize * 4.2f;
            float left = gap, right = width - axis;
            // A phone on its side has little height, so there the header is one line and volume stands behind the candles.
            bool isShort = height < textSize * ShortChart && width > textSize * WideChart;
            float headerBottom = gap + textSize * (isShort ? 1.8f : 5.4f);
            float bottom = height - gap - textSize * 1.4f;
            float body = bottom - headerBottom;
            float strengthTop = isShort ? bottom - textSize * 3f : headerBottom + body * 0.89f;
            float volumeBottom = isShort ? strengthTop - textSize * 1.6f : headerBottom + body * 0.82f;
            float volumeTop = isShort ? volumeBottom - textSize * 2.4f : headerBottom + body * 0.73f;
            var price = new Scale(low, high, headerBottom, isShort ? volumeBottom : headerBottom + body * 0.66f);
            var strength = new Scale(0, 100, strengthTop, bottom - textSize * 0.4f);

            drawing.Boxes.Add(new BoxShape(0, 0, width, height, Ink.Panel));
            Header(drawing, isShort ? "" : title, period, candles, first, left, gap, textSize);
            Grid(drawing, price, left, right, textSize);

            float slot = (right - left) / count;
            float bar = Math.Max(1f, slot * 0.62f);
            for (int i = first; i < candles.Count; i++)
            {
                ChartCandle candle = candles[i];
                float x = left + slot * (i - first + 0.5f);
                Bar(drawing, candle, x, bar, price, busiest, volumeBottom, volumeBottom - volumeTop);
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
            if (!isShort) drawing.Labels.Add(new LabelShape(left, volumeTop - textSize * 0.8f, textSize * 0.85f, "Volume", Ink.QuietText, TextAlign.Left));
            drawing.Labels.Add(new LabelShape(left, strength.Top - textSize * 0.8f, textSize * 0.85f, "RSI 14", Ink.QuietText, TextAlign.Left));
            TimeLabels(drawing, count, i => candles[first + i].Label, left, right, slot, height - gap, textSize);
            drawing.Moments = Read(candles, first, count, left, slot, price, headerBottom, bottom, textSize);
            float covered = isShort ? gap + textSize * 1.4f : headerBottom - textSize * 0.4f;
            drawing.Moments.Header = (over, reading) =>
            {
                over.Boxes.Add(new BoxShape(0, 0, width, covered, Ink.Panel));
                Header(over, isShort ? "" : reading.When, reading.Lines[0].Text, (isShort ? reading.When + ChartReader.Gap : "") + reading.Change, reading.ChangeInk, left, gap, textSize);
            };
            return drawing;
        }

        /// <summary>
        /// The everyday price chart: candles, one average, volume and the last price. It has no title, because the
        /// page around it already says what it shows.
        /// </summary>
        public static Drawing Simple(string title, string period, IReadOnlyList<ChartCandle> candles, int shown, float width, float height, float textSize)
        {
            RequireSize(width, height, textSize);
            int count = Math.Min(shown, candles.Count);
            if (count == 0) return Empty(title, width, height, textSize);
            int first = candles.Count - count;
            var closes = new double[candles.Count];
            double low = double.MaxValue, high = double.MinValue, busiest = 0;
            for (int i = 0; i < candles.Count; i++) closes[i] = candles[i].Close;
            double?[] average = Indicators.Sma(closes, 20);
            for (int i = first; i < candles.Count; i++)
            {
                low = Math.Min(low, candles[i].Low);
                high = Math.Max(high, candles[i].High);
                busiest = Math.Max(busiest, candles[i].Volume);
            }
            KeepNear(ref low, ref high, first, average);

            var drawing = new Drawing(width, height, Describe(title, period, candles, first, null, null, null));
            double last = closes[closes.Length - 1];
            float small = textSize * 0.85f, right = width - AxisWidth(textSize, low, high);
            float bottom = height - textSize * 2f;
            var price = new Scale(low, high, textSize * 0.6f, bottom * 0.78f);
            float lastY = price.Y(last);
            foreach (double mark in Marks(price))
            {
                drawing.Lines.Add(new LineShape(0, price.Y(mark), right, price.Y(mark), 1, Ink.Grid));
                if (Math.Abs(price.Y(mark) - lastY) > textSize * 1.5f)
                    drawing.Labels.Add(new LabelShape(right + textSize * 0.5f, price.Y(mark), small, Short(mark), Ink.QuietText, TextAlign.Left));
            }
            float slot = right / count, bar = Math.Max(1f, slot * 0.62f);
            for (int i = first; i < candles.Count; i++) Bar(drawing, candles[i], slot * (i - first + 0.5f), bar, price, busiest, bottom, bottom * 0.17f);
            Average(drawing, average, first, 0, slot, price, Ink.FastAverage);

            float tag = textSize * 1.6f;
            drawing.Boxes.Add(new BoxShape(right + 2, lastY - tag / 2, width - right - 2, tag, Ink.MainButton));
            drawing.Labels.Add(new LabelShape(right + 2 + (width - right - 2) / 2, lastY, small, Short(last), Ink.MainButtonText, TextAlign.Center));
            TimeLabels(drawing, count, i => candles[first + i].Label, 0, right, slot, height - textSize * 0.6f, textSize);
            drawing.Moments = Read(candles, first, count, 0, slot, price, price.Top, bottom, textSize);
            return drawing;
        }

        /// <summary>The price at the end of each candle, and how far it is from where the chart starts.</summary>
        private static Moments Read(IReadOnlyList<ChartCandle> candles, int first, int count, float left, float slot, Scale price, float top, float bottom, float textSize) =>
            new Moments(count, left + slot / 2, slot, top, bottom, textSize, i =>
            {
                ChartCandle candle = candles[first + i];
                double start = candles[first].Open, change = candle.Close - start;
                string moved = ChartReader.Part(start, candle.Close);
                return new Reading(candle.When, moved.Length == 0 ? "" : ChartReader.Moved(change, moved + " since " + candles[first].From), ChartReader.InkOf(change),
                    new ReadingLine(price.Y(candle.Close), Price(candle.Close), Ink.LineA));
            });

        private static void Bar(Drawing drawing, ChartCandle candle, float x, float bar, Scale price, double busiest, float volumeBottom, float volumeHeight)
        {
            Ink ink = candle.Close >= candle.Open ? Ink.UpCandle : Ink.DownCandle;
            float bodyTop = price.Y(Math.Max(candle.Open, candle.Close)), bodyBottom = price.Y(Math.Min(candle.Open, candle.Close));
            drawing.Lines.Add(new LineShape(x, price.Y(candle.High), x, bodyTop, 1.25f, ink));
            drawing.Lines.Add(new LineShape(x, bodyBottom, x, price.Y(candle.Low), 1.25f, ink));
            drawing.Boxes.Add(new BoxShape(x - bar / 2, bodyTop, bar, Math.Max(1.25f, bodyBottom - bodyTop), ink));
            if (busiest <= 0) return;
            float size = (float)(candle.Volume / busiest) * volumeHeight;
            drawing.Boxes.Add(new BoxShape(x - bar / 2, volumeBottom - size, bar, size, Ink.Volume));
        }

        /// <summary>One line of dollars over time, such as net worth.</summary>
        /// <param name="line">The exact times and amounts, for a finger that reads the chart.</param>
        public static Drawing Dollars(string title, IReadOnlyList<string> labels, ReadableLine line, float width, float height, float textSize)
        {
            IReadOnlyList<double> values = line.Values;
            RequireSize(width, height, textSize);
            if (values.Count != labels.Count) throw new ArgumentException("Every value needs a label.", nameof(labels));
            if (values.Count == 0) return Empty(title, width, height, textSize);
            (double low, double high) = Range(values);
            int count = values.Count;
            var drawing = new Drawing(width, height, title + ", " + labels[0] + " to " + labels[count - 1] + ". From " + Short(values[0]) + " to " + Short(values[count - 1])
                + ". Low " + Short(low) + ", high " + Short(high) + ".");
            float right = width - AxisWidth(textSize, low, high);
            var scale = new Scale(low, high, textSize * 0.6f, height - textSize * 2f);
            foreach (double mark in Marks(scale))
            {
                drawing.Lines.Add(new LineShape(0, scale.Y(mark), right, scale.Y(mark), 1, Ink.Grid));
                drawing.Labels.Add(new LabelShape(right + textSize * 0.5f, scale.Y(mark), textSize * 0.85f, Short(mark), Ink.QuietText, TextAlign.Left));
            }
            Plot(drawing, values, scale, right);
            TimeLabels(drawing, count, i => labels[i], 0, right, right / count, height - textSize * 0.6f, textSize);
            drawing.Moments = Read(line, scale, right, textSize);
            return drawing;
        }

        private static Moments Read(ReadableLine line, Scale scale, float width, float textSize)
        {
            int count = line.Values.Count;
            return new Moments(count, 0, count == 1 ? 0 : width / (count - 1), scale.Top, scale.Bottom, textSize, i =>
            {
                double change = line.Values[i] - line.Values[0];
                string moved = i == 0 ? "" : line.Moved(line.Values[0], line.Values[i]);
                return new Reading(line.When[i], moved.Length == 0 ? "" : ChartReader.Moved(change, moved + " since " + line.When[0]), ChartReader.InkOf(change),
                    new ReadingLine(scale.Y(line.Values[i]), line.Say(line.Values[i]), Ink.LineA));
            });
        }

        /// <summary>A small line with no marks, shown under a big figure that already gives the numbers.</summary>
        /// <param name="textSize">How large the words are when a finger reads it.</param>
        public static Drawing Spark(string summary, ReadableLine line, float width, float height, float textSize)
        {
            IReadOnlyList<double> values = line.Values;
            RequireSize(width, height, textSize);
            var drawing = new Drawing(width, height, summary);
            if (values.Count < 2) return drawing;
            (double low, double high) = Range(values);
            var scale = new Scale(low, high, 2, height - 2);
            Plot(drawing, values, scale, width - 1);
            drawing.Moments = Read(line, scale, width - 1, textSize);
            drawing.Moments.InOneLine = true;
            return drawing;
        }

        private static (double Low, double High) Range(IReadOnlyList<double> values)
        {
            double low = double.MaxValue, high = double.MinValue;
            foreach (double value in values)
            {
                low = Math.Min(low, value);
                high = Math.Max(high, value);
            }
            return (low, high);
        }

        private static void Plot(Drawing drawing, IReadOnlyList<double> values, Scale scale, float width)
        {
            float step = values.Count == 1 ? 0 : width / (values.Count - 1);
            for (int i = 1; i < values.Count; i++)
                drawing.Lines.Add(new LineShape(step * (i - 1), scale.Y(values[i - 1]), step * i, scale.Y(values[i]), 2f, Ink.LineA));
        }

        // Room for the longest price label. A letter is a little over half as wide as it is tall.
        private static float AxisWidth(float textSize, double low, double high) =>
            textSize * (1f + 0.52f * Math.Max(Short(low).Length, Short(high).Length));

        /// <summary>Dollars in as few letters as stay exact enough for a chart, such as $187.42 or $1.28M.</summary>
        private static string Short(double value)
        {
            double size = Math.Abs(value);
            string text = size >= 1e12 ? (size / 1e12).ToString("0.00", CultureInfo.InvariantCulture) + "T"
                : size >= 1e9 ? (size / 1e9).ToString("0.00", CultureInfo.InvariantCulture) + "B"
                : size >= 1e6 ? (size / 1e6).ToString("0.00", CultureInfo.InvariantCulture) + "M"
                : size >= 1000 ? size.ToString("N0", CultureInfo.InvariantCulture) : size.ToString("0.00", CultureInfo.InvariantCulture);
            return (value < 0 ? "-$" : "$") + text;
        }

        /// <summary>One to three lines over time, such as inflation against the base rate. Values are fractions: 0.04 is 4%.</summary>
        /// <param name="when">The exact times, for a finger that reads the chart. The labels if left out.</param>
        public static Drawing Percentages(string title, IReadOnlyList<string> labels, IReadOnlyList<ChartLine> lines, float width, float height, float textSize, IReadOnlyList<string>? when = null)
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

            float step = count == 1 ? 0 : (right - left) / (count - 1), headerBottom = scale.Top - textSize * 0.4f;
            void Legend(Drawing on, int l, string words)
            {
                float y = gap + textSize * (2.6f + 1.5f * l);
                on.Boxes.Add(new BoxShape(left, y - 1.25f, textSize * 1.4f, 2.5f, lines[l].Ink));
                on.Labels.Add(new LabelShape(left + textSize * 1.9f, y, textSize, words, Ink.Text, TextAlign.Left));
            }
            for (int l = 0; l < lines.Count; l++)
            {
                ChartLine line = lines[l];
                Legend(drawing, l, line.Name + "  " + Percent(line.Values[count - 1]));
                for (int i = 1; i < count; i++)
                {
                    drawing.Lines.Add(new LineShape(left + step * (i - 1), scale.Y(line.Values[i - 1]), left + step * i, scale.Y(line.Values[i]), 2f, line.Ink));
                }
            }
            TimeLabels(drawing, count, i => labels[i], left, right, (right - left) / count, height - gap, textSize);
            drawing.Moments = new Moments(count, left, step, scale.Top, scale.Bottom, textSize, i =>
            {
                var said = new ReadingLine[lines.Count];
                for (int l = 0; l < said.Length; l++) said[l] = new ReadingLine(scale.Y(lines[l].Values[i]), lines[l].Name + "  " + Percent(lines[l].Values[i]), lines[l].Ink);
                return new Reading(when == null ? labels[i] : when[i], "", Ink.QuietText, said);
            })
            {
                Header = (over, reading) =>
                {
                    over.Boxes.Add(new BoxShape(0, 0, width, headerBottom, Ink.Panel));
                    over.Labels.Add(new LabelShape(left, gap + textSize * 0.6f, textSize * 1.25f, reading.When, Ink.Text, TextAlign.Left));
                    for (int l = 0; l < reading.Lines.Count; l++) Legend(over, l, reading.Lines[l].Text);
                },
            };
            return drawing;
        }

        private static void Header(Drawing drawing, string title, string period, IReadOnlyList<ChartCandle> candles, int first, float left, float top, float textSize)
        {
            double start = candles[first].Open, last = candles[candles.Count - 1].Close;
            double change = last - start;
            string sign = change >= 0 ? "\u25B2 +" : "\u25BC -";
            string text = sign + Math.Abs(change).ToString("0.00", CultureInfo.InvariantCulture) + " (" + Percent(Math.Abs(change) / start) + ") " + period;
            Header(drawing, title, Price(last), text, change >= 0 ? Ink.Up : Ink.Down, left, top, textSize);
        }

        private static void Header(Drawing drawing, string title, string figure, string text, Ink ink, float left, float top, float textSize)
        {
            float x = drawing.Width - textSize;
            if (title.Length == 0)
            {
                // One line. The page above already gives the name.
                drawing.Labels.Add(new LabelShape(left, top + textSize * 0.4f, textSize * 1.4f, figure, Ink.Text, TextAlign.Left));
                drawing.Labels.Add(new LabelShape(left + textSize * (1f + 0.85f * figure.Length), top + textSize * 0.4f, textSize, text, ink, TextAlign.Left));
                drawing.Labels.Add(new LabelShape(x, top + textSize * 0.4f, textSize * 0.9f, "SMA 20", Ink.SlowAverage, TextAlign.Right));
                drawing.Labels.Add(new LabelShape(x - textSize * 5f, top + textSize * 0.4f, textSize * 0.9f, "EMA 9", Ink.FastAverage, TextAlign.Right));
                return;
            }
            drawing.Labels.Add(new LabelShape(left, top + textSize * 0.5f, textSize, title, Ink.QuietText, TextAlign.Left));
            drawing.Labels.Add(new LabelShape(left, top + textSize * 2.2f, textSize * 1.9f, figure, Ink.Text, TextAlign.Left));
            drawing.Labels.Add(new LabelShape(left, top + textSize * 3.9f, textSize, text, ink, TextAlign.Left));
            drawing.Labels.Add(new LabelShape(x, top + textSize * 2.2f, textSize * 0.9f, "EMA 9", Ink.FastAverage, TextAlign.Right));
            drawing.Labels.Add(new LabelShape(x, top + textSize * 3.6f, textSize * 0.9f, "SMA 20", Ink.SlowAverage, TextAlign.Right));
        }

        private static void Grid(Drawing drawing, Scale scale, float left, float right, float textSize)
        {
            foreach (double mark in Marks(scale))
            {
                drawing.Lines.Add(new LineShape(left, scale.Y(mark), right, scale.Y(mark), 1, Ink.Grid));
                drawing.Labels.Add(new LabelShape(right + textSize * 0.5f, scale.Y(mark), textSize * 0.85f, Short(mark), Ink.QuietText, TextAlign.Left));
            }
        }

        /// <summary>
        /// Makes room for averages close to the candles and leaves out the rest. After a crash an average starts far
        /// above, and showing all of it would press the candles flat.
        /// </summary>
        private static void KeepNear(ref double low, ref double high, int first, params double?[][] averages)
        {
            double room = (high - low) / 4, lowest = low - room, highest = high + room;
            foreach (double?[] average in averages)
            {
                for (int i = first; i < average.Length; i++)
                {
                    if (!(average[i] is double value)) continue;
                    if (value < lowest || value > highest)
                    {
                        average[i] = null;
                        continue;
                    }
                    low = Math.Min(low, value);
                    high = Math.Max(high, value);
                }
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
