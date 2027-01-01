using System;
using System.Collections.Generic;
using System.Text;
using Tycoon.Charts;
using Tycoon.Service;

namespace Tycoon.Screens
{
    /// <summary>Draws the country with its states, and one state with its cities.</summary>
    internal static class CountryMap
    {
        private const float Wide = 390, Side = 6, Scale = (Wide - 2 * Side) / 10_200;

        /// <summary>States smaller than this are hard to hit with a finger, so the point of their city counts too.</summary>
        private const float Small = 380, Finger = 10;

        public static MapScene Country(CountryView country, Func<StateView, PageButton> tap)
        {
            var scene = new MapScene { Width = Wide, Height = 6_080 * Scale + Side, Area = "country", Words = "Map of the United States. The list of all states shows each of them." };
            int home = country.Cities[country.Home].State;
            var key = new StringBuilder(scene.Area);
            var small = new List<MapSpot>();
            foreach (StateView state in country.AtHome)
            {
                PageButton button = tap(state);
                Ink ink = state.Index == home ? Ink.EdgeMiddle : state.Mine > 0 || state.HasOffice ? Ink.EdgeLow : Ink.Land;
                float area = Add(scene, state, ink, Scale, Side, Side, button);
                if (area < Small)
                {
                    foreach (int index in state.Cities)
                    {
                        float x = Side + country.Cities[index].X * Scale, y = Side + country.Cities[index].Y * Scale;
                        small.Add(new MapSpot(new[] { x - Finger, y, x, y - Finger, x + Finger, y, x, y + Finger }, button));
                    }
                }
                else scene.Pins.Add(Label(country, state));
                key.Append((int)ink).Append(' ');
            }
            scene.Spots.AddRange(small);
            foreach (CityQuote city in country.Cities)
            {
                if (city.IsAbroad) continue;
                bool isHome = city.Index == country.Home, isNow = city.Index == country.Now;
                float x = Side + city.X * Scale, y = Side + city.Y * Scale;
                scene.Pins.Add(new MapPin("", x, y, PinStyle.Dot, city.Mine > 0 || isHome || isNow ? Ink.Gold : Ink.Accent, isHome || isNow ? 7 : 4));
                key.Append(city.Mine > 0 ? '1' : '0');
            }
            void Plate(int city, string text) => scene.Pins.Add(new MapPin(text, Side + country.Cities[city].X * Scale, Side + country.Cities[city].Y * Scale - 3, PinStyle.Light));
            Plate(country.Home, "Home");
            if (country.Now >= 0 && country.Now != country.Home && !country.Cities[country.Now].IsAbroad) Plate(country.Now, "You");
            scene.Key = key.Append(country.Home).Append(':').Append(country.Now).ToString();
            return scene;
        }

        /// <summary>Where the two letters of a state can go: its middle, or next to that if a city's dot is in the way.</summary>
        private static readonly (float X, float Y)[] Places = { (0, 0), (0, -9), (0, 9), (-13, 0), (13, 0), (0, -14), (0, 14), (-13, -8), (13, -8), (-13, 8), (13, 8), (-20, 0), (20, 0) };

        private static MapPin Label(CountryView country, StateView state)
        {
            List<int> land = state.Land[0];
            foreach (List<int> piece in state.Land)
            {
                if (Math.Abs(Size(Corners(piece, Scale, Side, Side))) > Math.Abs(Size(Corners(land, Scale, Side, Side)))) land = piece;
            }
            float x = Side + Middle(land, 0) * Scale, y = Side + Middle(land, 1) * Scale;
            var inside = new MapSpot(Corners(land, Scale, Side, Side), null!);
            foreach ((float right, float down) in Places)
            {
                bool free = inside.Holds(x + right - 7, y + down) && inside.Holds(x + right + 7, y + down);
                foreach (int index in state.Cities)
                {
                    float far = Side + country.Cities[index].X * Scale - x - right, below = Side + country.Cities[index].Y * Scale - y - down;
                    if (Math.Abs(far) < 12 && Math.Abs(below) < 8) free = false;
                }
                if (free) return new MapPin(state.Id, x + right, y + down, PinStyle.Label);
            }
            return new MapPin(state.Id, x, y, PinStyle.Label);
        }

        private static float[] Corners(List<int> land, float scale, float left, float top)
        {
            var corners = new float[land.Count];
            for (int i = 0; i < land.Count; i += 2)
            {
                corners[i] = left + land[i] * scale;
                corners[i + 1] = top + land[i + 1] * scale;
            }
            return corners;
        }

