using System;
using System.Collections.Generic;
using System.Globalization;

namespace Tycoon.Screens
{
    /// <summary>What the phone has to do for a painted home: which picture, which mark, and the colors before and after.</summary>
    public sealed class PaintJob
    {
        /// <summary>The picture as Blender made it, such as "city2/house-1".</summary>
        public string Picture = "";

        /// <summary>The same picture with the walls in red, the roof in green and the front door in blue.</summary>
        public string Mark = "";

        /// <summary>For red, green and blue in the mark: the color that is there. All colors from 0 to 1, as on a screen.</summary>
        public (float R, float G, float B)[] Old = new (float, float, float)[3];

        /// <summary>The color that comes there, or null if that part stays.</summary>
        public (float R, float G, float B)?[] New = new (float, float, float)?[3];
    }

    /// <summary>
    /// The colors that homes were drawn with, and the names of painted pictures. A painted picture has the colors in its name, such as
    /// "city/house-1#f1efe9,,a52a2a" for white walls and a red door, so whatever shows pictures by name shows it too.
    /// </summary>
    public static class HomeColors
    {
        private const char Sign = '#';
        private static readonly string[] Looks = { "tall", "wide", "pool", "worn" };

        /// <summary>Walls, roof and door as in the scripts in art. Tiles have gaps between them, so a tiled roof is a quarter darker here than in the scripts. A part that is empty cannot be painted, for example a flat roof that nobody sees.</summary>
        private static readonly Dictionary<string, string[]> Drawn = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["cottage-0"] = new[] { "d6d2c6", "41454c", "22405e" },
            ["cottage-1"] = new[] { "7d93a6", "4f5f70", "22405e" },
            ["cottage-2"] = new[] { "c9ad74", "79402e", "22405e" },
            ["house-0"] = new[] { "9c4a35", "41454c", "22405e" },
            ["house-1"] = new[] { "d6d2c6", "4f5f70", "22405e" },
            ["house-2"] = new[] { "7f9676", "41454c", "22405e" },
            ["villa-0"] = new[] { "dedcd6", "a9abab", "" },
            ["villa-1"] = new[] { "cfc4aa", "a9abab", "" },
            ["mansion-0"] = new[] { "e6e0d2", "36414d", "6b2a2c" },
            ["mansion-1"] = new[] { "9c4a35", "4f5f70", "6b2a2c" },
            ["estate-0"] = new[] { "b9a98a", "36414d", "6b2a2c" },
            ["estate-1"] = new[] { "dedcd6", "79402e", "6b2a2c" },
            ["ranch_house-0"] = new[] { "9c4a35", "41454c", "22405e" },
            ["ranch_house-1"] = new[] { "d6d2c6", "9aa1a6", "22405e" },
            ["ranch_house-2"] = new[] { "cbb083", "79402e", "22405e" },
            ["ranch-0"] = new[] { "d6d2c6", "41454c", "22405e" },
            ["ranch-1"] = new[] { "9b8f7e", "", "22405e" },
            ["beach_cottage-0"] = new[] { "e9e4d6", "475f6d", "2f7f7a" },
            ["beach_cottage-1"] = new[] { "e7b9a0", "7c402d", "2f5f8f" },
            ["beach_cottage-2"] = new[] { "a8cfc9", "8d9499", "c9573f" },
            ["villa_tuscan-0"] = new[] { "d8ab6b", "904c34", "4a5b3c" },
            ["villa_spanish-0"] = new[] { "ece4d3", "944029", "6d4327" },
            ["villa_island-0"] = new[] { "f0eee8", "2d6aa8", "23609f" },
            ["villa_farmhouse-0"] = new[] { "e9e7e0", "2b2f35", "b1552f" },
            ["villa_japanese-0"] = new[] { "e2d8c2", "3c4650", "6d3f28" },
            ["villa_beach-0"] = new[] { "8fb0bd", "a9b0b4", "d8a13c" },
            ["mansion_chateau-0"] = new[] { "dccfae", "46566a", "23405f" },
            ["mansion_tudor-0"] = new[] { "e3d7bd", "5a4a42", "3c5a3e" },
            ["mansion_victorian-0"] = new[] { "6f8fa6", "5b4a52", "7a2f35" },
            ["mansion_shingle-0"] = new[] { "a08c70", "6a665f", "274a6d" },
            ["mansion_glass-0"] = new[] { "e4e2dc", "4b4f54", "8a5a34" },
            ["mansion_lodge-0"] = new[] { "8a5a34", "3f4a42", "7c2e26" },
            ["estate_castle-0"] = new[] { "a59a86", "4d5866", "5c3a22" },
            ["estate_palace-0"] = new[] { "e5c983", "5f9b88", "7a5a2a" },
            ["estate_lake-0"] = new[] { "dc9d7c", "915139", "3e6b4f" },
            ["estate_curves-0"] = new[] { "eeece6", "8d9296", "80512e" },

