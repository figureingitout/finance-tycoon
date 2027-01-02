using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>The bodies of the animals, made by walk/models/animals.py. Each stands with its head up, and every corner knows where it goes when the head is down at the grass.</summary>
    public sealed class WalkAnimals
    {
        /// <summary>In the order of the file. The same names as the pictures of the map.</summary>
        public static readonly string[] Looks = { "cow_brown", "cow_black", "horse_bay", "horse_cream", "sheep", "goat", "bison" };

        /// <summary>With every detail, and for those farther away. For each corner: place, normal, color, its leg (1 to 4, or 0), how far up and ahead it moves when the head goes down, and two times nothing.</summary>
        public readonly WalkPeople.Body[] Near = new WalkPeople.Body[Looks.Length], Far = new WalkPeople.Body[Looks.Length];

        /// <summary>Where the legs turn: how far ahead and how high the shoulder and the knee of a front leg are, and the same for a hind leg.</summary>
        public readonly float[][] Legs = new float[Looks.Length][];

        public WalkAnimals(byte[] file)
        {
            using var reader = new BinaryReader(new MemoryStream(file, false), Encoding.ASCII);
            if (reader.ReadUInt32() != 0x314e4157 || reader.ReadByte() != Looks.Length) throw new InvalidDataException("These are not the animals of this version.");
            for (int look = 0; look < Looks.Length; look++)
            {
                Legs[look] = new float[8];
                for (int i = 0; i < 8; i++) Legs[look][i] = reader.ReadSingle();
                Near[look] = Read(reader);
                Far[look] = Read(reader);
            }
        }

        private static WalkPeople.Body Read(BinaryReader reader)
        {
            var corners = new float[reader.ReadInt32() * WalkPeople.Numbers];
            var order = new int[reader.ReadInt32()];
            for (int at = 0; at < corners.Length; at += WalkPeople.Numbers)
            {
                for (int k = 0; k < 3; k++) corners[at + k] = reader.ReadInt16() / 10_000f;
                for (int k = 3; k < 6; k++) corners[at + k] = reader.ReadSByte() / 127f;
                for (int k = 6; k < 9; k++) corners[at + k] = MathF.Pow(reader.ReadByte() / 255f, 2.2f);
                corners[at + 9] = reader.ReadByte();
                for (int k = 10; k < 12; k++) corners[at + k] = reader.ReadInt16() / 10_000f;
            }
            for (int i = 0; i < order.Length; i++) order[i] = reader.ReadUInt16();
            return new WalkPeople.Body(corners, order);
        }
    }

    /// <summary>
    /// The herds on ranch land, as large as real ones, and the few animals in the pens of ranches, also of those in a city. The herds belong to the same plan as those on the map, see <see cref="Roaming"/>, but take their
    /// time: most of them graze, and now and then a herd moves on. Where each animal is depends on the time alone, except that it goes around the player.
    /// </summary>
    public sealed class WalkHerds
    {
        /// <summary>One animal. Meters, and angles to the left from the east.</summary>
        public sealed class Animal
        {
            public float X, Y, Angle = float.NaN;

            /// <summary>Its number in <see cref="WalkAnimals.Looks"/>, and its size for a grown one of 1.</summary>
            public int Look;
            public float Size;

            /// <summary>From 0, with the head up, to 1, with the head in the grass. Then how much its legs move, and where they are in their stride, as an angle.</summary>
            public float Grazes, Walks, Stride;

            /// <summary>Half its length and half its width.</summary>
            internal float LongHalf, WideHalf;
            /// <summary>How high the ground is where it stands, and the herd it walks with, or null for one that is kept in the pen of a barn.</summary>
            public float Ground = WalkRange.Low;
            internal Roaming.Herd? Herd;
            internal int Like, Number;
            internal bool IsYoung;
            internal double Shift;

            /// <summary>The plan of its walk: in which round it is, and where it goes in it.</summary>
            internal long Round = long.MinValue;
            internal float FromX, FromY, ToX, ToY, Far, After;

            /// <summary>How far the player made it step aside.</summary>
            internal float AsideX, AsideY;
        }

        /// <summary>In seconds: how long one walk with the grazing after it takes, how long an animal turns before it sets off, and how long it keeps its head up or down at the least.</summary>
        private const double Round = 70;
        private const float Turns = 2, Beat = 5.5f;

        /// <summary>How fast an animal turns at the most, in radians a second.</summary>
        private const float TurnsAtMost = 1.4f;

        /// <summary>Nobody comes closer to an animal than this, in meters.</summary>
        private const float Room = 0.35f;

        /// <summary>How fast each kind walks in meters a second, how long its stride is, and half its length and width, in meters.</summary>
        private static readonly (float Speed, float Stride, float LongHalf, float WideHalf)[] Kinds =
        {
            (1.1f, 1.45f, 1.1f, 0.36f), (1.1f, 1.45f, 1.1f, 0.36f), (1.35f, 1.75f, 1.05f, 0.32f), (1.35f, 1.75f, 1.05f, 0.32f), (0.85f, 0.85f, 0.55f, 0.24f), (0.95f, 0.85f, 0.5f, 0.2f), (1.1f, 1.5f, 1.3f, 0.45f),
        };

        public readonly List<Animal> Animals = new List<Animal>();
        private double _time = 1000;

        /// <summary>After so many meters everything begins again.</summary>
        private readonly float _wide, _deep;

        /// <summary>Who stands in the pens of the ranches in art/ranch.py: the look, the place in the block, and the angle.</summary>
        private static readonly (int Look, float X, float Y, float Angle)[][] Pens =
        {
            new[] { (2, 4.4f, 18.6f, 0.3f), (3, 9.4f, 17.4f, -0.5f), (1, 11.2f, 22.4f, 2.6f), (2, 5.6f, 24f, -0.9f) },
            new[] { (0, 3.6f, 17.4f, 0.2f), (1, 7.6f, 19.6f, -0.6f), (0, 11.6f, 18.6f, 2.7f), (1, 5f, 23.6f, 0.8f), (0, 9.6f, 24.6f, -0.3f), (0, 13.4f, 22.6f, -1.2f) },
        };

        /// <param name="before">The same herds before something changed there, so that they go on where they were.</param>
        internal WalkHerds(WalkTown town, WalkHerds? before = null)
        {
            if (before != null) _time = before._time;
            (_wide, _deep) = (town.Columns * WalkTown.Pitch, town.Rows * WalkTown.Pitch);
            for (int row = 0; row < town.Rows; row++) for (int column = 0; column < town.Columns; column++) foreach (WalkThing thing in town.Things(column, row))
            {
                string name = thing.Model.Name;
                if (!name.StartsWith("ranch", StringComparison.Ordinal) || name.StartsWith("ranch_house", StringComparison.Ordinal)) continue;
                (float left, float near, int number) = (column * WalkTown.Pitch + thing.X, row * WalkTown.Pitch + thing.Y, 0);
                foreach ((int look, float x, float y, float angle) in Pens[name.EndsWith("-0", StringComparison.Ordinal) ? 0 : 1])
                {
                    (float inX, float inY) = thing.Back ? (thing.Model.Wide - x, thing.Model.Deep - y) : (x, y);
                    Animals.Add(new Animal { X = left + inX, Y = near + inY, Angle = angle + (thing.Back ? MathF.PI : 0), Ground = 0.2f, Look = look, Size = 0.97f, LongHalf = Kinds[look].LongHalf, WideHalf = Kinds[look].WideHalf, Like = number++, Number = column * 31 + row * 7 });
                }
            }
            if (town.Range == null) return;
            WalkRange range = town.Range;
            foreach (WalkRange.Ranch ranch in range.Ranches)
            {
                int number = 0;
                List<(float, float, float)> around = range.AroundOf(ranch);
                foreach (GrazingView view in ranch.Lot.Grazing)
                {
                    int shown = RangeMap.Shown(view.Grown, ranch.Lot), young = Math.Min(view.Young, (shown + 1) / 3);
                    const float edge = 2.2f;
                    var herd = new Roaming.Herd(view.Looks, shown, young, ranch.Lot.Number * 5 + number++, ranch.X + edge, ranch.Y + edge, ranch.Wide - 2 * edge, ranch.Deep - 2 * edge, around);
                    for (int i = 0; i < shown + young; i++)
                    {
                        // Young ones walk beside a grown one.
                        bool isYoung = i >= shown;
                        int like = isYoung ? (i - shown) * 3 % Math.Max(1, shown) : i, look = Array.IndexOf(WalkAnimals.Looks, view.Looks[(int)(Roaming.Part(herd.Number * 13 + like, 3) * view.Looks.Count)]);
                        float size = isYoung ? 0.6f : 0.94f + 0.12f * (float)Roaming.Part(herd.Number + i, 4);
                        Animals.Add(new Animal
                        {
                            Herd = herd, Like = like, Number = i, IsYoung = isYoung, Look = look, Size = size, LongHalf = Kinds[look].LongHalf * size, WideHalf = Kinds[look].WideHalf * size,
                            Shift = Roaming.Part(herd.Number, 1) * 900 + Roaming.Part(herd.Number * 31 + like, 2) * 12,
                        });
                    }
                }
            }
        }

        internal void Graze(float seconds, float x, float y)
        {
            _time += seconds;
            foreach (Animal one in Animals)
            {
                if (one.Herd is Roaming.Herd herd) Go(one, herd, seconds, x, y);
                else Stand(one, x, y);
            }
        }

        private static float Soft(float share)
        {
            share = MathF.Max(0, MathF.Min(1, share));
            return share * share * (3 - 2 * share);
        }

        /// <summary>The way an animal looks after a walk, turned a little away from where it came.</summary>
        private static float Rests(Animal one, Roaming.Herd herd, long round, float fromX, float fromY, float toX, float toY) =>
            MathF.Atan2(toY - fromY, toX - fromX) + ((float)Roaming.Part(herd.Number + one.Like * 17, round) - 0.5f) * 2;

        private static void Plan(Animal one, Roaming.Herd herd, long round)
        {
            one.Round = round;
            (one.FromX, one.FromY) = Roaming.Spot(herd, one.Like, round);
            (one.ToX, one.ToY) = Roaming.Spot(herd, one.Like, round + 1);
            one.Far = MathF.Sqrt((one.ToX - one.FromX) * (one.ToX - one.FromX) + (one.ToY - one.FromY) * (one.ToY - one.FromY));
            one.After = Rests(one, herd, round, one.FromX, one.FromY, one.ToX, one.ToY);
        }

        private static (float X, float Y) At(Animal one, float part) => Roaming.Way(one.Herd!, one.FromX, one.FromY, one.ToX, one.ToY, part);

        /// <summary>Which way an animal goes at a part of its walk.</summary>
        private static float Ahead(Animal one, float part, float otherwise)
        {
            float step = MathF.Min(0.02f, 0.4f / MathF.Max(one.Far, 0.01f));
            (float x, float y) = At(one, MathF.Max(0, part - step));
            (float toX, float toY) = At(one, MathF.Min(1, part + step));
            return MathF.Abs(toX - x) + MathF.Abs(toY - y) < 1e-3f ? otherwise : MathF.Atan2(toY - y, toX - x);
        }

        /// <summary>One in a pen stays where it is, and looks up now and then.</summary>
        private void Stand(Animal one, float playerX, float playerY)
        {
            (one.X, one.Y) = (WalkTraffic.Near(one.X, playerX, _wide), WalkTraffic.Near(one.Y, playerY, _deep));
            one.Grazes = Head(one.Number + one.Like * 7, _time / Beat + one.Like * 0.37);
        }

        /// <summary>How far down a head is: most of them graze, and look up now and then.</summary>
        private static float Head(int number, double beat, long round = 0)
        {
            long moment = (long)Math.Floor(beat);
            float Down(long at) => Roaming.Part(number, at + round * 64) < 0.72 ? 1 : 0;
            float grazes = Down(moment - 1) + (Down(moment) - Down(moment - 1)) * Soft((float)(beat - moment) * Beat / 1.6f);
            return MathF.Min(0.25f + 0.75f * grazes, 1) * grazes;
        }

        private void Go(Animal one, Roaming.Herd herd, float seconds, float playerX, float playerY)
        {
            double time = _time + one.Shift;
            long round = (long)Math.Floor(time / Round);
            if (one.Round != round) Plan(one, herd, round);
            (float speed, float stride, _, _) = Kinds[one.Look];
            float into = (float)(time - round * Round) - Turns, walk = MathF.Min((float)Round * 0.72f, one.Far / speed + 2);

            // It sets off and stops within a second or so, and walks evenly in between.
            const float ramp = 1.5f;
            float even = MathF.Max(0.1f, walk - ramp), t = MathF.Max(0, MathF.Min(into, walk)), part = (t < ramp ? t * t / (2 * ramp) : t < walk - ramp ? t - ramp / 2 : even - (walk - t) * (walk - t) / (2 * ramp)) / even;
            float pace = into > 0 && into < walk ? MathF.Min(1, MathF.Min(t, walk - t) / ramp) * one.Far / even : 0;
            (float x, float y) = At(one, MathF.Max(0, MathF.Min(1, part)));
            float goal = into < walk ? Ahead(one, part, one.After) : one.After;
            one.Angle = float.IsNaN(one.Angle) ? goal : one.Angle + MathF.Max(-TurnsAtMost * seconds, MathF.Min(TurnsAtMost * seconds, WalkCrowd.Shortest(goal - one.Angle) * MathF.Min(1, 2.5f * seconds)));
            one.Walks = MathF.Min(1, pace / (0.6f * speed));
            one.Stride = part * one.Far / (stride * one.Size) * 2 * MathF.PI + one.Like;

            one.Grazes = Head(herd.Number + one.Like * 7 + (one.IsYoung ? 3 : 0), (into + one.Like * 1.7) / Beat, round) * Soft((into - walk) / 2.5f) * Soft(((float)Round - Turns - into) / 2);
            if (one.IsYoung)
            {
                // Beside its mother, a little behind her head.
                float side = one.Number * 2.4f;
                (x, y) = Roaming.Clear(herd, x + 1.5f * MathF.Cos(side), y + 1.5f * MathF.Sin(side));
            }
            StepAside(one, x, y, seconds, WalkTraffic.Near(playerX, x, WalkRange.Around), WalkTraffic.Near(playerY, y, WalkRange.Around));
            (one.X, one.Y) = (WalkTraffic.Near(x + one.AsideX, playerX, WalkRange.Around), WalkTraffic.Near(y + one.AsideY, playerY, WalkRange.Around));
        }

        /// <summary>One that walks goes around the player. One that stands stays where it is, and the player goes around it.</summary>
        private static void StepAside(Animal one, float x, float y, float seconds, float playerX, float playerY)
        {
            float stays = one.Walks > 0.1f ? MathF.Exp(-0.5f * seconds) : 1;
            (float asideX, float asideY) = (one.AsideX * stays, one.AsideY * stays);
            (float offX, float offY) = (x + asideX - playerX, y + asideY - playerY);
            float far = MathF.Sqrt(offX * offX + offY * offY), least = one.LongHalf + 0.9f;
            if (one.Walks > 0.1f && far < least)
            {
                if (far < 0.05f) (offX, offY, far) = (0.05f, 0, 0.05f);
                float more = MathF.Min(least - far, 1.4f * seconds);
                (asideX, asideY) = (asideX + offX / far * more, asideY + offY / far * more);
            }
            (float toX, float toY) = Roaming.Clear(one.Herd!, x + asideX, y + asideY);
            (one.AsideX, one.AsideY) = (toX - x, toY - y);
        }

        /// <summary>True if an animal stands here.</summary>
        internal bool Blocks(float x, float y)
        {
            foreach (Animal one in Animals)
            {
                (float east, float north) = (x - one.X, y - one.Y);
                if (east * east + north * north > 4) continue;
                (float cos, float sin) = (MathF.Cos(one.Angle), MathF.Sin(one.Angle));
                if (MathF.Abs(east * cos + north * sin) < one.LongHalf + Room && MathF.Abs(north * cos - east * sin) < one.WideHalf + Room) return true;
            }
            return false;
        }
    }
}
