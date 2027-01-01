using System;
using System.Collections.Generic;

namespace Tycoon.Screens
{
    /// <summary>How something one can drive looks.</summary>
    public enum WalkRideKind
    {
        Supercar = 0,
        Sports = 1,
        Sedan = 2,
        Classic = 3,
        Motorcycle = 4,
        Scooter = 5,
        CruiseBike = 6,
        SportBike = 7,
        SideCar = 8,
        RecordBike = 9,
        OneOff = 10,
        GoldBike = 11,
        FlyBike = 12,
        RocketBike = 13,
        MoonBike = 14,
        StarBike = 15,
        OffRoader = 16,
        Convertible = 17,
        Hypercar = 18,
        Racer = 19,
        Coachbuilt = 20,
    }

    /// <summary>
    /// Something of the player's own that stands in the street and can be driven. It turns like a real one, brakes by itself before people, cars
    /// and walls, and never leaves the road.
    /// </summary>
    public sealed class WalkRide
    {
        /// <summary>The fastest, forward and back, in meters a second. The first is about 30 miles an hour.</summary>
        public const float Fastest = 13, Backward = 2.6f;

        /// <summary>In meters a second for each second.</summary>
        private const float GainsSpeed = 3.6f, Brakes = 8, BrakesEarly = 4.5f;

        /// <summary>The most the front wheels turn, how fast they do, and how fast the whole thing may turn around. Angles.</summary>
        private const float SteersAtMost = 0.56f, SteersIn = 1.7f, TurnsAtMost = 0.95f;

        /// <summary>How far it may go onto the sidewalk, in meters.</summary>
        private const float OverCurb = 0.45f;

        public readonly string Id;
        public readonly WalkRideKind Kind;

        /// <summary>The color as it looks on a page.</summary>
        public readonly uint Paint;

        /// <summary>Its middle. The angle goes to the left from the east.</summary>
        public float X, Y, Angle;

        /// <summary>In meters a second, less than nothing when it goes back.</summary>
        public float Speed { get; private set; }

        /// <summary>How far a motorcycle leans to the left in a turn, as an angle.</summary>
        public float Lean { get; private set; }

        private float _steer, _held, _helped;

        /// <summary>True if something at its side or its back stopped it just now.</summary>
        private bool _met;

        /// <summary>After so many seconds in front of something that will not move away, it backs up by itself and then drives around it.</summary>
        private const float Waits = 0.6f, BacksFor = 1.9f, GoesAroundFor = 2.4f;

        public WalkRide(string id, WalkRideKind kind, uint paint)
        {
            (Id, Kind, Paint) = (id, kind, paint);
        }

        public bool IsBike => Kind >= WalkRideKind.Motorcycle && Kind <= WalkRideKind.StarBike;

        /// <summary>True without a roof, so one sees who drives.</summary>
        public bool IsOpen => IsBike || Kind == WalkRideKind.Convertible || Kind == WalkRideKind.Racer;

        /// <summary>Its size and its seat.</summary>
        internal WalkBike Bike => WalkBike.Of(Kind);

        /// <summary>How high the floor under it is. One in a shop stands on that floor.</summary>
        public float Ground = 0.02f;

        /// <summary>One that flies stays a little over the street.</summary>
        public float Hovers => Kind == WalkRideKind.FlyBike && Speed != 0 ? MathF.Min(1, MathF.Abs(Speed) / 3) * 0.3f : 0;

        /// <summary>Half its length and half its width, in meters.</summary>
        public float LongHalf => Bike.LongHalf;
        public float WideHalf => IsBike ? Bike.WideHalf : 0.97f;
        public float High => Bike.High;

        /// <summary>From where the driver looks: how high, how far ahead of the middle and how far to the left. In meters.</summary>
        internal (float Up, float Ahead, float Left) Seat => IsBike ? (Bike.SeatHigh + 0.83f + Hovers, Bike.SeatAhead + 0.39f, -Bike.Side) : (Bike.SeatHigh + (IsOpen ? 0.74f : 0.68f), Bike.SeatAhead + 0.2f, -Bike.Side);

