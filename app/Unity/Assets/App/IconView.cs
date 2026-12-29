using System.Collections.Generic;
using Tycoon.Screens.Layout;
using UnityEngine;
using UnityEngine.UIElements;

namespace Tycoon.App
{
    /// <summary>Draws one of the line icons, at any size and color.</summary>
    public sealed class IconView : VisualElement
    {
        private const float Grid = 24;

        private string _name = "";
        private List<IconStep> _steps = new List<IconStep>();
        private Color _color;
        private float _thickness;
        private bool _solid;

        public IconView() { generateVisualContent += Paint; }

        public void Show(string name, Color color, float thickness, bool solid)
        {
            if (name == _name && color == _color && solid == _solid && Mathf.Approximately(thickness, _thickness)) return;
            if (name != _name) _steps = Icons.Steps(name);
            _name = name;
            _color = color;
            _thickness = thickness;
            _solid = solid;
            MarkDirtyRepaint();
        }

        private void Paint(MeshGenerationContext context)
        {
            float scale = contentRect.width / Grid;
            if (!(scale > 0)) return;
            Painter2D pen = context.painter2D;
            pen.strokeColor = _color;
            pen.lineWidth = _thickness * scale;
            pen.lineCap = LineCap.Round;
            pen.lineJoin = LineJoin.Round;
            pen.BeginPath();
            foreach (IconStep step in _steps)
            {
                Vector2 At(int index) => new Vector2(step.Numbers[index], step.Numbers[index + 1]) * scale;
                switch (step.Kind)
                {
                    case 'M': pen.MoveTo(At(0)); break;
                    case 'L': pen.LineTo(At(0)); break;
                    case 'C': pen.BezierCurveTo(At(0), At(2), At(4)); break;
                    case 'Z': pen.ClosePath(); break;
                }
            }
            pen.Stroke();
            if (!_solid) return;
            pen.fillColor = _color;
            pen.Fill();
        }
    }
}
