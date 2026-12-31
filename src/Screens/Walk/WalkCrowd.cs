using System;
using System.Numerics;
using Tycoon.Sim.Property;

namespace Tycoon.Screens
{
    /// <summary>What moves on its own when somebody walks. Every part of the shape in <see cref="WalkShapes.Person"/> hangs on one of these.</summary>
    public enum WalkJoint
    {
        Trunk = 0, LeftThigh = 1, LeftShin = 2, LeftUpper = 3, LeftFore = 4, RightThigh = 5, RightShin = 6, RightUpper = 7, RightFore = 8,
    }

    /// <summary>The people on the sidewalks, and the player.</summary>
    public sealed class WalkCrowd
    {
        public const int Joints = 9, Colors = 6;
        private const int Count = 32;
        private const float Block = WalkTown.Block, Pitch = WalkTown.Pitch;

        public sealed class Person
        {
            public float X, Y;

            /// <summary>To the left from the east.</summary>
            public float Angle;

            /// <summary>In meters a second.</summary>
            public float Pace;
            public float Size = 1;

            /// <summary>How high the ground is. The sidewalk is a little higher than the street.</summary>
            public float Ground = 0.18f;

            /// <summary>Which of the shapes in <see cref="WalkShapes.Person"/>.</summary>
            public int Kind;

            /// <summary>Red, green and blue from 0 to 1 as they look on a page: skin, hair, coat, trousers, shoes, shirt.</summary>
            public readonly Vector3[] Colors = new Vector3[WalkCrowd.Colors];
            internal float Stride, At, Speed, Off;
            internal int Column, Row, Way;
        }

        private static readonly uint[] Skins = { 0xe0ac8a, 0xc98d68, 0x9a6243, 0x6d4430, 0xefc3a4 }, Hairs = { 0x1d1714, 0x3a2a1f, 0x6b4a2e, 0x8b8782, 0xa98352 };
        private static readonly uint[] Coats = { 0x20293a, 0x3b3f45, 0x5a4636, 0x2f3e36, 0x6b2f33, 0x8a7a62, 0x1b1c20, 0x58677a, 0xa88d68, 0x7d2a2a, 0x2c4a5e }, Trousers = { 0x1d2129, 0x2c3038, 0x3d3a36, 0x27364d }, Shirts = { 0xe8e6e0, 0xc5d3e3, 0xd9d0bc };

        public readonly Person[] People = new Person[Count];
        public readonly Person Player = new Person { Stride = 1 };

        public WalkCrowd(WalkLuck luck)
        {
            uint Any(uint[] list) => list[luck.Below(list.Length)];
            for (int i = 0; i < Count; i++)
            {
                var one = new Person { Kind = i % WalkShapes.People, Size = 0.94f + luck.Next() * 0.1f, Stride = luck.Next() * 6, Speed = 1.05f + luck.Next() * 0.45f, Column = luck.Below(LotMaker.Side), Row = luck.Below(LotMaker.Side), At = luck.Next() * 4 * Block, Way = luck.Next() < 0.5f ? 1 : -1, Off = 0.55f + luck.Next() * 0.4f, X = float.NaN };
                one.Pace = one.Speed;
                Dress(one, Any(Skins), Any(Hairs), Any(Coats), Any(Trousers), Any(Shirts));
                People[i] = one;
            }
            Dress(Player, Skins[0], Hairs[1], Coats[0], Trousers[1], Shirts[0]);
        }

        private static void Dress(Person one, uint skin, uint hair, uint coat, uint trousers, uint shirt)
        {
            uint[] all = { skin, hair, coat, trousers, 0x17130f, shirt };
            for (int i = 0; i < Colors; i++) one.Colors[i] = new Vector3(all[i] >> 16 & 255, all[i] >> 8 & 255, all[i] & 255) / 255;
        }

        /// <summary>Everybody goes round a block of their own. They wait if the player stands in their way.</summary>
        /// <param name="rows">Rows of blocks before the neighborhood begins again.</param>
        public void Walk(float seconds, float x, float y, int rows)
        {
            float around = LotMaker.Side * Pitch, deep = rows * Pitch;
            foreach (Person one in People)
            {
                bool isNew = float.IsNaN(one.X), waits = !isNew && (one.X - x) * (one.X - x) + (one.Y - y) * (one.Y - y) < 1.7f;
                one.Pace += ((waits ? 0 : one.Speed) - one.Pace) * MathF.Min(1, seconds * 5);
                one.At = ((one.At + one.Pace * one.Way * seconds) % (4 * Block) + 4 * Block) % (4 * Block);
                int edge = Math.Min(3, (int)(one.At / Block));
                float along = -one.Off + (one.At - edge * Block) * (Block + 2 * one.Off) / Block, far = Block + one.Off;
                (float inX, float inY, float angle) = edge == 0 ? (along, -one.Off, 0f) : edge == 1 ? (far, along, MathF.PI / 2) : edge == 2 ? (Block - along, far, MathF.PI) : (-one.Off, Block - along, -MathF.PI / 2);
                one.X = WalkTraffic.Near(one.Column * Pitch + Block / 2, x, around) + inX - Block / 2;
                one.Y = WalkTraffic.Near(one.Row * Pitch + Block / 2, y, deep) + inY - Block / 2;
                float goal = one.Way > 0 ? angle : angle + MathF.PI;
                one.Angle = isNew ? goal : one.Angle + Shortest(goal - one.Angle) * MathF.Min(1, seconds * 6);
                Step(one, seconds);
            }
        }

