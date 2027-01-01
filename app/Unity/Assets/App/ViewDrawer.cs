using System;
using System.Collections.Generic;
using Tycoon.Charts;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.UIElements.Experimental;

namespace Tycoon.App
{
    /// <summary>
    /// Shows a tree of <see cref="View"/>s. A new tree changes the old elements in place wherever the same view is still
    /// there, so nothing moves under a finger and a text box keeps its cursor.
    /// </summary>
    public sealed class ViewDrawer
    {
        private const float Pressed = 0.6f, Settling = 10;
        private const int EnterFor = 170, SlideFor = 260, RunFor = 600, SwipeFor = 180;

        /// <summary>How much larger something is at the end when it comes nearer, and at the start when it shines.</summary>
        private const float Nearer = 0.05f, Swelling = 0.12f;

        private const int LeaveFor = 450;

        /// <summary>Seconds in which a movement that started a little late still ends smoothly.</summary>
        private const float LateBy = 0.15f;

        /// <summary>How long a finger must stay before a tap repeats, and how often it then does, in milliseconds.</summary>
        private const float RoomAbove = 70, RoomBelow = 60;

        /// <summary>How far a page must be pulled down, and a grip dragged, to do what they do.</summary>
        private const float PullFor = 64, DragFor = 22;
        private const long HoldAfter = 450, HoldEvery = 60, RevealAfter = 80;
        private readonly Action<PageButton> _tapped;
        private readonly Action _typed;
        private readonly Dictionary<int, FontDefinition> _fonts = new Dictionary<int, FontDefinition>();
        private readonly Pictures _pictures = new Pictures();
        private readonly Dictionary<string, Vector2> _places = new Dictionary<string, Vector2>();
        private Node? _top;

        /// <summary>Texts whose amount has just changed, until their view is the new one.</summary>
        private readonly List<(Node Node, double From)> _runs = new List<(Node, double)>();
        private string _revealed = "";

        // What is seen only while something has scrolled out of sight, or only while it has not, and that something.
        private readonly List<Node> _followers = new List<Node>();
        private VisualElement? _followed;

        /// <param name="typed">Called when something was typed that the page depends on.</param>
        public ViewDrawer(Action<PageButton> tapped, Action typed)
        {
            _tapped = tapped;
            _typed = typed;
            foreach ((int weight, string name) in new[] { (400, "Regular"), (500, "Medium"), (600, "SemiBold") })
                _fonts[weight] = FontDefinition.FromFont(Resources.Load<Font>("Fonts/Inter-" + name));
            Root.style.flexGrow = 1;
            Root.pickingMode = PickingMode.Ignore;
            Root.style.unityFontDefinition = _fonts[400];
        }

        public VisualElement Root { get; } = new VisualElement();

        /// <summary>Whether what is new may move into place. Otherwise it is there at once.</summary>
        public bool Moves { get; set; }

        /// <summary>True while a finger is on a button.</summary>
        public bool IsPressed { get; private set; }

        /// <returns>True if elements came or went, not only their words and colors.</returns>
        public bool Show(View view)
        {
            bool changed = true;
            if (_top != null && Fits(_top.View, view)) changed = Update(_top, view);
            else
            {
                Root.Clear();
                IsPressed = false;
                _top = Make(view);
                Root.Add(_top.Element);
            }
            Reveal(_top);
            _followers.Clear();
            _followed = null;
            LookForFollowers(_top);
            _followed = _followers.Count == 0 ? null : FindKey(_top, _followers[0].View.OnceGone + _followers[0].View.UntilGone)?.Element;
            Follow();
            if (_pictures.HasScenes && !HasScene()) Root.schedule.Execute(DropScenes).ExecuteLater(2 * LeaveFor);
            return changed;
        }

        /// <summary>Scrolls once to what a lesson points at. After that the player can scroll away from it.</summary>
        private void Reveal(Node top)
        {
            Node? shown = Find(top);
            if (shown == null) _revealed = "";
            if (shown == null || shown.View.Reveal == _revealed) return;
            _revealed = shown.View.Reveal;
            VisualElement element = shown.Element;

            // A new page has no sizes yet.
            element.schedule.Execute(() => BringIntoView(element)).ExecuteLater(RevealAfter);
        }

