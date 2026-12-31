using System;
using System.Collections.Generic;
using Tycoon.Charts;

namespace Tycoon.Screens.Layout
{
    /// <summary>
    /// The desk. One picture holds the window, the desk and the stands, and lies against the bottom of its place. The
    /// monitors are drawn in front of the stands, so what is on them stays sharp and fits every phone.
    /// </summary>
    public sealed partial class PageLayout
    {
        // The pictures from art/desk.py, all counted in widths of the picture: how high they are, and how high a monitor hangs above the bottom.
        private const float UprightHigh = 2.2f, UprightFoot = 0.51f, SidewaysHigh = 0.62f, SidewaysFoot = 0.141f;

        /// <summary>The edge of a monitor, and the least height of one with a chart.</summary>
        private const float Bezel = 3, LeastChart = 210;

        /// <summary>The average letter of the news, in text sizes. Used to end a headline before it runs off the monitor.</summary>
        private const float LetterWidth = 0.53f, LineHeight = 1.21f;

        /// <summary>The money and time, the name of the page, the buttons and the tabs, about as high as they come out.</summary>
        private float AroundDesk(bool sideways) => sideways ? Touch + 6 + FooterHeight : Touch + 4 + Touch + 6 + FooterHeight + 58;
        private const float FooterHeight = 66, SidewaysButtons = 290;

        private static DeskItem? DeskOf(Page page) => page.Items.Find(item => item is DeskItem) as DeskItem;

        /// <summary>The window and the desk, behind everything on the page.</summary>
        private View Room(DeskItem desk)
        {
            string name = "photo/desk-" + (_options.Sideways ? "sideways" : "upright") + (desk.IsDark ? "-night" : "-day");
            var picture = new View { Kind = ViewKind.Picture, Name = name, Crops = true, Height = _options.Width * (_options.Sideways ? SidewaysHigh : UprightHigh), Shrink = 0 };

            // What stands above the monitors is read against the window, so the window is darker there. The shade ends behind the monitors.
            float high = _options.Safe.Top + (_options.Sideways ? Touch : 2 * Touch) + 24;
            View shade = new View { Covers = true }.Add(new View { Height = high, Shrink = 0, Fill = Ink.Scrim, FillStrength = 0.5f });
            return new View { Key = "room", Covers = true, Along = Place.End, Clips = true }.Add(picture, shade);
        }