        /// <summary>True if a place is inside of it, or closer to it than the room.</summary>
        public bool Covers(float x, float y, float room = 0)
        {
            (float ahead, float left) = From(x, y);
            return MathF.Abs(ahead) < LongHalf + room && MathF.Abs(left) < WideHalf + room;
        }

        /// <summary>How far ahead of its middle and how far to its left a place is.</summary>
        internal (float Ahead, float Left) From(float x, float y)
        {
            (float east, float north, float cos, float sin) = (x - X, y - Y, MathF.Cos(Angle), MathF.Sin(Angle));
            return (east * cos + north * sin, north * cos - east * sin);
        }

        internal void Stop() => (Speed, _steer, Lean, _held, _helped) = (0, 0, 0, 0, 0);

        /// <param name="goal">The speed the driver wants.</param>
        /// <param name="steer">From -1 to 1, to the left.</param>
        internal void Drive(float goal, float steer, float seconds, WalkTown town, WalkTraffic traffic, WalkCrowd crowd)
        {
            (goal, steer) = Around(goal, steer, seconds, town, traffic, crowd);
            _steer += MathF.Max(-SteersIn * seconds, MathF.Min(SteersIn * seconds, steer * SteersAtMost - _steer));
            float bend = MathF.Tan(_steer) / (LongHalf * 1.25f);
            if (MathF.Abs(bend) > 1e-3f) goal = MathF.Min(goal, MathF.Max(2.5f, TurnsAtMost / MathF.Abs(bend)));
            if (goal > 0) goal = MathF.Min(goal, MathF.Sqrt(2 * BrakesEarly * Room(town, traffic, crowd)));
            bool slows = MathF.Abs(goal) < MathF.Abs(Speed) || goal * Speed < 0;
            float most = (slows ? Brakes : GainsSpeed) * seconds;
            Speed += MathF.Max(-most, MathF.Min(most, goal - Speed));
            if (goal == 0 && MathF.Abs(Speed) < 0.02f) Speed = 0;

            float turn = Speed * bend * seconds, angle = Angle + turn, length = Speed * seconds;
            (float x, float y) = (X + MathF.Cos(Angle + turn / 2) * length, Y + MathF.Sin(Angle + turn / 2) * length);
            _met = length != 0 && !Go(x, y, angle, length, seconds, town, traffic);
            if (_met) Speed = 0;
            float leans = IsBike && Kind != WalkRideKind.SideCar ? MathF.Max(-0.42f, MathF.Min(0.42f, Speed * Speed * bend / 9.8f)) : 0;
            Lean += (leans - Lean) * MathF.Min(1, seconds * 5);
        }

        /// <summary>Gets a driver away who only pushes ahead and stands in front of a parked car or a curb.</summary>
        private (float Goal, float Steer) Around(float goal, float steer, float seconds, WalkTown town, WalkTraffic traffic, WalkCrowd crowd)
        {
            if (goal <= 0)
            {
                (_held, _helped) = (0, 0);
                return (goal, steer);
            }
            if (_helped <= 0)
            {
                // Who drives or walks moves away again, so it waits longer for them.
                _held = MathF.Abs(Speed) < 0.3f && (_met || Room(town, traffic, crowd) < 1.5f) ? _held + (WaitsFor(traffic, crowd) ? 0.15f : 1) * seconds : 0;
                if (_held < Waits) return (goal, steer);
                (_held, _helped) = (0, BacksFor + GoesAroundFor);
            }
            _helped -= seconds;
            float along = Open();
            float straight = MathF.Max(-1, MathF.Min(1, WalkCrowd.Shortest(along + ToLane(along, 0.6f) - Angle) * 3));
            return _helped > GoesAroundFor ? (-Backward, -straight) : (MathF.Min(goal, 5), straight);
        }

        /// <summary>The direction with open road that is nearest to its own, as an angle.</summary>
        private float Open()
        {
            float best = Angle + OffStreet(Angle), least = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                float way = i * MathF.PI / 2, turn = MathF.Abs(WalkCrowd.Shortest(way - Angle));
                if (turn < least && IsRoad(X + MathF.Cos(way) * 9, Y + MathF.Sin(way) * 9, 0)) (best, least) = (way, turn);
            }
            return best;
        }