        /// <summary>Puts a block that is not in view near the top, so that what follows it can be read too.</summary>
        private static void BringIntoView(VisualElement element)
        {
            ScrollView? scroll = element.GetFirstAncestorOfType<ScrollView>();
            if (scroll == null) return;
            Frames.Smooth(LateBy);
            Rect block = element.worldBound, room = scroll.contentViewport.worldBound;
            if (block.yMin >= room.yMin && block.yMax + RoomBelow <= room.yMax) return;
            float above = Mathf.Clamp(room.height - block.height - RoomBelow, 0, RoomAbove);
            float most = Mathf.Max(0, scroll.contentContainer.worldBound.height - room.height);
            scroll.scrollOffset = new Vector2(scroll.scrollOffset.x, Mathf.Clamp(scroll.scrollOffset.y + block.yMin - room.yMin - above, 0, most));
        }

        private static Node? Find(Node node)
        {
            if (node.View.Reveal.Length > 0) return node;
            foreach (Node child in node.Children)
            {
                Node? found = Find(child);
                if (found != null) return found;
            }
            return null;
        }

        private void LookForFollowers(Node node)
        {
            if (node.View.OnceGone.Length + node.View.UntilGone.Length > 0) _followers.Add(node);
            foreach (Node child in node.Children) LookForFollowers(child);
        }

