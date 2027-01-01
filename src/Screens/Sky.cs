using System;
using System.Collections.Generic;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    public enum Weather
    {
        Clear = 0,
        Clouds = 1,
        Rain = 2,
        Snow = 3,
    }

    /// <summary>
    /// How light it is over a city, what falls from the sky, and how the trees look. It follows the date, the hour and where the city lies.
    /// This is only for the eyes: nothing in the game asks for it, so it may be rough. The same moment in the same run always looks the same.
    /// </summary>
    public sealed class Sky
    {
        /// <summary>A bright day in summer.</summary>
        public static readonly Sky Plain = new Sky();

        /// <summary>0 by day, 1 when it is dark.</summary>
        public float Night;

        /// <summary>1 when the sun has just come up or is about to go down.</summary>
        public float Glow;
        public Weather Weather;

        /// <summary>How hard it rains or snows, and how thick the clouds are, 0 to 1.</summary>
        public float Strength, Clouds;

        /// <summary>How much of the ground and the roofs is white.</summary>
        public float Snow;

        /// <summary>How many leaves have turned in autumn, how many are gone in winter.</summary>
        public float Autumn, Winter;

        /// <summary>True while the last lamps go out.</summary>
        private bool _wasDark;

        /// <summary>In degrees Fahrenheit.</summary>
        public int Degrees = 75;

        /// <summary>The climate of a state, or of a city abroad: usual degrees in January and July, on how many of 100 days something falls, and whether that is mostly in winter.</summary>
        private static readonly SortedDictionary<string, (int January, int July, int Wet, bool WetWinter)> Climates = new SortedDictionary<string, (int, int, int, bool)>(StringComparer.Ordinal)
        {
            ["AK"] = (16, 60, 34, false), ["AL"] = (45, 81, 30, false), ["AR"] = (41, 82, 28, false), ["AZ"] = (55, 95, 10, false), ["CA"] = (54, 71, 12, true), ["CO"] = (31, 74, 20, false),
            ["CT"] = (28, 73, 33, false), ["DC"] = (37, 80, 31, false), ["DE"] = (34, 77, 32, false), ["FL"] = (63, 83, 33, false), ["GA"] = (45, 81, 30, false), ["HI"] = (73, 81, 26, false),
            ["IA"] = (22, 75, 31, false), ["ID"] = (31, 75, 24, true), ["IL"] = (26, 75, 33, false), ["IN"] = (28, 75, 34, false), ["KS"] = (31, 79, 24, false), ["KY"] = (34, 78, 34, false),
            ["LA"] = (53, 83, 30, false), ["MA"] = (29, 74, 34, false), ["MD"] = (35, 78, 32, false), ["ME"] = (22, 69, 35, false), ["MI"] = (25, 73, 37, false), ["MN"] = (16, 74, 31, false),
            ["MO"] = (31, 79, 30, false), ["MS"] = (47, 82, 30, false), ["MT"] = (24, 70, 26, false), ["NC"] = (41, 79, 30, false), ["ND"] = (10, 71, 27, false), ["NE"] = (25, 77, 27, false),
            ["NH"] = (22, 70, 35, false), ["NJ"] = (32, 77, 33, false), ["NM"] = (37, 78, 16, false), ["NV"] = (48, 91, 7, false), ["NY"] = (32, 76, 34, false), ["OH"] = (29, 75, 37, false),
            ["OK"] = (38, 82, 23, false), ["OR"] = (41, 70, 34, true), ["PA"] = (32, 77, 34, false), ["RI"] = (30, 74, 34, false), ["SC"] = (47, 82, 29, false), ["SD"] = (19, 74, 26, false),
            ["TN"] = (39, 80, 32, false), ["TX"] = (49, 85, 21, false), ["UT"] = (30, 79, 24, false), ["VA"] = (37, 78, 31, false), ["VT"] = (20, 70, 38, false), ["WA"] = (42, 67, 34, true),
            ["WI"] = (21, 72, 33, false), ["WV"] = (33, 75, 40, false), ["WY"] = (27, 69, 25, false),

            // Cities in other countries.
            ["shanghai"] = (41, 83, 33, false), ["beijing"] = (26, 81, 20, false), ["shenzhen"] = (60, 84, 36, false), ["guangzhou"] = (57, 84, 38, false), ["berlin"] = (33, 67, 32, false),
            ["munich"] = (31, 65, 36, false), ["hamburg"] = (35, 65, 38, false), ["tokyo"] = (42, 79, 30, false), ["osaka"] = (43, 82, 28, false), ["london"] = (42, 66, 32, false),
            ["manchester_uk"] = (40, 61, 40, false), ["edinburgh"] = (39, 59, 36, false), ["mumbai"] = (76, 82, 28, false), ["delhi"] = (57, 88, 16, false), ["bengaluru"] = (70, 75, 25, false),
            ["paris"] = (41, 69, 31, false), ["lyon"] = (38, 73, 29, false), ["nice"] = (48, 76, 17, true), ["milan"] = (37, 77, 23, false), ["rome"] = (46, 78, 20, true),
            ["moscow"] = (20, 67, 37, false), ["saint_petersburg"] = (23, 66, 37, false), ["sao_paulo"] = (74, 62, 36, false), ["rio_de_janeiro"] = (81, 71, 30, false), ["toronto"] = (25, 72, 32, false),
            ["vancouver"] = (39, 65, 42, true), ["montreal"] = (15, 71, 38, false), ["sydney"] = (74, 55, 30, false), ["melbourne"] = (70, 50, 32, false), ["perth"] = (76, 55, 22, false),
            ["mexico_city"] = (57, 64, 30, false), ["monterrey"] = (58, 84, 16, false), ["cancun"] = (75, 83, 26, false), ["madrid"] = (43, 78, 16, true), ["barcelona"] = (49, 76, 18, true),
            ["seoul"] = (28, 77, 28, false), ["busan"] = (38, 75, 25, false), ["istanbul"] = (43, 76, 29, true), ["antalya"] = (50, 84, 18, true), ["jakarta"] = (80, 82, 38, false),
            ["denpasar"] = (82, 79, 30, false), ["amsterdam"] = (39, 64, 37, false), ["rotterdam"] = (39, 65, 37, false), ["riyadh"] = (58, 97, 6, true), ["jeddah"] = (74, 91, 3, true),
            ["zurich"] = (33, 66, 36, false), ["geneva"] = (35, 69, 31, false), ["warsaw"] = (28, 66, 34, false), ["krakow"] = (28, 66, 34, false), ["singapore"] = (80, 82, 46, false),
            ["dubai"] = (67, 97, 5, true), ["abu_dhabi"] = (66, 96, 4, true), ["oslo"] = (24, 64, 32, false), ["bergen"] = (36, 59, 55, true),
        };

        private const float DaysInYear = 365.25f, Freezing = 33;

        /// <summary>Snow of this many inches covers everything.</summary>
        private const float Covered = 3;

        /// <summary>So many days back snow can still lie from.</summary>
        private const int LongestSnow = 60;

        public static Sky Over(SkyPlace place, GameDate date, int hour, int minute)
        {
            (int January, int July, int Wet, bool WetWinter) climate = Climates.TryGetValue(place.State, out var found) ? found : (35, 76, 30, false);
            float time = hour + minute / 60f, north = place.North / 100f, season = DayOfYear(date) + time / 24;
            var sky = new Sky();

            // How high the sun stands. It is highest a little after noon.
            double tilt = -23.44 * Math.PI / 180 * Math.Cos(2 * Math.PI * (season + 10) / DaysInYear), up = north * Math.PI / 180;
            float SunAt(float at) => (float)(Math.Asin(Math.Sin(up) * Math.Sin(tilt) + Math.Cos(up) * Math.Cos(tilt) * Math.Cos((at - 12.7) * Math.PI / 12)) * 180 / Math.PI);
            float height = SunAt(time);
            sky._wasDark = Smooth(-8, 5, SunAt(time - 1.1f)) < 1;
            sky.Night = 1 - Smooth(-8, 5, height);
            sky.Glow = Smooth(-7, 2, height) * (1 - Smooth(5, 17, height));

            Day today = DayAt(place, climate, date.DayNumber, season);
            sky.Degrees = (int)Math.Round(today.Degrees + 8 * Math.Sin((time - 9) * Math.PI / 12));
            Day before = DayAt(place, climate, date.DayNumber - 1, season - 1), next = DayAt(place, climate, date.DayNumber + 1, season + 1);
            sky.Clouds = time < 4 ? Mix(before.Clouds, today.Clouds, 0.5f + 0.5f * Smooth(0, 4, time)) : Mix(today.Clouds, next.Clouds, 0.5f * Smooth(20, 24, time));
            sky.Clouds = Math.Max(sky.Clouds, Math.Max(today.RainClouds(time), Math.Max(before.RainClouds(time + 24), next.RainClouds(time - 24))));
            if (today.Wet)
            {
                float falls = Smooth(today.From, today.From + 0.8f, time) * (1 - Smooth(today.Until - 0.8f, today.Until, time));
                sky.Strength = falls * today.Strength;
                if (sky.Strength > 0.02f) sky.Weather = today.Degrees <= Freezing ? Weather.Snow : Weather.Rain;
            }
            if (sky.Weather == Weather.Clear && sky.Clouds > 0.5f) sky.Weather = Weather.Clouds;

            // The snow of the last weeks, less what melted.
            float inches = 0;
            for (int back = LongestSnow; back >= 0; back--)
            {
                Day day = back == 0 ? today : DayAt(place, climate, date.DayNumber - back, season - back);
                float part = back == 0 ? time / 24 : 1;
                if (day.Wet && day.Degrees <= Freezing) inches += (1.5f + 4 * day.Strength) * (back == 0 ? Smooth(day.From, day.Until, time) : 1);
                inches = Math.Max(0, Math.Min(12, inches) - part * (0.12f + Math.Max(0, day.Degrees + 4 - Freezing) * 0.22f));
            }
            sky.Snow = Math.Min(1, inches / Covered);

            // Leaves turn from the north to the south. Where winters are warm they stay.
            float cold = Math.Max(0, Math.Min(1, (58 - climate.January) / 14f)), turns = 268 + (45 - north) * 2.7f, grows = 78 + (north - 35) * 2.6f;
            float bare = Smooth(turns + 32, turns + 52, season) + (1 - Smooth(grows, grows + 22, season));
            sky.Winter = cold * Math.Min(1, bare);
            sky.Autumn = cold * Smooth(turns, turns + 20, season) * (1 - Smooth(turns + 32, turns + 52, season));
            return sky;
        }

        /// <summary>The weather in a few words, such as "41 degrees, light rain".</summary>
        public string Words => Degrees + "\u00B0F, " + (Weather == Weather.Rain ? Strength < 0.45f ? "light rain" : "rain" : Weather == Weather.Snow ? Strength < 0.45f ? "light snow" : "snow" : Weather == Weather.Clouds ? "cloudy" : Night > 0.5f ? "clear night" : "sunny");

        // ---- Colors ------------------------------------------------------------------------------------------

        /// <summary>The light of the hour: everything that does not shine itself is seen in this color.</summary>
        private (float R, float G, float B) Light
        {
            get
            {
                float gray = 1 - 0.14f * Math.Max(Clouds, Strength), glow = Glow * (1 - 0.7f * Clouds);
                (float r, float g, float b) = (gray, gray * (1 - 0.13f * glow), (gray + 0.03f * (1 - gray)) * (1 - 0.27f * glow));
                return (r * Mix(1, 0.36f, Night), g * Mix(1, 0.42f, Night), b * Mix(1, 0.62f, Night));
            }
        }

        private static readonly (float R, float G, float B)[] AutumnColors = { (1, 0.62f, 0.16f), (0.88f, 0.3f, 0.14f), (1, 0.8f, 0.24f), (0.78f, 0.45f, 0.2f) };
        private static readonly (float R, float G, float B) WinterColor = (0.62f, 0.54f, 0.47f);

        /// <summary>The color and the strength of a picture under this sky. All zero if it cannot be seen.</summary>
        public (float R, float G, float B, float A) Of(Coat coat, int hue)
        {
            (float r, float g, float b) = Light;
            switch (coat)
            {
                case Coat.Bright: return (1, 1, 1, 1);
                case Coat.Lamps: return (1, 1, 1, Seen(Math.Max(Night, 0.5f * Math.Max(Clouds - 0.4f, Strength))));
                case Coat.Snow: return (r * Mix(1, 1.3f, Night), g * Mix(1, 1.45f, Night), b * Mix(1, 1.3f, Night), Seen(Snow)); // It catches what light there is.
                case Coat.Leaves:
                {
                    float all = Math.Min(1, Autumn + Winter);
                    (float R, float G, float B) turned = AutumnColors[hue & 3];
                    float part = all <= 0 ? 0 : Winter / all;
                    return (r * Mix(turned.R, WinterColor.R, part), g * Mix(turned.G, WinterColor.G, part), b * Mix(turned.B, WinterColor.B, part), Seen(all * 0.94f));
                }
                default: return (r, g, b, 1);
            }
        }

        /// <summary>True if a map needs the pictures of this coat now.</summary>
        internal bool Shows(Coat coat) => Of(coat, 0).A > 0 || (coat == Coat.Lamps && _wasDark);

        /// <summary>Which coats a map has now. When it changes, the map is put together again.</summary>
        internal string Shown => (Shows(Coat.Lamps) ? "l" : "") + (Shows(Coat.Snow) ? "s" : "") + (Shows(Coat.Leaves) ? "t" : "") + (IsQuiet ? "c" : "") + ":";

        /// <summary>True at night and in the months in which nobody swims in the sea: the umbrellas are put away.</summary>
        internal bool IsQuiet => Autumn + Winter > 0.4f || Night > 0.6f;

        private static float Seen(float strength) => strength < 0.02f ? 0 : strength;

        /// <summary>A sky between this one and another, so that the light changes softly.</summary>
        public Sky Toward(Sky next, float part) => new Sky
        {
            Night = Mix(Night, next.Night, part), Glow = Mix(Glow, next.Glow, part), Strength = Mix(Strength, next.Strength, part), Clouds = Mix(Clouds, next.Clouds, part), Snow = Mix(Snow, next.Snow, part),
            Autumn = Mix(Autumn, next.Autumn, part), Winter = Mix(Winter, next.Winter, part), Weather = next.Weather, Degrees = next.Degrees,
        };

        /// <summary>How different two skies look, 0 for no difference that can be seen.</summary>
        public float Apart(Sky other) => Math.Max(Math.Max(Math.Abs(Night - other.Night), Math.Abs(Glow - other.Glow)), Math.Max(Math.Max(Math.Abs(Clouds - other.Clouds), Math.Abs(Strength - other.Strength)), Math.Max(Math.Abs(Snow - other.Snow), Math.Max(Math.Abs(Autumn - other.Autumn), Math.Abs(Winter - other.Winter)))));

        // ---- One day -----------------------------------------------------------------------------------------

        private readonly struct Day
        {
            public readonly float Degrees, Clouds, From, Until, Strength;
            public readonly bool Wet;

            public Day(float degrees, float clouds, bool wet, float from, float until, float strength)
            {
                (Degrees, Clouds, Wet, From, Until, Strength) = (degrees, clouds, wet, from, until, strength);
            }

            /// <summary>They come before the rain and leave after it, also past midnight.</summary>
            public float RainClouds(float time) => Wet ? Smooth(From - 3, From, time) * (1 - Smooth(Until, Until + 3, time)) : 0;
        }

        private static Day DayAt(SkyPlace place, (int January, int July, int Wet, bool WetWinter) climate, long day, float season)
        {
            // Coldest in the third week of January. Warm and cold spells come and go over a few days.
            float summer = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * (season - 20) / DaysInYear)), usual = Mix(climate.January, climate.July, summer);
            const int spell = 4;
            long step = day / spell;
            float now = Smooth(0, 1, day % spell / (float)spell), swing = Mix(Chance(place, step, 1), Chance(place, step + 1, 1), now) * 2 - 1;
            float degrees = usual + swing * Mix(15, 8, summer) + (Chance(place, day, 2) - 0.5f) * 5;
            float share = climate.Wet / 100f * (climate.WetWinter ? Mix(1.7f, 0.25f, summer) : 1), dice = Chance(place, day, 3);
            float from = Chance(place, day, 4) * 16, until = from + 4 + Chance(place, day, 5) * 9;
            bool wet = dice < share;
            float clouds = !wet && dice < share * 1.9f ? 0.55f + 0.45f * Chance(place, day, 6) : 0.12f * Chance(place, day, 6);
            return new Day(degrees, clouds, wet, from, Math.Min(24, until), 0.25f + 0.75f * Chance(place, day, 7));
        }

        /// <summary>A number from 0 to 1 that is always the same for this run, place and day.</summary>
        private static float Chance(SkyPlace place, long day, int what)
        {
            ulong x = place.Seed;
            foreach (long part in new[] { place.City, day, what })
            {
                x = unchecked((x ^ (ulong)part) * 0x9E3779B97F4A7C15UL);
                x ^= x >> 29;
                x = unchecked(x * 0xBF58476D1CE4E5B9UL);
                x ^= x >> 32;
            }
            return (x >> 40) / (float)(1 << 24);
        }

        private static float DayOfYear(GameDate date) => date.DayNumber - GameDate.Of(date.Year, 1, 1).DayNumber;
        private static float Mix(float from, float to, float part) => from + (to - from) * part;

        /// <summary>0 below the one, 1 above the other, and soft in between.</summary>
        private static float Smooth(float from, float to, float value)
        {
            float part = Math.Max(0, Math.Min(1, (value - from) / (to - from)));
            return part * part * (3 - 2 * part);
        }
    }

    /// <summary>How rain and snow fall over a map.</summary>
    public static class SkyFall
    {
        /// <summary>So many drops or flakes are on the screen of a phone in the hardest weather.</summary>
        public static int Most(bool snow) => snow ? 190 : 150;
    }

    /// <summary>What a picture on a map is, for the light it is seen in.</summary>
    public enum Coat
    {
        /// <summary>A building, a street or a park: seen in the light of the hour.</summary>
        None = 0,

        /// <summary>Lines and letters that always look the same.</summary>
        Bright = 1,

        /// <summary>Windows and street lamps, over the building they belong to.</summary>
        Lamps = 2,
        Snow = 3,

        /// <summary>The trees, in gray.</summary>
        Leaves = 4,
    }
}
