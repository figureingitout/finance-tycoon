using System;
using System.Numerics;
using Tycoon.Sim.Property;

namespace Tycoon.Screens
{
    /// <summary>What moves on its own when somebody walks. The bodies in <see cref="WalkPeople"/> hang on these.</summary>
    public enum WalkJoint
    {
        Trunk = 0, LeftThigh = 1, LeftShin = 2, LeftUpper = 3, LeftFore = 4, RightThigh = 5, RightShin = 6, RightUpper = 7, RightFore = 8,
        Head = 9, Hips = 10, LeftFoot = 11, RightFoot = 12,
    }

    /// <summary>The people on the sidewalks, and the player.</summary>
    public sealed class WalkCrowd
    {
        public const int Joints = 13, Colors = 7;
        private const int Count = 32;
        private const float Block = WalkTown.Block, Pitch = WalkTown.Pitch;

        /// <summary>Where somebody goes for a walk: round a block, or at the sea on the boardwalk, along the water or on the pier.</summary>
        internal enum Stroll { Block, Boards, Water, Pier }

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

            /// <summary>How high the seat is somebody sits on, or 0, and how high the hands lie on a table in front, or 0.</summary>
            public float Seat, Hands;

            /// <summary>Seconds that go by while somebody sits or stands, so that they look around a little.</summary>
            public float Waits;

            /// <summary>Which of the shapes in <see cref="WalkPeople"/>.</summary>
            public int Kind;

            /// <summary>Red, green and blue from 0 to 1 as they look on a page: skin, hair, coat, trousers, shoes, shirt, and what stands out: a tie, a belt, a bag or a scarf.</summary>
            public readonly Vector3[] Colors = new Vector3[WalkCrowd.Colors];
            internal float Stride, At, Speed, Off;
            internal int Column, Row, Way;
            internal Stroll Stroll;
        }

        private static readonly uint[] Skins = { 0xd9a585, 0xc08560, 0x94603f, 0x6b442f, 0xe6bb9e, 0x54331f }, Hairs = { 0x1d1714, 0x2a1e17, 0x3a2a1f, 0x6b4a2e, 0xa07c4e }, Gray = { 0x8b8782, 0x6e6a66, 0xb5b1ab };
        private static readonly uint[] Trousers = { 0x1d2129, 0x2c3038, 0x3d3a36, 0x27364d, 0x54503f, 0x4a4d55 }, Shirts = { 0xe8e6e0, 0xc5d3e3, 0xd9d0bc, 0xdadde2 };
        private static readonly uint[] Shoes = { 0x17130f, 0x17130f, 0x3b2618, 0x24262b, 0x17130f };

        /// <summary>For each kind of person.</summary>
        private static readonly uint[][] Coats =
        {
            new uint[] { 0x20293a, 0x2c2f35, 0x3b3f45, 0x3f3a36, 0x1b1c20, 0x4d5866 }, new uint[] { 0xa88d68, 0x6b2f33, 0x1f242e, 0x7d7468, 0x2f3e36, 0x54606e },
            new uint[] { 0x58677a, 0x4b5a45, 0x7a3b30, 0x2c4a5e, 0x6d6a63, 0x30343b }, new uint[] { 0x8a7a62, 0x3f5f6e, 0x7d4a4a, 0xb5a78e, 0x4f4a63, 0x47594b }, new uint[] { 0x33373d, 0x5a4636, 0x23283a, 0x6a6257 },
        }, Accents =
        {
            new uint[] { 0x6e2230, 0x26406b, 0x3f5a4a, 0x4a3560, 0x8a6a35 }, new uint[] { 0x2a1c14, 0x17130f, 0x5a3520 }, new uint[] { 0x23262c, 0x7a5a2c, 0x2e4152, 0x6a2c28 },
            new uint[] { 0x4a2d1b, 0x1d1b1a, 0x7d2a2a, 0x8b6a45 }, new uint[] { 0x7b2f2f, 0x56657a, 0x8a7a58, 0x3b4a3d },
        };

