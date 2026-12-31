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

        /// <summary>
        /// The body and the windows of a car. The gaps around the doors, the lamps, the grille and the frames of the windows are painted onto them, so
        /// these corners say where they are instead of a color: how far out from -1 to 1, how far over the lamps, and how far from the nose (more than 0)
        /// or the tail (less than 0). Their spot is how far they are in front of the rear axle, and how high. A tenth of the distance between the axles is added.
        /// </summary>
        public const float Body = 4, Panes = 5;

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

        /// <summary>Kinds of cars of other people: a sedan, a high one and a short one.</summary>
        public const int Cars = 3;

        /// <summary>A car that drives towards z.</summary>
        /// <param name="isNear">With all of the details, for those one could touch.</param>
        public static WalkShape Car(int kind, bool isNear)
        {
            var car = new WalkShape();
            switch (kind)
            {
                case 0:
                    Coach(car, new[,] { { -2.3f, .72f, .4f, .92f }, { -2.15f, .85f, .26f, 1f }, { -1.5f, .9f, .2f, 1.01f }, { -.5f, .9f, .18f, .98f }, { .5f, .9f, .18f, .96f }, { 1.4f, .9f, .19f, .93f }, { 1.95f, .87f, .2f, .86f }, { 2.22f, .78f, .23f, .77f }, { 2.33f, .64f, .3f, .66f } },
                        new[,] { { -1.85f, .58f, .9f, 1f }, { -1.2f, .7f, .88f, 1.3f }, { -.45f, .72f, .87f, 1.44f }, { .15f, .71f, .86f, 1.42f }, { .8f, .67f, .85f, 1.15f }, { 1.2f, .6f, .84f, .93f } }, -1.38f, 1.4f, .33f, .89f, 0x9ba0a6, .62f, .78f, isNear);
                    break;
                case 1:
                    Coach(car, new[,] { { -2.28f, .76f, .45f, 1.02f }, { -2.15f, .88f, .3f, 1.1f }, { -1.5f, .92f, .24f, 1.12f }, { 0, .92f, .23f, 1.1f }, { 1.4f, .92f, .24f, 1.08f }, { 2f, .89f, .26f, 1.02f }, { 2.22f, .8f, .3f, .92f }, { 2.3f, .7f, .36f, .8f } },
                        new[,] { { -2.1f, .66f, 1f, 1.12f }, { -1.8f, .72f, 1f, 1.55f }, { -.8f, .76f, .98f, 1.72f }, { .2f, .74f, .97f, 1.68f }, { .85f, .7f, .96f, 1.35f }, { 1.25f, .62f, .94f, 1.06f } }, -1.36f, 1.4f, .37f, .92f, 0x6d7177, .76f, .9f, isNear);
                    break;
                default:
                    Coach(car, new[,] { { -2.02f, .72f, .4f, .95f }, { -1.88f, .84f, .26f, 1.02f }, { -1.3f, .88f, .2f, 1.02f }, { 0, .88f, .19f, .98f }, { 1.2f, .88f, .2f, .94f }, { 1.75f, .84f, .22f, .86f }, { 1.98f, .74f, .27f, .74f }, { 2.05f, .62f, .32f, .64f } },
                        new[,] { { -1.85f, .6f, .94f, 1.08f }, { -1.5f, .68f, .92f, 1.38f }, { -.6f, .72f, .9f, 1.49f }, { .1f, .71f, .88f, 1.45f }, { .75f, .67f, .86f, 1.15f }, { 1.15f, .6f, .85f, .94f } }, -1.25f, 1.3f, .32f, .87f, 0xb4b8bd, .6f, .82f, isNear);
                    break;
            }
            return car;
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
                        new[,] { { -1.75f, 0.5f, 0.72f, 0.9f }, { -1.1f, 0.68f, 0.7f, 1.03f }, { -0.45f, 0.71f, 0.66f, 1.14f }, { 0.15f, 0.7f, 0.62f, 1.11f }, { 0.75f, 0.66f, 0.6f, 0.9f }, { 1.2f, 0.55f, 0.56f, 0.68f } }, -1.38f, 1.32f, 0.35f, 1f, 0x8d939b, 0.57f, 0.74f, true);
                    break;
                case WalkRideKind.Sports:
                    Coach(ride, new[,] { { -2.05f, 0.7f, 0.34f, 0.84f }, { -1.9f, 0.86f, 0.22f, 0.92f }, { -1.4f, 0.93f, 0.17f, 0.94f }, { -0.6f, 0.9f, 0.16f, 0.86f }, { 0.3f, 0.88f, 0.16f, 0.83f }, { 1f, 0.92f, 0.16f, 0.84f }, { 1.45f, 0.92f, 0.17f, 0.81f }, { 1.9f, 0.8f, 0.18f, 0.64f }, { 2.1f, 0.57f, 0.24f, 0.48f } },
                        new[,] { { -1.55f, 0.55f, 0.8f, 0.92f }, { -1f, 0.68f, 0.78f, 1.14f }, { -0.45f, 0.72f, 0.76f, 1.25f }, { 0.05f, 0.71f, 0.74f, 1.24f }, { 0.6f, 0.67f, 0.72f, 1.02f }, { 0.95f, 0.58f, 0.7f, 0.82f } }, -1.28f, 1.3f, 0.335f, 0.93f, 0xc4c8cd, 0.6f, 0.76f, true);
                    break;
                case WalkRideKind.Sedan:
                    Coach(ride, new[,] { { -2.62f, 0.74f, 0.42f, 0.98f }, { -2.45f, 0.9f, 0.28f, 1.06f }, { -1.7f, 0.96f, 0.2f, 1.06f }, { -0.6f, 0.95f, 0.19f, 1.02f }, { 0.6f, 0.95f, 0.19f, 1f }, { 1.5f, 0.96f, 0.2f, 1f }, { 2.1f, 0.93f, 0.22f, 0.97f }, { 2.45f, 0.84f, 0.25f, 0.88f }, { 2.58f, 0.7f, 0.32f, 0.76f } },
                        new[,] { { -2f, 0.62f, 0.98f, 1.1f }, { -1.35f, 0.74f, 0.96f, 1.4f }, { -0.5f, 0.77f, 0.94f, 1.52f }, { 0.2f, 0.76f, 0.92f, 1.5f }, { 0.85f, 0.72f, 0.9f, 1.24f }, { 1.25f, 0.64f, 0.88f, 1f } }, -1.62f, 1.74f, 0.37f, 0.94f, 0xc9cdd3, 0.72f, 0.88f, true);
                    break;
                case WalkRideKind.Classic:
                    Coach(ride, new[,] { { -2f, 0.4f, 0.52f, 0.74f }, { -1.85f, 0.66f, 0.36f, 0.88f }, { -1.3f, 0.86f, 0.24f, 0.98f }, { -0.6f, 0.84f, 0.2f, 0.88f }, { 0.1f, 0.8f, 0.19f, 0.84f }, { 0.8f, 0.84f, 0.2f, 0.88f }, { 1.35f, 0.88f, 0.22f, 0.9f }, { 1.85f, 0.74f, 0.28f, 0.78f }, { 2.15f, 0.46f, 0.38f, 0.64f } },
                        new[,] { { -1.35f, 0.42f, 0.84f, 0.94f }, { -0.95f, 0.6f, 0.82f, 1.12f }, { -0.45f, 0.64f, 0.8f, 1.2f }, { -0.05f, 0.62f, 0.78f, 1.1f }, { 0.25f, 0.54f, 0.76f, 0.9f } }, -1.22f, 1.32f, 0.345f, 0.86f, 0xd8dade, 0.62f, 0.72f, true);
                    break;
                default:
                    Motorcycle(ride);
                    break;
            }
            return ride;
        }

        private static readonly Vector4 InPaint = new Vector4(1, 1, 1, WalkShape.Painted);

        private static void Coach(WalkShape car, float[,] body, float[,] glass, float back, float front, float radius, float wide, uint rim, float lamps, float tail, bool isNear)
        {
            int first = car.Places.Count;
            Loft(car, body, isNear ? 36 : 20, isNear ? 40 : 22, 3.4f, 4.5f, InPaint);
            Detail(car, first, body, back, front, lamps, tail, WalkShape.Body);
            first = car.Places.Count;
            Loft(car, glass, isNear ? 32 : 16, isNear ? 22 : 13, 2.8f, 2.8f, InPaint);
            Detail(car, first, glass, back, front, lamps, tail, WalkShape.Panes);

            // The roof is a thin shell over the glass.
            int rows = glass.GetLength(0) - 2;
            var roof = new float[rows, 4];
            for (int i = 0; i < rows; i++)
            {
                (float low, float high) = (glass[i + 1, 2], glass[i + 1, 3]);
                (roof[i, 0], roof[i, 1], roof[i, 2], roof[i, 3]) = (glass[i + 1, 0], glass[i + 1, 1] * 1.004f, low + (high - low) * .72f, high + .016f);
            }
            Loft(car, roof, isNear ? 28 : 16, isNear ? 16 : 9, 2.8f, 2.8f, InPaint);
            int round = isNear ? 26 : 16;
            foreach (int side in new[] { -1, 1 })
            {
                foreach (float z in new[] { back, front })
                {
                    float outer = side * wide;
                    Wheel(car, outer - side * .12f, z, radius, .27f, round, Color(0x101113), radius);
                    Wheel(car, outer - side * .115f, z, radius * .72f, .27f, round - 4, Color(rim), radius);
                    if (!isNear)
                    {
                        Wheel(car, outer - side * .111f, z, radius * .5f, .27f, 10, Color(0x3a3d42), radius);
                        continue;
                    }
                    Wheel(car, outer - side * .111f, z, radius * .64f, .27f, 22, Color(0x17181b), radius);
                    Wheel(car, outer - side * .107f, z, radius * .13f, .27f, 12, Color(rim), radius);
                    for (int spoke = 0; spoke < 5; spoke++)
                    {
                        float angle = spoke * 2 * MathF.PI / 5;
                        var way = new Vector3(0, MathF.Cos(angle), MathF.Sin(angle));
                        var hub = new Vector3(outer + side * .026f, radius, z);
                        Tube(car, hub, hub + way * radius * .68f, .021f, 6, Color(rim));
                    }
                }
                float mirror = glass[glass.GetLength(0) - 1, 0] - .5f;
                Loft(car, new[,] { { -.07f, .02f, -.02f, .02f }, { 0f, .09f, -.06f, .06f }, { .09f, .07f, -.05f, .05f }, { .13f, .01f, -.01f, .01f } }, isNear ? 12 : 8, isNear ? 8 : 4, 2.6f, 2.6f, InPaint, new Vector3(side * (Ease(body, 1, mirror) + .05f), Ease(glass, 2, mirror) + .1f, mirror));
            }
        }

        /// <summary>Tells the corners of a car where they are on it, see <see cref="WalkShape.Body"/>.</summary>
        private static void Detail(WalkShape car, int first, float[,] table, float back, float front, float lamps, float tail, float what)
        {
            int last = table.GetLength(0) - 1;
            for (int i = first; i < car.Places.Count; i++)
            {
                Vector3 place = car.Places[i];
                float nose = table[last, 0] - place.Z, end = place.Z - table[0, 0];
                car.Colors[i] = new Vector4(place.X / Ease(table, 1, place.Z), place.Y - (nose < end ? lamps : tail), nose < end ? nose + .001f : -end - .001f, what + (front - back) / 10);
                car.Spots[i] = new Vector2(place.Z - back, place.Y);
            }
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

        /// <summary>Kinds of people: somebody in a suit, somebody in a long coat with long hair, and somebody with a short jacket and a bag on the back.</summary>
        public const int People = 3;

        /// <summary>How far out the arms hang.</summary>
        internal static float Shoulder(int kind) => kind == 1 ? .166f : .19f;

        /// <summary>A person who looks towards z. Everything hangs from a joint at height 0, and its spot says from which and in which color.</summary>
        public static WalkShape Person(int kind)
        {
            var one = new WalkShape();
            const int trunk = (int)WalkJoint.Trunk;
            bool isSlim = kind == 1;
            switch (kind)
            {
                case 0:
                    Rings(one, trunk, Coat, 22, new[,] { { .505f, .056f, .056f, -.012f }, { .478f, .112f, .078f, -.012f }, { .452f, .165f, .092f, -.01f }, { .41f, .192f, .108f, -.005f }, { .33f, .196f, .124f, .005f }, { .2f, .178f, .118f, .01f }, { .08f, .166f, .112f, .006f }, { -.05f, .177f, .12f, 0 }, { -.17f, .19f, .13f, 0 }, { -.205f, .19f, .13f, 0 } });
                    Rings(one, trunk, Shirt, 10, new[,] { { .545f, .058f, .062f, .004f }, { .49f, .056f, .05f, .03f }, { .4f, .042f, .03f, .09f }, { .3f, .008f, .012f, .122f } });
                    Rings(one, trunk, Shoes, 8, new[,] { { .5f, .015f, .012f, .076f }, { .4f, .016f, .012f, .113f }, { .3f, .012f, .01f, .127f } });
                    break;
                case 1:
                    Rings(one, trunk, Coat, 22, new[,] { { .505f, .058f, .058f, -.008f }, { .47f, .1f, .07f, -.008f }, { .44f, .14f, .084f, -.006f }, { .38f, .158f, .1f, .004f }, { .3f, .156f, .117f, .015f }, { .2f, .138f, .1f, .006f }, { .1f, .13f, .096f, 0 }, { 0, .154f, .112f, 0 }, { -.1f, .176f, .13f, 0 }, { -.24f, .195f, .15f, 0 }, { -.4f, .212f, .17f, 0 } });
                    Rings(one, trunk, Shoes, 20, new[,] { { .125f, .137f, .102f, 0 }, { .085f, .137f, .102f, 0 } }); // The belt.
                    Rings(one, trunk, Shirt, 10, new[,] { { .555f, .06f, .064f, 0 }, { .49f, .066f, .062f, .01f } });
                    break;
                default:
                    Rings(one, trunk, Coat, 22, new[,] { { .54f, .064f, .066f, -.012f }, { .5f, .09f, .08f, -.014f }, { .465f, .15f, .092f, -.012f }, { .41f, .192f, .112f, -.005f }, { .3f, .198f, .13f, .005f }, { .15f, .188f, .128f, .008f }, { 0, .182f, .126f, .004f }, { -.08f, .18f, .124f, 0 }, { -.105f, .165f, .112f, 0 } });
                    Rings(one, trunk, Shoes, 14, new[,] { { .45f, .07f, .03f, -.13f }, { .43f, .125f, .06f, -.15f }, { .33f, .14f, .08f, -.165f }, { .14f, .145f, .092f, -.17f }, { .06f, .135f, .08f, -.165f }, { .035f, .1f, .05f, -.155f } }); // The bag.
                    foreach (int side in new[] { -1, 1 }) Rings(one, trunk, Shoes, 8, new[,] { { .478f, .02f, .09f, -.03f }, { .44f, .02f, .1f, -.008f }, { .3f, .02f, .085f, .055f }, { .16f, .018f, .06f, .075f } }, side * .115f);
                    break;
            }
            Rings(one, trunk, SkinColor, 12, new[,] { { .66f, .05f, .056f, .006f }, { .6f, .05f, .055f, .002f }, { .5f, .06f, .062f, -.006f } });
            Rings(one, trunk, SkinColor, 18, new[,] { { .875f, .02f, .025f, 0 }, { .865f, .055f, .07f, 0 }, { .835f, .076f, .094f, .002f }, { .785f, .083f, .102f, .006f }, { .735f, .079f, .102f, .01f }, { .69f, .068f, .094f, .018f }, { .655f, .05f, .076f, .03f }, { .634f, .028f, .044f, .044f } });
            Rings(one, trunk, SkinColor, 8, new[,] { { .775f, .008f, .012f, .108f }, { .735f, .015f, .02f, .118f }, { .725f, .012f, .012f, .114f } });
            foreach (int side in new[] { -1, 1 }) if (!isSlim) Rings(one, trunk, SkinColor, 8, new[,] { { .782f, .008f, .014f, -.004f }, { .765f, .012f, .02f, -.006f }, { .735f, .011f, .016f, -.002f }, { .718f, .005f, .008f, .002f } }, side * .087f);
            Rings(one, trunk, Hair, 18, isSlim
                ? new[,] { { .9f, .03f, .035f, -.006f }, { .888f, .07f, .085f, -.008f }, { .848f, .092f, .108f, -.01f }, { .8f, .098f, .105f, -.024f }, { .74f, .1f, .088f, -.044f }, { .66f, .104f, .07f, -.056f }, { .56f, .106f, .054f, -.062f }, { .47f, .08f, .034f, -.078f }, { .455f, .05f, .02f, -.08f } }
                : new[,] { { .897f, .03f, .035f, -.006f }, { .884f, .066f, .08f, -.008f }, { .848f, .086f, .102f, -.01f }, { .805f, .09f, .098f, -.02f }, { .765f, .086f, .08f, -.036f }, { .72f, .074f, .064f, -.046f }, { .67f, .058f, .044f, -.044f }, { .655f, .04f, .03f, -.04f } });
            foreach (int side in new[] { 0, 4 })
            {
                int thigh = side + (int)WalkJoint.LeftThigh, shin = side + (int)WalkJoint.LeftShin, upper = side + (int)WalkJoint.LeftUpper, fore = side + (int)WalkJoint.LeftFore;
                float arm = isSlim ? .84f : kind == 2 ? 1.1f : 1, leg = isSlim ? .84f : kind == 2 ? .94f : 1;
                Rings(one, upper, Coat, 14, new[,] { { .03f, .01f, .016f, 0 }, { .02f, .028f * arm, .036f * arm, 0 }, { -.012f, .044f * arm, .053f * arm, 0 }, { -.06f, .051f * arm, .058f * arm, 0 }, { -.14f, .05f * arm, .056f * arm, 0 }, { -.29f, .044f * arm, .048f * arm, 0 } });
                Rings(one, fore, Coat, 14, new[,] { { .03f, .042f * arm, .045f * arm, 0 }, { -.02f, .046f * arm, .049f * arm, 0 }, { -.12f, .042f * arm, .045f * arm, 0 }, { -.235f, .036f * arm, .039f * arm, 0 }, { -.245f, .026f, .03f, 0 } });
                if (kind == 0) Rings(one, fore, Shirt, 12, new[,] { { -.235f, .03f, .034f, 0 }, { -.255f, .03f, .034f, 0 } });
                Rings(one, fore, SkinColor, 10, new[,] { { -.24f, .021f, .027f, 0 }, { -.285f, .02f, .036f, .004f }, { -.33f, .021f, .041f, .009f }, { -.37f, .019f, .034f, .012f }, { -.41f, .014f, .024f, .014f }, { -.425f, .006f, .012f, .014f } });
                Rings(one, fore, SkinColor, 6, new[,] { { -.275f, .01f, .012f, .03f }, { -.31f, .011f, .013f, .046f }, { -.35f, .006f, .008f, .05f } });
                Rings(one, thigh, Trousers, 16, new[,] { { .06f, .07f * leg, .085f * leg, 0 }, { -.05f, .088f * leg, .1f * leg, 0 }, { -.25f, .074f * leg, .084f * leg, 0 }, { -.4f, .062f * leg, .069f * leg, 0 }, { -.45f, .056f * leg, .06f * leg, 0 } });
                Rings(one, shin, Trousers, 16, new[,] { { .04f, .054f * leg, .058f * leg, .002f }, { 0, .061f * leg, .067f * leg, 0 }, { -.13f, .058f * leg, .068f * leg, -.012f }, { -.3f, .049f * leg, .056f * leg, -.004f }, { -.4f, .051f * leg, .06f * leg, .004f }, { -.415f, .046f * leg, .052f * leg, .004f } });
                Rings(one, shin, Shoes, 14, new[,] { { -.38f, .038f, .046f, 0 }, { -.415f, .042f, .075f, .02f }, { -.44f, .046f, .11f, .045f }, { -.46f, .048f, .134f, .06f }, { -.475f, .047f, .136f, .062f } });
            }
            return one;
        }

        /// <summary>A rounded limb from top to bottom: height, half its width, half its depth, how far forward.</summary>
        private static void Rings(WalkShape shape, int joint, int color, int sides, float[,] list, float aside = 0)
        {
            var rings = new List<Vector3[]>();
            for (int r = 0; r < list.GetLength(0); r++)
            {
                var ring = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * 2 * MathF.PI / sides;
                    ring[i] = new Vector3(aside + MathF.Cos(angle) * list[r, 1], list[r, 0], MathF.Sin(angle) * list[r, 2] + list[r, 3]);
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
            static List<Vector3[]> Round(int sides, params (float Radius, float Y)[] list)
            {
                var rings = new List<Vector3[]>();
                foreach ((float radius, float y) in list)
                {
                    var ring = new Vector3[sides];
                    for (int i = 0; i < sides; i++) ring[i] = new Vector3(MathF.Cos(i * 2 * MathF.PI / sides) * radius, y, MathF.Sin(i * 2 * MathF.PI / sides) * radius);
                    rings.Add(ring);
                }
                return rings;
            }
            Skin(tree, Round(10, (.27f, -.05f), (.2f, .12f), (.165f, .45f), (.145f, 1.4f), (.12f, 2.6f), (.07f, 4f)), Color(0x4d4035), default);
            for (int i = 0; i < 5; i++) Skin(tree, Round(7, (.085f, 0), (.06f, .9f), (.03f, 2f)), Color(0x4d4035), default, Matrix4x4.CreateRotationZ(.5f + i % 2 * .22f) * Matrix4x4.CreateRotationY(i * 2.4f) * Matrix4x4.CreateTranslation(0, 2.2f + i * .24f, 0));
            return tree;
        }

        /// <summary>The leaves of one kind of tree: small flat pieces, each with a picture of many leaves.</summary>
        public static WalkShape Crown(int kind)
        {
            var luck = new WalkLuck((uint)(77 * (kind + 1)));
            var crown = new WalkShape();
            for (int blob = 0; blob < 11; blob++)
            {
                // A few larger clumps around the middle, and smaller ones that stick out of them.
                bool isLarge = blob < 5;
                float angle = blob * 2.4f + luck.Next(), far = isLarge ? .35f + luck.Next() * .45f : 1.05f + luck.Next() * .45f, radius = isLarge ? 1f + luck.Next() * .3f : .55f + luck.Next() * .3f;
                var middle = new Vector3(MathF.Cos(angle) * far, (isLarge ? 3.5f : 3.1f) + luck.Next() * 2f, MathF.Sin(angle) * far);
                float light = .85f + luck.Next() * .3f;
                for (int i = 0; i < (isLarge ? 30 : 18); i++)
                {
                    Vector3 way = Vector3.Normalize(new Vector3(luck.Next() - .5f, luck.Next() - .42f, luck.Next() - .5f)), place = middle + way * radius * (.45f + luck.Next() * .55f);
                    Vector3 shade = Vector3.Normalize(way + Vector3.Normalize(place - new Vector3(0, 3.6f, 0)) * .8f);
                    Quaternion turn = Quaternion.CreateFromYawPitchRoll(luck.Next() * 6, luck.Next() * 6, luck.Next() * 6);
                    float half = .32f + luck.Next() * .2f;

                    // Darker toward the middle and below, where less of the sky gets in.
                    float open = Math.Clamp((place - new Vector3(0, 4.1f, 0)).Length() / 1.9f, 0, 1), dark = light * (.42f + .58f * open * open) * (.8f + .2f * Math.Clamp((place.Y - 2.6f) / 2, 0, 1));
                    Vector4 color = Color(luck.Next() < .5f ? 0x638249u : 0x54764au) * new Vector4(dark, dark, dark, 1);
                    int first = crown.Places.Count;
                    foreach ((int u, int v) in new[] { (0, 0), (1, 0), (1, 1), (0, 1) }) crown.Add(place + Vector3.Transform(new Vector3((u * 2 - 1) * half, (v * 2 - 1) * half, 0), turn), shade, color, new Vector2(u, v));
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
