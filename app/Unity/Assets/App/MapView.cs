using System;
using System.Collections.Generic;
using Tycoon.Charts;
using Tycoon.Screens;
using UnityEngine;
using UnityEngine.UIElements;

namespace Tycoon.App
{
    /// <summary>
    /// Shows a map. One that moves follows a finger, glides on when it is let go, and zooms with two fingers.
    /// The pictures are drawn once as one mesh. After that only their place and size change, which costs almost nothing.
    /// </summary>
    public sealed class MapView : VisualElement
    {
        private const float LeastZoom = 0.6f, MostZoom = 2f;
        private const float TapDistance = 10, Frame = 1 / 60f;

        /// <summary>The part of its speed a gliding map keeps each second, and where it stops, in points a second.</summary>
        private const float Glide = 0.02f, Slowest = 12;

        /// <summary>Where each map was left, for the way back.</summary>
        private static readonly Dictionary<string, (Vector2 Center, float Zoom, string Place)> Left = new Dictionary<string, (Vector2, float, string)>();

        private readonly Action<PageButton> _tapped;
        private readonly Func<string, Texture2D> _picture;
        private readonly bool _moves;
        private readonly VisualElement _drawing = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
        private readonly VisualElement _pins = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
        private readonly Dictionary<int, Vector2> _fingers = new Dictionary<int, Vector2>();
        private readonly IVisualElementScheduledItem _motion;
        private MapScene? _scene;
        private float _still;
        private ColorChoice _colors;

        // The point of the scene in the middle, and points on the screen for one of the scene.
        private Vector2 _center;
        private float _zoom = 1;
        private float _pinZoom;

        private Vector2 _pressedAt;
        private bool _isTap;
        private Vector2 _speed;
        private float _movedAt;
        private Vector2? _target;

