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

        /// <summary>At the sea streets to the north begin at the one along the first row, and cars turn there. How wide the turn is, where it ends on a street to the north, and where the cars of the street along drive.</summary>
        private const float Curve = 5, Joins = Along + Curve, Along = -Street / 2 - 1.1f;

        /// <summary>So many streets next to each other have cars, and so many meters of each.</summary>
        private const int Lanes = 8;

        /// <summary>One round of the lights, in seconds. First those to the north have green, then the others.</summary>
        private const float Round = 24, NorthEnds = 10, EastStarts = 12, EastEnds = 22;

        public struct Car
        {
            public float X, Y;
            public bool GoesNorth;

            /// <summary>1, or -1 on a street that leads the other way.</summary>
            public int Way;

            /// <summary>Where its front points, to the left from the east.</summary>
            public float Angle;

            /// <summary>The kind of car times <see cref="Paints"/>, and its paint.</summary>
            public byte Color;
            internal int Lane;
            internal float At, Speed, Fast;

            /// <summary>The middle of a turn to the right, where on the circle it begins, and how many meters of it are done, or less than 0 on a straight street.</summary>
            internal float MiddleX, MiddleY, Begins, Bend;
        }

        public readonly Car[] Cars = new Car[Count];
        private float _time;

        /// <summary>What belongs to the player and stands or drives in the street.</summary>
        public readonly List<WalkRide> Rides = new List<WalkRide>();

        public WalkTraffic(WalkLuck luck)
        {
            for (int i = 0; i < Count; i++)
            {
                Cars[i] = new Car { GoesNorth = i % 2 == 1, Lane = i / 2 - Lanes / 2, Bend = -1, At = luck.Next() * Around, Color = (byte)luck.Below(Paints * WalkShapes.Cars), Fast = 6.5f + luck.Next() * 2, X = -1000, Y = -1000 };
            }
        }

        /// <summary>Nobody drives here.</summary>
        internal void Empty()
        {
            for (int i = 0; i < Count; i++) Cars[i].X = Cars[i].Y = float.NaN;
        }

        /// <summary>True if a car whose middle is this far away is here.</summary>
        internal static bool Covers(float x, float y, bool goesNorth, float half, float longHalf) =>
            goesNorth ? MathF.Abs(x) < half && MathF.Abs(y) < longHalf : MathF.Abs(x) < longHalf && MathF.Abs(y) < half;

        /// <summary>The same place, as near as possible to somebody, since the neighborhood repeats.</summary>
        internal static float Near(float value, float middle, float around) => middle + ((value - middle + around / 2) % around + around) % around - around / 2;

        /// <param name="isShore">True if there is a beach in the south, where no car can go.</param>
        public void Drive(float seconds, float x, float y, bool isShore = false)
        {
            _time = (_time + seconds) % Round;
            for (int i = 0; i < Count; i++)
            {
                ref Car car = ref Cars[i];
                if (car.Bend >= 0)
                {
                    Bend(ref car, i, seconds, x, y);
                    continue;
                }

                // It stays in its street until that is far away from the player.
                int here = (int)MathF.Floor((car.GoesNorth ? x : y) / Pitch) - Lanes / 2;
                car.Lane = here + ((car.Lane - here) % Lanes + Lanes) % Lanes;
                if (isShore && !car.GoesNorth && car.Lane < 0) car.Lane += Lanes;
                if (isShore && car.GoesNorth) KeepNorth(ref car, i, y, here);
                else car.At = Near(car.At, car.GoesNorth ? y : x, Around);
                float side = SideOf(car.Lane, car.GoesNorth);
                car.Way = WayOf(car.Lane, car.GoesNorth);
                (car.X, car.Y) = car.GoesNorth ? (side, car.At) : (car.At, side);
                car.Angle = (car.GoesNorth ? MathF.PI / 2 : 0) + (car.Way < 0 ? MathF.PI : 0);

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
                float before = car.At;
                car.At += car.Speed * car.Way * seconds;
                if (isShore) Turn(ref car, i, before);
            }
        }

        /// <summary>Where the middle of a car drives, from west to east or from south to north.</summary>
        private static float SideOf(int lane, bool goesNorth) => (goesNorth ? lane * Pitch + Block : lane * Pitch - Street) + LaneOf(goesNorth);

        /// <summary>At the sea nothing comes from the south. What has gone far enough to the north comes back in the street next to it.</summary>
        private void KeepNorth(ref Car car, int number, float y, int here)
        {
            float most = MathF.Max(y + Around / 2, Pitch);
            if (car.At < Joins) car.At += MathF.Ceiling((Joins - car.At) / Pitch) * Pitch;
            if (car.At < y - Around / 2) car.At = most;
            if (car.At < most) return;
            int lane = WayOf(car.Lane, true) < 0 ? car.Lane : car.Lane > here ? car.Lane - 1 : car.Lane + 1;
            (car.Lane, car.At) = (lane, most);
            while (!HasRoom(number, SideOf(lane, true), car.At, 9)) car.At += 10;
        }

        /// <summary>True if no other car is near a place.</summary>
        private bool HasRoom(int but, float x, float y, float room)
        {
            for (int i = 0; i < Count; i++) if (i != but && MathF.Abs(Cars[i].X - x) < room && MathF.Abs(Cars[i].Y - y) < room) return false;
            return true;
        }

        /// <summary>At the last street before the beach, those from the north turn right, and some of the others turn right to the north again.</summary>
        private void Turn(ref Car car, int number, float before)
        {
            if (car.Way > 0) return;
            if (car.GoesNorth)
            {
                if (car.At > Joins) return;
                if (HasRoom(number, car.X - Curve, Along, 7)) (car.MiddleX, car.MiddleY, car.Begins, car.Bend) = (car.X - Curve, Joins, 0, 0);
                else (car.At, car.Speed) = (before, 0);
                return;
            }
            if (car.Lane != 0) return;
            int street = (int)MathF.Floor((before - Curve - Block) / Pitch);
            float side = SideOf(street, true), starts = side + Curve;
            if (before <= starts || car.At > starts || WayOf(street, true) < 0 || !HasRoom(number, side, Joins, 7)) return;
            int north = 0;
            foreach (Car one in Cars) if (one.GoesNorth) north++;
            if (north < Count / 2) (car.MiddleX, car.MiddleY, car.Begins, car.Bend, car.Lane) = (starts, Joins, -MathF.PI / 2, 0, street);
        }

        /// <summary>A quarter of a round to the right.</summary>
        private void Bend(ref Car car, int number, float seconds, float x, float y)
        {
            bool waits = false;
            void Mind(float otherX, float otherY, in Car one)
            {
                (float east, float north) = (otherX - one.X, otherY - one.Y);
                float ahead = east * MathF.Cos(one.Angle) + north * MathF.Sin(one.Angle), aside = MathF.Abs(north * MathF.Cos(one.Angle) - east * MathF.Sin(one.Angle));
                waits |= ahead > 1 && ahead < 5.5f && aside < 1.8f;
            }
            Mind(x, y, in car);
            foreach (WalkRide ride in Rides) Mind(ride.X, ride.Y, in car);
            for (int other = 0; other < Count; other++) if (other != number) Mind(Cars[other].X, Cars[other].Y, in car);
            car.Speed += MathF.Max(-9 * seconds, MathF.Min(2.2f * seconds, (waits ? 0 : 4) - car.Speed));
            car.Bend += car.Speed * seconds;
            float share = car.Bend / (Curve * MathF.PI / 2), at = car.Begins - MathF.Min(1, share) * MathF.PI / 2;
            (car.X, car.Y, car.Angle) = (car.MiddleX + MathF.Cos(at) * Curve, car.MiddleY + MathF.Sin(at) * Curve, at - MathF.PI / 2);
            car.GoesNorth = car.Begins == 0 == share < 0.5f;
            if (share < 1) return;
            car.Bend = -1;
            (car.At, car.Lane) = car.GoesNorth ? (car.Y + 0.01f, car.Lane) : (car.X, 0);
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
