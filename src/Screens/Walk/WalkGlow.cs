using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;

namespace Tycoon.Screens
{
    /// <summary>
    /// The light in a home: how much of it there is at every place, and where most of it comes from. Lamps, the sky in the windows, and what walls
    /// and furniture give back are followed once when somebody comes in. It takes a moment, so a page works it out in the background.
    /// </summary>
    public sealed class WalkGlow
    {
        /// <summary>The smallest size of a cell in meters, and how many cells there should be at most in a shop or an office.</summary>
        private const float Finest = .25f, Many = 26000;
        private const int Rays = 56, Rounds = 2;
        private static readonly Vector3 SkyLight = new Vector3(.34f, .42f, .58f), StreetLight = new Vector3(.16f, .15f, .15f);

        /// <summary>Places across, away from the street and up. The layers lie next to each other in the pictures.</summary>
        public readonly int Wide, Deep, Layers;

        /// <summary>From a place in meters to a cell.</summary>
        public float PerMeter => 1 / _cell;

        private readonly float _cell;

        /// <summary>Red, green, blue as the square root of a quarter of the light, and one more byte that is not used. Then the way it comes from, from -1 to 1.</summary>
        public readonly byte[] Light, Way;

        private readonly WalkHome _home;
        private readonly WalkHome.Block[] _blocks;
        private readonly int[] _order;
        private readonly List<Box> _boxes = new List<Box>();
        private readonly Box[] _all;
        private readonly Vector3[] _light;
        private readonly bool[] _solid;

        public WalkGlow(WalkHome home)
        {
            _home = home;
            _blocks = home.Blocks.ToArray();
            _order = new int[_blocks.Length];
            for (int i = 0; i < _order.Length; i++) _order[i] = i;
            _boxes.Add(default);
            if (_order.Length > 0) Sort(0, 0, _order.Length);
            _all = _order.Length > 0 ? _boxes.ToArray() : Array.Empty<Box>();
            // A large hall is open, and its light changes slowly from place to place. A home has walls that are close together.
            // Not MathF.Cbrt: a phone does not seem to have it, and doors stayed shut.
            _cell = home.Plan.Trade == WalkTrade.Home ? Finest : Finest * MathF.Max(1, MathF.Pow(home.Wide * home.Deep * home.High / (Finest * Finest * Finest) / Many, 1 / 3f));
            (Wide, Deep, Layers) = ((int)MathF.Ceiling(home.Wide / _cell) + 1, (int)MathF.Ceiling(home.Deep / _cell) + 1, (int)MathF.Ceiling(home.High / _cell) + 1);
            int count = Wide * Deep * Layers;
            (_light, _solid) = (new Vector3[count], new bool[count]);
            var direct = new Vector3[count];
            var ways = new Vector3[count];
            var ways2 = new Vector3[count];
            Parallel.For(0, count, i =>
            {
                Vector3 at = PlaceOf(i);
                _solid[i] = Inside(at);
                if (!_solid[i]) direct[i] = Direct(at, out ways[i]);
            });
            Array.Copy(direct, _light, count);
            Fill(_light);
            Vector3[] rays = Spread();
            var next = new Vector3[count];
            // What a ray meets stays the same in every round, so it is only looked for once: the cell it ends in and the block, or a window.
            var ends = new int[count * Rays];
            var what = new short[count * Rays];
            Parallel.For(0, count, i =>
            {
                if (_solid[i]) return;
                Vector3 at = PlaceOf(i);
                for (int ray = 0; ray < Rays; ray++) ends[i * Rays + ray] = End(at, rays[ray], out what[i * Rays + ray]);
            });
            for (int round = 0; round < Rounds; round++)
            {
                Parallel.For(0, count, i =>
                {
                    if (_solid[i]) return;
                    Vector3 sum = Vector3.Zero, way = Vector3.Zero;
                    for (int ray = 0; ray < Rays; ray++)
                    {
                        int block = what[i * Rays + ray];
                        Vector3 seen = (block < 0 ? Outside(rays[ray]) : _light[ends[i * Rays + ray]] * _blocks[block].Color * .9f) / Rays;
                        sum += seen;
                        way += rays[ray] * Weight(seen);
                    }
                    next[i] = direct[i] + sum;
                    ways2[i] = ways[i] + way;
                });
                Array.Copy(next, _light, count);
                Fill(_light);
            }
            for (int i = 0; i < count; i++) ways2[i] = _solid[i] ? Vector3.Zero : ways2[i] / MathF.Max(1e-4f, Weight(_light[i]));
            Fill(ways2);

            Light = new byte[4 * count];
            Way = new byte[4 * count];
            for (int i = 0; i < count; i++)
            {
                int x = i % Wide, z = i / Wide % Deep, layer = i / (Wide * Deep), to = 4 * (z * Wide * Layers + layer * Wide + x);
                static byte Byte(float value) => (byte)Math.Clamp((int)(value * 255 + .5f), 0, 255);
                static byte Root(float value) => Byte(MathF.Sqrt(MathF.Max(0, value) / 4));
                _light[i] *= MathF.Min(1, 3.9f / MathF.Max(1e-4f, MathF.Max(_light[i].X, MathF.Max(_light[i].Y, _light[i].Z)))); // Never brighter than a byte can say, and still in its own color.
                (Light[to], Light[to + 1], Light[to + 2], Light[to + 3]) = (Root(_light[i].X), Root(_light[i].Y), Root(_light[i].Z), 255);
                Vector3 way = ways2[i] * .5f + new Vector3(.5f);
                (Way[to], Way[to + 1], Way[to + 2], Way[to + 3]) = (Byte(way.X), Byte(way.Y), Byte(way.Z), 255);
            }
        }