            // Two houses in two colors with flat roofs. The second one has its walls in the green of the mark.
            ["townhouse-0"] = new[] { "9c4a35", "cfc4aa", "22405e" },
            ["townhouse-1"] = new[] { "6f4632", "7f9676", "22405e" },
            ["townhouse-2"] = new[] { "cbb083", "9c4a35", "22405e" },
        };

        private static bool HasTwoHouses(string home) => home.StartsWith("townhouse", StringComparison.Ordinal);

        /// <summary>The name of a home without folder, colors and everything that was added to it: "photo/house_worn-1-a#..." is "house-1".</summary>
        private static string HomeOf(string picture)
        {
            string name = Bare(picture.Substring(picture.IndexOf('/') + 1));
            int number = name.IndexOf('-');
            if (number < 0) return name;
            var words = new List<string>(name.Substring(0, number).Split('_'));
            words.RemoveAll(word => Array.IndexOf(Looks, word) >= 0);
            return string.Join("_", words) + name.Substring(number, Math.Min(2, name.Length - number));
        }

        /// <summary>True for a villa, mansion or estate in one of the styles.</summary>
        internal static bool HasStyle(string picture)
        {
            string home = HomeOf(picture);
            return home.IndexOf('_') > 0 && !home.StartsWith("ranch", StringComparison.Ordinal) && !home.StartsWith("beach", StringComparison.Ordinal) && Drawn.ContainsKey(home);
        }

        /// <summary>The name of the picture under the paint.</summary>
        public static string Bare(string picture)
        {
            int at = picture.IndexOf(Sign);
            return at < 0 ? picture : picture.Substring(0, at);
        }

        public static bool IsPainted(string picture) => picture.IndexOf(Sign) >= 0;

        /// <summary>The original color of a part, 0 for walls, 1 for the roof and 2 for the door, or empty if it cannot be painted.</summary>
        public static string Original(string picture, int part) =>
            !Drawn.TryGetValue(HomeOf(picture), out string[]? colors) || (part == 1 && HasTwoHouses(HomeOf(picture))) ? "" : colors[part];

        /// <summary>The name of a picture in these colors. Each can be empty for the original one.</summary>
        public static string Paint(string picture, string walls, string roof, string door)
        {
            picture = Bare(picture);
            if (Original(picture, 0).Length == 0) return picture;
            if (Original(picture, 1).Length == 0) roof = "";
            if (Original(picture, 2).Length == 0) door = "";
            return walls.Length + roof.Length + door.Length == 0 ? picture : picture + Sign + walls + "," + roof + "," + door;
        }

        /// <summary>The same colors on another picture of the home. The colors stay at the end, whatever comes in between.</summary>
        internal static string Change(string picture, Func<string, string> change) => change(Bare(picture)) + picture.Substring(Bare(picture).Length);

        /// <summary>How to paint a picture with colors in its name, or null if there is nothing to do.</summary>
        public static PaintJob? JobOf(string picture)
        {
            if (!IsPainted(picture)) return null;
            string bare = Bare(picture), home = HomeOf(picture);
            string[] colors = picture.Substring(bare.Length + 1).Split(',');
            if (colors.Length != 3 || !Drawn.TryGetValue(home, out string[]? drawn)) return null;
            int slash = bare.IndexOf('/');
            string folder = bare.Substring(0, slash);

            // Dirt lies on the same walls, so a home that nobody takes care of has the mark of the clean one.
            var job = new PaintJob { Picture = bare, Mark = (folder == "photo" ? "markphoto" : folder == "city" ? "mark0" : "mark" + folder.Substring(4)) + bare.Substring(slash).Replace("_worn", "") };
            if (HasTwoHouses(home)) colors[1] = colors[0];
            for (int part = 0; part < 3; part++)
            {
                if (drawn[part].Length == 0) continue;
                job.Old[part] = Parse(drawn[part]);
                if (colors[part].Length > 0) job.New[part] = Parse(colors[part]);
            }
            return job;
        }

        internal static (float R, float G, float B) Parse(string color)
        {
            int all = int.Parse(color, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            return ((all >> 16) / 255f, (all >> 8 & 255) / 255f, (all & 255) / 255f);
        }
    }
}
