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

        public MapSprite(string name, float x, float y, float width, float height, Ink? tint = null)
        {
            Name = name;
            X = x;
            Y = y;
            Width = width;
            Height = height;
            Tint = tint;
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

        public MapPin(string text, float x, float y, PinStyle style, Ink ink = Ink.Text, float dot = 0)
        {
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

        /// <summary>What it shows, for VoiceOver. Lists beside the map hold the details.</summary>
        public string Words = "";

        /// <summary>Land behind everything else, or none.</summary>
        public List<MapShape> Shapes { get; } = new List<MapShape>();
        public List<MapSprite> Sprites { get; } = new List<MapSprite>();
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