        private static Node? FindKey(Node node, string key)
        {
            if (node.View.Key == key) return node;
            foreach (Node child in node.Children)
            {
                Node? found = FindKey(child, key);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>Shows a small price at the top once the large one has scrolled away, and what stood there before once it is back.</summary>
        private void Follow()
        {
            if (_followed == null) return;
            ScrollView? scroll = _followed.GetFirstAncestorOfType<ScrollView>();
            bool isGone = scroll != null && _followed.layout.height > 0 && _followed.worldBound.yMax <= scroll.contentViewport.worldBound.yMin;
            foreach (Node node in _followers) node.Element.style.opacity = isGone == (node.View.OnceGone.Length > 0) ? 1 : 0;
        }

        /// <summary>What VoiceOver should offer, in reading order. With a sheet open, only the sheet and what is above it.</summary>
        public List<(View View, VisualElement Element, string Words)> Spoken()
        {
            var all = new List<(View, VisualElement, string)>();
            if (_top == null) return all;
            int sheet = _top.Children.FindIndex(child => child.View.Key == "sheet-place");
            for (int i = Math.Max(0, sheet); i < _top.Children.Count; i++) Collect(_top.Children[i], all);

            // The dimmed page behind a sheet also closes it, but the sheet has a button that says so.
            int scrim = all.FindIndex(item => item.Item1.Key == "scrim");
            if (scrim >= 0) all.RemoveAt(scrim);
            return all;
        }

        private static void Collect(Node node, List<(View, VisualElement, string)> all)
        {
            if (node.View.Spoken.Length > 0)
            {
                string words = node.Element is ChartView chart && node.View.Spoken == "chart" ? chart.Summary : Worded(node.View.Spoken);
                all.Add((node.View, node.Element, words));
            }
            foreach (Node child in node.Children) Collect(child, all);
        }

        // ---- Making and changing elements -------------------------------------------------------------------

        private sealed class Node
        {
            public View View = null!;
            public VisualElement Element = null!;
            public readonly List<Node> Children = new List<Node>();

            /// <summary>What was last typed or shown in a text box.</summary>
            public string Typed = "";

            /// <summary>The amount that a text shows right now, while it runs to the one of its view.</summary>
            public double Shown;
            public ValueAnimation<float>? Running;
        }

        /// <summary>True if an element made for one view can show the other.</summary>
        private static bool Fits(View old, View next) =>
            old.Kind == next.Kind && old.Key == next.Key && old.Scrolls == next.Scrolls && (old.Tap == null) == (next.Tap == null) && old.Field?.Numeric == next.Field?.Numeric && old.Field?.Long == next.Field?.Long && old.Moves == next.Moves && (old.Enters == Entrance.Rises) == (next.Enters == Entrance.Rises);

        private Node Make(View view)
        {
            var node = new Node { View = view };
            node.Element = view.Kind == ViewKind.Text ? new Label { enableRichText = false } : view.Kind == ViewKind.Icon ? new IconView() : view.Kind == ViewKind.Chart ? new ChartView(_tapped)
                : view.Kind == ViewKind.Map ? new MapView(view.Moves, _pictures, () => Moves, _tapped) : view.Kind == ViewKind.Field ? MakeField(node) : view.Scrolls ? MakeScroller(node) : view.Kind == ViewKind.Picture && view.Enters == Entrance.Rises ? new RisingPicture() : new VisualElement();
            Style(node, null, view);
            if (view.Tap != null) Press(node);
            foreach (View child in view.Children)
            {
                Node made = Make(child);
                node.Children.Add(made);
                node.Element.Add(made.Element);
            }
            return node;
        }

        private bool Update(Node node, View next)
        {
            bool changed = false;
            Style(node, node.View, next);
            node.View = next;
            foreach ((Node running, double from) in _runs) Run(running, from);
            _runs.Clear();
            for (int i = 0; i < next.Children.Count; i++)
            {
                if (i < node.Children.Count && Fits(node.Children[i].View, next.Children[i]))
                {
                    changed |= Update(node.Children[i], next.Children[i]);
                    continue;
                }
                changed = true;

                // When something in the middle went away, what follows can keep its element.
                int same = next.Children[i].Key.Length == 0 ? -1 : node.Children.FindIndex(Math.Min(i, node.Children.Count), child => Fits(child.View, next.Children[i]));
                if (same > i)
                {
                    for (int gone = same - 1; gone >= i; gone--) Remove(node, gone);
                    Update(node.Children[i], next.Children[i]);
                    continue;
                }
                Node made = Make(next.Children[i]);
                bool stays = i < node.Children.Count && next.Children.FindIndex(i + 1, view => Fits(node.Children[i].View, view)) >= 0;
                if (i < node.Children.Count && !stays) Remove(node, i);
                node.Children.Insert(i, made);
                node.Element.Insert(i, made.Element);
                if (Moves) Enter(made);
            }
            while (node.Children.Count > next.Children.Count)
            {
                Remove(node, node.Children.Count - 1);
                changed = true;
            }
            return changed;
        }

        /// <summary>Lets something new come in. On a new sheet, the page on it comes along and does not move by itself.</summary>
        private static void Enter(Node node)
        {
            VisualElement element = node.Element;
            View view = node.View;
            if (view.AmountFrom is long from) Run(node, from);
            switch (view.Enters)
            {
                case Entrance.Fades:
                case Entrance.Settles:
                case Entrance.Sinks:
                    float way = view.Enters == Entrance.Settles ? Settling : view.Enters == Entrance.Sinks ? -2 * Settling : 0;
                    Animate(element, view.After, view.Lasts > 0 ? view.Lasts : view.Enters == Entrance.Sinks ? 3 * EnterFor : EnterFor, part =>
                    {
                        element.style.opacity = part;
                        element.style.translate = part >= 1 ? new StyleTranslate(StyleKeyword.Null) : new Translate(0, way * (1 - part));
                    });
                    break;
                case Entrance.Slides:
                    Animate(element, view.After, view.Lasts > 0 ? view.Lasts : SlideFor, part => element.style.translate = part >= 1 ? new StyleTranslate(StyleKeyword.Null) : new Translate(0, Length.Percent(100 * (1 - part))));
                    return;
                case Entrance.Rises:
                    var picture = (RisingPicture)element;
                    Animate(element, view.After, view.Lasts, picture.Rise, false);
                    return;
                case Entrance.Nears:
                    // It stays nearer. Going back at the end would be seen.
                    Animate(element, view.After, view.Lasts, part => element.style.scale = new Scale(Vector2.one * (1 + Nearer * part)));
                    foreach (Node child in node.Children) Enter(child);
                    return;
                case Entrance.Shines:
                    Shine(element);
                    break;
                default:
                    foreach (Node child in node.Children) Enter(child);
                    return;
            }

            // Whatever comes in as one still lets its amounts run.
            foreach (Node child in node.Children) RunAll(child);
        }

        private static void RunAll(Node node)
        {
            if (node.View.AmountFrom is long from) Run(node, from);
            foreach (Node child in node.Children) RunAll(child);
        }

        /// <param name="put">Shows a part of the way, from 0 to 1. It is called at once, so that nothing flashes up before it starts.</param>
        private static void Animate(VisualElement element, int after, int lasts, Action<float> put, bool eases = true)
        {
            put(0);
            Frames.Smooth((after + lasts) / 1000f + LateBy);
            void Start() => element.experimental.animation.Start(0, 1, lasts, (_, part) => put(part)).Ease(eases ? Easing.OutCubic : Easing.Linear).OnCompleted(() => put(1));
            if (after > 0) element.schedule.Execute(Start).ExecuteLater(after);
            else Start();
        }

        /// <summary>A little too large at first, and a light runs over it once.</summary>
        private static void Shine(VisualElement element)
        {
            const int settles = 320, lightAfter = 180, lightTakes = 750;
            Animate(element, 0, settles, part =>
            {
                element.style.opacity = Mathf.Min(1, part * 2);
                element.style.scale = part >= 1 ? new StyleScale(StyleKeyword.Null) : new Scale(Vector2.one * (1 + Swelling * (1 - part)));
            });
            var light = new VisualElement { pickingMode = PickingMode.Ignore };
            light.style.position = Position.Absolute;
            light.style.top = light.style.bottom = -30;
            light.style.width = 46;
            light.style.rotate = new Rotate(18);
            light.style.backgroundColor = new Color(1, 1, 1, 0.45f);
            element.Add(light);
            Animate(light, lightAfter, lightTakes, part =>
            {
                light.style.left = Length.Percent(-25 + 150 * part);
                if (part >= 1) light.RemoveFromHierarchy();
            });
        }

        /// <summary>Runs a text from an amount to the one of its view, wherever that is by then.</summary>
        private static void Run(Node node, double from)
        {
            View view = node.View;
            var label = (Label)node.Element;
            node.Running?.Stop();
            node.Running = null;
            void Put(float part)
            {
                long to = node.View.Amount!.Value;
                node.Shown = part >= 1 ? to : from + (to - from) * part;
                label.text = part >= 1 ? node.View.Words : node.View.Reads!((long)node.Shown);
            }
            void Start()
            {
                ValueAnimation<float> running = label.experimental.animation.Start(0, 1, view.AmountTakes > 0 ? view.AmountTakes : RunFor, (_, part) => Put(part)).Ease(Easing.OutCubic).KeepAlive();
                node.Running = running;
                running.OnCompleted(() =>
                {
                    Put(1);
                    if (node.Running == running) node.Running = null;
                });
            }
            Put(0);
            Frames.Smooth((view.After + (view.AmountTakes > 0 ? view.AmountTakes : RunFor)) / 1000f + LateBy);
            if (view.After > 0) label.schedule.Execute(Start).ExecuteLater(view.After);
            else Start();
        }

        private void Remove(Node node, int index)
        {
            Node gone = node.Children[index];
            node.Children.RemoveAt(index);
            if (!Moves || !IsScene(gone.View))
            {
                gone.Element.RemoveFromHierarchy();
                return;
            }

            // A scene fades away, over everything else and without catching touches.
            gone.Element.BringToFront();
            foreach (VisualElement part in gone.Element.Query().ToList()) part.pickingMode = PickingMode.Ignore;
            Animate(gone.Element, 0, LeaveFor, part =>
            {
                gone.Element.style.opacity = 1 - part;
                if (part >= 1) gone.Element.RemoveFromHierarchy();
            });
        }

        private void Press(Node node)
        {
            VisualElement element = node.Element;
            IVisualElementScheduledItem? holding = null;
            bool held = false;
            void Release()
            {
                holding?.Pause();
                element.style.opacity = 1;
                IsPressed = false;
            }
            element.AddManipulator(new Clickable(() =>
            {
                Release();

                // Letting go after holding is not one more tap.
                if (!held) _tapped(node.View.Tap!);
                held = false;
            }));
            float pressedAt = 0;
            element.RegisterCallback<PointerMoveEvent>(change =>
            {
                if (!IsPressed || held || !node.View.Drags || Mathf.Abs(change.position.y - pressedAt) < DragFor) return;
                held = true;
                Release();
                _tapped(node.View.Tap!);
            }, TrickleDown.TrickleDown);
            element.RegisterCallback<PointerDownEvent>(change =>
            {
                IsPressed = true;
                held = false;
                pressedAt = change.position.y;
                if (node.View.Repeats)
                {
                    holding ??= element.schedule.Execute(() =>
                    {
                        held = true;
                        _tapped(node.View.Tap!);
                    }).Every(HoldEvery);
                    holding.ExecuteLater(HoldAfter);
                }
                if (node.View.Key != "scrim" && !IsScene(node.View)) element.style.opacity = Pressed;
            }, TrickleDown.TrickleDown);
            if (node.View.Swiped != null) Swipe(node, () => held = true);
            if (element is ChartView chart) chart.Slid = () => held = true;
            element.RegisterCallback<PointerUpEvent>(_ => Release(), TrickleDown.TrickleDown);
            element.RegisterCallback<PointerCancelEvent>(_ => Release(), TrickleDown.TrickleDown);
            element.RegisterCallback<PointerCaptureOutEvent>(_ => Release());
            element.RegisterCallback<DetachFromPanelEvent>(_ => Release());
        }

        // In points: how far a finger moves before something comes along, and how far it has to go to be put away.
        private const float SwipeStarts = 6, SwipedAside = 70, SwipedUp = 26;

        /// <summary>It follows the finger up or to the side. Far enough, it flies on and is gone. Otherwise it goes back to its place.</summary>
        /// <param name="moves">Told once the finger has moved, so that letting go is no tap.</param>
        private void Swipe(Node node, Action moves)
        {
            VisualElement element = node.Element;
            Vector2 from = default, way = default;
            bool isDown = false, isMoving = false;
            void Put(Vector2 at)
            {
                element.style.translate = at == Vector2.zero ? new StyleTranslate(StyleKeyword.Null) : new Translate(at.x, at.y);
            }
            void End(bool isOver)
            {
                bool away = isOver && isMoving && (Mathf.Abs(way.x) > SwipedAside || way.y < -SwipedUp);
                bool wasMoving = isMoving;
                isDown = isMoving = false;
                if (!wasMoving) return;
                Vector2 start = way, end = !away ? Vector2.zero : Mathf.Abs(way.x) > SwipedAside ? new Vector2(Mathf.Sign(way.x) * element.panel.visualTree.layout.width, way.y) : new Vector2(way.x, -element.worldBound.yMax);
                element.experimental.animation.Start(0, 1, SwipeFor, (_, part) => Put(Vector2.Lerp(start, end, part))).Ease(Easing.OutCubic).OnCompleted(() =>
                {
                    if (!away)
                    {
                        Put(Vector2.zero);
                        return;
                    }

                    // If a new message has taken its place meanwhile, that one is shown in full.
                    if (node.View.Swiped != null) _tapped(node.View.Swiped);
                    element.schedule.Execute(() => Put(Vector2.zero));
                });
            }
            element.RegisterCallback<PointerDownEvent>(change =>
            {
                from = change.position;
                way = Vector2.zero;
                isDown = true;
            }, TrickleDown.TrickleDown);
            element.RegisterCallback<PointerMoveEvent>(change =>
            {
                if (!isDown) return;
                Vector2 moved = (Vector2)change.position - from;
                if (!isMoving && moved.magnitude < SwipeStarts) return;
                if (!isMoving)
                {
                    isMoving = true;
                    moves();
                }

                // Downward it only gives a little, which says that this is not the way.
                way = new Vector2(moved.x, moved.y > 0 ? moved.y * 0.15f : moved.y);
                Put(way);
            }, TrickleDown.TrickleDown);
            element.RegisterCallback<PointerUpEvent>(_ => End(true), TrickleDown.TrickleDown);
            element.RegisterCallback<PointerCancelEvent>(_ => End(false), TrickleDown.TrickleDown);
        }

        private ScrollView MakeScroller(Node node)
        {
            View view = node.View;
            var scroller = new ScrollView(ScrollViewMode.Vertical)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Hidden, verticalScrollerVisibility = ScrollerVisibility.Hidden, touchScrollBehavior = ScrollView.TouchScrollBehavior.Elastic,
            };
            scroller.contentContainer.style.flexShrink = 0;

            // On a sheet the content decides the height, up to what fits.
            if (view.Grow <= 0) scroller.contentContainer.RegisterCallback<GeometryChangedEvent>(change => scroller.style.flexBasis = change.newRect.height);

            scroller.verticalScroller.valueChanged += _ => Follow();
            scroller.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => Follow());

            // Pulling the page down past its top. Rolling back to the top by itself is no pull.
            bool isHeld = false;
            scroller.RegisterCallback<PointerDownEvent>(_ => isHeld = true, TrickleDown.TrickleDown);
            scroller.RegisterCallback<PointerUpEvent>(_ => isHeld = false, TrickleDown.TrickleDown);
            scroller.RegisterCallback<PointerCancelEvent>(_ => isHeld = false, TrickleDown.TrickleDown);
            scroller.verticalScroller.valueChanged += value =>
            {
                Frames.Smooth(LateBy);
                if (!isHeld || value > -PullFor || node.View.Pulled == null) return;
                isHeld = false;
                _tapped(node.View.Pulled);
            };

            // Going back shows a long list where it was left.
            string key = view.Key;
            scroller.RegisterCallback<DetachFromPanelEvent>(_ => _places[key] = scroller.scrollOffset);
            if (view.Returned && _places.TryGetValue(key, out Vector2 place))
            {
                void Restore(GeometryChangedEvent change)
                {
                    scroller.contentContainer.UnregisterCallback<GeometryChangedEvent>(Restore);
                    scroller.scrollOffset = place;
                }
                scroller.contentContainer.RegisterCallback<GeometryChangedEvent>(Restore);
            }
            return scroller;
        }

