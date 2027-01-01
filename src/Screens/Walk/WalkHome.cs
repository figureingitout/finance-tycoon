using System;
using System.Collections.Generic;
using System.Numerics;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>What a place is for. The rooms of a home are in WalkHome.cs, those of the dealers in WalkDealer.cs, all others in WalkWork.cs.</summary>
    public enum WalkTrade
    {
        Home = 0, Cafe = 1, Grocer = 2, Clothes = 3, Books = 4, Jeweler = 5, Office = 6, Cars = 7, Bikes = 8, Casino = 9,
    }

    /// <summary>What a home, a shop or an office is like, before anybody has built it.</summary>
    public readonly struct WalkHomePlan
    {
        /// <summary>0 for a simple home, 1 for a good one, 2 for a luxurious one.</summary>
        public readonly int Class;
        public readonly int Bedrooms;

        /// <summary>The same number always gives the same home.</summary>
        public readonly int Seed;

        /// <summary>A house has its door at the street, and windows on its sides.</summary>
        public readonly bool IsHouse;
        public readonly WalkTrade Trade;

        /// <summary>Which casino it is, and the name on its wall.</summary>
        public readonly WalkHouse House;
        public readonly string Name;

        public WalkHomePlan(int class_, int bedrooms, int seed, bool isHouse, WalkTrade trade = WalkTrade.Home)
        {
            (Class, Bedrooms, Seed, IsHouse, Trade, House, Name) = (class_, bedrooms, seed, isHouse, trade, WalkHouse.None, "");
        }

        /// <summary>The inside of a casino.</summary>
        public WalkHomePlan(WalkHouse house, string name, int seed)
        {
            (Class, Bedrooms, Seed, IsHouse, Trade, House, Name) = (1, 0, seed, house != WalkHouse.MidnightOrchard, WalkTrade.Casino, house, name);
        }

        /// <summary>The same words for the same rooms.</summary>
        public string Key => Class + "," + Bedrooms + "," + Seed + "," + IsHouse + "," + Trade + "," + House + "," + Name;

        /// <summary>True if there are rooms to look at behind the door.</summary>
        public static bool Has(LotQuote lot) => lot.Dealer.Length > 0 || lot.Building.Length > 0 && (lot.Space == "homes" || lot.Space == "shops" || lot.Space == "offices") && lot.Units > 0 && lot.Works < Fix.Zero;

        /// <summary>The home, shop or office on a lot, or one of them if there are several.</summary>
        public static WalkHomePlan Of(LotQuote lot)
        {
            if (lot.Dealer.Length > 0)
            {
                WalkTrade sells = lot.Dealer == "cardealer" ? WalkTrade.Cars : lot.Dealer == "bikedealer" ? WalkTrade.Bikes : WalkTrade.Jeweler;
                return new WalkHomePlan(sells == WalkTrade.Bikes ? 1 : 2, 0, lot.Number, true, sells);
            }
            if (lot.Space == "shops")
            {
                bool isFine = lot.IsLuxury || lot.IsGrand;
                WalkTrade[] trades = isFine ? new[] { WalkTrade.Jeweler, WalkTrade.Clothes } : new[] { WalkTrade.Cafe, WalkTrade.Grocer, WalkTrade.Clothes, WalkTrade.Books };
                return new WalkHomePlan(lot.Worn ? 0 : isFine ? 2 : 1, 0, lot.Number, true, trades[lot.Number % trades.Length]);
            }
            if (lot.Space == "offices") return new WalkHomePlan(lot.Worn ? 0 : lot.IsLuxury || lot.Area > 200_000 ? 2 : 1, 0, lot.Number, false, WalkTrade.Office);
            int area = lot.Area / Math.Max(1, lot.Units), kind = lot.Worn ? 0 : lot.IsLuxury || lot.IsGrand || area > 3_200 ? 2 : area < 700 ? 0 : 1;
            int beds = Math.Min(5, area <= 3_000 ? Math.Max(area < 450 ? 0 : 1, (area + 300) / 600) : 5 + (area - 3_000) / 2_700);
            float most = (lot.Size == 1 ? WalkTown.Lot : WalkTown.Block) - 1;
            while (beds > 1 && WalkHome.WideFor(kind, beds) > most) beds--;
            return new WalkHomePlan(kind, beds, lot.Number, Listings.IsHouse(lot));
        }
    }

    /// <summary>
    /// The inside of a home: rooms, furniture and lamps, all worked out from its plan. x is to the right as seen from the street, y up and z away
    /// from the street, in meters. The street side is at z = 0.
    /// </summary>
    public sealed partial class WalkHome
    {
        /// <summary>What a surface is, for WalkRoom.shader.</summary>
        internal enum Stuff
        {
            Plain = 0, Planks = 1, Tiles = 2, Marble = 3, Cloth = 4, Wood = 5, Rug = 6, Painting = 7, Screen = 8, Lamp = 9, Metal = 10, Books = 11, Brick = 12, Drape = 13, Leaf = 14, Mirror = 15, Fire = 16, Print = 17, Bright = 18, Wheel = 19, Carpet = 20,
        }

        /// <summary>A paint: its color as it looks on a page, how rough it is (or how much a lamp shines), and what it is.</summary>
        internal readonly struct Look
        {
            public readonly Vector4 Color;

            public Look(uint color, float rough, Stuff stuff = Stuff.Plain)
            {
                static float Linear(uint part) => MathF.Pow((part & 255) / 255f, 2.2f);
                Color = new Vector4(Linear(color >> 16), Linear(color >> 8), Linear(color), 2 * (int)stuff + Math.Clamp(rough, 0, 1.9f));
            }
        }

        /// <summary>Something that stands in the way of light, and of people if it reaches the floor.</summary>
        internal readonly struct Block
        {
            public readonly Vector3 Low, High, Color;

            /// <summary>True if one cannot walk through it.</summary>
            public readonly bool Stops;

            public Block(Vector3 low, Vector3 high, Vector3 color, bool stops)
            {
                (Low, High, Color, Stops) = (low, high, color, stops);
            }
        }

        public readonly struct Room
        {
            public readonly string Name;
            public readonly float Left, Near, Right, Far;
            public float Wide => Right - Left;
            public float Deep => Far - Near;
            public (float X, float Z) Middle => ((Left + Right) / 2, (Near + Far) / 2);

            public Room(string name, float left, float near, float right, float far)
            {
                (Name, Left, Near, Right, Far) = (name, left, near, right, far);
            }
        }

        private const float Outer = .22f, Inner = .12f, DoorWide = .95f, DoorHigh = 2.08f;

        public readonly WalkHomePlan Plan;
        public readonly float Wide, Deep, High;

        /// <summary>Everything but the ceiling, which is left out when one looks in from above.</summary>
        public readonly WalkShape Shape = new WalkShape(), Ceiling = new WalkShape();
        public readonly List<Room> Rooms = new List<Room>();

        /// <summary>Just inside the front door, and the way one looks there, to the left from x.</summary>
        public readonly float StartX, StartZ, StartAngle;
        internal readonly List<Block> Blocks = new List<Block>();
        internal readonly List<(Vector3 At, Vector3 Light)> Lamps = new List<(Vector3, Vector3)>();

        /// <summary>At most this many things are seen in a mirror.</summary>
        public const int MostMirrored = 24;

        /// <summary>What one sees in the mirror of the bathroom: boxes with a low and a high corner and a color. The fourth number of the color is 1 for tiles.</summary>
        public readonly Vector4[] MirrorLow = new Vector4[MostMirrored], MirrorHigh = new Vector4[MostMirrored], MirrorColor = new Vector4[MostMirrored];

        private readonly WalkLuck _luck;
        private WalkShape _to;

        /// <summary>Where furniture is being put, and which way it looks: 0 away from the street, 1 to the right, 2 to the street, 3 to the left.</summary>
        private float _x, _z;
        private int _turn;

        private readonly Look _wall, _accent, _floor, _trim, _wood, _dark, _cloth, _pillow, _linen, _cover, _counter, _front, _metal, _rug, _drape, _tile, _tileFloor, _ceilingLook;
        private static readonly Look Black = new Look(0x15171a, .5f), White = new Look(0xe6e3dc, .35f), Green = new Look(0x4a6b3a, .7f, Stuff.Leaf), Pot = new Look(0x8f8a82, .8f), Shade = new Look(0xffd9a0, 1.1f, Stuff.Lamp), Bulb = new Look(0xffe2b8, 1.8f, Stuff.Lamp), Steel = new Look(0xb6babf, .3f, Stuff.Metal), Glow = new Look(0x9cc4ff, .8f, Stuff.Screen);

        public WalkHome(WalkHomePlan plan)
        {
            Plan = plan;
            _to = Shape;
            _luck = new WalkLuck((uint)(plan.Seed * 2 + 1));
            int rich = plan.Class;
            T Any<T>(params T[] list) => list[_luck.Below(list.Length)];
            _wall = new Look(rich == 0 ? Any(0xc2b59cu, 0xb9b7aau, 0xc4aa92u) : rich == 1 ? Any(0xc9c6bdu, 0xbfc4c4u, 0xcdc3b2u) : Any(0xd8d1c3u, 0xcfccc6u, 0xdad0bcu), .92f);
            _accent = new Look(rich == 0 ? 0x8d8a78u : Any(0x3f5468u, 0x4c5a50u, 0x5b4a44u, 0x39434du), .9f);
            _floor = new Look(rich == 0 ? Any(0xa07c55u, 0x8d6d4eu) : rich == 1 ? Any(0xa97f54u, 0x8a6343u) : Any(0x6d4a31u, 0x8c6849u), rich == 2 ? .28f : .42f, Stuff.Planks);
            _trim = new Look(rich == 2 ? 0xe9e4d9u : 0xdedacfu, .5f);
            _wood = new Look(rich == 0 ? 0xa37a50u : rich == 1 ? Any(0x9a7048u, 0x7b5536u) : 0x5d3d28u, .45f, Stuff.Wood);
            _dark = new Look(rich == 0 ? 0x5d4a3au : 0x3a2b21u, .45f, Stuff.Wood);
            _cloth = new Look(rich == 0 ? Any(0x7a7468u, 0x5f6b75u) : rich == 1 ? Any(0x5d6974u, 0x8a7d6bu, 0x3d536bu) : Any(0xc9bda8u, 0x3a4a5cu, 0xb7aa98u), .95f, Stuff.Cloth);
            _pillow = new Look(Any(0xb7693eu, 0x33557au, 0xc4a25cu, 0x7a3c3cu), .95f, Stuff.Cloth);
            _linen = new Look(0xe4e1da, .95f, Stuff.Cloth);
            _cover = new Look(Any(0x33557au, 0x56695cu, 0x8b5f4au, 0x6c6f78u), .95f, Stuff.Cloth);
            _counter = rich == 0 ? new Look(0x6f6a63, .4f) : new Look(rich == 1 ? 0xb9b6b0u : 0xe2dfd9u, .14f, Stuff.Marble);
            _front = rich == 0 ? new Look(0xd3cab8, .5f) : rich == 1 ? new Look(Any(0x44566au, 0x5b6a5eu, 0xd5d1c7u), .45f) : new Look(0x2b3138, .35f);
            _metal = new Look(rich == 2 ? 0xc79d58u : 0xb6babfu, .28f, Stuff.Metal);
            _rug = new Look(Any(0x7c8793u, 0x9b6a50u, 0x4e6480u, 0xb3a68fu), 1, Stuff.Rug);
            _drape = new Look(rich == 0 ? 0xb9b2a4u : Any(0xd4cbb9u, 0x8d99a3u, 0xc2b196u), .95f, Stuff.Drape);
            _tile = new Look(rich == 0 ? 0xcfd3d0u : rich == 1 ? 0xc3cccfu : 0xe0ddd7u, .16f, rich == 2 ? Stuff.Marble : Stuff.Tiles);
            _tileFloor = new Look(rich == 0 ? 0x8f9290u : rich == 1 ? 0x6f767cu : 0xcfcac1u, .2f, rich == 2 ? Stuff.Marble : Stuff.Tiles);
            _ceilingLook = new Look(0xe9e6df, .95f);

            if (plan.Trade == WalkTrade.Casino)
            {
                (Wide, Deep, High) = HallOf(plan.House);
                uint[] paints = PaintsOf(plan.House);
                bool isLight = plan.House == WalkHouse.MarigoldCourt, isHigh = plan.House == WalkHouse.MidnightOrchard, isSmall = plan.House == WalkHouse.CardRoom;
                (_wall, _accent, _ceilingLook) = (new Look(paints[0], .9f, isSmall ? Stuff.Brick : Stuff.Plain), new Look(paints[1], .8f), new Look(paints[4], .9f));
                _floor = isLight || isHigh ? new Look(paints[2], isHigh ? .1f : .2f, Stuff.Marble) : isSmall ? new Look(paints[2], .45f, Stuff.Planks) : new Look(paints[2], ((int)plan.House - (int)WalkHouse.Casino + 1) * .25f * (plan.House == WalkHouse.BrassMagpie ? 0 : 1), Stuff.Carpet);
                (_wood, _dark, _trim) = (new Look(paints[3], .35f, Stuff.Wood), new Look(0x2a1b13, .35f, Stuff.Wood), new Look(isLight || plan.House == WalkHouse.Resort ? 0xe6d9bdu : paints[1], .5f));
                (_felt, _seat, _neon) = (new Look(paints[5], .95f, Stuff.Print), new Look(paints[6], .45f), new Look(paints[7], 1.7f, Stuff.Bright));
                (_counter, _drape, _rug) = (new Look(0x2a2422, .12f, Stuff.Marble), new Look(0xe09a36, .95f, Stuff.Drape), new Look(isHigh ? 0x27407cu : 0x7a1712u, .98f, Stuff.Cloth));
                Casino();
                (StartX, StartZ, StartAngle) = (Wide / 2, .9f, MathF.PI / 2);
                return;
            }
            if (plan.Trade != WalkTrade.Home)
            {
                (Wide, Deep, High) = SizeOf(plan);
                uint wall, accent, floor, wood;
                (wall, accent, floor, wood) = plan.Trade switch
                {
                    WalkTrade.Cafe => (0xcfc4b0u, Any(0x2f4a40u, 0x3b2c24u, 0x27405au), 0x9a7048u, 0x7b5536u),
                    WalkTrade.Grocer => (0xd3d2cbu, 0x56604eu, 0xa9aba6u, 0xa97f54u),
                    WalkTrade.Clothes => (0xd6d1c7u, Any(0x4b4540u, 0x4a5560u), rich == 2 ? 0xd4cfc6u : 0xa98a62u, rich == 2 ? 0x5d3d28u : 0x9a7048u),
                    WalkTrade.Books => (0xc9bea8u, Any(0x2f4a40u, 0x5b2f2au), 0x7f5b3cu, 0x6d4a31u),
                    WalkTrade.Jeweler => (0xcfc8bbu, Any(0x1e3a34u, 0x1f2d46u), 0xd8d3cau, 0x4a3022u),
                    WalkTrade.Cars => (0xcfccc5u, Any(0x23292fu, 0x232d3au), 0xb9b6b0u, 0x7b5536u),
                    WalkTrade.Bikes => (0x7a5344u, 0x24272bu, 0x6b4a33u, 0x7b5536u),
                    _ => (0xcfcfcau, Any(0x33506bu, 0x3f5a50u), rich == 2 ? 0x6d5a45u : 0x5f666du, 0x9a7048u),
                };
                bool isStone = plan.Trade == WalkTrade.Grocer || plan.Trade == WalkTrade.Jeweler || plan.Trade == WalkTrade.Cars || plan.Trade == WalkTrade.Clothes && rich == 2;
                (_wall, _accent, _wood) = (new Look(wall, .92f, plan.Trade == WalkTrade.Bikes ? Stuff.Brick : Stuff.Plain), new Look(accent, .85f), new Look(wood, .45f, Stuff.Wood));
                _floor = plan.Trade == WalkTrade.Office && rich < 2 ? new Look(floor, .95f, Stuff.Cloth) : new Look(floor, isStone ? .22f : .4f, isStone ? rich == 2 ? Stuff.Marble : Stuff.Tiles : Stuff.Planks);
                _counter = new Look(rich == 0 ? 0x8f8a80u : 0xdcd8d0u, .16f, rich == 0 ? Stuff.Plain : Stuff.Marble);
                Work();
                (StartX, StartZ, StartAngle) = plan.IsHouse ? (DoorAt, .85f, MathF.PI / 2 - .35f) : (.8f, 1.6f, .55f);
                if (plan.Trade == WalkTrade.Cars || plan.Trade == WalkTrade.Bikes) StartAngle = .52f; // At what is for sale, not at the desk.
                return;
            }

            // The street side has the living room and the kitchen, then comes a hall, and behind it the bedrooms and the bathroom.
            High = rich == 0 ? 2.55f : rich == 1 ? 2.75f : 3.25f;
            int beds = Math.Clamp(plan.Bedrooms, 0, 5);
            float bath = BathOf(rich), front = rich == 0 ? 4.6f : rich == 1 ? 5.4f : 6.6f, back = rich == 0 ? 3.2f : rich == 1 ? 3.7f : 4.4f;
            const float hall = 1.25f;
            Wide = WideFor(rich, beds);
            Deep = front + hall + (beds == 0 ? 2.1f : back);
            float hallNear = front, hallFar = front + hall;
            Rooms.Add(new Room("living", 0, 0, Wide, front));
            Rooms.Add(new Room("hall", 0, hallNear, Wide, hallFar));
            float x = 0;
            bedrooms(beds == 0 ? 1 : beds);

            void bedrooms(int count)
            {
                if (beds == 0)
                {
                    Rooms.Add(new Room("bath", 0, hallFar, 2.4f, Deep));
                    Rooms.Add(new Room("closet", 2.4f, hallFar, Wide, Deep));
                    return;
                }
                float each = (Wide - bath) / count;
                Rooms.Add(new Room("bedroom", x, hallFar, x += each, Deep));
                Rooms.Add(new Room("bath", x, hallFar, x += bath, Deep));
                for (int i = 1; i < count; i++) Rooms.Add(new Room(i == 2 && count > 2 ? "office" : "bedroom", x, hallFar, x += each, Deep));
            }

            Shell(front, hallFar, beds);
            Living(Rooms[0], beds == 0);
            Hall(Rooms[1]);
            for (int i = 2; i < Rooms.Count; i++)
            {
                Room room = Rooms[i];
                if (room.Name == "bath") Bath(room);
                else if (room.Name == "bedroom") Bedroom(room, i == 2);
                else if (room.Name == "office") Office(room);
                else Closet(room);
            }
            foreach (Room room in Rooms) if (room.Name == "bath") Mirror(room);
            (StartX, StartZ, StartAngle) = plan.IsHouse ? (1.05f, .75f, MathF.PI / 2 - .35f) : (.75f, (hallNear + hallFar) / 2, -.7f); // In an apartment one comes in from the stairs and looks into the living room.
        }

        /// <summary>Finds what stands around the mirror. Everything larger comes first, and boxes that stay empty are never met.</summary>
        private void Mirror(in Room room)
        {
            Vector3 low = new Vector3(room.Left + .02f, 0, room.Near + .02f), high = new Vector3(room.Right - .02f, High, room.Far - .02f);
            var seen = Blocks.FindAll(one => one.High.X > low.X && one.Low.X < high.X && one.High.Z > low.Z && one.Low.Z < high.Z && one.High.Y > 0 && one.Low.Y < high.Y);
            seen.Sort((a, b) => (b.High - b.Low).LengthSquared().CompareTo((a.High - a.Low).LengthSquared()));
            for (int i = 0; i < MostMirrored; i++)
            {
                if (i >= seen.Count)
                {
                    (MirrorLow[i], MirrorHigh[i]) = (new Vector4(-1000), new Vector4(-1000));
                    continue;
                }
                Block one = seen[i];
                bool isWall = one.High.Y - one.Low.Y > .25f && one.High.Y > High - .1f, isFloor = one.High.Y < .05f, isTiled = isFloor || isWall && one.High.X - one.Low.X < one.High.Z - one.Low.Z;
                Look look = isFloor ? _tileFloor : _tile;
                (MirrorLow[i], MirrorHigh[i]) = (new Vector4(one.Low, 0), new Vector4(one.High, 0));
                MirrorColor[i] = isTiled ? new Vector4(look.Color.X, look.Color.Y, look.Color.Z, Plan.Class == 2 ? 0 : 1) : new Vector4(one.Color, 0); // Marble has no joints.
            }
        }

        private static float BathOf(int rich) => rich == 2 ? 2.9f : 2.2f;

        internal static float WideFor(int rich, int beds) =>
            beds == 0 ? (rich == 0 ? 6.6f : rich == 1 ? 8 : 9.6f) : Math.Max(rich == 0 ? 5.6f : rich == 1 ? 7.2f : 9.6f, BathOf(rich) + beds * (rich == 0 ? 3.1f : rich == 1 ? 3.5f : 4.3f));

        // ---- Making pieces ----------------------------------------------------------------------------------

        private void At(float x, float z, int turn)
        {
            (_x, _z, _turn) = (x, z, turn & 3);
        }

        private Vector3 Out(float across, float up, float into)
        {
            (float x, float z) = _turn == 0 ? (across, into) : _turn == 1 ? (into, -across) : _turn == 2 ? (-across, -into) : (-into, across);
            return new Vector3(_x + x, up, _z + z);
        }

        private Vector3 Turned(Vector3 way)
        {
            (float x, float z) = _turn == 0 ? (way.X, way.Z) : _turn == 1 ? (way.Z, -way.X) : _turn == 2 ? (-way.X, -way.Z) : (-way.Z, way.X);
            return new Vector3(x, way.Y, z);
        }

        /// <summary>Remembers what stands in the way.</summary>
        private void Mind(Vector3 a, Vector3 b, in Look look, bool stops)
        {
            (Vector3 low, Vector3 high) = (Vector3.Min(a, b), Vector3.Max(a, b));
            Vector3 size = high - low;
            if ((size.X < .1f ? 1 : 0) + (size.Y < .1f ? 1 : 0) + (size.Z < .1f ? 1 : 0) > 1) return;
            Blocks.Add(new Block(low, high, new Vector3(look.Color.X, look.Color.Y, look.Color.Z), stops && low.Y < 1.5f && high.Y > .2f));
        }

        /// <summary>A box with sharp edges: from left, bottom and back to right, top and front, as somebody sees it who stands behind it.</summary>
        private void Put(in Look look, float x0, float y0, float z0, float x1, float y1, float z1, bool isInTheWay = true)
        {
            (Vector3 a, Vector3 b) = (Out(x0, y0, z0), Out(x1, y1, z1));
            (Vector3 low, Vector3 high) = (Vector3.Min(a, b), Vector3.Max(a, b));
            if (isInTheWay) Mind(low, high, look, true);
            foreach (Vector3 way in Ways)
            {
                Vector3 side = MathF.Abs(way.Y) > .5f ? Vector3.UnitX : Vector3.Cross(Vector3.UnitY, way), up = Vector3.Cross(way, side), middle = (low + high) / 2, half = (high - low) / 2;
                int first = _to.Places.Count;
                foreach ((int u, int v) in Around)
                {
                    Vector3 place = middle + (way + side * u + up * v) * half;
                    _to.Add(place, way, look.Color, new Vector2(Vector3.Dot(place, side), Vector3.Dot(place, up)));
                }
                _to.Quad(first, first + 1, first + 2, first + 3);
            }
        }

        private static readonly Vector3[] Ways = { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ };
        private static readonly (int, int)[] Around = { (-1, -1), (1, -1), (1, 1), (-1, 1) };

        /// <summary>A flat piece with its own picture on it, from 0 to 1 to both sides.</summary>
        private void Sheet(in Look look, float x0, float y0, float x1, float y1, float z)
        {
            int first = _to.Places.Count;
            foreach ((float u, float v) in new[] { (0f, 0f), (1f, 0f), (1f, 1f), (0f, 1f) }) _to.Add(Out(x0 + (x1 - x0) * u, y0 + (y1 - y0) * v, z), Turned(Vector3.UnitZ), look.Color, new Vector2(u, v));
            _to.Quad(first, first + 1, first + 2, first + 3);
        }

        /// <summary>A box with round edges, for everything soft.</summary>
        private void Soft(in Look look, float x0, float y0, float z0, float x1, float y1, float z1, float round, bool isInTheWay = true)
        {
            (Vector3 a, Vector3 b) = (Out(x0, y0, z0), Out(x1, y1, z1));
            (Vector3 low, Vector3 high) = (Vector3.Min(a, b), Vector3.Max(a, b));
            if (isInTheWay) Mind(low, high, look, true);
            Vector3 middle = (low + high) / 2, half = (high - low) / 2;
            round = MathF.Min(round, MathF.Min(half.X, MathF.Min(half.Y, half.Z)) * .98f);
            Vector3 core = half - new Vector3(round);
            foreach (Vector3 way in Ways)
            {
                Vector3 side = MathF.Abs(way.Y) > .5f ? Vector3.UnitX : Vector3.Cross(Vector3.UnitY, way), up = Vector3.Cross(way, side);
                int first = _to.Places.Count;
                for (int j = 0; j < 6; j++)
                {
                    for (int i = 0; i < 6; i++)
                    {
                        // The outer ones lie on the round edge.
                        (float u, float bendU) = (i < 3 ? -1 : 1, Bends[i]);
                        (float v, float bendV) = (j < 3 ? -1 : 1, Bends[j]);
                        Vector3 normal = Vector3.Normalize(way + side * bendU + up * bendV), place = middle + (way + side * u + up * v) * core + normal * round;
                        _to.Add(place, normal, look.Color, new Vector2(Vector3.Dot(place, side), Vector3.Dot(place, up)));
                    }
                }
                for (int j = 0; j < 5; j++) for (int i = 0; i < 5; i++) _to.Quad(first + j * 6 + i, first + j * 6 + i + 1, first + (j + 1) * 6 + i + 1, first + (j + 1) * 6 + i);
            }
        }

        private static readonly float[] Bends = { -1, -.42f, 0, 0, .42f, 1 };

        /// <summary>Something round that stands upright: radius and height from the bottom to the top.</summary>
        private void Turnery(in Look look, float x, float z, int sides, params (float Radius, float Y)[] list)
        {
            Vector3 middle = Out(x, 0, z);
            for (int r = 0; r + 1 < list.Length; r++)
            {
                (float radius, float y) = list[r];
                (float next, float high) = list[r + 1];
                int first = _to.Places.Count;
                var slope = Vector2.Normalize(new Vector2(high - y, radius - next) + new Vector2(1e-6f, 0));
                for (int i = 0; i <= sides; i++)
                {
                    float angle = i * 2 * MathF.PI / sides;
                    var way = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
                    Vector3 normal = way * slope.X + Vector3.UnitY * slope.Y;
                    _to.Add(middle + way * radius + Vector3.UnitY * y, normal, look.Color, new Vector2(angle * radius, y));
                    _to.Add(middle + way * next + Vector3.UnitY * high, normal, look.Color, new Vector2(angle * radius, high));
                }
                for (int i = 0; i < sides; i++) _to.Quad(first + 2 * i, first + 2 * i + 2, first + 2 * i + 3, first + 2 * i + 1);
            }
        }

        private void Lamp(float x, float y, float z, float strength, bool isCold = false)
        {
            Lamps.Add((Out(x, y, z), (isCold ? new Vector3(.62f, .78f, .92f) : new Vector3(1f, .74f, .49f)) * (strength * 1.2f)));
        }

        // ---- The shell --------------------------------------------------------------------------------------

        private void Shell(float hallNear, float hallFar, int beds)
        {
            At(0, 0, 0);
            foreach (Room room in Rooms) Put(room.Name == "bath" ? _tileFloor : _floor, room.Left - Inner / 2, -.2f, room.Near - Inner / 2, room.Right + Inner / 2, 0, room.Far + Inner / 2);
            _to = Ceiling;
            Put(_ceilingLook, -Outer, High, -Outer, Wide + Outer, High + .2f, Deep + Outer);
            _to = Shape;

            float sill = Plan.Class == 0 ? .85f : Plan.Class == 1 ? .5f : .12f, top = High - (Plan.Class == 0 ? .35f : .3f);
            var front = new List<(float, float, float, float)>();
            float from = Plan.IsHouse ? 2.1f : .5f, room_ = Wide - .5f - from;
            int windows = Math.Max(1, (int)(room_ / (Plan.Class == 0 ? 2.5f : 2.3f)));
            float window = MathF.Min(Plan.Class == 0 ? 1.35f : 1.9f, room_ / windows - .3f);
            for (int i = 0; i < windows; i++) front.Add(Between(from + room_ * (i + .5f) / windows, window, sill, top));
            if (Plan.IsHouse) front.Insert(0, (.6f, .6f + DoorWide + .08f, 0, DoorHigh + .06f));
            Wall(0, -Outer / 2, -Outer, Wide + Outer, Outer, front, Plan.IsHouse);

            var back = new List<(float, float, float, float)>();
            foreach (Room room in Rooms)
            {
                if (room.Name == "bath") back.Add(Between((room.Left + room.Right) / 2, .7f, 1.45f, top));
                else if (room.Near > hallNear && room.Name != "closet") back.Add(Between((room.Left + room.Right) / 2, MathF.Min(room.Wide - 1.2f, Plan.Class == 0 ? 1.4f : 2.1f), sill, top));
            }
            Wall(0, Deep + Outer / 2, -Outer, Wide + Outer, Outer, back, false);
            foreach (float side in new[] { -Outer / 2, Wide + Outer / 2 })
            {
                var holes = new List<(float, float, float, float)>();
                if (Plan.IsHouse) holes.Add(Between(hallNear * (side > 0 ? .3f : .62f), 1.3f, side > 0 ? 1.12f : sill, top));
                if (Plan.IsHouse && beds > 0) holes.Add(Between((hallFar + Deep) / 2 + .4f, 1.1f, MathF.Max(.9f, sill), top));
                Wall(1, side, -Outer, Deep + Outer, Outer, holes, false);
            }

            // Inside: a wide opening from the living room to the hall, and a door to each room.
            Wall(0, hallNear, 0, Wide, Inner, new List<(float, float, float, float)> { (.45f, .45f + (Plan.Class == 0 ? 1.1f : 1.7f), 0, Plan.Class == 2 ? 2.5f : DoorHigh + .1f) }, false);
            var doors = new List<(float, float, float, float)>();
            foreach (Room room in Rooms) if (room.Near > hallNear) doors.Add((room.Left + .25f, room.Left + .25f + DoorWide, 0, DoorHigh));
            Wall(0, hallFar, 0, Wide, Inner, doors, false);
            foreach (Room room in Rooms) if (room.Near > hallNear && room.Left > .1f) Wall(1, room.Left, hallFar, Deep, Inner, new List<(float, float, float, float)>(), false);

            if (!Plan.IsHouse)
            {
                At(0, (hallNear + hallFar) / 2, 1);
                Door(0, .03f, false);
            }
        }

        private static (float, float, float, float) Between(float middle, float wide, float low, float high) => (middle - wide / 2, middle + wide / 2, low, high);

        /// <summary>A wall along x (0) or along z (1), with holes: from, to, bottom and top. Those that reach the floor are doors, the others get a window.</summary>
        private void Wall(int along, float across, float from, float to, float thick, List<(float From, float To, float Low, float High)> holes, bool hasFrontDoor)
        {
            At(0, 0, 0);
            void Part(in Look look, float a0, float y0, float b0, float a1, float y1, float b1, bool way = true)
            {
                if (a1 - a0 < .001f || y1 - y0 < .001f) return;
                if (along == 0) Put(look, a0, y0, across + b0, a1, y1, across + b1, way);
                else Put(look, across + b0, y0, a0, across + b1, y1, a1, way);
            }
            holes.Sort((a, b) => a.From.CompareTo(b.From));
            float half = thick / 2, at = from;
            bool isOuter = thick > Inner + .01f;
            int into = across <= 0 ? 1 : -1; // For an outer wall, the side where the rooms are.
            foreach ((float a, float b, float low, float high) in holes)
            {
                Part(_wall, at, 0, -half, a, High, half);
                Part(_wall, a, 0, -half, b, low, half);
                Part(_wall, a, high, -half, b, High, half);
                at = b;
                if (low > 0)
                {
                    // A window: its frame, bars and board. The curtains hang inside.
                    Look frame = Plan.Class == 0 && Plan.Trade == WalkTrade.Home ? _trim : Black;
                    const float bar = .05f;
                    float near = into > 0 ? -.03f : -.03f;
                    Part(frame, a, low, near, b, low + bar, near + .06f, false);
                    Part(frame, a, high - bar, near, b, high, near + .06f, false);
                    int panes = Math.Max(1, (int)MathF.Round((b - a) / (Plan.Trade == WalkTrade.Home ? .95f : 1.9f)));
                    for (int i = 0; i <= panes; i++)
                    {
                        float x = Math.Clamp(a + (b - a) * i / panes, a + bar / 2, b - bar / 2);
                        Part(frame, x - bar / 2, low, near, x + bar / 2, high, near + .06f, false);
                    }
                    if (Plan.Class == 0 && Plan.Trade == WalkTrade.Home) Part(frame, a, (low + high) / 2 - .02f, near, b, (low + high) / 2 + .02f, near + .05f, false);
                    if (low > .3f) Part(_trim, a - .06f, low - .04f, into > 0 ? half - .16f : -half - .05f, b + .06f, low, into > 0 ? half + .05f : -half + .16f, false);
                    if (Plan.Trade == WalkTrade.Home && b - a > 1 && low < 1) Curtains(along, across + into * (half + .07f), a, b, high + .12f, low > .7f && Plan.Class == 0 ? low - .15f : .02f);
                }
                else
                {
                    // A door frame on both sides.
                    Look trim = _trim;
                    foreach (float side in new[] { -half - .015f, half })
                    {
                        if (isOuter && side * into < 0) continue;
                        Part(trim, a - .07f, 0, side, a, high + .07f, side + .015f, false);
                        Part(trim, b, 0, side, b + .07f, high + .07f, side + .015f, false);
                        Part(trim, a, high, side, b, high + .07f, side + .015f, false);
                    }
                    if (hasFrontDoor)
                    {
                        At((a + b) / 2, across + half - .06f, 0);
                        if (Plan.Trade == WalkTrade.Home) Door(0, 0, true);
                        else GlassDoor((b - a) / 2, high);
                        At(0, 0, 0);
                    }
                }
            }
            Part(_wall, at, 0, -half, to, High, half);

            // The board at the floor, and in a luxurious home another one under the ceiling.
            float last = from + (isOuter ? thick : 0), end = to - (isOuter ? thick : 0), board = Plan.Class == 2 ? .16f : .09f;
            foreach (float side in new[] { -half - .014f, half })
            {
                if (isOuter && side * into < 0) continue;
                float start = last;
                foreach ((float a, float b, float low, _) in holes)
                {
                    if (low > 0) continue;
                    Part(_trim, start, 0, side, a - .07f, board, side + .014f, false);
                    start = b + .07f;
                }
                Part(_trim, start, 0, side, end, board, side + .014f, false);
                if (Plan.Class > 0) Part(_trim, last, High - (Plan.Class == 2 ? .14f : .07f), side - (side < 0 ? .02f : 0), end, High, side + .014f + (side < 0 ? 0 : .02f), false);
            }
        }

        private void Curtains(int along, float across, float from, float to, float top, float bottom)
        {
            At(0, 0, 0);
            float wide = MathF.Min(.42f, (to - from) * .22f);
            foreach ((float a, float b) in new[] { (from - .2f, from - .2f + wide), (to + .2f - wide, to + .2f) })
            {
                const int folds = 24;
                int first = _to.Places.Count;
                for (int i = 0; i <= folds; i++)
                {
                    float share = (float)i / folds, wave = MathF.Sin(share * MathF.PI * 7) * .035f, slope = MathF.Cos(share * MathF.PI * 7) * .035f * MathF.PI * 7 / (b - a);
                    Vector3 normal = Vector3.Normalize(along == 0 ? new Vector3(-slope, 0, 1) : new Vector3(1, 0, -slope));
                    foreach (float y in new[] { bottom, top })
                    {
                        float x = a + (b - a) * share;
                        _to.Add(along == 0 ? new Vector3(x, y, across + wave) : new Vector3(across + wave, y, x), normal, _drape.Color, new Vector2(share, y));
                    }
                }
                for (int i = 0; i < folds; i++) _to.Quad(first + 2 * i, first + 2 * i + 2, first + 2 * i + 3, first + 2 * i + 1);
            }
            if (along == 0) Put(_metal, from - .28f, top - .01f, across - .012f, to + .28f, top + .015f, across + .012f, false);
            else Put(_metal, across - .012f, top - .01f, from - .28f, across + .012f, top + .015f, to + .28f, false);
        }

        /// <summary>A closed door with panels, in the middle.</summary>
        private void Door(float x, float z, bool isFront)
        {
            Look leaf = isFront ? _accent : _trim;
            Put(leaf, x - DoorWide / 2, 0, z, x + DoorWide / 2, DoorHigh, z + .05f, false);
            foreach ((float low, float high) in new[] { (.2f, .9f), (1.1f, 1.9f) }) foreach (int side in new[] { -1, 1 }) Put(leaf, x + side * .22f - .16f, low, z + .05f, x + side * .22f + .16f, high, z + .062f, false);
            Put(_metal, x + .33f, 1f, z + .05f, x + .43f, 1.025f, z + .1f, false);
            if (isFront) return;
            Put(_trim, x - DoorWide / 2 - .08f, 0, z - .01f, x - DoorWide / 2, DoorHigh + .08f, z + .03f, false);
            Put(_trim, x + DoorWide / 2, 0, z - .01f, x + DoorWide / 2 + .08f, DoorHigh + .08f, z + .03f, false);
            Put(_trim, x - DoorWide / 2, DoorHigh, z - .01f, x + DoorWide / 2, DoorHigh + .08f, z + .03f, false);
        }

        // ---- Rooms ------------------------------------------------------------------------------------------

        private void Living(in Room room, bool hasBed)
        {
            // The kitchen is on the right, the table between, and the sofa on the left.
            float kitchen = MathF.Min(3.4f, room.Deep - .6f), side = Plan.Class == 0 ? 2f : Plan.Class == 1 ? 2.9f : 3.7f, right = room.Right - side;
            Kitchen(room, kitchen);
            bool isLarge = room.Wide > 9;
            float left = Plan.IsHouse ? 1.7f : .1f, sofa = Plan.Class == 0 ? 1.8f : Plan.Class == 1 ? 2.3f : 2.9f, middle = room.Near + room.Deep * (Plan.IsHouse ? .58f : .47f);
            float spread = MathF.Min(right - left - (room.Wide > 7 ? 1.9f : .2f), Plan.Class == 2 ? 4.4f : 3.6f);

            // The sofa stands with its back to the left wall and looks at the television or the fire on a wall of its own.
            float wallX = left + spread;
            At(Plan.IsHouse ? .12f : .1f, middle, 1);
            float backRoom = Plan.IsHouse ? 1.0f : 0;
            Rugs(backRoom + 1.45f, sofa * .5f + .35f, Plan.Class == 0 ? 1f : 1.35f);
            Sofa(0, backRoom, sofa);
            CoffeeTable(0, backRoom + 1.55f);
            FloorLamp((sofa / 2 + .42f) * (Plan.IsHouse ? 1 : -1), backRoom + .3f); // In a house one comes in at the street and passes the other end.
            if (Plan.Class > 0 && !Plan.IsHouse) Pictures(0, 1.55f, .005f, Plan.Class == 2 ? 1.6f : 1.3f, .85f);
            At(hasBed ? wallX - .4f : wallX, middle, 3);
            if (Plan.Class > 0 && !hasBed) Armchair(sofa * .5f + .1f, -.2f);
            if (Plan.Class == 2 && !hasBed) Armchair(-sofa * .5f - .1f, -.2f);

            // The far wall, beside the way to the hall.
            float way = .45f + (Plan.Class == 0 ? 1.1f : 1.7f) + .3f, end = right - .15f;
            At((way + end) / 2, room.Far - Inner / 2, 2);
            if (hasBed)
            {
                At(end - 1.05f, room.Far - Inner / 2, 2);
                Bed(0, 1.4f);
            }
            else if (end - way > 1.6f)
            {
                if (Plan.Class == 2) Fireplace(0);
                else Television(0, MathF.Min(1.9f, end - way - .1f));
                if (end - way > 4.2f)
                {
                    Shelf(-(end - way) / 2 + .55f, 1f, 2.1f);
                    Shelf((end - way) / 2 - .55f, 1f, 2.1f);
                    if (end - way > 7)
                    {
                        // Turned to the street, the right one is towards the sofa.
                        Sideboard(-2.45f, 1.5f);
                        Pictures(-2.45f, 1.75f, .005f, 1.2f, .8f);
                        Pictures(2.3f, 1.75f, .005f, .75f, 1f);
                    }
                }
            }
            if (room.Wide > 7)
            {
                At(right - (isLarge ? 1.5f : .95f), room.Near + (Plan.Class == 2 ? 2.3f : 1.9f), 0);
                if (Plan.Class == 2) Rugs(0, 1.45f, 1.6f);
                Dining(Plan.Class == 2 ? 6 : 4);
                float gap = right - 3.1f - wallX;
                if (Plan.Class == 2 && gap > 2.2f)
                {
                    At(wallX + gap / 2 + .1f, room.Near + 1.75f, 0);
                    Piano();
                }
            }
            else if (!hasBed)
            {
                At(room.Wide * .56f, room.Near + 1.05f, 0);
                Dining(2);
            }
            At(0, 0, 0);
            Plant(Plan.IsHouse ? 3.3f : room.Left + .5f, room.Near + (Plan.IsHouse ? .42f : .5f), 1.05f + .25f * Plan.Class);
            if (Plan.Class > 0) Downlights(room, Plan.Class == 2 ? 1.2f : .7f);
            else Lamp(room.Wide * .5f, High - .25f, room.Deep * .5f, 1.6f);
        }

        private void Hall(in Room room)
        {
            At(0, 0, 0);
            float middle = (room.Near + room.Far) / 2;
            int count = Math.Max(1, (int)(room.Wide / 3.2f));
            for (int i = 0; i < count; i++) Downlight(room.Left + room.Wide * (i + .5f) / count, middle, .8f);
            At(room.Right, middle, 3);
            Pictures(0, 1.55f, .005f, .6f, .8f);
            if (Plan.Class > 0 && room.Wide > 6)
            {
                At(room.Wide * .62f, room.Near + Inner / 2, 0);
                Pictures(0, 1.6f, .005f, 1.1f, .7f);
            }
        }

        private void Bedroom(in Room room, bool isFirst)
        {
            // The bed stands on the side away from the door, with its head to the right wall.
            bool isDouble = isFirst || Plan.Class > 0;
            float wide = isDouble ? Plan.Class == 2 ? 1.9f : 1.6f : 1f, right = room.Right - (room.Right < Wide - .1f ? Inner / 2 : 0);
            At(right, (room.Near + room.Far) / 2 + .15f, 3);
            Put(_accent, -(room.Far - room.Near) / 2 + .2f, .1f, 0, (room.Far - room.Near) / 2 - .1f, High - .08f, .012f, false);
            Rugs(1.15f, wide / 2 + .45f, .95f);
            Bed(0, wide);
            foreach (int side in isDouble ? new[] { -1, 1 } : new[] { 1 }) Nightstand(side * (wide / 2 + .34f));
            if (Plan.Class > 0) Pictures(0, 1.75f, .014f, 1.1f, .6f);

            // Clothes beside the door.
            float left = room.Left + (room.Left > .1f ? Inner / 2 : 0);
            At(left, room.Far - .95f, 1);
            Wardrobe(0, MathF.Min(1.6f, room.Deep - 1.7f));
            At(0, 0, 0);
            Downlight((room.Left + room.Right) / 2, (room.Near + room.Far) / 2, .7f);
        }

        private void Office(in Room room)
        {
            float right = room.Right - (room.Right < Wide - .1f ? Inner / 2 : 0), middle = (room.Near + room.Far) / 2;
            At(right, middle, 3);
            Put(_accent, -(room.Far - room.Near) / 2 + .2f, .1f, 0, (room.Far - room.Near) / 2 - .1f, High - .08f, .012f, false);
            Desk(0, 1.8f);
            Rugs(1.3f, 1.2f, .9f);
            At(room.Left + Inner / 2, room.Far - 1f, 1);
            Shelf(0, 1.5f, 2.2f);
            At(0, 0, 0);
            Plant(room.Right - .5f, room.Far - .5f, 1.1f);
            Downlight((room.Left + room.Right) / 2, middle, .8f);
        }

        private void Closet(in Room room)
        {
            At(room.Right, (room.Near + room.Far) / 2, 3);
            Wardrobe(0, room.Deep - .3f);
            At(0, 0, 0);
            Downlight((room.Left + room.Right) / 2, (room.Near + room.Far) / 2, .7f);
        }

        private void Bath(in Room room)
        {
            float left = room.Left + (room.Left > .1f ? Inner / 2 : 0), right = room.Right - (room.Right < Wide - .1f ? Inner / 2 : 0), near = room.Near + Inner / 2, middle = (left + right) / 2;

            // Tiles on the walls, a tub under the window, and the basin on the right.
            At(0, 0, 0);
            float high = Plan.Class == 0 ? 1.4f : High - .1f;
            Put(_tile, left, 0, near + 1.3f, left + .012f, high, room.Far, false);
            Put(_tile, right - .012f, 0, near, right, high, room.Far, false);
            Put(_tile, left, 0, room.Far - .012f, right, MathF.Min(high, 1.4f), room.Far, false);
            At(middle, room.Far - .012f, 2);
            float half = (right - left) / 2 - .02f;
            Look china = new Look(0xeeece7, .12f);
            Soft(china, -half, 0, .02f, half, .56f, .1f, .03f, false);
            Soft(china, -half, 0, .66f, half, .56f, .76f, .035f, false);
            Soft(china, -half, 0, .02f, -half + .1f, .56f, .76f, .03f, false);
            Soft(china, half - .1f, 0, .02f, half, .56f, .76f, .03f, false);
            Put(new Look(0x9fc0c9, .05f), -half + .05f, .1f, .05f, half - .05f, .36f, .72f, false);
            Mind(Out(-half, 0, 0), Out(half, .56f, .78f), china, true);
            Put(_metal, half - .32f, .56f, .3f, half - .28f, .76f, .34f, false);
            At(right - .012f, near + .75f, 3);
            Put(_front, -.6f, .3f, 0, .6f, .8f, .48f);
            Soft(_counter, -.62f, .8f, 0, .62f, .85f, .5f, .01f, false);
            Soft(china, -.26f, .85f, .08f, .26f, .97f, .42f, .05f, false);
            Put(_metal, -.015f, .97f, .06f, .015f, 1.14f, .09f, false);
            Put(_metal, -.015f, 1.12f, .06f, .015f, 1.14f, .2f, false);
            Sheet(new Look(0xaab4b8, .02f, Stuff.Mirror), -.5f, 1.15f, .5f, 2f, .02f);
            Put(Bulb, -.4f, 2.06f, .01f, .4f, 2.1f, .07f, false);
            Lamp(0, 2.02f, .25f, .7f);
            At(left + .012f, near + (room.Deep > 3 ? 1.75f : 1.6f), 1);
            Soft(china, -.19f, 0, .16f, .19f, .4f, .62f, .1f);
            Soft(china, -.21f, .38f, .14f, .21f, .44f, .66f, .03f, false);
            Soft(china, -.2f, .4f, 0, .2f, .8f, .18f, .04f);
            At(0, 0, 0);
            Downlight(middle, near + 1.2f, .8f);
        }

        // ---- Furniture. Its back is at the wall ------------------------------------------------------------

        private void Kitchen(in Room room, float length)
        {
            At(room.Right, room.Near + .15f + length / 2, 3);
            float half = length / 2, high = High > 2.7f ? 2.35f : 2.15f;
            Put(Black, -half, 0, .02f, half - .75f, .1f, .54f, false);
            Mind(Out(-half, 0, 0), Out(half, .9f, .62f), _front, true);
            int doors = Math.Max(2, (int)((length - .75f) / .6f));
            float each = (length - .75f) / doors;
            for (int i = 0; i < doors; i++)
            {
                float x = -half + i * each;
                bool isOven = i == doors - 1;
                Soft(isOven ? Black : _front, x + .004f, .11f, .1f, x + each - .004f, .87f, .6f, .008f, false);
                if (isOven) Put(new Look(0x07090b, .05f), x + .06f, .25f, .6f, x + each - .06f, .62f, .605f, false);
                Put(_metal, x + .08f, .8f, .6f, x + each - .08f, .815f, .63f, false);
                bool isHood = isOven;
                if (isHood) Put(Steel, x + .02f, 1.65f, .02f, x + each - .02f, 1.72f, .45f, false);
                else Soft(_front, x + .004f, 1.45f, .01f, x + each - .004f, high, .34f, .008f, false);
                if (!isHood) Put(_metal, x + .08f, 1.49f, .34f, x + each - .08f, 1.505f, .365f, false);
                else Put(Steel, x + each / 2 - .13f, 1.72f, .02f, x + each / 2 + .13f, High - .02f, .28f, false);
            }
            Mind(Out(-half, 1.45f, 0), Out(half - .75f - each, high, .34f), _front, false);
            Soft(_counter, -half - .01f, .87f, 0, half - .75f, .91f, .63f, .008f, false);
            Put(_tile, -half, .91f, 0, half - .75f, 1.45f, .012f, false);
            Put(Bulb, -half + .1f, 1.435f, .1f, half - .8f - each, 1.449f, .13f, false); // Light under the cupboards.
            Lamp(-each / 2, 1.36f, .3f, .55f);

            // The hob, the sink and the fridge.
            float hob = half - .75f - each / 2;
            Put(new Look(0x08090b, .06f), hob - .28f, .91f, .08f, hob + .28f, .918f, .56f, false);
            float sink = -half + each * 1.1f;
            Put(new Look(0x6d7276, .25f, Stuff.Metal), sink - .24f, .905f, .12f, sink + .24f, .914f, .5f, false);
            Put(_metal, sink - .012f, .91f, .07f, sink + .012f, 1.2f, .095f, false);
            Put(_metal, sink - .012f, 1.18f, .07f, sink + .012f, 1.2f, .26f, false);
            Look fridge = Plan.Class == 0 ? White : Steel;
            Soft(fridge, half - .73f, .04f, .02f, half - .01f, 1.86f, .66f, .015f);
            Put(Black, half - .725f, .7f, .655f, half - .015f, .712f, .664f, false);
            foreach ((float low, float top) in new[] { (.35f, .66f), (.76f, 1.3f) }) Put(_metal, half - .68f, low, .66f, half - .655f, top, .7f, false);
            Turnery(new Look(0x8a4a32, .5f), -half + .3f, .3f, 16, (.05f, .91f), (.085f, .95f), (.09f, 1.06f), (.0f, 1.06f));
            for (int i = 0; i < 4; i++) Put(new Look(_luck.Below(2) == 0 ? 0xc9a35cu : 0x6f7f56u, .5f), -half + .5f + i * .09f, .91f, .1f, -half + .56f + i * .09f, 1.04f + i % 2 * .05f, .16f, false);

            if (Plan.Class == 0) return;
            float island = Plan.Class == 1 ? 1.6f : 2.4f, from = Plan.Class == 1 ? 1.72f : 1.85f, deep = Plan.Class == 1 ? .8f : 1.05f;
            Soft(_front, -island / 2, .06f, from + .02f, island / 2, .88f, from + deep - .28f, .01f);
            Soft(_counter, -island / 2 - .04f, .88f, from, island / 2 + .04f, .93f, from + deep, .012f, false);
            int stools = Plan.Class == 1 ? 2 : 3;
            for (int i = 0; i < stools; i++)
            {
                float x = -island / 2 + island * (i + .5f) / stools, z = from + deep + .12f;
                Turnery(_metal, x, z, 18, (.0f, .015f), (.19f, .015f), (.19f, 0));
                Turnery(_metal, x, z, 10, (.022f, .01f), (.022f, .62f));
                Soft(_cloth, x - .19f, .62f, z - .18f, x + .19f, .7f, z + .18f, .035f, false);
                Mind(Out(x - .18f, 0, z - .18f), Out(x + .18f, .7f, z + .18f), _cloth, true);
                Pendant(x * .8f, from + deep / 2, 1.95f, .55f);
            }
            Turnery(new Look(0xd9d4c9, .3f), island * .18f, from + .4f, 20, (.06f, .93f), (.17f, 1f), (.16f, 1.005f), (.0f, .96f));
            for (int i = 0; i < 5; i++) Ball(new Look(i % 2 == 0 ? 0xc65a2au : 0xb9a437u, .45f), island * .18f + MathF.Cos(i * 1.3f) * .07f, 1.02f, from + .4f + MathF.Sin(i * 1.3f) * .07f, .04f);
        }

        private void Ball(in Look look, float x, float y, float z, float radius) =>
            Turnery(look, x, z, 10, (.0f, y - radius), (radius * .7f, y - radius * .7f), (radius, y), (radius * .7f, y + radius * .7f), (.0f, y + radius));

        private void Sofa(float x, float z, float wide)
        {
            float half = wide / 2;
            Look feet = _dark;
            foreach (int side in new[] { -1, 1 }) foreach (float to in new[] { .1f, .82f }) Turnery(feet, x + side * (half - .12f), z + to, 8, (.018f, 0), (.026f, .13f));
            Soft(_cloth, x - half, .12f, z + .03f, x + half, .42f, z + .93f, .05f);
            Soft(_cloth, x - half, .3f, z, x + half, .82f, z + .24f, .09f);
            foreach (int side in new[] { -1, 1 }) Soft(_cloth, side < 0 ? x - half - .02f : x + half - .2f, .2f, z + .02f, side < 0 ? x - half + .2f : x + half + .02f, .62f, z + .95f, .08f);
            int seats = wide > 2.6f ? 3 : 2;
            float from = x - half + .2f, each = (wide - .4f) / seats;
            for (int i = 0; i < seats; i++)
            {
                Soft(_cloth, from + i * each + .005f, .4f, z + .22f, from + (i + 1) * each - .005f, .55f, z + .94f, .06f, false);
                Soft(_cloth, from + i * each + .01f, .5f, z + .17f, from + (i + 1) * each - .01f, .9f, z + .38f, .09f, false);
            }
            Soft(_pillow, x - half + .24f, .54f, z + .32f, x - half + .68f, .92f, z + .46f, .07f, false);
            Soft(_linen, x + half - .62f, .54f, z + .33f, x + half - .2f, .9f, z + .47f, .07f, false);
        }

        private void Armchair(float x, float z)
        {
            Look cloth = _pillow;
            foreach (int side in new[] { -1, 1 }) foreach (float to in new[] { .1f, .7f }) Turnery(_dark, x + side * .3f, z + to, 8, (.015f, 0), (.022f, .2f));
            Soft(cloth, x - .38f, .19f, z + .02f, x + .38f, .4f, z + .78f, .05f);
            Soft(cloth, x - .38f, .36f, z, x + .38f, .88f, z + .2f, .08f);
            foreach (int side in new[] { -1, 1 }) Soft(cloth, side < 0 ? x - .4f : x + .27f, .3f, z + .04f, side < 0 ? x - .27f : x + .4f, .6f, z + .76f, .055f, false);
            Soft(cloth, x - .27f, .38f, z + .16f, x + .27f, .5f, z + .8f, .05f, false);
        }

        private void CoffeeTable(float x, float z)
        {
            float half = Plan.Class == 0 ? .45f : .62f, deep = Plan.Class == 0 ? .25f : .34f;
            Look top = Plan.Class == 2 ? _counter : _wood;
            Soft(top, x - half, .35f, z - deep, x + half, .39f, z + deep, .012f);
            foreach (int side in new[] { -1, 1 }) foreach (int to in new[] { -1, 1 }) Put(Plan.Class == 2 ? _metal : Black, x + side * (half - .06f) - .015f, 0, z + to * (deep - .06f) - .015f, x + side * (half - .06f) + .015f, .35f, z + to * (deep - .06f) + .015f, false);
            Put(_pillow, x - .3f, .39f, z - .12f, x - .02f, .415f, z + .08f, false);
            Put(_linen, x - .28f, .415f, z - .1f, x - .04f, .435f, z + .07f, false);
            Turnery(White, x + .22f, z, 14, (.03f, .39f), (.045f, .4f), (.045f, .48f), (.04f, .48f), (.035f, .41f));
        }

        private void Rugs(float z, float half, float deep)
        {
            Put(_rug, -half, .002f, z - deep, half, .018f, z + deep, false);
        }

        private void Television(float x, float wide)
        {
            Soft(_wood, x - wide / 2, .16f, .02f, x + wide / 2, .52f, .44f, .01f);
            Put(Black, x - wide / 2 + .1f, 0, .08f, x + wide / 2 - .1f, .16f, .38f, false);
            for (int i = 1; i < 3; i++) Put(Black, x - wide / 2 + wide * i / 3 - .002f, .18f, .44f, x - wide / 2 + wide * i / 3 + .002f, .5f, .442f, false);
            float half = MathF.Min(.72f, wide / 2 - .05f), high = half * 2 * 9 / 16;
            Soft(Black, x - half, .85f, .03f, x + half, .85f + high, .07f, .008f, false);
            Sheet(Glow, x - half + .012f, .862f, x + half - .012f, .85f + high - .012f, .0715f);
            Lamp(x, 1.2f, .5f, .22f, true);
            Books(x - wide / 2 + .1f, .52f, .1f, 5);
            Turnery(_pillow, x + wide / 2 - .22f, .24f, 14, (.05f, .52f), (.09f, .6f), (.06f, .74f), (.035f, .78f), (.045f, .8f));
        }

        private void Fireplace(float x)
        {
            Put(_counter, x - 1.05f, 0, 0, x + 1.05f, High - .14f, .32f);
            Put(new Look(0x08080a, .6f), x - .62f, .32f, .3f, x + .62f, .86f, .325f, false);
            Soft(_dark, x - .4f, .36f, .335f, x + .34f, .43f, .4f, .03f, false);
            Soft(_dark, x - .28f, .42f, .33f, x + .42f, .48f, .375f, .028f, false);
            Sheet(new Look(0xff8a35, 1.2f, Stuff.Fire), x - .5f, .37f, x + .5f, .85f, .345f);
            Sheet(new Look(0xff8a35, .4f, Stuff.Fire), x - .42f, .37f, x + .46f, .78f, .405f);
            Put(_dark, x - .62f, .32f, .3f, x + .62f, .36f, .42f, false);
            Lamp(x, .7f, .75f, 1.3f);
            Put(_wood, x - 1.15f, 1.12f, .3f, x + 1.15f, 1.2f, .5f, false);
            Pictures(x, 1.95f, .33f, 1.4f, .8f);
            Turnery(White, x - .85f, .4f, 16, (.05f, 1.2f), (.08f, 1.28f), (.05f, 1.42f), (.03f, 1.48f));
            Turnery(_metal, x + .8f, .4f, 16, (.05f, 1.2f), (.012f, 1.22f), (.012f, 1.42f), (.03f, 1.44f));
            Soft(_counter, x - 1.2f, 0, .32f, x + 1.2f, .1f, .62f, .01f, false);
        }

        private void Shelf(float x, float wide, float high)
        {
            const float deep = .3f, thick = .025f;
            foreach (int side in new[] { -1, 1 }) Put(_wood, side < 0 ? x - wide / 2 : x + wide / 2 - thick, 0, 0, side < 0 ? x - wide / 2 + thick : x + wide / 2, high, deep, false);
            Put(_wood, x - wide / 2, 0, 0, x + wide / 2, high, .012f, false);
            Mind(Out(x - wide / 2, 0, 0), Out(x + wide / 2, high, deep), _wood, true);
            int rows = (int)MathF.Round(high / .38f);
            for (int r = 0; r <= rows; r++)
            {
                float y = .04f + r * (high - .04f - thick) / rows;
                Put(_wood, x - wide / 2, y, 0, x + wide / 2, y + thick, deep, false);
                if (r == rows) break;
                if (_luck.Next() < .75f) Books(x - wide / 2 + .05f, y + thick, .08f, 3 + _luck.Below((int)(wide / .06f) - 4));
                if (_luck.Next() < .5f) Turnery(_luck.Next() < .5f ? White : _pillow, x + wide / 2 - .16f, .16f, 14, (.04f, y + thick), (.07f, y + .1f), (.045f, y + .2f), (.03f, y + .22f));
            }
        }

        private void Books(float x, float y, float z, int count)
        {
            uint[] backs = { 0x2b4560, 0x6b2a2c, 0xcfc6b2, 0x35523f, 0x2a2c2f, 0xa5563c, 0x8c8a80, 0xb8923f };
            for (int i = 0; i < count; i++)
            {
                float thick = .025f + _luck.Next() * .025f, high = .19f + _luck.Next() * .09f;
                Put(new Look(backs[_luck.Below(backs.Length)], .75f), x, y, z, x + thick, y + high, z + .17f, false);
                x += thick + .002f;
            }
        }

        private void Bed(float x, float wide)
        {
            float half = wide / 2, length = 2.05f;
            Soft(Plan.Class == 0 ? _wood : _cloth, x - half - .06f, .3f, 0, x + half + .06f, Plan.Class == 2 ? 1.35f : 1.1f, .1f, .035f);
            Soft(_wood, x - half - .03f, .12f, .06f, x + half + .03f, .32f, length + .05f, .02f);
            Soft(_linen, x - half, .3f, .08f, x + half, .55f, length + .02f, .07f, false);
            Soft(_cover, x - half - .05f, .3f, .72f, x + half + .05f, .61f, length + .08f, .08f, false);
            Soft(_linen, x - half - .045f, .52f, .62f, x + half + .045f, .632f, .92f, .035f, false);
            int pillows = wide > 1.2f ? 2 : 1;
            float each = (wide - .1f) / pillows;
            for (int i = 0; i < pillows; i++) Soft(_linen, x - half + .05f + i * each + .03f, .53f, .12f, x - half + .05f + (i + 1) * each - .03f, .7f, .56f, .08f, false);
            if (Plan.Class > 0) Soft(_pillow, x - .28f, .56f, .5f, x + .28f, .86f, .66f, .07f, false);
        }

        private void Nightstand(float x)
        {
            Soft(_wood, x - .23f, .12f, .02f, x + .23f, .5f, .42f, .012f);
            Put(_metal, x - .05f, .34f, .42f, x + .05f, .352f, .44f, false);
            TableLamp(x, .5f, .2f);
        }

        private void TableLamp(float x, float y, float z)
        {
            Turnery(_metal, x, z, 14, (.07f, y), (.07f, y + .015f), (.012f, y + .03f), (.012f, y + .27f));
            Turnery(Shade, x, z, 20, (.13f, y + .24f), (.095f, y + .43f));
            Lamp(x, y + .34f, z + .02f, .55f);
        }

        private void FloorLamp(float x, float z)
        {
            Turnery(Black, x, z, 18, (.0f, .02f), (.14f, .02f), (.14f, 0));
            Turnery(Plan.Class == 2 ? _metal : Black, x, z, 8, (.012f, .02f), (.012f, 1.5f));
            Turnery(Shade, x, z, 24, (.21f, 1.42f), (.16f, 1.72f));
            Lamp(x, 1.62f, z + .03f, 1.5f);
        }

        private void Pendant(float x, float z, float y, float strength)
        {
            Turnery(Black, x, z, 6, (.005f, y + .16f), (.005f, High));
            Turnery(_metal, x, z, 22, (.14f, y), (.12f, y + .1f), (.03f, y + .19f), (.0f, y + .19f));
            Turnery(Bulb, x, z, 18, (.0f, y + .01f), (.1f, y + .012f), (.12f, y + .04f));
            Lamp(x, y - .06f, z, strength);
        }

        private void Downlight(float x, float z, float strength)
        {
            _to = Ceiling;
            Turnery(Bulb, x, z, 14, (.0f, High - .003f), (.045f, High - .003f));
            Turnery(_trim, x, z, 14, (.045f, High - .006f), (.06f, High - .003f));
            _to = Shape;
            Lamp(x, High - .3f, z, strength);
        }

        private void Downlights(in Room room, float strength)
        {
            int across = Math.Max(2, (int)(room.Wide / 3f));
            for (int i = 0; i < across; i++) foreach (float part in new[] { .25f, .75f }) Downlight(room.Left + room.Wide * (i + .5f) / across, room.Near + room.Deep * part, strength);
        }

        private void Dining(int seats)
        {
            float half = seats == 2 ? .36f : seats == 4 ? .4f : .5f, length = seats == 2 ? .36f : seats == 4 ? .65f : 1f;
            Soft(_wood, -half, .71f, -length, half, .75f, length, .012f);
            foreach (int side in new[] { -1, 1 }) foreach (int to in new[] { -1, 1 }) Put(Black, side * (half - .07f) - .02f, 0, to * (length - .08f) - .02f, side * (half - .07f) + .02f, .71f, to * (length - .08f) + .02f, false);
            Mind(Out(-half, 0, -length), Out(half, .75f, length), _wood, true);
            (float x, float z, int turn) = (_x, _z, _turn);
            for (int i = 0; i < seats; i++)
            {
                int side = i % 2 == 0 ? -1 : 1, row = i / 2, rows = seats / 2;
                float along = -length + 2 * length * (row + .5f) / rows;
                Vector3 place = Out(side * (half + .42f), 0, along);
                At(place.X, place.Z, turn + (side < 0 ? 1 : 3));
                Chair();
                At(x, z, turn);
            }
            Pendant(0, 0, 1.55f, 1.1f);
            Turnery(White, 0, 0, 20, (.05f, .75f), (.13f, .8f), (.125f, .805f), (.0f, .77f));
        }

        private void Sideboard(float x, float wide)
        {
            Soft(_dark, x - wide / 2, .14f, .02f, x + wide / 2, .8f, .45f, .01f);
            foreach (int side in new[] { -1, 1 }) Put(_metal, x + side * (wide / 2 - .1f) - .015f, 0, .06f, x + side * (wide / 2 - .1f) + .015f, .14f, .4f, false);
            for (int i = 0; i < 3; i++) Put(_metal, x - wide / 2 + wide * (i + .5f) / 3 - .06f, .6f, .45f, x - wide / 2 + wide * (i + .5f) / 3 + .06f, .612f, .465f, false);
            Turnery(White, x - wide / 2 + .3f, .24f, 18, (.05f, .8f), (.11f, .9f), (.1f, 1.02f), (.035f, 1.1f), (.045f, 1.14f));
            Turnery(_metal, x + wide / 2 - .3f, .24f, 14, (.07f, .8f), (.012f, .82f), (.012f, 1.08f));
            Turnery(Shade, x + wide / 2 - .3f, .24f, 18, (.15f, 1.06f), (.1f, 1.28f));
            Lamp(x + wide / 2 - .3f, 1.17f, .3f, .4f);
        }

        /// <summary>A grand piano with its lid up. The keys are towards the street, and so is the stool.</summary>
        private void Piano()
        {
            const float left = -.74f, near = -.55f, far = 1.25f, low = .66f, high = .98f;
            const int parts = 16;
            Look lacquer = new Look(0x0b0b0d, .04f);

            // The left side is straight, the right side swings in.
            static float Side(float part) => part < .25f ? .74f : -.12f + .86f * MathF.Pow(MathF.Max(0, MathF.Cos((part - .25f) / .75f * MathF.PI / 2)), 1.1f) * (1 - .35f * MathF.Sin((part - .25f) / .75f * MathF.PI));
            void Layer(in Look look, float y, float lift, float inset, bool isUnder = false)
            {
                int first = _to.Places.Count;
                float slope = MathF.Sqrt(1 + lift * lift);
                Vector3 normal = Turned(new Vector3(-lift / slope, 1 / slope, 0)) * (isUnder ? -1 : 1);
                for (int i = 0; i <= parts; i++)
                {
                    float part = i / (float)parts, z = near + (far - near) * part, right = Side(part) - inset;
                    _to.Add(Out(left + inset, y, z), normal, look.Color, new Vector2(left, z));
                    _to.Add(Out(right, y + (right - left) * lift, z), normal, look.Color, new Vector2(right, z));
                }
                for (int i = 0; i < parts; i++) _to.Quad(first + 2 * i, first + 2 * i + 1, first + 2 * i + 3, first + 2 * i + 2);
            }
            for (int i = 0; i < parts; i++)
            {
                (float a, float b) = (i / (float)parts, (i + 1) / (float)parts);
                (Vector3 p, Vector3 q) = (Out(Side(a), low, near + (far - near) * a), Out(Side(b), low, near + (far - near) * b));
                Vector3 normal = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, q - p));
                if (Vector3.Dot(normal, Turned(Vector3.UnitX)) < 0) normal = -normal;
                int first = _to.Places.Count;
                foreach ((Vector3 place, float y) in new[] { (p, low), (q, low), (q, high), (p, high) }) _to.Add(new Vector3(place.X, y, place.Z), normal, lacquer.Color, new Vector2(a, y));
                _to.Quad(first, first + 1, first + 2, first + 3);
            }
            Put(lacquer, left - .02f, low, near, left, high, far, false);
            Put(lacquer, left, low, far - .02f, Side(1), high, far, false);
            Put(lacquer, left, low, near, .74f, high, near + .02f, false);
            Layer(new Look(0xb98a3e, .25f, Stuff.Metal), high - .07f, 0, .03f);
            Layer(lacquer, high + .015f, .62f, 0);
            Layer(lacquer, high, .62f, 0, true);
            Put(Black, .3f, high - .05f, .1f, .315f, high + .62f, .115f, false);

            // The keys.
            Put(lacquer, left - .02f, .6f, near - .26f, .76f, .69f, near + .01f, false);
            Put(White, left + .05f, .69f, near - .2f, .69f, .705f, near, false);
            for (int i = 0; i < 51; i++) if (i % 7 != 2 && i % 7 != 6) Put(Black, left + .05f + (i + 1) * 1.38f / 52 - .006f, .705f, near - .12f, left + .05f + (i + 1) * 1.38f / 52 + .006f, .715f, near, false);
            foreach (float side in new[] { left - .02f, .7f }) Put(lacquer, side, .6f, near - .26f, side + .06f, .8f, near + .01f, false);
            foreach ((float x, float z) in new[] { (left + .12f, near + .1f), (.6f, near + .1f), (left + .25f, far - .3f) }) Turnery(lacquer, x, z, 12, (.03f, 0), (.045f, .3f), (.06f, low));
            Mind(Out(left, 0, near - .26f), Out(.74f, high, far - .5f), lacquer, true);
            Mind(Out(left, 0, far - .5f), Out(.2f, high, far), lacquer, true);

            Soft(Black, -.38f, .43f, near - .82f, .38f, .5f, near - .48f, .03f, false);
            foreach (int side in new[] { -1, 1 }) foreach (float z in new[] { near - .78f, near - .53f }) Put(lacquer, side * .33f - .018f, 0, z - .018f, side * .33f + .018f, .43f, z + .018f, false);
            Mind(Out(-.38f, 0, near - .82f), Out(.38f, .5f, near - .48f), Black, true);
        }

        private void Chair()
        {
            Soft(_cloth, -.22f, .42f, .02f, .22f, .49f, .46f, .03f);
            Soft(_cloth, -.21f, .5f, 0, .21f, .92f, .06f, .028f, false);
            foreach (int side in new[] { -1, 1 }) foreach (float to in new[] { .05f, .42f }) Put(_dark, side * .19f - .014f, 0, to - .014f, side * .19f + .014f, to < .1f ? .7f : .43f, to + .014f, false);
        }

        private void Desk(float x, float wide)
        {
            Soft(_wood, x - wide / 2, .71f, .04f, x + wide / 2, .75f, .8f, .01f);
            foreach (int side in new[] { -1, 1 }) foreach (float to in new[] { .1f, .74f }) Put(Black, x + side * (wide / 2 - .06f) - .02f, 0, to - .02f, x + side * (wide / 2 - .06f) + .02f, .71f, to + .02f, false);
            Mind(Out(x - wide / 2, 0, 0), Out(x + wide / 2, .75f, .8f), _wood, true);
            foreach (int side in new[] { -1, 1 })
            {
                float at = x + side * .36f;
                Put(Black, at - .1f, .75f, .16f, at + .1f, .762f, .34f, false);
                Put(Black, at - .02f, .76f, .2f, at + .02f, .95f, .23f, false);
                Soft(Black, at - .33f, .92f, .23f, at + .33f, 1.3f, .26f, .006f, false);
                Sheet(Glow, at - .32f, .93f, at + .32f, 1.29f, .262f);
            }
            Put(Black, x - .2f, .75f, .5f, x + .2f, .765f, .63f, false);
            Lamp(x, 1.1f, .55f, .3f, true);
            TableLamp(x + wide / 2 - .16f, .75f, .25f);
            Soft(_cloth, x - .25f, .44f, 1f, x + .25f, .53f, 1.46f, .035f);
            Soft(_cloth, x - .24f, .58f, 1.42f, x + .24f, 1.1f, 1.5f, .035f, false);
            Turnery(Black, x, 1.23f, 10, (.28f, .03f), (.03f, .1f), (.025f, .44f));
        }

        private void Wardrobe(float x, float wide)
        {
            float high = MathF.Min(2.3f, High - .2f);
            Mind(Out(x - wide / 2, 0, 0), Out(x + wide / 2, high, .58f), _front, true);
            Put(_dark, x - wide / 2 + .02f, 0, .03f, x + wide / 2 - .02f, .08f, .54f, false);
            int doors = Math.Max(2, (int)MathF.Round(wide / .5f));
            for (int i = 0; i < doors; i++)
            {
                float left = x - wide / 2 + wide * i / doors;
                Soft(Plan.Class == 0 ? _wood : _trim, left + .003f, .08f, .005f, left + wide / doors - .003f, high, .58f, .006f, false);
                float handle = i % 2 == 0 ? left + wide / doors - .06f : left + .045f;
                Put(_metal, handle, .95f, .58f, handle + .014f, 1.25f, .61f, false);
            }
        }

        private void Pictures(float x, float y, float z, float wide, float high)
        {
            Put(Plan.Class == 2 ? _metal : Black, x - wide / 2, y - high / 2, z, x + wide / 2, y + high / 2, z + .03f, false);
            Sheet(new Look(_luck.Next() < .5f ? 0x2d4a6bu : 0xa5563cu, _luck.Next(), Stuff.Painting), x - wide / 2 + .025f, y - high / 2 + .025f, x + wide / 2 - .025f, y + high / 2 - .025f, z + .032f);
        }

        private void Plant(float x, float z, float size)
        {
            Turnery(Pot, x, z, 20, (.13f * size, 0), (.18f * size, .34f * size), (.165f * size, .34f * size), (.16f * size, .29f * size), (.0f, .29f * size));
            Mind(Out(x - .17f * size, 0, z - .17f * size), Out(x + .17f * size, .4f, z + .17f * size), Pot, true);
            for (int i = 0; i < 34; i++)
            {
                float angle = i * 2.4f + _luck.Next() * .5f, reach = (.16f + _luck.Next() * .34f) * size, high = (.55f + _luck.Next() * .8f) * size, broad = .075f * size;
                (float cos, float sin) = (MathF.Cos(angle), MathF.Sin(angle));
                Vector3 Leaf(float far, float up) // Bends away from the walls.
                {
                    Vector3 place = Out(x + cos * reach * far, up, z + sin * reach * far);
                    float broad_ = broad + .02f;
                    return new Vector3(Math.Clamp(place.X, broad_, Wide - broad_), up, Math.Clamp(place.Z, broad_, Deep - broad_));
                }
                Vector3 foot = Out(x, .28f * size, z), middle = Leaf(.45f, high * .86f), tip = Leaf(1.25f, high * .95f), aside = new Vector3(-sin, 0, cos) * broad;
                Vector3 normal = Vector3.Normalize(new Vector3(cos * .5f, .9f, sin * .5f));
                int first = _to.Places.Count;
                _to.Add(foot, normal, Green.Color, new Vector2(.5f, 0));
                _to.Add(middle + aside, normal, Green.Color, new Vector2(1, .6f));
                _to.Add(tip, normal, Green.Color, new Vector2(.5f, 1));
                _to.Add(middle - aside, normal, Green.Color, new Vector2(0, .6f));
                _to.Quad(first, first + 1, first + 2, first + 3);
            }
        }
    }
}
