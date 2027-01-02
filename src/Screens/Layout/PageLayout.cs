using System;
using System.Collections.Generic;
using Tycoon.Charts;
using Tycoon.Sim.Core;

namespace Tycoon.Screens.Layout
{
    /// <summary>What the phone says about how to show things.</summary>
    public sealed class LayoutOptions
    {
        /// <summary>Points from edge to edge, without the safe area.</summary>
        public float Width = 390;

        /// <summary>The iPhone's text size setting, where 1 is normal.</summary>
        public float TextScale = 1;

        /// <summary>The iPhone's bold text setting.</summary>
        public bool Bold;

        /// <summary>Points from top to bottom, with the safe area.</summary>
        public float Height = 844;

        /// <summary>What the clock, the rounded corners and the home bar need.</summary>
        public Edges Safe;

        /// <summary>True while the phone is held sideways.</summary>
        public bool Sideways => Width > Height;
    }

    /// <summary>
    /// Turns pages into views. This is the only place that knows sizes and spacing, so every screen looks alike and
    /// one test can check all of them.
    /// </summary>
    public sealed partial class PageLayout
    {
        /// <summary>Apple's smallest comfortable touch size.</summary>
        public const float Touch = 44;
        public const float SmallestText = 11;

        private const float Side = 18;

        /// <summary>About how wide a letter is, as a part of the size of the text.</summary>
        private const float WideLetter = 0.62f;

        /// <summary>From the edge of the phone to a panel, and from there to what is on it. Together they are <see cref="Side"/>, so all text starts at the same place.</summary>
        private const float PanelSide = 8, Inside = Side - PanelSide;
        private const float PanelCorner = 16;

        /// <summary>How much of an icon's color is in the tile behind it, from 0 to 1.</summary>
        public const float TileStrength = 0.2f;

        /// <summary>From the line a lesson draws to what is in it.</summary>
        private const float OutlineRoom = 8;
        private const float Gap = 10;
        private const float Corner = 12;
        private const float LargestScale = 2.2f;

        /// <summary>"Companies" is this many times as wide as its letters are high.</summary>
        private const float LongestTab = 5.4f;

        private readonly LayoutOptions _options;
        private readonly float _scale;

        /// <summary>True when text is so large that things must go under each other.</summary>
        private readonly bool _stacked;

        public PageLayout(LayoutOptions options)
        {
            _options = options;
            _scale = Math.Max(0.85f, Math.Min(LargestScale, options.TextScale));
            _stacked = _scale > 1.3f || options.Width / _scale < 290;
        }

        /// <summary>The size of ordinary text, which charts use too.</summary>
        public float BodySize => Sized(15);

        // Large text grows less, as on the rest of the iPhone, or a big figure would not fit.
        private float Sized(float size)
        {
            float scale = size <= 17 ? _scale : 1 + (_scale - 1) * 17 / size;
            return Math.Max(SmallestText, size * scale);
        }

        // ---- The whole screen -------------------------------------------------------------------------------

        private const float TallestSheet = 0.93f;

        // The lesson the player is in, and the page it leads through.
        private LessonBar? _lesson;
        private Page? _taught;
        private PageButton? _dismiss;

        // The trade that the message is about, if it is to be shown large.
        private TradeResult? _result;

        /// <param name="toast">A sentence about what just happened, or null. Tapping it puts it away, or opens what it is about if it is a main button.</param>
        /// <param name="result">Shown large in the place of the sentence.</param>
        /// <param name="dismiss">Puts the sentence away without opening anything, for a finger that swipes it off, or null.</param>
        public View Screen(AppFrame frame, PageButton? toast = null, TradeResult? result = null, PageButton? dismiss = null)
        {
            _result = result;
            _dismiss = dismiss;
            Edges safe = _options.Safe;
            bool onlyChart = _options.Sideways && frame.CanTurn;
            _lesson = onlyChart ? null : frame.Lesson;
            _taught = _lesson == null ? null : frame.Sheet ?? frame.Page;
            var under = new View { Key = "under", Grow = 1, Shrink = 1, MinHeight = 0, Padding = new Edges(safe.Top, safe.Right, frame.Tabs.Count == 0 || onlyChart ? safe.Bottom : 0, safe.Left) };
            if (DeskOf(frame.Page) is DeskItem desk) under.Add(Room(desk));
            if (frame.Clock != null && !onlyChart) under.Add(Clock(frame.Clock, frame.Money));
            AddPage(under, frame.Page, true, onlyChart ? frame : null, frame.Sheet == null ? toast : null);

            var screen = new View { Key = "screen", Fill = Ink.Background, FillTop = Ink.Sky, Grow = 1, Shrink = 1, MinHeight = 0 }.Add(under);
            if (frame.Tabs.Count > 0 && !onlyChart)
            {
                View tabs = Tabs(frame.Tabs);
                if (_lesson?.Points == "@tabs") Outline(tabs, 0);
                tabs.Padding = new Edges(4, 2 + safe.Right, Math.Max(4, safe.Bottom - 6), 2 + safe.Left);
                under.Shrink = 1;
                screen.Add(tabs);
            }
            if (frame.Sheet != null) screen.Add(Sheet(frame.Sheet, frame, toast));
            if (frame.Moment != null) screen.Add(Moment(frame.Moment));
            return screen;
        }

        private View Sheet(Page page, AppFrame frame, PageButton? toast)
        {
            MoneyTag? money = frame.Money;
            Edges safe = _options.Safe;
            // A page without a way to close it has to be answered first.
            var scrim = new View { Key = "scrim", Covers = true, Fill = Ink.Scrim, FillStrength = 0.72f, Enters = Entrance.Fades };
            if (page.Help != null) scrim = Tappable(scrim, page.Help);
            var sheet = new View
            {
                Key = "sheet", Enters = Entrance.Slides, Fill = Ink.Sheet, Corner = 20, TopCornersOnly = true, Shrink = 1, MinHeight = 0, MaxHeight = _options.Height * TallestSheet - safe.Top / 2,
                Padding = new Edges(8, safe.Right, Math.Max(8, safe.Bottom - 6), safe.Left),
            };
            // A sheet covers the top of the screen, so it says it too. On the sheet about that money it would say it twice.
            if (money != null && page.Screen != "free")
            {
                View line = Text(money.Amount + " free to spend", Math.Min(Sized(13), 18), Ink.QuietText, 500);
                line.Key = "sheet-money";
                line.Margin = new Edges(6, Side, 0, Side);
                sheet.Add(Speak(line, money.Amount + " free to spend", Role.Text));
            }
            if (frame.Clock != null)
            {
                string now = Now(frame.Clock);
                View line = Text(now, Math.Min(Sized(12), 16), Ink.QuietText);
                line.Key = "sheet-time";
                line.Margin = new Edges(2, Side, 0, Side);
                sheet.Add(Speak(line, now, Role.Text));
            }
            AddPage(sheet, page, false, null, toast);
            return new View { Key = "sheet-place", Covers = true, Along = Place.End }.Add(scrim, sheet);
        }

        /// <summary>The name, everything that scrolls, and the buttons that do not.</summary>
        /// <param name="fills">True to take all the room there is, even with little on the page.</param>
        /// <param name="frame">Whose money and time to show beside the name, where there is no clock.</param>
        /// <param name="toast">A sentence about what just happened. It never covers the way back or the buttons at the bottom.</param>
        private void AddPage(View place, Page page, bool fills, AppFrame? frame, PageButton? toast)
        {
            if (page == _taught) place.Add(Lesson(_lesson!));

            // A way back should never scroll out of reach.
            bool fixedTitle = page.Back != null || !fills;
            bool chartFills = page.Items.Exists(item => (item is ChartItem chart && chart.Fills) || (item is MapItem map && map.Fills) || item is DeskItem || item is WalkItem);
            // Sideways there is little height, so the choices move up beside the name.
            ChipsItem? besideName = chartFills && _options.Sideways && DeskOf(page) == null ? page.Items.Find(item => item is ChipsItem) as ChipsItem : null;
            if (fixedTitle) place.Add(Title(page, besideName, frame));
            View body = Body(page, !fixedTitle, besideName);

            // On a page it lies over the top of what scrolls. A sheet can be shorter than the message, so there it makes room for itself.
            View middle = place;
            if (fills) place.Add(middle = new View { Key = "middle", Grow = 1, Shrink = 1, MinHeight = 0 });
            else if (toast != null) place.Add(Toast(toast));
            if (chartFills)
            {
                body.Grow = 1;
                body.Shrink = 1;
                body.MinHeight = 0;
                body.Padding = default;
                middle.Add(body);
            }
            else
            {
                middle.Add(new View { Key = "scroll " + page.Subject, Scrolls = true, Returned = page.Returned, Pulled = page.Pulled, Enters = page.Returned ? Entrance.Fades : Entrance.Settles, Grow = fills ? 1 : 0, Shrink = 1, MinHeight = 0 }.Add(body));
            }
            if (fills && toast != null) middle.Add(new View { Key = "over", Covers = true, Along = Place.Start }.Add(Toast(toast)));
            View? footer = Footer(page);
            if (footer != null && page == _taught && _lesson!.Points == "@footer")
            {
                Outline(footer, Corner);
                footer.Padding = Edges.Of(6, 6);
                footer.Margin = Edges.Of(2, Side - 8);
            }
            place.Add(footer);
        }

