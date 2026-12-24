using Tycoon.Charts;
using UnityEngine;

namespace Tycoon.App
{
    /// <summary>
    /// Placeholder colors until the visual style is chosen. Blue is up and orange is down, which stays readable
    /// with common color blindness. Keep in step with SvgWriter in tools/Cli.
    /// </summary>
    public static class Palette
    {
        private static readonly Color32[] Colors =
        {
            Rgb(0x0b0f14), // Background
            Rgb(0x121821), // Panel
            Rgb(0x26303c), // Grid
            Rgb(0xf2f5f8), // Text
            Rgb(0x9aa7b5), // QuietText
            Rgb(0x4da3ff), // Up
            Rgb(0xff9f43), // Down
            Rgb(0xe8d36b), // FastAverage
            Rgb(0xc792ea), // SlowAverage
            Rgb(0x8fb8a8), // Level
            Rgb(0x4da3ff), // LineA
            Rgb(0xff9f43), // LineB
            Rgb(0xc792ea), // LineC
        };

        public static Color32 Of(Ink ink) => Colors[(int)ink];

        private static Color32 Rgb(int value) => new Color32((byte)(value >> 16), (byte)((value >> 8) & 255), (byte)(value & 255), 255);
    }
}
