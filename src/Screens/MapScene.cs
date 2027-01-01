using System;
using System.Collections.Generic;
using Tycoon.Charts;

namespace Tycoon.Screens
{
    /// <summary>A picture at a place on a map. All places and sizes are in points at zoom 1, from the top left.</summary>
    public readonly struct MapSprite
    {
        public readonly string Name;
        public readonly float X, Y, Width, Height;

        /// <summary>For a white picture: the color to give it.</summary>
        public readonly Ink? Tint;

        /// <summary>What the light of the hour does to it, and for leaves which of the autumn colors they get.</summary>
        public readonly Coat Coat;
        public readonly int Hue;

        /// <summary>For a map that turns: what it is, and where on the ground its nearest left corner stands.</summary>
        internal readonly SpritePlace Place;

        public MapSprite(string name, float x, float y, float width, float height, Ink? tint = null) : this(name, x, y, width, height, tint, default)
        {
        }

        internal MapSprite(string name, float x, float y, float width, float height, Ink? tint, SpritePlace place, Coat coat = Coat.None, int hue = 0)
        {
            Coat = tint == null ? coat : Coat.Bright;
            Hue = hue;
            Place = place;
            Name = name;
            X = x;
            Y = y;
            Width = width;
            Height = height;
            Tint = tint;
        }
    }

    internal enum SpriteKind
    {
        /// <summary>The roads and the sidewalk of a block.</summary>
        Street = 0,

        /// <summary>A building or a park.</summary>
        Lot = 1,

        /// <summary>The strip along the front of a lot.</summary>
        Edge = 2,

        /// <summary>The trees and lamps along the sidewalk.</summary>
        Front = 3,

        /// <summary>A letter on a roof. It stands upright along the front edge, so its width or its depth is 1 and the other one 0.</summary>
        Sign = 4,
    }

    /// <summary>What a picture of a neighborhood shows, and where it stands. Meters, as the ground lies from the side of its scene.</summary>
    internal readonly struct SpritePlace
    {
        public readonly SpriteKind Kind;

        /// <summary>The block, and the lot in it or 0. The same from every side.</summary>
        public readonly int Block, Lot;
        public readonly float X, Y, Wide, Deep, Up;

        public SpritePlace(SpriteKind kind, int block, int lot, float x, float y, float wide, float deep, float up = 0)
        {
            Up = up;
            Kind = kind;
            Block = block;
            Lot = lot;
            X = x;
            Y = y;
            Wide = wide;
            Deep = deep;
        }
    }

    public enum PinStyle
    {
        /// <summary>White on a dark plate above a point.</summary>
        Dark = 0,

        /// <summary>Dark on a gold plate, for what is picked.</summary>
        Light = 1,

        /// <summary>A dot with its name under it.</summary>
        Dot = 2,

        /// <summary>Quiet letters around a point.</summary>
        Label = 3,
    }

    /// <summary>A few words that keep their size when the map is zoomed.</summary>
    public readonly struct MapPin
    {
        public readonly string Text;
        public readonly float X, Y;
        public readonly PinStyle Style;

        /// <summary>For a dot: its color and how wide it is.</summary>
        public readonly Ink Ink;
        public readonly float Dot;

        /// <summary>The lot it stands on, to find it on the same map from another side. -1 for none.</summary>
        public readonly int Lot;

        public MapPin(string text, float x, float y, PinStyle style, Ink ink = Ink.Text, float dot = 0, int lot = -1)
        {
            Lot = lot;
            Text = text;
            X = x;
            Y = y;
            Style = style;
            Ink = ink;
            Dot = dot;
        }
    }

    /// <summary>A piece of land, as x, y, x, y and so on.</summary>
    public readonly struct MapShape
    {
        public readonly float[] Corners;
        public readonly Ink Fill;

        public MapShape(float[] corners, Ink fill)
        {
            Corners = corners;
            Fill = fill;
        }
    }

    /// <summary>An area that can be tapped, as x, y, x, y and so on.</summary>
    public sealed class MapSpot
    {
        public readonly float[] Corners;
        public readonly PageButton Tap;

        public MapSpot(float[] corners, PageButton tap)
        {
            Corners = corners;
            Tap = tap;
        }

