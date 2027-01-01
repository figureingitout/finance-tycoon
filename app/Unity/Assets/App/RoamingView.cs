using System;
using System.Collections.Generic;
using Tycoon.Screens;
using UnityEngine;
using UnityEngine.UIElements;

namespace Tycoon.App
{
    /// <summary>
    /// What moves over a map by itself, such as animals on a ranch. It lies over the pictures and under the plates and moves and zooms with them.
    /// Thirty times a second it asks where everything is now and draws one small picture for each.
    /// </summary>
    internal sealed class RoamingView : VisualElement
    {
        private const long StepTime = 33;
        private static readonly ushort[] Corners = { 0, 1, 2, 2, 3, 0 };
        private readonly Pictures _pictures;
        private readonly Func<bool> _mayMove;
        private readonly List<MapMover> _now = new List<MapMover>();
        private readonly IVisualElementScheduledItem _steps;
        private MapMovers? _movers;
        private Color32 _tint = new Color32(255, 255, 255, 255);

        public RoamingView(Pictures pictures, Func<bool> mayMove)
        {
            _pictures = pictures;
            _mayMove = mayMove;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Paint;
            _steps = schedule.Execute(Step).Every(StepTime);
            _steps.Pause();
        }

        public void Show(MapScene scene)
        {
            bool had = _movers != null;
            _movers = scene.Movers;
            if (_movers == null)
            {
                _steps.Pause();
                if (had) MarkDirtyRepaint();
                return;
            }
            style.width = scene.Width;
            style.height = scene.Height;
            MarkDirtyRepaint();
            if (_mayMove()) _steps.Resume();
            else _steps.Pause();
        }

        /// <summary>The light of the hour, the same as on the ground.</summary>
        public void Light(Sky sky)
        {
            if (_movers == null) return;
            (float r, float g, float b, _) = sky.Of(Coat.None, 0);
            Color32 tint = new Color(r, g, b, 1);
            if (tint.r == _tint.r && tint.g == _tint.g && tint.b == _tint.b) return;
            _tint = tint;
            MarkDirtyRepaint();
        }

        private void Step()
        {
            if (_movers == null || panel == null) return;

            // A strip that was scrolled away costs nothing.
            if (parent != null && !parent.worldBound.Overlaps(panel.visualTree.worldBound)) return;
            Frames.Falling();
            MarkDirtyRepaint();
        }

        private void Paint(MeshGenerationContext context)
        {
            if (_movers == null) return;
            _now.Clear();
            _movers.At(_mayMove() ? Time.unscaledTimeAsDouble : 0, _now);
            float wide = 1f / _movers.Columns, high = 1f / _movers.Rows;
            foreach (MapMover mover in _now)
            {
                Texture sheet = _pictures.Get(mover.Sheet);
                if (sheet == null) continue;
                MeshWriteData mesh = context.Allocate(4, 6, sheet);
                float right = mover.X + mover.Width, bottom = mover.Y + mover.Height, left = mover.Column * wide, top = 1 - mover.Row * high;
                void Corner(float x, float y, float u, float v) => mesh.SetNextVertex(new Vertex { position = new Vector3(x, y, Vertex.nearZ), tint = _tint, uv = new Vector2(u, v) });
                Corner(mover.X, bottom, left, top - high);
                Corner(mover.X, mover.Y, left, top);
                Corner(right, mover.Y, left + wide, top);
                Corner(right, bottom, left + wide, top - high);
                foreach (ushort corner in Corners) mesh.SetNextIndex(corner);
            }
        }
    }
}