        /// <summary>True if somebody or a car that drives is in front. Those move away again.</summary>
        private bool WaitsFor(WalkTraffic traffic, WalkCrowd crowd)
        {
            foreach (WalkTraffic.Car car in traffic.Cars)
            {
                (float ahead, float left) = From(car.X, car.Y);
                if (ahead > 0 && ahead < LongHalf + 5 && MathF.Abs(left) < 2.4f) return true;
            }
            foreach (WalkCrowd.Person one in crowd.People)
            {
                (float ahead, float left) = From(one.X, one.Y);
                if (ahead > 0 && ahead < LongHalf + 2.5f && MathF.Abs(left) < WideHalf + 0.5f) return true;
            }
            return false;
        }

        /// <summary>How far to turn to go along a street. An angle, less than an eighth of a round.</summary>
        internal static float OffStreet(float angle) => MathF.Round(angle / (MathF.PI / 2)) * (MathF.PI / 2) - angle;

        /// <summary>How far to turn away from the direction of the street to get into the lane, where the other cars drive. An angle, to the left.</summary>
        /// <param name="along">The direction of the street.</param>
        /// <param name="most">The largest angle.</param>
        internal float ToLane(float along, float most = 0.3f)
        {
            bool goesNorth = ((int)MathF.Round(along / (MathF.PI / 2)) & 1) != 0;
            float aside = goesNorth ? X : Y, inside = aside - MathF.Floor(aside / WalkTown.Pitch) * WalkTown.Pitch;
            if (inside < WalkTown.Block) return 0;
            float off = WalkTown.Block + WalkTraffic.LaneOf(goesNorth) - inside, left = goesNorth ? -MathF.Sign(MathF.Sin(along)) : MathF.Sign(MathF.Cos(along));
            return MathF.Max(-most, MathF.Min(most, off * 0.53f * most)) * left;
        }

        /// <summary>Along a wall or a curb it slides and turns along the street, instead of stopping.</summary>
        private bool Go(float x, float y, float angle, float length, float seconds, WalkTown town, WalkTraffic traffic)
        {
            float slide = MathF.Max(0.03f, MathF.Min(0.12f, MathF.Abs(length))), off = OffStreet(angle), straighter = MathF.Sign(off) * MathF.Min(MathF.Abs(off), TurnsAtMost * seconds);
            if (Fits(x, y, angle, town, traffic))
            {
                (X, Y, Angle) = (x, y, WalkCrowd.Shortest(angle));
                return true;
            }

            // Who steers away from a curb swings the back against it. Then it moves over and keeps turning.
            foreach (float turn in Fits(x, y, angle, town, traffic, true) ? new[] { 0, straighter, -straighter } : new[] { straighter, 0, -straighter })
            {
                foreach (float side in new[] { 0f, slide, -slide })
                {
                    float toX = x - MathF.Sin(angle) * side, toY = y + MathF.Cos(angle) * side;
                    if (!Fits(toX, toY, angle + turn, town, traffic)) continue;
                    (X, Y, Angle) = (toX, toY, WalkCrowd.Shortest(angle + turn));
                    return true;
                }
            }
            return false;
        }

        /// <summary>True if there is room for it, or for its front half.</summary>
        internal bool Fits(float x, float y, float angle, WalkTown town, WalkTraffic traffic, bool onlyFront = false)
        {
            (float cos, float sin) = (MathF.Cos(angle), MathF.Sin(angle));
            int parts = IsBike ? 2 : 4;
            for (int i = onlyFront ? parts / 2 : 0; i <= parts; i++)
            {
                float ahead = (i * 2f / parts - 1) * LongHalf;
                for (int side = -1; side <= 1; side++)
                {
                    if (side == 0 && i != 0 && i != parts) continue;
                    float atX = x + cos * ahead - sin * side * WideHalf, atY = y + sin * ahead + cos * side * WideHalf;
                    if (!IsRoad(atX, atY, OverCurb) || town.IsSolid(atX, atY) || traffic.Blocks(atX, atY, this, 0)) return false;
                }
            }
            return true;
        }