        private View Desk(DeskItem item)
        {
            bool sideways = _options.Sideways;
            Edges safe = _options.Safe;

            // The foot of the picture lies behind the buttons, and sideways also behind the home bar.
            float foot = Math.Max(4, _options.Width * (sideways ? SidewaysFoot : UprightFoot) - FooterHeight - (sideways ? safe.Bottom : 0));
            float room = _options.Height - safe.Top - safe.Bottom - AroundDesk(sideways);
            var floor = new View { Height = foot, Shrink = 1 };
            if (sideways)
            {
                // The monitors on the sides reach past the edges of the phone, and what is on them keeps clear of its corners.
                float text = Math.Min(Sized(12), 14), wide = _options.Width, high = Math.Max(LeastChart, room - foot);
                var left = Monitor(new View { WidthShare = 0.262f, Margin = new Edges(0, 9, 0, -Bezel) }, ListPart(item, text, safe.Left, 4, false), NewsPart(item, text, wide * 0.262f - safe.Left - 20, high - 4 * RowHeight(text) - 2 * HeadHeight(text) - 2 * Bezel - 6, safe.Left));
                var middle = Monitor(new View { Grow = 1, Shrink = 1 }, ChartPart(item, wide * 0.476f - 26, high - Bezel * 2 - Touch, true));
                var right = Monitor(new View { WidthShare = 0.262f, Margin = new Edges(0, -Bezel, 0, 9) }, OrdersPart(item, text, safe.Right, Math.Max(1, Math.Min(3, ((int)((high - 2 * Bezel - HeadHeight(text)) / (RowHeight(text) - 1)) - 1) / 2))));
                var row = new View { Row = true, Grow = 1, Shrink = 1, MinHeight = 0 }.Add(left, middle, right);
                return new View { Grow = 1, Shrink = 1, MinHeight = 0, Margin = new Edges(0, -safe.Right, 0, -safe.Left) }.Add(row, floor);
            }

            float size = Math.Min(Sized(13.5f), 23), side = 12, across = _options.Width - 2 * side - 2 * Bezel;
            int lines = Math.Min(item.List.Count, room < 480 || _stacked ? 3 : 5);
            float top = HeadHeight(size) + lines * RowHeight(size) + 6;
            View list = ListPart(item, size, 0, lines, true);
            View? news = null;
            if (!_stacked)
            {
                list.WidthShare = 0.5f;
                news = NewsPart(item, Sized(12.5f), across / 2 - 20, top - HeadHeight(size) - 8, 0);
                news.WidthShare = 0.5f;
                news.LineAround = false;
            }
            float left2 = room - foot - top - 2 * Bezel - Gap;
            var upper = Monitor(new View { Height = top + 2 * Bezel, Shrink = 0 }, new View { Row = true, Grow = 1 }.Add(list, news));
            var lower = Monitor(new View { Grow = 1, Shrink = 1, MinHeight = LeastChart, Margin = new Edges(Gap, 0, 0, 0) }, ChartPart(item, across - 8, Math.Max(LeastChart, left2) - 2 * Bezel - Touch * 1.8f, false));
            return new View { Grow = 1, Shrink = 1, MinHeight = 0, Padding = Edges.Of(0, side) }.Add(upper, lower, floor);
        }

        /// <summary>A dark frame with a lit screen in it.</summary>
        private static View Monitor(View frame, params View?[] shown)
        {
            frame.Fill = Ink.Bezel;
            frame.Corner = 8;
            frame.Padding = Edges.Of(Bezel, Bezel);
            return frame.Add(new View { Fill = Ink.Background, Corner = 5, Clips = true, Grow = 1, Shrink = 1, MinHeight = 0 }.Add(shown));
        }

        private static float HeadHeight(float text) => (float)Math.Ceiling(text * 0.9f * LineHeight + 10);
        private static float RowHeight(float text) => (float)Math.Ceiling(text * LineHeight + 11);

        /// <summary>The strip that names a part of a monitor.</summary>
        private View Head(string title, float text, float inset, bool isLeft) =>
            new View { Fill = Ink.Raised, Height = HeadHeight(text), Shrink = 0, Along = Place.Center, Padding = Inset(inset, isLeft, 0) }.Add(Text(title, Math.Max(SmallestText, text * 0.9f), Ink.Text, 600));

        private static Edges Inset(float inset, bool isLeft, float upAndDown) => new Edges(upAndDown, isLeft ? 9 : Math.Max(9, inset), upAndDown, isLeft ? Math.Max(9, inset) : 9);

        private View ListPart(DeskItem item, float text, float inset, int lines, bool fills)
        {
            var part = new View { Grow = fills ? 1 : 0, Shrink = 0, MinHeight = Touch }.Add(Head("Your list", text, inset, true));
            for (int i = 0; i < Math.Min(lines, item.List.Count); i++)
            {
                DeskQuote quote = item.List[i];
                View Cell(string words, float share, Place align, Ink ink, int weight)
                {
                    View cell = Text(words, text, ink, weight);
                    cell.OneLine = true;
                    cell.Align = align;
                    cell.WidthShare = share;
                    return cell;
                }
                var row = new View { Row = true, Across = Place.Center, Height = RowHeight(text), Shrink = 0, Padding = Inset(inset, true, 0) }.Add(
                    Cell(quote.Ticker, 0.28f, Place.Start, Ink.Text, 600), Cell(quote.Price, 0.33f, Place.End, Ink.Text, 400), Cell(Arrow(quote.Tone) + quote.Change, 0.39f, Place.End, InkOf(quote.Tone), 500));
                if (quote.IsShown) row.Fill = Ink.Track;
                part.Add(row);
            }
            Tappable(part, item.OpenList);
            part.Spoken = "Your list. " + string.Join(". ", item.List.GetRange(0, Math.Min(lines, item.List.Count)).ConvertAll(quote => quote.Name + ", " + quote.Price + " dollars, " + SayTone(quote.Tone).ToLowerInvariant() + quote.Change)) + ". " + item.OpenList.Spoken;
            return part;
        }

