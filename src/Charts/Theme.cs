using System;

namespace Tycoon.Charts
{
    /// <summary>The player's choice of colors for up and down. Every one also shows an arrow or a sign.</summary>
    public enum ColorChoice
    {
        /// <summary>Readable with every common kind of color blindness.</summary>
        BlueOrange = 0,
        GreenRed = 1,

        /// <summary>No color at all: light is up and darker is down.</summary>
        LightDark = 2,
    }

    /// <summary>The look approved on December 28, 2026: dark blue with gold buttons and a color for every kind of thing. The app and the picture maker both take every color from here.</summary>
    public static class Theme
    {
        /// <returns>The color as 0xRRGGBB.</returns>
        public static int Color(Ink ink, ColorChoice choice = ColorChoice.BlueOrange)
        {
            switch (ink)
            {
                case Ink.Background:
                case Ink.MainButtonText:
                case Ink.Scrim: return 0x101b30;
                case Ink.Sky: return 0x294b80;
                case Ink.TabBar: return 0x14223b;
                case Ink.Sheet: return 0x16243e;
                case Ink.Raised:
                case Ink.Panel: return 0x1f3152;
                case Ink.Track: return 0x364d77;
                case Ink.Grid: return 0x31466c;
                case Ink.Text:
                case Ink.FastAverage:
                case Ink.LineC: return 0xf5f7fb;
                case Ink.QuietText: return 0xb1bfd6;
                case Ink.Level: return 0x93a3bf;
                case Ink.BandFill: return 0x253a60;
                case Ink.Warning:
                case Ink.Gold:
                case Ink.MainButton: return 0xffc266;
                case Ink.Accent:
                case Ink.Blue:
                case Ink.LineA: return 0x74b8ff;
                case Ink.LineB: return 0xf59a58;
                case Ink.Green: return 0x63d3a0;
                case Ink.Coral: return 0xff9478;
                case Ink.SlowAverage:
                case Ink.Violet: return 0xb7a2ff;
                case Ink.Teal: return 0x5fd0d8;
                case Ink.Paper: return 0xcbd6e7;
                case Ink.PaperText: return 0x14213a;
                case Ink.PaperQuiet: return 0x45587a;
                case Ink.PaperLine: return 0xa3b4cd;
                case Ink.Bezel: return 0x0a0d14;
                case Ink.Felt: return 0x17604a;
                case Ink.PaperRed: return 0xa3192f;
                case Ink.Land: return 0x223556;
                case Ink.EdgeLow: return 0x35588a;
                case Ink.EdgeMiddle: return 0x3576b8;
                case Ink.EdgeHigh: return 0x549ce4;
                case Ink.EdgeTop: return 0x93ccff;
                case Ink.Up: return Pick(choice, 0x74b8ff, 0x5fd39b, 0xf5f7fb);
                case Ink.Down: return Pick(choice, 0xf59a58, 0xff8f85, 0xa9b4c8);
                case Ink.UpCandle: return Pick(choice, 0x4b9df5, 0x3fb57f, 0xf5f7fb);
                case Ink.UpVolume: return Pick(choice, 0x2f659f, 0x2f7a5f, 0x9aa8c0);
                case Ink.DownVolume: return Pick(choice, 0x8d5638, 0x95494c, 0x4e5e7c);
                case Ink.DownCandle: return Pick(choice, 0xec7f38, 0xea6358, 0x7484a0);
                default: throw new ArgumentOutOfRangeException(nameof(ink));
            }
        }

        private static int Pick(ColorChoice choice, int blueOrange, int greenRed, int lightDark) =>
            choice == ColorChoice.GreenRed ? greenRed : choice == ColorChoice.LightDark ? lightDark : blueOrange;

        /// <summary>How well text in one color reads on another, from 1 to 21. Everything here must reach 4.5.</summary>
        public static double Contrast(int a, int b)
        {
            double x = Brightness(a), y = Brightness(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        private static double Brightness(int color) => 0.2126 * Part(color >> 16) + 0.7152 * Part(color >> 8) + 0.0722 * Part(color);

        private static double Part(int value)
        {
            double share = (value & 255) / 255.0;
            return share <= 0.04045 ? share / 12.92 : Math.Pow((share + 0.055) / 1.055, 2.4);
        }
    }
}
