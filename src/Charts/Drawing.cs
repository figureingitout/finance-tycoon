using System.Collections.Generic;

namespace Tycoon.Charts
{
    /// <summary>What a shape means. The app picks the actual colors, so any visual style can be applied.</summary>
    public enum Ink
    {
        Background,
        Panel,
        Grid,
        Text,
        QuietText,
        Up,
        Down,
        FastAverage,
        SlowAverage,
        Level,
        LineA,
        LineB,
        LineC,
    }

    public enum TextAlign
    {
        Left,
        Center,
        Right,
    }

    public readonly struct BoxShape
    {
        public readonly float X, Y, Width, Height;
        public readonly Ink Ink;

        /// <summary>Hollow boxes mark falling prices, so direction never depends on color alone.</summary>
        public readonly bool Hollow;

        public BoxShape(float x, float y, float width, float height, Ink ink, bool hollow = false)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
            Ink = ink;
            Hollow = hollow;
        }
    }

    public readonly struct LineShape
    {
        public readonly float X1, Y1, X2, Y2, Thickness;
        public readonly Ink Ink;
        public readonly bool Dashed;

        public LineShape(float x1, float y1, float x2, float y2, float thickness, Ink ink, bool dashed = false)
        {
            X1 = x1;
            Y1 = y1;
            X2 = x2;
            Y2 = y2;
            Thickness = thickness;
            Ink = ink;
            Dashed = dashed;
        }
    }

    public readonly struct LabelShape
    {
        public readonly float X, Y, Size;
        public readonly string Text;
        public readonly Ink Ink;
        public readonly TextAlign Align;

        /// <summary>Drawn on a small panel-colored patch, so it stays readable on top of candles.</summary>
        public readonly bool Backed;

        /// <param name="y">The vertical middle of the text.</param>
        public LabelShape(float x, float y, float size, string text, Ink ink, TextAlign align, bool backed = false)
        {
            X = x;
            Y = y;
            Size = size;
            Text = text;
            Ink = ink;
            Align = align;
            Backed = backed;
        }
    }

    /// <summary>A finished picture made of simple shapes. The phone app and the test renderer both draw this.</summary>
    public sealed class Drawing
    {
        public Drawing(float width, float height, string summary)
        {
            Width = width;
            Height = height;
            Summary = summary;
        }

        public float Width { get; }
        public float Height { get; }

        /// <summary>The same information in words, for VoiceOver.</summary>
        public string Summary { get; }
        public List<BoxShape> Boxes { get; } = new List<BoxShape>();
        public List<LineShape> Lines { get; } = new List<LineShape>();
        public List<LabelShape> Labels { get; } = new List<LabelShape>();
    }
}
