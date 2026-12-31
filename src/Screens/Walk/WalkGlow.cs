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
        private const float Cell = .25f;
        private const int Rays = 56, Rounds = 2;
        private static readonly Vector3 SkyLight = new Vector3(.34f, .42f, .58f), StreetLight = new Vector3(.16f, .15f, .15f);

        /// <summary>Places across, away from the street and up. The layers lie next to each other in the pictures.</summary>
        public readonly int Wide, Deep, Layers;

        /// <summary>From a place in meters to a cell.</summary>
        public const float PerMeter = 1 / Cell;

        /// <summary>Red, green, blue as the square root of a quarter of the light, and one more byte that is not used. Then the way it comes from, from -1 to 1.</summary>
        public readonly byte[] Light, Way;

        private readonly WalkHome _home;
        private readonly WalkHome.Block[] _blocks;
        private readonly Vector3[] _light;
        private readonly bool[] _solid;

        public WalkGlow(WalkHome home)
        {
            _home = home;
            _blocks = home.Blocks.ToArray();
            (Wide, Deep, Layers) = ((int)MathF.Ceiling(home.Wide / Cell) + 1, (int)MathF.Ceiling(home.Deep / Cell) + 1, (int)MathF.Ceiling(home.High / Cell) + 1);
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
            for (int round = 0; round < Rounds; round++)
            {
                Parallel.For(0, count, i =>
                {
                    if (_solid[i]) return;
                    Vector3 at = PlaceOf(i), sum = Vector3.Zero, way = Vector3.Zero;
                    foreach (Vector3 ray in rays)
                    {
                        Vector3 seen = Seen(at, ray) / Rays;
                        sum += seen;
                        way += ray * Weight(seen);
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
            (x, y, z) = (Math.Clamp(x / Cell, 0, Wide - 1.01f), Math.Clamp(y / Cell, 0, Layers - 1.01f), Math.Clamp(z / Cell, 0, Deep - 1.01f));
            (int i, int j, int k) = ((int)x, (int)y, (int)z);
            Vector3 One(int a, int b, int c) => _light[((j + b) * Deep + k + c) * Wide + i + a];
            Vector3 Row(int b, int c) => Vector3.Lerp(One(0, b, c), One(1, b, c), x - i);
            return Vector3.Lerp(Vector3.Lerp(Row(0, 0), Row(0, 1), z - k), Vector3.Lerp(Row(1, 0), Row(1, 1), z - k), y - j);
        }

        private static float Weight(Vector3 light) => (light.X + light.Y + light.Z) / 3;

        private Vector3 PlaceOf(int i) => new Vector3(i % Wide, i / (Wide * Deep), i / Wide % Deep) * Cell;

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
                foreach (Vector3 off in Edges) share += Meets(at, to + off, out _) < 1 ? 0 : 1f / Edges.Length;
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

        /// <summary>How far one gets along a way before something is there, or more than 1 for all of it.</summary>
        private float Meets(Vector3 from, Vector3 way, out int what)
        {
            (float nearest, float ix, float iy, float iz) = (float.MaxValue, 1 / Some(way.X), 1 / Some(way.Y), 1 / Some(way.Z));
            what = -1;
            for (int i = 0; i < _blocks.Length; i++)
            {
                ref readonly WalkHome.Block one = ref _blocks[i];
                (float x0, float x1) = ((one.Low.X - from.X) * ix, (one.High.X - from.X) * ix);
                (float y0, float y1) = ((one.Low.Y - from.Y) * iy, (one.High.Y - from.Y) * iy);
                (float z0, float z1) = ((one.Low.Z - from.Z) * iz, (one.High.Z - from.Z) * iz);
                float into = MathF.Max(MathF.Max(MathF.Min(x0, x1), MathF.Min(y0, y1)), MathF.Min(z0, z1)), out_ = MathF.Min(MathF.Min(MathF.Max(x0, x1), MathF.Max(y0, y1)), MathF.Max(z0, z1));
                if (into > out_ || into < .0001f || into >= nearest) continue;
                (nearest, what) = (into, i);
            }
            return nearest;
        }

        private static float Some(float value) => MathF.Abs(value) < 1e-6f ? 1e-6f : value;

        /// <summary>What comes back along a ray: the sky or the street through a window, or whatever it meets, lit by the round before.</summary>
        private Vector3 Seen(Vector3 from, Vector3 way)
        {
            float far = Meets(from, way, out int what);
            if (what < 0) return way.Y > -.05f ? SkyLight * (way.Y > .1f ? 1.5f : 1) : StreetLight;
            Vector3 at = from + way * MathF.Max(0, far - .14f);
            int x = Math.Clamp((int)(at.X / Cell + .5f), 0, Wide - 1), y = Math.Clamp((int)(at.Y / Cell + .5f), 0, Layers - 1), z = Math.Clamp((int)(at.Z / Cell + .5f), 0, Deep - 1);
            return _light[(y * Deep + z) * Wide + x] * _blocks[what].Color * .9f;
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
