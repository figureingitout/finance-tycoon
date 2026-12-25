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
    }
}