        /// <summary>What the lesson says now. It stays above the page, where the keyboard never covers it.</summary>
        private View Lesson(LessonBar lesson)
        {
            var bar = new View { Key = "lesson", Fill = Ink.Raised, Corner = 14, Shrink = 0, Padding = new Edges(2, 4, 12, 14), Margin = new Edges(4, Side - 6, 4, Side - 6) };
            View title = Text(lesson.Title, Math.Min(Sized(12), 18), Ink.Accent, 600);
            title.Shrink = title.Grow = 1;
            bar.Add(new View { Row = true, Across = Place.Center }.Add(title,
                Tappable(new View { Width = Touch, Height = Touch, Along = Place.Center, Across = Place.Center }.Add(Icon("close", 18, Ink.QuietText)), lesson.Close)));
            var words = new View { Margin = new Edges(0, 10, 0, 0) }.Add(Text(lesson.Text, Math.Min(Sized(15), 24), Ink.Text));
            bar.Add(Speak(words, Sentence(lesson.Title, lesson.Text), Role.Text));
            title.Spoken = "";
            if (lesson.Buttons.Count == 0) return bar;
            var row = CardButtons(lesson.Buttons);
            row.Margin = new Edges(8, 0, 0, 0);
            return bar.Add(row);
        }

        /// <summary>Draws a line around what the lesson is about.</summary>
        private static View Outline(View view, float corner)
        {
            view.Line = Ink.Accent;
            view.LineAround = true;
            view.LineTop = false;
            view.LineWidth = 2;
            if (corner > 0) view.Corner = corner;
            return view;
        }

        // ---- The parts of the screen ------------------------------------------------------------------------

        /// <summary>The money free to spend, the time and date, the market, and the end of the quarter.</summary>
        public View Clock(ClockBar bar, MoneyTag? money = null)
        {
            var words = new View { Shrink = 1, Grow = 1, Along = Place.Center };
            float small = Math.Min(Sized(12), 16);
            if (money != null)
            {
                // A large sum in large text would reach the date.
                float free = _options.Width - 2 * Side - 12 - Math.Max(DateAndTime(bar).Length, bar.Note.Length) * small * WideLetter;
                float size = Math.Max(SmallestText, Math.Min(Math.Min(Sized(18), 24), free / (money.Amount.Length * WideLetter)));
                words.Add(new View { Row = true, Wraps = true, Across = Place.Center }.Add(
                    Runs(Text(money.Amount, size, Ink.Text, 600), money.Value, cents => Words.Money(Money.FromCents(cents))), new View { Width = 5 }, Text("to spend", small, Ink.QuietText)));
            }
            words.Add(Text(bar.Countdown, small, Ink.QuietText));
            var time = new View { Shrink = 0, Along = Place.Center, Across = Place.End, MinHeight = Touch, Padding = Edges.Of(0, 4) }.Add(
                Text(DateAndTime(bar), small, Ink.Text, 500), Text(bar.Note, small, Ink.QuietText));
            Speak(time, Now(bar), Role.Text);
            if (money != null)
            {
                words.MinHeight = Touch;
                Tappable(words, money.Tap).Spoken = money.Amount + " to spend. " + bar.Countdown + ". " + money.Tap.Spoken;
            }
            else Speak(words, bar.Countdown, Role.Text);
            if (_lesson?.Points == "@money") Outline(words, 10);
            if (_lesson?.Points == "@clock") Outline(time, 10);
            return new View { Key = "clock", Row = true, Across = Place.Center, Padding = new Edges(2, Side, 2, Side), Shrink = 0 }.Add(words, time);
        }

        private static string DateAndTime(ClockBar bar) => bar.Time.Length == 0 ? bar.Date : bar.Time + ", " + bar.Date;
        private static string Now(ClockBar bar) => DateAndTime(bar) + (bar.Note.Length == 0 ? "" : ". " + bar.Note);

        public View Tabs(IReadOnlyList<PageButton> tabs)
        {
            var row = new View { Key = "tabs", Row = true, LineTop = true, Line = Ink.Grid, Fill = Ink.TabBar, Padding = Edges.Of(4, 2) };
            float text = Math.Max(SmallestText, Math.Min(Sized(11), (_options.Width - 4) / tabs.Count / LongestTab));
            foreach (PageButton tab in tabs)
            {
                Ink ink = tab.Selected ? Ink.Text : Ink.QuietText;
                View label = Text(tab.Label, text, ink, tab.Selected ? 600 : 500);
                label.OneLine = true;
                label.Align = Place.Center;
                View cell = new View { Grow = 1, Shrink = 1, WidthShare = 1f / tabs.Count, MinHeight = 48, Along = Place.Center, Across = Place.Center }
                    .Add(Icon(tab.Label.ToLowerInvariant(), 23, tab.Selected ? Ink.Accent : Ink.QuietText), Space(3), label);
                Tappable(cell, tab);
                cell.Role = Role.Tab;
                row.Add(cell);
            }
            return row;
        }

        /// <summary>The scrolling part of a page.</summary>
        public View Body(Page page, bool withTitle = true, PageItem? shownElsewhere = null)
        {
            var body = new View { Key = "body", Padding = new Edges(0, 0, 24, 0), Shrink = 0 };
            if (withTitle) body.Add(Title(page));
            PageItem? before = null;
            View? panel = null;
            for (int i = 0; i < page.Items.Count; i++)
            {
                PageItem item = page.Items[i];
                if (item == shownElsewhere) continue;

                // Sideways, a chart needs all the height there is.
                if (shownElsewhere != null && item is TextItem) continue;
                PageItem? after = i + 1 < page.Items.Count ? page.Items[i + 1] : null;
                View view = Build(item, IsLine(after));
                view.Key = item.Key;
                float above = before == null ? 6 : SpaceBetween(before, item);
                bool taught = page == _taught && item.Key == _lesson!.Points;

                if (OnPanel(item))
                {
                    // Lines that follow each other share one panel.
                    if (panel == null || !IsLine(item) || !IsLine(before))
                    {
                        panel = new View { Key = "panel " + item.Key, Fill = Ink.Raised, Corner = PanelCorner, Padding = Edges.Of(IsLine(item) ? 3 : Inside, 0), Margin = new Edges(before is HeadingItem ? 4 : Math.Max(Gap, above), PanelSide, 0, PanelSide) };
                        body.Add(panel);
                    }
                    if (taught) view = Taught(view, item, new Edges(0, Inside - OutlineRoom, 0, Inside - OutlineRoom));
                    else view.Margin = Edges.Of(0, Inside);
                    panel.Add(view);
                }
                else
                {
                    // Maps and what lies on them reach from edge to edge.
                    bool wide = item is MapItem || item is WalkItem || item is PanelItem || item is PhotoItem || item is GripItem || item is DeskItem;
                    float side = wide ? 0 : item is CardItem || item is ListingItem || item is SummaryItem || item is PersonItem ? PanelSide : Side;
                    if (taught) view = Taught(view, item, new Edges(Math.Max(0, above - 4), Math.Max(0, side - OutlineRoom), 0, Math.Max(0, side - OutlineRoom)));
                    else if (!(item is DeskItem)) view.Margin = item is PanelItem ? default : item is GripItem ? new Edges(-GripOver, 0, 0, 0) : new Edges(above, side, 0, side);
                    body.Add(view);
                }
                before = item;
            }
            return body;
        }

