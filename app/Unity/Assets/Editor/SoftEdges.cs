using UnityEditor;
using UnityEngine;

namespace Tycoon.App.Editor
{
    /// <summary>
    /// The pictures of buildings end in the middle of their shadow. Next to black nobody saw that, but on a page with a
    /// color it leaves a box. So the shadow fades out before the edge. The building itself is never touched.
    /// The files stay as Blender made them. art/soften.py does the same for the screenshots.
    /// It also makes all pictures but the photos about nine times smaller. Unity leaves pictures as large as they are if their sides are not
    /// powers of two and they come in several sizes, whatever their import settings say, and does not mention it.
    /// </summary>
    internal sealed class SoftEdges : AssetPostprocessor
    {
        private const float Sides = 0.22f, Ends = 0.12f;

        private void OnPostprocessTexture(Texture2D picture)
        {
            if (!assetPath.StartsWith("Assets/Resources/Art/", System.StringComparison.Ordinal) || assetPath.StartsWith("Assets/Resources/Art/photo/", System.StringComparison.Ordinal)) return;

            // The folder city and, for the map that turns, city1 to city3.
            if (assetPath.StartsWith("Assets/Resources/Art/city", System.StringComparison.Ordinal)) Soften(picture);
            EditorUtility.CompressTexture(picture, IsPlain(assetPath) || IsTall(assetPath, picture.height) ? TextureFormat.ASTC_8x8 : TextureFormat.ASTC_6x6, 100);
        }

        /// <summary>
        /// Marks have only four colors. Lights, snow and leaves lie over the buildings and are soft. The other three sides of the sixteen styles, such as city2/villa_tuscan-0, are only seen from far away.
        /// All of them can be smaller still.
        /// </summary>
        private static bool IsPlain(string path)
        {
            string[] parts = path.Substring("Assets/Resources/Art/".Length).Split('/');
            return System.Array.Exists(new[] { "mark", "lights", "snow", "leaves" }, coat => parts[0].StartsWith(coat, System.StringComparison.Ordinal)) || (parts[0].Length == 5 && parts[0].StartsWith("city", System.StringComparison.Ordinal) && Styled.IsMatch(parts[1]));
        }

        /// <summary>Towers and large hotels take the most room by far, and their even rows of windows look the same when they are made smaller.</summary>
        private static bool IsTall(string path, int height) =>
            path.StartsWith("Assets/Resources/Art/city", System.StringComparison.Ordinal) && height > (path.StartsWith("Assets/Resources/Art/city/", System.StringComparison.Ordinal) ? 1200 : 600) && !path.Contains("/street") && !path.Contains("/beach"); // Streets lie everywhere and beaches are full of people, so they stay as fine as they are.

        private static readonly System.Text.RegularExpressions.Regex Styled = new System.Text.RegularExpressions.Regex("^(villa|mansion|estate)_(?!tall|wide|pool|worn)");

        private static void Soften(Texture2D picture)
        {
            int width = picture.width, height = picture.height;
            Color32[] all = picture.GetPixels32();
            for (int y = 0; y < height; y++)
            {
                float up = Mathf.Min(y, height - 1 - y) / (height * Ends);
                for (int x = 0; x < width; x++)
                {
                    Color32 one = all[y * width + x];
                    if (one.a >= 235 || one.r >= 40 || one.g >= 40 || one.b >= 40) continue;
                    float near = Mathf.Clamp01(Mathf.Min(up, Mathf.Min(x, width - 1 - x) / (width * Sides)));
                    one.a = (byte)(one.a * (near * near * (3 - 2 * near)));
                    all[y * width + x] = one;
                }
            }
            picture.SetPixels32(all);
            picture.Apply(true);
        }

        public override uint GetVersion() => 5;
    }
}
