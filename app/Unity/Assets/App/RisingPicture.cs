using UnityEngine;
using UnityEngine.UIElements;

namespace Tycoon.App
{
    /// <summary>A picture that fills its place and comes in from the ground up, with a soft edge.</summary>
    public sealed class RisingPicture : VisualElement
    {
        /// <summary>How high the soft edge is, as a part of the picture.</summary>
        private const float Soft = 0.22f;

        private Texture2D? _picture;
        private float _part = 1;

        public RisingPicture() { generateVisualContent += Paint; }

        public void Show(Texture2D picture)
        {
            _picture = picture;
            MarkDirtyRepaint();
        }

        /// <param name="part">How far it has come, from 0 to 1.</param>
        public void Rise(float part)
        {
            _part = part;
            MarkDirtyRepaint();
        }

        private void Paint(MeshGenerationContext context)
        {
            Rect room = contentRect;
            if (_picture == null || _part <= 0 || !(room.width > 0) || !(room.height > 0)) return;

            // It loses what does not fit, the same on both sides.
            float zoom = Mathf.Max(room.width / _picture.width, room.height / _picture.height);
            float wide = room.width / (_picture.width * zoom), high = room.height / (_picture.height * zoom);

            // Heights from the ground, where it is still solid and where it is gone.
            float gone = _part * (1 + Soft), solid = gone - Soft;
            var heights = new[] { 0, Mathf.Clamp01(solid), Mathf.Clamp01(gone), 1 };
            MeshWriteData mesh = context.Allocate(heights.Length * 2, (heights.Length - 1) * 6, _picture);
            foreach (float height in heights)
            {
                byte alpha = (byte)Mathf.RoundToInt(255 * Mathf.Clamp01((gone - height) / Soft));
                var tint = new Color32(255, 255, 255, alpha);
                for (int side = 0; side < 2; side++)
                {
                    var uv = new Vector2(0.5f + (side - 0.5f) * wide, 0.5f + (height - 0.5f) * high);
                    mesh.SetNextVertex(new Vertex { position = new Vector3(room.x + side * room.width, room.y + (1 - height) * room.height, Vertex.nearZ), tint = tint, uv = uv });
                }
            }
            for (ushort row = 0; row < heights.Length - 1; row++)
            {
                int left = row * 2;
                foreach (int corner in new[] { left, left + 2, left + 3, left, left + 3, left + 1 }) mesh.SetNextIndex((ushort)corner);
            }
        }
    }
}
