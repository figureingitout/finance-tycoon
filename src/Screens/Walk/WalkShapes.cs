using System;
using System.Collections.Generic;
using System.Numerics;

namespace Tycoon.Screens
{
    /// <summary>
    /// A small shape for a car, a person or a tree. x is to the right, y up and z forward, in meters. A color is as it looks on a page; its fourth
    /// number says what to do with it, see the constants.
    /// </summary>
    public sealed class WalkShape
    {
        /// <summary>For the fourth number of a color: painted as it is, painted in the color the thing got, glass, or shining by itself.</summary>
        public const float Plain = 0, Painted = 1, Glass = 2, Light = 3;

        public readonly List<Vector3> Places = new List<Vector3>(), Normals = new List<Vector3>();
        public readonly List<Vector4> Colors = new List<Vector4>();

        /// <summary>For leaves where they lie in the picture of leaves, for a person the number of the joint and of the color.</summary>
        public readonly List<Vector2> Spots = new List<Vector2>();
        public readonly List<int> Triangles = new List<int>();

        internal void Add(Vector3 place, Vector3 normal, Vector4 color, Vector2 spot)
        {
            Places.Add(place);
            Normals.Add(normal);
            Colors.Add(color);
            Spots.Add(spot);
        }

        internal void Quad(int a, int b, int c, int d) => Triangles.AddRange(new[] { a, b, c, a, c, d });
    }

    /// <summary>Makes the shapes of cars, people and trees. All of them are worked out here, so the app needs no files for them.</summary>
    public static class WalkShapes
    {
        private static Vector4 Color(uint color, float what = WalkShape.Plain) => new Vector4((color >> 16 & 255) / 255f, (color >> 8 & 255) / 255f, (color & 255) / 255f, what);

        /// <summary>Rings of corners with skin between them and closed ends. Smooth all around.</summary>
        private static void Skin(WalkShape shape, List<Vector3[]> rings, Vector4 color, Vector2 spot, Matrix4x4? at = null)
        {
            int first = shape.Places.Count, sides = rings[0].Length;
            var places = new List<Vector3>();
            foreach (Vector3[] ring in rings) places.AddRange(ring);
            Vector3 low = Vector3.Zero, high = Vector3.Zero;
            foreach (Vector3 one in rings[0]) low += one / sides;
            foreach (Vector3 one in rings[^1]) high += one / sides;
            places.Add(low);
            places.Add(high);
            var triangles = new List<int>();
            for (int ring = 0; ring + 1 < rings.Count; ring++)
            {
                for (int i = 0; i < sides; i++)
                {
                    int a = ring * sides + i, b = ring * sides + (i + 1) % sides;
                    triangles.AddRange(new[] { a, b, a + sides, b, b + sides, a + sides });
                }
            }
            for (int i = 0; i < sides; i++)
            {
                int last = (rings.Count - 1) * sides;
                triangles.AddRange(new[] { places.Count - 2, (i + 1) % sides, i, places.Count - 1, last + i, last + (i + 1) % sides });
            }

            // Every corner looks away from the middle of its shape, whichever way round the triangles were made.
            var normals = new Vector3[places.Count];
            Vector3 middle = Vector3.Zero;
            foreach (Vector3 one in places) middle += one / places.Count;
            float outward = 0;
            for (int i = 0; i < triangles.Count; i += 3)
            {
                Vector3 a = places[triangles[i]], normal = Vector3.Cross(places[triangles[i + 1]] - a, places[triangles[i + 2]] - a);
                outward += Vector3.Dot(normal, a - middle);
                for (int k = 0; k < 3; k++) normals[triangles[i + k]] += normal;
            }
            for (int i = 0; i < places.Count; i++)
            {
                Vector3 normal = normals[i] * MathF.Sign(outward);
                if (normal.LengthSquared() < 1e-20f) normal = Vector3.UnitY;
                if (at is Matrix4x4 move) shape.Add(Vector3.Transform(places[i], move), Vector3.Normalize(Vector3.TransformNormal(normal, move)), color, spot);
                else shape.Add(places[i], Vector3.Normalize(normal), color, spot);
            }
            foreach (int corner in triangles) shape.Triangles.Add(first + corner);
        }

        // ---- A car -----------------------------------------------------------------------------------------

