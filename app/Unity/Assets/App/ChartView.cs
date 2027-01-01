using System;
using Tycoon.Charts;
using Tycoon.Screens;
using UnityEngine;
using UnityEngine.UIElements;

namespace Tycoon.App
{
    /// <summary>
    /// Draws a chart, and what it says where a finger touches it. One that moves up or down scrolls the page. On a chart of
    /// prices, a finger that moves sideways at once slides the chart, and one that stays for a moment first reads it. On any
    /// other chart it reads either way.
    /// </summary>
    public sealed class ChartView : VisualElement
    {
        private const float Sideways = 5, UpOrDown = 9;
        private const long HoldFor = 250, StaysFor = 2_000;

        /// <summary>So close to its usual place, a chart that is let go of goes back to it.</summary>
        private const float SnapsFrom = 10;

        private enum Reads
        {
            Nothing,
            Undecided,
            Yes,

            /// <summary>The finger slides the chart.</summary>
            Slides,

            /// <summary>The finger scrolls the page.</summary>
            No,
        }

        private readonly DrawingLayer _chart = new DrawingLayer(), _over = new DrawingLayer();
        private readonly IVisualElementScheduledItem _hiding;
        private Func<float, float, Drawing>? _source;
        private Drawing? _drawing;
        private Reads _reads;
        private int _finger;
        private long _since;
        private Vector2 _start;
        private float? _at;
        private readonly Action<PageButton> _tapped;
        private readonly IVisualElementScheduledItem _living;
        private PageButton? _skips;
        private ChartSlide? _slide;
        private float _slidBefore;
        private bool _isStale;

        /// <param name="tapped">Runs a button.</param>
        public ChartView(Action<PageButton> tapped)
        {
            _tapped = tapped;
            _living = schedule.Execute(() =>
            {
                Frames.Smooth(0.1f);
                Rebuild();
            }).Every(1);
            _living.Pause();
            _chart.style.overflow = Overflow.Hidden;
            Add(_chart);
            Add(_over);
            RegisterCallback<GeometryChangedEvent>(_ => Rebuild());
            RegisterCallback<PointerDownEvent>(Down);
            RegisterCallback<PointerMoveEvent>(Move);
            RegisterCallback<PointerUpEvent>(Up);
            RegisterCallback<PointerCancelEvent>(change => Lose(change.pointerId));
            RegisterCallback<PointerCaptureOutEvent>(change => Lose(change.pointerId));
            _hiding = schedule.Execute(() => Read(null));
            _hiding.Pause();
        }

        /// <summary>The chart in words, for VoiceOver.</summary>
        public string Summary => _drawing == null ? "" : _drawing.Summary;

        /// <summary>Told when a finger begins to slide the chart, so that letting go is no tap.</summary>
        public Action? Slid;

        /// <param name="source">Makes a drawing for a given width and height.</param>
        /// <param name="slide">How far it is slid, which a finger changes, or null for a chart that stays put.</param>
        /// <param name="lives">True to make it anew for every frame.</param>
        /// <param name="skips">What a touch does while it changes, or null.</param>
        public void Show(Func<float, float, Drawing> source, ChartSlide? slide, bool lives, PageButton? skips)
        {
            _source = source;
            _slide = slide;
            _skips = skips;
            if (lives) _living.Resume();
            else _living.Pause();
            Rebuild();
        }

        private void Rebuild()
        {
            _isStale = false;
            if (_source == null || !(layout.width > 1) || !(layout.height > 1)) return;
            _drawing = _source(layout.width, layout.height);
            _chart.Show(_drawing);
            if (_at != null) Read(_at);
        }

        // ---- A finger on the chart --------------------------------------------------------------------------

        /// <param name="at">How far from the left edge, or null to show only the chart.</param>
        private void Read(float? at)
        {
            Frames.Smooth(0.1f);
            _at = at;
            ScrollView? page = GetFirstAncestorOfType<ScrollView>();
            float room = page == null ? 0 : worldBound.yMin - page.contentViewport.worldBound.yMin;
            _over.Show(at is float x && _drawing != null ? ChartReader.Read(_drawing, x, room) : null);
        }

        private void Down(PointerDownEvent change)
        {
            if (_skips != null)
            {
                PageButton skips = _skips;
                _skips = null;
                _tapped(skips);
                return;
            }
            bool canSlide = _slide != null && _drawing?.Slides != null, canRead = _drawing?.Moments != null;
            if (_reads != Reads.Nothing || (!canRead && !canSlide)) return;
            _finger = change.pointerId;
            _since = change.timestamp;
            _start = change.localPosition;
            _reads = !canSlide && GetFirstAncestorOfType<ScrollView>() == null ? Reads.Yes : Reads.Undecided;
            _hiding.Pause();

            // One that only slides is a button too, which takes the finger itself.
            if (!canRead) return;
            this.CapturePointer(_finger);
            Read(_start.x);
            change.StopPropagation();
        }

