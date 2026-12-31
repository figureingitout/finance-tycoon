using Tycoon.Charts;
using UnityEngine;

namespace Tycoon.App
{
    /// <summary>Unity colors for the inks, in the player's choice of colors. The values are in <see cref="Theme"/>.</summary>
    public static class Palette
    {
        public static ColorChoice Choice { get; set; }

        public static Color32 Of(Ink ink)
        {
            int color = Theme.Color(ink, Choice);
            return new Color32((byte)(color >> 16), (byte)((color >> 8) & 255), (byte)(color & 255), 255);
        }

        /// <summary>
        /// One part of a color from a number that was worked out, 0 to 255. Never turn such a number into a byte directly:
        /// 255.5 becomes 255 on a computer, but is an overflow on an iPhone, and what was being drawn is lost.
        /// </summary>
        public static byte Level(float value) => (byte)Mathf.Clamp(Mathf.RoundToInt(value), 0, 255);

        private static Texture2D? _sky;
        private static (Color32 Top, Color32 Bottom) _skyColors;

        /// <summary>A picture one dot wide that runs from one color at the top to another at the bottom.</summary>
        public static Texture2D Sky(Ink top, Ink bottom)
        {
            Color32 a = Of(top), b = Of(bottom);
            if (_sky != null && _skyColors.Top.Equals(a) && _skyColors.Bottom.Equals(b)) return _sky;
            const int Steps = 256;
            _sky ??= new Texture2D(1, Steps, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            var dots = new Color32[Steps];
            for (int i = 0; i < Steps; i++) dots[i] = Color32.Lerp(b, a, i / (Steps - 1f)); // Unity's first row is the lowest.
            _sky.SetPixels32(dots);
            _sky.Apply(false);
            _skyColors = (a, b);
            return _sky;
        }
    }
}