        /// <summary>The line of the lesson goes around the block with a little room, and nothing moves sideways.</summary>
        private View Taught(View view, PageItem item, Edges margin)
        {
            View around = Outline(new View { Padding = Edges.Of(OutlineRoom - 2, OutlineRoom - 2), Reveal = _lesson!.Step }, Corner).Add(view);
            around.Key = "lesson " + item.Key;
            around.Margin = margin;
            return around;
        }

        private static bool IsLine(PageItem? item) => item is RowItem || item is ToggleItem || item is StepperItem;

        /// <summary>True for what lies on a panel of its own, in another color than the page.</summary>
        private static bool OnPanel(PageItem item) => IsLine(item) || item is FiguresItem || item is TableItem || item is SplitItem || (item is ChartItem chart && !chart.Fills);

        /// <summary>The buttons that stay at the bottom, or null.</summary>
        public View? Footer(Page page)
        {
            if (page.Footer.Count == 0) return null;
            View buttons = ButtonRow(page.Footer);
            buttons.Key = "footer";
            buttons.Padding = Edges.Of(8, Side);
            if (_options.Sideways && DeskOf(page) != null) buttons.Padding = new Edges(8, 6, 8, Math.Max(Side, _options.Width - _options.Safe.Left - _options.Safe.Right - SidewaysButtons));
            return buttons;
        }

        /// <summary>A sentence about what just happened. An arrow shows that a tap opens more.</summary>
        private View Toast(PageButton toast) => _result != null ? Result(_result, toast) : Tappable(new View
        {
            Key = "toast", Swiped = _dismiss, Row = true, Across = Place.Center, Fill = Ink.MainButton, Corner = Corner, Shrink = 0, MinHeight = Touch, Padding = Edges.Of(12, 16), Margin = Edges.Of(8, Side),
        }.Add(new View { Grow = 1, Shrink = 1 }.Add(Text(toast.Label, Sized(14), Ink.MainButtonText, 500)), toast.Style == ButtonStyle.Main ? Icon("next", 18, Ink.MainButtonText, 2) : null), toast);

        /// <summary>A trade that made or lost a lot. A win is gold and shines, a loss is dark and sinks into place.</summary>
        private View Result(TradeResult result, PageButton toast)
        {
            bool win = result.IsWin;
            Ink large = win ? Ink.MainButtonText : Ink.Down, small = win ? Ink.MainButtonText : Ink.Text;
            string Reads(long cents) => (win ? "+" : "-") + Words.Money(Words.Size(Money.FromCents(cents)));
            View figure = Text(Reads(result.Gain.Cents), Math.Min(Sized(30), (_options.Width - 2 * Side - 90) / (Reads(result.Gain.Cents).Length * 0.61f)), large, 600);
            figure.OneLine = true;
            Runs(figure, result.Gain, Reads);
            figure.AmountFrom = 0;
            figure.AmountTakes = 900;
            var words = new View { Grow = 1, Shrink = 1 }.Add(Text(result.Title, Sized(14), small, 500), figure, Text(result.Detail, Sized(14), small));
            var card = new View
            {
                Key = "result", Swiped = _dismiss, Row = true, Across = Place.Center, Fill = win ? Ink.MainButton : Ink.Sheet, Corner = PanelCorner, Shrink = 0, MinHeight = Touch, Padding = Edges.Of(14, 16), Margin = Edges.Of(8, Side - 6), Clips = true,
                Enters = win ? Entrance.Shines : Entrance.Sinks, Line = win ? (Ink?)null : Ink.Down, LineAround = !win,
            };
            return Tappable(card.Add(words, Icon(win ? "economy" : "fall", 34, large, 2)), toast);
        }

        /// <summary>Lets a text run from one amount of money to the next.</summary>
        private static View Runs(View text, Money amount, Func<long, string> reads)
        {
            text.Amount = amount.Cents;
            text.Reads = reads;
            return text;
        }

        // The pictures of the scenes, in pixels, and the big board in the one of the exchange as parts of it.
        private const float SceneWide = 936, SceneHigh = 2032, BoardSide = 0.273f, BoardTop = 0.259f, BoardHigh = 0.166f;

        /// <summary>What the key of a scene starts with. The drawer handles scenes in its own way.</summary>
        public const string MomentKey = "moment";

        /// <summary>The scene of a big moment. A tap anywhere ends it.</summary>
        private View Moment(MomentScene scene)
        {
            const int wordsTake = 800;
            int wait = scene.Waits;
            var near = new View { Key = "near", Covers = true, Enters = Entrance.Nears, Lasts = 11_000 };
            near.Add(new View { Key = "dark", Kind = ViewKind.Picture, Name = scene.Dark, Covers = true, Crops = true },
                new View { Key = "lit", Kind = ViewKind.Picture, Name = scene.Lit, Covers = true, Crops = true, Enters = scene.Rises ? Entrance.Rises : Entrance.Fades, After = 600 + wait, Lasts = scene.Rises ? 4_400 : 2_400 });
            if (scene.Board.Length > 0)
            {
                // The picture fills the screen and loses what does not fit, so the board moves with it.
                float zoom = Math.Max(_options.Width / SceneWide, _options.Height / SceneHigh), wide = SceneWide * zoom, high = SceneHigh * zoom;
                float left = (_options.Width - wide) / 2 + BoardSide * wide, top = (_options.Height - high) / 2 + BoardTop * high, room = wide * (1 - 2 * BoardSide) - 16;
                View name = Text(scene.Board, Math.Max(SmallestText, Math.Min(Sized(18), room / (LongestWord(scene.Board) * (_options.Bold ? 0.7f : 0.62f)))), Ink.Gold, 600), price = Text(Words.Price(scene.Price), Math.Min(Sized(16), 22), Ink.Up, 500);
                name.Align = price.Align = Place.Center;
                near.Add(new View { Key = "board", Covers = true, Padding = new Edges(top, left + 8, Math.Max(0, _options.Height - top - BoardHigh * high), left + 8), Along = Place.Center, Enters = Entrance.Fades, After = 2_000 + wait, Lasts = 1_000 }.Add(name, Space(2), price));
            }
            View Line(string text, float size, Ink ink, int weight, int after, float above)
            {
                View line = Text(text, size, ink, weight);
                line.Align = Place.Center;
                line.Margin = new Edges(above, 0, 0, 0);
                line.Enters = Entrance.Settles;
                line.After = after;
                line.Lasts = wordsTake;
                return line;
            }
            Ink quiet = _options.TextScale <= 1.25f ? Ink.QuietText : Ink.Text;
            string amount = Words.Money(scene.Amount);
            View figure = Line(amount, Math.Min(Math.Min(Sized(44), 52), (_options.Width - 2 * Side) / (amount.Length * 0.61f)), Ink.Gold, 600, 1_000 + wait, 2);
            figure.OneLine = true;
            Runs(figure, scene.Amount, cents => Words.Money(Money.FromCents(cents)));
            figure.AmountFrom = scene.From.Cents;
            figure.AmountTakes = 3_400;
            var words = new View { Key = "words", Covers = true, Along = Place.End, Padding = new Edges(0, Side, Math.Max(20, _options.Safe.Bottom + 8), Side) }.Add(
                Line(scene.Small, Math.Min(Sized(15), 24), quiet, 400, 400, 0), figure, Line(scene.Title, Math.Min(Sized(25), 34), Ink.Text, 600, 2_200 + wait, 4),
                Line(scene.Line, Math.Min(Sized(16), 26), quiet, 400, 3_200 + wait, 6), Line("Tap to keep playing", Math.Min(Sized(13), 20), Ink.QuietText, 500, 5_500 + wait, 22));
            // Large text reaches up into the lights of the picture, which are darkened for it.
            View? veil = _options.TextScale <= 1.25f ? null : new View { Key = "veil", Covers = true, Fill = Ink.Background, FillStrength = 0.48f };
            View all = Tappable(new View { Key = MomentKey + " " + scene.Kind, Covers = true, Fill = Ink.Background, Clips = true }.Add(near, veil, words), scene.Done);
            all.Spoken = Sentence(scene.Title, amount, scene.Line, scene.Done.Spoken);
            return all;
        }

        private static int LongestWord(string text)
        {
            int longest = 1;
            foreach (string word in text.Split(' ')) longest = Math.Max(longest, word.Length);
            return longest;
        }