        /// <summary>The light at a place, mixed from the cells around it.</summary>
        public Vector3 At(float x, float y, float z)
        {
            (x, y, z) = (Math.Clamp(x / _cell, 0, Wide - 1.01f), Math.Clamp(y / _cell, 0, Layers - 1.01f), Math.Clamp(z / _cell, 0, Deep - 1.01f));
            (int i, int j, int k) = ((int)x, (int)y, (int)z);
            Vector3 One(int a, int b, int c) => _light[((j + b) * Deep + k + c) * Wide + i + a];
            Vector3 Row(int b, int c) => Vector3.Lerp(One(0, b, c), One(1, b, c), x - i);
            return Vector3.Lerp(Vector3.Lerp(Row(0, 0), Row(0, 1), z - k), Vector3.Lerp(Row(1, 0), Row(1, 1), z - k), y - j);
        }

        private static float Weight(Vector3 light) => (light.X + light.Y + light.Z) / 3;

        private Vector3 PlaceOf(int i) => new Vector3(i % Wide, i / (Wide * Deep), i / Wide % Deep) * _cell;

        private bool Inside(Vector3 at)
        {
            if (at.X < .02f || at.Y < .02f || at.Z < .02f || at.X > _home.Wide - .02f || at.Y > _home.High - .02f || at.Z > _home.Deep - .02f) return true;
            foreach (WalkHome.Block one in _blocks) if (at.X > one.Low.X - .02f && at.X < one.High.X + .02f && at.Y > one.Low.Y - .02f && at.Y < one.High.Y + .02f && at.Z > one.Low.Z - .02f && at.Z < one.High.Z + .02f) return true;
            return false;
        }

        /// <summary>A way for each ray, evenly spread.</summary>
        private static Vector3[] Spread()
        {
            var ways = new Vector3[Rays];
            for (int i = 0; i < Rays; i++)
            {
                float y = 1 - 2 * (i + .5f) / Rays, flat = MathF.Sqrt(1 - y * y), angle = i * 2.39996323f;
                ways[i] = new Vector3(MathF.Cos(angle) * flat, y, MathF.Sin(angle) * flat);
            }
            return ways;
        }

