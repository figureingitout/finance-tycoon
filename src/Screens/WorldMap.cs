using System;
using System.Collections.Generic;
using System.Text;
using Tycoon.Charts;
using Tycoon.Service;

namespace Tycoon.Screens
{
    /// <summary>Draws the world, or the part of it where many small countries lie close together.</summary>
    internal static class WorldMap
    {
        public const string World = "world", Europe = "europe", Asia = "asia", Americas = "americas";
        public static readonly (string Id, string Name)[] Views = { (World, "World"), (Europe, "Europe"), (Asia, "Asia and Australia"), (Americas, "The Americas") };

        private const float Wide = 390, Side = 6;

        /// <summary>A country smaller than this is hard to hit with a finger, so the dots of its cities count too.</summary>
        private const float Small = 420, Finger = 11;

        /// <summary>What a view shows, in the units of the map of the world: left, top, right, bottom.</summary>
        private static (float Left, float Top, float Right, float Bottom) BoxOf(string view) =>
            view == Europe ? (5_330, 860, 7_010, 2_080) : view == Asia ? (6_650, 1_000, 10_750, 5_020) : view == Americas ? (1_250, 640, 4_900, 5_250) : (300, 330, 11_700, 5_350);

        /// <param name="open">What a touch on a country does. The map of the whole world shows a part larger instead where countries are small.</param>
        /// <param name="zoom">Shows a part larger.</param>
        public static MapScene Draw(CountryView country, string view, Func<StateView, PageButton> open, Func<string, PageButton> zoom, PageButton home, IReadOnlyList<LoadView>? loads = null)
        {
            (float left, float top, float right, float bottom) = BoxOf(view);
            float scale = (Wide - 2 * Side) / (right - left);
            float X(float x) => Side + (x - left) * scale;
            float Y(float y) => Side + (y - top) * scale;
            var scene = new MapScene { Width = Wide, Height = (bottom - top) * scale + 2 * Side, Area = "world:" + view, Words = "Map of " + (view == World ? "the world" : view == Europe ? "Europe" : view == Asia ? "Asia and Australia" : "the Americas") + ". The list of all countries shows each of them." };
            var key = new StringBuilder(scene.Area);
            var small = new List<MapSpot>();

            // The land of each country, so that no name ends up on a neighbor.
            var shapes = new List<List<MapSpot>>();

            float Add(IReadOnlyList<List<int>> pieces, Ink ink, PageButton? tap, out float[]? largest)
            {
                float all = 0, most = 0;
                largest = null;
                var mine = new List<MapSpot>();
                shapes.Add(mine);
                foreach (List<int> piece in pieces)
                {
                    float[] corners = Clip(piece, left, top, right, bottom);
                    if (corners.Length < 6) continue;
                    for (int i = 0; i < corners.Length; i += 2) (corners[i], corners[i + 1]) = (X(corners[i]), Y(corners[i + 1]));
                    float size = Math.Abs(CountryMap.Size(corners));
                    if (size < 0.05f) continue;
                    scene.Shapes.Add(new MapShape(corners, ink));
                    mine.Add(new MapSpot(corners, null!));
                    if (tap != null) scene.Spots.Add(new MapSpot(corners, tap));
                    all += size;
                    if (size <= most) continue;
                    most = size;
                    largest = corners;
                }
                return all;
            }

            Add(country.PlainLand, Ink.Land, null, out _);
            Add(country.HomeLand, Ink.EdgeMiddle, home, out float[]? own);
            var names = new List<(string Text, float X, float Y, int Own)>();
            if (own != null && view == Americas) names.Add(("United States", CountryMap.Middle(own, 0), CountryMap.Middle(own, 1), shapes.Count - 1));
            foreach (StateView state in country.Abroad)
            {
                NationView nation = state.Abroad!;
                Ink ink = state.Mine > 0 || state.Firms > 0 || state.HasOffice ? Ink.EdgeLow : Ink.Track;
                float size = Size(nation.WorldLand, scale);
                PageButton tap = view == World && size < Small ? zoom(nation.Part) : open(state);
                Add(nation.WorldLand, ink, tap, out float[]? land);
                key.Append((int)ink).Append(' ');
                foreach (int index in state.Cities)
                {
                    CityQuote city = country.Cities[index];
                    if (city.WorldX < left || city.WorldX > right || city.WorldY < top || city.WorldY > bottom) continue;
                    float x = X(city.WorldX), y = Y(city.WorldY);
                    bool isNow = index == country.Now;
                    scene.Pins.Add(new MapPin("", x, y, PinStyle.Dot, city.Mine > 0 || isNow ? Ink.Gold : Ink.Accent, isNow ? 7 : view == World ? 3 : 5));
                    if (isNow) scene.Pins.Add(new MapPin("You", x, y - 3, PinStyle.Light));
                    if (size < Small) small.Add(new MapSpot(new[] { x - Finger, y, x, y - Finger, x + Finger, y, x, y + Finger }, tap));
                    key.Append(isNow ? 'n' : city.Mine > 0 ? '1' : '0');
                }
                if (land != null && nation.Part == view) names.Add((nation.Name, CountryMap.Middle(land, 0), CountryMap.Middle(land, 1), shapes.Count - 1));
            }
            if (loads != null) AddLoads(scene, loads, key, left, right, X, Y);
            scene.Spots.AddRange(small);
            if (view != World) AddNames(scene, names, shapes);
            scene.Key = key.Append(country.Now).ToString();
            return scene;
        }