        /// <summary>The top of a page: back, name, and help.</summary>
        private View? Title(Page page, ChipsItem? choices = null, AppFrame? frame = null)
        {
            if (page.Title.Length == 0 && page.Back == null && page.Help == null) return null;
            var row = new View { Key = "title", Row = true, Across = Place.Center, Shrink = 0, Margin = new Edges(page.Subtitle.Length > 0 ? 6 : 2, Side - 10, page.Subtitle.Length > 0 ? 8 : 4, page.Back == null ? Side : Side - 14), MinHeight = Touch };
            if (page.Back != null) row.Add(Tappable(new View { Width = Touch, Height = Touch, Along = Place.Center, Across = Place.Center }.Add(Icon("back", 24, Ink.Text, 2)), page.Back));
            // A word that is wider than its place would be broken in two, so the name gets smaller instead.
            float wide = _options.Width - 2 * Side - (page.Back == null ? 0 : Touch) - (page.Help == null ? 0 : Touch) - (page.Option == null ? 0 : page.Option.Label.Length * Sized(14) * WideLetter + 56);
            View name = Text(page.Title, choices == null ? Math.Max(SmallestText, Math.Min(Sized(page.Back == null ? 24 : 19), wide / (LongestWord(page.Title) * WideLetter))) : BesideChoices(page.Title), Ink.Text, 600);
            var words = new View { Grow = 1, Shrink = 1 }.Add(
                name, page.Subtitle.Length == 0 || choices != null ? null : UnderName(page, wide));
            Speak(words, Sentence(page.Title, choices != null ? "" : page.Subtitle), Role.Heading);
            var beside = new View { Grow = 1, Shrink = 1 };
            row.Add(choices == null ? words : beside.Add(words));
            if (frame?.Money is MoneyTag money)
            {
                // The choices take most of the row, so the money goes under the name instead of beside it.
                var side = new View { Padding = choices == null ? Edges.Of(0, 10) : default }.Add(Text(money.Amount + " to spend", Math.Min(Sized(13), choices == null ? 18 : 13), Ink.QuietText, 500));
                string spoken = money.Amount + " free to spend";
                if (frame.Clock != null)
                {
                    side.Add(Text(DateAndTime(frame.Clock), Math.Min(Sized(12), choices == null ? 16 : 12), Ink.QuietText));
                    spoken += ". " + DateAndTime(frame.Clock);
                }
                (choices == null ? row : beside).Add(Speak(side, spoken, Role.Text));
            }
            if (choices != null) row.Add(Chips(choices, 16));
            if (page.Option != null)
            {
                View label = Text(page.Option.Label, Sized(14), Ink.Text, 500);
                label.Margin = new Edges(0, 0, 0, 8);
                row.Add(Tappable(new View { Row = true, MinHeight = Touch, MinWidth = Touch, Corner = Touch / 2, Fill = Ink.Track, Padding = Edges.Of(6, 14), Across = Place.Center, Margin = new Edges(0, page.Help == null ? 0 : 2, 0, 0) }
                    .Add(Icon("layers", 18, Ink.Text), label), page.Option));
            }
            if (page.Help != null)
            {
                View help = Tappable(new View { Width = Touch, Height = Touch, Along = Place.Center, Across = Place.Center }
                    .Add(Icon(page.Help.Label == "Close" ? "close" : "help", 22, Ink.QuietText)), page.Help);
                row.Add(page == _taught && _lesson!.Points == "@help" ? Outline(help, Touch / 2) : help);
            }
            return row;
        }

        private const string MainFigure = "main figure";

        /// <summary>What the page is about in a few words. Once its main figure has scrolled away, that stands here instead, so nothing moves and no room is lost.</summary>
        /// <param name="wide">How much room there is from side to side.</param>
        private View UnderName(Page page, float wide)
        {
            View subtitle = Text(page.Subtitle, Math.Max(SmallestText, Math.Min(Sized(13), wide / (LongestWord(page.Subtitle) * WideLetter))), Ink.QuietText);
            if (!(page.Items.Find(item => item is HeroItem) is HeroItem main) || !main.Stays) return subtitle;
            subtitle.UntilGone = MainFigure;
            string change = Arrow(main.ChangeTone) + main.Change;
            float size = Math.Max(SmallestText, Math.Min(Sized(17), wide / (main.Value.Length * 0.62f + change.Length * 0.48f + 1)));
            View value = Text(main.Value, size, Ink.Text, 600), moved = Text(change, Math.Max(SmallestText, size * 0.8f), InkOf(main.ChangeTone), 500);
            value.OneLine = moved.OneLine = true;
            moved.Margin = new Edges(0, 0, 0, size * 0.5f);
            var figures = new View { Key = "stays", Row = true, Covers = true, Across = Place.Center, OnceGone = MainFigure }.Add(value, moved);
            return new View { Key = "under name", MinHeight = (float)Math.Ceiling(size * 1.3f), Along = Place.Center }.Add(subtitle, figures);
        }

        /// <summary>The name of a chart that is held sideways fits on one line in what its choices leave free.</summary>
        private float BesideChoices(string name) =>
            Math.Max(SmallestText, Math.Min(19, (_options.Width - _options.Safe.Left - _options.Safe.Right - RoomForChoices) / (Math.Max(1, name.Length) * 0.58f)));

        /// <summary>About how wide the choices above a chart are, with the arrow back and the help.</summary>
        private const float RoomForChoices = 555;

        private static float SpaceBetween(PageItem before, PageItem item)
        {
            if (before is GripItem) return -10;
            if (item is HeadingItem) return before is ChipsItem ? 6 : 26;
            if (before is HeadingItem) return 8;
            if (item is TextItem || before is HeroItem) return 12;
            return 14;
        }

        // ---- Every kind of block ----------------------------------------------------------------------------

        private View Build(PageItem item, bool moreRows)
        {
            switch (item)
            {
                case HeadingItem heading: return Heading(heading);
                case HeroItem hero: return Hero(hero);
                case RowItem row: return Row(row, moreRows);
                case ToggleItem toggle: return Toggle(toggle, moreRows);
                case StepperItem stepper: return Stepper(stepper, moreRows);
                case FiguresItem figures: return Figures(figures);
                case TableItem table: return Table(table);
                case ChipsItem chips: return Chips(chips);
                case SwatchesItem swatches: return Swatches(swatches);
                case ButtonsItem buttons: return ButtonRow(buttons.All);
                case FieldItem field: return Field(field);
                case ChartItem chart: return Chart(chart);
                case DeskItem desk: return Desk(desk);
                case MapItem map: return Map(map);
                case WalkItem walk: return Speak(new View { Kind = ViewKind.Walk, Walk = walk.Scene, Grow = 1, Shrink = 1, MinHeight = 160 }, walk.Scene.Words, Role.Image);
                case LegendItem legend: return Legend(legend);
                case PanelItem panel: return Panel(panel);
                case PictureItem picture: return Speak(new View { Kind = ViewKind.Picture, Name = picture.Name, Height = _options.Width * 0.62f }, picture.Shows, Role.Image);
                case PhotoItem photo: return Photo(photo);
                case ListingItem listing: return Listing(listing);
                case SummaryItem summary: return Summary(summary);
                case PosterItem poster: return Poster(poster);
                case PersonItem person: return Person(person);
                case GripItem grip: return Grip(grip);
                case TextItem text: return Speak(Text(text.Text, Sized(14), InkOf(text.Tone)), text.Text, Role.Text);
                case CardItem card: return Card(card);
                case SplitItem split: return Split(split);
                default: throw new ArgumentOutOfRangeException(nameof(item), item.GetType().Name);
            }
        }

        private View Heading(HeadingItem item)
        {
            var row = new View { Row = true, Across = Place.Center, Along = Place.Between, Wraps = _stacked };
            row.Add(Speak(new View { Shrink = 1 }.Add(Text(item.Title, Sized(17), Ink.Text, 600)), item.Title, Role.Heading));
            if (item.Link != null)
                row.Add(Tappable(new View { MinHeight = Touch, MinWidth = Touch, Along = Place.Center, Across = Place.End }.Add(Text(item.Link.Label, Sized(14), Ink.Accent, 500)), item.Link));
            else row.Padding = Edges.Of(6, 0);
            return row;
        }