        private Vector3 Direct(Vector3 at, out Vector3 way)
        {
            (Vector3 sum, Vector3 from) = (Vector3.Zero, Vector3.Zero);
            foreach ((Vector3 lamp, Vector3 strength) in _home.Lamps)
            {
                Vector3 to = lamp - at;
                float far2 = to.LengthSquared();
                if (far2 > 90) continue;
                float share = 0;
                foreach (Vector3 off in Edges) share += Meets(at, to + off, 1, out _) < 1 ? 0 : 1f / Edges.Length;
                if (share == 0) continue;
                Vector3 light = strength * (share * .62f / (far2 + .22f));
                sum += light;
                from += to / MathF.Sqrt(far2 + 1e-4f) * Weight(light);
            }
            way = from;
            return sum;
        }

        /// <summary>A lamp is not a point, so shadows are soft.</summary>
        private static readonly Vector3[] Edges = { new Vector3(.1f, 0, .04f), new Vector3(-.08f, .03f, .09f), new Vector3(-.03f, -.03f, -.11f) };

        /// <summary>
        /// A box around some of the blocks, so that a ray only looks at blocks near its way. It holds either a few blocks (from First, Count of
        /// them) or two smaller boxes (First and the one after it, Count is 0).
        /// </summary>
        private struct Box
        {
            public Vector3 Low, High;
            public int First, Count;
        }