        /// <summary>
        /// Scrolls until a box to type in can be seen. The keyboard takes up to half of the phone, and the page gets that much
        /// shorter only when it is drawn again, so this waits a moment.
        /// </summary>
        public static void KeepInSight(VisualElement box) => box.schedule.Execute(() =>
        {
            var scroller = box.GetFirstAncestorOfType<ScrollView>();
            if (scroller == null || box.panel == null) return;
            Rect seen = scroller.contentViewport.worldBound, at = box.worldBound;
            float under = at.yMax + RoomAroundBox - seen.yMax, over = seen.yMin + RoomAroundBox - at.yMin;
            if (under > 0) scroller.scrollOffset += new Vector2(0, under);
            else if (over > 0) scroller.scrollOffset -= new Vector2(0, over);
        }).ExecuteLater(MomentToDraw);

        private const float RoomAroundBox = 64;
        private const long MomentToDraw = 120;

        private TextField MakeField(Node node)
        {
            FieldItem item = node.View.Field!;
            var box = new TextField { value = item.Value, maxLength = item.MostLetters };
            node.Typed = item.Value;
            box.keyboardType = item.Numeric ? TouchScreenKeyboardType.DecimalPad : TouchScreenKeyboardType.Default;
            box.hideMobileInput = true;
            box.multiline = item.Long;
            box.selectAllOnFocus = item.Numeric;
            box.selectAllOnMouseUp = item.Numeric;
            box.textEdition.placeholder = Worded(item.Hint);
            VisualElement inside = box.Q(TextField.textInputUssName);
            inside.style.backgroundColor = Color.clear;
            inside.style.borderTopWidth = inside.style.borderBottomWidth = inside.style.borderLeftWidth = inside.style.borderRightWidth = 0;
            inside.style.paddingTop = inside.style.paddingBottom = inside.style.paddingLeft = inside.style.paddingRight = 0;
            if (item.Long)
            {
                box.style.whiteSpace = inside.style.whiteSpace = WhiteSpace.PreWrap;
                inside.style.unityTextAlign = TextAnchor.UpperLeft;
                box.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            }
            inside.style.color = (Color)Palette.Of(Ink.Text);
            string before = item.Value;
            box.RegisterCallback<FocusInEvent>(_ =>
            {
                before = box.value;
                KeepInSight(box);
            });
            box.RegisterValueChangedCallback(change =>
            {
                // Many close Android's keyboard with the back button. Unity takes that as giving up and puts back what was there before.
                TouchScreenKeyboard? keyboard = box.textEdition.touchScreenKeyboard;
                if (PhoneFeel.IsAndroid && change.newValue == before && (keyboard == null || keyboard.status == TouchScreenKeyboard.Status.Canceled))
                {
                    box.SetValueWithoutNotify(change.previousValue);
                    return;
                }
                node.Typed = change.newValue;
                node.View.Field!.Typed(change.newValue);
                if (node.View.Field.Refreshes) _typed();
            });
            return box;
        }

