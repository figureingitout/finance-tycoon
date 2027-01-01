using Tycoon.Charts;

namespace Tycoon.Screens.Layout
{
    public sealed partial class PageLayout
    {
        /// <summary>Somebody's letters in a circle, who they are, and what they said in a bubble below.</summary>
        private View Person(PersonItem item)
        {
            var card = new View { Fill = Ink.Raised, Corner = PanelCorner, Padding = Edges.Of(14, Inside), LineAround = item.IsPlayer, Line = Ink.Accent, LineWidth = item.IsPlayer ? 1.4f : 0 };
            if (item.Name.Length > 0)
            {
                var words = new View { Grow = 1, Shrink = 1, Along = Place.Center }.Add(Text(item.Name, Sized(16), Ink.Text, 600));
                if (item.Detail.Length > 0) words.Add(Space(2), Text(item.Detail, Sized(13), Ink.QuietText));
                View? right = null;
                if (item.Value.Length > 0)
                {
                    right = new View { Shrink = 0, Across = _stacked ? Place.Start : Place.End, Along = Place.Center, Margin = _stacked ? new Edges(3, 0, 0, 0) : new Edges(0, 0, 0, 12) }.Add(Text(item.Value, Sized(16), Ink.Text, 500));
                    if (item.Note.Length > 0) right.Add(Space(2), Text(item.Note, Sized(13), InkOf(item.NoteTone)));
                }
                View middle = new View { Row = !_stacked, Grow = 1, Shrink = 1, Across = _stacked ? Place.Stretch : Place.Center }.Add(_stacked ? Loosen(words) : words, right);
                var top = new View { Row = true, Across = Place.Center, MinHeight = Touch }.Add(Letters(item, 42), middle);
                string said = Sentence(item.Name, item.Detail, item.Value, item.Note);
                if (item.Tap == null) Speak(top, said, Role.Text);
                else
                {
                    top.Add(new View { Margin = new Edges(0, 0, 0, 8) }.Add(Icon("next", 16, Ink.Level, 2)));
                    Tappable(top, item.Tap);
                    top.Spoken = said;
                }
                card.Add(top);
            }
            if (item.Quote.Length > 0)
            {
                View bubble = Bubble(item.Quote, item.QuoteOn);
                bubble.Grow = item.Name.Length == 0 ? 1 : 0;
                bubble.Shrink = 1;
                card.Add(item.Name.Length > 0 ? Space(10) : null, item.Name.Length > 0 ? bubble : new View { Row = true }.Add(Letters(item, 32), bubble));
            }
            if (item.Answered.Length > 0) card.Add(Space(8), Speak(new View { Across = Place.End }.Add(Text(item.Answered, Sized(13), Ink.Accent, 500)), item.Answered, Role.Text));
            if (item.Reply.Length > 0) card.Add(Space(8), Bubble(item.Reply, ""));
            if (item.Actions.Count == 0) return card;
            View row = CardButtons(item.Actions);
            row.Margin = new Edges(10, 0, 0, 0);
            return card.Add(row);
        }

        private View Letters(PersonItem item, float wide) => new View
        {
            Width = wide, Height = wide, Corner = wide / 2, Fill = item.Ink, FillStrength = TileStrength, LineAround = true, Line = item.Ink, LineWidth = 1.4f, Along = Place.Center, Across = Place.Center, Margin = new Edges(0, 12, 0, 0),
        }.Add(new View { Kind = ViewKind.Text, Words = item.Initials, Size = wide * 0.38f, Ink = item.Ink, Weight = 600, OneLine = true, Shrink = 0 });

        private View Bubble(string words, string day)
        {
            var bubble = new View { Fill = Ink.Track, Corner = 14, Padding = Edges.Of(10, 13) }.Add(Text(words, Sized(15), Ink.Text));
            if (day.Length > 0) bubble.Add(Space(4), Text(day, Sized(12), Ink.QuietText));
            return Speak(bubble, Sentence(words, day), Role.Text);
        }
    }
}