        private View Hero(HeroItem item)
        {
            var words = new View { Grow = 1, Shrink = 1 };
            if (item.Label.Length > 0) words.Add(Text(item.Label, Sized(14), Ink.QuietText));
            float size = FitFigure(item.Value, HasPicture(item));
            bool isLong = item.Value.IndexOf(' ') > 0 && item.Value.Length * 0.61f * size > _options.Width - 2 * Side - (HasPicture(item) ? 136 : 0) + 1;
            View figure = Text(item.Value, isLong ? Sized(20) : size, Ink.Text, 600);
            figure.OneLine = !isLong; // A long name in large words takes two lines.
            if (item.Stays) figure.Key = MainFigure;
            if (item.Amount is Money amount) Runs(figure, amount, cents => Words.Money(Money.FromCents(cents)));
            words.Add(figure);
            if (item.Change.Length > 0) words.Add(Space(3), Text(Arrow(item.ChangeTone) + item.Change, Sized(15), InkOf(item.ChangeTone), 500));
            if (item.Note.Length > 0) words.Add(Space(3), Text(item.Note, Sized(13), Ink.QuietText));
            Speak(words, Sentence(item.Label, item.Value, SayTone(item.ChangeTone) + item.Change, item.Note), Role.Text);

            var top = new View { Row = true, Across = Place.Center }.Add(words);
            if (HasPicture(item)) top.Add(new View { Kind = ViewKind.Picture, Name = item.Picture, Width = 132, Height = 132 });
            var all = new View().Add(top);
            if (item.Line is ReadableLine line && line.Values.Count > 1)
            {
                string about = item.LineWords;
                float text = ChartText;
                all.Add(Space(8), Speak(new View { Kind = ViewKind.Chart, Height = 64, Draw = (width, height) => ChartBuilder.Spark(about, line, width, height, text) }, item.LineWords, Role.Image));
            }
            if (item.Tap == null) return all;

            // A finger on the line reads it, so only what is above it opens the page.
            words.Spoken = "";
            top.MinHeight = Touch;
            Tappable(top, item.Tap);
            top.Spoken = Sentence(item.Label, item.Value, SayTone(item.ChangeTone) + item.Change, item.Note, item.Tap.Spoken);
            return all;
        }

        /// <summary>Large words need the whole width, and they matter more than the picture.</summary>
        private bool HasPicture(HeroItem item) => item.Picture.Length > 0 && _scale <= 1.5f;

        // A letter of Inter is close to 0.6 of its height wide, so long amounts step down instead of being cut off.
        private float FitFigure(string text, bool besidePicture)
        {
            float room = _options.Width - 2 * Side - (besidePicture ? 136 : 0);
            return Math.Max(Sized(17), Math.Min(Sized(40), room / (Math.Max(1, text.Length) * 0.61f)));
        }

        private View Row(RowItem item, bool moreRows)
        {
            View words = new View { Grow = 1, Shrink = 1, Along = Place.Center };
            words.Add(Text(item.Title, Sized(16), Ink.Text, 500));
            if (item.Detail.Length > 0) words.Add(Space(2), Text(item.Detail, Sized(13), Ink.QuietText));

            View? right = null;
            if (item.Value.Length > 0 || item.Note.Length > 0)
            {
                right = new View { Across = _stacked ? Place.Start : Place.End, Along = Place.Center, Margin = _stacked ? new Edges(3, 0, 0, 0) : new Edges(0, 0, 0, 12), Shrink = 0 };
                if (item.Value.Length > 0) right.Add(Text(item.Value, Sized(16), Ink.Text, 500));
                if (item.Note.Length > 0) right.Add(Space(2), Text(Arrow(item.NoteTone) + item.Note, Sized(13), InkOf(item.NoteTone), item.NoteTone == Tone.Quiet ? 400 : 500));
            }
            var middle = new View { Row = !_stacked, Grow = 1, Shrink = 1, Across = _stacked ? Place.Stretch : Place.Center }.Add(_stacked ? Loosen(words) : words, right);
            var line = new View { Row = true, Across = Place.Center };
            if (item.Icon.Length > 0) line.Add(new View { Width = 36, Height = 36, Corner = 10, Fill = HueOf(item.Icon), FillStrength = TileStrength, Along = Place.Center, Across = Place.Center, Margin = new Edges(0, 12, 0, 0) }.Add(Icon(item.Icon, 21, HueOf(item.Icon), 1.9f)));
            line.Add(middle);
            if (item.Chosen) line.Add(new View { Margin = new Edges(0, 0, 0, 10) }.Add(Icon("check", 20, Ink.Accent, 2.2f)));
            else if (item.Tap != null) line.Add(new View { Margin = new Edges(0, 0, 0, 8) }.Add(Icon("next", 16, Ink.Level, 2)));

            View all = new View { Padding = Edges.Of(11, 0), MinHeight = 56, Along = Place.Center, LineBottom = moreRows, Line = Ink.Grid }.Add(line);
            if (item.Meter >= 0) all.Add(Space(8), Meter(item.Meter));
            string said = Sentence(item.Title, item.Detail, item.Value, SayTone(item.NoteTone) + item.Note, item.Chosen ? "Chosen" : "");
            if (item.Tap == null) return Speak(all, said, Role.Text);
            Tappable(all, item.Tap);
            all.Spoken = said;
            return all;
        }

        /// <summary>Things that belong together have the same color. It never says something that the words do not.</summary>
        private static Ink HueOf(string icon)
        {
            switch (icon)
            {
                case "property": case "world": case "freight": case "ship": case "plane": return Ink.Coral;
                case "companies": case "desk": case "goods": case "runs": case "work": return Ink.Teal;
                case "savings": case "goal": case "medal": case "taxes": case "alert": case "rivals": case "weekly": case "things": case "hedgefund": case "etf": case "casino": case "giants": case "giving": return Ink.Gold;
                case "economy": case "score": case "family": case "living": case "handshake": return Ink.Green;
                case "journal": case "book": case "study": case "list": case "news": case "choice": return Ink.Violet;
                default: return Ink.Blue;
            }
        }

        // In a column, growing would push things apart instead of filling the width.
        private static View Loosen(View view)
        {
            view.Grow = 0;
            view.Shrink = 0;
            return view;
        }

        private View Toggle(ToggleItem item, bool moreRows)
        {
            var knob = new View { Width = 26, Height = 26, Corner = 13, Fill = item.On ? Ink.Background : Ink.QuietText };
            var track = new View { Width = 50, Height = 30, Corner = 15, Row = true, Padding = Edges.Of(2, 2), Along = item.On ? Place.End : Place.Start, Fill = item.On ? Ink.Accent : Ink.Track }.Add(knob);
            View words = new View { Grow = 1, Shrink = 1, Margin = new Edges(0, 14, 0, 0) }.Add(Text(item.Title, Sized(16), Ink.Text, 500));
            if (item.Detail.Length > 0) words.Add(Space(2), Text(item.Detail, Sized(13), Ink.QuietText));
            View all = new View { Row = true, Across = Place.Center, Padding = Edges.Of(11, 0), MinHeight = 56, LineBottom = moreRows, Line = Ink.Grid }.Add(words, track);
            Tappable(all, item.Tap);
            all.Role = Role.Switch;
            all.Selected = item.On;
            all.Spoken = Sentence(item.Title, item.On ? "On" : "Off", item.Detail);
            return all;
        }

        private View Stepper(StepperItem item, bool moreRows)
        {
            View words = new View { Grow = 1, Shrink = 1, Margin = new Edges(0, _stacked ? 0 : 12, _stacked ? 6 : 0, 0) }.Add(Text(item.Title, Sized(16), Ink.Text, 500));
            if (item.Detail.Length > 0) words.Add(Space(2), Text(item.Detail, Sized(13), Ink.QuietText));
            Speak(words, Sentence(item.Title, item.Value, item.Detail), Role.Text);
            View value = Text(item.Value, Sized(16), Ink.Text, 600);
            value.Align = Place.Center;
            value.MinWidth = Sized(54);
            value.Margin = new Edges(0, 6, 0, 6);
            var control = new View { Row = true, Across = Place.Center }.Add(Round(item.Less, "\u2212", item.Holds), value, Round(item.More, "+", item.Holds));
            return new View { Row = !_stacked, Across = _stacked ? Place.Start : Place.Center, Padding = Edges.Of(9, 0), LineBottom = moreRows, Line = Ink.Grid }
                .Add(_stacked ? Loosen(words) : words, control);
        }

        private View Round(PageButton button, string sign, bool repeats)
        {
            View text = Text(sign, 22, Ink.Text, 500);
            return Tappable(new View { Repeats = repeats, Width = Touch, Height = Touch, Corner = Touch / 2, Fill = Ink.Track, Along = Place.Center, Across = Place.Center }.Add(text), button);
        }

