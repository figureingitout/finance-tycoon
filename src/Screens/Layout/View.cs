using System;
using System.Collections.Generic;
using Tycoon.Charts;

namespace Tycoon.Screens.Layout
{
    public enum ViewKind
    {
        Box = 0,
        Text = 1,
        Field = 2,
        Chart = 3,
        Picture = 4,
        Icon = 5,
        Map = 6,
        Walk = 7,
    }

    public enum Place
    {
        Start = 0,
        Center = 1,
        End = 2,
        Between = 3,
        Stretch = 4,
    }

    public enum Role
    {
        None = 0,
        Text = 1,
        Heading = 2,
        Button = 3,
        Image = 4,
        Field = 5,
        Switch = 6,
        Tab = 7,
    }

    /// <summary>How something new comes into view.</summary>
    public enum Entrance
    {
        AtOnce,

        /// <summary>From clear to solid.</summary>
        Fades,

        /// <summary>From clear to solid, while it moves up a little.</summary>
        Settles,

        /// <summary>From below the edge of the screen.</summary>
        Slides,

        /// <summary>A picture from the ground up, with a soft edge.</summary>
        Rises,

        /// <summary>Comes a little nearer all the time. What is in it comes in by itself.</summary>
        Nears,

        /// <summary>A little too large at first, with a light that runs over it.</summary>
        Shines,

        /// <summary>From a little above, slowly.</summary>
        Sinks,
    }

    public readonly struct Edges
    {
        public readonly float Top, Right, Bottom, Left;

        public Edges(float top, float right, float bottom, float left)
        {
            Top = top;
            Right = right;
            Bottom = bottom;
            Left = left;
        }

        public static Edges Of(float upAndDown, float sides) => new Edges(upAndDown, sides, upAndDown, sides);
    }

    /// <summary>
    /// One rectangle on the screen, with every size and color decided. It follows the flexbox rules that both Unity
    /// and web browsers have, so the phone and the picture maker show the same thing. Nothing in it draws.
    /// </summary>
    public sealed class View
    {
        public ViewKind Kind;

        /// <summary>The same view keeps its key, so the drawer can reword it in place.</summary>
        public string Key = "";
        public List<View> Children = new List<View>();

        // ---- Place and size, in points ----
        public bool Row;
        public bool Wraps;
        public float Grow;
        public float Shrink;

        /// <summary>Below zero where the content decides.</summary>
        public float Width = -1, Height = -1, MinWidth = -1, MinHeight = -1, MaxHeight = -1;

        /// <summary>Part of the row's width from 0 to 1, or below zero.</summary>
        public float WidthShare = -1;
        public Edges Padding, Margin;
        public Place Along;
        public Place Across = Place.Stretch;

        /// <summary>Taken out of the flow and put over everything, filling its parent.</summary>
        public bool Covers;
        public bool Scrolls;

        /// <summary>For something that scrolls: true if the player came back to it, so it opens where it was left.</summary>
        public bool Returned;

        // ---- Look ----
        public Ink? Fill;
        public float FillStrength = 1;

        /// <summary>A color that is not one of the app's own, such as one of a paint shop: six letters and digits. Empty for none.</summary>
        public string FillColor = "";

        /// <summary>The color at the top, which has run into <see cref="Fill"/> after <see cref="SkyHeight"/> points. Null for one color.</summary>
        public Ink? FillTop;
        public const float SkyHeight = 240;
        public float Corner;

        /// <summary>Only the top corners are round, as on a sheet.</summary>
        public bool TopCornersOnly;
        public Ink? Line;
        public bool LineTop, LineBottom, LineAround;
        public float LineWidth = 1;

        /// <summary>Whatever scrolls moves once so that this can be seen, each time these words change. Empty for never.</summary>
        public string Reveal = "";

        /// <summary>The key of something that scrolls. This is seen only while that is out of sight above, or only while it is not. Empty for always.</summary>
        public string OnceGone = "", UntilGone = "";

        /// <summary>How it comes in when it was not there before.</summary>
        public Entrance Enters;

        /// <summary>How long it waits before it comes in, and how long that takes, in milliseconds. 0 for what is usual.</summary>
        public int After, Lasts;

        // ---- Text ----
        public string Words = "";
        public float Size;

        /// <summary>400, 500 or 600.</summary>
        public int Weight = 400;
        public Ink Ink = Ink.Text;
        public Place Align;
        public bool OneLine;

        /// <summary>For text that is an amount: when it changes, the text runs through the amounts in between.</summary>
        public long? Amount;

        /// <summary>What it runs from when it comes in, or null to be there at once.</summary>
        public long? AmountFrom;

        /// <summary>How long it runs, in milliseconds, or 0 for what is usual.</summary>
        public int AmountTakes;

        /// <summary>The text for an amount. It gives <see cref="Words"/> for <see cref="Amount"/>.</summary>
        public Func<long, string>? Reads;

        // ---- Special kinds ----
        public Func<float, float, Drawing>? Draw;

        /// <summary>For a chart: how far a finger has slid it to a side, which the drawer changes. Null if it stays put.</summary>
        public ChartSlide? Slide;

        /// <summary>For a chart: true if touches fall through it, so that a tap anywhere on it reaches what it lies on.</summary>
        public bool IsStill;

        /// <summary>For a chart: true while it is drawn anew for every frame, and what a touch does then.</summary>
        public bool Lives;
        public PageButton? Skips;

        /// <summary>For a chart whose size its surroundings decide: about how large that is, for a drawer that cannot measure. Below zero for a whole page.</summary>
        public float LikelyWidth = -1, LikelyHeight = -1;

        /// <summary>True to hide whatever reaches over its edges.</summary>
        public bool Clips;
        public string Name = "";

        /// <summary>For a picture: true to fill its place and lose what does not fit, false to show all of it.</summary>
        public bool Crops;

        /// <summary>For an icon: true to fill its shape too.</summary>
        public bool Solid;
        public FieldItem? Field;
        public MapScene? Map;
        public WalkScene? Walk;

        /// <summary>For a map that stands still: points on the screen for one of the scene, or 0 to show all of it.</summary>
        public float Zoom;

        /// <summary>True for a map that moves and zooms under the fingers. Another one is shown whole.</summary>
        public bool Moves;

        // ---- Use ----
        public PageButton? Tap;

        /// <summary>For something that scrolls: what pulling it down past its top does, or null.</summary>
        public PageButton? Pulled;

        /// <summary>What flicking it up or to a side does, or null if it stays put. It follows the finger until then.</summary>
        public PageButton? Swiped;

        /// <summary>True if dragging it up or down is the same as a tap.</summary>
        public bool Drags;

        /// <summary>True if the tap repeats while a finger stays on it.</summary>
        public bool Repeats;

        /// <summary>One sentence for VoiceOver, or empty if a parent or child already says it.</summary>
        public string Spoken = "";
        public Role Role;
        public bool Selected;

        public View Add(params View?[] children)
        {
            foreach (View? child in children)
            {
                if (child != null) Children.Add(child);
            }
            return this;
        }

        /// <summary>This view and everything in it.</summary>
        public IEnumerable<View> All()
        {
            yield return this;
            foreach (View child in Children)
            {
                foreach (View inner in child.All()) yield return inner;
            }
        }
    }
}