        /// <summary>A line from the point to the right crosses the edge of an area around it an odd number of times.</summary>
        public bool Holds(float x, float y)
        {
            bool inside = false;
            for (int i = 0; i < Corners.Length; i += 2)
            {
                int next = (i + 2) % Corners.Length;
                float fromY = Corners[i + 1], toY = Corners[next + 1];
                if (fromY > y != toY > y && x < (Corners[next] - Corners[i]) * (y - fromY) / (toY - fromY) + Corners[i]) inside = !inside;
            }
            return inside;
        }
    }

    /// <summary>One thing that moves, at one moment: a part of a sheet of pictures, and where it is drawn.</summary>
    public readonly struct MapMover
    {
        /// <summary>The sheet, and which of its pictures, counted from the top left.</summary>
        public readonly string Sheet;
        public readonly int Column, Row;
        public readonly float X, Y, Width, Height;

        public MapMover(string sheet, int column, int row, float x, float y, float width, float height)
        {
            Sheet = sheet;
            Column = column;
            Row = row;
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }
    }

    /// <summary>Things that move over a map by themselves. Where they are depends only on the time, so nothing has to be kept.</summary>
    public abstract class MapMovers
    {
        /// <summary>How many pictures a sheet has side by side and below each other.</summary>
        public abstract int Columns { get; }
        public abstract int Rows { get; }

        /// <summary>Fills in everything that moves, back to front. Always the same number of things.</summary>
        /// <param name="seconds">Any time. Without movement it is always 0.</param>
        public abstract void At(double seconds, List<MapMover> into);
    }

    /// <summary>Everything on a map, back to front. The phone and the picture maker draw the same scene.</summary>
    public sealed class MapScene
    {
        /// <summary>Two scenes with the same key look the same, so nothing has to be drawn again.</summary>
        public string Key = "";
        public float Width, Height;

        /// <summary>The height of the middle of the land, which can be below the middle of the drawing.</summary>
        public float MiddleY;

        /// <summary>What the map is of. Another area starts afresh.</summary>
        public string Area = "";

        /// <summary>What to show in the middle at first. A new place in the same area moves the map there, an empty one leaves it where it is.</summary>
        public string Place = "";
        public float LookX, LookY;

        /// <summary>From which side the ground is seen, 0 to 3. One more turns it a quarter to the left.</summary>
        public int Turn { get; private set; }

        /// <summary>Buttons that turn the map a quarter, or none.</summary>
        public PageButton? TurnLeft, TurnRight;

        /// <summary>The same map from another side, 0 to 3, for the way there. None if it does not turn.</summary>
        public Func<int, MapScene>? Side;

        /// <summary>Tells the page that the map was turned to a side, 0 to 3, by hand.</summary>
        public Func<int, PageButton>? TurnedTo;

        // How the ground lies on the drawing: its size in meters, where its nearest left corner is, and points for each meter.
        private float _wide, _deep, _left, _top, _across, _down;
        internal float Wide => _wide;
        internal float Deep => _deep;
        internal float Across => _across;
        internal float Down => _down;

        internal void LieDown(int turn, float wide, float deep, float left, float top, float across, float down)
        {
            (Turn, _wide, _deep, _left, _top, _across, _down) = (turn, wide, deep, left, top, across, down);
        }

        /// <summary>The place on the ground, as it lies when nothing is turned, under a point of the drawing.</summary>
        public (float X, float Y) Ground(float pointX, float pointY)
        {
            if (_across <= 0) return (pointX, pointY);
            float sum = (pointX - _left) / _across, off = (pointY - _top) / _down, x = (sum + off) / 2, y = (sum - off) / 2, wide = _wide, deep = _deep;
            for (int i = 0; i < Turn; i++)
            {
                (x, y) = (y, wide - x);
                (wide, deep) = (deep, wide);
            }
            return (x, y);
        }

        /// <summary>The point of the drawing that shows a place on the ground.</summary>
        public (float X, float Y) Point(float groundX, float groundY)
        {
            if (_across <= 0) return (groundX, groundY);
            (float x, float y) = Lie(groundX, groundY);
            return OnMap(x, y);
        }