        private View Figures(FiguresItem item)
        {
            int columns = _scale > 1.6f ? 1 : 2;
            if (item.Figures.Count == 3 && _scale <= 1.1f && item.Figures.TrueForAll(figure => figure.Value.Length <= 9 && figure.Label.Length <= 14)) columns = 3;
            var all = new View { Row = true, Wraps = true };
            foreach (Figure figure in item.Figures)
            {
                View label = Text(figure.Label, Sized(13), Ink.QuietText);
                label.Shrink = 1;
                var name = new View { Row = true, Across = Place.Center }.Add(label);
                if (figure.Term != null) name.Add(new View { Margin = new Edges(0, 0, 0, 4) }.Add(Icon("info", 13, Ink.Level)));
                View cell = new View { WidthShare = 1f / columns, MinHeight = 52, Padding = new Edges(6, 10, 6, 0), Along = Place.Center }
                    .Add(name, Space(2), Text(Arrow(figure.Tone) + figure.Value, Sized(16), InkOf(figure.Tone), 500));
                string said = Sentence(figure.Label, SayTone(figure.Tone) + figure.Value);
                if (figure.Term == null) Speak(cell, said, Role.Text);
                else
                {
                    Tappable(cell, figure.Term);
                    cell.Spoken = Sentence(said, "Tap for what it means");
                }
                all.Add(cell);
            }
            return all;
        }

        // The longest amounts, such as "-$987,654", are nine characters of about 0.6 of their height.
        private const float LongestAmount = 9 * 0.6f;

        private View Table(TableItem item)
        {
            int columns = Math.Max(1, item.Columns.Count);
            float width = _options.Width - 2 * Side;
            // Large text puts each name above its amounts, which then share the full width.
            float cell = _stacked ? width / columns : Math.Min(width * 0.66f / columns, Sized(14) * LongestAmount + 8);
            float size = Math.Max(SmallestText, Math.Min(Sized(14), (cell - 6) / LongestAmount));
            var all = new View { Key = "table" };

            View Line(string label, List<string> values, bool total, bool head)
            {
                var amounts = new View { Row = true, Shrink = 0 };
                foreach (string value in values)
                {
                    View text = Text(value, size, head ? Ink.QuietText : Ink.Text, total ? 600 : 400);
                    text.OneLine = true;
                    text.Align = Place.End;
                    amounts.Add(new View { Width = cell }.Add(text));
                }
                View? name = label.Length == 0 ? null : Text(label, Sized(14), total ? Ink.Text : Ink.QuietText, total ? 600 : 400);
                var line = new View { Row = !_stacked, Across = _stacked ? Place.Stretch : Place.Center, Padding = Edges.Of(8, 0), LineBottom = head || total, Line = Ink.Grid };
                if (_stacked) return line.Add(name, amounts);
                return line.Add(new View { Grow = 1, Shrink = 1, Padding = new Edges(0, 8, 0, 0) }.Add(name), amounts);
            }

            all.Add(Speak(Line("", item.Columns, false, true), item.Title + ". " + string.Join(", ", item.SpokenColumns), Role.Text));
            foreach (TableLine line in item.Lines)
            {
                var said = new List<string> { line.Label };
                for (int i = 0; i < line.Values.Count; i++) said.Add(item.SpokenColumns[i] + ": " + line.Values[i]);
                all.Add(Speak(Line(line.Label, line.Values, line.Total, false), Sentence(said.ToArray()), Role.Text));
            }
            return all;
        }

        private View Chips(ChipsItem item, float largest = float.MaxValue)
        {
            var row = new View { Row = true, Wraps = true, Margin = Edges.Of(0, 0) };
            foreach (PageButton choice in item.Choices)
            {
                View text = Text(choice.Label, Math.Min(Sized(14), largest), choice.Selected ? Ink.MainButtonText : Ink.Text, 500);
                // A long label in the largest text needs two lines.
                bool fits = choice.Label.Length * Sized(14) * WideLetter + 26 <= _options.Width - 2 * Side - 8;
                text.OneLine = fits;
                View pill = new View { MinHeight = 34, Corner = 10, Padding = Edges.Of(6, 13), Along = Place.Center, Across = Place.Center, Fill = choice.Selected ? Ink.MainButton : Ink.Track }.Add(text);
                row.Add(Tappable(new View { MinHeight = Touch, MinWidth = Touch, Shrink = fits ? 0 : 1, Along = Place.Center, Margin = new Edges(0, 8, 0, 0) }.Add(pill), choice));
            }
            return item.Title.Length == 0 ? row : new View().Add(Text(item.Title, Sized(13), Ink.QuietText), row);
        }

        private View Swatches(SwatchesItem item)
        {
            var row = new View { Row = true, Wraps = true, Margin = Edges.Of(0, 0) };
            foreach ((PageButton choice, string color) in item.Choices)
            {
                // The ring around the chosen color stays outside of it, so it can be seen on every color.
                var ring = new View { Width = 42, Height = 42, Corner = 12, Along = Place.Center, Across = Place.Center, LineAround = choice.Selected, LineWidth = 2.5f, Line = choice.Selected ? Ink.Accent : (Ink?)null }
                    .Add(new View { Width = 32, Height = 32, Corner = 8, FillColor = color, LineAround = true, Line = Ink.Track });
                row.Add(Tappable(new View { Width = 46, Height = Touch + 2, Along = Place.Center, Across = Place.Center }.Add(ring), choice));
            }
            string chosen = item.Chosen;
            var title = new View { Row = true, Wraps = true, Along = Place.Between, Across = Place.Center, Margin = new Edges(0, 0, 4, 0) }.Add(Text(item.Title, Sized(15), Ink.Text, 600), Text(chosen, Sized(14), Ink.QuietText));
            return new View().Add(Speak(title, Sentence(item.Title, chosen), Role.Text), row);
        }

        private View ButtonRow(IReadOnlyList<PageButton> buttons)
        {
            // Side by side only when every label has room.
            float each = (_options.Width - 2 * Side - (buttons.Count - 1) * Gap) / Math.Max(1, buttons.Count) - 24;
            bool beside = buttons.Count > 1;
            foreach (PageButton button in buttons) beside &= button.Label.Length * Sized(16) * 0.56f <= each;
            var all = new View { Row = beside };
            for (int i = 0; i < buttons.Count; i++)
            {
                PageButton button = buttons[i];
                bool quiet = button.Style == ButtonStyle.Quiet;
                View text = Text(button.Label, Sized(16), quiet ? Ink.Accent : button.Style == ButtonStyle.Main ? Ink.MainButtonText : Ink.Text, 600);
                text.Align = Place.Center;
                View view = new View
                {
                    MinHeight = quiet ? Touch : 50, Corner = Corner, Padding = Edges.Of(quiet ? 8 : 12, 12), Along = Place.Center, Across = Place.Center,
                    Fill = quiet ? (Ink?)null : button.Style == ButtonStyle.Main ? Ink.MainButton : Ink.Track,
                    Margin = i == 0 ? default : beside ? new Edges(0, 0, 0, Gap) : new Edges(Gap, 0, 0, 0),
                }.Add(text);
                if (beside)
                {
                    view.Grow = 1;
                    view.Shrink = 1;
                    view.WidthShare = 1f / buttons.Count;
                }
                all.Add(Tappable(view, button));
            }
            return all;
        }

        private View Field(FieldItem item)
        {
            var box = new View
            {
                Kind = ViewKind.Field, Field = item, MinHeight = item.Long ? 150 : 48, Fill = Ink.Raised, Corner = Corner, Padding = Edges.Of(10, 14), Size = Sized(17), Words = item.Value, Name = item.Hint,
                Spoken = Sentence(item.Label, item.Value.Length == 0 ? "Empty" : item.Value), Role = Role.Field,
            };
            var all = new View();
            if (item.Label.Length > 0) all.Add(Text(item.Label, Sized(13), Ink.QuietText), Space(6));
            return all.Add(box);
        }

        private float ChartText => Math.Min(BodySize, 22) * 0.87f;

        private View Chart(ChartItem item)
        {
            float text = ChartText;
            var chart = new View { Kind = ViewKind.Chart, Draw = (width, height) => item.Draw(width, height, text), Slide = item.Slide, Role = Role.Image, Lives = item.Lives, Skips = item.Skips };
            if (item.Fills) chart.Grow = 1;
            else chart.Height = item.Height * Math.Min(1.35f, 0.7f + 0.3f * _scale);
            chart.Spoken = "chart"; // The drawer asks the drawing for its words, because they change with the data.
            return chart;
        }