        public static MapScene State(CountryView country, StateView state, Func<CityQuote, PageButton> tap)
        {
            const float tallest = 270, room = 26;
            float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
            foreach (List<int> land in state.Land)
            {
                for (int i = 0; i < land.Count; i += 2)
                {
                    left = Math.Min(left, land[i]);
                    right = Math.Max(right, land[i]);
                    top = Math.Min(top, land[i + 1]);
                    bottom = Math.Max(bottom, land[i + 1]);
                }
            }
            float scale = Math.Min((Wide - 2 * room) / (right - left), (tallest - 2 * room) / (bottom - top)), high = (bottom - top) * scale + 2 * room;
            float x0 = (Wide - (right - left) * scale) / 2 - left * scale, y0 = room - top * scale;
            var scene = new MapScene { Width = Wide, Height = high, Area = "state:" + state.Index, Words = "Map of " + state.Name + " with its cities. The list below shows each of them." };
            Add(scene, state, Ink.EdgeLow, scale, x0, y0, null);
            var key = new StringBuilder(scene.Area);
            foreach (int index in state.Cities)
            {
                CityQuote city = country.Cities[index];
                float x = x0 + city.X * scale, y = y0 + city.Y * scale;
                bool here = index == country.Home || index == country.Now;
                float dot = 10 + (float)Math.Sqrt((double)city.Size.ToDecimal()) * 24;

                // Of two cities side by side the northern one has its name above it.
                bool isAbove = false;
                foreach (int other in state.Cities)
                {
                    CityQuote next = country.Cities[other];
                    if (other != index && Math.Abs(next.X - city.X) * scale < 60 && Math.Abs(next.Y - city.Y) * scale < 24 && (next.Y > city.Y || next.Y == city.Y && other > index)) isAbove = true;
                }
                scene.Pins.Add(new MapPin(isAbove ? "" : city.Name, x, y, PinStyle.Dot, here || city.Mine > 0 ? Ink.Gold : Ink.Accent, dot));
                if (isAbove) scene.Pins.Add(new MapPin(city.Name, x, y - dot / 2 - 8, PinStyle.Label));
                scene.Spots.Add(new MapSpot(new[] { x - 40, y - 18, x + 40, y - 18, x + 40, y + 26, x - 40, y + 26 }, tap(city)));
                key.Append(here ? 'h' : city.Mine > 0 ? '1' : '0');
            }
            scene.Key = key.ToString();
            return scene;
        }

        /// <summary>Adds every piece of a state. Returns its size in square points.</summary>
        private static float Add(MapScene scene, StateView state, Ink ink, float scale, float left, float top, PageButton? tap)
        {
            float all = 0;
            foreach (List<int> land in state.Land)
            {
                float[] corners = Corners(land, scale, left, top);
                scene.Shapes.Add(new MapShape(corners, ink));
                if (tap != null) scene.Spots.Add(new MapSpot(corners, tap));
                all += Math.Abs(Size(corners));
            }
            return all;
        }

        internal static float Size(float[] corners)
        {
            float twice = 0;
            for (int i = 0; i < corners.Length; i += 2)
            {
                int next = (i + 2) % corners.Length;
                twice += corners[i] * corners[next + 1] - corners[next] * corners[i + 1];
            }
            return twice / 2;
        }

        internal static float Middle(float[] corners, int axis)
        {
            double sum = 0, area = 0;
            for (int i = 0; i < corners.Length; i += 2)
            {
                int next = (i + 2) % corners.Length;
                double cross = (double)corners[i] * corners[next + 1] - (double)corners[next] * corners[i + 1];
                area += cross;
                sum += (corners[i + axis] + corners[next + axis]) * cross;
            }
            return (float)(sum / (3 * area));
        }

        /// <summary>The balance point of a piece of land, across or down.</summary>
        private static float Middle(List<int> land, int axis)
        {
            double sum = 0, area = 0;
            for (int i = 0; i < land.Count; i += 2)
            {
                int next = (i + 2) % land.Count;
                double cross = (double)land[i] * land[next + 1] - (double)land[next] * land[i + 1];
                area += cross;
                sum += (land[i + axis] + land[next + axis]) * cross;
            }
            return (float)(sum / (3 * area));
        }
    }
}