        private void Sort(int box, int first, int count)
        {
            (Vector3 low, Vector3 high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            for (int i = first; i < first + count; i++) (low, high) = (Vector3.Min(low, _blocks[_order[i]].Low), Vector3.Max(high, _blocks[_order[i]].High));
            var made = new Box { Low = low - new Vector3(.001f), High = high + new Vector3(.001f), First = first, Count = count };
            if (count > 3)
            {
                Vector3 size = high - low;
                Func<WalkHome.Block, float> middle = size.X >= size.Y && size.X >= size.Z ? (Func<WalkHome.Block, float>)(one => one.Low.X + one.High.X) : size.Z >= size.Y ? (Func<WalkHome.Block, float>)(one => one.Low.Z + one.High.Z) : one => one.Low.Y + one.High.Y;
                Array.Sort(_order, first, count, Comparer<int>.Create((a, b) => middle(_blocks[a]) != middle(_blocks[b]) ? middle(_blocks[a]).CompareTo(middle(_blocks[b])) : a.CompareTo(b)));
                (made.First, made.Count) = (_boxes.Count, 0);
                _boxes.Add(default);
                _boxes.Add(default);
                Sort(made.First, first, count / 2);
                Sort(made.First + 1, first + count / 2, count - count / 2);
            }
            _boxes[box] = made;
        }

        /// <summary>Where a ray comes into a box, or the largest number if it goes past.</summary>
        private static float Into(in Vector3 low, in Vector3 high, in Vector3 from, in Vector3 per, out float leaves)
        {
            // Number by number, since a phone is slow with whole vectors here, and this is asked millions of times.
            float a = (low.X - from.X) * per.X, b = (high.X - from.X) * per.X, into = a < b ? a : b;
            leaves = a < b ? b : a;
            (a, b) = ((low.Y - from.Y) * per.Y, (high.Y - from.Y) * per.Y);
            float near = a < b ? a : b, far = a < b ? b : a;
            if (near > into) into = near;
            if (far < leaves) leaves = far;
            (a, b) = ((low.Z - from.Z) * per.Z, (high.Z - from.Z) * per.Z);
            (near, far) = a < b ? (a, b) : (b, a);
            if (near > into) into = near;
            if (far < leaves) leaves = far;
            return into > leaves ? float.MaxValue : into;
        }

        /// <summary>How far one gets along a way before something is there. What lies beyond the most does not count.</summary>
        private float Meets(in Vector3 from, in Vector3 way, float most, out int what)
        {
            float nearest = most;
            what = -1;
            if (_all.Length == 0) return nearest;
            var per = new Vector3(1 / Some(way.X), 1 / Some(way.Y), 1 / Some(way.Z));
            Span<int> open = stackalloc int[48];
            Span<float> begins = stackalloc float[48];
            int count = 0;
            begins[count++] = Into(_all[0].Low, _all[0].High, from, per, out float leaves);
            while (count > 0)
            {
                if (begins[--count] > nearest) continue;
                ref readonly Box box = ref _all[open[count]];
                if (box.Count == 0)
                {
                    // The nearer one is looked at first. Often the other one is then too far away.
                    float one = Into(_all[box.First].Low, _all[box.First].High, from, per, out leaves);
                    if (leaves < 0) one = float.MaxValue;
                    float two = Into(_all[box.First + 1].Low, _all[box.First + 1].High, from, per, out leaves);
                    if (leaves < 0) two = float.MaxValue;
                    int far = one > two ? 0 : 1;
                    if (MathF.Max(one, two) < float.MaxValue) (open[count], begins[count++]) = (box.First + far, MathF.Max(one, two));
                    if (MathF.Min(one, two) < float.MaxValue) (open[count], begins[count++]) = (box.First + 1 - far, MathF.Min(one, two));
                    continue;
                }
                for (int i = box.First; i < box.First + box.Count; i++)
                {
                    int at = _order[i];
                    ref readonly WalkHome.Block one = ref _blocks[at];
                    float into = Into(one.Low, one.High, from, per, out _);
                    if (into < .0001f || into > nearest || into == nearest && (what < 0 || at > what)) continue; // Of two in the same place the first one counts.
                    (nearest, what) = (into, at);
                }
            }
            return nearest;
        }

        private static float Some(float value) => MathF.Abs(value) < 1e-6f ? 1e-6f : value;

        /// <summary>The sky or the street, seen through a window.</summary>
        private static Vector3 Outside(Vector3 way) => way.Y > -.05f ? SkyLight * (way.Y > .1f ? 1.5f : 1) : StreetLight;

        /// <summary>The cell in front of whatever a ray meets, and which block that is. Less than 0 if it goes out through a window.</summary>
        private int End(Vector3 from, Vector3 way, out short block)
        {
            float far = Meets(from, way, float.MaxValue, out int what);
            block = (short)what;
            if (what < 0) return 0;
            Vector3 at = from + way * MathF.Max(0, far - .14f);
            int x = Math.Clamp((int)(at.X / _cell + .5f), 0, Wide - 1), y = Math.Clamp((int)(at.Y / _cell + .5f), 0, Layers - 1), z = Math.Clamp((int)(at.Z / _cell + .5f), 0, Deep - 1);
            return (y * Deep + z) * Wide + x;
        }

        /// <summary>Places inside of something get the light next to them, since the graphics chip mixes neighbors.</summary>
        private void Fill(Vector3[] light)
        {
            var known = new bool[light.Length];
            for (int i = 0; i < known.Length; i++) known[i] = !_solid[i];
            for (int round = 0; round < 3; round++)
            {
                var found = new List<(int, Vector3)>();
                for (int i = 0; i < light.Length; i++)
                {
                    if (known[i]) continue;
                    (int x, int z, int y) = (i % Wide, i / Wide % Deep, i / (Wide * Deep));
                    (Vector3 sum, int count) = (Vector3.Zero, 0);
                    void Add(bool may, int from)
                    {
                        if (!may || !known[from]) return;
                        sum += light[from];
                        count++;
                    }
                    Add(x > 0, i - 1);
                    Add(x + 1 < Wide, i + 1);
                    Add(z > 0, i - Wide);
                    Add(z + 1 < Deep, i + Wide);
                    Add(y > 0, i - Wide * Deep);
                    Add(y + 1 < Layers, i + Wide * Deep);
                    if (count > 0) found.Add((i, sum / count));
                }
                foreach ((int i, Vector3 value) in found) (light[i], known[i]) = (value, true);
            }
        }
    }
}
