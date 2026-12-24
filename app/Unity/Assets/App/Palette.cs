using Tycoon.Charts;
using UnityEngine;

namespace Tycoon.App
{
    /// <summary>
    /// The look approved on December 24, 2026: near-black gray with blue. Blue is up and orange is down, which
    /// stays readable with common color blindness. Keep in step with SvgWriter in tools/Cli.
    /// </summary>
    public static class Palette
    {
        private static readonly Color32[] Colors =
        {
            Rgb(0x0f1012), // Background
            Rgb(0x0f1012), // Panel
            Rgb(0x2b2d33), // Grid
            Rgb(0xf4f4f5), // Text
            Rgb(0xa0a3ab), // QuietText
            Rgb(0x5aa9f7), // Up
            Rgb(0xf08a45), // Down
            Rgb(0x3d94f0), // UpCandle
            Rgb(0xe8772e), // DownCandle
            Rgb(0xa0a3ab), // FastAverage
            Rgb(0xf4f4f5), // SlowAverage
            Rgb(0x8d9099), // Level
            Rgb(0x3a3d44), // Volume
            Rgb(0x5aa9f7), // LineA
            Rgb(0xf08a45), // LineB
            Rgb(0xf4f4f5), // LineC
        };

        /// <summary>Quiet buttons and cards.</summary>
        public static readonly Color32 Surface = Rgb(0x1b1c20);

        public static Color32 Of(Ink ink) => Colors[(int)ink];

        private static Color32 Rgb(int value) => new Color32((byte)(value >> 16), (byte)((value >> 8) & 255), (byte)(value & 255), 255);
    }
}