        public MapView(bool moves, Func<string, Texture2D> picture, Action<PageButton> tapped)
        {
            _moves = moves;
            _picture = picture;
            _tapped = tapped;
            style.overflow = Overflow.Hidden;
            foreach (VisualElement layer in new[] { _drawing, _pins })
            {
                layer.style.position = Position.Absolute;
                layer.style.left = layer.style.top = 0;
                layer.style.transformOrigin = new TransformOrigin(0, 0);
                Add(layer);
            }
            _drawing.generateVisualContent += Paint;
            RegisterCallback<GeometryChangedEvent>(_ => Place());
            RegisterCallback<PointerDownEvent>(Down);
            RegisterCallback<PointerMoveEvent>(Move);
            RegisterCallback<PointerUpEvent>(Up);
            RegisterCallback<PointerCancelEvent>(change => Lift(change.pointerId));
            RegisterCallback<PointerCaptureOutEvent>(change => Lift(change.pointerId));
            RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                _fingers.Clear();
                if (_moves && _scene != null) Left[_scene.Area] = (_target ?? _center, _zoom, _scene.Place);
            });
            _motion = schedule.Execute(Step).Every(0);
            _motion.Pause();
        }

        /// <param name="still">Points on the screen for one of the scene, for a map that stands still but shows only a part. 0 shows all of it.</param>
        public void Show(MapScene scene, float still)
        {
            _still = still;
            MapScene? old = _scene;
            _scene = scene; // Also when it looks the same, because its buttons are new.
            if (old == null || old.Key != scene.Key || _colors != Palette.Choice)
            {
                _colors = Palette.Choice;
                _drawing.style.width = scene.Width;
                _drawing.style.height = scene.Height;
                _drawing.MarkDirtyRepaint();
                MakePins(scene);
            }
            var look = new Vector2(scene.LookX, scene.LookY);
            if (old == null || old.Area != scene.Area)
            {
                bool known = Left.TryGetValue(scene.Area, out (Vector2 Center, float Zoom, string Place) left);
                _center = known && (scene.Place.Length == 0 || left.Place == scene.Place) ? left.Center : look;
                _zoom = known ? left.Zoom : 1;
                _target = null;
                _speed = Vector2.zero;
            }
            else if (_moves && scene.Place.Length > 0 && old.Place != scene.Place)
            {
                _target = look;
                _speed = Vector2.zero;
                _motion.Resume();
            }
            Place();
        }

        // ---- Drawing ----------------------------------------------------------------------------------------

        private void Paint(MeshGenerationContext context)
        {
            if (_scene == null) return;
            foreach (MapShape shape in _scene.Shapes) PaintLand(context.painter2D, shape);
            foreach (MapSprite sprite in _scene.Sprites)
            {
                Texture2D picture = _picture(sprite.Name);
                if (picture == null) continue;
                Color32 tint = sprite.Tint is Ink ink ? Palette.Of(ink) : new Color32(255, 255, 255, 255);
                MeshWriteData mesh = context.Allocate(4, 6, picture);
                float right = sprite.X + sprite.Width, bottom = sprite.Y + sprite.Height;
                void Corner(float x, float y, float u, float v) => mesh.SetNextVertex(new Vertex
                {
                    position = new Vector3(x, y, Vertex.nearZ), tint = tint, uv = new Vector2(u, v),
                });
                Corner(sprite.X, bottom, 0, 0);
                Corner(sprite.X, sprite.Y, 0, 1);
                Corner(right, sprite.Y, 1, 1);
                Corner(right, bottom, 1, 0);
                foreach (ushort corner in Corners) mesh.SetNextIndex(corner);
            }
        }

        private static readonly ushort[] Corners = { 0, 1, 2, 2, 3, 0 };

        private static void PaintLand(Painter2D painter, MapShape shape)
        {
            float[] land = shape.Corners;
            painter.fillColor = Palette.Of(shape.Fill);
            painter.strokeColor = Palette.Of(Ink.Background);
            painter.lineWidth = 0.8f;
            painter.lineJoin = LineJoin.Round;
            painter.BeginPath();
            painter.MoveTo(new Vector2(land[0], land[1]));
            for (int i = 2; i < land.Length; i += 2) painter.LineTo(new Vector2(land[i], land[i + 1]));
            painter.ClosePath();
            painter.Fill();
            painter.Stroke();
        }

        private void MakePins(MapScene scene)
        {
            _pins.Clear();
            _pinZoom = 0;
            foreach (MapPin pin in scene.Pins)
            {
                var holder = new VisualElement { pickingMode = PickingMode.Ignore };
                holder.style.position = Position.Absolute;
                holder.style.alignItems = Align.Center;
                bool label = pin.Style == PinStyle.Label, dot = pin.Style == PinStyle.Dot, light = pin.Style == PinStyle.Light;
                holder.style.translate = new Translate(Length.Percent(-50), dot ? new Length(-pin.Dot / 2) : Length.Percent(label ? -50 : -100));
                Color32 plate = Palette.Of(light ? Ink.MainButton : Ink.Background);
                if (dot)
                {
                    var round = new VisualElement { pickingMode = PickingMode.Ignore };
                    round.style.width = round.style.height = pin.Dot;
                    round.style.borderTopLeftRadius = round.style.borderTopRightRadius = round.style.borderBottomLeftRadius = round.style.borderBottomRightRadius = pin.Dot / 2;
                    round.style.backgroundColor = (Color)Palette.Of(pin.Ink);
                    holder.Add(round);
                }
                var words = new Label(pin.Text) { enableRichText = false, pickingMode = PickingMode.Ignore };
                words.style.whiteSpace = WhiteSpace.NoWrap;
                words.style.fontSize = label ? 9 : dot ? 11 : 12;
                words.style.color = (Color)Palette.Of(light ? Ink.MainButtonText : label ? Ink.QuietText : Ink.Text);
                words.style.marginLeft = words.style.marginRight = words.style.marginTop = words.style.marginBottom = 0;
                words.style.paddingLeft = words.style.paddingRight = dot || label ? 0 : 9;
                words.style.paddingTop = words.style.paddingBottom = label ? 0 : dot ? 1 : 5;
                if (!dot && !label)
                {
                    words.style.backgroundColor = (Color)plate;
                    words.style.borderTopLeftRadius = words.style.borderTopRightRadius = words.style.borderBottomLeftRadius = words.style.borderBottomRightRadius = 7;
                }
                if (pin.Text.Length > 0) holder.Add(words);
                if (!dot && !label) holder.Add(new Pointer(plate));
                _pins.Add(holder);
            }
        }

        /// <summary>The small triangle under a plate.</summary>
        private sealed class Pointer : VisualElement
        {
            public Pointer(Color32 color)
            {
                pickingMode = PickingMode.Ignore;
                style.width = 10;
                style.height = 5;
                generateVisualContent += context =>
                {
                    Painter2D painter = context.painter2D;
                    painter.fillColor = color;
                    painter.BeginPath();
                    painter.MoveTo(Vector2.zero);
                    painter.LineTo(new Vector2(10, 0));
                    painter.LineTo(new Vector2(5, 5));
                    painter.ClosePath();
                    painter.Fill();
                };
            }
        }

        /// <summary>Puts the drawing where it belongs on the screen.</summary>
        private void Place()
        {
            if (_scene == null || !(layout.width > 1) || !(layout.height > 1)) return;
            if (_still > 0)
            {
                _zoom = _still;
                _center = new Vector2(_scene.LookX, _scene.LookY);
            }
            else if (!_moves)
            {
                _zoom = layout.width / _scene.Width;
                _center = new Vector2(_scene.Width, layout.height / _zoom) / 2;
            }
            Vector2 corner = layout.size / 2 - _center * _zoom;
            _drawing.style.translate = _pins.style.translate = new Translate(corner.x, corner.y);
            _drawing.style.scale = new Scale(new Vector2(_zoom, _zoom));
            if (_pinZoom == _zoom) return;
            _pinZoom = _zoom;
            for (int i = 0; i < _scene.Pins.Count; i++)
            {
                _pins[i].style.left = _scene.Pins[i].X * _zoom;
                _pins[i].style.top = _scene.Pins[i].Y * _zoom;
            }
        }

        // ---- Fingers ----------------------------------------------------------------------------------------

        private void Down(PointerDownEvent change)
        {
            Vector2 at = change.localPosition;
            if (!_moves) _fingers.Clear(); // A page that scrolled took the last finger away.
            _fingers[change.pointerId] = at;
            _isTap = _fingers.Count == 1;
            _pressedAt = at;
            _speed = Vector2.zero;
            if (!_moves) return;
            _target = null;
            _motion.Pause();
            this.CapturePointer(change.pointerId);
            change.StopPropagation();
        }

        private void Move(PointerMoveEvent change)
        {
            if (!_fingers.TryGetValue(change.pointerId, out Vector2 before)) return;
            Vector2 now = change.localPosition;
            if ((now - _pressedAt).magnitude > TapDistance) _isTap = false;
            if (!_moves) return;
            if (_fingers.Count == 1)
            {
                if (_isTap) return; // A finger that shakes a little does not move the map.
                Vector2 step = now - before;
                float time = Mathf.Max(Frame / 4, Time.unscaledTime - _movedAt);
                _speed = Vector2.Lerp(_speed, step / Mathf.Max(time, Frame), 0.4f);
                _movedAt = Time.unscaledTime;
                _center -= step / _zoom;
            }
            else
            {
                Vector2 other = before;
                foreach (KeyValuePair<int, Vector2> finger in _fingers)
                {
                    if (finger.Key != change.pointerId) other = finger.Value;
                }
                // The point between the fingers stays between them.
                Vector2 middleBefore = (before + other) / 2, middle = (now + other) / 2, held = _center + (middleBefore - layout.size / 2) / _zoom;
                float far = Mathf.Max(20, (before - other).magnitude);
                _zoom = Mathf.Clamp(_zoom * (now - other).magnitude / far, LeastZoom, MostZoom);
                _center = held - (middle - layout.size / 2) / _zoom;
                _speed = Vector2.zero;
            }
            _fingers[change.pointerId] = now;
            _center = Inside(_center);
            Place();
            change.StopPropagation();
        }

        private void Up(PointerUpEvent change)
        {
            if (!_fingers.ContainsKey(change.pointerId)) return;
            bool tapped = _isTap && _fingers.Count == 1;
            Vector2 at = change.localPosition;
            Lift(change.pointerId);
            if (tapped && _scene != null)
            {
                Vector2 point = _center + (at - layout.size / 2) / _zoom;
                PageButton? button = _scene.At(point.x, point.y);
                if (button != null) _tapped(button);
                return;
            }

            // A finger that rested before it left does not throw the map.
            if (_moves && _fingers.Count == 0 && Time.unscaledTime - _movedAt < 0.08f && _speed.magnitude > Slowest) _motion.Resume();
        }

        private void Lift(int finger)
        {
            if (!_fingers.Remove(finger)) return;
            _isTap = false;
            if (this.HasPointerCapture(finger)) this.ReleasePointer(finger);
        }

        private void Step(TimerState timer)
        {
            float time = Mathf.Clamp(timer.deltaTime / 1000f, 0.001f, 0.05f);
            if (_target is Vector2 target)
            {
                _center = Vector2.Lerp(_center, target, 1 - Mathf.Exp(-12 * time));
                if ((_center - target).magnitude * _zoom < 0.5f)
                {
                    _center = target;
                    _target = null;
                    _motion.Pause();
                }
            }
            else
            {
                _center = Inside(_center - _speed * time / _zoom);
                _speed *= Mathf.Pow(Glide, time);
                if (_speed.magnitude < Slowest) _motion.Pause();
            }
            Place();
        }

        /// <summary>The streets make a diamond on the screen. Its edge can come to the middle, but no further.</summary>
        private Vector2 Inside(Vector2 point)
        {
            if (_scene == null) return point;
            var middle = new Vector2(_scene.Width / 2, _scene.MiddleY);
            float wide = _scene.Width / 2, high = _scene.Height - _scene.MiddleY;
            Vector2 off = point - middle;
            float far = Mathf.Abs(off.x) / wide + Mathf.Abs(off.y) / high;
            return far > 1 ? middle + off / far : point;
        }
    }
}
