using System;
using Tycoon.Charts;

namespace Tycoon.Screens.Layout
{
    public sealed partial class PageLayout
    {
        /// <summary>
        /// The picture of a year. It is shared as it is, so its letters depend on its width and not on the text size of the phone.
        /// Whoever uses large text finds the same facts below it.
        /// </summary>
        private View Poster(PosterItem item)
        {
            const float usual = 396; // The numbers below are for a poster this wide.
            float wide = Math.Min(_options.Width - 2 * Side, 460), unit = wide / usual;
            float S(float size) => size * unit;
            View Words(string text, float size, Ink ink, int weight = 400)
            {
                View words = Text(text, S(size), ink, weight);
                words.Shrink = 1;
                return words;
            }
            View One(string text, float size, float room, Ink ink, int weight)
            {
                View words = Text(text, Math.Min(S(size), S(room) / (Math.Max(1, text.Length) * 0.6f)), ink, weight);
                words.OneLine = true;
                return words;
            }

            bool hasPicture = item.Picture.Length > 0;
            float head = hasPicture ? 206 : 356;
            var poster = new View { Key = item.Key, Width = wide, Height = S(516), Fill = Ink.Track, FillTop = Ink.Sky, Clips = true, Padding = Edges.Of(S(20), S(20)), LineAround = true, Line = Ink.Gold, LineWidth = 1.2f };
            var top = new View { Row = true, Height = S(150) };
            top.Add(new View { Width = S(head) }.Add(One(item.Year.ToString(System.Globalization.CultureInfo.InvariantCulture), 58, head, Ink.Gold, 600), Words(item.Title, 21, Ink.Text, 600), Space(S(4)), Words(item.Name, 13, Ink.QuietText)));
            if (hasPicture) top.Add(new View { Kind = ViewKind.Picture, Name = item.Picture, Width = S(150), Height = S(150) });
            poster.Add(top, Space(S(10)));
            poster.Add(Words("Net worth", 13, Ink.QuietText), One(item.To, 36, 352, Ink.Text, 600));
            string change = item.Change.Length == 0 ? "Started at " + item.From : Arrow(item.ChangeTone) + item.Change + (item.Change.Length + item.From.Length > 34 ? "" : ", from " + item.From);
            poster.Add(One(change, 14, 352, InkOf(item.ChangeTone), 500), Space(S(10)));
            if (item.Line is ReadableLine line) poster.Add(new View { Kind = ViewKind.Chart, Height = S(70), IsStill = true, Draw = (width, height) => ChartBuilder.Spark("", line, width, height, SmallestText) });
            var facts = new View { Row = true, Wraps = true, Margin = new Edges(S(10), 0, 0, 0) };
            foreach (Figure fact in item.Facts)
                facts.Add(new View { WidthShare = 0.5f, Height = S(41), Padding = new Edges(0, S(8), 0, 0) }.Add(One(Arrow(fact.Tone) + fact.Value, 14.5f, 166, InkOf(fact.Tone), 600), One(fact.Label, 12, 166, Ink.QuietText, 400)));
            poster.Add(facts, new View { Grow = 1 });
            View foot = Words("Bricks & Tickers", 12.5f, Ink.Gold, 600);
            poster.Add(foot);
            var said = new System.Collections.Generic.List<string> { "Your year " + item.Year, item.Title, "Net worth " + item.To, SayTone(item.ChangeTone) + item.Change };
            foreach (Figure fact in item.Facts) said.Add(fact.Label + ": " + SayTone(fact.Tone) + fact.Value);
            Speak(poster, Sentence(said.ToArray()), Role.Image);

            var all = new View { Across = Place.Center }.Add(poster);
            if (item.Facts.Count == 0 || _scale <= 1.1f) return all;
            var rows = new FiguresItem();
            rows.Figures.AddRange(item.Facts);
            return new View().Add(all, Space(14), Figures(rows));
        }
    }
}
