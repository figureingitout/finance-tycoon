using System;
using System.Collections.Generic;
using Tycoon.Service;

namespace Tycoon.Screens
{
    /// <summary>
    /// Herds that wander over their land. They walk a while, graze a while and look up now and then. Where each animal is depends only
    /// on the time and its number, so a map needs to remember nothing and looks the same wherever it is opened.
    /// </summary>
    internal sealed class Roaming : MapMovers
    {
        /// <summary>Animals of one kind on one piece of land, in meters.</summary>
        internal sealed class Herd
        {
            public readonly IReadOnlyList<string> Looks;
            public readonly int Grown, Young, Number;
            public readonly float X, Y, Wide, Deep;

            /// <summary>Round places they walk around, such as a pond or the yard of the house.</summary>
            public readonly List<(float X, float Y, float Far)> Around;

            public Herd(IReadOnlyList<string> looks, int grown, int young, int number, float x, float y, float wide, float deep, List<(float X, float Y, float Far)> around)
            {
                Looks = looks;
                Grown = grown;
                Young = young;
                Number = number;
                X = x;
                Y = y;
                Wide = wide;
                Deep = deep;
                Around = around;
            }
        }

        /// <summary>One picture shows this many meters, and how much larger than life it is drawn. Small animals would be hard to see.</summary>
        private static readonly Dictionary<string, (float Span, float Larger)> Sizes = new Dictionary<string, (float, float)>(StringComparer.Ordinal)
        {
            ["cow_brown"] = (3.5f, 1.9f), ["cow_black"] = (3.5f, 1.9f), ["horse_bay"] = (3.9f, 1.9f), ["horse_cream"] = (3.9f, 1.9f), ["bison"] = (4.1f, 1.8f), ["sheep"] = (2.0f, 2.5f), ["goat"] = (2.0f, 2.5f),
        };

        // Pictures of a sheet: eight headings below each other, and side by side four steps, two with the head in the grass, and two that stand.
        private const int Steps = 4, Grazing = 4, Standing = 6, Headings = 8;

        /// <summary>A picture is this much wider than the animal, which stands on the ground right of its middle and a bit below it: the shadow falls to the left.</summary>
        private const float Wide = 1.3f, Aside = 0.13f, Under = 0.11f;

        /// <summary>In seconds: how long one walk with the grazing after it takes, and how many of them go by before the herd moves on. In meters a second: how fast they walk, as large as they are drawn.</summary>
        private const double Round = 26;
        private const int Stays = 2;
        private const float Speed = 1.7f, StepsEach = 5.2f;

        private readonly List<Herd> _herds;
        private readonly float _left, _top, _across, _down, _pixels;
        private readonly List<(float Depth, MapMover Mover)> _sorted = new List<(float, MapMover)>();

        public Roaming(List<Herd> herds, float left, float top, float across, float down, float pixels)
        {
            _herds = herds;
            (_left, _top, _across, _down, _pixels) = (left, top, across, down, pixels);
        }

        public override int Columns => 8;
        public override int Rows => Headings;

        /// <summary>In words, for VoiceOver.</summary>
        public static string Count(LotQuote? lot)
        {
            if (lot == null || lot.Grazing.Count == 0) return "no animals";
            return string.Join(", ", lot.Grazing.ConvertAll(herd => Words.Number(herd.Grown) + " " + (herd.Kind == "cattle" ? "cattle" : herd.Kind)));
        }

        public override void At(double seconds, List<MapMover> into)
        {
            _sorted.Clear();
            foreach (Herd herd in _herds) for (int i = 0; i < herd.Grown + herd.Young; i++) Add(herd, i, seconds);
            _sorted.Sort((a, b) => a.Depth.CompareTo(b.Depth));
            foreach ((float _, MapMover mover) in _sorted) into.Add(mover);
        }

        private void Add(Herd herd, int number, double seconds)
        {
            bool isYoung = number >= herd.Grown;

            // Young ones walk beside a grown one.
            int like = isYoung ? (number - herd.Grown) * 3 % Math.Max(1, herd.Grown) : number;
            double time = seconds + Part(herd.Number, 1) * 900 + Part(herd.Number * 31 + like, 2) * 7;
            long round = (long)Math.Floor(time / Round);
            float into = (float)(time - round * Round);
            (float fromX, float fromY) = Spot(herd, like, round);
            (float toX, float toY) = Spot(herd, like, round + 1);
            float far = Length(toX - fromX, toY - fromY), walk = Math.Min((float)Round * 0.75f, far / Speed), part = walk <= 0 ? 1 : Math.Min(1, into / walk);
            part = part * part * (3 - 2 * part) * 0.5f + part * 0.5f; // They start and stop slowly.
            (float x, float y) = Way(herd, fromX, fromY, toX, toY, part);
            bool walks = into < walk && far > 0.5f;
            int heading, column;
            if (walks)
            {
                float next = Math.Min(1, part + 0.03f);
                (float aheadX, float aheadY) = Way(herd, fromX, fromY, toX, toY, next);
                heading = Heading(aheadX - x, aheadY - y, Heading(toX - fromX, toY - fromY, 0));
                column = (int)((into * StepsEach + like) % Steps);
            }
            else
            {
                // Mostly they graze, turned a little away from where they came, and look up now and then.
                heading = (Heading(toX - fromX, toY - fromY, number % Headings) + (int)(Part(herd.Number + like * 17, round) * 3) + Headings - 1) % Headings;
                double beat = (into + like * 1.7) / 2.3;
                long moment = (long)Math.Floor(beat);
                double roll = Part(herd.Number + like * 7, moment + round * 64);
                column = roll < 0.74 ? Grazing + (int)(moment % 2) : roll < 0.9 ? Standing : Standing + 1;
            }
            string look = herd.Looks[(int)(Part(herd.Number * 13 + like, 3) * herd.Looks.Count)];
            (float span, float larger) = Sizes[look];
            if (isYoung)
            {
                x += 2.2f * (float)Math.Cos(number * 2.4);
                y += 2.2f * (float)Math.Sin(number * 2.4);
            }
            float size = span * Wide * larger * (isYoung ? 0.6f : 0.94f + 0.12f * (float)Part(herd.Number + number, 4)) * _pixels, atX = _left + (x + y) * _across, atY = _top + (x - y) * _down;
            _sorted.Add((atY, new MapMover("animals/" + look, column, heading, atX - size * (0.5f + Aside), atY - size * (0.5f + Under), size, size)));
        }

