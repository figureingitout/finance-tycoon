using System;
using System.Collections.Generic;
using Tycoon.Service;

namespace Tycoon.Screens
{
    /// <summary>A home that stands at its place in the city, so that one sees the real street through its windows.</summary>
    public sealed class WalkInside
    {
        /// <summary>How far somebody stays away from walls and furniture, and the size of a step for finding a way. In meters.</summary>
        private const float Body = .24f, Step = .15f;

        /// <summary>How far behind the sidewalk a home begins.</summary>
        private const float Behind = 1.3f;

        public readonly WalkHome Home;
        public readonly WalkGlow Glow;
        public readonly LotQuote Lot;

        /// <summary>Where the left corner at the street is, east and north. The floor is this high.</summary>
        public readonly float X, Y, Z;

        /// <summary>True if the street is in the north, so that everything is turned around.</summary>
        public readonly bool Back;

        /// <summary>Who works here or looks around.</summary>
        public readonly List<WalkCrowd.Person> People = new List<WalkCrowd.Person>();

        /// <summary>What stands on the floor of a dealer.</summary>
        public readonly List<WalkRide> Rides = new List<WalkRide>();
        private readonly bool[] _free;
        private readonly int _wide, _deep;

        /// <param name="left">The nearest left corner of the lot, in the round of the neighborhood where the player is.</param>
        public WalkInside(WalkHome home, WalkGlow glow, LotQuote lot, float left, float near, float high)
        {
            (Home, Glow, Lot, Z) = (home, glow, lot, high);
            float wide = lot.Size == 1 ? WalkTown.Lot : WalkTown.Block, deep = lot.Size == 4 ? WalkTown.Block : WalkTown.Lot;
            Back = lot.Size < 4 && lot.Corner < 2;
            (X, Y) = Back ? (left + (wide + home.Wide) / 2, near + deep - Behind) : (left + (wide - home.Wide) / 2, near + Behind);
            foreach (WalkWho one in home.People)
            {
                (float atX, float atY) = Out(one.X, one.Z);
                WalkCrowd.Person person = WalkCrowd.Someone(one.Kind, (uint)(lot.Number * 7 + People.Count + 1), atX, atY, Z, one.Angle + (Back ? MathF.PI : 0));
                (person.Seat, person.Hands) = (one.Seat, one.Hands);
                People.Add(person);
            }
            foreach ((WalkRideKind kind, uint paint, float x, float up, float z, float angle) in home.Rides)
            {
                (float atX, float atY) = Out(x, z);
                Rides.Add(new WalkRide("shown " + Rides.Count, kind, paint) { X = atX, Y = atY, Angle = angle + (Back ? MathF.PI : 0), Ground = Z + up });
            }
            (_wide, _deep) = ((int)(home.Wide / Step) + 1, (int)(home.Deep / Step) + 1);
            _free = new bool[_wide * _deep];
            for (int i = 0; i < _free.Length; i++) _free[i] = Free(i % _wide * Step, i / _wide * Step);
        }

        /// <summary>Goes to the lot next to the player. In a high building the home is on one of the upper floors, but not under the roof.</summary>
        public WalkInside(WalkHome home, WalkGlow glow, LotQuote lot, Walk walk)
            : this(home, glow, lot, walk.PlaceOf(lot).X, walk.PlaceOf(lot).Y, FloorOf(home, lot, walk.Town.HighOf(lot)))
        {
        }

        private static float FloorOf(WalkHome home, LotQuote lot, float high)
        {
            if (home.Plan.IsHouse) return .5f;
            if (home.Plan.Trade == WalkTrade.Casino) return MathF.Max(.5f, high - home.High - 1); // At the very top.
            const float floor = 3.2f;
            int floors = Math.Max(1, (int)(MathF.Min(high, 60) / floor) - 1);
            return .5f + (floors < 3 ? floors - 1 : floors / 2 + lot.Number % (floors - floors / 2)) * floor;
        }

        internal (float X, float Z) Into(float x, float y) => Back ? (X - x, Y - y) : (x - X, y - Y);

        internal (float X, float Y) Out(float x, float z) => Back ? (X - x, Y - z) : (X + x, Y + z);

        /// <summary>Where the home begins and ends, east.</summary>
        internal float West => Back ? X - Home.Wide : X;

        internal float East => West + Home.Wide;

        internal float South => Back ? Y - Home.Deep : Y;

        internal float North => South + Home.Deep;

