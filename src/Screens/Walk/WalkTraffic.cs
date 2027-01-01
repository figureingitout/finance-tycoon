using System;
using System.Collections.Generic;
using Tycoon.Sim.Property;

namespace Tycoon.Screens
{
    /// <summary>The cars that drive through a neighborhood. Every street is one way, with lights at each crossing.</summary>
    public sealed class WalkTraffic
    {
        /// <summary>Kinds of paint for a car.</summary>
        public const int Paints = 9;
        private const int Count = 16;
        private const float Block = WalkTown.Block, Street = WalkTown.Street, Pitch = WalkTown.Pitch, Around = Pitch * LotMaker.Side;

        /// <summary>
        /// Where cars drive, from the edge of the block in the west or south. In meters. On streets to the north cars are parked in the west, on the
        /// others in the north, and the lane keeps away from them.
        /// </summary>
        internal static float LaneOf(bool goesNorth) => Street / 2 + (goesNorth ? 1.1f : -1.1f);

        /// <summary>From the middle of a car to the next one in front of it, in meters, and where it stops before a crossing.</summary>
        private const float Gap = 6.2f, Line = 9;

        /// <summary>One round of the lights, in seconds. First those to the north have green, then the others.</summary>
        private const float Round = 24, NorthEnds = 10, EastStarts = 12, EastEnds = 22;

        public struct Car
        {
            public float X, Y;
            public bool GoesNorth;

            /// <summary>1, or -1 on a street that leads the other way.</summary>
            public int Way;

            /// <summary>The kind of car times <see cref="Paints"/>, and its paint.</summary>
            public byte Color;
            internal int Lane;
            internal float At, Speed, Fast;
        }

        public readonly Car[] Cars = new Car[Count];
        private float _time;

        /// <summary>What belongs to the player and stands or drives in the street.</summary>
        public readonly List<WalkRide> Rides = new List<WalkRide>();

        public WalkTraffic(WalkLuck luck)
        {
            for (int i = 0; i < Count; i++)
            {
                Cars[i] = new Car { GoesNorth = i % 2 == 1, Lane = i / 2 - 4, At = luck.Next() * Around, Color = (byte)luck.Below(Paints * WalkShapes.Cars), Fast = 6.5f + luck.Next() * 2, X = -1000, Y = -1000 };
            }
        }

        /// <summary>True if a car whose middle is this far away is here.</summary>
        internal static bool Covers(float x, float y, bool goesNorth, float half, float longHalf) =>
            goesNorth ? MathF.Abs(x) < half && MathF.Abs(y) < longHalf : MathF.Abs(x) < longHalf && MathF.Abs(y) < half;

        /// <summary>The same place, as near as possible to somebody, since the neighborhood repeats.</summary>
        internal static float Near(float value, float middle, float around) => middle + ((value - middle + around / 2) % around + around) % around - around / 2;

        public void Drive(float seconds, float x, float y)
        {
            _time = (_time + seconds) % Round;
            for (int i = 0; i < Count; i++)
            {
                ref Car car = ref Cars[i];
                int lane = car.Lane + (int)MathF.Floor((car.GoesNorth ? x : y) / Pitch);
                float side = (car.GoesNorth ? lane * Pitch + Block : lane * Pitch - Street) + LaneOf(car.GoesNorth);
                car.Way = WayOf(lane, car.GoesNorth);
                car.At = Near(car.At, car.GoesNorth ? y : x, Around);
                (car.X, car.Y) = car.GoesNorth ? (side, car.At) : (car.At, side);

                float crossing = car.GoesNorth ? -Street / 2 : Block + Street / 2;
                float stop = car.Way > 0 ? MathF.Ceiling((car.At - crossing + Line) / Pitch) * Pitch + crossing - Line - car.At : car.At - (MathF.Floor((car.At - crossing - Line) / Pitch) * Pitch + crossing + Line);
                bool isGreen = car.GoesNorth ? _time < NorthEnds : _time > EastStarts && _time < EastEnds;
                float room = isGreen ? 99 : stop;
                Look(in car, x, y, side, 2, ref room);
                foreach (WalkRide ride in Rides) Look(in car, ride.X, ride.Y, side, 1.7f, ref room);
                for (int other = 0; other < Count; other++) if (other != i) Look(in car, Cars[other].X, Cars[other].Y, side, 1.5f, ref room);

                float wish = MathF.Max(0, MathF.Min(car.Fast, room * 0.9f));
                car.Speed += MathF.Max(-7 * seconds, MathF.Min(2.2f * seconds, wish - car.Speed));
                if (room < 0.1f) car.Speed = 0;
                car.At += car.Speed * car.Way * seconds;
            }
        }

        /// <summary>Which way a street leads: 1 to the north or the east, or -1.</summary>
        internal static int WayOf(int lane, bool goesNorth) => goesNorth == (lane % 2 != 0) ? -1 : 1;

        /// <summary>Keeps a distance to what is in front. What is next to a car does not stop it.</summary>
        private static void Look(in Car car, float x, float y, float side, float half, ref float room)
        {
            float ahead = ((car.GoesNorth ? y : x) - car.At) * car.Way;
            if (MathF.Abs((car.GoesNorth ? x : y) - side) < half && ahead > 2.4f) room = MathF.Min(room, ahead - Gap);
        }

        /// <param name="but">One that does not count, because it is the one that drives.</param>
        public bool Blocks(float x, float y, WalkRide? but = null, float room = 0.1f)
        {
            foreach (Car car in Cars) if (Covers(x - car.X, y - car.Y, car.GoesNorth, 1.05f + room, 2.4f + room)) return true;
            foreach (WalkRide ride in Rides) if (ride != but && ride.Covers(x, y, room)) return true;
            return false;
        }
    }

    /// <summary>Numbers that look like chance and are the same every time. Only for how the street looks, never for money.</summary>
    public sealed class WalkLuck
    {
        private uint _state;

        public WalkLuck(uint seed) => _state = seed;

        /// <summary>From 0 up to but not 1.</summary>
        public float Next()
        {
            unchecked
            {
                _state += 0x6d2b79f5;
                uint t = (_state ^ _state >> 15) * (1 | _state);
                t = (t + (t ^ t >> 7) * (61 | t)) ^ t;
                return ((t ^ t >> 14) >> 8) / 16777216f;
            }
        }

        public int Below(int count) => Math.Min(count - 1, (int)(Next() * count));
    }
}
