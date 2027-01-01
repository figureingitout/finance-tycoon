using System;
using System.Collections.Generic;
using System.Globalization;

namespace Tycoon.Screens
{
    /// <summary>What lies over the pictures of the city: lights, snow, the leaves of the trees, and names on roofs.</summary>
    internal static class CityCoats
    {
        internal static readonly (Coat Coat, string Folder)[] Kinds = { (Coat.Leaves, "leaves"), (Coat.Snow, "snow"), (Coat.Lamps, "lights") };

        /// <summary>From the lot's nearest left corner, in pixels like <see cref="CitySprites"/>.</summary>
        internal readonly struct Cut
        {
            public readonly float Left, Top, Width, Height;

            public Cut(float left, float top, float width, float height)
            {
                (Left, Top, Width, Height) = (left, top, width, height);
            }
        }

        /// <summary>A front edge of a flat roof, from its left end to its right one, in meters from the lot's nearest left corner.</summary>
        internal readonly struct Edge
        {
            public readonly float X, Y, ToX, ToY, Height;

            public Edge(float x, float y, float toX, float toY, float height)
            {
                (X, Y, ToX, ToY, Height) = (x, y, toX, toY, height);
            }

            public float Length => Math.Abs(ToX - X) + Math.Abs(ToY - Y);
        }

        private static readonly Dictionary<string, Cut> Cuts = new Dictionary<string, Cut>(StringComparer.Ordinal);
        private static readonly Dictionary<string, (Edge Left, Edge Right)> Roofs = new Dictionary<string, (Edge, Edge)>(StringComparer.Ordinal);
        private static readonly Dictionary<string, (float Step, Cut Cut)> Letters = new Dictionary<string, (float, Cut)>(StringComparer.Ordinal);

        static CityCoats()
        {
            foreach ((string name, float[] v) in Lines(CityLayers.Places)) Cuts[name] = new Cut(v[0], v[1], v[2], v[3]);
            foreach ((string name, float[] v) in Lines(CityLayers.Roofs)) Roofs[name] = (new Edge(v[0], v[1], v[2], v[3], v[4]), new Edge(v[5], v[6], v[7], v[8], v[9]));
            foreach ((string name, float[] v) in Lines(CityLayers.Letters)) Letters[name] = (v[0], new Cut(v[1], v[2], v[3], v[4]));
        }

        private static IEnumerable<(string Name, float[] Values)> Lines(string text)
        {
            foreach (string line in text.Split('\n'))
            {
                string[] parts = line.Trim().Split(' ');
                if (parts.Length < 2) continue;
                var values = new float[parts.Length - 1];
                for (int i = 0; i < values.Length; i++) values[i] = float.Parse(parts[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture);
                yield return (parts[0], values);
            }
        }

        /// <summary>Where a coat lies on a picture that is seen from one side, or null if it has none.</summary>
        public static Cut? Of(string folder, int turn, string picture) => Cuts.TryGetValue(folder + turn + "/" + picture, out Cut cut) ? cut : (Cut?)null;

        /// <summary>
        /// The picture whose coats lie on this one. Paint changes nothing about them, and a home in one of the styles has the same shape
        /// when nobody takes care of it.
        /// </summary>
        public static string NameOf(string picture)
        {
            picture = HomeColors.Bare(picture);
            return HomeColors.HasStyle(picture) ? picture.Replace("_worn-", "-") : picture;
        }

        /// <summary>True if there is room for a name on the roof.</summary>
        public static bool HasRoof(string picture) => Roofs.ContainsKey("0/" + picture);

        // ---- Names on roofs --------------------------------------------------------------------------------

        /// <summary>In meters: letters are no higher than this, and on a wide roof they do not fill the whole edge.</summary>
        private const float Highest = 3.6f, Room = 0.94f, Space = 0.42f;

        internal readonly struct Letter
        {
            /// <summary>The picture, and the left end of its foot in meters from the lot's nearest left corner. The other numbers are for a height of 1.</summary>
            public readonly string Picture;
            public readonly float X, Y, Up, Size;
            public readonly Cut Cut;

            /// <summary>On the front edge to the right instead of the left one.</summary>
            public readonly bool IsRight;

            public Letter(string picture, float x, float y, float up, float size, Cut cut, bool isRight)
            {
                (Picture, X, Y, Up, Size, Cut, IsRight) = (picture, x, y, up, size, cut, isRight);
            }
        }

        private static string NameOf(char letter) => letter == '&' ? "and" : letter == '\'' ? "mark" : letter == '-' ? "dash" : letter == '.' ? "dot" : char.ToLowerInvariant(letter).ToString();

        /// <summary>The letters of a name along the front edge of a roof, in the order to draw them.</summary>
        public static List<Letter> Write(string text, string picture, int turn)
        {
            var letters = new List<Letter>();
            if (text.Length == 0 || !Roofs.TryGetValue(turn + "/" + picture, out (Edge Left, Edge Right) roof)) return letters;
            float Wide(string side)
            {
                float wide = 0;
                foreach (char c in text) wide += c == ' ' ? Space : Letters.TryGetValue(side + NameOf(c), out var letter) ? letter.Step : 0;
                return wide;
            }

            // On the longer edge. If both are the same, on the left one, which is brighter.
            bool isRight = roof.Right.Length > roof.Left.Length * 1.15f;
            string on = isRight ? "b-" : "a-";
            Edge edge = isRight ? roof.Right : roof.Left;
            float all = Wide(on);
            if (all <= 0 || edge.Length <= 0) return letters;
            float size = Math.Min(Highest, Math.Min(edge.Length * Room / all, edge.Length * 0.3f)), at = (edge.Length - size * all) / 2;
            foreach (char c in text)
            {
                if (c == ' ') { at += Space * size; continue; }
                if (!Letters.TryGetValue(on + NameOf(c), out var letter)) continue;
                float part = at / edge.Length;
                letters.Add(new Letter("letter/" + on + NameOf(c), edge.X + (edge.ToX - edge.X) * part, edge.Y + (edge.ToY - edge.Y) * part, edge.Height, size, letter.Cut, isRight));
                at += letter.Step * size;
            }
            if (isRight) letters.Reverse(); // The nearest one is drawn last.
            return letters;
        }
    }
}