        /// <summary>Where one comes in, and the way one looks, to the left from the east.</summary>
        public (float X, float Y, float Angle) Start
        {
            get
            {
                (float x, float y) = Out(Home.StartX, Home.StartZ);
                return (x, y, Home.StartAngle + (Back ? MathF.PI : 0));
            }
        }

        /// <summary>How light it is at a place, for whoever stands there.</summary>
        public System.Numerics.Vector3 LightAt(float x, float y, float high)
        {
            (float inX, float inZ) = Into(x, y);
            return Glow.At(inX, high, inZ);
        }

        public bool IsFree(float x, float y)
        {
            (float inX, float inZ) = Into(x, y);
            return Free(inX, inZ);
        }

        private bool Free(float x, float z)
        {
            if (x < Body || z < Body || x > Home.Wide - Body || z > Home.Deep - Body) return false;
            foreach (WalkHome.Block one in Home.Blocks) if (one.Stops && x > one.Low.X - Body && x < one.High.X + Body && z > one.Low.Z - Body && z < one.High.Z + Body) return false;
            return true;
        }

        /// <summary>True if a wall or something high stands here, so that one cannot see past it.</summary>
        internal bool Hides(float x, float y, float high)
        {
            (float inX, float inZ) = Into(x, y);
            if (inX < .1f || inZ < .1f || inX > Home.Wide - .1f || inZ > Home.Deep - .1f) return true;
            foreach (WalkHome.Block one in Home.Blocks) if (high > one.Low.Y && high < one.High.Y && inX > one.Low.X - .1f && inX < one.High.X + .1f && inZ > one.Low.Z - .1f && inZ < one.High.Z + .1f) return true;
            return false;
        }

        /// <summary>A way through the rooms, or nothing if there is none. It ends as near to the goal as one can get.</summary>
        internal List<(float X, float Y)> Find(float x, float y, float toX, float toY)
        {
            int At(float ax, float ay)
            {
                (float inX, float inZ) = Into(ax, ay);
                (int best, float nearest) = (-1, float.MaxValue);
                for (int i = 0; i < _free.Length; i++)
                {
                    float offX = i % _wide * Step - inX, offZ = i / _wide * Step - inZ, far = offX * offX + offZ * offZ;
                    if (_free[i] && far < nearest) (best, nearest) = (i, far);
                }
                return best;
            }
            var way = new List<(float X, float Y)>();
            (int start, int goal) = (At(x, y), At(toX, toY));
            if (start < 0 || goal < 0 || start == goal) return way;

            // From the goal outward, step by step. Then the way goes downhill.
            var steps = new int[_free.Length];
            var open = new Queue<int>();
            steps[goal] = 1;
            open.Enqueue(goal);
            while (open.Count > 0 && steps[start] == 0)
            {
                int i = open.Dequeue();
                foreach (int next in new[] { i % _wide > 0 ? i - 1 : -1, i % _wide < _wide - 1 ? i + 1 : -1, i - _wide, i + _wide })
                {
                    if (next < 0 || next >= _free.Length || !_free[next] || steps[next] > 0) continue;
                    steps[next] = steps[i] + 1;
                    open.Enqueue(next);
                }
            }
            if (steps[start] == 0) return way;
            var all = new List<int> { start };
            for (int i = start; i != goal;)
            {
                foreach (int next in new[] { i % _wide > 0 ? i - 1 : -1, i % _wide < _wide - 1 ? i + 1 : -1, i - _wide, i + _wide })
                {
                    if (next < 0 || next >= _free.Length || steps[next] != steps[i] - 1) continue;
                    i = next;
                    break;
                }
                all.Add(i);
            }

            // Straight on wherever nothing stands between.
            for (int from = 0; from < all.Count - 1;)
            {
                int to = all.Count - 1;
                while (to > from + 1 && !IsClear(all[from], all[to])) to--;
                way.Add(Out(all[to] % _wide * Step, all[to] / _wide * Step));
                from = to;
            }
            return way;
        }

        private bool IsClear(int a, int b)
        {
            float x = a % _wide * Step, z = a / _wide * Step, wayX = b % _wide * Step - x, wayZ = b / _wide * Step - z, far = MathF.Sqrt(wayX * wayX + wayZ * wayZ);
            int parts = (int)(far / .06f) + 1;
            for (int i = 0; i <= parts; i++) if (!Free(x + wayX * i / parts, z + wayZ * i / parts)) return false;
            return true;
        }
    }
}
