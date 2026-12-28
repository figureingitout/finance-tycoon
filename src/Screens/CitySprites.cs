using System;
using System.Collections.Generic;

namespace Tycoon.Screens
{
    /// <summary>The size of a picture in pixels, and where in it the lot's nearest left corner lies.</summary>
    internal readonly struct CitySprite
    {
        public readonly int Width, Height;
        public readonly float X, Y;

        public CitySprite(int width, int height, float x, float y)
        {
            Width = width;
            Height = height;
            X = x;
            Y = y;
        }
    }

    /// <summary>The pictures the city is put together from. They were made in Blender with the scripts in art, which also wrote these numbers.</summary>
    internal static class CitySprites
    {
        /// <summary>Pixels for each meter.</summary>
        public const float Pixels = 14.6f;

        private static readonly SortedDictionary<string, CitySprite> All = new SortedDictionary<string, CitySprite>(StringComparer.Ordinal)
        {
            ["apartments-0"] = new CitySprite(426, 515, 106.6f, 414.8f),
            ["apartments-1"] = new CitySprite(426, 515, 106.6f, 414.8f),
            ["apartments-2"] = new CitySprite(426, 515, 106.6f, 414.8f),
            ["apartments-3"] = new CitySprite(426, 515, 106.6f, 414.8f),
            ["cottage-0"] = new CitySprite(378, 291, 59.3f, 190.4f),
            ["cottage-1"] = new CitySprite(378, 291, 59.3f, 190.4f),
            ["cottage-2"] = new CitySprite(378, 291, 59.3f, 190.4f),
            ["edge-1"] = new CitySprite(361, 237, 30f, 118.6f),
            ["edge-2"] = new CitySprite(512, 326, 30f, 118.6f),
            ["edge-4"] = new CitySprite(663, 414, 30f, 207.2f),
            ["estate-0"] = new CitySprite(709, 574, 88.2f, 385.3f),
            ["estate-1"] = new CitySprite(709, 574, 88.2f, 385.3f),
            ["factory-0"] = new CitySprite(727, 680, 106.6f, 491.6f),
            ["factory-1"] = new CitySprite(727, 680, 106.6f, 491.6f),
            ["front-0"] = new CitySprite(1059, 724, 245.6f, 255.4f),
            ["front-1"] = new CitySprite(1059, 724, 245.6f, 255.4f),
            ["front-2"] = new CitySprite(1059, 724, 245.6f, 255.4f),
            ["gallery-0"] = new CitySprite(551, 462, 81.8f, 273.1f),
            ["gallery-1"] = new CitySprite(551, 462, 81.8f, 273.1f),
            ["grand_hotel-0"] = new CitySprite(727, 988, 106.6f, 798.7f),
            ["grand_hotel-1"] = new CitySprite(727, 988, 106.6f, 798.7f),
            ["grand_mall-0"] = new CitySprite(718, 610, 97.8f, 420.7f),
            ["grand_mall-1"] = new CitySprite(718, 610, 97.8f, 420.7f),
            ["home_tower-0"] = new CitySprite(576, 946, 106.6f, 757.3f),
            ["home_tower-1"] = new CitySprite(576, 946, 106.6f, 757.3f),
            ["home_tower-2"] = new CitySprite(576, 946, 106.6f, 757.3f),
            ["hotel-0"] = new CitySprite(576, 710, 106.6f, 521.1f),
            ["hotel-1"] = new CitySprite(576, 710, 106.6f, 521.1f),
            ["house-0"] = new CitySprite(391, 338, 72.1f, 237.6f),
            ["house-1"] = new CitySprite(391, 338, 72.1f, 237.6f),
            ["house-2"] = new CitySprite(391, 338, 72.1f, 237.6f),
            ["land-1"] = new CitySprite(372, 267, 52.9f, 166.8f),
            ["land-2"] = new CitySprite(523, 356, 52.9f, 166.8f),
            ["land-4"] = new CitySprite(673, 444, 52.9f, 255.4f),
            ["logistics_hall-0"] = new CitySprite(693, 515, 72.1f, 326.2f),
            ["logistics_hall-1"] = new CitySprite(693, 515, 72.1f, 326.2f),
            ["luxury_tower-0"] = new CitySprite(727, 1673, 106.6f, 1483.8f),
            ["luxury_tower-1"] = new CitySprite(727, 1673, 106.6f, 1483.8f),
            ["mansion-0"] = new CitySprite(696, 527, 75.3f, 338f),
            ["mansion-1"] = new CitySprite(696, 527, 75.3f, 338f),
            ["office_block-0"] = new CitySprite(576, 639, 106.6f, 450.2f),
            ["office_block-1"] = new CitySprite(576, 639, 106.6f, 450.2f),
            ["office_block-2"] = new CitySprite(576, 639, 106.6f, 450.2f),
            ["office_small-0"] = new CitySprite(414, 421, 94.6f, 320.3f),
            ["office_small-1"] = new CitySprite(414, 421, 94.6f, 320.3f),
            ["office_small-2"] = new CitySprite(414, 421, 94.6f, 320.3f),
            ["office_tower-0"] = new CitySprite(576, 1206, 106.6f, 1017.2f),
            ["office_tower-1"] = new CitySprite(576, 1206, 106.6f, 1017.2f),
            ["office_tower-2"] = new CitySprite(576, 1206, 106.6f, 1017.2f),
            ["park-0"] = new CitySprite(683, 480, 62.5f, 290.8f),
            ["park-1"] = new CitySprite(683, 480, 62.5f, 290.8f),
            ["residence-0"] = new CitySprite(576, 781, 106.6f, 592f),
            ["residence-1"] = new CitySprite(576, 781, 106.6f, 592f),
            ["resort-0"] = new CitySprite(727, 751, 106.6f, 562.5f),
            ["shop-0"] = new CitySprite(388, 326, 68.9f, 225.8f),
            ["shop-1"] = new CitySprite(388, 326, 68.9f, 225.8f),
            ["shop-2"] = new CitySprite(388, 326, 68.9f, 225.8f),
            ["shop_row-0"] = new CitySprite(539, 415, 68.9f, 225.8f),
            ["shop_row-1"] = new CitySprite(539, 415, 68.9f, 225.8f),
            ["shop_row-2"] = new CitySprite(539, 415, 68.9f, 225.8f),
            ["shopping_center-0"] = new CitySprite(693, 515, 72.1f, 326.2f),
            ["shopping_center-1"] = new CitySprite(693, 515, 72.1f, 326.2f),
            ["site0-1"] = new CitySprite(372, 267, 52.9f, 166.8f),
            ["site0-2"] = new CitySprite(523, 356, 52.9f, 166.8f),
            ["site0-4"] = new CitySprite(673, 444, 52.9f, 255.4f),
            ["site1-1"] = new CitySprite(426, 467, 106.6f, 366.4f),
            ["site1-2"] = new CitySprite(576, 672, 106.6f, 483.3f),
            ["site1-4"] = new CitySprite(727, 644, 106.6f, 455.0f),
            ["skyscraper-0"] = new CitySprite(727, 2169, 106.6f, 1979.9f),
            ["skyscraper-1"] = new CitySprite(727, 2169, 106.6f, 1979.9f),
            ["street-0"] = new CitySprite(1006, 831, 192.7f, 362.3f),
            ["street-1"] = new CitySprite(1006, 831, 192.7f, 362.3f),
            ["street-2"] = new CitySprite(1006, 831, 192.7f, 362.3f),
            ["townhouse-0"] = new CitySprite(398, 362, 78.5f, 261.3f),
            ["townhouse-1"] = new CitySprite(398, 362, 78.5f, 261.3f),
            ["townhouse-2"] = new CitySprite(398, 362, 78.5f, 261.3f),
            ["villa-0"] = new CitySprite(532, 391, 62.5f, 202.2f),
            ["villa-1"] = new CitySprite(532, 391, 62.5f, 202.2f),
            ["walkup-0"] = new CitySprite(417, 432, 97.8f, 332.1f),
            ["walkup-1"] = new CitySprite(417, 432, 97.8f, 332.1f),
            ["walkup-2"] = new CitySprite(417, 432, 97.8f, 332.1f),
            ["walkup-3"] = new CitySprite(417, 432, 97.8f, 332.1f),
            ["warehouse-0"] = new CitySprite(535, 403, 65.7f, 214.0f),
            ["warehouse-1"] = new CitySprite(535, 403, 65.7f, 214.0f),
        };

        public static IEnumerable<string> Names => All.Keys;
        public static CitySprite Of(string name) => All[name];

        /// <summary>One of the pictures of a kind. The same number always gives the same one.</summary>
        public static string Pick(string kind, int number)
        {
            int count = 0;
            while (All.ContainsKey(kind + "-" + count)) count++;
            return count == 0 ? kind : kind + "-" + number % count;
        }
    }
}