        /// <summary>The way of each load as a line, brighter where it has been, and the load where it is today.</summary>
        private static void AddLoads(MapScene scene, IReadOnlyList<LoadView> loads, StringBuilder key, float left, float right, Func<float, float> across, Func<float, float> down)
        {
            const float around = Sim.Property.WorldMap.Wide, thin = 0.7f;
            foreach (LoadView load in loads)
            {
                IReadOnlyList<int> lane = load.Lane;
                float all = 0;
                for (int i = 2; i < lane.Count; i += 2) all += Long(lane, i);
                float gone = (float)load.Progress.ToDecimal() * all;
                for (int i = 2; i < lane.Count; i += 2)
                {
                    float fromX = lane[i - 2], fromY = lane[i - 1], stepX = Step(lane, i), stepY = lane[i + 1] - fromY, size = Long(lane, i);

                    // A ship that leaves the map on one side comes back on the other, so such a piece is drawn twice.
                    float share = size <= 0 ? 1 : Math.Max(0, Math.Min(1, gone / size));
                    foreach (float turn in fromX + stepX < 0 ? new[] { 0, around } : fromX + stepX > around ? new[] { 0, -around } : new[] { 0f })
                    {
                        Line(fromX + turn, fromY, fromX + turn + stepX * share, fromY + stepY * share, Ink.Gold);
                        Line(fromX + turn + stepX * share, fromY + stepY * share, fromX + turn + stepX, fromY + stepY, Ink.QuietText);
                    }
                    if (gone >= 0 && gone <= size)
                    {
                        float x = (fromX + stepX * share + around) % around, y = fromY + stepY * share;
                        if (x >= left && x <= right && down(y) >= 4 && down(y) <= scene.Height - 4) scene.Pins.Add(new MapPin("", across(x), down(y), PinStyle.Dot, load.Late > 0 ? Ink.Warning : Ink.Gold, 8));
                        gone = -1;
                    }
                    else if (gone >= 0) gone -= size;
                }
                key.Append('|').Append(load.State).Append(load.IsExport ? 'x' : 'i').Append(load.Number).Append(' ').Append(load.Progress.Raw);
            }

            float Step(IReadOnlyList<int> lane, int i)
            {
                float step = lane[i] - lane[i - 2];
                return step > around / 2 ? step - around : step < -around / 2 ? step + around : step;
            }

            float Long(IReadOnlyList<int> lane, int i) => (float)Math.Sqrt(Step(lane, i) * Step(lane, i) + (float)(lane[i + 1] - lane[i - 1]) * (lane[i + 1] - lane[i - 1]));

            void Line(float ax, float ay, float bx, float by, Ink ink)
            {
                (ax, ay, bx, by) = (across(ax), down(ay), across(bx), down(by));
                float dx = bx - ax, dy = by - ay, size = (float)Math.Sqrt(dx * dx + dy * dy);
                if (size < 0.2f) return;
                (dx, dy) = (dx / size * thin, dy / size * thin);
                float[] corners = Clip(new List<(float X, float Y)> { (ax - dy, ay + dx), (bx - dy, by + dx), (bx + dy, by - dx), (ax + dy, ay - dx) }, 0, 0, Wide, scene.Height);
                if (corners.Length >= 6) scene.Shapes.Add(new MapShape(corners, ink));
            }
        }

