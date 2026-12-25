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

    /// <summary>The look approved on December 24, 2026: near-black gray with blue. The app and the picture maker both take every color from here.</summary>
    public static class Theme
    {
        /// <returns>The color as 0xRRGGBB.</returns>
        public static int Color(Ink ink, ColorChoice choice = ColorChoice.BlueOrange)
        {
            switch (ink)
            {
                case Ink.Background:
                case Ink.Panel:
                case Ink.MainButtonText:
                case Ink.Scrim: return 0x0f1012;
                case Ink.Sheet: return 0x141519;
                case Ink.Raised: return 0x1b1c20;
                case Ink.Track:
                case Ink.Grid: return 0x2b2d33;
                case Ink.Text:
                case Ink.SlowAverage:
                case Ink.LineC:
                case Ink.MainButton: return 0xf4f4f5;
                case Ink.QuietText:
                case Ink.FastAverage: return 0xa0a3ab;
                case Ink.Level: return 0x8d9099;
                case Ink.Volume: return 0x3a3d44;
                case Ink.Accent:
                case Ink.LineA: return 0x5aa9f7;
                case Ink.LineB: return 0xf08a45;
                case Ink.Warning: return 0xf2c25c;
                case Ink.EdgeLow: return 0x1d3452;
                case Ink.EdgeMiddle: return 0x1f4f80;
                case Ink.EdgeHigh: return 0x2f75b5;
                case Ink.EdgeTop: return 0x5aa9f7;
                case Ink.Land: return 0x22252c;
                case Ink.Up: return Pick(choice, 0x5aa9f7, 0x4cc38a, 0xf4f4f5);
                case Ink.Down: return Pick(choice, 0xf08a45, 0xff7a70, 0x9a9da6);
                case Ink.UpCandle: return Pick(choice, 0x3d94f0, 0x35a873, 0xf4f4f5);
                case Ink.DownCandle: return Pick(choice, 0xe8772e, 0xe5594f, 0x6d7079);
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