        /// <param name="width">What a line of text has.</param>
        /// <param name="height">What all of them have together.</param>
        private View NewsPart(DeskItem item, float text, float width, float height, float inset)
        {
            var part = new View { Grow = 1, Shrink = 1, MinHeight = Touch }.Add(Head("News", text * 1.08f, inset, true));
            var said = new List<string>();
            int letters = Math.Max(8, (int)(width / (text * LetterWidth)));
            float line = text * LineHeight, used = 0;
            foreach (DeskNews news in item.News)
            {
                string words = news.When + "  " + news.Text;
                int room = (int)((height - used - 6) / line);
                if (room < 1 || (said.Count > 0 && Lines(words, letters) > room)) break;
                int most = room * letters - letters / 3;
                if (Lines(words, letters) > room) words = words.Substring(0, Math.Min(words.Length, Math.Max(4, most - 1))).TrimEnd() + "\u2026";
                part.Add(new View { Padding = Inset(inset, true, 0), Margin = new Edges(6, 0, 0, 0) }.Add(Text(words, text, Ink.Text)));
                used += Lines(words, letters) * line + 6;
                said.Add(news.When + ". " + news.Text);
            }
            if (said.Count == 0) part.Add(new View { Padding = Inset(inset, true, 6) }.Add(Text("No news yet", text, Ink.QuietText)));
            Tappable(part, item.OpenNews);
            part.Spoken = Sentence("News", string.Join(". ", said), item.OpenNews.Spoken);
            return part;
        }

        /// <summary>How many lines words need, when no word is split.</summary>
        private static int Lines(string words, int letters)
        {
            int lines = 1, used = 0;
            foreach (string word in words.Split(' '))
            {
                if (used > 0 && used + 1 + word.Length > letters)
                {
                    lines++;
                    used = 0;
                }
                used += (used > 0 ? 1 : 0) + word.Length;
            }
            return lines;
        }

