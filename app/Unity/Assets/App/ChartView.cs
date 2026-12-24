using System;
using Tycoon.Charts;
using UnityEngine;
using UnityEngine.UIElements;

namespace Tycoon.App
{
    /// <summary>Draws a chart. Asks for a new drawing whenever its size changes.</summary>
    public sealed class ChartView : VisualElement
    {
        private const float Dash = 4f;

        private Func<float, float, Drawing>? _source;
        private Drawing? _drawing;

        public ChartView()
        {
            style.flexGrow = 1;
            style.overflow = Overflow.Hidden;
            generateVisualContent += Paint;
            RegisterCallback<GeometryChangedEvent>(_ => Rebuild());
        }

        /// <summary>The chart in words, for VoiceOver.</summary>
        public string Summary => _drawing == null ? "" : _drawing.Summary;

        /// <param name="source">Makes a drawing for a given width and height.</param>
        public void Show(Func<float, float, Drawing> source)
        {
            _source = source;
            Rebuild();
        }

        private void Rebuild()
        {
            if (_source == null || !(layout.width > 1) || !(layout.height > 1)) return;
            _drawing = _source(layout.width, layout.height);

            while (childCount < _drawing.Labels.Count) Add(NewLabel());
            while (childCount > _drawing.Labels.Count) RemoveAt(childCount - 1);
            for (int i = 0; i < _drawing.Labels.Count; i++) Place((Label)this[i], _drawing.Labels[i]);
            MarkDirtyRepaint();
        }

        private static Label NewLabel()
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.style.position = Position.Absolute;
            label.style.whiteSpace = WhiteSpace.NoWrap;
            label.style.marginLeft = label.style.marginRight = label.style.marginTop = label.style.marginBottom = 0;
            label.style.paddingLeft = label.style.paddingRight = label.style.paddingTop = label.style.paddingBottom = 0;
            return label;
        }

        private static void Place(Label label, LabelShape shape)
        {
            label.text = shape.Text;
            label.style.left = shape.X;
            label.style.top = shape.Y;
            label.style.fontSize = shape.Size;
            label.style.color = (Color)Palette.Of(shape.Ink);
            Color patch = Palette.Of(Ink.Panel);
            patch.a = 0.85f;
            label.style.backgroundColor = shape.Backed ? patch : Color.clear;
            float across = shape.Align == Charts.TextAlign.Left ? 0 : shape.Align == Charts.TextAlign.Center ? -50 : -100;
            label.style.translate = new Translate(Length.Percent(across), Length.Percent(-50));
        }

        private void Paint(MeshGenerationContext context)
        {
            if (_drawing == null) return;
            var mesh = new MeshBuilder(context);
            foreach (BoxShape box in _drawing.Boxes)
            {
                Color32 color = Palette.Of(box.Ink);
                mesh.Box(box.X, box.Y, box.Width, box.Height, color);
                const float edge = 1.25f;
                if (box.Hollow && box.Width > edge * 2 && box.Height > edge * 2)
                    mesh.Box(box.X + edge, box.Y + edge, box.Width - edge * 2, box.Height - edge * 2, Palette.Of(Ink.Panel));
            }
            foreach (LineShape line in _drawing.Lines)
            {
                Color32 color = Palette.Of(line.Ink);
                var from = new Vector2(line.X1, line.Y1);
                var to = new Vector2(line.X2, line.Y2);
                if (!line.Dashed)
                {
                    mesh.Line(from, to, line.Thickness, color);
                    continue;
                }
                float length = Vector2.Distance(from, to);
                for (float at = 0; at < length; at += Dash * 2)
                {
                    mesh.Line(Vector2.Lerp(from, to, at / length), Vector2.Lerp(from, to, Mathf.Min(at + Dash, length) / length), line.Thickness, color);
                }
            }
            mesh.Flush();
        }

        /// <summary>Collects rectangles into meshes, starting a new one before the 65,535-corner limit.</summary>
        private sealed class MeshBuilder
        {
            private const int MostBoxes = 4_000;
            private readonly MeshGenerationContext _context;
            private readonly Vertex[] _corners = new Vertex[MostBoxes * 4];
            private int _boxes;

            public MeshBuilder(MeshGenerationContext context) { _context = context; }

            public void Box(float x, float y, float width, float height, Color32 color) => Add(
                new Vector2(x, y), new Vector2(x + width, y), new Vector2(x + width, y + height), new Vector2(x, y + height), color);

            public void Line(Vector2 from, Vector2 to, float thickness, Color32 color)
            {
                Vector2 along = to - from;
                if (along.sqrMagnitude < 0.0001f) return;
                Vector2 side = new Vector2(-along.y, along.x).normalized * (thickness / 2);
                Add(from - side, to - side, to + side, from + side, color);
            }

            private void Add(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
            {
                if (_boxes == MostBoxes) Flush();
                int at = _boxes * 4;
                Put(at, a, color);
                Put(at + 1, b, color);
                Put(at + 2, c, color);
                Put(at + 3, d, color);
                _boxes++;
            }

            private void Put(int index, Vector2 place, Color32 color)
            {
                _corners[index].position = new Vector3(place.x, place.y, Vertex.nearZ);
                _corners[index].tint = color;
            }

            public void Flush()
            {
                if (_boxes == 0) return;
                MeshWriteData data = _context.Allocate(_boxes * 4, _boxes * 6);
                for (int i = 0; i < _boxes * 4; i++) data.SetNextVertex(_corners[i]);
                for (int i = 0; i < _boxes; i++)
                {
                    int at = i * 4;
                    data.SetNextIndex((ushort)at);
                    data.SetNextIndex((ushort)(at + 1));
                    data.SetNextIndex((ushort)(at + 2));
                    data.SetNextIndex((ushort)at);
                    data.SetNextIndex((ushort)(at + 2));
                    data.SetNextIndex((ushort)(at + 3));
                }
                _boxes = 0;
            }
        }
    }
}