        private static string Worded(string text) => PhoneFeel.IsAndroid ? AndroidWords.For(text) : text;

        // ---- Style ------------------------------------------------------------------------------------------

        /// <summary>Sets what differs from the old view, or everything if there is none.</summary>
        private void Style(Node node, View? old, View view)
        {
            VisualElement element = node.Element;
            IStyle style = element.style;
            if (old == null) SetPlace(element, view);
            else if (!SamePlace(old, view)) SetPlace(element, view);

            // Colors are always set, because the player can choose others. Unity skips values that did not change.
            Color fill = view.Fill is Ink ink ? (Color)Palette.Of(ink) : Color.clear;
            fill.a *= view.FillStrength;
            if (view.FillColor.Length > 0) ColorUtility.TryParseHtmlString("#" + view.FillColor, out fill);
            style.backgroundColor = fill;
            if (view.FillTop is Ink top)
            {
                style.backgroundImage = new StyleBackground(Palette.Sky(top, view.Fill!.Value));
                style.backgroundSize = new BackgroundSize(new Length(100, LengthUnit.Percent), new Length(View.SkyHeight, LengthUnit.Pixel));
                style.backgroundRepeat = new BackgroundRepeat(Repeat.NoRepeat, Repeat.NoRepeat);
                style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Top);
            }
            if (view.Line is Ink line)
            {
                Color color = Palette.Of(line);
                style.borderTopColor = style.borderBottomColor = style.borderLeftColor = style.borderRightColor = color;
                style.borderTopWidth = view.LineTop || view.LineAround ? view.LineWidth : 0;
                style.borderBottomWidth = view.LineBottom || view.LineAround ? view.LineWidth : 0;
                style.borderLeftWidth = style.borderRightWidth = view.LineAround ? view.LineWidth : 0;
            }
            else if (old?.Line != null) style.borderTopWidth = style.borderBottomWidth = style.borderLeftWidth = style.borderRightWidth = 0;