        internal static void Step(Person one, float seconds)
        {
            if (one.Pace > 0.05f) one.Stride = (one.Stride + seconds * (3.1f + one.Pace * 2.2f)) % (2 * MathF.PI);
        }

        /// <summary>The same turn, half a round at the most.</summary>
        internal static float Shortest(float angle) => MathF.Atan2(MathF.Sin(angle), MathF.Cos(angle));

        /// <summary>Hands on the handlebar, feet on the pegs, leaning along in a turn.</summary>
        private static void Sit(WalkRide ride, Matrix4x4[] joints, float shoulder)
        {
            Matrix4x4 Limb(in Matrix4x4 from, float x, float y, float z, float bend, float outward = 0) =>
                Matrix4x4.CreateRotationZ(outward) * Matrix4x4.CreateRotationX(bend) * Matrix4x4.CreateTranslation(x, y, z) * from;
            Matrix4x4 root = Matrix4x4.CreateTranslation(0, 0.88f, -0.34f) * Matrix4x4.CreateRotationZ(ride.Lean) * Matrix4x4.CreateRotationY(MathF.PI / 2 - ride.Angle) * Matrix4x4.CreateTranslation(ride.X, 0.02f, ride.Y);
            Matrix4x4 trunk = joints[(int)WalkJoint.Trunk] = Limb(root, 0, 0.02f, 0, 0.3f);
            for (int side = 0; side < 2; side++)
            {
                int way = side == 0 ? -1 : 1, first = side * 4;
                Matrix4x4 thigh = joints[first + (int)WalkJoint.LeftThigh] = Limb(root, way * 0.1f, -0.02f, 0, -1.12f, way * 0.2f);
                joints[first + (int)WalkJoint.LeftShin] = Limb(thigh, 0, -0.42f, 0, 1.3f);
                Matrix4x4 upper = joints[first + (int)WalkJoint.LeftUpper] = Limb(trunk, way * shoulder, 0.425f, -0.005f, -1.0f, way * 0.16f);
                joints[first + (int)WalkJoint.LeftFore] = Limb(upper, 0, -0.27f, 0, -0.55f);
            }
        }

        /// <summary>
        /// Where each part of somebody is right now. The matrices are for a row on the left, as System.Numerics has them, and lead to
        /// x east, y up and z north, in meters.
        /// </summary>
        /// <param name="ride">The motorcycle somebody sits on, or null for somebody on foot.</param>
        public static void Pose(Person one, Matrix4x4[] joints, WalkRide? ride = null)
        {
            float shoulder = WalkShapes.Shoulder(one.Kind);
            if (ride != null)
            {
                Sit(ride, joints, shoulder);
                return;
            }
            float swing = MathF.Min(1, one.Pace / 1.3f), beat = MathF.Sin(one.Stride), hip = 0.918f + MathF.Abs(MathF.Cos(one.Stride)) * 0.012f * swing;
            Matrix4x4 root = Matrix4x4.CreateScale(one.Size) * Matrix4x4.CreateRotationY(MathF.PI / 2 - one.Angle) * Matrix4x4.CreateTranslation(one.X, one.Ground + hip * one.Size, one.Y);

            // Somebody looks towards z. Bending forward turns around x.
            static Matrix4x4 Limb(in Matrix4x4 from, float x, float y, float z, float bend, float outward = 0) =>
                Matrix4x4.CreateRotationZ(outward) * Matrix4x4.CreateRotationX(bend) * Matrix4x4.CreateTranslation(x, y, z) * from;

            Matrix4x4 trunk = joints[(int)WalkJoint.Trunk] = Limb(root, 0, 0.02f, 0, 0.035f * swing);
            for (int side = 0; side < 2; side++)
            {
                int way = side == 0 ? -1 : 1, first = side * 4;
                float sway = beat * way * swing, knee = MathF.Max(0.04f, (0.5f - 0.5f * MathF.Cos(one.Stride + (way > 0 ? 0 : MathF.PI) + 1.2f)) * 0.95f * swing);
                Matrix4x4 thigh = joints[first + (int)WalkJoint.LeftThigh] = Limb(root, way * 0.084f, -0.02f, 0, -sway * 0.44f);
                joints[first + (int)WalkJoint.LeftShin] = Limb(thigh, 0, -0.42f, 0, knee);
                Matrix4x4 upper = joints[first + (int)WalkJoint.LeftUpper] = Limb(trunk, way * shoulder, 0.425f, -0.005f, sway * 0.4f, way * 0.035f);
                joints[first + (int)WalkJoint.LeftFore] = Limb(upper, 0, -0.27f, 0, -0.16f - 0.22f * swing - MathF.Max(0, -sway) * 0.2f);
            }
        }
    }
}