        public readonly Person[] People = new Person[Count];
        public readonly Person Player = new Person { Stride = 1 };

        public WalkCrowd(WalkLuck luck)
        {
            for (int i = 0; i < Count; i++)
            {
                var one = new Person { Kind = i % WalkPeople.Kinds, Size = 0.94f + luck.Next() * 0.1f, Stride = luck.Next() * 6, Speed = 1.05f + luck.Next() * 0.45f, Column = luck.Below(LotMaker.Side), Row = luck.Below(LotMaker.Side), At = luck.Next() * 4 * Block, Way = luck.Next() < 0.5f ? 1 : -1, Off = 0.55f + luck.Next() * 0.4f, X = float.NaN };
                one.Pace = one.Speed;
                Dress(one, luck);
                People[i] = one;
            }
            Dress(Player, Skins[0], Hairs[2], Coats[0][0], Trousers[0], Shoes[0], Shirts[0], Accents[0][0]);
        }

        /// <summary>Somebody who stands in a shop or an office.</summary>
        internal static Person Someone(int kind, uint seed, float x, float y, float high, float angle)
        {
            var one = new Person { Kind = kind, X = x, Y = y, Ground = high, Angle = angle };
            Dress(one, new WalkLuck(seed));
            return one;
        }

        private static void Dress(Person one, WalkLuck luck)
        {
            uint Any(uint[] list) => list[luck.Below(list.Length)];
            Dress(one, Any(Skins), Any(one.Kind == 4 ? Gray : Hairs), Any(Coats[one.Kind]), Any(Trousers), Shoes[one.Kind], Any(Shirts), Any(Accents[one.Kind]));
        }

        private static void Dress(Person one, params uint[] all)
        {
            for (int i = 0; i < Colors; i++) one.Colors[i] = new Vector3(all[i] >> 16 & 255, all[i] >> 8 & 255, all[i] & 255) / 255;
        }

        /// <summary>Everybody goes round a block of their own, or along the beach. They wait if the player stands in their way.</summary>
        public void Walk(float seconds, float x, float y, WalkTown town, WalkHerds? herds = null)
        {
            const float around = LotMaker.Side * Pitch;
            for (int i = 0; i < Count; i++)
            {
                Person one = People[i];
                bool isNew = float.IsNaN(one.X), waits = !isNew && (one.X - x) * (one.X - x) + (one.Y - y) * (one.Y - y) < 1.7f;
                one.Pace += ((waits ? 0 : one.Speed) - one.Pace) * MathF.Min(1, seconds * 5);
                if (town.Range != null)
                {
                    Tends(one, i, isNew, seconds, x, y, town.Range, herds);
                    continue;
                }
                if (town.Shore != null && Strolls(one, i, isNew, seconds, x, y, town)) continue;
                one.At = ((one.At + one.Pace * one.Way * seconds) % (4 * Block) + 4 * Block) % (4 * Block);
                int edge = Math.Min(3, (int)(one.At / Block));
                float along = -one.Off + (one.At - edge * Block) * (Block + 2 * one.Off) / Block, far = Block + one.Off;
                (float inX, float inY, float angle) = edge == 0 ? (along, -one.Off, 0f) : edge == 1 ? (far, along, MathF.PI / 2) : edge == 2 ? (Block - along, far, MathF.PI) : (-one.Off, Block - along, -MathF.PI / 2);
                one.X = WalkTraffic.Near(one.Column * Pitch + Block / 2, x, around) + inX - Block / 2;
                int row = town.Shore != null && one.Row == LotMaker.Side - 1 ? -1 : one.Row;
                one.Y = town.NearY(row * Pitch + Block / 2, y) + inY - Block / 2;
                one.Ground = WalkTown.Outside;
                float goal = one.Way > 0 ? angle : angle + MathF.PI;
                one.Angle = isNew ? goal : one.Angle + Shortest(goal - one.Angle) * MathF.Min(1, seconds * 6);
                Step(one, seconds);
            }
        }