        /// <param name="beside">True for the ranges beside the name, where the monitor is wide and low.</param>
        private View ChartPart(DeskItem item, float width, float height, bool beside)
        {
            float text = Math.Min(Sized(beside ? 13 : 15), beside ? _stacked ? 12 : 13 : 20);
            float free = beside ? width - item.Ranges.Choices.Count * Touch - 4 : width - 20 - (item.Price.Length + item.Change.Length + 9) * text * WideLetter;
            bool fits = item.Name.Length * text * 0.56f <= free;
            View name = Text(fits ? item.Name : item.Ticker, text, Ink.Text, 600), price = Text(item.Price, text, Ink.Text), change = Text(Arrow(item.Tone) + item.Change + (beside ? "" : " today"), Math.Max(SmallestText, text * 0.87f), InkOf(item.Tone), 500);
            name.OneLine = price.OneLine = change.OneLine = true;
            change.Margin = new Edges(0, 0, 0, 7);
            bool below = beside && _stacked;
            if (below) change.Margin = default;
            var figures = new View { Row = !below, Across = below ? Place.Start : Place.Center, Shrink = 0 }.Add(price, change);
            View title = new View { Row = !beside, Across = beside ? Place.Start : Place.Center, Grow = beside ? 1 : 0, Shrink = 1, Clips = true };
            if (beside) title.Add(name, figures);
            else title.Add(new View { Shrink = 1, Clips = true, Margin = new Edges(0, 7, 0, 0) }.Add(name), figures);
            Speak(title, Sentence(item.Name, item.Price, SayTone(item.Tone) + item.Change + " today"), Role.Heading);

            var ranges = new View { Row = true };
            foreach (PageButton choice in item.Ranges.Choices)
            {
                View label = Text(choice.Label, Math.Min(Sized(12), 17), choice.Selected ? Ink.MainButtonText : Ink.Text, 600);
                label.OneLine = true;
                View pill = new View { MinHeight = 26, Corner = 7, Padding = Edges.Of(4, 8), Along = Place.Center, Across = Place.Center, Fill = choice.Selected ? Ink.MainButton : Ink.Track }.Add(label);
                ranges.Add(Tappable(new View { MinHeight = Touch, MinWidth = Touch, Along = Place.Center, Across = Place.Center, Margin = new Edges(0, beside ? 0 : 6, 0, 0) }.Add(pill), choice));
            }
            var part = new View { Grow = 1, Shrink = 1, MinHeight = 0 };
            if (beside) part.Add(new View { Row = true, Across = Place.Center, Padding = new Edges(0, 2, 0, 10) }.Add(title, ranges));
            else part.Add(new View { Padding = new Edges(9, 10, 0, 10) }.Add(title), new View { Padding = Edges.Of(0, 7) }.Add(ranges));

            // The chart has its own say in words, which the drawer reads from the drawing. A finger opens it instead of reading it.
            float letters = Math.Min(BodySize, 18) * (beside ? 0.62f : 0.74f);
            var chart = new View { Kind = ViewKind.Chart, Draw = (w, h) => item.Draw(w, h, letters), IsStill = true, Grow = 1, Shrink = 1, MinHeight = 0, LikelyWidth = width, LikelyHeight = height };
            return part.Add(Tappable(new View { Grow = 1, Shrink = 1, MinHeight = Touch, Padding = new Edges(0, 2, 2, 2), Clips = true }.Add(chart), item.OpenChart));
        }

        /// <summary>Who sells and who buys, with the two best prices next to each other in the middle.</summary>
        private View OrdersPart(DeskItem item, float text, float inset, int each)
        {
            var part = new View { Grow = 1, Shrink = 1, MinHeight = Touch }.Add(Head("Buyers and sellers", text, inset, false));
            float high = RowHeight(text) - 1;
            void Line(DeskOrder order, Ink ink, Ink bar)
            {
                View price = Text(order.Price, text, ink), shares = Text(order.Shares, text, Ink.Text);
                price.OneLine = shares.OneLine = true;
                var behind = new View { Covers = true, Row = true, Along = Place.End, Padding = Inset(inset, false, 1) }.Add(new View { WidthShare = Math.Max(0.02f, order.Part * 0.62f), Fill = bar, Corner = 2 });
                part.Add(new View { Row = true, Across = Place.Center, Along = Place.Between, Height = high, Shrink = 0, Padding = Inset(inset + 4, false, 0) }.Add(behind, price, shares));
            }
            for (int i = Math.Min(each, item.Sellers.Count) - 1; i >= 0; i--) Line(item.Sellers[i], Ink.Down, Ink.DownVolume);
            View now = Text(item.Price.Replace("$", ""), text, Ink.Text, 600), apart = Text(item.Apart, Math.Max(SmallestText, text * 0.9f), Ink.QuietText);
            now.OneLine = apart.OneLine = true;
            part.Add(new View { Row = true, Across = Place.Center, Along = Place.Between, Height = high, Shrink = 0, Fill = Ink.Raised, Padding = Inset(inset + 4, false, 0) }.Add(now, apart));
            for (int i = 0; i < Math.Min(each, item.Buyers.Count); i++) Line(item.Buyers[i], Ink.Up, Ink.UpVolume);
            Tappable(part, item.OpenOrders);
            part.Spoken = Sentence("Buyers and sellers", item.Sellers.Count == 0 ? "" : "Sellers want " + item.Sellers[0].Price, item.Buyers.Count == 0 ? "" : "Buyers offer " + item.Buyers[0].Price, item.OpenOrders.Spoken);
            return part;
        }
    }
}