        private static float Size(IReadOnlyList<List<int>> pieces, float scale)
        {
            float all = 0;
            foreach (List<int> piece in pieces) all += Math.Abs(CountryMap.Size(piece.ConvertAll(at => at * scale).ToArray()));
            return all;
        }

        private static readonly (float X, float Y)[] Places = { (0, 0), (0, -9), (0, 9), (0, -15), (0, 15), (-14, -9), (14, -9), (-14, 9), (14, 9), (-30, 0), (30, 0), (-30, -12), (30, -12), (-30, 12), (30, 12), (0, 22), (0, -22), (44, 4), (-44, 4), (0, 32), (0, -32), (-45, -20), (45, -20), (-45, 20), (45, 20), (-55, 0), (55, 0), (-30, 30), (30, 30) };

        /// <summary>Every name goes where it hides no other name and no city, on its own land or on the sea. One that finds no room is left out.</summary>
        private static void AddNames(MapScene scene, List<(string Text, float X, float Y, int Own)> names, List<List<MapSpot>> shapes)
        {
            const float letter = 5.4f, high = 11;
            var taken = new List<(float Left, float Top, float Right, float Bottom)>();
            foreach (MapPin pin in scene.Pins) taken.Add((pin.X - 3, pin.Y - 3, pin.X + 3, pin.Y + 3));
            foreach ((string text, float x, float y, int own) in names)
            {
                float half = text.Length * letter / 2;
                foreach ((float right, float down) in Places)
                {
                    (float Left, float Top, float Right, float Bottom) box = (x + right - half, y + down - high / 2, x + right + half, y + down + high / 2);
                    if (box.Left < 2 || box.Right > Wide - 2 || box.Top < 2 || box.Bottom > scene.Height - 2) continue;
                    if (taken.Exists(other => box.Left < other.Right && other.Left < box.Right && box.Top < other.Bottom && other.Top < box.Bottom)) continue;
                    bool foreign = false;
                    for (int i = 0; i < shapes.Count && !foreign; i++)
                    {
                        if (i == own) continue;
                        foreach (float part in new[] { -0.7f, 0, 0.7f }) foreign |= shapes[i].Exists(shape => shape.Holds(x + right + part * half, y + down));
                    }
                    if (foreign) continue;
                    taken.Add(box);
                    scene.Pins.Add(new MapPin(text, x + right, y + down, PinStyle.Label));
                    break;
                }
            }
        }

        /// <summary>The part of a piece of land inside a box, cut off along one side after the other.</summary>
        private static float[] Clip(List<int> piece, float left, float top, float right, float bottom)
        {
            var now = new List<(float X, float Y)>();
            for (int i = 0; i < piece.Count; i += 2) now.Add((piece[i], piece[i + 1]));
            return Clip(now, left, top, right, bottom);
        }

        private static float[] Clip(List<(float X, float Y)> now, float left, float top, float right, float bottom)
        {
            for (int side = 0; side < 4 && now.Count > 0; side++)
            {
                // How far a point lies inside the side.
                float In((float X, float Y) at) => side == 0 ? at.X - left : side == 1 ? right - at.X : side == 2 ? at.Y - top : bottom - at.Y;
                var next = new List<(float X, float Y)>();
                for (int i = 0; i < now.Count; i++)
                {
                    (float X, float Y) a = now[i], b = now[(i + 1) % now.Count];
                    float from = In(a), to = In(b);
                    if (from >= 0) next.Add(a);
                    if (from >= 0 != to >= 0) next.Add((a.X + (b.X - a.X) * from / (from - to), a.Y + (b.Y - a.Y) * from / (from - to)));
                }
                now = next;
            }
            var corners = new float[now.Count * 2];
            for (int i = 0; i < now.Count; i++) (corners[i * 2], corners[i * 2 + 1]) = now[i];
            return corners;
        }
    }
}
