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
        public static string Trial = Environment.GetEnvironmentVariable("TYCOON_LOOK") ?? "";

        private static int Tried(Ink ink)
        {
            switch (Trial)
            {
                case "evening":
                    switch (ink)
                    {
                        case Ink.Background: case Ink.Scrim: return 0x101b30;
                        case Ink.Sky: return 0x2c4f86;
                        case Ink.TabBar: return 0x14223b;
                        case Ink.Sheet: return 0x16243e;
                        case Ink.Raised: case Ink.Panel: return 0x1c2c49;
                        case Ink.Track: return 0x30456a;
                        case Ink.Grid: return 0x2c3f62;
                        case Ink.Text: case Ink.SlowAverage: case Ink.LineC: return 0xf5f7fb;
                        case Ink.QuietText: case Ink.FastAverage: return 0xb1bfd6;
                        case Ink.Level: return 0x93a3bf;
                        case Ink.Volume: return 0x3d5377;
                        case Ink.MainButton: return 0xffc266;
                        case Ink.MainButtonText: return 0x101b30;
                        case Ink.Accent: case Ink.LineA: return 0x74b8ff;
                        case Ink.Land: return 0x223556;
                        case Ink.EdgeLow: return 0x35588a; case Ink.EdgeMiddle: return 0x3576b8; case Ink.EdgeHigh: return 0x549ce4; case Ink.EdgeTop: return 0x93ccff;
                        case Ink.Blue: return 0x74b8ff; case Ink.Green: return 0x63d3a0; case Ink.Gold: return 0xffc266; case Ink.Coral: return 0xff9478; case Ink.Violet: return 0xb7a2ff; case Ink.Teal: return 0x5fd0d8;
                    }
                    break;
                case "day":
                    switch (ink)
                    {
                        case Ink.Background: return 0xf4f1ea;
                        case Ink.Scrim: return 0x1a2433;
                        case Ink.Sky: return 0xb9d3ee;
                        case Ink.TabBar: return 0xffffff;
                        case Ink.Sheet: return 0xf8f6f1;
                        case Ink.Raised: case Ink.Panel: return 0xffffff;
                        case Ink.Track: case Ink.Grid: return 0xe3dfd5;
                        case Ink.Text: case Ink.SlowAverage: case Ink.LineC: return 0x17233a;
                        case Ink.QuietText: case Ink.FastAverage: return 0x56617a;
                        case Ink.Level: return 0x76809a;
                        case Ink.Volume: return 0xcbd0d9;
                        case Ink.MainButton: return 0x1d4f91;
                        case Ink.MainButtonText: return 0xffffff;
                        case Ink.Accent: case Ink.LineA: case Ink.Up: case Ink.Blue: return 0x1f63b8;
                        case Ink.Down: case Ink.LineB: return 0xb4480f;
                        case Ink.UpCandle: return 0x2b78d6;
                        case Ink.DownCandle: return 0xd9682a;
                        case Ink.Warning: return 0x8a5a00;
                        case Ink.Land: return 0xdcd8cc;
                        case Ink.Green: return 0x1f7a53; case Ink.Gold: return 0xb0740a; case Ink.Coral: return 0xc04a2e; case Ink.Violet: return 0x6a4bc0; case Ink.Teal: return 0x127680;
                    }
                    break;
                case "green":
                    switch (ink)
                    {
                        case Ink.Background: case Ink.Scrim: return 0x0f2620;
                        case Ink.Sky: return 0x2f6a55;
                        case Ink.TabBar: return 0x132d26;
                        case Ink.Sheet: return 0x143029;
                        case Ink.Raised: case Ink.Panel: return 0x1a3a31;
                        case Ink.Track: return 0x2e5548;
                        case Ink.Grid: return 0x2a4f43;
                        case Ink.Text: case Ink.SlowAverage: case Ink.LineC: return 0xf8f4e8;
                        case Ink.QuietText: case Ink.FastAverage: return 0xb4c8bb;
                        case Ink.Level: return 0x93ab9d;
                        case Ink.Volume: return 0x3c6455;
                        case Ink.MainButton: return 0xe9c46f;
                        case Ink.MainButtonText: return 0x0f2620;
                        case Ink.Accent: case Ink.LineA: return 0xe9c46f;
                        case Ink.LineB: return 0xf59e6c;
                        case Ink.Land: return 0x21463b;
                        case Ink.EdgeLow: return 0x35588a; case Ink.EdgeMiddle: return 0x3576b8; case Ink.EdgeHigh: return 0x549ce4; case Ink.EdgeTop: return 0x93ccff;
                        case Ink.Blue: return 0x86c2f5; case Ink.Green: return 0x7fd6a4; case Ink.Gold: return 0xe9c46f; case Ink.Coral: return 0xf59e6c; case Ink.Violet: return 0xc9b3f5; case Ink.Teal: return 0x72d3cc;
                    }
                    break;
            }
            return -1;
        }

        /// <returns>The color as 0xRRGGBB.</returns>
        public static int Color(Ink ink, ColorChoice choice = ColorChoice.BlueOrange)
        {
            int tried = Tried(ink);
            if (tried >= 0) return tried;
            switch (ink)
            {
                case Ink.Background:
                case Ink.Panel:
                case Ink.Sky:
                case Ink.TabBar:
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
                case Ink.Accent: case Ink.Blue: case Ink.Green: case Ink.Gold: case Ink.Coral: case Ink.Violet: case Ink.Teal:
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
