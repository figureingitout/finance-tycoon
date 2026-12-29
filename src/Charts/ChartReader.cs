using System;
using System.Collections.Generic;
using System.Globalization;

namespace Tycoon.Charts
{
    /// <summary>What one line of a chart says at one moment.</summary>
    public readonly struct ReadingLine
    {
        /// <param name="y">Where the line is at that moment.</param>
        public ReadingLine(float y, string text, Ink ink)
        {
            Y = y;
            Text = text;
            Ink = ink;
        }

        public readonly float Y;
        public readonly string Text;
        public readonly Ink Ink;
    }

    /// <summary>What a chart says at one moment.</summary>
    public sealed class Reading
    {
        public Reading(string when, string change, Ink changeInk, params ReadingLine[] lines)
        {
            When = when;
            Change = change;
            ChangeInk = changeInk;
            Lines = lines;
        }

        /// <summary>Which moment it is, for a header that says more about it.</summary>
        public int Index;
        public string When { get; }

        /// <summary>How far it moved since the start of the chart, or empty.</summary>
        public string Change { get; }
        public Ink ChangeInk { get; }
        public IReadOnlyList<ReadingLine> Lines { get; }
    }

    /// <summary>The moments on a chart that a finger can read, from the oldest to the newest.</summary>
    public sealed class Moments
    {
        public Moments(int count, float first, float step, float top, float bottom, float textSize, Func<int, Reading> at)
        {
            Count = count;
            First = first;
            Step = step;
            Top = top;
            Bottom = bottom;
            TextSize = textSize;
            At = at;
        }

        public int Count { get; }

        /// <summary>Where the oldest moment is, and how far the next one is from it.</summary>
        public float First { get; }
        public float Step { get; }

        /// <summary>From where to where the line under the finger runs.</summary>
        public float Top { get; }
        public float Bottom { get; }
        public float TextSize { get; }

        /// <summary>Works out one moment. Only the one under the finger is ever needed.</summary>
        public Func<int, Reading> At { get; }

        /// <summary>True for a chart with so little height that everything has to be said in one line.</summary>
        public bool InOneLine;

        /// <summary>Says it at the top of the chart, over the words that are there. Without it, it is said on a plate above the finger.</summary>
        public Action<Drawing, Reading>? Header;

        public int Nearest(float x) => Step <= 0 ? 0 : (int)Math.Max(0, Math.Min(Count - 1, Math.Round((x - First) / Step)));
    }

    /// <summary>Draws what goes over a chart while a finger is on it: a line, a dot on each line of the chart, the date and the value.</summary>
    public static class ChartReader
    {
        /// <summary>Stands between two things in one line.</summary>
        internal const string Gap = " \u00B7 ";

        /// <param name="x">Where the finger is, from the left edge of the chart.</param>
        /// <param name="roomAbove">How much of the screen is free above the chart. Below zero if the top of the chart is out of sight.</param>
        /// <returns>What to draw over the chart, or null if there is nothing to read.</returns>
        public static Drawing? Read(Drawing chart, float x, float roomAbove)
        {
            Moments? moments = chart.Moments;
            if (moments == null || moments.Count == 0) return null;
            int index = moments.Nearest(x);
            Reading reading = moments.At(index);
            float at = moments.First + moments.Step * index;
            var words = new List<string> { reading.When };
            foreach (ReadingLine line in reading.Lines) words.Add(line.Text);
            if (reading.Change.Length > 0) words.Add(reading.Change);

            var drawing = new Drawing(chart.Width, chart.Height, string.Join(". ", words) + ".");
            drawing.Boxes.Add(new BoxShape(at - 0.75f, moments.Top, 1.5f, moments.Bottom - moments.Top, Ink.Text));
            foreach (ReadingLine line in reading.Lines) Dot(drawing, at, line.Y, line.Ink);
            if (moments.Header != null) moments.Header(drawing, reading);
            else Plate(drawing, moments, reading, at, roomAbove);
            return drawing;
        }

        private static void Dot(Drawing drawing, float x, float y, Ink ink)
        {
            const float Rim = 6, Inside = 4;
            drawing.Boxes.Add(new BoxShape(x - Rim, y - Rim, Rim * 2, Rim * 2, Ink.Text, Rim));
            drawing.Boxes.Add(new BoxShape(x - Inside, y - Inside, Inside * 2, Inside * 2, ink, Inside));
        }

        private static void Plate(Drawing drawing, Moments moments, Reading reading, float at, float roomAbove)
        {
            float text = moments.TextSize, small = text * 0.88f, large = text * 1.25f;
            var rows = new List<(string Words, float Size, Ink Ink)>();
            if (moments.InOneLine) rows.Add((reading.When + Gap + reading.Lines[0].Text, text, Ink.Text));
            else
            {
                rows.Add((reading.When, small, Ink.QuietText));
                foreach (ReadingLine line in reading.Lines) rows.Add((line.Text, large, Ink.Text));
                if (reading.Change.Length > 0) rows.Add((reading.Change, small, reading.ChangeInk));
            }

            float width = 0, height = text * 0.9f;
            foreach ((string words, float size, _) in rows)
            {
                width = Math.Max(width, Wide(words, size));
                height += size * 1.35f;
            }
            width = Math.Min(drawing.Width, width + text * 1.6f);
            float left = Math.Max(0, Math.Min(drawing.Width - width, at - width / 2));

            // Above the chart it hides nothing of it. If the top of the screen is in the way, it comes down.
            float top = Math.Max(moments.Top - text * 0.4f - height, -roomAbove);
            drawing.Boxes.Add(new BoxShape(left - 1, top - 1, width + 2, height + 2, Ink.QuietText, 9));
            drawing.Boxes.Add(new BoxShape(left, top, width, height, Ink.Background, 8));
            float y = top + text * 0.45f;
            foreach ((string words, float size, Ink ink) in rows)
            {
                drawing.Labels.Add(new LabelShape(left + width / 2, y + size * 0.675f, size, words, ink, TextAlign.Center));
                y += size * 1.35f;
            }
        }

        /// <summary>About how wide words are. Nothing here can measure them, so it rather says too much.</summary>
        internal static float Wide(string words, float size)
        {
            float letters = 0;
            foreach (char letter in words) letters += letter == ' ' || letter == '.' || letter == ',' || letter == ':' || letter == 'i' || letter == 'l' ? 0.3f : letter == 'M' || letter == 'W' || letter == '%' ? 0.95f : 0.64f;
            return letters * size;
        }

        /// <summary>The way it moved in a sign, and how far.</summary>
        internal static string Moved(double change, string size) => (change > 0 ? "\u25B2 " : change < 0 ? "\u25BC " : "") + size;

        internal static Ink InkOf(double change) => change > 0 ? Ink.Up : change < 0 ? Ink.Down : Ink.QuietText;

        internal static string Part(double from, double to) => from == 0 ? "" : (Math.Abs((to - from) / Math.Abs(from)) * 100).ToString("N1", CultureInfo.InvariantCulture) + "%";
    }
}
