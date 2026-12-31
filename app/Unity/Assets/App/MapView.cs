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
    /// Two fingers that twist turn it a quarter: it leans with them, and past half of the way it shows the next side.
    /// The pictures are drawn once as one mesh. After that only their place and size change, which costs almost nothing.
    /// </summary>
    public sealed class MapView : VisualElement
    {
        private const float LeastZoom = 0.6f, MostZoom = 2f;
        private const float TapDistance = 10, Frame = 1 / 60f;

        /// <summary>The part of its speed a gliding map keeps each second, and where it stops, in points a second.</summary>
        private const float Glide = 0.02f, Slowest = 12;

        /// <summary>In degrees: how far two fingers twist before the map leans, when it shows its next side, and what is enough when they let go.</summary>
        private const float StartsToLean = 8, TurnsAt = 50, TurnsAtRest = 26, MostLean = 13, Quarter = 90;

        /// <summary>Where each map was left, for the way back: a place on the ground, whichever side it was seen from.</summary>
        private static readonly Dictionary<string, (Vector2 Ground, float Zoom, string Place)> Left = new Dictionary<string, (Vector2, float, string)>();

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

        // How far the fingers have turned the map from the side it shows, in degrees to the right, and the turn that was asked for but not drawn yet.
        private float _twist;
        private int _asked;

        // The light that is drawn now. It follows the light of the scene softly, ten times a second and only while there is a difference that can be seen.
        private const long LightStep = 100;
        private const float Follows = 0.16f, Seen = 0.01f;
        private readonly Func<bool> _animates;
        private readonly IVisualElementScheduledItem _light;
        private readonly FallingView _falling;
        private Sky _sky = Sky.Plain, _painted = Sky.Plain;

        /// <param name="animates">False while the phone is set to reduce motion: then the light jumps and nothing falls.</param>
        public MapView(bool moves, Func<string, Texture2D> picture, Action<PageButton> tapped, Func<bool> animates)
        {
            _animates = animates;
            _falling = new FallingView();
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
            Insert(1, _falling);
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
                if (_moves && _scene != null) Left[_scene.Area] = (GroundAt(_scene, _target ?? _center), _zoom, _scene.Place);
            });
            _motion = schedule.Execute(Step).Every(0);
            _motion.Pause();
            _light = schedule.Execute(Brighten).Every(LightStep);
            _light.Pause();
        }

        private void Brighten()
        {
            if (_scene == null) return;
            _sky = _sky.Toward(_scene.Sky, Follows);
            if (_sky.Apart(_scene.Sky) < Seen)
            {
                _sky = _scene.Sky;
                _light.Pause();
            }
            if (_sky.Apart(_painted) >= Seen || _sky == _scene.Sky) _drawing.MarkDirtyRepaint();
            _falling.Show(_sky);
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
            if (old == null || old.Area != scene.Area || !_animates())
            {
                if (_sky.Apart(scene.Sky) > 0) _drawing.MarkDirtyRepaint();
                _sky = scene.Sky;
                _falling.Show(_animates() ? _sky : Sky.Plain);
            }
            else if (_sky.Apart(scene.Sky) > 0) _light.Resume();
            var look = new Vector2(scene.LookX, scene.LookY);
            if (old == null || old.Area != scene.Area)
            {
                bool known = Left.TryGetValue(scene.Area, out (Vector2 Ground, float Zoom, string Place) left);
                _center = known && (scene.Place.Length == 0 || left.Place == scene.Place) ? PointOf(scene, left.Ground) : look;
                _zoom = known ? left.Zoom : 1;
                _target = null;
                _speed = Vector2.zero;
                _twist = _asked = 0;
            }
            else if (_moves && old.Turn != scene.Turn)
            {
                // What was in the middle stays there.
                _center = PointOf(scene, GroundAt(old, _target ?? _center));
                _target = null;
                _speed = Vector2.zero;
                int side = (scene.Turn - old.Turn + 4) % 4 == 1 ? -1 : 1; // One more is a quarter to the left.
                _twist = _asked == side && _fingers.Count > 1 ? _twist - side * Quarter : -side * (Quarter - TurnsAt);
                _asked = 0;
                _motion.Resume();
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
            _painted = _sky;
            foreach (MapShape shape in _scene.Shapes) PaintLand(context.painter2D, shape);
            foreach (MapSprite sprite in _scene.Sprites)
            {
                Color32 tint;
                if (sprite.Tint is Ink ink) tint = Palette.Of(ink);
                else
                {
                    (float r, float g, float b, float a) = _sky.Of(sprite.Coat, sprite.Hue);
                    if (a <= 0) continue;
                    tint = new Color(r, g, b, a);
                }
                Texture2D picture = _picture(sprite.Name);
                if (picture == null) continue;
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

        /// <summary>Rain or snow in front of the map. It draws thirty times a second, but only while something falls.</summary>
        private sealed class FallingView : VisualElement
        {
            private const long FallStep = 33;

            /// <summary>In points: a part of the map this large holds as many drops as <see cref="SkyFall.Most"/> says.</summary>
            private const float Usual = 390 * 500;
            private const int MostQuads = 900;
            private readonly IVisualElementScheduledItem _falls;
            private float _strength;
            private bool _snow;

            public FallingView()
            {
                pickingMode = PickingMode.Ignore;
                style.position = Position.Absolute;
                style.left = style.top = style.right = style.bottom = 0;
                generateVisualContent += Paint;
                _falls = schedule.Execute(() =>
                {
                    Frames.Falling();
                    MarkDirtyRepaint();
                }).Every(FallStep);
                _falls.Pause();
            }

            public void Show(Sky sky)
            {
                bool falls = (sky.Weather == Weather.Rain || sky.Weather == Weather.Snow) && sky.Strength > 0.02f, fell = _strength > 0;
                _strength = falls ? sky.Strength : 0;
                _snow = sky.Weather == Weather.Snow;
                if (falls) _falls.Resume();
                else if (fell)
                {
                    _falls.Pause();
                    MarkDirtyRepaint();
                }
            }

            private void Paint(MeshGenerationContext context)
            {
                float wide = layout.width, high = layout.height;
                if (_strength <= 0 || !(wide > 1) || !(high > 1)) return;
                int count = Mathf.Min(MostQuads, (int)(SkyFall.Most(_snow) * _strength * wide * high / Usual));
                if (count == 0) return;
                MeshWriteData mesh = context.Allocate(count * 4, count * 6);
                float time = Time.unscaledTime;
                for (int i = 0; i < count; i++)
                {
                    // Each has a place, a speed and a size of its own, which it always keeps.
                    float a = Part(i * 0.7548777f), b = Part(i * 0.5698403f), near = Part(i * 0.3819660f), x, y;
                    if (_snow)
                    {
                        y = Part(b + time * (34 + 38 * near) / high) * (high + 8) - 4;
                        x = Part(a + time * 0.012f * (near - 0.3f)) * (wide + 20) - 10 + Mathf.Sin(time * (0.7f + near) + i) * 6;
                        float half = 0.8f + 1.3f * near;
                        Quad(mesh, i, new Vector2(x - half, y), new Vector2(x, y - half), new Vector2(x + half, y), new Vector2(x, y + half), new Color32(255, 255, 255, (byte)(100 + 130 * near)));
                    }
                    else
                    {
                        float length = 8 + 10 * near, slant = -0.22f;
                        y = Part(b + time * (560 + 260 * near) / high) * (high + 40) - 20;
                        x = a * (wide + 60) + slant * y;
                        var tip = new Vector2(slant * length, length);
                        var from = new Vector2(x, y);
                        var side = new Vector2(0.5f, 0);
                        Quad(mesh, i, from - side, from + side, from + tip + side, from + tip - side, new Color32(223, 232, 245, (byte)(42 + 62 * near)));
                    }
                }
            }

            private static float Part(float value) => value - Mathf.Floor(value);

            private static void Quad(MeshWriteData mesh, int number, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
            {
                void Corner(Vector2 at) => mesh.SetNextVertex(new Vertex { position = new Vector3(at.x, at.y, Vertex.nearZ), tint = color });
                Corner(a);
                Corner(b);
                Corner(c);
                Corner(d);
                foreach (ushort corner in Corners) mesh.SetNextIndex((ushort)(number * 4 + corner));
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
            Frames.Smooth(0.1f);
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
            float lean = Mathf.Sign(_twist) * Mathf.Clamp((Mathf.Abs(_twist) - StartsToLean) * 0.33f, 0, MostLean), turned = lean * Mathf.Deg2Rad;
            Vector2 middle = _center * _zoom;
            Vector2 corner = layout.size / 2 - new Vector2(middle.x * Mathf.Cos(turned) - middle.y * Mathf.Sin(turned), middle.x * Mathf.Sin(turned) + middle.y * Mathf.Cos(turned));
            _drawing.style.rotate = _pins.style.rotate = new Rotate(lean);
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
                _twist += Vector2.SignedAngle(before - other, now - other); // Down is up on a screen, so more is to the right.
                if (Mathf.Abs(_twist) > TurnsAt) Turn();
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
            if (_twist != 0 && _fingers.Count < 2)
            {
                if (Mathf.Abs(_twist) > TurnsAtRest) Turn();
                _motion.Resume(); // It comes to rest straight.
            }
            if (this.HasPointerCapture(finger)) this.ReleasePointer(finger);
        }

        /// <summary>Asks the page for the next side of the map. It comes back with a scene that is turned.</summary>
        private void Turn()
        {
            if (_asked != 0 || _scene == null) return;
            PageButton? button = _twist > 0 ? _scene.TurnRight : _scene.TurnLeft;
            if (button == null) return;
            _asked = _twist > 0 ? 1 : -1;
            _tapped(button);
        }

        private static Vector2 GroundAt(MapScene scene, Vector2 point)
        {
            (float x, float y) = scene.Ground(point.x, point.y);
            return new Vector2(x, y);
        }

        private static Vector2 PointOf(MapScene scene, Vector2 ground)
        {
            (float x, float y) = scene.Point(ground.x, ground.y);
            return new Vector2(x, y);
        }

        private void Step(TimerState timer)
        {
            Frames.Smooth(0.1f);
            float time = Mathf.Clamp(timer.deltaTime / 1000f, 0.001f, 0.05f);
            bool leans = _twist != 0 && _fingers.Count < 2;
            if (leans && _asked == 0)
            {
                _twist = Mathf.MoveTowards(_twist * Mathf.Exp(-9 * time), 0, 8 * time);
                if (Mathf.Abs(_twist) <= StartsToLean) _twist = 0;
                leans = _twist != 0;
            }
            if (_target is Vector2 target)
            {
                _center = Vector2.Lerp(_center, target, 1 - Mathf.Exp(-12 * time));
                if ((_center - target).magnitude * _zoom < 0.5f)
                {
                    _center = target;
                    _target = null;
                    if (!leans) _motion.Pause();
                }
            }
            else
            {
                _center = Inside(_center - _speed * time / _zoom);
                _speed *= Mathf.Pow(Glide, time);
                if (_speed.magnitude < Slowest) _speed = Vector2.zero;
                if (_speed == Vector2.zero && !leans) _motion.Pause();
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