        /// <summary>On ranch land somebody walks up and down the drive of each house. Nobody else is there.</summary>
        private static void Tends(Person one, int number, bool isNew, float seconds, float x, float y, WalkRange range, WalkHerds? herds)
        {
            int house = number % WalkPeople.Kinds == 3 ? number / WalkPeople.Kinds * 2 : number % WalkPeople.Kinds == 2 ? number / WalkPeople.Kinds * 2 + 1 : int.MaxValue; // Those in a sweater, and those with a bag.
            foreach (WalkRange.Ranch ranch in range.Ranches)
            {
                if (!ranch.HasHouse || house-- > 0) continue;
                float way = ranch.Deep - Block - 6, step = one.Pace * seconds, at = (one.At + step) % (2 * way), end = Turning(at, way), along = at < way ? at : 2 * way - at;
                float toX = WalkTraffic.Near(ranch.X + WalkRange.DriveAt(3 + along), x, WalkRange.Around) + (at < way ? 1 : -1) * 0.5f * end, toY = WalkTraffic.Near(ranch.Y + 3 + along, y, WalkRange.Around);
                (float offX, float offY) = (toX - one.X, toY - one.Y);
                bool isNear = offX * offX + offY * offY < 1;
                float goal = isNear && offX * offX + offY * offY > 1e-8f ? MathF.Atan2(offY, offX) : isNear ? one.Angle : at < way ? MathF.PI / 2 : -MathF.PI / 2;
                if (!isNew && isNear && herds != null && herds.Blocks(toX + MathF.Cos(goal) * 0.7f, toY + MathF.Sin(goal) * 0.7f))
                {
                    one.Pace = 0; // An animal is in the way.
                    return;
                }
                (one.At, one.X, one.Y, one.Ground) = (at, toX, toY, WalkRange.Low);
                one.Angle = isNear ? one.Angle + Shortest(goal - one.Angle) * MathF.Min(1, seconds * 6) : goal;
                Step(one, seconds);
                return;
            }
        }

        /// <summary>At both ends of a way somebody turns in a small arc. From 0, right at an end, to 1.</summary>
        private static float Turning(float at, float way) => MathF.Sin(MathF.Min(1, MathF.Min(MathF.Abs(at - way), MathF.Min(at, 2 * way - at)) / 1.2f) * MathF.PI / 2);

        /// <summary>At the sea many people are at the beach, as long as the player is near enough to see them.</summary>
        /// <returns>False for somebody who goes round a block.</returns>
        private static bool Strolls(Person one, int number, bool isNew, float seconds, float x, float y, WalkTown town)
        {
            const float around = LotMaker.Side * Pitch, unseen = 90;
            Stroll wish = y > 150 ? Stroll.Block : number % 4 == 1 ? Stroll.Boards : number % 8 == 3 ? Stroll.Water : number % 16 == 6 ? Stroll.Pier : Stroll.Block;
            if (one.Stroll != wish)
            {
                // Nobody disappears before the eyes of the player.
                bool isFar = isNew || MathF.Abs(one.X - x) + MathF.Abs(one.Y - y) > unseen;
                if (isFar) (one.Stroll, one.At) = (wish, one.At * 7 % around);
            }
            if (one.Stroll == Stroll.Block) return false;
            one.At += one.Pace * seconds;
            float pier = town.Shore!.PierAt, toX, toY;
            if (one.Stroll == Stroll.Boards)
            {
                toX = WalkTraffic.Near(one.At * one.Way, x, around);
                toY = WalkShore.Sand + (one.Way > 0 ? 0.3f : 1.7f) + one.Off;
            }
            else if (one.Stroll == Stroll.Water)
            {
                // From one side of the pier round to the other, and back.
                const float way = around - 7;
                float at = one.At % (2 * way), end = Turning(at, way);
                toX = WalkTraffic.Near(pier + 3.5f + (at < way ? at : 2 * way - at), x, around);
                toY = WalkShore.WaterAt(toX) + 1.2f + one.Off * 1.7f + 0.4f * (at < way ? 1 - end : 1 + end);
            }
            else
            {
                const float way = WalkShore.Foot - WalkShore.Widens + 0.6f;
                float at = one.At % (2 * way), end = Turning(at, way);
                toX = WalkTraffic.Near(pier, x, around) + (at < way ? -1 : 1) * 0.8f * end;
                toY = WalkShore.Foot - (at < way ? at : 2 * way - at);
            }
            float offX = toX - one.X, offY = toY - one.Y;
            (one.X, one.Y) = (toX, toY);
            float goal = offX * offX + offY * offY is var off && off > 1e-8f && off < 1 ? MathF.Atan2(offY, offX) : one.Angle;
            one.Angle = isNew ? goal : one.Angle + Shortest(goal - one.Angle) * MathF.Min(1, seconds * 6);
            one.Ground = town.HighAt(toX, toY);
            Step(one, seconds);
            return true;
        }