        private View Map(MapItem item)
        {
            MapScene scene = item.Scene;
            var map = new View { Kind = ViewKind.Map, Map = scene, Moves = item.Fills };
            if (item.Fills)
            {
                map.Grow = 1;
                map.Shrink = 1;
                map.MinHeight = 160;
            }
            else if (item.Height > 0)
            {
                map.Height = item.Height;
                map.Zoom = StripZoom;
            }
            else map.Height = _options.Width / scene.Width * scene.Height;
            Speak(map, scene.Words, Role.Image);
            if (!item.Fills || (scene.TurnRight == null && item.Walk == null)) return map;
            var over = new View { Covers = true, Row = true, Along = Place.Between, Across = Place.End, Padding = new Edges(12, 12, 12 + GripOver, 12) };
            over.Add(item.Walk == null ? new View() : Tappable(new View { MinHeight = Touch, Corner = Touch / 2, Fill = Ink.Background, FillStrength = 0.82f, Along = Place.Center, Across = Place.Center, Padding = Edges.Of(0, 17) }.Add(Text(item.Walk.Label, Sized(14), Ink.Text, 500)), item.Walk));
            if (scene.TurnRight == null) return new View { Grow = 1, Shrink = 1, MinHeight = 160 }.Add(map, over);
            var round = new View { Width = Touch, Height = Touch, Corner = Touch / 2, Fill = Ink.Background, FillStrength = 0.82f, Along = Place.Center, Across = Place.Center }.Add(Icon("turn", 23, Ink.Text, 1.9f));
            return new View { Grow = 1, Shrink = 1, MinHeight = 160 }.Add(map, over.Add(Tappable(round, scene.TurnRight)));
        }

        // ---- Things for sale --------------------------------------------------------------------------------

        /// <summary>How large a strip of the map shows the houses, and how far the list lies over it.</summary>
        private const float StripZoom = 0.72f, GripOver = 20;

        /// <summary>Something that lies over a photo.</summary>
        private static View Over(float room, Place along, Place across, params View[] what) =>
            new View { Covers = true, Along = along, Across = across, Padding = Edges.Of(room, room) }.Add(what);

        private View Photo(PhotoItem item)
        {
            var picture = new View { Kind = ViewKind.Picture, Name = item.Name, Crops = true, Grow = 1, MinHeight = Touch };
            if (item.Count.Length > 0)
            {
                View count = Text(item.Count, Math.Min(Sized(12), 18), Ink.Text, 500);
                picture.Add(Over(12, Place.End, Place.Start, new View { Fill = Ink.Background, FillStrength = 0.78f, Corner = 8, Padding = Edges.Of(5, 9) }.Add(count)));
            }
            Speak(picture, Sentence(item.Shows, item.Count), Role.Image);
            if (item.Next != null)
            {
                Tappable(picture, item.Next);
                picture.Spoken = Sentence(item.Shows, item.Count, item.Next.Spoken);
            }
            var all = new View { Height = _options.Width * 0.64f }.Add(picture);
            if (item.Heart != null) all.Add(HeartOver(item.Heart));
            if (item.CornerTap == null) return all;
            const float wide = 104;
            View words = Text(item.CornerTap.Label, SmallestText, Ink.Text, 600);
            words.Align = Place.Center;
            words.OneLine = true;
            View corner = new View { Width = wide, Height = 84, Corner = 12, LineAround = true, LineWidth = 1.8f, Line = Ink.Text, Fill = Ink.Track, Along = Place.End }.Add(
                new View { Covers = true, Padding = new Edges(4, 4, 22, 4) }.Add(new View { Kind = ViewKind.Picture, Name = item.Corner, Grow = 1 }),
                new View { Fill = Ink.Background, FillStrength = 0.85f, Padding = Edges.Of(4, 2), Corner = 9 }.Add(words));
            return all.Add(Over(12, Place.End, Place.End, Tappable(corner, item.CornerTap)));
        }

        private View Listing(ListingItem item)
        {
            var photo = new View { Kind = ViewKind.Picture, Name = item.Photo, Crops = true, Height = _options.Width * (item.IsTall ? 0.62f : 0.46f), Corner = PanelCorner, TopCornersOnly = true };
            if (item.Tag.Length > 0)
                photo.Add(Over(11, Place.Start, Place.Start, new View { Fill = Ink.MainButton, Corner = 8, Padding = Edges.Of(5, 9) }.Add(Text(item.Tag, Math.Min(Sized(12.5f), 20), Ink.MainButtonText, 600))));
            var words = new View { Padding = new Edges(10, 14, 13, 14) }.Add(Text(item.Price, Sized(23), Ink.PaperText, 600), Space(2), Text(item.Facts, Sized(14.5f), Ink.PaperText), Space(2), Text(item.Place, Sized(13.5f), Ink.PaperQuiet));
            View card = Tappable(new View { Fill = Ink.Paper, Corner = PanelCorner, MinHeight = Touch }.Add(photo, words), item.Tap);
            card.Spoken = Sentence(item.Tag, item.Price, item.Facts, item.Place);
            return new View().Add(card, item.Heart == null ? null : HeartOver(item.Heart));
        }

        /// <summary>The heart in the top right corner of a photo.</summary>
        private static View HeartOver(PageButton tap)
        {
            View heart = Icon("heart", 21, tap.Selected ? Ink.MainButton : Ink.Text, 1.9f);
            heart.Solid = tap.Selected;
            var round = new View { Width = 36, Height = 36, Corner = 18, Fill = Ink.Background, FillStrength = 0.72f, Along = Place.Center, Across = Place.Center }.Add(heart);
            return Over(6, Place.Start, Place.End, Tappable(new View { Width = Touch, Height = Touch, Along = Place.Center, Across = Place.Center }.Add(round), tap));
        }

        private View Summary(SummaryItem item)
        {
            var card = new View { Fill = Ink.Paper, Corner = PanelCorner, Padding = new Edges(12, 16, 8, 16) };
            View value = Text(item.Value, Math.Max(Sized(17), Math.Min(Sized(32), (_options.Width - 60 - (item.Side.Length > 0 && !_stacked ? 118 : 0)) / (Math.Max(1, item.Value.Length) * 0.61f))), Ink.PaperText, 600);
            value.OneLine = true;
            var top = new View { Row = !_stacked, Across = _stacked ? Place.Start : Place.Center, Along = Place.Between }.Add(value, item.Side.Length == 0 ? null : Text(item.Side, Sized(13), Ink.PaperQuiet));
            card.Add(Speak(new View { Padding = new Edges(0, 0, 10, 0), LineBottom = true, Line = Ink.PaperLine }.Add(top, Space(2), Text(item.Place, Sized(14), Ink.PaperQuiet)), Sentence(item.Value, item.Side, item.Place), Role.Text));
            int columns = _scale > 1.6f ? 1 : _scale > 1.1f ? 2 : 3;
            var facts = new View { Row = true, Wraps = true };
            foreach (Figure fact in item.Facts)
            {
                var name = new View { Row = true, Across = Place.Center }.Add(Text(fact.Label, Sized(12.5f), Ink.PaperQuiet));
                if (fact.Term != null) name.Add(new View { Margin = new Edges(0, 0, 0, 4) }.Add(Icon("info", 12, Ink.PaperQuiet)));
                View cell = new View { WidthShare = 1f / columns, MinHeight = 50, Padding = new Edges(8, 6, 4, 0) }.Add(Text(fact.Value, Sized(16.5f), Ink.PaperText, 600), name);
                Speak(cell, fact.Value + " " + fact.Label, Role.Text);
                if (fact.Term != null)
                {
                    Tappable(cell, fact.Term);
                    cell.Spoken = Sentence(fact.Value + " " + fact.Label, "Tap for what it means");
                }
                facts.Add(cell);
            }
            return card.Add(facts);
        }

        private View Grip(GripItem item)
        {
            var bar = new View { Width = 44, Height = 5, Corner = 2.5f, Fill = Ink.Level };
            var grip = new View { Drags = true, Fill = Ink.Background, Corner = GripOver, TopCornersOnly = true, MinHeight = Touch, Padding = new Edges(9, Side, item.IsDown ? 12 : 0, Side), Across = Place.Center }.Add(bar);
            if (item.IsDown) grip.Add(Space(10), Text(item.Tap.Label, Sized(16), Ink.Text, 600));
            return Tappable(grip, item.Tap);
        }

