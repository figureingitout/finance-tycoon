using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.World;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace Tycoon.App
{
    /// <summary>
    /// Shows a walk through a neighborhood. A thumb on the left side walks, one on the right looks around, and a tap goes to a place or picks a
    /// building. The walk goes on where it was when the player comes back from another page.
    /// </summary>
    public sealed class WalkView : VisualElement
    {
        /// <summary>In points: how far a finger moves before it is no tap, how far a thumb pushes at the most, and how much further a plate can be tapped.</summary>
        private const float TapDistance = 9, Reach = 52, PlateRoom = 6;

        /// <summary>In seconds, for a tap.</summary>
        private const float TapTime = 0.6f;

        /// <summary>In seconds, for it to get dark at a door, and as long again to get light.</summary>
        private const float DoorTime = 0.3f;

        /// <summary>The part of the width that belongs to the thumb that walks, and how far the view turns for each point a finger moves.</summary>
        private const float WalkingSide = 0.46f, TurnsFor = 0.0052f, TiltsFor = 0.0042f;

        /// <summary>Dots of the picture for each point on the screen: at the start, at the least, and how much goes away at once if the phone can't keep up.</summary>
        private const float Sharp = 2, Coarse = 1.25f, Coarser = 0.25f;

        /// <summary>A frame that takes longer than this many seconds is late, and after so many frames it counts them.</summary>
        private const float Late = 0.024f;
        private const int Counted = 90;

        /// <summary>So many plates at the most, those nearby first. More would hide the street.</summary>
        private const int MostPlates = 7;
        private const float PlatesEvery = 0.12f;

        private static WalkModels? _models;
        private static WalkPeople? _people;
        private static WalkBikes? _bikes;
        private static WalkAnimals? _animals;

        /// <summary>The last walk, for the way back to it.</summary>
        private static (int Town, int Visit, int Goes, Walk Walk)? _last;
        private static float _sharp = Sharp;

        private struct Finger
        {
            public Vector2 From, Now;
            public float Since;
            public bool Walks, HasMoved;
        }

        private readonly Action<PageButton> _tapped;
        private readonly VisualElement _picture = new VisualElement { pickingMode = PickingMode.Ignore }, _plates = new VisualElement { pickingMode = PickingMode.Ignore };
        private readonly VisualElement _stick = Round(2 * Reach + 16, 0.25f), _knob = Round(54, 0.6f);
        private readonly Label _waits = new Label("Opening the street") { pickingMode = PickingMode.Ignore };
        private readonly Dictionary<int, Finger> _fingers = new Dictionary<int, Finger>();
        private readonly Dictionary<int, (WalkSign Sign, VisualElement Plate)> _signs = new Dictionary<int, (WalkSign, VisualElement)>();
        private readonly IVisualElementScheduledItem _motion;
        private Task<WalkTown>? _coming;

        /// <summary>The home that was furnished last, and the dark between the street and the rooms: how dark it is from 0 to 1.</summary>
        private static (string Key, Task<(WalkHome Home, WalkGlow Glow)> Work)? _furnished;
        private readonly VisualElement _dark = new VisualElement { pickingMode = PickingMode.Ignore };
        private float _darkness, _told;
        private WalkPainter? _painter;
        private WalkScene? _scene;
        private Walk? _walk;
        private bool _isReady;

        /// <summary>A room could not be made. Trying again would end the same way.</summary>
        private static bool _isStuck;
        private int _late, _frames;
        private float _untold, _atDoor;
        private float _platesIn;

        public WalkView(Action<PageButton> tapped)
        {
            _tapped = tapped;
            style.overflow = Overflow.Hidden;
            foreach (VisualElement layer in new[] { _picture, _plates })
            {
                layer.style.position = Position.Absolute;
                layer.style.left = layer.style.top = layer.style.right = layer.style.bottom = 0;
                Add(layer);
            }
            _picture.generateVisualContent += Paint;
            _dark.style.position = Position.Absolute;
            _dark.style.left = _dark.style.top = _dark.style.right = _dark.style.bottom = 0;
            _dark.style.backgroundColor = new Color(0.03f, 0.04f, 0.06f, 1);
            _dark.style.display = DisplayStyle.None;
            Add(_dark);
            _waits.style.position = Position.Absolute;
            _waits.style.left = _waits.style.right = 0;
            _waits.style.top = Length.Percent(45);
            _waits.style.unityTextAlign = TextAnchor.MiddleCenter;
            _waits.style.fontSize = 15;
            Add(_waits);
            _stick.Add(_knob);
            _stick.style.display = DisplayStyle.None;
            Add(_stick);
            RegisterCallback<PointerDownEvent>(Down);
            RegisterCallback<PointerMoveEvent>(Move);
            RegisterCallback<PointerUpEvent>(Up);
            RegisterCallback<PointerCancelEvent>(change => Lift(change.pointerId));
            RegisterCallback<PointerCaptureOutEvent>(change => Lift(change.pointerId));
            RegisterCallback<DetachFromPanelEvent>(_ => Leave());
            _motion = schedule.Execute(Step).Every(0);
        }

        /// <summary>The last frame in which somebody walked.</summary>
        internal static int WalkedOn { get; private set; } = -10;

        /// <summary>What the player does on the walk, for how smoothly it runs.</summary>
        internal static string Doing { get; private set; } = "walk";

        private void Leave()
        {
            foreach (int finger in new List<int>(_fingers.Keys)) Lift(finger);
            _painter?.Dispose();
            _painter = null;
            _isReady = false;
        }

        public void Show(WalkScene scene)
        {
            WalkScene? old = _scene;
            _scene = scene;
            string key = WalkTown.KeyOf(scene.Town);
            if (old == null || WalkTown.KeyOf(old.Town) != key) _coming = Open(scene.Town);
            if (old != null && (old.Town.Quote.Index != scene.Town.Quote.Index || old.Visit != scene.Visit))
            {
                _walk = null; // Another neighborhood, or a new start.
                _isReady = false;
                _coming ??= Open(scene.Town);
                _waits.style.display = DisplayStyle.Flex;
            }
            if (!_isReady)
            {
                _waits.style.color = (Color)Palette.Of(Ink.QuietText);
                _waits.text = "Opening the street";
            }
            if (_walk != null) Follow(scene);
            _platesIn = 0;
        }

        /// <summary>Unpacks the buildings on another thread.</summary>
        private static Task<WalkTown> Open(TownView town)
        {
            byte[]? file = null, people = null, bikes = null, animals = null;
            if (_models == null)
            {
                var packed = Resources.Load<TextAsset>("Art/city-models");
                file = packed.bytes;
                Resources.UnloadAsset(packed);
                packed = Resources.Load<TextAsset>("Art/city-people");
                people = packed.bytes;
                Resources.UnloadAsset(packed);
                packed = Resources.Load<TextAsset>("Art/city-rides");
                bikes = packed.bytes;
                Resources.UnloadAsset(packed);
                packed = Resources.Load<TextAsset>("Art/city-animals");
                animals = packed.bytes;
                Resources.UnloadAsset(packed);
            }
            return Task.Run(() =>
            {
                _people ??= new WalkPeople(people!);
                _bikes ??= new WalkBikes(bikes!);
                _animals ??= new WalkAnimals(animals!);
                WalkModels models = _models ??= new WalkModels(file!);
                var walked = new WalkTown(town, models);
                _ = walked.Air; // Worked out here, so that no picture has to wait for it.
                models.Keep(Names(walked));
                return walked;
            });
        }

        private static HashSet<string> Names(WalkTown town)
        {
            var names = new HashSet<string>();
            foreach (WalkModel model in ModelsOf(town)) names.Add(model.Name);
            return names;
        }

        private static HashSet<WalkModel> ModelsOf(WalkTown town)
        {
            var models = new HashSet<WalkModel>();
            for (int row = town.FirstRow; row < town.Rows; row++) for (int column = 0; column < town.Columns; column++) foreach (WalkThing thing in town.Things(column, row)) models.Add(thing.Model);
            return models;
        }

        /// <summary>What the page asks for: another way to see it, or to go somewhere.</summary>
        private void Follow(WalkScene scene)
        {
            _walk!.See(scene.Sight);
            _walk.Bring(scene.Owned.ConvertAll(one => new WalkRide(one.Id, one.Kind, one.Paint)));
            if (scene.Inside != null) Furnish(scene.PlanOf(scene.Inside));
            else if (scene.Picked != null && scene.HasRooms(scene.Picked) && scene.Drives.Length == 0) Furnish(scene.PlanOf(scene.Picked)); // So that nobody has to wait at the door.
            string now = (_walk.Riding ?? _walk.GoingTo)?.Id ?? "";
            if (scene.Drives.Length == 0) _walk.GetOut();
            else if (now != scene.Drives)
            {
                foreach (WalkRide ride in _walk.Rides) if (ride.Id == scene.Drives) _walk.GetIn(ride);
            }
            if (_last is { } last && last.Goes != scene.Goes && scene.Picked != null) _walk.GoTo(scene.Picked);
            _last = (scene.Town.Quote.Index, scene.Visit, scene.Goes, _walk);
        }

        /// <summary>Takes a neighborhood that has been unpacked, a few of its models in every frame.</summary>
        private void Prepare()
        {
            if (_coming == null || !_coming.IsCompleted) return;
            WalkTown town = _coming.Result;
            _painter ??= new WalkPainter(_models!, _people!, _bikes!, _animals!);
            if (!_painter.Prepare(town, 5)) return;
            _painter.Keep(ModelsOf(town));
            _coming = null;
            WalkScene scene = _scene!;
            if (_walk != null) _walk = new Walk(town, _walk); // A building looks different now.
            else if (_last is { } last && last.Town == scene.Town.Quote.Index && last.Visit == scene.Visit) _walk = new Walk(town, last.Walk);
            else
            {
                _walk = new Walk(town, scene.Start);
                _last = null;
            }
            Follow(scene);
            _isReady = true;
            _waits.style.display = DisplayStyle.None;
        }

        // ---- Through the door -------------------------------------------------------------------------------

        private static Task<(WalkHome Home, WalkGlow Glow)> Furnish(WalkHomePlan plan)
        {
            string key = plan.Key;
            if (_furnished is { } last && last.Key == key) return last.Work;
            Task<(WalkHome, WalkGlow)> work = Task.Run(() =>
            {
                var home = new WalkHome(plan);
                return (home, new WalkGlow(home));
            });
            _furnished = (key, work);
            _isStuck = false;
            return work;
        }

        /// <summary>Gets dark, changes places and gets light again. A cut would make one lose track, and flying through a wall makes one dizzy.</summary>
        private void Enter(float seconds)
        {
            LotQuote? to = _scene!.Inside;
            bool isThere = _walk!.Inside?.Lot.Number == to?.Number;
            if (isThere && _darkness <= 0) return;
            _darkness = Mathf.Clamp01(_darkness + (isThere ? -seconds : seconds) / DoorTime);
            bool waits = false;
            if (!isThere && _darkness >= 1)
            {
                if (to == null) _walk.GoOut();
                else
                {
                    _atDoor += seconds;
                    Task<(WalkHome Home, WalkGlow Glow)> work = Furnish(_scene.PlanOf(to));
                    waits = work.Status != TaskStatus.RanToCompletion;
                    if (work.IsFaulted && !_isStuck)
                    {
                        _isStuck = true;
                        _walk.Notes.Add("doors that did not open", 1);
                        Debug.LogException(work.Exception!.InnerException ?? work.Exception); // Once, and not in every frame.
                    }
                    if (!waits)
                    {
                        if (_atDoor > 2) _walk.Notes.Add("doors that took longer than 2 seconds", 1);
                        _atDoor = 0;
                        _walk.GoIn(new WalkInside(work.Result.Home, work.Result.Glow, to, _walk));
                    }
                }
            }
            _dark.style.display = _darkness > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _dark.style.opacity = _darkness;
            _waits.text = _isStuck ? "This door is stuck. Tap Go out." : "Opening the door";
            _waits.style.color = Color.white;
            _waits.style.display = waits ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // ---- From frame to frame ----------------------------------------------------------------------------

        private void Step(TimerState timer)
        {
            if (_scene == null || panel == null) return;
            if (!_isReady || _coming != null) Prepare();
            if (!_isReady || !(layout.width > 1) || !(layout.height > 1)) return;
            Frames.Smooth(0.1f); // Somebody always moves here.
            float seconds = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
            bool wasGoing = _walk!.GoingTo != null;
            Enter(seconds);
            _walk.Step(seconds);
            if (wasGoing && _walk.GoingTo == null && _walk.Riding == null && _scene.GetOut != null) _tapped(_scene.GetOut); // The player walked off instead.
            (WalkedOn, Doing) = (Time.frameCount, WalkNotes.Doing(_walk));
            if ((_untold += seconds) > 2)
            {
                _untold = 0;
                _walk.Notes.Take(_scene.Tell);
            }
            CasinoGame stands = _walk.Table?.Game ?? default;
            _told -= seconds;
            if (stands != _scene.Stands && _scene.At != null && _scene.Inside != null && _darkness <= 0 && _told <= 0)
            {
                _told = 0.5f; // If the app is busy, it is told again.
                _tapped(_scene.At(stands)); // The page offers to play what is in front of the player.
            }
            KeepUp();
            float dots = Mathf.Min(scaledPixelsPerPoint, _sharp);
            if (_painter!.Fit(Mathf.Max(2, Mathf.RoundToInt(layout.width * dots)), Mathf.Max(2, Mathf.RoundToInt(layout.height * dots)))) _picture.MarkDirtyRepaint();
            _painter.Draw(_walk, _scene.Picked);
            PutPlates(seconds);
        }

        /// <summary>Fewer dots instead of jerky steps, on a phone that is too slow for all of them.</summary>
        private void KeepUp()
        {
            _frames++;
            if (Time.unscaledDeltaTime > Late) _late++;
            if (_frames < Counted) return;
            if (_late > Counted / 2)
            {
                if (_sharp > Coarse) _walk!.Notes.Add("times made less sharp to stay fast", 1);
                _sharp = Mathf.Max(Coarse, _sharp - Coarser);
            }
            (_frames, _late) = (0, 0);
        }

        private static readonly ushort[] Corners = { 0, 1, 2, 2, 3, 0 };

        /// <summary>The page shows one picture, whose content changes from frame to frame.</summary>
        private void Paint(MeshGenerationContext context)
        {
            if (_painter?.Picture == null) return;
            context.AllocateTempMesh(4, 6, out NativeSlice<Vertex> corners, out NativeSlice<ushort> order);
            Rect all = _picture.contentRect;
            Vertex At(float x, float y, float u, float v) => new Vertex { position = new Vector3(x, y, Vertex.nearZ), tint = new Color32(255, 255, 255, 255), uv = new Vector2(u, v) };
            corners[0] = At(0, all.height, 0, 0);
            corners[1] = At(0, 0, 0, 1);
            corners[2] = At(all.width, 0, 1, 1);
            corners[3] = At(all.width, all.height, 1, 0);
            for (int i = 0; i < 6; i++) order[i] = Corners[i];
            context.DrawMesh(corners, order, _painter.Picture, TextureOptions.SkipDynamicAtlas);
        }

        // ---- Prices over the buildings ----------------------------------------------------------------------

        private void PutPlates(float seconds)
        {
            float aspect = layout.width / layout.height;
            _platesIn -= seconds;
            if (_platesIn <= 0)
            {
                // Which ones there are is found out now and then. Where they are, in every frame.
                _platesIn = PlatesEvery;
                var near = new List<(float Far, WalkSign Sign)>();
                foreach (WalkSign sign in _scene!.Signs)
                {
                    LotQuote? lot = LotOf(sign.Lot);
                    if (lot != null && _walk!.SignOf(lot, aspect, out _, out _, out float far)) near.Add((sign.Light ? -1 : far, sign));
                }
                if (_scene.Drives.Length == 0)
                {
                    for (int i = 0; i < _scene.Owned.Count; i++)
                    {
                        WalkRide? ride = RideOf(-1 - i);
                        if (ride != null && _walk!.SignOf(ride, aspect, out _, out _, out float far)) near.Add((far, new WalkSign(-1 - i, _scene.Owned[i].Name, true)));
                    }
                }
                near.Sort((a, b) => a.Far.CompareTo(b.Far));
                if (near.Count > MostPlates) near.RemoveRange(MostPlates, near.Count - MostPlates);
                foreach (int lot in new List<int>(_signs.Keys))
                {
                    WalkSign old = _signs[lot].Sign;
                    if (near.Exists(one => one.Sign.Lot == lot && one.Sign.Text == old.Text && one.Sign.Light == old.Light)) continue;
                    _signs[lot].Plate.RemoveFromHierarchy();
                    _signs.Remove(lot);
                }
                foreach ((_, WalkSign sign) in near)
                {
                    if (_signs.ContainsKey(sign.Lot)) continue;
                    VisualElement plate = MapView.MakePlate(sign.Text, sign.Light);
                    _signs[sign.Lot] = (sign, plate);
                    _plates.Add(plate);
                }
            }
            foreach ((int number, (_, VisualElement plate)) in _signs)
            {
                float across = 0, down = 0;
                if (RideOf(number) is WalkRide ride) _walk!.SignOf(ride, aspect, out across, out down, out _);
                else if (LotOf(number) is LotQuote lot) _walk!.SignOf(lot, aspect, out across, out down, out _);
                else continue;
                plate.style.left = across * layout.width;
                plate.style.top = down * layout.height;
            }
        }

        /// <summary>What the player owns has numbers below zero on its plate.</summary>
        private WalkRide? RideOf(int number)
        {
            if (number >= 0 || -1 - number >= _scene!.Owned.Count) return null;
            foreach (WalkRide ride in _walk!.Rides) if (ride.Id == _scene.Owned[-1 - number].Id) return ride;
            return null;
        }

        private LotQuote? LotOf(int number) => _scene!.Town.Lots.Find(lot => lot.Number == number) ?? _scene.Town.Casinos.Find(lot => lot.Number == number) ?? _scene.Town.Dealers.Find(lot => lot.Number == number);

        // ---- Fingers ----------------------------------------------------------------------------------------

        private static VisualElement Round(float size, float strength)
        {
            var round = new VisualElement { pickingMode = PickingMode.Ignore };
            round.style.position = Position.Absolute;
            round.style.width = round.style.height = size;
            round.style.borderTopLeftRadius = round.style.borderTopRightRadius = round.style.borderBottomLeftRadius = round.style.borderBottomRightRadius = size / 2;
            round.style.backgroundColor = new Color(1, 1, 1, strength);
            return round;
        }

        private void Down(PointerDownEvent change)
        {
            if (!_isReady) return;
            Vector2 at = change.localPosition;
            bool walks = _scene!.Sight == WalkSight.Above || at.x < layout.width * WalkingSide;
            foreach (Finger other in _fingers.Values) if (other.Walks) walks = false;
            _fingers[change.pointerId] = new Finger { From = at, Now = at, Since = Time.unscaledTime, Walks = walks };
            this.CapturePointer(change.pointerId);
            change.StopPropagation();
        }

        private void Move(PointerMoveEvent change)
        {
            if (_walk == null || !_fingers.TryGetValue(change.pointerId, out Finger finger)) return;
            Vector2 now = change.localPosition, step = now - finger.Now;
            finger.Now = now;
            if ((now - finger.From).magnitude > TapDistance) finger.HasMoved = true;
            _fingers[change.pointerId] = finger;
            if (!finger.HasMoved) return;
            if (finger.Walks)
            {
                Vector2 push = Vector2.ClampMagnitude(now - finger.From, Reach);
                (_walk.PushRight, _walk.PushAhead) = (push.x / Reach, -push.y / Reach);
                _stick.style.display = DisplayStyle.Flex;
                float half = Reach + 8;
                _stick.style.left = finger.From.x - half;
                _stick.style.top = finger.From.y - half;
                _knob.style.left = half + push.x - 27;
                _knob.style.top = half + push.y - 27;
            }
            else
            {
                _walk.IsLooking = true;
                _walk.Look(step.x * TurnsFor, step.y * TiltsFor);
            }
            change.StopPropagation();
        }

        private void Up(PointerUpEvent change)
        {
            if (!_fingers.TryGetValue(change.pointerId, out Finger finger)) return;
            Vector2 at = change.localPosition;
            Lift(change.pointerId);
            if (!finger.HasMoved && Time.unscaledTime - finger.Since < TapTime) Tap(at);
        }

        private void Tap(Vector2 at)
        {
            if (_walk == null || _scene == null) return;
            foreach ((int number, (_, VisualElement plate)) in _signs)
            {
                Rect place = plate.worldBound;
                Vector2 point = this.LocalToWorld(at);
                if (point.x < place.xMin - PlateRoom || point.x > place.xMax + PlateRoom || point.y < place.yMin - PlateRoom || point.y > place.yMax + PlateRoom) continue;
                if (number < 0) _tapped(_scene.Take(_scene.Owned[-1 - number]));
                else if (LotOf(number) is LotQuote on) _tapped(_scene.Tap(on));
                else continue;
                return;
            }
            if (_walk.Riding == null && _walk.RideAt(at.x / layout.width, at.y / layout.height, layout.width / layout.height) is WalkRide ride && _scene.Owned.Find(one => one.Id == ride.Id) is WalkOwned owned)
            {
                _tapped(_scene.Take(owned));
                return;
            }
            if (_walk.TableAt(at.x / layout.width, at.y / layout.height, layout.width / layout.height) is WalkTable table)
            {
                _walk.GoTo(table);
                return;
            }
            LotQuote? lot = _walk.At(at.x / layout.width, at.y / layout.height, layout.width / layout.height, out (float X, float Y)? ground);
            if (lot != null) _tapped(_scene.Tap(LotOf(lot.Number) ?? lot));
            else if (ground is (float x, float y)) _walk.GoTo(x, y);
        }

        private void Lift(int id)
        {
            if (!_fingers.TryGetValue(id, out Finger finger)) return;
            _fingers.Remove(id);
            if (_walk != null)
            {
                if (finger.Walks) (_walk.PushRight, _walk.PushAhead) = (0, 0);
                else _walk.IsLooking = false;
            }
            if (finger.Walks) _stick.style.display = DisplayStyle.None;
            if (this.HasPointerCapture(id)) this.ReleasePointer(id);
        }
    }
}