        /// <summary>How far the legs swing: a little for a slow step, more for a fast one.</summary>
        private static float Reach(float pace) => MathF.Min(1.5f, 0.55f + 0.5f * pace);

        /// <summary>The legs move exactly as fast as the ground goes by, so that no foot slides.</summary>
        internal static void Step(Person one, float seconds)
        {
            if (one.Pace > 0.05f) one.Stride = (one.Stride + seconds * MathF.PI * one.Pace / (one.Size * 0.67f * Reach(one.Pace))) % (2 * MathF.PI);
        }

        /// <summary>The same turn, half a round at the most.</summary>
        internal static float Shortest(float angle) => MathF.Atan2(MathF.Sin(angle), MathF.Cos(angle));

        // How a leg moves in one stride of a calm walk, from the moment its heel touches the ground: ten steps of time, in degrees. The leg
        // forward, the knee bent, and the toes up.
        private static readonly float[] Thigh = { 28, 24, 15, 5, -5, -11, -4, 14, 27, 31 }, Knee = { 4, 15, 16, 9, 5, 14, 38, 60, 45, 12 }, Foot = { 1, -6, 2, 6, 10, 2, -17, -5, 1, 3 };

        /// <summary>A smooth line through ten numbers that begin again after the last one.</summary>
        private static float Along(float[] list, float share)
        {
            float at = (share - MathF.Floor(share)) * list.Length;
            int i = (int)at;
            float t = at - i, a = list[(i + 9) % 10], b = list[i % 10], c = list[(i + 1) % 10], d = list[(i + 2) % 10];
            return (b + 0.5f * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)))) * MathF.PI / 180;
        }

        /// <summary>One part of a body. It looks towards z, and bending forward turns around x.</summary>
        private static Matrix4x4 Limb(in Matrix4x4 from, Vector3 place, float bend, float outward = 0, float turn = 0) =>
            Matrix4x4.CreateRotationZ(outward) * Matrix4x4.CreateRotationX(bend) * Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(place) * from;

        /// <summary>How far the arms are away from the body where <see cref="WalkPeople.Joints"/> are measured.</summary>
        private const float ArmsOut = 0.6f;

        /// <summary>How to turn both halves of an arm or a leg so that it ends in a place. The place is seen from where it begins.</summary>
        private static (float Outward, float First, float Second) Reaching(Vector3 to, float upper, float lower, bool isLeg)
        {
            float far = MathF.Min(to.Length(), (upper + lower) * 0.998f);
            float cos = (far * far - upper * upper - lower * lower) / (2 * upper * lower), second = MathF.Acos(MathF.Max(-1, MathF.Min(1, cos))) * (isLeg ? 1 : -1);
            float down = -upper - lower * MathF.Cos(second), ahead = -lower * MathF.Sin(second);
            float outward = MathF.Asin(MathF.Max(-1, MathF.Min(1, -to.X / down)));
            return (outward, Shortest(MathF.Atan2(to.Z, to.Y) - MathF.Atan2(ahead, down * MathF.Cos(outward))), second);
        }

        /// <summary>Hands on the handlebar, feet on the pegs, leaning along in a turn.</summary>
        private static void Sit(WalkRide ride, Vector3[] rest, Matrix4x4[] now)
        {
            const int hips = (int)WalkJoint.Hips, trunk = (int)WalkJoint.Trunk, head = (int)WalkJoint.Head;
            WalkBike bike = ride.Bike;
            var seat = new Vector3(bike.Side, bike.SeatHigh + 0.09f, bike.SeatAhead);
            Vector3 grip = new Vector3(bike.Side, bike.GripHigh, bike.GripAhead - 0.11f) - seat, peg = new Vector3(bike.Side, bike.PegHigh + 0.09f, bike.PegAhead - 0.06f) - seat;
            float lean = 0.12f, arm = (Vector3.Distance(rest[(int)WalkJoint.LeftUpper], rest[(int)WalkJoint.LeftUpper + 1]) + LowerArm) * 0.96f;
            Vector3 Shoulder(int upper) => Vector3.Transform(rest[upper] - rest[trunk], Limb(Matrix4x4.Identity, rest[trunk] - rest[hips], lean));
            while (lean < 1.35f && Vector3.Distance(Shoulder((int)WalkJoint.LeftUpper), grip - Vector3.UnitX * (bike.GripAside - 0.07f)) > arm) lean += 0.04f; // As far as the arms need.
            Matrix4x4 root = now[hips] = Matrix4x4.CreateTranslation(seat) * Matrix4x4.CreateRotationZ(ride.Lean) * Matrix4x4.CreateRotationY(MathF.PI / 2 - ride.Angle) * Matrix4x4.CreateTranslation(ride.X, ride.Ground + ride.Hovers, ride.Y);
            now[trunk] = Limb(root, rest[trunk] - rest[hips], lean);
            now[head] = Limb(now[trunk], rest[head] - rest[trunk], -lean * 0.8f);
            for (int side = 0; side < 2; side++)
            {
                int way = side == 0 ? -1 : 1, thigh = side * 4 + (int)WalkJoint.LeftThigh, shin = thigh + 1, upper = thigh + 2, fore = thigh + 3, foot = side + (int)WalkJoint.LeftFoot;
                Vector3 hip = rest[thigh] - rest[hips], shoulder = Shoulder(upper);
                (float outward, float first, float second) = Reaching(peg + Vector3.UnitX * (way * bike.PegAside) - hip, Vector3.Distance(rest[thigh], rest[shin]), Vector3.Distance(rest[shin], rest[foot]), true);
                now[thigh] = Limb(root, hip, first, outward);
                now[shin] = Limb(now[thigh], new Vector3(0, -Vector3.Distance(rest[thigh], rest[shin]), 0), second);
                now[foot] = Limb(now[shin], new Vector3(0, -Vector3.Distance(rest[shin], rest[foot]), 0), 0.1f - first - second);
                (outward, first, second) = Reaching(grip + Vector3.UnitX * (way * (bike.GripAside - 0.07f)) - shoulder, Vector3.Distance(rest[upper], rest[fore]), LowerArm, false);
                now[upper] = Limb(root, shoulder, first, outward);
                now[fore] = Limb(now[upper], new Vector3(0, -Vector3.Distance(rest[upper], rest[fore]), 0), second);
            }
        }

        /// <summary>From the elbow to the wrist.</summary>
        private const float LowerArm = 0.25f;

        /// <summary>Somebody at a table: on a seat or behind it, with the hands on it. The head turns from time to time.</summary>
        private static void Wait(Person one, Vector3[] rest, Matrix4x4[] now)
        {
            const int hips = (int)WalkJoint.Hips, trunk = (int)WalkJoint.Trunk, head = (int)WalkJoint.Head;
            bool sits = one.Seat > 0;
            float size = one.Size, breath = MathF.Sin(one.Waits * 1.5f) * 0.006f, lean = sits ? 0.1f : 0.06f, high = sits ? one.Seat / size + 0.1f : rest[hips].Y;
            float looks = 0.34f * MathF.Sin(one.Waits * 0.37f) * MathF.Sin(one.Waits * 0.23f + 1), nods = 0.16f + 0.08f * MathF.Sin(one.Waits * 0.41f);
            Matrix4x4 root = now[hips] = Matrix4x4.CreateTranslation(0, high, 0);
            now[trunk] = Limb(root, rest[trunk] - rest[hips], lean + breath, 0, looks * 0.15f);
            now[head] = Limb(now[trunk], rest[head] - rest[trunk], nods - lean, 0, looks);
            for (int side = 0; side < 2; side++)
            {
                int way = side == 0 ? -1 : 1, thigh = side * 4 + (int)WalkJoint.LeftThigh, shin = thigh + 1, upper = thigh + 2, fore = thigh + 3, foot = side + (int)WalkJoint.LeftFoot;
                float first = 0, second = 0, outward = 0;
                Vector3 hip = rest[thigh] - rest[hips];
                if (sits)
                {
                    // The feet are on the floor, or on the ring of a high stool.
                    var to = new Vector3(hip.X + way * 0.03f, MathF.Max(0, one.Seat - 0.52f) / size + rest[foot].Y - high, 0.36f);
                    (outward, first, second) = Reaching(to - hip, Vector3.Distance(rest[thigh], rest[shin]), Vector3.Distance(rest[shin], rest[foot]), true);
                }
                now[thigh] = Limb(root, hip, first, outward);
                now[shin] = Limb(now[thigh], new Vector3(0, -Vector3.Distance(rest[thigh], rest[shin]), 0), second);
                now[foot] = Limb(now[shin], new Vector3(0, -Vector3.Distance(rest[shin], rest[foot]), 0), -first - second);
                Vector3 shoulder = Vector3.Transform(rest[upper] - rest[trunk], Limb(Matrix4x4.Identity, rest[trunk] - rest[hips], lean + breath));
                float moves = 0.03f * MathF.Sin(one.Waits * 0.7f + side * 2);
                var hand = new Vector3(way * (0.13f + moves * 0.5f), one.Hands / size + 0.05f - high, 0.43f + moves);
                (outward, first, second) = Reaching(hand - shoulder, Vector3.Distance(rest[upper], rest[fore]), LowerArm, false);
                now[upper] = Limb(root, shoulder, first, outward);
                now[fore] = Limb(now[upper], new Vector3(0, -Vector3.Distance(rest[upper], rest[fore]), 0), second);
            }
            Matrix4x4 place = Matrix4x4.CreateScale(size) * Matrix4x4.CreateRotationY(MathF.PI / 2 - one.Angle) * Matrix4x4.CreateTranslation(one.X, one.Ground, one.Y);
            for (int i = 0; i < Joints; i++) now[i] *= place;
        }

        /// <summary>Somebody who stands or walks. The hips turn and sway a little, the shoulders go against them, and the head stays calm.</summary>
        private static void Go(Person one, Vector3[] rest, Matrix4x4[] now)
        {
            const int hips = (int)WalkJoint.Hips, trunk = (int)WalkJoint.Trunk, head = (int)WalkJoint.Head;
            float moves = MathF.Min(1, one.Pace / 0.6f), reach = moves * Reach(one.Pace), share = one.Stride / (2 * MathF.PI), swing = MathF.Cos(one.Stride) * moves, sway = MathF.Sin(one.Stride) * moves;
            float turn = -0.075f * swing, roll = 0.045f * sway, lean = 0.035f * moves;
            Matrix4x4 root = now[hips] = Limb(Matrix4x4.Identity, new Vector3(0.018f * sway, 0, 0), 0, roll, turn);
            now[trunk] = Limb(root, rest[trunk] - rest[hips], lean, -roll * 1.3f, -turn * 2.1f);
            now[head] = Limb(now[trunk], rest[head] - rest[trunk], -lean, roll * 0.3f, turn * 1.0f);
            float lowest = 0;
            for (int side = 0; side < 2; side++)
            {
                int way = side == 0 ? -1 : 1, thigh = side * 4 + (int)WalkJoint.LeftThigh, shin = thigh + 1, upper = thigh + 2, fore = thigh + 3, foot = side + (int)WalkJoint.LeftFoot;
                float at = share + (way > 0 ? 0 : 0.5f), bend = Along(Thigh, at) * reach, knee = 0.03f + Along(Knee, at) * MathF.Min(1.15f, reach);
                now[thigh] = Limb(root, rest[thigh] - rest[hips], -bend - 0.015f, -roll - way * 0.022f * moves, -turn * 0.6f);
                now[shin] = Limb(now[thigh], new Vector3(0, rest[shin].Y - rest[thigh].Y, 0), knee);
                now[foot] = Limb(now[shin], new Vector3(0, rest[foot].Y - rest[shin].Y, 0), -0.015f - Along(Foot, at) * reach);
                float arm = MathF.Cos((at - 0.02f) * 2 * MathF.PI) * reach;
                now[upper] = Limb(now[trunk], rest[upper] - rest[trunk], 0.02f + arm * 0.3f, way * 0.13f, way * -0.05f);
                now[fore] = Limb(now[upper], new Vector3(0, -Vector3.Distance(rest[upper], rest[fore]), 0), -0.2f - 0.1f * moves + arm * 0.17f, way * -0.09f);

                // The heel and the ball of the foot carry the body. Both count, more of them the lower one, so that it goes up and down softly.
                for (float ahead = -0.055f; ahead < 0.2f; ahead += 0.17f) lowest += MathF.Exp(-Vector3.Transform(new Vector3(0, -rest[foot].Y, ahead), now[foot]).Y * 90);
            }
            float up = MathF.Log(lowest) / 90 - 0.008f;
            Matrix4x4 place = Matrix4x4.CreateTranslation(0, up, 0) * Matrix4x4.CreateScale(one.Size) * Matrix4x4.CreateRotationY(MathF.PI / 2 - one.Angle) * Matrix4x4.CreateTranslation(one.X, one.Ground, one.Y);
            for (int i = 0; i < Joints; i++) now[i] *= place;
        }

        /// <summary>
        /// Where each part of somebody is right now. The matrices are for a row on the left, as System.Numerics has them, and lead from the
        /// body as it is in the file to x east, y up and z north, in meters.
        /// </summary>
        /// <param name="rest">Of this kind, see <see cref="WalkPeople.Joints"/>.</param>
        /// <param name="ride">The motorcycle somebody sits on, or null for somebody on foot.</param>
        public static void Pose(Person one, Vector3[] rest, Matrix4x4[] joints, WalkRide? ride = null)
        {
            if (ride != null) Sit(ride, rest, joints);
            else if (one.Hands > 0) Wait(one, rest, joints);
            else Go(one, rest, joints);
            for (int i = 0; i < Joints; i++)
            {
                bool isArm = i == (int)WalkJoint.LeftUpper || i == (int)WalkJoint.LeftFore || i == (int)WalkJoint.RightUpper || i == (int)WalkJoint.RightFore;
                Matrix4x4 home = Matrix4x4.CreateTranslation(-rest[i]);
                joints[i] = (isArm ? home * Matrix4x4.CreateRotationZ(i < (int)WalkJoint.RightThigh ? ArmsOut : -ArmsOut) : home) * joints[i];
            }
        }
    }
}