        /// <summary>A car that drives towards z.</summary>
        public static WalkShape Car()
        {
            var car = new WalkShape();
            Vector4 paint = new Vector4(1, 1, 1, WalkShape.Painted);
            Hull(car, 28, 7, paint, new[,] { { -2.3f, .7f, .42f, .8f }, { -2.27f, .78f, .34f, .9f }, { -2.18f, .84f, .27f, .97f }, { -1.95f, .885f, .22f, 1f }, { -1.4f, .905f, .2f, 1.005f }, { -.6f, .91f, .2f, .98f }, { .3f, .91f, .2f, .96f }, { 1f, .905f, .2f, .94f }, { 1.6f, .89f, .21f, .89f }, { 1.98f, .86f, .23f, .83f }, { 2.18f, .81f, .26f, .77f }, { 2.27f, .74f, .32f, .7f }, { 2.3f, .66f, .38f, .62f } });
            Hull(car, 24, 6, Color(0x0a1016, WalkShape.Glass), new[,] { { -1.85f, .7f, .9f, .98f }, { -1.6f, .74f, .88f, 1.08f }, { -1.3f, .735f, .88f, 1.22f }, { -1f, .71f, .88f, 1.345f }, { -.7f, .69f, .88f, 1.41f }, { -.3f, .68f, .88f, 1.44f }, { .05f, .68f, .88f, 1.435f }, { .35f, .69f, .88f, 1.38f }, { .65f, .71f, .88f, 1.25f }, { .95f, .735f, .87f, 1.09f }, { 1.25f, .75f, .85f, .93f } });
            Hull(car, 20, 6, paint, new[,] { { -1f, .62f, 1.33f, 1.365f }, { -.7f, .645f, 1.36f, 1.43f }, { -.3f, .65f, 1.38f, 1.462f }, { .05f, .65f, 1.38f, 1.457f }, { .36f, .63f, 1.33f, 1.395f } });
            foreach (float z in new[] { -1.38f, 1.4f })
            {
                foreach (float x in new[] { -.76f, .76f })
                {
                    Wheel(car, x, z, .33f, .22f, 20, Color(0x08090a));
                    Wheel(car, x, z, .21f, .235f, 14, Color(0x8d9298));
                    if (z < 0) Box(car, new Vector3(x * .74f / .76f, .72f, -2.2f), new Vector3(.18f, .05f, .05f), Color(0xa01512, WalkShape.Light));
                    else Box(car, new Vector3(x * .72f / .76f, .62f, 2.17f), new Vector3(.16f, .05f, .06f), Color(0xffe6bd, WalkShape.Light));
                }
            }
            return car;
        }

        /// <summary>A body from cross sections: how far along, half its width, its lower and its upper edge.</summary>
        private static void Hull(WalkShape shape, int sides, float square, Vector4 color, float[,] sections)
        {
            var rings = new List<Vector3[]>();
            for (int s = 0; s < sections.GetLength(0); s++)
            {
                var ring = new Vector3[sides];
                float half = sections[s, 1], low = sections[s, 2], high = sections[s, 3];
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * 2 * MathF.PI / sides, across = MathF.Cos(angle), up = MathF.Sin(angle);
                    ring[i] = new Vector3(MathF.Sign(across) * MathF.Pow(MathF.Abs(across), 2 / square) * half, (low + high) / 2 + MathF.Sign(up) * MathF.Pow(MathF.Abs(up), 2 / square) * (high - low) / 2, sections[s, 0]);
                }
                rings.Add(ring);
            }
            Skin(shape, rings, color, default);
        }