        private View Legend(LegendItem item)
        {
            if ((item.Low.Length + item.High.Length) * Sized(13) * WideLetter > _options.Width - 2 * Side - item.Inks.Count * 25)
            {
                // Large words do not fit beside the colors, so they go below them.
                var colors = new View { Row = true };
                for (int i = 0; i < item.Inks.Count; i++) colors.Add(new View { Grow = 1, Height = 6, Corner = 3, Fill = item.Inks[i], Margin = new Edges(0, 0, 0, i == 0 ? 0 : 7) });
                return Speak(new View().Add(colors, Space(6), new View { Row = true, Wraps = true, Along = Place.Between }.Add(Text(item.Low, Sized(13), Ink.QuietText), Text(item.High, Sized(13), Ink.QuietText))), "Colors go from " + item.Low + " to " + item.High, Role.Text);
            }
            var row = new View { Row = true, Across = Place.Center }.Add(Text(item.Low, Sized(13), Ink.QuietText));
            foreach (Ink ink in item.Inks) row.Add(new View { Grow = 1, Height = 6, Corner = 3, Fill = ink, Margin = new Edges(0, 0, 0, 7) });
            row.Add(new View { Width = 7 }, Text(item.High, Sized(13), Ink.QuietText));
            return Speak(row, "Colors go from " + item.Low + " to " + item.High, Role.Text);
        }

        /// <summary>A block that lies over the lower edge of a map. It scrolls when large text needs more room.</summary>
        private View Panel(PanelItem item)
        {
            View inside = Body(item.About, false);
            inside.Padding = new Edges(6, 0, 10, 0);
            var panel = new View { Fill = Ink.Background, Corner = 20, TopCornersOnly = true, MaxHeight = _options.Height * 0.42f, MinHeight = 0, Shrink = 1 };
            panel.Add(new View { Key = "panel " + item.About.Subject, Scrolls = true, Shrink = 1, MinHeight = 0 }.Add(inside));
            if (item.Actions.Count > 0)
            {
                View buttons = ButtonRow(item.Actions);
                buttons.Key = "panel-buttons";
                buttons.Padding = new Edges(2, Side, 10, Side);
                panel.Add(buttons);
            }
            return panel;
        }

        private View Card(CardItem item)
        {
            var card = new View { Fill = Ink.Raised, Corner = PanelCorner, Padding = Edges.Of(14, Inside) };
            var words = new View { Grow = 1, Shrink = 1 };
            if (item.Title.Length > 0) words.Add(Text(item.Title, Sized(16), Ink.Text, 600));
            if (item.Detail.Length > 0) words.Add(item.Title.Length > 0 ? Space(4) : null, Text(item.Detail, Sized(14), Ink.QuietText));
            Speak(words, Sentence(item.Kind == CardKind.Tip ? "Tip" : item.Kind == CardKind.Alert ? "Needs you" : item.Kind == CardKind.Lesson ? "Lesson" : "", item.Title, item.Detail), Role.Text);
            string icon = item.Kind == CardKind.Alert ? "alert" : item.Kind == CardKind.Tip ? "info" : item.Kind == CardKind.Lesson ? "study" : "";
            card.Add(icon.Length == 0 ? words : new View { Row = true, Across = Place.Start }.Add(
                new View { Margin = new Edges(1, 12, 0, 0) }.Add(Icon(icon, 20, item.Kind == CardKind.Alert ? Ink.Warning : Ink.Accent, 1.9f)), words));
            if (item.Meter >= 0) card.Add(Space(10), Meter(item.Meter));
            if (item.Actions.Count == 0) return card;

            View row = CardButtons(item.Actions);
            row.Margin = new Edges(10, 0, 0, 0);
            return card.Add(row);
        }

        private View CardButtons(List<PageButton> buttons)
        {
            var row = new View { Row = true, Wraps = true };
            foreach (PageButton button in buttons)
            {
                bool quiet = button.Style == ButtonStyle.Quiet;
                View text = Text(button.Label, Sized(15), quiet ? Ink.Accent : button.Style == ButtonStyle.Main ? Ink.MainButtonText : Ink.Text, 600);
                row.Add(Tappable(new View
                {
                    MinHeight = Touch, MinWidth = Touch, Shrink = 1, Corner = 11, Padding = Edges.Of(8, quiet ? 6 : 16), Along = Place.Center, Across = Place.Center, Margin = new Edges(0, 10, 0, 0),
                    Fill = quiet ? (Ink?)null : button.Style == ButtonStyle.Main ? Ink.MainButton : Ink.Track,
                }.Add(text), button));
            }
            return row;
        }

        private static readonly Ink[] SplitInks = { Ink.Blue, Ink.Coral, Ink.Gold, Ink.Green, Ink.Violet, Ink.Teal };

        private View Split(SplitItem item)
        {
            var all = new View();
            if (item.Title.Length > 0) all.Add(Text(item.Title, Sized(14), Ink.QuietText), Space(8));
            var bar = new View { Row = true, Height = 12 };
            var names = new View { Row = true, Wraps = true, Margin = new Edges(8, 0, 0, 0) };
            for (int i = 0; i < item.Parts.Count; i++)
            {
                SplitPart part = item.Parts[i];
                Ink ink = SplitInks[Math.Min(i, SplitInks.Length - 1)];
                if (part.Share > 0) bar.Add(new View { Grow = (float)part.Share, MinWidth = 3, Corner = 3, Fill = ink, Margin = i == 0 ? default : new Edges(0, 0, 0, 2) });
                View name = Text(part.Label + "  " + part.Value, Sized(13), Ink.QuietText);
                name.Shrink = 1;
                names.Add(new View { Row = true, Shrink = 1, Across = Place.Center, Margin = new Edges(4, 16, 0, 0) }.Add(
                    new View { Width = 9, Height = 9, Corner = 3, Fill = ink, Margin = new Edges(0, 6, 0, 0) }, name));
            }
            return Speak(all.Add(bar, names), Sentence(item.Title, string.Join(", ", item.Parts.ConvertAll(part => part.Label + " " + part.Value))), Role.Text);
        }

        // ---- Small pieces -----------------------------------------------------------------------------------

        private View Text(string words, float size, Ink ink, int weight = 400) =>
            new View { Kind = ViewKind.Text, Words = words, Size = size, Ink = ink, Weight = _options.Bold ? Math.Min(600, weight + 100) : weight, Shrink = 0 };

        private static View Space(float height) => new View { Height = height };

        private static View Icon(string name, float size, Ink ink, float thickness = 1.7f) =>
            new View { Kind = ViewKind.Icon, Name = name, Width = size, Height = size, Ink = ink, Size = thickness };

        private static View Meter(double share)
        {
            float part = (float)Math.Max(0, Math.Min(1, share));
            return new View { Row = true, Height = 6, Corner = 3, Fill = Ink.Track }.Add(new View { WidthShare = part, Corner = 3, Fill = Ink.Accent });
        }

        private static View Speak(View view, string words, Role role)
        {
            view.Spoken = words;
            view.Role = role;
            return view;
        }

        private static View Tappable(View view, PageButton button)
        {
            view.Tap = button;
            view.Role = Role.Button;
            view.Selected = button.Selected;
            view.Spoken = button.Spoken;
            foreach (View child in view.All())
            {
                if (child != view) child.Spoken = "";
            }
            return view;
        }

        /// <summary>Parts read one after the other, with a pause between them.</summary>
        private static string Sentence(params string[] parts)
        {
            var said = new List<string>();
            foreach (string part in parts)
            {
                if (part.Length > 0) said.Add(part.Replace("\n", ". ").TrimEnd('.', ' '));
            }
            return string.Join(". ", said);
        }

        private static string Arrow(Tone tone) => tone == Tone.Up ? "\u25B2 " : tone == Tone.Down ? "\u25BC " : "";
        private static string SayTone(Tone tone) => tone == Tone.Up ? "Up " : tone == Tone.Down ? "Down " : "";

        private static Ink InkOf(Tone tone)
        {
            switch (tone)
            {
                case Tone.Quiet: return Ink.QuietText;
                case Tone.Up: return Ink.Up;
                case Tone.Down: return Ink.Down;
                case Tone.Accent: return Ink.Accent;
                case Tone.Warning: return Ink.Warning;
                default: return Ink.Text;
            }
        }
    }
}