        private void Move(PointerMoveEvent change)
        {
            if (_reads == Reads.Nothing || _reads == Reads.No || change.pointerId != _finger) return;
            Vector2 now = change.localPosition;
            if (_reads == Reads.Undecided)
            {
                float across = Mathf.Abs(now.x - _start.x), along = Mathf.Abs(now.y - _start.y);
                bool canSlide = _slide != null && _drawing?.Slides != null, canRead = _drawing?.Moments != null, isSideways = across >= Sideways && across >= along;
                if (canRead && (change.timestamp - _since >= HoldFor || (isSideways && !canSlide))) _reads = Reads.Yes;
                else if (isSideways && canSlide)
                {
                    _reads = Reads.Slides;
                    _slidBefore = _drawing!.Slides!.Now;
                    _start = now;
                    Read(null);
                    Slid?.Invoke();
                }
                else if (along >= UpOrDown && GetFirstAncestorOfType<ScrollView>() == null) _reads = canRead ? Reads.Yes : Reads.No;
                else if (along >= UpOrDown)
                {
                    // The page sees this movement next, and takes the finger.
                    _reads = Reads.No;
                    Read(null);
                    return;
                }
            }
            if (_reads == Reads.Yes) Read(now.x);
            if (_reads == Reads.Slides) Slide(_slidBefore - (now.x - _start.x) / _drawing!.Slides!.Width);
            change.StopImmediatePropagation();
        }

        private void Up(PointerUpEvent change)
        {
            if (_reads == Reads.Nothing || change.pointerId != _finger) return;
            bool stays = _reads == Reads.Yes || _reads == Reads.Undecided;
            if (_reads == Reads.Slides && Mathf.Abs(_slide!.By * _drawing!.Slides!.Width) < SnapsFrom) Slide(0);
            Release();
            if (stays) _hiding.ExecuteLater(StaysFor);
        }

        /// <summary>However often the finger moves before the next picture, the chart is drawn once for it.</summary>
        private void Slide(float by)
        {
            _slide!.By = Mathf.Clamp(by, _drawing!.Slides!.Least, _drawing.Slides.Most);
            if (_isStale) return;
            _isStale = true;
            schedule.Execute(Rebuild);
        }

        /// <summary>The page or the phone took the finger away.</summary>
        private void Lose(int finger)
        {
            if (_reads == Reads.Nothing || finger != _finger) return;
            Release();
            Read(null);
        }

        private void Release()
        {
            _reads = Reads.Nothing;
            if (this.HasPointerCapture(_finger)) this.ReleasePointer(_finger);
        }
    }

    /// <summary>One drawing over the whole of its parent.</summary>
    internal sealed class DrawingLayer : VisualElement
    {
        private const float Dash = 4f;
        private const int CornerSteps = 6;
        private Drawing? _drawing;

        public DrawingLayer()
        {
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = style.top = style.right = style.bottom = 0;
            generateVisualContent += Paint;
        }

        public void Show(Drawing? drawing)
        {
            if (drawing == null && _drawing == null) return;
            _drawing = drawing;
            int labels = drawing == null ? 0 : drawing.Labels.Count;
            while (childCount < labels) Add(NewLabel());
            while (childCount > labels) RemoveAt(childCount - 1);
            for (int i = 0; i < labels; i++) Place((Label)this[i], drawing!.Labels[i]);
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
                if (box.Corner > 0) mesh.Rounded(box, Palette.Of(box.Ink));
                else mesh.Box(box.X, box.Y, box.Width, box.Height, Palette.Of(box.Ink));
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

            /// <summary>A box with round corners, as slices around its middle.</summary>
            public void Rounded(BoxShape box, Color32 color)
            {
                float corner = Mathf.Min(box.Corner, Mathf.Min(box.Width, box.Height) / 2);
                var middle = new Vector2(box.X + box.Width / 2, box.Y + box.Height / 2);
                Vector2 At(int step)
                {
                    int side = step / (CornerSteps + 1) % 4;
                    float angle = Mathf.PI / 2 * (side + 2 + step % (CornerSteps + 1) / (float)CornerSteps);
                    float x = side == 0 || side == 3 ? box.X + corner : box.X + box.Width - corner, y = side < 2 ? box.Y + corner : box.Y + box.Height - corner;
                    return new Vector2(x + Mathf.Cos(angle) * corner, y + Mathf.Sin(angle) * corner);
                }
                for (int step = 0; step < (CornerSteps + 1) * 4; step += 2) Add(middle, At(step), At(step + 1), At(step + 2), color);
            }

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
