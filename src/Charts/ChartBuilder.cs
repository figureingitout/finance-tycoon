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

        /// <summary>True for a candle shorter than a day, and for the first of those on its day.</summary>
        public readonly bool IsWithinDay, StartsDay;

        public ChartCandle(string label, double open, double high, double low, double close, double volume, string when = "", string from = "", bool isWithinDay = false, bool startsDay = false)
        {
            IsWithinDay = isWithinDay;
            StartsDay = startsDay;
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

    /// <summary>A price that matters to the player, such as what they paid on average.</summary>
    public readonly struct PriceMark
    {
        public readonly string Name;
        public readonly double Price;

        /// <summary>True while the player is winning there.</summary>
        public readonly bool IsGain;

        public PriceMark(string name, double price, bool isGain)
        {
            Name = name;
            Price = price;
            IsGain = isGain;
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

    /// <summary>Which candles of a chart can be seen after it was slid to a side.</summary>
    internal readonly struct ChartWindow
    {
        /// <summary>How far the newest candle can go: to the middle of the chart.</summary>
        public const float MostRoom = 0.5f;
        private readonly float _start, _left, _slot;

        /// <param name="first">The first candle of a chart that was not slid. Earlier ones are there to slide back to.</param>
        /// <param name="slid">How far it was slid, as a part of the width of the candles. Above zero there is room to the right of the newest candle, below zero it goes back in time.</param>
        public ChartWindow(int candles, int first, float left, float right, float slid)
        {
            int count = candles - first;
            _left = left;
            _slot = (right - left) / count;
            Most = MostRoom;
            Least = -(float)first / count;
            Slid = Math.Max(Least, Math.Min(Most, slid));
            _start = first + Slid * count;

            // Only candles whose middle is on the chart are drawn. The little extra keeps the first and the last one of a chart that stands still.
            From = Math.Max(0, (int)Math.Ceiling(_start - 0.501f));
            To = Math.Min(candles - 1, (int)Math.Floor(_start + count - 0.499f));
        }

        /// <summary>The first and the last candle that can be seen.</summary>
        public int From { get; }
        public int To { get; }
        public int Count => To - From + 1;
        public float Least { get; }
        public float Most { get; }
        public float Slid { get; }

        /// <summary>The middle of a candle.</summary>
        public float X(int candle) => _left + _slot * (candle - _start + 0.5f);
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

        /// <summary>The large chart: candles with the player's tools over them, and only volume at the bottom.</summary>
        /// <param name="period">What the shown change covers, such as "past day".</param>
        /// <param name="study">The candles with what the tools say about them. Candles before its first one only feed the tools.</param>
        /// <param name="said">What the tools say in words, for someone who listens to the chart.</param>
        /// <param name="bare">True for only the chart, on the background: the names of the lines and the price stand elsewhere, and a finger does not read it.</param>
        /// <param name="slid">How far it was slid to a side, as a part of the width of the candles. Above zero there is room to the right of the newest candle, below zero it goes back in time.</param>
        public static Drawing Candles(string title, string period, ChartStudy study, float width, float height, float textSize, string said = "", bool bare = false, PriceMark? own = null, float slid = 0)
        {
            RequireSize(width, height, textSize);
            IReadOnlyList<ChartCandle> candles = study.Candles;
            int first = study.First, count = candles.Count - first;
            if (count <= 0) return Empty(title, width, height, textSize);

            // The prices on the axis decide how wide it is, which decides where the candles stand, but never which ones can be seen.
            ChartWindow window = new ChartWindow(candles.Count, first, 0, 1, slid);
            double low = double.MaxValue, high = double.MinValue, busiest = 0;
            for (int i = window.From; i <= window.To; i++)
            {
                low = Math.Min(low, candles[i].Low);
                high = Math.Max(high, candles[i].High);
                busiest = Math.Max(busiest, candles[i].Volume);
            }
            double?[] none = Array.Empty<double?>(), top = none, middle = none, floor = none;
            if (study.Channel is PriceChannel channel)
            {
                top = Straight(candles.Count, channel, channel.Half);
                middle = Straight(candles.Count, channel, 0);
                floor = Straight(candles.Count, channel, -channel.Half);
            }
            double?[][] lines =
            {
                Copy(study.LowerBand), Copy(study.UpperBand), top, middle, floor, Copy(study.Vwap),
                Copy(study.Average(ChartTool.ThirdAverage)), Copy(study.Average(ChartTool.SecondAverage)), Copy(study.Average(ChartTool.FirstAverage)),
            };
            KeepNear(ref low, ref high, window.From, window.To, lines);
            KeepNear(ref low, ref high, own);

            var drawing = new Drawing(width, height, Describe(title, period, candles, first, study.Support, study.Resistance) + (said.Length > 0 ? " " + said : "") + Describe(own));
            float gap = textSize, small = textSize * 0.85f;
            float left = gap, right = width - AxisWidth(textSize, low, high) - textSize * 0.4f;
            window = new ChartWindow(candles.Count, first, left, right, slid);

            // A phone on its side has little height, so there the header is one line.
            bool isShort = height < textSize * ShortChart && width > textSize * WideChart;
            float legendTop = gap + textSize * (isShort ? 1.7f : 5.3f);
            Legend(null, study, candles.Count - 1, left, width - gap, legendTop, textSize, out float headerBottom);
            if (bare) headerBottom = gap * 0.6f;
            float bottom = height - gap - textSize * 1.4f, body = bottom - headerBottom;
            bool hasVolume = busiest > 0;
            float volumeTop = hasVolume ? bottom - Math.Max(body * 0.17f, Math.Min(body * 0.3f, textSize * 3.2f)) : bottom;
            var price = new Scale(low, high, headerBottom, hasVolume ? volumeTop - textSize * (bare ? 0.6f : 1.4f) : bottom);

            drawing.Boxes.Add(new BoxShape(0, 0, width, height, bare ? Ink.Background : Ink.Panel));
            if (!bare)
            {
                Header(drawing, isShort ? "" : title, period, candles, first, left, gap, textSize);
                Legend(drawing, study, candles.Count - 1, left, width - gap, legendTop, textSize, out _);
            }

            double last = candles[candles.Count - 1].Close;
            float lastY = last < price.Low || last > price.High ? OffTheChart : price.Y(last), slot = (right - left) / count, bar = Math.Max(1f, slot * 0.62f), ownY = TagY(own, price, lastY, textSize);
            foreach (double mark in Marks(price))
            {
                drawing.Lines.Add(new LineShape(left, price.Y(mark), right, price.Y(mark), 1, Ink.Grid));
                if (Math.Abs(price.Y(mark) - lastY) > textSize * 1.5f && Math.Abs(price.Y(mark) - ownY) > textSize * 1.5f)
                    drawing.Labels.Add(new LabelShape(right + textSize * 0.5f, price.Y(mark), small, Short(mark), Ink.QuietText, TextAlign.Left));
            }
            for (int i = window.From; i <= Math.Min(window.To, study.LowerBand.Length - 1); i++)
            {
                // A band can leave the chart for a while. The space between them is still filled up to the edge.
                if (!(study.LowerBand[i] is double from) || !(study.UpperBand[i] is double to)) continue;
                float upper = Math.Max(price.Top, price.Y(to)), lower = Math.Min(price.Bottom, price.Y(from));
                float start = Math.Max(left, window.X(i) - slot / 2), end = Math.Min(right, window.X(i) + slot / 2);
                if (lower > upper) drawing.Boxes.Add(new BoxShape(start, upper, end - start, lower - upper, Ink.BandFill));
            }
            for (int i = window.From; i <= window.To; i++) Bar(drawing, candles[i], window.X(i), bar, price, busiest, bottom, bottom - volumeTop);

            for (int i = 0; i < 2; i++) Average(drawing, lines[i], window, price, Ink.Level, 1.25f);
            for (int i = 2; i < 5; i++) Through(drawing, lines[i], window, price, Ink.Gold, i == 3);
            Average(drawing, lines[5], window, price, Ink.Teal);
            for (int i = 6; i < 9; i++) Average(drawing, lines[i], window, price, ChartTools.InkOf((ChartTool)(8 - i)));
            if (study.Support != null) Level(drawing, "Support", study.Support.Value, price, left, right, textSize, 1f);
            if (study.Resistance != null) Level(drawing, "Resistance", study.Resistance.Value, price, left, right, textSize, -1f);
            if (hasVolume)
            {
                // The bars and their average share one scale, which the tallest bar fills.
                Average(drawing, study.VolumeAverage, window, new Scale(0, busiest, volumeTop, bottom, true), Ink.QuietText, 1.25f);
                if (!bare) drawing.Labels.Add(new LabelShape(left, volumeTop - textSize * 0.7f, small, study.VolumeAverage.Length > 0 ? "Volume, with its average" : "Volume", Ink.QuietText, TextAlign.Left));
            }
            foreach (ChartSign sign in study.Signs)
                if (sign.Index >= window.From && sign.Index <= window.To) Sign(drawing, study, sign, window.X(sign.Index), price, textSize);
            Mark(drawing, own, price, left, right, right + textSize * 0.2f, width, ownY, textSize);

            float tag = textSize * 1.6f, tagLeft = right + textSize * 0.2f;
            if (lastY != OffTheChart)
            {
                drawing.Boxes.Add(new BoxShape(tagLeft, lastY - tag / 2, width - tagLeft, tag, Ink.MainButton));
                drawing.Labels.Add(new LabelShape(tagLeft + (width - tagLeft) / 2, lastY, small, Short(last), Ink.MainButtonText, TextAlign.Center));
            }
            TimeLabels(drawing, candles, window, left, right, height - gap, textSize);
            drawing.Slides = new Slides(right - left, window.Slid, window.Least, window.Most);
            if (bare) return drawing;
            drawing.Moments = Read(candles, window, slot, price, headerBottom, bottom, textSize);
            drawing.Moments.Header = (over, reading) =>
            {
                over.Boxes.Add(new BoxShape(0, 0, width, headerBottom - textSize * 0.2f, Ink.Panel));
                Header(over, isShort ? "" : reading.When, reading.Lines[0].Text, (isShort ? reading.When + ChartReader.Gap : "") + reading.Change, reading.ChangeInk, left, gap, textSize);
                Legend(over, study, window.From + reading.Index, left, width - gap, legendTop, textSize, out _);
            };
            return drawing;
        }

        /// <summary>The names of the tools in their colors, each with its value at one candle. As many lines as they need.</summary>
        /// <param name="drawing">Null to find out only how much room it takes.</param>
        private static void Legend(Drawing? drawing, ChartStudy study, int index, float left, float right, float top, float textSize, out float bottom)
        {
            float size = textSize * 0.88f, x = left, y = top;
            bool any = false;
            for (var tool = ChartTool.FirstAverage; tool <= ChartTool.Channel; tool++)
            {
                if (!study.Tools.Shows(tool)) continue;

                // The room is that of the widest value, so nothing moves under a finger.
                string name = study.Tools.ShortName(tool);
                float room = ChartReader.Wide(name + " " + (tool == ChartTool.Bands || tool == ChartTool.Channel ? "" : Short(study.Closes[study.Closes.Length - 1])), size);
                if (any && x + room > right)
                {
                    x = left;
                    y += size * 1.45f;
                }
                string value = tool == ChartTool.Vwap ? ValueAt(study.Vwap, index) : ChartTools.IsAverage(tool) ? ValueAt(study.Average(tool), index) : "";
                drawing?.Labels.Add(new LabelShape(x, y + size * 0.6f, size, value.Length > 0 ? name + " " + value : name, ChartTools.InkOf(tool), TextAlign.Left));
                x += room + textSize;
                any = true;
            }
            bottom = any ? y + size * 2f : top + textSize * 0.3f;
        }

        private static string ValueAt(double?[] values, int index) => values[index] is double value ? Short(value) : "";

        /// <summary>One straight stroke along values that lie on a line.</summary>
        private static void Through(Drawing drawing, double?[] values, ChartWindow window, Scale scale, Ink ink, bool dashed)
        {
            int from = window.From, to = Math.Min(window.To, values.Length - 1);
            while (from < to && values[from] == null) from++;
            while (to > from && values[to] == null) to--;
            if (from >= to) return;
            drawing.Lines.Add(new LineShape(window.X(from), scale.Y(values[from]!.Value), window.X(to), scale.Y(values[to]!.Value), 1.25f, ink, dashed));
        }

        private static double?[] Copy(double?[] values) => (double?[])values.Clone();

        private static double?[] Straight(int count, PriceChannel channel, double away)
        {
            var line = new double?[count];
            for (int i = channel.First; i < count; i++) line[i] = channel.At(i) + away;
            return line;
        }

        /// <summary>An arrow where the averages cross, and a ring where the price reaches a band.</summary>
        private static void Sign(Drawing drawing, ChartStudy study, ChartSign sign, float x, Scale price, float textSize)
        {
            bool isUp = sign.Kind == SignKind.CrossUp, isCross = isUp || sign.Kind == SignKind.CrossDown;
            ChartCandle candle = study.Candles[sign.Index];
            if (isCross)
            {
                double at = isUp ? candle.Low : candle.High;
                float y = Math.Max(price.Top + textSize * 0.6f, Math.Min(price.Bottom - textSize * 0.6f, price.Y(at) + (isUp ? textSize : -textSize)));
                drawing.Labels.Add(new LabelShape(x, y, textSize * 1.15f, isUp ? "\u25B2" : "\u25BC", isUp ? Ink.Up : Ink.Down, TextAlign.Center));
                return;
            }
            double?[] band = sign.Kind == SignKind.LowerBand ? study.LowerBand : study.UpperBand;
            float line = price.Y(band[sign.Index]!.Value), rim = textSize * 0.3f, inside = rim - 1.5f;
            if (line < price.Top || line > price.Bottom) return;
            drawing.Boxes.Add(new BoxShape(x - rim, line - rim, rim * 2, rim * 2, Ink.Text, rim));
            drawing.Boxes.Add(new BoxShape(x - inside, line - inside, inside * 2, inside * 2, Ink.Panel, inside));
        }

        /// <summary>
        /// The everyday price chart: candles, one average, volume and the last price. It has no title, because the
        /// page around it already says what it shows.
        /// </summary>
        public static Drawing Simple(string title, string period, IReadOnlyList<ChartCandle> candles, int shown, float width, float height, float textSize, PriceMark? own = null, float slid = 0)
        {
            RequireSize(width, height, textSize);
            int count = Math.Min(shown, candles.Count);
            if (count == 0) return Empty(title, width, height, textSize);
            int first = candles.Count - count;
            var closes = new double[candles.Count];
            double low = double.MaxValue, high = double.MinValue, busiest = 0;
            for (int i = 0; i < candles.Count; i++) closes[i] = candles[i].Close;
            double?[] average = Indicators.Sma(closes, 20);
            ChartWindow window = new ChartWindow(candles.Count, first, 0, 1, slid);
            for (int i = window.From; i <= window.To; i++)
            {
                low = Math.Min(low, candles[i].Low);
                high = Math.Max(high, candles[i].High);
                busiest = Math.Max(busiest, candles[i].Volume);
            }
            KeepNear(ref low, ref high, window.From, window.To, average);
            KeepNear(ref low, ref high, own);

            var drawing = new Drawing(width, height, Describe(title, period, candles, first, null, null) + Describe(own));
            double last = closes[closes.Length - 1];
            float small = textSize * 0.85f, right = width - AxisWidth(textSize, low, high);
            window = new ChartWindow(candles.Count, first, 0, right, slid);
            float bottom = height - textSize * 2f;
            var price = new Scale(low, high, textSize * 0.6f, bottom * 0.78f);
            float lastY = last < price.Low || last > price.High ? OffTheChart : price.Y(last), ownY = TagY(own, price, lastY, textSize);
            foreach (double mark in Marks(price))
            {
                drawing.Lines.Add(new LineShape(0, price.Y(mark), right, price.Y(mark), 1, Ink.Grid));
                if (Math.Abs(price.Y(mark) - lastY) > textSize * 1.5f && Math.Abs(price.Y(mark) - ownY) > textSize * 1.5f)
                    drawing.Labels.Add(new LabelShape(right + textSize * 0.5f, price.Y(mark), small, Short(mark), Ink.QuietText, TextAlign.Left));
            }
            float slot = right / count, bar = Math.Max(1f, slot * 0.62f);
            for (int i = window.From; i <= window.To; i++) Bar(drawing, candles[i], window.X(i), bar, price, busiest, bottom, bottom * 0.17f);
            Average(drawing, average, window, price, Ink.FastAverage);
            Mark(drawing, own, price, 0, right, right + 2, width, ownY, textSize);

            float tag = textSize * 1.6f;
            if (lastY != OffTheChart)
            {
                drawing.Boxes.Add(new BoxShape(right + 2, lastY - tag / 2, width - right - 2, tag, Ink.MainButton));
                drawing.Labels.Add(new LabelShape(right + 2 + (width - right - 2) / 2, lastY, small, Short(last), Ink.MainButtonText, TextAlign.Center));
            }
            TimeLabels(drawing, candles, window, 0, right, height - textSize * 0.6f, textSize);
            drawing.Slides = new Slides(right, window.Slid, window.Least, window.Most);
            drawing.Moments = Read(candles, window, slot, price, price.Top, bottom, textSize);
            return drawing;
        }

        /// <summary>The price at the end of each candle, and how far it is from where the chart starts.</summary>
        private static Moments Read(IReadOnlyList<ChartCandle> candles, ChartWindow window, float slot, Scale price, float top, float bottom, float textSize) =>
            new Moments(window.Count, window.X(window.From), slot, top, bottom, textSize, i =>
            {
                ChartCandle candle = candles[window.From + i];
                double start = candles[window.From].Open, change = candle.Close - start;
                string moved = ChartReader.Part(start, candle.Close);
                return new Reading(candle.When, moved.Length == 0 ? "" : ChartReader.Moved(change, moved + " since " + candles[window.From].From), ChartReader.InkOf(change),
                    new ReadingLine(price.Y(candle.Close), Price(candle.Close), Ink.LineA)) { Index = i };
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
            drawing.Boxes.Add(new BoxShape(x - bar / 2, volumeBottom - size, bar, size, candle.Close >= candle.Open ? Ink.UpVolume : Ink.DownVolume));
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

        /// <summary>What a trade brings at each price a share could have: green above nothing, red below, with today's price marked.</summary>
        /// <param name="line">The results, and for each one the price it is for.</param>
        /// <param name="now">Where today's price lies, from 0 at the first price to 1 at the last.</param>
        public static Drawing Results(string title, ReadableLine line, double now, float width, float height, float textSize)
        {
            RequireSize(width, height, textSize);
            IReadOnlyList<double> values = line.Values;
            int count = values.Count;
            if (count < 2) return Empty(title, width, height, textSize);
            (double low, double high) = Range(values);
            low = Math.Min(low, 0);
            high = Math.Max(high, 0);
            var drawing = new Drawing(width, height, title + ". " + line.Say(values[0]) + " at " + line.When[0] + ", " + line.Say(values[count - 1]) + " at " + line.When[count - 1] + ".");
            float right = width - AxisWidth(textSize, low, high), step = right / (count - 1);
            var scale = new Scale(low, high, textSize * 0.6f, height - textSize * 2f);
            float zero = scale.Y(0);
            foreach (double mark in Marks(scale))
            {
                drawing.Lines.Add(new LineShape(0, scale.Y(mark), right, scale.Y(mark), 1, Ink.Grid));
                if (Math.Abs(scale.Y(mark) - zero) > textSize * 1.2f) drawing.Labels.Add(new LabelShape(right + textSize * 0.5f, scale.Y(mark), textSize * 0.85f, Short(mark), Ink.QuietText, TextAlign.Left));
            }
            drawing.Lines.Add(new LineShape(0, zero, right, zero, 1.5f, Ink.QuietText));
            drawing.Labels.Add(new LabelShape(right + textSize * 0.5f, zero, textSize * 0.85f, "$0", Ink.Text, TextAlign.Left));
            for (int i = 1; i < count; i++)
            {
                float fromX = step * (i - 1), toX = step * i, fromY = scale.Y(values[i - 1]), toY = scale.Y(values[i]);
                bool up = values[i - 1] > 0, stays = up == values[i] > 0;
                if (stays)
                {
                    drawing.Lines.Add(new LineShape(fromX, fromY, toX, toY, 2.5f, up ? Ink.Up : Ink.Down));
                    continue;
                }
                float meets = fromX + step * (float)(values[i - 1] / (values[i - 1] - values[i]));
                drawing.Lines.Add(new LineShape(fromX, fromY, meets, zero, 2.5f, up ? Ink.Up : Ink.Down));
                drawing.Lines.Add(new LineShape(meets, zero, toX, toY, 2.5f, up ? Ink.Down : Ink.Up));
            }
            float today = right * (float)Math.Max(0, Math.Min(1, now)), edge = textSize * 2.5f;
            drawing.Lines.Add(new LineShape(today, scale.Top, today, scale.Bottom, 1.25f, Ink.Level));
            float words = height - textSize * 0.6f;
            drawing.Labels.Add(new LabelShape(Math.Max(edge, Math.Min(right - edge, today)), words, textSize * 0.85f, "Now", Ink.Text, TextAlign.Center));
            if (today > textSize * 8) drawing.Labels.Add(new LabelShape(0, words, textSize * 0.85f, line.When[0], Ink.QuietText, TextAlign.Left));
            if (today < right - textSize * 8) drawing.Labels.Add(new LabelShape(right, words, textSize * 0.85f, line.When[count - 1], Ink.QuietText, TextAlign.Right));
            drawing.Moments = new Moments(count, 0, step, scale.Top, scale.Bottom, textSize, i =>
                new Reading("At " + line.When[i], "", ChartReader.InkOf(values[i]), new ReadingLine(scale.Y(values[i]), line.Say(values[i]), values[i] >= 0 ? Ink.Up : Ink.Down)));
            return drawing;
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

        /// <summary>Below this, a price is written with the four figures that count instead of hundredths of a cent.</summary>
        public const double Tiny = 0.1;

        /// <summary>A tiny price with the four figures that count, such as 0.00002145.</summary>
        public static string TinyWords(double value)
        {
            int digits = 4;
            for (double part = Math.Abs(value); part > 0 && part < 0.1 && digits < 16; part *= 10) digits++;
            return value.ToString("0." + new string('0', 2) + new string('#', digits - 2), CultureInfo.InvariantCulture);
        }

        // Room for the longest price label. A letter is a little over half as wide as it is tall.
        private static float AxisWidth(float textSize, double low, double high) =>
            textSize * (1f + 0.52f * Math.Max(low > 0 && low < Tiny ? 1 + TinyWords(low * 1.0001).Length : low < 1 ? "$0.0532".Length : 0, Math.Max(Short(low).Length, Short(high).Length)));

        /// <summary>Dollars in as few letters as stay exact enough for a chart, such as $187.42 or $1.28M. Prices below a dollar move in hundredths of a cent.</summary>
        private static string Short(double value)
        {
            double size = Math.Abs(value);
            string text = size >= 1e12 ? (size / 1e12).ToString("0.00", CultureInfo.InvariantCulture) + "T"
                : size >= 1e9 ? (size / 1e9).ToString("0.00", CultureInfo.InvariantCulture) + "B"
                : size >= 1e6 ? (size / 1e6).ToString("0.00", CultureInfo.InvariantCulture) + "M"
                : size > 0 && size < Tiny ? TinyWords(size) : size >= 1000 ? size.ToString("N0", CultureInfo.InvariantCulture) : size.ToString(size < 1 ? "0.00##" : "0.00", CultureInfo.InvariantCulture);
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
            string text = sign + (start > 0 && start < Tiny ? TinyWords(Math.Abs(change)) : Math.Abs(change).ToString(start > 0 && start < 1 ? "0.00##" : "N2", CultureInfo.InvariantCulture)) + " (" + Percent(Math.Abs(change) / start) + ") " + period;
            Header(drawing, title, Price(last), text, change >= 0 ? Ink.Up : Ink.Down, left, top, textSize);
        }

        private static void Header(Drawing drawing, string title, string figure, string text, Ink ink, float left, float top, float textSize)
        {
            if (title.Length == 0)
            {
                // One line. The page above already gives the name.
                drawing.Labels.Add(new LabelShape(left, top + textSize * 0.4f, textSize * 1.4f, figure, Ink.Text, TextAlign.Left));
                drawing.Labels.Add(new LabelShape(left + textSize * (1f + 0.85f * figure.Length), top + textSize * 0.4f, textSize, text, ink, TextAlign.Left));
                return;
            }
            drawing.Labels.Add(new LabelShape(left, top + textSize * 0.5f, textSize, title, Ink.QuietText, TextAlign.Left));
            drawing.Labels.Add(new LabelShape(left, top + textSize * 2.2f, textSize * 1.9f, figure, Ink.Text, TextAlign.Left));
            drawing.Labels.Add(new LabelShape(left, top + textSize * 3.9f, textSize, text, ink, TextAlign.Left));
        }

        /// <summary>
        /// Makes room for averages close to the candles and leaves out the rest. After a crash an average starts far
        /// above, and showing all of it would press the candles flat.
        /// </summary>
        private static void KeepNear(ref double low, ref double high, int from, int to, params double?[][] averages)
        {
            double room = (high - low) / 4, lowest = low - room, highest = high + room;
            foreach (double?[] average in averages)
            {
                for (int i = from; i <= Math.Min(to, average.Length - 1); i++)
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

        /// <summary>Makes room for the player's own price, unless that would squeeze the candles.</summary>
        private static void KeepNear(ref double low, ref double high, PriceMark? own)
        {
            if (!(own is PriceMark mark)) return;
            double room = Math.Max((high - low) * 0.7, high * 0.002);
            if (mark.Price < low - room || mark.Price > high + room) return;
            low = Math.Min(low, mark.Price);
            high = Math.Max(high, mark.Price);
        }

        private const float TagHeight = 1.6f;

        /// <summary>Where a price stands that is above or below everything that can be seen.</summary>
        private const float OffTheChart = float.MinValue / 4;

        /// <summary>Where the player's own price stands beside the chart: next to the last price, never over it. Far away without one on the chart.</summary>
        private static float TagY(PriceMark? own, Scale price, float lastY, float textSize)
        {
            if (!(own is PriceMark mark) || mark.Price < price.Low || mark.Price > price.High) return OffTheChart;
            float y = price.Y(mark.Price), tag = textSize * TagHeight;
            if (Math.Abs(y - lastY) >= tag) return y;
            bool above = y < lastY || (y == lastY && lastY - tag >= price.Top);
            if (above && lastY - tag * 1.5f < 0) above = false;
            return lastY + (above ? -tag : tag);
        }

        /// <summary>A dashed line at the player's own price, with the figure beside it. If the price is outside the chart, words at that edge say where.</summary>
        private static void Mark(Drawing drawing, PriceMark? own, Scale price, float left, float right, float tagLeft, float width, float tagY, float textSize)
        {
            if (!(own is PriceMark mark)) return;
            Ink ink = mark.IsGain ? Ink.Up : Ink.Down;
            float small = textSize * 0.85f, tag = textSize * TagHeight;
            if (mark.Price < price.Low || mark.Price > price.High)
            {
                bool over = mark.Price > price.High;
                drawing.Labels.Add(new LabelShape(left, over ? price.Top + textSize * 0.7f : price.Bottom - textSize * 0.7f, small, (over ? "\u25B2 " : "\u25BC ") + mark.Name + " " + Price(mark.Price), ink, TextAlign.Left, true));
                return;
            }
            float y = price.Y(mark.Price);
            drawing.Lines.Add(new LineShape(left, y, right, y, 1.5f, ink, true));
            drawing.Labels.Add(new LabelShape(left, y + (y - textSize * 1.4f < price.Top ? 1 : -1) * textSize * 0.75f, small, mark.Name, ink, TextAlign.Left, true));
            drawing.Boxes.Add(new BoxShape(tagLeft, tagY - tag / 2 + 0.5f, width - tagLeft, tag - 1, ink));
            drawing.Boxes.Add(new BoxShape(tagLeft + 1.5f, tagY - tag / 2 + 2, width - tagLeft - 3, tag - 4, Ink.Panel));
            drawing.Labels.Add(new LabelShape(tagLeft + (width - tagLeft) / 2, tagY, small, Short(mark.Price), ink, TextAlign.Center));
        }

        private static string Describe(PriceMark? own) => own is PriceMark mark ? " " + mark.Name + " is " + Price(mark.Price) + "." : "";

        private static void Average(Drawing drawing, double?[] values, ChartWindow window, Scale scale, Ink ink, float thickness = 1.75f)
        {
            for (int i = window.From + 1; i <= Math.Min(window.To, values.Length - 1); i++)
            {
                if (values[i - 1] == null || values[i] == null) continue;
                drawing.Lines.Add(new LineShape(window.X(i - 1), scale.Y(values[i - 1]!.Value), window.X(i), scale.Y(values[i]!.Value), thickness, ink));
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

        /// <summary>The times under candles, which may end before the chart does.</summary>
        private static void TimeLabels(Drawing drawing, IReadOnlyList<ChartCandle> candles, ChartWindow window, float left, float right, float y, float textSize)
        {
            float size = textSize * 0.85f, middle = window.X(window.From + window.Count / 2);
            string first = candles[window.From].Label, last = candles[window.To].Label, between = candles[window.From + window.Count / 2].Label;
            if (window.Slid <= 0 || window.To < candles.Count - 1)
            {
                drawing.Labels.Add(new LabelShape(left, y, size, first, Ink.QuietText, TextAlign.Left));
                if (window.Count > 2) drawing.Labels.Add(new LabelShape(middle, y, size, between, Ink.QuietText, TextAlign.Center));
                if (window.Count > 1) drawing.Labels.Add(new LabelShape(right, y, size, last, Ink.QuietText, TextAlign.Right));
                return;
            }

            // The newest time stands under the newest candle. The others need enough room before it.
            float half = ChartReader.Wide(last, size) / 2, at = Math.Max(left + half, Math.Min(right - half, window.X(window.To)));
            drawing.Labels.Add(new LabelShape(at, y, size, last, Ink.QuietText, TextAlign.Center));
            float free = at - half - size, start = left + ChartReader.Wide(first, size);
            if (window.Count > 1 && start <= free) drawing.Labels.Add(new LabelShape(left, y, size, first, Ink.QuietText, TextAlign.Left));
            half = ChartReader.Wide(between, size) / 2;
            if (window.Count > 2 && middle - half >= start + size && middle + half <= free) drawing.Labels.Add(new LabelShape(middle, y, size, between, Ink.QuietText, TextAlign.Center));
        }

        private static Drawing Empty(string title, float width, float height, float textSize)
        {
            var drawing = new Drawing(width, height, title + ". No data yet.");
            drawing.Boxes.Add(new BoxShape(0, 0, width, height, Ink.Panel));
            drawing.Labels.Add(new LabelShape(width / 2, height / 2, textSize, "No data yet", Ink.QuietText, TextAlign.Center));
            return drawing;
        }

        private static string Describe(string title, string period, IReadOnlyList<ChartCandle> candles, int first, double? support, double? resistance)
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
            return text;
        }

        private static IEnumerable<double> Marks(Scale scale)
        {
            double rough = (scale.High - scale.Low) / 4;
            double size = Math.Pow(10, Math.Floor(Math.Log10(rough)));
            double step = rough / size >= 5 ? size * 5 : rough / size >= 2 ? size * 2 : size;
            for (double mark = Math.Ceiling(scale.Low / step) * step; mark <= scale.High + step * 1e-6; mark += step) yield return mark;
        }

        private static string Price(double value) => "$" + (value > 0 && value < Tiny ? TinyWords(value) : value.ToString(value > 0 && value < 1 ? "0.00##" : "#,##0.00", CultureInfo.InvariantCulture));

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

            /// <param name="exact">True to start and end at exactly these values.</param>
            public Scale(double low, double high, float top, float bottom, bool exact = false)
            {
                // A flat line still needs some height to be drawn in.
                double pad = exact ? 0 : Math.Max((high - low) * 0.05, Math.Max(Math.Abs(high) * 0.0005, high > 0 && high < 0.01 && low >= 0 ? high * 0.01 : 0.001));
                Low = low - pad;
                High = high + pad;
                Top = top;
                Bottom = bottom;
            }

            public float Y(double value) => (float)(Bottom - (value - Low) / (High - Low) * (Bottom - Top));
        }
    }
}
