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
        UpCandle,
        DownCandle,
        FastAverage,
        SlowAverage,
        Level,
        UpVolume,
        DownVolume,

        /// <summary>The space between two bands.</summary>
        BandFill,
        LineA,
        LineB,
        LineC,

        /// <summary>Blocks and quiet buttons that sit on the background.</summary>
        Raised,

        /// <summary>The empty part of a bar.</summary>
        Track,

        /// <summary>Links and whatever is chosen.</summary>
        Accent,
        Warning,
        MainButton,
        MainButtonText,

        /// <summary>Dims the page behind a sheet. Drawn half see-through.</summary>
        Scrim,

        /// <summary>The panel that slides over a page.</summary>
        Sheet,

        /// <summary>The edge of a lot on the city map, from the lowest quarter of the values to the highest.</summary>
        EdgeLow,
        EdgeMiddle,
        EdgeHigh,
        EdgeTop,

        /// <summary>The country on its map.</summary>
        Land,

        /// <summary>The top of the screen, which runs into the background.</summary>
        Sky,

        /// <summary>The bar with the tabs.</summary>
        TabBar,
        Blue,
        Green,
        Gold,
        Coral,
        Violet,
        Teal,

        /// <summary>The light card of something for sale, with what is written on it and the lines between.</summary>
        Paper,
        PaperText,
        PaperQuiet,
        PaperLine,

        /// <summary>The frame of a monitor.</summary>
        Bezel,

        /// <summary>The cloth of a card table, and what is red on paper, such as hearts on a card.</summary>
        Felt,
        PaperRed,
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

        /// <summary>How round the corners are. Half the size makes a dot.</summary>
        public readonly float Corner;

        public BoxShape(float x, float y, float width, float height, Ink ink, float corner = 0)
        {
            Corner = corner;
            X = x;
            Y = y;
            Width = width;
            Height = height;
            Ink = ink;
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

    /// <summary>How far a chart can slide to a side. Every number but the first is a part of that width.</summary>
    public sealed class Slides
    {
        public Slides(float width, float now, float least, float most)
        {
            Width = width;
            Now = now;
            Least = least;
            Most = most;
        }

        /// <summary>How wide the candles are all together, in points.</summary>
        public float Width { get; }

        /// <summary>Above zero there is that much room to the right of the newest candle. Below zero it goes back in time.</summary>
        public float Now { get; }
        public float Least { get; }
        public float Most { get; }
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

        /// <summary>How far a finger can slide it to a side, or null if it stays put.</summary>
        public Slides? Slides { get; internal set; }

        /// <summary>What a finger can read on it, or null.</summary>
        public Moments? Moments { get; internal set; }
        public List<BoxShape> Boxes { get; } = new List<BoxShape>();
        public List<LineShape> Lines { get; } = new List<LineShape>();
        public List<LabelShape> Labels { get; } = new List<LabelShape>();
    }
}