        /// <summary>Where an animal stands after a walk: its own place in the herd, which slowly moves over the land.</summary>
        internal static (float X, float Y) Spot(Herd herd, int number, long round)
        {
            long stay = FloorDiv(round, Stays);
            float reach = Math.Min(Math.Min(herd.Wide, herd.Deep) * 0.34f, 5 + 2.6f * (float)Math.Sqrt(herd.Grown)), x = 0, y = 0;
            for (int tries = 0; tries < 8; tries++)
            {
                x = herd.X + reach + (float)Part(herd.Number * 3 + tries, stay) * (herd.Wide - 2 * reach);
                y = herd.Y + reach + (float)Part(herd.Number * 3 + tries + 50, stay) * (herd.Deep - 2 * reach);
                if (!herd.Around.Exists(place => Length(x - place.X, y - place.Y) < place.Far + reach * 0.6f)) break;
            }

            // Places around the middle of the herd as seeds in a sunflower, so that two never stand in one place.
            double angle = number * 2.39996 + Part(herd.Number, 5) * 6.28, far = reach * Math.Sqrt((number + 0.5) / Math.Max(1, herd.Grown));
            x += (float)(Math.Cos(angle) * far + (Part(herd.Number + number, round * 2) - 0.5) * 3.4);
            y += (float)(Math.Sin(angle) * far + (Part(herd.Number + number, round * 2 + 1) - 0.5) * 3.4);
            return Clear(herd, x, y);
        }

        /// <summary>Where an animal is on its walk. If a pond or a yard lies in the way, it bends its path early to the nearer side.</summary>
        internal static (float X, float Y) Way(Herd herd, float fromX, float fromY, float toX, float toY, float part)
        {
            float x = fromX + (toX - fromX) * part, y = fromY + (toY - fromY) * part, all = Length(toX - fromX, toY - fromY);
            if (all < 0.5f) return Clear(herd, x, y);
            float aheadX = (toX - fromX) / all, aheadY = (toY - fromY) / all, gone = all * part, bendX = 0, bendY = 0;
            foreach ((float placeX, float placeY, float far) in herd.Around)
            {
                float middle = (placeX - fromX) * aheadX + (placeY - fromY) * aheadY, side = (fromX - placeX) * -aheadY + (fromY - placeY) * aheadX, along = Math.Abs(gone - middle) / (2.2f * far);
                if (along >= 1 || Math.Abs(side) >= far || middle < -far || middle > all + far) continue;
                float bend = (float)Math.Cos(along * Math.PI / 2), ends = Math.Min(1, Math.Min(gone, all - gone) / far);
                float off = ((side < 0 ? -far : far) - side) * bend * bend * ends * ends * (3 - 2 * ends);
                bendX += -aheadY * off;
                bendY += aheadX * off;
            }
            return Clear(herd, x + bendX, y + bendY);
        }

        /// <summary>Keeps out of ponds and yards, and inside the fence.</summary>
        internal static (float X, float Y) Clear(Herd herd, float x, float y)
        {
            foreach ((float placeX, float placeY, float far) in herd.Around)
            {
                float awayX = x - placeX, awayY = y - placeY, length = Length(awayX, awayY);
                if (length >= far) continue;
                if (length < 0.1f) (awayX, awayY, length) = (0.1f, -0.1f, 0.1414f);
                x = placeX + awayX / length * far;
                y = placeY + awayY / length * far;
            }
            return (Math.Max(herd.X, Math.Min(herd.X + herd.Wide, x)), Math.Max(herd.Y, Math.Min(herd.Y + herd.Deep, y)));
        }

        private static float Length(float x, float y) => (float)Math.Sqrt(x * x + y * y);
        private static long FloorDiv(long a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);

        /// <summary>One of eight, counted to the left from the front right.</summary>
        private static int Heading(float x, float y, int otherwise)
        {
            if (Math.Abs(x) + Math.Abs(y) < 0.001f) return otherwise;
            return ((int)Math.Round(Math.Atan2(y, x) * 4 / Math.PI) + Headings) % Headings;
        }

        /// <summary>A number from 0 up to 1 that is always the same for the same two numbers.</summary>
        internal static double Part(long a, long b)
        {
            unchecked
            {
                ulong x = (ulong)a * 0x9E3779B97F4A7C15UL + (ulong)b * 0xC2B2AE3D27D4EB4FUL + 0x165667B19E3779F9UL;
                x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
                x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
                return ((x ^ (x >> 31)) >> 11) * (1.0 / (1UL << 53));
            }
        }
    }
}