            // Touches fall through to whatever scrolls, except on buttons, boxes, charts and solid panels.
            element.pickingMode = view.Tap != null || view.Scrolls || view.Kind == ViewKind.Field || view.Kind == ViewKind.Map || (view.Kind == ViewKind.Chart && !view.IsStill) || (view.Fill != null && view.Key.Length > 0) ? PickingMode.Position : PickingMode.Ignore;

            switch (view.Kind)
            {
                case ViewKind.Text:
                    var label = (Label)element;
                    if (view.Amount is long amount && old?.Amount is long before && Moves)
                    {
                        // While it already runs, it goes on from where it is.
                        if (amount != before) _runs.Add((node, node.Running != null ? node.Shown : before));
                    }
                    else if (label.text != Worded(view.Words)) label.text = Worded(view.Words);
                    style.color = (Color)Palette.Of(view.Ink);
                    if (old == null || old.Size != view.Size) style.fontSize = view.Size;
                    if (old == null || old.Weight != view.Weight) style.unityFontDefinition = _fonts[view.Weight];
                    if (old == null || old.OneLine != view.OneLine) style.whiteSpace = view.OneLine ? WhiteSpace.Pre : WhiteSpace.PreWrap;
                    if (old == null || old.Align != view.Align) style.unityTextAlign = view.Align == Place.Center ? TextAnchor.UpperCenter : view.Align == Place.End ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
                    break;
                case ViewKind.Icon:
                    ((IconView)element).Show(view.Name, Palette.Of(view.Ink), view.Size, view.Solid);
                    break;
                case ViewKind.Chart:
                    ((ChartView)element).Show(view.Draw!, view.Slide, view.Lives, view.Skips);
                    break;
                case ViewKind.Map:
                    ((MapView)element).Show(view.Map!, view.Zoom);
                    break;
                case ViewKind.Picture:
                    if (old != null && old.Name == view.Name && _pictures.Holds(view.Name)) break;
                    if (element is RisingPicture rising) rising.Show(_pictures.Get(view.Name));
                    else
                    {
                        Texture picture = _pictures.Get(view.Name);
                        style.backgroundImage = new StyleBackground(picture is RenderTexture painted ? Background.FromRenderTexture(painted) : Background.FromTexture2D((Texture2D)picture));
                        style.backgroundSize = new BackgroundSize(view.Crops ? BackgroundSizeType.Cover : BackgroundSizeType.Contain);
                        style.backgroundRepeat = new BackgroundRepeat(Repeat.NoRepeat, Repeat.NoRepeat);
                        style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Center);
                        style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Center);
                    }
                    break;
                case ViewKind.Field:
                    var box = (TextField)element;
                    style.fontSize = view.Size;