        /// <summary>True on the street between the sidewalks.</summary>
        internal static bool IsRoad(float x, float y, float more)
        {
            float inX = x - MathF.Floor(x / WalkTown.Pitch) * WalkTown.Pitch, inY = y - MathF.Floor(y / WalkTown.Pitch) * WalkTown.Pitch;
            float low = WalkTown.Block + WalkTown.Sidewalk - more, high = WalkTown.Pitch - WalkTown.Sidewalk + more;
            return (inX > low && inX < high) || (inY > low && inY < high);
        }

        /// <summary>How much road is free ahead, so that it brakes in time.</summary>
        private float Room(WalkTown town, WalkTraffic traffic, WalkCrowd crowd)
        {
            const float far = 20, gap = 1.2f;
            float room = far, bend = MathF.Tan(_steer) / (LongHalf * 1.25f), x = X, y = Y, angle = Angle;
            for (float ahead = 0; ahead < far + LongHalf; ahead += 0.5f)
            {
                (x, y, angle) = (x + MathF.Cos(angle) * 0.5f, y + MathF.Sin(angle) * 0.5f, angle + bend * 0.5f);
                if (ahead + 0.5f <= LongHalf) continue;
                if (IsRoad(x, y, OverCurb) && !town.IsSolid(x, y) && !traffic.Blocks(x, y, this, 0.5f)) continue;
                room = MathF.Max(0.35f, ahead - LongHalf); // Up to a wall it still creeps.
                if (traffic.Blocks(x, y, this, 0.5f)) room = MathF.Max(0, ahead - LongHalf - gap);
                break;
            }
            foreach (WalkCrowd.Person one in crowd.People)
            {
                (float ahead, float left) = From(one.X, one.Y);
                if (ahead > 0 && ahead < far && MathF.Abs(left) < WideHalf + 0.45f) room = MathF.Min(room, MathF.Max(0, ahead - LongHalf - gap));
            }
            return room;
        }

        /// <summary>Puts all of them at the side of the road, as near to somebody as there is room.</summary>
        internal static void Park(IReadOnlyList<WalkRide> rides, float x, float y, WalkTown town, WalkTraffic traffic)
        {
            const float curb = WalkTown.Sidewalk + 1.02f, ends = 3, PullsOut = 7;
            var spots = new List<(float Far, float X, float Y, float Angle)>();
            int column = (int)MathF.Floor(x / WalkTown.Pitch), row = (int)MathF.Floor(y / WalkTown.Pitch);
            for (int street = -3; street <= 3; street++)
            {
                for (int block = -3; block <= 3; block++)
                {
                    for (float along = ends; along <= WalkTown.Block - ends; along += 0.5f)
                    {
                        void Add(float spotX, float spotY, float angle) => spots.Add(((spotX - x) * (spotX - x) + (spotY - y) * (spotY - y), spotX, spotY, angle));
                        Add((column + block) * WalkTown.Pitch + along, (row + street + 1) * WalkTown.Pitch - curb, WalkTraffic.WayOf(row + street + 1, false) > 0 ? 0 : MathF.PI);
                        Add((column + street) * WalkTown.Pitch + WalkTown.Block + curb, (row + block) * WalkTown.Pitch + along, WalkTraffic.WayOf(column + street, true) * MathF.PI / 2);
                    }
                }
            }
            spots.Sort((a, b) => a.Far.CompareTo(b.Far));
            foreach (WalkRide ride in rides)
            {
                ride.Stop();
                int found = spots.FindIndex(spot =>
                {
                    // With room ahead to pull out.
                    if (spot.Far <= 6) return false;
                    foreach (float ahead in new[] { 0, PullsOut / 2, PullsOut })
                    {
                        if (!ride.Fits(spot.X + MathF.Cos(spot.Angle) * ahead, spot.Y + MathF.Sin(spot.Angle) * ahead, spot.Angle, town, traffic)) return false;
                    }
                    foreach (WalkRide other in traffic.Rides) if (other != ride && MathF.Sqrt((other.X - spot.X) * (other.X - spot.X) + (other.Y - spot.Y) * (other.Y - spot.Y)) < ride.LongHalf + other.LongHalf + PullsOut) return false;
                    return true;
                });
                if (found < 0) continue;
                (_, ride.X, ride.Y, ride.Angle) = spots[found];
                if (!traffic.Rides.Contains(ride)) traffic.Rides.Add(ride);
            }
        }
    }
}
