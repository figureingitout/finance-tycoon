using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Companies
{
    /// <summary>One headline of a story.</summary>
    public sealed class StoryLine
    {
        public GameDate Date { get; internal set; }
        public string Text { get; internal set; } = "";

        internal StoryLine() { }

        public StoryLine(GameDate date, string text)
        {
            Date = date;
            Text = text;
        }

        public static StoryLine Sync(StateSync s, StoryLine line)
        {
            line ??= new StoryLine();
            line.Date = s.Value("date", line.Date);
            line.Text = s.Value("text", line.Text);
            return line;
        }
    }

    /// <summary>
    /// Something that happens to a company over weeks. How it ends is decided on the first day and stays hidden. Each
    /// headline is a hint, and the price moves to what the crowd makes of it.
    /// </summary>
    public sealed class Story
    {
        public string Kind { get; internal set; } = "";

        /// <summary>The other company in it, by its place on the exchange, or -1.</summary>
        public int Rival { get; internal set; } = -1;

        /// <summary>True for the second company of two rivals. Its side follows the first one's.</summary>
        internal bool Follows;
        internal bool EndsWell;

        /// <summary>How likely other traders think a good end is.</summary>
        public Fix Chance { get; internal set; }

        /// <summary>What a share is worth after a good and a bad end, where 1 is its worth before the story.</summary>
        internal Fix Good = Fix.One, Bad = Fix.One;
        internal int BeatsLeft;

        /// <summary>The day of the next headline.</summary>
        internal GameDate Next;
        public bool IsOver { get; internal set; }

        /// <summary>Everything published so far, oldest first.</summary>
        public List<StoryLine> Lines { get; } = new List<StoryLine>();

        /// <summary>What the story does to the worth of a share today.</summary>
        internal Fix Factor => IsOver ? Fix.One : Chance * Good + (Fix.One - Chance) * Bad;

        /// <summary>How far analysts think a good and a bad end would move today's price.</summary>
        public Fix MoveIfGood => Good / Factor - Fix.One;
        public Fix MoveIfBad => Bad / Factor - Fix.One;

        internal static Story Sync(StateSync s, Story story)
        {
            story ??= new Story();
            story.Kind = s.Value("kind", story.Kind);
            story.Rival = s.Value("rival", story.Rival);
            story.Follows = s.Value("follows", story.Follows);
            story.EndsWell = s.Value("ends_well", story.EndsWell);
            story.Chance = s.Value("chance", story.Chance);
            story.Good = s.Value("good", story.Good);
            story.Bad = s.Value("bad", story.Bad);
            story.BeatsLeft = s.Value("beats_left", story.BeatsLeft);
            story.Next = s.Value("next", story.Next);
            story.IsOver = s.Value("is_over", story.IsOver);
            s.List("lines", story.Lines, StoryLine.Sync);
            return story;
        }
    }
}
