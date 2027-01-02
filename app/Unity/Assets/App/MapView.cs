using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Screens;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace Tycoon.App
{
    /// <summary>
    /// Shows a map. One that moves follows a finger, glides on when it is let go, and zooms with two fingers.
    /// Two fingers that twist turn the ground like a model on a table: it stays level and follows them, and once they let go it glides to the nearest side.
    /// The pictures are drawn once as one mesh. After that only their place and size change, which costs almost nothing. While the map turns, a
    /// simple model with the pictures laid over it is drawn afresh for every frame, see <see cref="TurnPainter"/>.
    /// </summary>
    public sealed class MapView : VisualElement
    {
        private const float LeastZoom = 0.6f, MostZoom = 2f;
        private const float TapDistance = 10, Frame = 1 / 60f;

        /// <summary>The part of its speed a gliding map keeps each second, and where it stops, in points a second.</summary>
        private const float GlidesOn = 0.02f, Slowest = 12;

        /// <summary>In degrees: how far two fingers twist before the map turns with them, and how far if they already zoom.</summary>
        private const float StartsToTurn = 6, StartsWhileZooming = 14;

        /// <summary>How much closer or further apart two fingers go before the map zooms, and how much if they already turn it. A twist is never quite round.</summary>
        private const float StartsToZoom = 0.05f, ZoomsWhileTurning = 0.22f;

        /// <summary>The part of a quarter after which the map goes on to the next side by itself, and how far ahead a quick twist counts, in seconds.</summary>
        private const float Enough = 0.36f, Ahead = 0.12f;

        /// <summary>In seconds: how softly the map comes to rest after a twist, and how long the button takes for a quarter.</summary>
        private const float Rests = 0.15f, ButtonTakes = 0.8f;

        /// <summary>Without movement: how far fingers twist for the next side, in degrees, and how long it takes to appear.</summary>
        private const float CalmTurn = 40, CalmTakes = 0.3f;

        /// <summary>Where each map was left, for the way back: a place on the ground, whichever side it was seen from.</summary>
        private static readonly Dictionary<string, (Vector2 Ground, float Zoom, string Place)> Left = new Dictionary<string, (Vector2, float, string)>();

        private readonly Action<PageButton> _tapped;
        private readonly Pictures _pictures;
        private readonly Func<bool> _mayMove;
        private readonly bool _moves;
        private readonly VisualElement _drawing = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
        private readonly VisualElement _model = new VisualElement { pickingMode = PickingMode.Ignore };
        private readonly VisualElement _pins = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };

        /// <summary>Lies over the map in the color of the page. A map that fades itself would show the houses behind the houses.</summary>
        private readonly VisualElement _cover = new VisualElement { pickingMode = PickingMode.Ignore };
        private readonly Dictionary<int, Vector2> _fingers = new Dictionary<int, Vector2>();
        private readonly IVisualElementScheduledItem _motion, _prepares;
        private MapScene? _scene;
        private float _still;
        private string _drawn = "";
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

        // The way to another side. The angle is in quarters to the left from side 0, and goes on past 4 and below 0. The middle is a place on the ground.
        private bool _turns;
        private float _angle, _angleSpeed, _rest, _glideFrom, _glideTime = -1, _calm = 1;
        private float _twisted, _pinched, _twistedAt;
        private bool _twists, _pinches, _isStale;
        private Vector2 _middle;
        private string _placeBefore = "";
        private readonly MapScene?[] _sides = new MapScene?[4];
        private readonly TurningMap?[] _ways = new TurningMap?[4];
        private TurningMap? _way;
        private TurnPainter? _painter;

        /// <summary>The last frame in which a map was turning.</summary>
        internal static int TurnedOn { get; private set; } = -10;

        // The light that is drawn now. It follows the light of the scene softly, ten times a second and only while there is a difference that can be seen.
        private const long LightStep = 100;
        private const float Follows = 0.16f, Seen = 0.01f;
        private readonly IVisualElementScheduledItem _light;
        private readonly FallingView _falling;
        private readonly RoamingView _roaming;
        private Sky _sky = Sky.Plain, _painted = Sky.Plain;

        /// <summary>The side the map was turned to by hand, until the page knows it, or -1.</summary>
        private int _told = -1;

        /// <param name="mayMove">False while the phone is set to reduce motion: then the light jumps, nothing falls, and the map does not glide.</param>
        public MapView(bool moves, Pictures pictures, Func<bool> mayMove, Action<PageButton> tapped)
        {
            _falling = new FallingView();
            _roaming = new RoamingView(pictures, mayMove);
            _moves = moves;
            _pictures = pictures;
            _mayMove = mayMove;
            _tapped = tapped;
            style.overflow = Overflow.Hidden;
            foreach (VisualElement layer in new[] { _drawing, _roaming, _model, _pins })
            {
                layer.style.position = Position.Absolute;
                layer.style.left = layer.style.top = 0;
                layer.style.transformOrigin = new TransformOrigin(0, 0);
                if (layer != _model || moves) Add(layer);
            }
            Insert(IndexOf(_pins), _falling);
            _cover.style.position = Position.Absolute;
            _cover.style.left = _cover.style.top = _cover.style.right = _cover.style.bottom = 0;
            _cover.style.display = DisplayStyle.None;
            if (moves) Add(_cover);
            _drawing.generateVisualContent += Paint;
            _model.style.display = DisplayStyle.None;
            _model.style.right = _model.style.bottom = 0;
            _model.generateVisualContent += PaintModel;
            RegisterCallback<GeometryChangedEvent>(_ => Place());
            RegisterCallback<PointerDownEvent>(Down);
            RegisterCallback<PointerMoveEvent>(Move);
            RegisterCallback<PointerUpEvent>(Up);
            RegisterCallback<PointerCancelEvent>(change => Lift(change.pointerId));
            RegisterCallback<PointerCaptureOutEvent>(change => Lift(change.pointerId));
            RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                _fingers.Clear();
                _painter?.Dispose();
                _painter = null;
                if (!_moves || _scene == null) return;
                Left[_scene.Area] = (_turns ? _middle : GroundAt(_scene, _target ?? _center), _zoom, _scene.Place);
                int turn = _scene.Turn;
                _pictures.KeepSides(side => side == turn);
            });
            _motion = schedule.Execute(Step).Every(0);
            _motion.Pause();
            _light = schedule.Execute(Brighten).Every(LightStep);
            _light.Pause();
            _prepares = schedule.Execute(Prepare).Every(50);
            _prepares.Pause();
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
            _roaming.Light(_sky);
        }

        /// <param name="still">Points on the screen for one of the scene, for a map that stands still but shows only a part. 0 shows all of it.</param>
        public void Show(MapScene scene, float still)
        {
            _still = still;
            MapScene? old = _scene;
            bool isNew = old == null || old.Area != scene.Area;
            if (isNew)
            {
                (_told, _turns, _twists) = (-1, false, false);
                _model.style.display = DisplayStyle.None;
                _drawing.style.visibility = Visibility.Visible;
            }
            else if (_told == scene.Turn) _told = -1;
            else if (_told >= 0 && scene.Side != null)
            {
                // The page was drawn before it knew that the map was turned by hand.
                scene = scene.Side(_told);
                schedule.Execute(Tell).StartingIn(1);
            }
            _scene = scene; // Also when it looks the same, because its buttons are new.
            if (isNew || !_mayMove())
            {
                if (_sky.Apart(scene.Sky) > 0) _drawing.MarkDirtyRepaint();
                _sky = scene.Sky;
                _falling.Show(_mayMove() ? _sky : Sky.Plain);
            }
            else if (_sky.Apart(scene.Sky) > 0) _light.Resume();
            _roaming.Show(scene);
            _roaming.Light(_sky);
            var look = new Vector2(scene.LookX, scene.LookY);
            if (isNew)
            {
                bool known = Left.TryGetValue(scene.Area, out (Vector2 Ground, float Zoom, string Place) left);
                _center = known && (scene.Place.Length == 0 || left.Place == scene.Place) ? PointOf(scene, left.Ground) : look;
                _zoom = known ? left.Zoom : 1;
                _target = null;
                _speed = Vector2.zero;
            }
            else if (_moves && old!.Turn != scene.Turn && !(_turns && Side(_rest) == scene.Turn))
            {
                // The button was tapped. What was in the middle stays there.
                Vector2 middle = _turns ? _middle : GroundAt(old, _target ?? _center);
                int from = _turns ? Mathf.RoundToInt(_rest) : old.Turn, quarters = Side(scene.Turn - from);
                (_target, _speed) = (null, Vector2.zero);
                if (!CanTurn)
                {
                    _center = PointOf(scene, middle);
                    _calm = 0;
                }
                else
                {
                    if (!_turns) StartTurn(old, middle);
                    _rest = from + (quarters == 3 ? -1 : quarters);
                    (_glideFrom, _glideTime, _angleSpeed) = (_angle, 0, 0);
                }
                _motion.Resume();
            }
            else if (_moves && !_turns && scene.Place.Length > 0 && old!.Place != scene.Place)
            {
                _target = look;
                _speed = Vector2.zero;
                _motion.Resume();
            }
            if (!_turns) DrawAll();
            Place();
        }

        /// <summary>Draws the scene again if it looks different now.</summary>
        private void DrawAll()
        {
            if (_scene == null || _drawn == _scene.Key && _colors == Palette.Choice) return;
            _drawn = _scene.Key;
            _colors = Palette.Choice;
            _drawing.style.width = _scene.Width;
            _drawing.style.height = _scene.Height;
            _drawing.MarkDirtyRepaint();
            MakePins(_scene);
            if (_moves && _scene.Side != null) _prepares.ExecuteLater(250);
        }

        // ---- Turning ----------------------------------------------------------------------------------------

        private bool CanTurn => _moves && _mayMove() && _scene?.Side != null;

        private static int Side(float angle) => (Mathf.RoundToInt(angle) % 4 + 4) % 4;

        /// <summary>Loads what the map needs to turn to either side, a little at a time, so nothing waits once the fingers twist.</summary>
        private void Prepare()
        {
            if (_scene?.Side == null || !_moves || _turns || _fingers.Count > 0 || panel == null)
            {
                if (_scene?.Side == null || panel == null) _prepares.Pause();
                return;
            }
            int turn = _scene.Turn;
            _pictures.PrepareShapes();
            for (int i = 1; i < 4; i += 2)
            {
                int side = (turn + i) % 4;
                MapScene next = _scene.Side(side);
                if (_sides[side]?.Key == next.Key) continue;
                _sides[side] = next;
                _ways[side] = _ways[(side + 3) % 4] = null;
                foreach (MapSprite sprite in next.Sprites) _pictures.Prepare(sprite.Name);
                return;
            }
            if (!_pictures.IsReady) return;
            if (_sides[turn]?.Key != _scene.Key)
            {
                _sides[turn] = _scene;
                _ways[turn] = _ways[(turn + 3) % 4] = null;
            }
            foreach (int from in new[] { turn, (turn + 3) % 4 })
            {
                if (_ways[from] != null) continue;
                MapScene last = _sides[from]!, next = _sides[(from + 1) % 4]!;
                if (_making is Making made && made.Last == last && made.Next == next)
                {
                    if (!made.Work.IsCompleted) return;
                    _ways[from] = made.Work.Result;
                    _making = null;
                    continue;
                }
                // It takes longer than one picture of the screen may take, so it is made on the side.
                SpriteShapes shapes = _pictures.Shapes;
                _making = new Making(last, next, Task.Run(() => new TurningMap(last, next, shapes)));
                return;
            }
            _pictures.KeepSides(side => side != (turn + 2) % 4);
            _prepares.Pause();
        }

        private sealed class Making
        {
            public readonly MapScene Last, Next;
            public readonly Task<TurningMap> Work;

            public Making(MapScene last, MapScene next, Task<TurningMap> work)
            {
                (Last, Next, Work) = (last, next, work);
            }
        }

        /// <summary>A way that another thread works on.</summary>
        private Making? _making;

        /// <summary>The way from one side to the one after it. Made here if there was no time to prepare it.</summary>
        private TurningMap Way(int from)
        {
            for (int i = 0; i < 2; i++) _sides[(from + i) % 4] ??= _scene!.Side!((from + i) % 4);
            return _ways[from] ??= new TurningMap(_sides[from]!, _sides[(from + 1) % 4]!, _pictures.Shapes);
        }

        private void StartTurn(MapScene from, Vector2 middle)
        {
            // Prices and signs may have changed since the sides were prepared.
            for (int i = 0; i < 4; i++)
            {
                int side = (from.Turn + i) % 4;
                if (_sides[side] == null || _sides[side]!.Key == (side == from.Turn ? from.Key : from.Side!(side).Key)) continue;
                _sides[side] = null;
                _ways[side] = _ways[(side + 3) % 4] = null;
            }
            _sides[from.Turn] ??= from;
            _turns = true;
            _way = null;
            (_angle, _rest, _angleSpeed, _glideTime) = (from.Turn, from.Turn, 0, -1);
            _middle = middle;
            _placeBefore = from.Place;
            (_target, _speed) = (null, Vector2.zero);
        }

        /// <summary>The map rests on a side. The drawing of it takes over from the model.</summary>
        private void EndTurn()
        {
            int side = Side(_rest);
            MapScene scene = _scene!;
            if (scene.Turn != side) scene = scene.Side!(side);
            bool isByHand = scene != _scene;
            _scene = scene;
            _turns = false;
            _glideTime = -1;
            _center = PointOf(scene, _middle);
            if (scene.Place.Length > 0 && scene.Place != _placeBefore) _target = new Vector2(scene.LookX, scene.LookY);
            DrawAll();
            _pinZoom = 0;
            _drawing.style.visibility = Visibility.Visible; // At the end of the way the model looks just like it.
            _model.style.display = DisplayStyle.None;
            if (!isByHand) return;
            _told = side;
            Tell();
        }

        /// <summary>Lets the page know to which side the fingers turned the map.</summary>
        private void Tell()
        {
            if (_told >= 0 && _scene?.TurnedTo != null) _tapped(_scene.TurnedTo(_told));
        }

        /// <summary>Works out one moment of the way, for the painters and the price tags.</summary>
        private void ShowModel()
        {
            _isStale = false;
            if (!(layout.width > 1) || !(layout.height > 1)) return;
            int from = Mathf.FloorToInt(_angle);
            float part = _angle - from;
            if (_way != null && part == 0 && _way.Next == Side(from)) (from, part) = (from - 1, 1); // Stays with the model it has.
            _way = Way(Side(from));
            _way.Turn(part, _middle.x, _middle.y, layout.width / 2 / _zoom + 2, layout.height / 2 / _zoom + 2);
            TurnedOn = Time.frameCount;
            _painter ??= new TurnPainter();
            if (_painter.Fit(Mathf.RoundToInt(layout.width * scaledPixelsPerPoint), Mathf.RoundToInt(layout.height * scaledPixelsPerPoint))) _model.MarkDirtyRepaint();
            _painter.Draw(_way, _pictures, Tint, layout.width / _zoom, layout.height / _zoom);
            _pins.style.translate = new Translate(layout.width / 2, layout.height / 2);
            _model.style.display = DisplayStyle.Flex; // Only now, so the page never shows an old picture.
            _drawing.style.visibility = Visibility.Hidden;
            for (int i = 0; i < _pins.childCount; i++)
            {
                bool isFound = _way.Finds((int)_pins[i].userData, part, _middle.x, _middle.y, out float x, out float y);
                _pins[i].style.display = isFound ? DisplayStyle.Flex : DisplayStyle.None;
                _pins[i].style.left = x * _zoom;
                _pins[i].style.top = y * _zoom;
            }
        }

        /// <summary>The page shows one picture, whose content changes from frame to frame.</summary>
        private void PaintModel(MeshGenerationContext context)
        {
            if (_painter?.Picture == null) return;
            context.AllocateTempMesh(4, 6, out NativeSlice<Vertex> corners, out NativeSlice<ushort> order);
            Rect all = _model.contentRect;
            Vertex At(float x, float y, float u, float v) => new Vertex { position = new Vector3(x, y, Vertex.nearZ), tint = new Color32(255, 255, 255, 255), uv = new Vector2(u, v) };
            corners[0] = At(0, all.height, 0, 0);
            corners[1] = At(0, 0, 0, 1);
            corners[2] = At(all.width, 0, 1, 1);
            corners[3] = At(all.width, all.height, 1, 0);
            for (int i = 0; i < 6; i++) order[i] = Corners[i];
            context.DrawMesh(corners, order, _painter.Picture, TextureOptions.PremultipliedAlpha | TextureOptions.SkipDynamicAtlas);
        }

        // ---- Drawing ----------------------------------------------------------------------------------------

        private void Paint(MeshGenerationContext context)
        {
            if (_scene == null) return;
            _painted = _sky;
            foreach (MapShape shape in _scene.Shapes) PaintLand(context.painter2D, shape);
            foreach (MapSprite sprite in _scene.Sprites)
            {
                if (!Tint(sprite, out Color32 tint)) continue;
                Texture picture = _pictures.Get(sprite.Name);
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

        /// <summary>The color of a picture under the sky of now.</summary>
        private bool Tint(MapSprite sprite, out Color32 tint)
        {
            tint = sprite.Tint is Ink ink ? Palette.Of(ink) : default;
            if (sprite.Tint != null) return true;
            (float r, float g, float b, float a) = _sky.Of(sprite.Coat, sprite.Hue);
            tint = new Color(r, g, b, a);
            return a > 0;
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
                var holder = new VisualElement { pickingMode = PickingMode.Ignore, userData = pin.Lot };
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

        /// <summary>A price on a plate, whose point is at the bottom in the middle.</summary>
        internal static VisualElement MakePlate(string text, bool light)
        {
            var holder = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
            holder.style.position = Position.Absolute;
            holder.style.alignItems = Align.Center;
            holder.style.translate = new Translate(Length.Percent(-50), Length.Percent(-100));
            Color32 color = Palette.Of(light ? Ink.MainButton : Ink.Background);
            var words = new Label(text) { enableRichText = false, pickingMode = PickingMode.Ignore };
            words.style.whiteSpace = WhiteSpace.NoWrap;
            words.style.fontSize = 13;
            words.style.color = (Color)Palette.Of(light ? Ink.MainButtonText : Ink.Text);
            words.style.marginLeft = words.style.marginRight = words.style.marginTop = words.style.marginBottom = 0;
            words.style.paddingLeft = words.style.paddingRight = 9;
            words.style.paddingTop = words.style.paddingBottom = 5;
            words.style.backgroundColor = (Color)color;
            words.style.borderTopLeftRadius = words.style.borderTopRightRadius = words.style.borderBottomLeftRadius = words.style.borderBottomRightRadius = 7;
            holder.Add(words);
            holder.Add(new Pointer(color));
            return holder;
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
                        Quad(mesh, i, new Vector2(x - half, y), new Vector2(x, y - half), new Vector2(x + half, y), new Vector2(x, y + half), new Color32(255, 255, 255, Palette.Level(100 + 130 * near)));
                    }
                    else
                    {
                        float length = 8 + 10 * near, slant = -0.22f;
                        y = Part(b + time * (560 + 260 * near) / high) * (high + 40) - 20;
                        x = a * (wide + 60) + slant * y;
                        var tip = new Vector2(slant * length, length);
                        var from = new Vector2(x, y);
                        var side = new Vector2(0.5f, 0);
                        Quad(mesh, i, from - side, from + side, from + tip + side, from + tip - side, new Color32(223, 232, 245, Palette.Level(42 + 62 * near)));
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
            if (_turns)
            {
                _isStale = true; // Once a frame is enough, however often the fingers move.
                _motion.Resume();
                return;
            }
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
            _drawing.style.translate = _roaming.style.translate = _pins.style.translate = new Translate(corner.x, corner.y);
            _drawing.style.scale = _roaming.style.scale = new Scale(new Vector2(_zoom, _zoom));
            if (_pinZoom == _zoom) return;
            _pinZoom = _zoom;
            for (int i = 0; i < _scene.Pins.Count; i++)
            {
                _pins[i].style.display = DisplayStyle.Flex;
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
            (_twisted, _pinched, _twists, _pinches) = (0, 0, _turns && _fingers.Count > 1, false);
            if (_twists) (_glideTime, _angleSpeed) = (-1, 0); // The fingers hold a map that is still on its way.
            if (!_turns && _calm >= 1) _motion.Pause();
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
                Pan(step);
            }
            else
            {
                Vector2 other = before;
                foreach (KeyValuePair<int, Vector2> finger in _fingers)
                {
                    if (finger.Key != change.pointerId) other = finger.Value;
                }
                TwoFingers(before, now, other);
            }
            _fingers[change.pointerId] = now;
            KeepInside();
            Place();
            change.StopPropagation();
        }

        /// <summary>Moves the map along the screen, in points.</summary>
        private void Pan(Vector2 step)
        {
            if (_turns) _middle -= Apart(step);
            else _center -= step / _zoom;
        }

        /// <summary>The way on the ground for one on the screen, at the angle the map has now.</summary>
        private Vector2 Apart(Vector2 points)
        {
            (float x, float y) = _scene!.Apart(_angle, points.x / _zoom, points.y / _zoom);
            return new Vector2(x, y);
        }

        /// <summary>What is between two fingers stays between them. They zoom only when they clearly come together or go apart, and turn only when they clearly twist.</summary>
        private void TwoFingers(Vector2 before, Vector2 now, Vector2 other)
        {
            Vector2 middleBefore = (before + other) / 2 - layout.size / 2, middle = (now + other) / 2 - layout.size / 2;
            _speed = Vector2.zero;
            Pan(middle - middleBefore);

            float apart = Mathf.Log(Mathf.Max(20, (now - other).magnitude) / Mathf.Max(20, (before - other).magnitude));
            _pinched += apart;
            if (!_pinches && Mathf.Abs(_pinched) > (_twists ? ZoomsWhileTurning : StartsToZoom)) _pinches = true;
            else if (_pinches)
            {
                float zoom = Mathf.Clamp(_zoom * Mathf.Exp(apart), LeastZoom, MostZoom);
                Pan(middle * (1 - zoom / _zoom)); // Still at the old size.
                _zoom = zoom;
            }

            float twist = Vector2.SignedAngle(before - other, now - other); // Down is up on a screen, so more is to the right.
            _twisted += twist;
            if (!_twists)
            {
                if (Mathf.Abs(_twisted) < (_pinches ? StartsWhileZooming : StartsToTurn) || _scene?.Side == null) return;
                if (!CanTurn)
                {
                    if (Mathf.Abs(_twisted) < CalmTurn) return;
                    int side = Side(_scene.Turn + (_twisted > 0 ? 3 : 1));
                    Vector2 ground = GroundAt(_scene, _center);
                    _scene = _scene.Side(side);
                    _center = PointOf(_scene, ground);
                    _twisted = 0;
                    (_calm, _told, _pinZoom) = (0, side, 0);
                    DrawAll();
                    Tell();
                    _motion.Resume();
                    return;
                }
                _twists = true;
                StartTurn(_scene, GroundAt(_scene, _center));
                _twistedAt = Time.unscaledTime;
                return;
            }
            float quarters = -twist / 90, time = Mathf.Max(Frame / 4, Time.unscaledTime - _twistedAt);
            _twistedAt = Time.unscaledTime;
            Vector2 held = _middle + Apart(middle);
            _angle += quarters;
            _middle = held - Apart(middle);
            _angleSpeed = Mathf.Clamp(Mathf.Lerp(_angleSpeed, quarters / Mathf.Max(time, Frame), 0.3f), -3, 3);
        }

        private void Up(PointerUpEvent change)
        {
            if (!_fingers.ContainsKey(change.pointerId)) return;
            bool tapped = _isTap && _fingers.Count == 1;
            Vector2 at = change.localPosition;
            Lift(change.pointerId);
            if (tapped && _scene != null)
            {
                if (_turns) return;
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
            if (_twists && _fingers.Count < 2)
            {
                // On to the next side if the fingers came far enough or were quick, and back otherwise.
                (_twists, _glideTime) = (false, -1);
                if (Time.unscaledTime - _twistedAt > 0.08f) _angleSpeed = 0;
                float to = _angle + _angleSpeed * Ahead, off = to - _rest;
                _rest = Mathf.Abs(off) <= Enough ? _rest : _rest + Mathf.Sign(off) * Mathf.Max(1, Mathf.Round(Mathf.Abs(off)));
                _motion.Resume();
            }
            if (this.HasPointerCapture(finger)) this.ReleasePointer(finger);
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
            if (_calm < 1)
            {
                _calm = Mathf.Min(1, _calm + time / CalmTakes);
                _cover.style.display = _calm < 1 ? DisplayStyle.Flex : DisplayStyle.None;
                _cover.style.backgroundColor = (Color)Palette.Of(Ink.Background);
                _cover.style.opacity = 1 - _calm;
            }
            if (_turns && !_twists) Glide(time);
            if (_target is Vector2 target && !_turns)
            {
                _center = Vector2.Lerp(_center, target, 1 - Mathf.Exp(-12 * time));
                if ((_center - target).magnitude * _zoom < 0.5f)
                {
                    _center = target;
                    _target = null;
                }
            }
            else if (_speed != Vector2.zero && _fingers.Count == 0)
            {
                Pan(_speed * time);
                KeepInside();
                _speed *= Mathf.Pow(GlidesOn, time);
                if (_speed.magnitude < Slowest) _speed = Vector2.zero;
            }
            if (_turns)
            {
                if (_isStale) ShowModel();
                return;
            }
            Place();
            if (_target == null && _calm >= 1 && (_speed == Vector2.zero || _fingers.Count > 0)) _motion.Pause();
        }

        /// <summary>Brings the map to rest on a side, softly and never past it.</summary>
        private void Glide(float time)
        {
            if (_glideTime >= 0)
            {
                _glideTime += time;
                float part = Mathf.Clamp01(_glideTime / (ButtonTakes * Mathf.Sqrt(Mathf.Max(1, Mathf.Abs(_rest - _glideFrom)))));
                _angle = Mathf.Lerp(_glideFrom, _rest, part * part * part * (part * (part * 6 - 15) + 10));
                if (part >= 1) _angle = _rest;
            }
            else
            {
                _angle = Mathf.SmoothDamp(_angle, _rest, ref _angleSpeed, Rests, float.PositiveInfinity, time);
                if (Mathf.Abs(_angle - _rest) < 0.001f) _angle = _rest;
            }
            if (_angle == _rest)
            {
                ShowModel();
                EndTurn();
            }
            else _isStale = true;
        }

        private void KeepInside()
        {
            if (_scene == null) return;
            if (_turns) _middle = GroundAt(_scene, Inside(PointOf(_scene, _middle)));
            else _center = Inside(_center);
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