        /// <summary>How far apart two places on the ground are, as it lies when nothing is turned, that are this far apart on the drawing while it is on its way.</summary>
        /// <param name="quarters">How far it is turned to the left from side 0, with parts of a quarter.</param>
        public (float X, float Y) Apart(float quarters, float pointsX, float pointsY)
        {
            if (_across <= 0) return (pointsX, pointsY);
            double angle = quarters * Math.PI / 2;
            float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle), across = pointsX / _across, down = pointsY / _down, sum = across * cos - down * sin, off = across * sin + down * cos;
            return ((sum + off) / 2, (sum - off) / 2);
        }

        /// <summary>Where a place on the ground lies from this side, in meters.</summary>
        internal (float X, float Y) Lie(float groundX, float groundY)
        {
            float x = groundX, y = groundY, wide = Turn % 2 == 0 ? _wide : _deep, deep = Turn % 2 == 0 ? _deep : _wide;
            for (int i = 0; i < Turn; i++)
            {
                (x, y) = (deep - y, x);
                (wide, deep) = (deep, wide);
            }
            return (x, y);
        }

        /// <summary>The point of the drawing for a place as it lies from this side.</summary>
        internal (float X, float Y) OnMap(float x, float y) => (_left + (x + y) * _across, _top + (x - y) * _down);

        /// <summary>The light and the weather over it. Only the colors follow it, so it is not a part of the key.</summary>
        public Sky Sky = Sky.Plain;

        /// <summary>What it shows, for VoiceOver. Lists beside the map hold the details.</summary>
        public string Words = "";

        /// <summary>Land behind everything else, or none.</summary>
        public List<MapShape> Shapes { get; } = new List<MapShape>();
        public List<MapSprite> Sprites { get; } = new List<MapSprite>();

        /// <summary>What moves over the pictures, or null.</summary>
        public MapMovers? Movers;
        public List<MapPin> Pins { get; } = new List<MapPin>();
        public List<MapSpot> Spots { get; } = new List<MapSpot>();

        /// <summary>What is nearest to the viewer at a point, or null.</summary>
        public PageButton? At(float x, float y)
        {
            for (int i = Spots.Count - 1; i >= 0; i--)
            {
                if (Spots[i].Holds(x, y)) return Spots[i].Tap;
            }
            return null;
        }
    }

    /// <summary>A map on a page.</summary>
    public sealed class MapItem : PageItem
    {
        public MapScene Scene = null!;

        /// <summary>True to take everything the page has left, and move and zoom under the fingers. Otherwise all of it is shown at once.</summary>
        public bool Fills;

        /// <summary>For a map that fills the page: goes down to the street, or null.</summary>
        public PageButton? Walk;

        /// <summary>Above zero for a strip this high that shows a part of the map and stays still.</summary>
        public float Height;

        public override IEnumerable<PageButton> Buttons
        {
            get
            {
                PageButton? last = null;
                foreach (MapSpot spot in Scene.Spots)
                {
                    if (spot.Tap != last) yield return spot.Tap; // A state can have several islands.
                    last = spot.Tap;
                }
                if (Scene.TurnLeft != null) yield return Scene.TurnLeft;
                if (Scene.TurnRight != null) yield return Scene.TurnRight;
                if (Walk != null) yield return Walk;
            }
        }

        public override string Words
        {
            get
            {
                var words = new List<string>();
                foreach (MapPin pin in Scene.Pins) if (pin.Text.Length > 0) words.Add(pin.Text);
                return string.Join("\n", words);
            }
        }
    }

    /// <summary>What the colors on a map mean, from low to high.</summary>
    public sealed class LegendItem : PageItem
    {
        public string Low = "";
        public string High = "";
        public List<Ink> Inks = new List<Ink>();
        public override string Words => Join(Low, High);
    }

    /// <summary>Blocks under a map that stay in view, about what is picked on it.</summary>
    public sealed class PanelItem : PageItem
    {
        public Page About { get; } = new Page();
        public List<PageButton> Actions { get; } = new List<PageButton>();

        public override IEnumerable<PageButton> Buttons
        {
            get
            {
                foreach (PageButton button in About.AllButtons()) yield return button;
                foreach (PageButton button in Actions) yield return button;
            }
        }

        public override string Words => string.Join("\n", About.Items.ConvertAll(item => item.Words));
    }
}