        private static void Wheel(WalkShape shape, float x, float z, float radius, float thick, int sides, Vector4 color, float high = .33f)
        {
            int first = shape.Places.Count;
            for (int end = -1; end <= 1; end += 2)
            {
                // The tread and the side have their own corners, so the edge stays sharp.
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * 2 * MathF.PI / sides;
                    var way = new Vector3(0, MathF.Cos(angle), MathF.Sin(angle));
                    Vector3 place = new Vector3(x + end * thick / 2, high, z) + way * radius;
                    shape.Add(place, way, color, default);
                    shape.Add(place, new Vector3(end, 0, 0), color, default);
                }
            }
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                shape.Quad(first + 2 * i, first + 2 * next, first + 2 * (sides + next), first + 2 * (sides + i));
                if (i == 0 || next == 0) continue;
                for (int end = 0; end < 2; end++) shape.Triangles.AddRange(new[] { first + 2 * end * sides + 1, first + 2 * (end * sides + i) + 1, first + 2 * (end * sides + next) + 1 });
            }
        }

        private static void Box(WalkShape shape, Vector3 middle, Vector3 half, Vector4 color)
        {
            foreach (Vector3 way in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ })
            {
                Vector3 side = MathF.Abs(way.Y) > 0.5f ? Vector3.UnitX : Vector3.UnitY, other = Vector3.Cross(way, side);
                int first = shape.Places.Count;
                foreach ((int u, int v) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }) shape.Add(middle + (way + side * u + other * v) * half, way, color, default);
                shape.Quad(first, first + 1, first + 2, first + 3);
            }
        }

        // ---- What the player owns --------------------------------------------------------------------------

        /// <summary>Something one can drive, towards z. The bodies follow the same tables as the pictures of these cars, see art/fancy.py.</summary>
        public static WalkShape Ride(WalkRideKind kind)
        {
            var ride = new WalkShape();
            switch (kind)
            {
                case WalkRideKind.Supercar:
                    Coach(ride, new[,] { { -2.22f, 0.8f, 0.32f, 0.82f }, { -2.05f, 0.95f, 0.2f, 0.92f }, { -1.45f, 1f, 0.13f, 0.97f }, { -0.7f, 0.95f, 0.12f, 0.86f }, { 0.1f, 0.92f, 0.12f, 0.74f }, { 0.9f, 0.96f, 0.12f, 0.79f }, { 1.35f, 0.99f, 0.12f, 0.83f }, { 1.8f, 0.94f, 0.13f, 0.68f }, { 2.1f, 0.8f, 0.15f, 0.47f }, { 2.24f, 0.6f, 0.19f, 0.34f } },
                        new[,] { { -1.75f, 0.5f, 0.72f, 0.9f }, { -1.1f, 0.68f, 0.7f, 1.03f }, { -0.45f, 0.71f, 0.66f, 1.14f }, { 0.15f, 0.7f, 0.62f, 1.11f }, { 0.75f, 0.66f, 0.6f, 0.9f }, { 1.2f, 0.55f, 0.56f, 0.68f } }, -1.38f, 1.32f, 0.35f, 1f, 0x8d939b, 0.57f, 0.74f, 2.0f);
                    break;
                case WalkRideKind.Sports:
                    Coach(ride, new[,] { { -2.05f, 0.7f, 0.34f, 0.84f }, { -1.9f, 0.86f, 0.22f, 0.92f }, { -1.4f, 0.93f, 0.17f, 0.94f }, { -0.6f, 0.9f, 0.16f, 0.86f }, { 0.3f, 0.88f, 0.16f, 0.83f }, { 1f, 0.92f, 0.16f, 0.84f }, { 1.45f, 0.92f, 0.17f, 0.81f }, { 1.9f, 0.8f, 0.18f, 0.64f }, { 2.1f, 0.57f, 0.24f, 0.48f } },
                        new[,] { { -1.55f, 0.55f, 0.8f, 0.92f }, { -1f, 0.68f, 0.78f, 1.14f }, { -0.45f, 0.72f, 0.76f, 1.25f }, { 0.05f, 0.71f, 0.74f, 1.24f }, { 0.6f, 0.67f, 0.72f, 1.02f }, { 0.95f, 0.58f, 0.7f, 0.82f } }, -1.28f, 1.3f, 0.335f, 0.93f, 0xc4c8cd, 0.6f, 0.76f, 1.93f);
                    break;
                case WalkRideKind.Sedan:
                    Coach(ride, new[,] { { -2.62f, 0.74f, 0.42f, 0.98f }, { -2.45f, 0.9f, 0.28f, 1.06f }, { -1.7f, 0.96f, 0.2f, 1.06f }, { -0.6f, 0.95f, 0.19f, 1.02f }, { 0.6f, 0.95f, 0.19f, 1f }, { 1.5f, 0.96f, 0.2f, 1f }, { 2.1f, 0.93f, 0.22f, 0.97f }, { 2.45f, 0.84f, 0.25f, 0.88f }, { 2.58f, 0.7f, 0.32f, 0.76f } },
                        new[,] { { -2f, 0.62f, 0.98f, 1.1f }, { -1.35f, 0.74f, 0.96f, 1.4f }, { -0.5f, 0.77f, 0.94f, 1.52f }, { 0.2f, 0.76f, 0.92f, 1.5f }, { 0.85f, 0.72f, 0.9f, 1.24f }, { 1.25f, 0.64f, 0.88f, 1f } }, -1.62f, 1.74f, 0.37f, 0.94f, 0xc9cdd3, 0.72f, 0.88f, 2.44f);
                    break;
                case WalkRideKind.Classic:
                    Coach(ride, new[,] { { -2f, 0.4f, 0.52f, 0.74f }, { -1.85f, 0.66f, 0.36f, 0.88f }, { -1.3f, 0.86f, 0.24f, 0.98f }, { -0.6f, 0.84f, 0.2f, 0.88f }, { 0.1f, 0.8f, 0.19f, 0.84f }, { 0.8f, 0.84f, 0.2f, 0.88f }, { 1.35f, 0.88f, 0.22f, 0.9f }, { 1.85f, 0.74f, 0.28f, 0.78f }, { 2.15f, 0.46f, 0.38f, 0.64f } },
                        new[,] { { -1.35f, 0.42f, 0.84f, 0.94f }, { -0.95f, 0.6f, 0.82f, 1.12f }, { -0.45f, 0.64f, 0.8f, 1.2f }, { -0.05f, 0.62f, 0.78f, 1.1f }, { 0.25f, 0.54f, 0.76f, 0.9f } }, -1.22f, 1.32f, 0.345f, 0.86f, 0xd8dade, 0.62f, 0.72f, 1.9f);
                    break;
                default:
                    Motorcycle(ride);
                    break;
            }
            return ride;
        }

        private static readonly Vector4 InPaint = new Vector4(1, 1, 1, WalkShape.Painted);

        private static void Coach(WalkShape car, float[,] body, float[,] glass, float back, float front, float radius, float wide, uint rim, float lamps, float tail, float nose)
        {
            Loft(car, body, 32, 34, 3.1f, 4.5f, InPaint);
            Loft(car, glass, 28, 22, 2.8f, 2.8f, Color(0x05080c, WalkShape.Glass));

            // The roof is a thin shell over the glass.
            int rows = glass.GetLength(0) - 2;
            var roof = new float[rows, 4];
            for (int i = 0; i < rows; i++)
            {
                (float low, float high) = (glass[i + 1, 2], glass[i + 1, 3]);
                (roof[i, 0], roof[i, 1], roof[i, 2], roof[i, 3]) = (glass[i + 1, 0], glass[i + 1, 1] * 1.004f, low + (high - low) * .72f, high + .016f);
            }
            Loft(car, roof, 28, 16, 2.8f, 2.8f, InPaint);
            foreach (int side in new[] { -1, 1 })
            {
                foreach (float z in new[] { back, front })
                {
                    float outer = side * wide;
                    Wheel(car, outer - side * .035f, z, radius * 1.1f, .06f, 26, Color(0x050506), radius); // The dark arch over it.
                    Wheel(car, outer - side * .12f, z, radius, .27f, 26, Color(0x101113), radius);
                    Wheel(car, outer - side * .115f, z, radius * .72f, .27f, 22, Color(rim), radius);
                    Wheel(car, outer - side * .111f, z, radius * .6f, .27f, 22, Color(0x2a2c30), radius);
                    for (int spoke = 0; spoke < 5; spoke++)
                    {
                        float angle = spoke * 2 * MathF.PI / 5;
                        var way = new Vector3(0, MathF.Cos(angle), MathF.Sin(angle));
                        var hub = new Vector3(outer + side * .026f, radius, z);
                        Tube(car, hub, hub + way * radius * .66f, .024f, 6, Color(rim));
                    }
                }
                float ahead = nose - .08f, behind = body[0, 0] + .07f;
                Box(car, new Vector3(side * Ease(body, 1, ahead) * .74f, lamps, ahead), new Vector3(.12f, .022f, .13f), Color(0xeaf3ff, WalkShape.Light));
                Box(car, new Vector3(side * Ease(body, 1, behind) * .62f, tail, behind), new Vector3(Ease(body, 1, behind) * .24f, .02f, .08f), Color(0xb01712, WalkShape.Light));
                float mirror = glass[glass.GetLength(0) - 1, 0] - .5f;
                Loft(car, new[,] { { -.07f, .02f, -.02f, .02f }, { 0f, .09f, -.06f, .06f }, { .09f, .07f, -.05f, .05f }, { .13f, .01f, -.01f, .01f } }, 12, 8, 2.6f, 2.6f, InPaint, new Vector3(side * wide * .98f, lamps + .3f, mirror));
            }
            int end = body.GetLength(0) - 1;
            Box(car, new Vector3(0, body[end, 2] + (body[end, 3] - body[end, 2]) * .3f, body[end, 0] - .05f), new Vector3(body[end, 1] * .62f, .035f, .06f), Color(0x0b0c0e));
        }

        private static void Motorcycle(WalkShape bike)
        {
            const float back = -.72f, front = .76f, radius = .32f;
            Vector4 black = Color(0x101113), steel = Color(0xb9bdc3), dark = Color(0x2a2c30);
            foreach (float z in new[] { back, front })
            {
                float thick = z < 0 ? .18f : .12f;
                Wheel(bike, 0, z, radius, thick, 28, black, radius);
                Wheel(bike, 0, z, radius * .74f, thick + .012f, 24, dark, radius);
                foreach (int side in new[] { -1, 1 })
                {
                    Wheel(bike, side * (thick / 2 + .01f), z, .13f, .014f, 20, steel, radius);
                    for (int spoke = 0; spoke < 5; spoke++)
                    {
                        float angle = spoke * 2 * MathF.PI / 5;
                        var hub = new Vector3(side * (thick / 2 + .008f), radius, z);
                        Tube(bike, hub, hub + new Vector3(0, MathF.Cos(angle), MathF.Sin(angle)) * radius * .74f, .016f, 6, steel);
                    }
                    if (z < 0) Tube(bike, new Vector3(side * .13f, radius, z), new Vector3(side * .11f, .42f, -.1f), .028f, 8, dark);
                    else Tube(bike, new Vector3(side * .1f, radius, z), new Vector3(side * .1f, .93f, .46f), .024f, 8, steel);
                }
            }
            Loft(bike, new[,] { { -.42f, .09f, .62f, .74f }, { -.2f, .13f, .6f, .84f }, { .1f, .165f, .6f, .93f }, { .34f, .14f, .66f, .92f }, { .47f, .06f, .74f, .86f } }, 22, 16, 2.4f, 2.4f, InPaint); // The tank.
            Loft(bike, new[,] { { -1.02f, .05f, .8f, .88f }, { -.85f, .1f, .74f, .88f }, { -.55f, .14f, .68f, .8f }, { -.25f, .13f, .68f, .79f }, { -.1f, .08f, .7f, .78f } }, 18, 14, 2.8f, 2.8f, Color(0x1b1512)); // The seat.
            Loft(bike, new[,] { { -1.06f, .03f, .74f, .8f }, { -.9f, .1f, .64f, .77f }, { -.55f, .13f, .56f, .7f }, { -.3f, .1f, .56f, .68f } }, 18, 12, 2.6f, 2.6f, InPaint);
            Loft(bike, new[,] { { -.36f, .13f, .24f, .56f }, { -.2f, .19f, .2f, .6f }, { .16f, .19f, .2f, .6f }, { .34f, .11f, .28f, .56f } }, 20, 12, 5, 5, dark); // The engine.
            for (int fin = 0; fin < 5; fin++) Box(bike, new Vector3(0, .38f + fin * .045f, .02f), new Vector3(.215f, .009f, .17f), steel);
            Tube(bike, new Vector3(.17f, .3f, .25f), new Vector3(.2f, .24f, -.25f), .032f, 10, steel);
            Tube(bike, new Vector3(.2f, .24f, -.22f), new Vector3(.23f, .36f, -.98f), .05f, 12, steel);
            Tube(bike, new Vector3(-.36f, 1.03f, .3f), new Vector3(-.1f, .98f, .44f), .016f, 8, steel);
            Tube(bike, new Vector3(.36f, 1.03f, .3f), new Vector3(.1f, .98f, .44f), .016f, 8, steel);
            Tube(bike, new Vector3(-.11f, .98f, .44f), new Vector3(.11f, .98f, .44f), .018f, 8, steel);
            foreach (int side in new[] { -1, 1 }) Tube(bike, new Vector3(side * .4f, 1.035f, .27f), new Vector3(side * .28f, 1.02f, .335f), .021f, 8, black);
            Loft(bike, new[,] { { .44f, .04f, .8f, .88f }, { .52f, .085f, .755f, .925f }, { .6f, .09f, .75f, .93f } }, 18, 8, 2, 2, black);
            Loft(bike, new[,] { { .6f, .08f, .76f, .92f }, { .625f, .05f, .79f, .89f } }, 18, 3, 2, 2, Color(0xfff1d0, WalkShape.Light));
            Box(bike, new Vector3(0, .77f, -1.05f), new Vector3(.06f, .022f, .02f), Color(0xb01712, WalkShape.Light));
        }

        /// <summary>A smooth body along z. The table has rows of how far along, half the width, the lower and the upper edge. A higher number makes it boxier.</summary>
        private static void Loft(WalkShape shape, float[,] table, int sides, int steps, float above, float below, Vector4 color, Vector3 at = default)
        {
            var rings = new List<Vector3[]>();
            int rows = table.GetLength(0);
            for (int step = 0; step <= steps; step++)
            {
                float along = table[0, 0] + (table[rows - 1, 0] - table[0, 0]) * (.5f - .5f * MathF.Cos(MathF.PI * step / steps));
                float half = Ease(table, 1, along), low = Ease(table, 2, along), high = Ease(table, 3, along);
                var ring = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * 2 * MathF.PI / sides, across = MathF.Cos(angle), up = MathF.Sin(angle), power = 2 / (up < 0 ? below : above);
                    ring[i] = at + new Vector3(MathF.Sign(across) * MathF.Pow(MathF.Abs(across), power) * half, (low + high) / 2 + MathF.Sign(up) * MathF.Pow(MathF.Abs(up), power) * (high - low) / 2, along);
                }
                rings.Add(ring);
            }
            Skin(shape, rings, color, default);
        }

        /// <summary>A smooth way through the points of a table, which never goes beyond them.</summary>
        private static float Ease(float[,] table, int column, float x)
        {
            int rows = table.GetLength(0);
            if (x <= table[0, 0]) return table[0, column];
            if (x >= table[rows - 1, 0]) return table[rows - 1, column];
            int i = 0;
            while (table[i + 1, 0] <= x) i++;
            float Rise(int k) => (table[k + 1, column] - table[k, column]) / (table[k + 1, 0] - table[k, 0]);
            float Slope(int k)
            {
                if (k == 0) return Rise(0);
                if (k == rows - 1) return Rise(rows - 2);
                (float a, float b) = (Rise(k - 1), Rise(k));
                return a * b <= 0 ? 0 : 2 * a * b / (a + b);
            }
            float wide = table[i + 1, 0] - table[i, 0], t = (x - table[i, 0]) / wide, t2 = t * t, t3 = t2 * t;
            return table[i, column] * (2 * t3 - 3 * t2 + 1) + wide * Slope(i) * (t3 - 2 * t2 + t) + table[i + 1, column] * (3 * t2 - 2 * t3) + wide * Slope(i + 1) * (t3 - t2);
        }

        private static void Tube(WalkShape shape, Vector3 from, Vector3 to, float radius, int sides, Vector4 color)
        {
            Vector3 way = Vector3.Normalize(to - from), side = Vector3.Normalize(Vector3.Cross(way, MathF.Abs(way.Y) > .9f ? Vector3.UnitX : Vector3.UnitY)), other = Vector3.Cross(way, side);
            var rings = new List<Vector3[]>();
            foreach (Vector3 end in new[] { from, to })
            {
                var ring = new Vector3[sides];
                for (int i = 0; i < sides; i++) ring[i] = end + (side * MathF.Cos(i * 2 * MathF.PI / sides) + other * MathF.Sin(i * 2 * MathF.PI / sides)) * radius;
                rings.Add(ring);
            }
            Skin(shape, rings, color, default);
        }

        // ---- A person --------------------------------------------------------------------------------------

        private const int SkinColor = 0, Hair = 1, Coat = 2, Trousers = 3, Shoes = 4, Shirt = 5;

        /// <summary>A person who looks towards z. Everything hangs from a joint at height 0, and its spot says from which and in which color.</summary>
        public static WalkShape Person()
        {
            var one = new WalkShape();
            const int trunk = (int)WalkJoint.Trunk;
            Rings(one, trunk, Coat, 18, new[,] { { .545f, .05f, .055f, .005f }, { .5f, .07f, .065f, 0 }, { .475f, .15f, .085f, -.005f }, { .43f, .2f, .105f, -.005f }, { .33f, .205f, .122f, .005f }, { .18f, .185f, .12f, .01f }, { .05f, .17f, .115f, .005f }, { -.08f, .185f, .125f, 0 }, { -.22f, .195f, .132f, 0 }, { -.3f, .197f, .134f, 0 } });
            Rings(one, trunk, Shirt, 10, new[,] { { .555f, .058f, .062f, .006f }, { .44f, .06f, .05f, .062f } });
            Rings(one, trunk, SkinColor, 10, new[,] { { .63f, .05f, .055f, .01f }, { .52f, .056f, .06f, 0 } });
            Rings(one, trunk, SkinColor, 16, new[,] { { .875f, .02f, .025f, 0 }, { .865f, .055f, .07f, 0 }, { .835f, .076f, .094f, .002f }, { .785f, .083f, .104f, .006f }, { .735f, .08f, .104f, .01f }, { .69f, .072f, .096f, .018f }, { .655f, .058f, .08f, .03f }, { .632f, .036f, .05f, .036f } });
            Rings(one, trunk, SkinColor, 8, new[,] { { .775f, .008f, .012f, .108f }, { .735f, .016f, .02f, .12f }, { .725f, .012f, .012f, .116f } });
            Rings(one, trunk, Hair, 16, new[,] { { .895f, .03f, .035f, -.006f }, { .882f, .066f, .08f, -.008f }, { .845f, .087f, .103f, -.01f }, { .8f, .092f, .1f, -.02f }, { .75f, .089f, .082f, -.036f }, { .71f, .078f, .066f, -.046f }, { .69f, .06f, .05f, -.046f } });
            foreach (int side in new[] { 0, 4 })
            {
                int thigh = side + (int)WalkJoint.LeftThigh, shin = side + (int)WalkJoint.LeftShin, upper = side + (int)WalkJoint.LeftUpper, fore = side + (int)WalkJoint.LeftFore;
                Rings(one, upper, Coat, 10, new[,] { { .03f, .035f, .035f, 0 }, { 0, .056f, .058f, 0 }, { -.12f, .053f, .056f, 0 }, { -.29f, .045f, .048f, 0 } });
                Rings(one, fore, Coat, 10, new[,] { { .02f, .044f, .046f, 0 }, { -.12f, .042f, .044f, 0 }, { -.25f, .037f, .04f, 0 }, { -.26f, .03f, .032f, 0 } });
                Rings(one, fore, SkinColor, 8, new[,] { { -.25f, .022f, .028f, 0 }, { -.3f, .024f, .04f, .004f }, { -.36f, .02f, .036f, .01f }, { -.41f, .013f, .024f, .014f } });
                Rings(one, thigh, Trousers, 12, new[,] { { .06f, .07f, .085f, 0 }, { -.05f, .088f, .098f, 0 }, { -.25f, .074f, .082f, 0 }, { -.44f, .06f, .066f, 0 } });
                Rings(one, shin, Trousers, 12, new[,] { { .03f, .058f, .062f, 0 }, { -.12f, .058f, .064f, -.008f }, { -.3f, .05f, .056f, -.004f }, { -.42f, .052f, .06f, 0 } });
                Rings(one, shin, Shoes, 12, new[,] { { -.38f, .042f, .05f, 0 }, { -.42f, .046f, .1f, .04f }, { -.455f, .048f, .135f, .06f }, { -.475f, .048f, .138f, .062f } });
            }
            return one;
        }

        /// <summary>A rounded limb from top to bottom: height, half its width, half its depth, how far forward.</summary>
        private static void Rings(WalkShape shape, int joint, int color, int sides, float[,] list)
        {
            var rings = new List<Vector3[]>();
            for (int r = 0; r < list.GetLength(0); r++)
            {
                var ring = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * 2 * MathF.PI / sides;
                    ring[i] = new Vector3(MathF.Cos(angle) * list[r, 1], list[r, 0], MathF.Sin(angle) * list[r, 2] + list[r, 3]);
                }
                rings.Add(ring);
            }
            Skin(shape, rings, new Vector4(1, 1, 1, WalkShape.Painted), new Vector2(joint, color));
        }

        // ---- Trees -----------------------------------------------------------------------------------------

        public const int Trees = 3;

        /// <summary>The trunk and the branches of a tree.</summary>
        public static WalkShape Trunk()
        {
            var tree = new WalkShape();
            static List<Vector3[]> Round(float low, float high, float length, int sides)
            {
                var rings = new List<Vector3[]>();
                foreach ((float radius, float y) in new[] { (low, 0f), (high, length) })
                {
                    var ring = new Vector3[sides];
                    for (int i = 0; i < sides; i++) ring[i] = new Vector3(MathF.Cos(i * 2 * MathF.PI / sides) * radius, y, MathF.Sin(i * 2 * MathF.PI / sides) * radius);
                    rings.Add(ring);
                }
                return rings;
            }
            Skin(tree, Round(.17f, .1f, 3.2f, 9), Color(0x4a3a2d), default);
            for (int i = 0; i < 4; i++) Skin(tree, Round(.085f, .035f, 1.9f, 6), Color(0x4a3a2d), default, Matrix4x4.CreateRotationZ(.55f) * Matrix4x4.CreateRotationY(i * 1.7f) * Matrix4x4.CreateTranslation(0, 2.5f + i * .16f, 0));
            return tree;
        }

        /// <summary>The leaves of one kind of tree: small flat pieces, each with a picture of many leaves.</summary>
        public static WalkShape Crown(int kind)
        {
            var luck = new WalkLuck((uint)(77 * (kind + 1)));
            var crown = new WalkShape();
            for (int blob = 0; blob < 9; blob++)
            {
                var middle = new Vector3((luck.Next() - .5f) * 2.1f, 3.3f + luck.Next() * 2.1f, (luck.Next() - .5f) * 2.1f);
                float radius = 1.05f + luck.Next() * .55f;
                for (int i = 0; i < 15; i++)
                {
                    Vector3 place = middle + Vector3.Normalize(new Vector3(luck.Next() - .5f, luck.Next() - .42f, luck.Next() - .5f)) * radius * (.55f + luck.Next() * .4f), shade = Vector3.Normalize(place - new Vector3(0, 3.7f, 0));
                    Quaternion turn = Quaternion.CreateFromYawPitchRoll(luck.Next() * 6, luck.Next() * 6, luck.Next() * 6);
                    float half = .5f + luck.Next() * .28f;
                    int first = crown.Places.Count;
                    foreach ((int u, int v) in new[] { (0, 0), (1, 0), (1, 1), (0, 1) }) crown.Add(place + Vector3.Transform(new Vector3((u * 2 - 1) * half, (v * 2 - 1) * half, 0), turn), shade, Color(0x93b064), new Vector2(u, v));
                    crown.Quad(first, first + 1, first + 2, first + 3);
                }
            }
            return crown;
        }

        /// <summary>A picture of many leaves: how light and how solid each of its dots is, in turn, from the bottom left.</summary>
        public static byte[] Leaves(int side)
        {
            var luck = new WalkLuck(5);
            var dots = new byte[2 * side * side];
            for (int i = 0; i < side * side; i++) dots[2 * i] = 170;
            float scale = side / 256f;
            for (int leaf = 0; leaf < 620; leaf++)
            {
                float angle = luck.Next() * 2 * MathF.PI, far = MathF.Sqrt(luck.Next()) * 104 * scale, x = side / 2f + MathF.Cos(angle) * far, y = side / 2f + MathF.Sin(angle) * far, lies = luck.Next() * 2 * MathF.PI;
                byte light = (byte)(120 + luck.Below(110));
                (float along, float across) = (MathF.Cos(lies), MathF.Sin(lies));
                int reach = (int)(9 * scale) + 1;
                for (int row = Math.Max(0, (int)y - reach); row <= Math.Min(side - 1, (int)y + reach); row++)
                {
                    for (int column = Math.Max(0, (int)x - reach); column <= Math.Min(side - 1, (int)x + reach); column++)
                    {
                        float u = ((column + .5f - x) * along + (row + .5f - y) * across) / (8 * scale), v = ((row + .5f - y) * along - (column + .5f - x) * across) / (3 * scale);
                        if (u * u + MathF.Abs(v) > 1) continue;
                        dots[2 * (row * side + column)] = light;
                        dots[2 * (row * side + column) + 1] = 255;
                    }
                }
            }
            return dots;
        }

        /// <summary>Soft spots that repeat without a seam, and beside them plain noise. Everything rough, dirty or cloudy is made from it.</summary>
        public static byte[] Spots(int side)
        {
            var luck = new WalkLuck(11);
            var layers = new List<(int Cells, float[] Grid)>();
            foreach (int cells in new[] { 8, 16, 32, 64, 128 })
            {
                var grid = new float[cells * cells];
                for (int i = 0; i < grid.Length; i++) grid[i] = luck.Next();
                layers.Add((cells, grid));
            }
            var dots = new byte[2 * side * side];
            for (int y = 0; y < side; y++)
            {
                for (int x = 0; x < side; x++)
                {
                    float sum = 0, part = .5f;
                    foreach ((int cells, float[] grid) in layers)
                    {
                        float u = (float)x / side * cells, v = (float)y / side * cells;
                        int i = (int)u, j = (int)v;
                        (float a, float b) = (u - i, v - j);
                        (a, b) = (a * a * (3 - 2 * a), b * b * (3 - 2 * b));
                        float At(int p, int q) => grid[q % cells * cells + p % cells];
                        sum += part * ((At(i, j) * (1 - a) + At(i + 1, j) * a) * (1 - b) + (At(i, j + 1) * (1 - a) + At(i + 1, j + 1) * a) * b);
                        part /= 2;
                    }
                    dots[2 * (y * side + x)] = (byte)Math.Min(255, (int)(sum * 260));
                    dots[2 * (y * side + x) + 1] = (byte)luck.Below(256);
                }
            }
            return dots;
        }
    }
}