                    // The page may fill the box in itself, such as with today's price.
                    if (view.Field!.Value != node.Typed)
                    {
                        node.Typed = view.Field.Value;
                        box.SetValueWithoutNotify(view.Field.Value);
                    }
                    if (old == null || old.Name != view.Name) box.textEdition.placeholder = Worded(view.Name);
                    break;
            }
        }

        private static bool IsScene(View view) => view.Key.StartsWith(PageLayout.MomentKey, StringComparison.Ordinal);
        private bool HasScene() => _top != null && _top.Children.Exists(child => IsScene(child.View));

        private void DropScenes()
        {
            if (!HasScene()) _pictures.DropScenes();
        }

        private static bool Same(Edges a, Edges b) => a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom && a.Left == b.Left;

        private static bool SamePlace(View a, View b) => a.Row == b.Row && a.Wraps == b.Wraps && a.Grow == b.Grow && a.Shrink == b.Shrink && a.Width == b.Width && a.Height == b.Height && a.MinWidth == b.MinWidth
            && a.MinHeight == b.MinHeight && a.MaxHeight == b.MaxHeight && a.WidthShare == b.WidthShare && Same(a.Padding, b.Padding) && Same(a.Margin, b.Margin) && a.Along == b.Along && a.Across == b.Across
            && a.Covers == b.Covers && a.Corner == b.Corner && a.TopCornersOnly == b.TopCornersOnly;

        private static StyleLength Points(float value) => value < 0 ? new StyleLength(StyleKeyword.Null) : new StyleLength(value);

        private static void SetPlace(VisualElement element, View view)
        {
            IStyle style = element.style;
            style.flexDirection = view.Row ? FlexDirection.Row : FlexDirection.Column;
            style.flexWrap = view.Wraps ? Wrap.Wrap : Wrap.NoWrap;
            style.alignContent = Align.FlexStart;
            style.flexGrow = view.Grow;
            style.flexShrink = view.Shrink;
            style.width = view.WidthShare >= 0 && view.Width < 0 ? Length.Percent(view.WidthShare * 100) : Points(view.Width);
            style.height = Points(view.Height);
            style.minWidth = view.MinWidth < 0 ? 0 : view.MinWidth;
            style.minHeight = view.MinHeight < 0 ? 0 : view.MinHeight;
            style.maxHeight = Points(view.MaxHeight);
            style.overflow = view.Clips || view.Scrolls || view.Kind == ViewKind.Map ? Overflow.Hidden : Overflow.Visible;
            style.paddingTop = view.Padding.Top;
            style.paddingRight = view.Padding.Right;
            style.paddingBottom = view.Padding.Bottom;
            style.paddingLeft = view.Padding.Left;
            style.marginTop = view.Margin.Top;
            style.marginRight = view.Margin.Right;
            style.marginBottom = view.Margin.Bottom;
            style.marginLeft = view.Margin.Left;
            style.justifyContent = view.Along == Place.Center ? Justify.Center : view.Along == Place.End ? Justify.FlexEnd : view.Along == Place.Between ? Justify.SpaceBetween : Justify.FlexStart;
            style.alignItems = view.Across == Place.Center ? Align.Center : view.Across == Place.End ? Align.FlexEnd : view.Across == Place.Start ? Align.FlexStart : Align.Stretch;
            if (view.Covers)
            {
                style.position = Position.Absolute;
                style.left = style.top = style.right = style.bottom = 0;
            }
            style.borderTopLeftRadius = style.borderTopRightRadius = view.Corner;
            style.borderBottomLeftRadius = style.borderBottomRightRadius = view.TopCornersOnly ? 0 : view.Corner;
        }
    }
}
