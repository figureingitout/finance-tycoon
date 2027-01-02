using System;
using System.Collections.Generic;
using System.Numerics;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Which casino it is: the three everybody may visit, then the four sizes a player can own.</summary>
    public enum WalkHouse
    {
        None = 0, BrassMagpie = 1, MarigoldCourt = 2, MidnightOrchard = 3, CardRoom = 4, Casino = 5, Resort = 6, City = 7,
    }

    /// <summary>A table, or a row of machines, where one can play.</summary>
    public readonly struct WalkTable
    {
        public readonly CasinoGame Game;

        /// <summary>The box around it, from the floor to what is on top.</summary>
        public readonly Vector3 Low, High;

        public WalkTable(CasinoGame game, Vector3 low, Vector3 high)
        {
            (Game, Low, High) = (game, low, high);
        }

        /// <summary>The place on it that is nearest to somebody.</summary>
        public (float X, float Z) Nearest(float x, float z) => (Math.Clamp(x, Low.X, High.X), Math.Clamp(z, Low.Z, High.Z));

        /// <summary>What somebody there looks at: near them, but not right at the edge.</summary>
        internal (float X, float Z) Inner(float x, float z)
        {
            (float sideX, float sideZ) = (MathF.Min(.5f, (High.X - Low.X) / 2), MathF.Min(.5f, (High.Z - Low.Z) / 2));
            return (Math.Clamp(x, Low.X + sideX, High.X - sideX), Math.Clamp(z, Low.Z + sideZ, High.Z - sideZ));
        }
    }

    /// <summary>The insides of the casinos. They look like the pictures on the pages of the casinos, which art/casinos.py makes.</summary>
    public sealed partial class WalkHome
    {
        /// <summary>The house with this picture, see CasinoView.Picture.</summary>
        internal static WalkHouse HouseOf(string picture) => picture switch
        {
            "marigold_court" => WalkHouse.MarigoldCourt, "midnight_orchard" => WalkHouse.MidnightOrchard, "card_room" => WalkHouse.CardRoom, "casino" => WalkHouse.Casino, "casino_resort" => WalkHouse.Resort, "casino_city" => WalkHouse.City, _ => WalkHouse.BrassMagpie,
        };

        /// <summary>Where one can play, and what.</summary>
        public readonly List<WalkTable> Tables = new List<WalkTable>();

        private static readonly Look Body = new Look(0x16181e, .3f), Chrome = new Look(0xc9ced6, .15f, Stuff.Metal), Leather = new Look(0x2a1511, .4f), Brass = new Look(0xc98a35, .2f, Stuff.Metal), Paper = new Look(0xf6f2e8, .4f, Stuff.Print);
        private static readonly uint[] MachineColors = { 0xc3203a, 0x1f6fd0, 0xd99a1f, 0x7a35c2, 0x1a9a62 }, ChipColors = { 0xa3192c, 0x1c6a45, 0x17191e, 0x20498a, 0x5b2f86, 0xc99a3c }, Buttons = { 0xff4d3a, 0xffd24a, 0xffd24a, 0x5dff9a }, Spirits = { 0x8a4a14, 0x2f5a34, 0xc9a45a, 0x5a1a1c, 0xb9c4c4, 0x24405c };
        private static readonly int[] Sitters = { 0, 3, 1 };

        /// <summary>Of the felt, the seats and the letters on the wall.</summary>
        private Look _felt, _seat, _neon;

        private static (float Wide, float Deep, float High) HallOf(WalkHouse house) => house switch
        {
            WalkHouse.MarigoldCourt => (22, 19, 6.2f),
            WalkHouse.MidnightOrchard => (20, 17, 4.4f),
            WalkHouse.CardRoom => (13, 11.5f, 3.4f),
            WalkHouse.Resort => (26, 21, 5.4f),
            WalkHouse.City => (26, 21, 5.4f),
            _ => (24, 20, 4.4f),
        };

        /// <summary>Wall, a second color for it, floor, wood, ceiling, felt, seats and letters.</summary>
        private static uint[] PaintsOf(WalkHouse house) => house switch
        {
            WalkHouse.MarigoldCourt => new uint[] { 0xe2d3b6, 0x3a2b1c, 0xdccfb8, 0x3a2415, 0xe9dcc2, 0x7a1420, 0xd98a2b, 0xffd9a0 },
            WalkHouse.MidnightOrchard => new uint[] { 0x1a2233, 0x131a2a, 0x141a28, 0x3a2415, 0x14161c, 0x27408a, 0x1f3766, 0xffc878 },
            WalkHouse.CardRoom => new uint[] { 0x6b3a30, 0x24201e, 0x6b4a33, 0x4a2b1a, 0x2a2624, 0x14573f, 0x7a1c24, 0xffc87a },
            WalkHouse.Casino => new uint[] { 0x1f3d33, 0x14261f, 0x123026, 0x5a3520, 0x191c1b, 0x14573f, 0x8a6a2c, 0xffd28a },
            WalkHouse.Resort => new uint[] { 0xcfc4ae, 0x1f4a52, 0x12343c, 0x5a3a24, 0xd8cfbd, 0x1d5b66, 0x2b6a70, 0xfff0d0 },
            WalkHouse.City => new uint[] { 0x2a1f45, 0x1b1430, 0x1c1236, 0x2b2430, 0x15121c, 0x4a2380, 0x7a35c2, 0xff9ad8 },
            _ => new uint[] { 0x4a1420, 0x2c0c14, 0x4a1020, 0x6b3a1a, 0x241a1c, 0x14573f, 0x7a1c26, 0xff9a3a },
        };

        private void Casino()
        {
            Rooms.Add(new Room("hall", 0, 0, Wide, Deep));
            switch (Plan.House)
            {
                case WalkHouse.MarigoldCourt: Court(); break;
                case WalkHouse.MidnightOrchard: Orchard(); break;
                case WalkHouse.CardRoom: CardRoom(); break;
                default: Hall(); break;
            }
            At(0, 0, 0);
        }

        // ---- The four kinds of rooms -----------------------------------------------------------------------

        private void CasinoShell(bool hasView)
        {
            At(0, 0, 0);
            Put(_floor, -.1f, -.2f, -.1f, Wide + .1f, 0, Deep + .1f);
            _to = Ceiling;
            Put(_ceilingLook, -Outer, High, -Outer, Wide + Outer, High + .2f, Deep + Outer);
            _to = Shape;
            float middle = Wide / 2;
            var none = new List<(float, float, float, float)>();
            Wall(0, -Outer / 2, -Outer, Wide + Outer, Outer, hasView ? none : new List<(float, float, float, float)> { (middle - 1.25f, middle + 1.25f, 0, 2.75f) }, !hasView);
            Wall(0, Deep + Outer / 2, -Outer, Wide + Outer, Outer, hasView ? new List<(float, float, float, float)> { (.3f, Wide - .3f, .16f, High - .35f) } : none, false);
            foreach (float side in new[] { -Outer / 2, Wide + Outer / 2 }) Wall(1, side, -Outer, Deep + Outer, Outer, none, false);
            if (!hasView)
            {
                At(middle, 0, 0);
                Put(Black, -.03f, 0, -.08f, .03f, 2.75f, -.03f, false); // Two halves of glass.
                Put(new Look(0x26282b, 1, Stuff.Rug), -1.3f, .002f, .1f, 1.3f, .014f, 1.5f, false);
                return;
            }

            // High up in the building one comes out of an elevator.
            At(middle, 0, 0);
            Put(_dark, -1.5f, 0, 0, 1.5f, 2.75f, .05f, false);
            foreach (int side in new[] { -1, 1 }) Put(Brass, side < 0 ? -.98f : .01f, .02f, .05f, side < 0 ? -.01f : .98f, 2.4f, .065f, false);
            Put(Glows, -.98f, 2.46f, .05f, .98f, 2.5f, .07f, false);
        }

        /// <summary>The Brass Magpie, and with other colors the larger ones to own.</summary>
        private void Hall()
        {
            CasinoShell(false);
            float middle = Wide / 2;
            bool isGrand = Plan.House == WalkHouse.Resort || Plan.House == WalkHouse.City;

            // Lines of light under the ceiling, and small lamps between them.
            for (int i = 0; i < 3; i++)
            {
                float z = Deep * (.2f + .3f * i);
                _to = Ceiling;
                Put(Panel, .6f, High - .06f, z - .05f, Wide - .6f, High - .03f, z + .05f, false);
                _to = Shape;
                for (int k = 0; k < 5; k++) Lamps.Add((new Vector3(Wide * (k + .5f) / 5, High - .4f, z), new Vector3(1f, .8f, .6f) * 2.4f));
                for (int k = 0; k < 7; k++) Star(Wide * (k + .5f) / 7, z + Deep * .14f);
            }

            // The name on the back wall, and in front of it what the house is known for.
            At(middle, Deep, 2);
            Sign(Plan.Name, 0, High * .62f + .35f, .02f, .62f, 9.5f);
            if (Plan.House == WalkHouse.BrassMagpie) Magpie(0, 1.3f);
            else
            {
                Column(0, 1.3f, .52f, 1.1f, Brass);
                Light(Plan.House == WalkHouse.City ? WalkPrint.Suit(1) : WalkPrint.Suit(0), new Look(Plan.House == WalkHouse.City ? 0xffffffu : 0xffd28au, 1.7f, Stuff.Bright), new Vector3(.55f, 1.15f, 1.3f), new Vector3(-.55f, 1.15f, 1.3f), new Vector3(.55f, 2.25f, 1.3f));
            }
            Lamps.Add((new Vector3(middle, 3.3f, Deep - 2.2f), new Vector3(1f, .74f, .45f) * 1.3f));

            // Machines on both sides of the way to it, back to back.
            int each = (int)((middle - 2.6f - 1) / .78f), kind = 0;
            foreach (float z in new[] { Deep - 9.4f, Deep - 4.4f })
            {
                foreach (int side in new[] { -1, 1 })
                {
                    float x = middle + side * (2.6f + each * .78f / 2);
                    Row(x, z, 2, each, ref kind, z > Deep - 5 ? 2 : 1);
                    Row(x, z + .62f, 0, each, ref kind, 1);
                    Spot(CasinoGame.Slots, x - each * .39f, z - .5f, x + each * .39f, z + 1.1f, 1.95f);
                }
            }

            foreach ((float x, float z) in new[] { (middle + .9f, 5.3f), (6.9f, 4f), (Wide - 5.6f, 4.8f) }) Lamps.Add((new Vector3(x, 3, z), new Vector3(1f, .84f, .64f) * 2.2f));
            Roulette(middle + .9f, 5.3f, 2, 2);
            Blackjack(6.9f, 4.3f, 2, 5, 0b01010);
            if (isGrand) Blackjack(6.9f, 8.1f, 2, 5, 0b00100);
            Poker(Wide - 5.6f, 4.8f, 2, 0b101101);
            Bar(0, 5.1f, 1, 5.4f);
            Cashier(Wide, 9.3f, 3);
            At(0, 0, 0);
            foreach ((float x, float z) in new[] { (middle - 2.2f, .6f), (middle + 2.2f, .6f), (Wide - .7f, .7f), (.7f, .8f) }) Plant(x, z, 1.35f);
            if (!isGrand) return;
            foreach (float z in new[] { 2.4f, Deep - 6.9f }) foreach (int side in new[] { -1, 1 }) Column(middle + side * 2.9f, z, .24f, High, Plan.House == WalkHouse.City ? _accent : _trim);
        }

        /// <summary>Marigold Court: light stone, columns, orange curtains and a large chandelier.</summary>
        private void Court()
        {
            CasinoShell(false);
            float middle = Wide / 2;
            Disc(_rug, new Vector3(middle, .012f, 8.6f), 4.1f, 72);
            Ring(new Look(0xd9a53a, .6f, Stuff.Cloth), middle, 8.6f, 3.72f, 3.86f, .015f, 72);
            At(middle, 8.6f, 0);
            Chandelier2(High - 2.1f);

            // The back wall: curtains between columns, and the sign in the middle.
            At(middle, Deep, 2);
            foreach (float x in new[] { -5.1f, -1.75f, 1.75f, 5.1f }) Column(x, .5f, .3f, High - .75f, new Look(0xdcc79a, .25f, Stuff.Marble));
            Put(_trim, -5.9f, High - .75f, 0, 5.9f, High - .35f, .9f, false);
            Put(Gold, -5.92f, High - .42f, 0, 5.92f, High - .36f, .92f, false);
            foreach (int side in new[] { -1, 1 }) Folds(side < 0 ? -4.75f : 2.1f, side < 0 ? -2.1f : 4.75f, .16f, High - .78f);
            Put(_accent, -1.35f, 0, .01f, 1.35f, High - .75f, .06f, false);
            Light(WalkPrint.Flower, new Look(0xffe2b0, 1.5f, Stuff.Bright), new Vector3(.52f, 3.35f, .07f), new Vector3(-.52f, 3.35f, .07f), new Vector3(.52f, 4.39f, .07f));
            string[] words = Plan.Name.ToUpperInvariant().Split(' ');
            for (int i = 0; i < words.Length; i++) Sign(words[i], 0, 2.85f - i * .5f, .07f, .36f, 2.3f);

            Blackjack(middle, 8.1f, 2, 5, 0b00010, 1.15f);
            Blackjack(4.1f, 12.9f, 2, 3, 0b010);
            Poker(Wide - 4.4f, 12.6f, 2, 0b010010);
            Roulette(Wide - 4.3f, 5.2f, 2, 1);
            Bar(0, 6.6f, 1, 4.6f);
            int kind = 0;
            foreach (float z in new[] { Deep - .5f })
            {
                foreach (int side in new[] { -1, 1 })
                {
                    float x = middle + side * 8.2f;
                    Row(x, z, 2, 5, ref kind, 1);
                    Spot(CasinoGame.Slots, x - 1.95f, z - .5f, x + 1.95f, z + .4f, 1.95f);
                }
            }
            At(0, 0, 0);
            foreach ((float x, float z) in new[] { (middle - 2.4f, .9f), (middle + 2.4f, .9f), (1.1f, 10.4f), (Wide - 1.1f, 9.4f) }) Marigolds(x, z);
            foreach ((float x, float z) in new[] { (4, 3.5f), (Wide - 4, 4.6f), (4, 12.4f), (Wide - 4, 12.2f), (middle, 14.8f), (middle, 3.2f) }) Downlight(x, z, 2.6f);
        }

        /// <summary>The Midnight Orchard: high over the city, dark and quiet, with small trees full of lights.</summary>
        private void Orchard()
        {
            CasinoShell(true);
            float middle = Wide / 2;
            Disc(_rug, new Vector3(middle, .012f, 8.4f), 3.3f, 72);
            Ring(new Look(0xc99a3c, .6f, Stuff.Cloth), middle, 8.4f, 2.95f, 3.05f, .015f, 72);
            Blackjack(middle, 7.9f, 2, 3, 0b001, 1.15f);
            Shade2(middle, 8.3f, 2.75f, 3.4f);
            Roulette(4.2f, 8.2f, 1, 1);
            Shade2(4.2f, 8.2f, 2.75f, 2.9f);
            Poker(Wide - 4.1f, 8.3f, 3, 0b010010);
            Shade2(Wide - 4.1f, 8.3f, 2.75f, 2.9f);
            At(0, 0, 0);
            foreach ((float x, float z) in new[] { (middle - 4.1f, 12.9f), (middle + 4.1f, 12.9f), (2.3f, 14.9f), (Wide - 2.3f, 14.9f), (middle - 3.2f, 2.2f), (middle + 3.2f, 2.2f) }) Tree(x, z);
            int kind = 0;
            foreach (int side in new[] { -1, 1 })
            {
                float x = middle + side * 6.6f;
                Row(x, .5f, 0, 5, ref kind, 1);
                Spot(CasinoGame.Slots, x - 1.95f, .1f, x + 1.95f, 1, 1.95f);
            }

            foreach (int side in new[] { 1, 3 })
            {
                // Long lines of light low on both walls, and pictures over them.
                At(side == 1 ? 0 : Wide, Deep / 2, side);
                Put(Glows, -Deep / 2 + .4f, .25f, .005f, Deep / 2 - .4f, .28f, .03f, false);
                foreach (float x in new[] { -5f, 0, 5f })
                {
                    Pictures(x, 2.1f, .014f, 2.2f, 1.4f);
                    Lamps.Add((Out(x, 3.2f, .9f), new Vector3(1f, .78f, .5f) * .9f));
                }
            }

            // The name hangs in front of the window.
            At(middle, Deep - .5f, 2);
            Sign(Plan.Name, 0, High - .85f, .02f, .42f, 7);
            At(0, 0, 0);
            Put(Glows, .3f, .02f, Deep - .1f, Wide - .3f, .05f, Deep - .06f, false);
        }

        /// <summary>A room with bricks, two tables for cards, a wheel and a few machines.</summary>
        private void CardRoom()
        {
            CasinoShell(false);
            float middle = Wide / 2;
            At(middle, Deep, 2);
            Sign(Plan.Name, 0, 2.55f, .02f, .36f, 5.6f);
            for (int i = 0; i < 4; i++)
            {
                float x = (i < 2 ? -1 : 1) * (i % 3 == 0 ? 5.1f : 4.1f);
                Light(WalkPrint.Suit(i), new Look(0xffffff, 1.3f, Stuff.Bright), new Vector3(x + .3f, 2.25f, .02f), new Vector3(x - .3f, 2.25f, .02f), new Vector3(x + .3f, 2.85f, .02f));
            }
            Poker(3.9f, 7.2f, 2, 0b101101);
            Shade2(3.9f, 7, 2.15f, 2.3f);
            Blackjack(9.3f, 7.4f, 2, 5, 0b01010);
            Shade2(9.3f, 7.7f, 2.15f, 2.3f);
            Roulette(9.6f, 3.1f, 2, 1);
            Shade2(9.6f, 3.1f, 2.15f, 2.3f);
            int kind = 0;
            Row(0.45f, 3.4f, 1, 5, ref kind, 1);
            Spot(CasinoGame.Slots, 0, 1.45f, .9f, 5.35f, 1.95f);
            At(0, 0, 0);
            Plant(middle - 1.9f, .6f, 1.1f);
            Plant(Wide - .6f, Deep - .6f, 1.2f);
            Spots(3, 3, .5f);
        }

        // ---- Tables ----------------------------------------------------------------------------------------

        /// <summary>Remembers where a game is, in meters of the room.</summary>
        private void Spot(CasinoGame game, float left, float near, float right, float far, float high = 1) => Tables.Add(new WalkTable(game, new Vector3(left, 0, near), new Vector3(right, high, far)));

        private void SpotHere(CasinoGame game, float x0, float z0, float x1, float z1)
        {
            (Vector3 a, Vector3 b) = (Out(x0, 0, z0), Out(x1, 0, z1));
            Spot(game, MathF.Min(a.X, b.X), MathF.Min(a.Z, b.Z), MathF.Max(a.X, b.X), MathF.Max(a.Z, b.Z));
        }

        /// <summary>Somebody who sits, with the hands on a table in front. The angle is in degrees: 0 looks out to the front, 90 to the side where x grows.</summary>
        private void Sit(float x, float z, float degrees, float seat, float hands)
        {
            (Vector3 at, Vector3 way) = (Out(x, 0, z), Turned(new Vector3(MathF.Sin(degrees * MathF.PI / 180), 0, MathF.Cos(degrees * MathF.PI / 180))));
            People.Add(new WalkWho(at.X, at.Z, MathF.Atan2(way.Z, way.X), Sitters[_luck.Below(Sitters.Length)], seat, hands));
        }

        /// <summary>Whoever deals. Stands behind the table and looks to the front.</summary>
        private void Dealer(float x, float z, float hands)
        {
            (Vector3 at, Vector3 way) = (Out(x, 0, z), Turned(Vector3.UnitZ));
            People.Add(new WalkWho(at.X, at.Z, MathF.Atan2(way.Z, way.X), 0, 0, hands));
            Blocks.Add(new Block(at + new Vector3(-.2f, 0, -.2f), at + new Vector3(.2f, 1.7f, .2f), new Vector3(.15f), true));
        }

        /// <summary>Straight where the dealer stands, round where the guests sit.</summary>
        /// <param name="taken">One bit for each seat that somebody sits on.</param>
        private void Blackjack(float x, float z, int turn, int seats, int taken, float size = 1)
        {
            const float high = .92f;
            const int parts = 40;
            At(x, z, turn);
            float radius = 1.08f * size, round = .93f * size;
            Vector3 Edge(int i, float share, float up) => new Vector3(MathF.Cos(MathF.PI * i / parts) * radius * share, up, MathF.Sin(MathF.PI * i / parts) * round * share);
            int first = _to.Places.Count;
            void Felt(Vector3 at) => _to.Add(Out(at.X, at.Y, at.Z), Vector3.UnitY, _felt.Color, WalkPrint.Blackjack.At(.5f - at.X / (2.45f * size), 1 - at.Z / (.902f * size)));
            Felt(new Vector3(0, high, 0));
            for (int i = 0; i <= parts; i++) Felt(Edge(i, .97f, high));
            for (int i = 0; i < parts; i++) _to.Triangles.AddRange(new[] { first, first + 1 + i, first + 2 + i });
            for (int i = 0; i < parts; i++) Tube(Edge(i, 1, high), Edge(i + 1, 1, high), .055f, Leather, 8);
            Tube(new Vector3(-radius, high - .03f, -.01f), new Vector3(radius, high - .03f, -.01f), .035f, Leather, 8);
            for (int i = 0; i < parts; i++) Side(_dark, Edge(i, .97f, high - .13f), Edge(i + 1, .97f, high - .13f), .13f);
            Turnery(_dark, 0, round * .4f, 24, (.46f, 0), (.46f, .05f), (.24f, .09f), (.2f, high - .12f));
            Mind(Out(-radius, high - .12f, -.02f), Out(radius, high + .02f, round * .55f), _felt, true);
            Mind(Out(-radius * .72f, high - .12f, round * .55f), Out(radius * .72f, high + .02f, round), _felt, true);
            Mind(Out(-.3f, 0, .1f), Out(.3f, high - .2f, .7f), _dark, true);

            // What the dealer needs.
            Put(Black, -.46f, high, .03f, .46f, high + .035f, .14f, false);
            for (int i = 0; i < 12; i++) Put(new Look(ChipColors[i * 5 % 6], .4f), -.43f + i * .072f, high + .03f, .04f, -.375f + i * .072f, high + .055f, .13f, false);
            Soft(Body, -.82f * size, high, .08f, -.68f * size, high + .12f, .3f, .02f, false);
            Card(.05f, high, .24f * size, 10, 0);
            Card(-.05f, high, .24f * size, WalkPrint.Cards, 0);
            for (int i = 0; i < seats; i++)
            {
                float angle = MathF.PI * (i + 1) / (seats + 1), ahead = MathF.Sin(angle) * round, across = MathF.Cos(angle) * radius, turned = 90 - angle * 180 / MathF.PI;
                bool isTaken = (taken >> i & 1) != 0;
                if (isTaken)
                {
                    Chips(across * .74f, high, ahead * .74f, 3 + _luck.Below(8), i);
                    for (int k = 0; k < 2; k++) Card(across * .56f + k * .03f, high + k * .002f, ahead * .56f + k * .02f, (i * 2 + k) % WalkPrint.Cards, -turned);
                    Sit(across * 1.4f, ahead * 1.44f, turned + 180, .62f, high + .03f);
                }
                CasinoChair(across * 1.43f, ahead * 1.47f, turned);
            }
            Dealer(0, -.42f, high + .04f);
            SpotHere(CasinoGame.Blackjack, -radius, 0, radius, round);
        }

        private void Roulette(float x, float z, int turn, int guests)
        {
            const float high = .9f, half = 1.5f, deep = .66f;
            At(x, z, turn);
            Soft(_wood, -half, high - .1f, -deep, half, high, deep, .02f, false);
            Soft(_wood, -half + .35f, 0, -deep + .3f, half - .35f, high - .1f, deep - .3f, .02f);
            Mind(Out(-half, high - .1f, -deep), Out(half, high + .03f, deep), _felt, true);

            // The wheel is at the left hand of whoever stands in front, the numbers are at the right.
            const float from = .72f, to = -1.42f;
            Flat(WalkPrint.Roulette, _felt, new Vector3(from, high + .003f, .56f), new Vector3(to, high + .003f, .56f), new Vector3(from, high + .003f, -.36f));
            foreach ((Vector3 a, Vector3 b) in new[] { (new Vector3(.7f, 0, deep), new Vector3(-half, 0, deep)), (new Vector3(-half, 0, deep), new Vector3(-half, 0, -deep)), (new Vector3(-half, 0, -deep), new Vector3(-.5f, 0, -deep)) }) Tube(a + new Vector3(0, high + .01f, 0), b + new Vector3(0, high + .01f, 0), .05f, Leather, 8);
            const float wheel = 1.06f, big = .41f;
            Turnery(_wood, wheel, 0, 40, (big * .9f, high), (big, high + .05f), (big * 1.02f, high + .13f), (big * .96f, high + .14f), (big * .93f, high + .1f));
            Turnery(Brass, wheel, 0, 40, (big * .985f, high + .141f), (big * .965f, high + .146f), (big * .95f, high + .141f));
            Round(WalkPrint.Wheel, new Look(0x4a2512, .2f, Stuff.Wheel), new Vector3(wheel, high + .085f, 0), big * .95f, .03f);
            Turnery(Brass, wheel, 0, 14, (.05f, high + .08f), (.02f, high + .12f), (.016f, high + .17f), (.032f, high + .19f), (.014f, high + .22f), (0, high + .225f));
            foreach ((float cx, float cz, int count) in new[] { (.1f, .1f, 4), (-.35f, -.12f, 7), (-.72f, .32f, 3), (-1.1f, .05f, 9), (-.1f, .42f, 5), (-.95f, -.2f, 6) }) Chips(cx, high, cz, count, count + 1);
            for (int i = 0; i < 6; i++) for (int k = 0; k < 2; k++) Chips(-1.0f + i * .085f, high, -.58f + k * .085f, 14, i);

            Dealer(-.55f, -deep - .3f, high + .08f);
            for (int i = 0; i < 4; i++)
            {
                float at = -1.2f + i * .62f;
                Stool(at, deep + .5f, .66f);
                if (guests > (i == 1 ? 0 : i == 3 ? 1 : 2)) Sit(at, deep + .44f, 180, .68f, high + .08f);
            }
            SpotHere(CasinoGame.Roulette, -half, -deep, half, deep);
        }

        private void Poker(float x, float z, int turn, int taken)
        {
            const float high = .84f, half = 1.35f, deep = .68f;
            const int parts = 56;
            At(x, z, turn);
            Vector3 Edge(int i, float grow, float up)
            {
                // Two half circles with straight sides between them.
                float angle = 2 * MathF.PI * i / parts, cos = MathF.Cos(angle), round = deep + grow;
                return new Vector3(cos * round + Math.Clamp(cos * 50, -1, 1) * (half - deep), up, MathF.Sin(angle) * round);
            }
            int first = _to.Places.Count;
            void Felt(Vector3 at) => _to.Add(Out(at.X, at.Y, at.Z), Vector3.UnitY, _felt.Color, WalkPrint.Poker.At(.5f - at.X / 2.6f, Math.Clamp(.5f - at.Z / .934f, 0, 1)));
            Felt(new Vector3(0, high, 0));
            for (int i = 0; i <= parts; i++) Felt(Edge(i, -.06f, high));
            for (int i = 0; i < parts; i++)
            {
                _to.Triangles.AddRange(new[] { first, first + 1 + i, first + 2 + i });
                Tube(Edge(i, 0, high + .01f), Edge(i + 1, 0, high + .01f), .07f, Leather, 8);
                Side(_dark, Edge(i, -.02f, high - .14f), Edge(i + 1, -.02f, high - .14f), .14f);
            }
            foreach (int side in new[] { -1, 1 }) Turnery(_dark, side * .6f, 0, 20, (.34f, 0), (.34f, .05f), (.16f, .09f), (.14f, high - .1f));
            Mind(Out(-half, high - .12f, -deep * .7f), Out(half, high + .04f, deep * .7f), _felt, true);
            Mind(Out(-half * .75f, high - .12f, -deep), Out(half * .75f, high + .04f, deep), _felt, true);
            for (int i = 0; i < 4; i++) Card(.38f - i * .19f, high, .01f, new[] { 1, 8, 10, 13 }[i], 0);
            Chips(0, high, -.25f, 9, 0);
            Chips(.09f, high, -.24f, 5, 2);
            Chips(.05f, high, -.17f, 7, 5);
            Put(Black, -.3f, high, -deep + .1f, .3f, high + .03f, -deep + .2f, false);

            // The dealer stands at the back in the middle, five guests have room around the front.
            (float X, float Z, float Angle)[] places = { (1.72f, -.1f, 90), (1.15f, 1.02f, 32), (.4f, 1.16f, 0), (-.4f, 1.16f, 0), (-1.15f, 1.02f, -32), (-1.72f, -.1f, -90) };
            for (int i = 0; i < places.Length; i++)
            {
                (float px, float pz, float angle) = places[i];
                CasinoChair(px * 1.02f, pz * 1.02f, angle, .06f);
                if ((taken >> i & 1) == 0) continue;
                Sit(px, pz, angle + 180, .56f, high + .05f);
                (float cx, float cz) = (px * .62f, pz * .5f);
                Card(cx, high, cz, WalkPrint.Cards, -angle);
                Card(cx + .05f, high + .002f, cz + .01f, WalkPrint.Cards, -angle + 12);
                Chips(px * .6f + .14f, high, pz * .48f, 4 + _luck.Below(9), i);
                Chips(px * .6f + .22f, high, pz * .46f, 2 + _luck.Below(9), i + 2);
            }
            Dealer(0, -deep - .32f, high + .1f);
            SpotHere(CasinoGame.Holdem, -half, -deep, half, deep);
        }

        /// <summary>A row of machines with a stool in front of each. Somebody plays at some of them.</summary>
        private void Row(float x, float z, int turn, int count, ref int kind, int guests)
        {
            const float step = .78f;
            At(x, z, turn);
            for (int i = 0; i < count; i++)
            {
                float at = (i - (count - 1) / 2f) * step;
                Machine2(at, kind++ % WalkPrint.Machines);
                Stool(at, .88f, .62f);
                if (guests > 0 && (i * 3 + kind) % 5 == 1)
                {
                    guests--;
                    Sit(at, .84f, 180, .64f, .88f);
                }
            }
            float half = count * step / 2;
            Mind(Out(-half, 0, -.3f), Out(half, 1.9f, .32f), Body, true);

            // All their screens together are a lamp.
            Vector3 glow = Out(0, 1.35f, .8f);
            Lamps.Add((glow, new Vector3(.75f, .62f, .9f) * .42f));
        }

        private void Machine2(float x, int kind)
        {
            Look glow = new Look(MachineColors[kind], 1.1f, Stuff.Lamp), trim = kind % 2 == 0 ? Brass : Chrome;
            Put(Body, x - .33f, 0, -.29f, x + .33f, .74f, .27f, false);
            Soft(Body, x - .345f, .74f, -.29f, x + .345f, .84f, .42f, .025f, false);
            Put(trim, x - .3f, .842f, .3f, x + .3f, .856f, .4f, false);
            Put(Body, x - .33f, .84f, -.29f, x + .33f, 1.87f, .14f, false);
            foreach (int side in new[] { -1, 1 }) Put(glow, x + side * .335f - .014f, .88f, .125f, x + side * .335f + .014f, 1.85f, .155f, false);
            for (int i = 0; i < 4; i++) Put(new Look(Buttons[i], 1.3f, Stuff.Lamp), x + .18f - i * .12f, .857f, .33f, x + .23f - i * .12f, .868f, .375f, false);
            Light(WalkPrint.Machine(kind), new Look(0xffffff, .5f, Stuff.Bright), new Vector3(x + .305f, 1.1f, .145f), new Vector3(x - .305f, 1.1f, .145f), new Vector3(x + .305f, 1.8f, .145f));

            // A half circle on top, lit in front.
            const int parts = 12;
            Vector3 Arc(int i, float radius, float z) => new Vector3(x + MathF.Cos(MathF.PI * i / parts) * radius, 1.86f + MathF.Sin(MathF.PI * i / parts) * radius, z);
            int first = _to.Places.Count;
            Vector3 front = Turned(Vector3.UnitZ);
            Look top = new Look(0xffffff, .6f, Stuff.Bright);
            for (int i = 0; i <= parts; i++)
            {
                Vector3 at = Arc(i, .28f, .135f);
                _to.Add(Out(at.X, at.Y, at.Z), front, top.Color, WalkPrint.Top(kind).At(.5f - (at.X - x) / .58f, .5f + (at.Y - 1.86f) / .58f));
            }
            for (int i = 1; i < parts; i++) _to.Triangles.AddRange(new[] { first, first + i, first + i + 1 });
            for (int i = 0; i < parts; i++) Side(trim, Arc(i, .31f, .14f), Arc(i + 1, .31f, .14f), 0, -.4f);
            Side2(trim, i => Arc(i, .28f, .137f), i => Arc(i, .31f, .14f), parts);
        }

        // ---- Small things ----------------------------------------------------------------------------------

        private void Stool(float x, float z, float high)
        {
            Turnery(_seat, x, z, 18, (.17f, high - .1f), (.195f, high - .07f), (.195f, high - .025f), (.17f, high), (0, high + .005f));
            Turnery(Chrome, x, z, 16, (.18f, 0), (.18f, .015f), (.03f, .04f), (.028f, high - .1f));
            Vector3 at = Out(x, 0, z);
            Blocks.Add(new Block(at - new Vector3(.14f, 0, .14f), at + new Vector3(.14f, high, .14f), new Vector3(_seat.Color.X, _seat.Color.Y, _seat.Color.Z), true));
        }

        /// <param name="degrees">Where its back points: 0 out to the front.</param>
        private void CasinoChair(float x, float z, float degrees, float high = .12f)
        {
            int first = _to.Places.Count;
            Soft(_seat, x - .25f, .4f + high, z - .24f, x + .25f, .51f + high, z + .26f, .05f, false);
            Soft(_seat, x - .25f, .5f + high, z + .17f, x + .25f, 1.02f + high, z + .28f, .05f, false);
            foreach (int side in new[] { -1, 1 }) foreach (float leg in new[] { -.19f, .2f }) Put(Brass, x + side * .2f - .014f, 0, z + leg - .014f, x + side * .2f + .014f, .42f + high, z + leg + .014f, false);
            Twist(first, Out(x, 0, z), degrees * MathF.PI / 180);
            Vector3 at = Out(x, 0, z);
            Blocks.Add(new Block(at + new Vector3(-.22f, .3f, -.22f), at + new Vector3(.22f, .52f, .22f), new Vector3(_seat.Color.X, _seat.Color.Y, _seat.Color.Z), true));
        }

        /// <summary>Turns everything that was made since then around a place.</summary>
        private void Twist(int first, Vector3 around, float angle)
        {
            Matrix4x4 turn = Matrix4x4.CreateRotationY(angle);
            for (int i = first; i < _to.Places.Count; i++)
            {
                _to.Places[i] = Vector3.Transform(_to.Places[i] - around, turn) + around;
                _to.Normals[i] = Vector3.TransformNormal(_to.Normals[i], turn);
            }
        }

        private void Chips(float x, float y, float z, int count, int color)
        {
            const float thick = .0042f, radius = .021f;
            color %= WalkPrint.Chips;
            var look = new Look(ChipColors[color], .4f);
            Turnery(look, x, z, 12, (radius, y), (radius, y + count * thick));
            Round(WalkPrint.Chip(color), new Look(ChipColors[color], .4f, Stuff.Print), new Vector3(x, y + count * thick, z), radius, 0, 12);
        }

        private void Card(float x, float y, float z, int which, float degrees)
        {
            const float half = .034f, tall = .049f;
            int first = _to.Places.Count;
            y += .0025f;
            Flat(WalkPrint.Card(which), Paper, new Vector3(x + half, y, z + tall), new Vector3(x - half, y, z + tall), new Vector3(x + half, y, z - tall));
            Twist(first, Out(x, y, z), degrees * MathF.PI / 180);
        }

        /// <summary>Something printed: where its lower left corner is, the lower right one and the upper left one.</summary>
        private void Flat(WalkPrint print, in Look look, Vector3 left, Vector3 right, Vector3 top)
        {
            int first = _to.Places.Count;
            (Vector3 a, Vector3 b, Vector3 c) = (Out(left.X, left.Y, left.Z), Out(right.X, right.Y, right.Z), Out(top.X, top.Y, top.Z));
            Vector3 normal = Vector3.Normalize(Vector3.Cross(c - a, b - a));
            _to.Add(a, normal, look.Color, print.At(0, 0));
            _to.Add(b, normal, look.Color, print.At(1, 0));
            _to.Add(b + c - a, normal, look.Color, print.At(1, 1));
            _to.Add(c, normal, look.Color, print.At(0, 1));
            _to.Quad(first, first + 1, first + 2, first + 3);
        }

        private void Light(WalkPrint print, in Look look, Vector3 left, Vector3 right, Vector3 top) => Flat(print, look, left, right, top);

        /// <summary>A round print that lies, lower in the middle if it is a bowl.</summary>
        private void Round(WalkPrint print, in Look look, Vector3 at, float radius, float sinks, int parts = 40)
        {
            int first = _to.Places.Count;
            for (int i = -1; i < parts; i++)
            {
                (float x, float z) = i < 0 ? (0, 0) : (MathF.Cos(i * 2 * MathF.PI / parts), MathF.Sin(i * 2 * MathF.PI / parts));
                _to.Add(Out(at.X + x * radius, at.Y - (i < 0 ? sinks : 0), at.Z + z * radius), Vector3.UnitY, look.Color, print.At(.5f - x * .495f, .5f - z * .495f));
            }
            for (int i = 0; i < parts; i++) _to.Triangles.AddRange(new[] { first, first + 1 + i, first + 1 + (i + 1) % parts });
        }

        /// <summary>Lit letters on a wall, in the middle of a place and not wider than they may be.</summary>
        private void Sign(string words, float x, float y, float z, float high, float most)
        {
            var letters = new List<(WalkPrint Print, float At)>();
            float wide = 0;
            foreach (char letter in words.ToUpperInvariant())
            {
                if (!WalkPrint.Letter(letter, out WalkPrint print))
                {
                    wide += .3f;
                    continue;
                }
                letters.Add((print, wide));
                wide += print.Aspect - .1f; // Each has some room around it.
            }
            if (letters.Count == 0) return;
            high = MathF.Min(high * 1.45f, most / wide); // The letter itself takes two thirds of its print.
            foreach ((WalkPrint print, float at) in letters)
            {
                float left = x + (wide / 2 - at) * high, right = left - print.Aspect * high;
                Light(print, _neon, new Vector3(left, y - high / 2, z), new Vector3(right, y - high / 2, z), new Vector3(left, y + high / 2, z));
            }
        }

        /// <summary>A rod between two places.</summary>
        private void Tube(Vector3 from, Vector3 to, float radius, in Look look, int sides)
        {
            (Vector3 a, Vector3 b) = (Out(from.X, from.Y, from.Z), Out(to.X, to.Y, to.Z));
            Vector3 way = Vector3.Normalize(b - a), side = Vector3.Normalize(Vector3.Cross(MathF.Abs(way.Y) > .9f ? Vector3.UnitX : Vector3.UnitY, way)), up = Vector3.Cross(way, side);
            int first = _to.Places.Count;
            for (int i = 0; i <= sides; i++)
            {
                float angle = i * 2 * MathF.PI / sides;
                Vector3 normal = side * MathF.Cos(angle) + up * MathF.Sin(angle);
                _to.Add(a + normal * radius, normal, look.Color, new Vector2(angle * radius, 0));
                _to.Add(b + normal * radius, normal, look.Color, new Vector2(angle * radius, (b - a).Length()));
            }
            for (int i = 0; i < sides; i++) _to.Quad(first + 2 * i, first + 2 * i + 2, first + 2 * i + 3, first + 2 * i + 1);
        }

        /// <summary>A narrow piece of a side that goes round: up from two places, or back from them.</summary>
        private void Side(in Look look, Vector3 from, Vector3 to, float up, float back = 0)
        {
            (Vector3 a, Vector3 b) = (Out(from.X, from.Y, from.Z), Out(to.X, to.Y, to.Z));
            Vector3 off = back == 0 ? Vector3.UnitY * up : Turned(Vector3.UnitZ) * back, normal = Vector3.Normalize(Vector3.Cross(off, b - a));
            int first = _to.Places.Count;
            _to.Add(a, normal, look.Color, new Vector2(0, 0));
            _to.Add(b, normal, look.Color, new Vector2((b - a).Length(), 0));
            _to.Add(b + off, normal, look.Color, new Vector2((b - a).Length(), up));
            _to.Add(a + off, normal, look.Color, new Vector2(0, up));
            _to.Quad(first, first + 1, first + 2, first + 3);
        }

        /// <summary>A band between two lines, seen from the front.</summary>
        private void Side2(in Look look, Func<int, Vector3> inner, Func<int, Vector3> outer, int parts)
        {
            Vector3 normal = Turned(Vector3.UnitZ);
            int first = _to.Places.Count;
            for (int i = 0; i <= parts; i++)
            {
                (Vector3 a, Vector3 b) = (inner(i), outer(i));
                _to.Add(Out(a.X, a.Y, a.Z), normal, look.Color, default);
                _to.Add(Out(b.X, b.Y, b.Z), normal, look.Color, default);
            }
            for (int i = 0; i < parts; i++) _to.Quad(first + 2 * i, first + 2 * i + 2, first + 2 * i + 3, first + 2 * i + 1);
        }

        /// <summary>Something round and flat on the floor, in meters of the room.</summary>
        private void Disc(in Look look, Vector3 at, float radius, int parts)
        {
            int first = _to.Places.Count;
            _to.Add(at, Vector3.UnitY, look.Color, new Vector2(at.X, at.Z));
            for (int i = 0; i < parts; i++)
            {
                Vector3 place = at + new Vector3(MathF.Cos(i * 2 * MathF.PI / parts), 0, MathF.Sin(i * 2 * MathF.PI / parts)) * radius;
                _to.Add(place, Vector3.UnitY, look.Color, new Vector2(place.X, place.Z));
            }
            for (int i = 0; i < parts; i++) _to.Triangles.AddRange(new[] { first, first + 1 + i, first + 1 + (i + 1) % parts });
            Blocks.Add(new Block(at - new Vector3(radius * .8f, .012f, radius * .8f), at + new Vector3(radius * .8f, 0, radius * .8f), new Vector3(look.Color.X, look.Color.Y, look.Color.Z), false));
        }

        private void Ring(in Look look, float x, float z, float inner, float outer, float y, int parts)
        {
            int first = _to.Places.Count;
            for (int i = 0; i <= parts; i++)
            {
                var way = new Vector3(MathF.Cos(i * 2 * MathF.PI / parts), 0, MathF.Sin(i * 2 * MathF.PI / parts));
                foreach (float radius in new[] { inner, outer }) _to.Add(new Vector3(x, y, z) + way * radius, Vector3.UnitY, look.Color, new Vector2(x + way.X * radius, z + way.Z * radius));
            }
            for (int i = 0; i < parts; i++) _to.Quad(first + 2 * i, first + 2 * i + 2, first + 2 * i + 3, first + 2 * i + 1);
        }

        /// <summary>A small lamp in the ceiling that is only there to be seen.</summary>
        private void Star(float x, float z)
        {
            At(0, 0, 0);
            _to = Ceiling;
            Turnery(Bulb, x, z, 8, (0, High - .05f), (.035f, High - .03f), (.035f, High));
            _to = Shape;
        }

        private void Column(float x, float z, float radius, float high, in Look look)
        {
            Turnery(look, x, z, 28, (radius * 1.35f, 0), (radius * 1.35f, .12f), (radius * 1.1f, .2f), (radius, .26f), (radius * .9f, high - .22f), (radius * 1.2f, high - .1f), (radius * 1.3f, high), (0, high));
            Vector3 at = Out(x, 0, z);
            Blocks.Add(new Block(at - new Vector3(radius * .9f, 0, radius * .9f), at + new Vector3(radius * .9f, high, radius * .9f), new Vector3(look.Color.X, look.Color.Y, look.Color.Z), true));
        }

        /// <summary>A ball that may be longer to one side. It is turned upward around the way to the front.</summary>
        private void Egg(in Look look, Vector3 at, Vector3 size, float up)
        {
            const int around = 20, rows = 12;
            Matrix4x4 turn = Matrix4x4.CreateRotationZ(up);
            int first = _to.Places.Count;
            for (int j = 0; j <= rows; j++)
            {
                for (int i = 0; i <= around; i++)
                {
                    (float a, float b) = (i * 2 * MathF.PI / around, j * MathF.PI / rows);
                    var way = new Vector3(MathF.Cos(b), MathF.Sin(b) * MathF.Cos(a), MathF.Sin(b) * MathF.Sin(a));
                    Vector3 place = at + Vector3.Transform(way * size, turn), normal = Vector3.Normalize(Vector3.TransformNormal(way / size, turn));
                    _to.Add(Out(place.X, place.Y, place.Z), Turned(normal), look.Color, new Vector2(a, b));
                }
            }
            for (int j = 0; j < rows; j++) for (int i = 0; i < around; i++) _to.Quad(first + j * (around + 1) + i, first + j * (around + 1) + i + 1, first + (j + 1) * (around + 1) + i + 1, first + (j + 1) * (around + 1) + i);
        }

        /// <summary>The bird of brass that the house is named for, on its stone.</summary>
        private void Magpie(float x, float z)
        {
            Column(x, z, .5f, 1.15f, Brass);
            const float foot = 1.15f;
            foreach (int side in new[] { -1, 1 })
            {
                Tube(new Vector3(x + .02f, foot, z + side * .06f), new Vector3(x + .05f, foot + .26f, z + side * .05f), .012f, Brass, 8);
                for (int toe = -1; toe <= 1; toe++) Tube(new Vector3(x + .02f, foot + .01f, z + side * .06f), new Vector3(x + .13f, foot + .008f, z + side * .06f + toe * .05f), .009f, Brass, 6);
            }
            Egg(Brass, new Vector3(x + .02f, foot + .38f, z), new Vector3(.27f, .15f, .145f), .45f);
            Egg(Brass, new Vector3(x + .24f, foot + .56f, z), new Vector3(.115f, .105f, .1f), .1f);
            Tube(new Vector3(x + .33f, foot + .56f, z), new Vector3(x + .45f, foot + .545f, z), .022f, Brass, 8);
            Egg(Brass, new Vector3(x + .45f, foot + .545f, z), new Vector3(.05f, .018f, .018f), -.1f);
            foreach (int side in new[] { -1, 1 })
            {
                Egg(Brass, new Vector3(x - .08f, foot + .38f, z + side * .125f), new Vector3(.27f, .085f, .035f), .32f);
                Egg(Black, new Vector3(x + .29f, foot + .585f, z + side * .085f), new Vector3(.016f, .016f, .012f), 0);
            }
            Egg(Brass, new Vector3(x - .46f, foot + .2f, z), new Vector3(.36f, .022f, .055f), .42f);
        }

        /// <summary>Cloth in deep folds, hanging down to the floor in front of the wall.</summary>
        private void Folds(float from, float to, float z, float top)
        {
            const int folds = 90;
            int first = _to.Places.Count;
            for (int i = 0; i <= folds; i++)
            {
                float share = (float)i / folds, angle = share * MathF.PI * 22, slope = MathF.Cos(angle) * .05f * MathF.PI * 22 / (to - from);
                foreach (float y in new[] { .02f, top }) _to.Add(Out(from + (to - from) * share, y, z + MathF.Sin(angle) * .05f), Turned(Vector3.Normalize(new Vector3(-slope, 0, 1))), _drape.Color, new Vector2(share * 3, y));
            }
            for (int i = 0; i < folds; i++) _to.Quad(first + 2 * i, first + 2 * i + 2, first + 2 * i + 3, first + 2 * i + 1);
            Mind(Out(from, 0, z - .05f), Out(to, top, z + .05f), _drape, true);
        }

        /// <summary>Three rings of light over the largest table.</summary>
        private void Chandelier2(float y)
        {
            Turnery(Gold, 0, 0, 8, (.02f, y + .9f), (.02f, High));
            foreach ((float radius, float up, int count) in new[] { (1.5f, 0f, 30), (1.05f, .4f, 20), (.6f, .8f, 12) })
            {
                Turnery(Gold, 0, 0, 56, (radius - .025f, y + up), (radius + .025f, y + up), (radius + .025f, y + up + .06f), (radius - .025f, y + up + .06f), (radius - .025f, y + up));
                for (int i = 0; i < count; i++)
                {
                    float angle = i * 2 * MathF.PI / count;
                    Turnery(Bulb, MathF.Cos(angle) * radius, MathF.Sin(angle) * radius, 8, (.014f, y + up + .06f), (.016f, y + up + .15f), (.045f, y + up + .2f), (.04f, y + up + .25f), (0, y + up + .28f));
                }
                for (int i = 0; i < 3; i++) Tube(new Vector3(MathF.Cos(i * 2.094f) * radius, y + up + .05f, MathF.Sin(i * 2.094f) * radius), new Vector3(0, y + 1.3f, 0), .008f, Gold, 6);
            }
            for (int i = 0; i < 4; i++) Lamps.Add((Out(MathF.Cos(i * MathF.PI / 2) * .9f, y - .2f, MathF.Sin(i * MathF.PI / 2) * .9f), new Vector3(1f, .8f, .56f) * 3.8f));
        }

        /// <summary>A wide lamp that hangs low over a table.</summary>
        private void Shade2(float x, float z, float y, float strength)
        {
            At(x, z, 0);
            Turnery(Black, 0, 0, 6, (.008f, y + .24f), (.008f, High));
            Turnery(Black, 0, 0, 32, (.46f, y), (.4f, y + .09f), (.2f, y + .2f), (.03f, y + .25f), (0, y + .25f));
            Turnery(Bulb, 0, 0, 24, (0, y + .05f), (.3f, y + .055f), (.36f, y + .07f));
            Lamp(0, y - .08f, 0, strength);
        }

        private void Marigolds(float x, float z)
        {
            Turnery(Brass, x, z, 26, (.2f, 0), (.38f, .16f), (.4f, .34f), (.3f, .5f), (.34f, .56f), (.3f, .56f), (0, .5f));
            Blocks.Add(new Block(Out(x, 0, z) - new Vector3(.34f, 0, .34f), Out(x, 0, z) + new Vector3(.34f, .9f, .34f), new Vector3(.3f, .25f, .05f), true));
            var green = new Look(0x3f5a2a, .8f);
            for (int i = 0; i < 9; i++) Ball(green, x + MathF.Cos(i * .7f) * (i == 0 ? 0 : .22f), .66f + i % 3 * .05f, z + MathF.Sin(i * .7f) * (i == 0 ? 0 : .22f), .17f);
            var flower = new Look(0xe8861c, .7f);
            for (int i = 0; i < 26; i++)
            {
                float angle = i * 2.4f, far = MathF.Sqrt(i / 26f) * .36f;
                Ball(flower, x + MathF.Cos(angle) * far, .9f - far * .5f + _luck.Next() * .06f, z + MathF.Sin(angle) * far, .055f + _luck.Next() * .02f);
            }
        }

        /// <summary>A small tree in a pot of gold, with lights in its crown.</summary>
        private void Tree(float x, float z)
        {
            Turnery(Brass, x, z, 26, (.24f, 0), (.36f, .2f), (.38f, .42f), (.34f, .52f), (.31f, .52f), (0, .46f));
            Vector3 foot = Out(x, 0, z);
            Blocks.Add(new Block(foot - new Vector3(.32f, 0, .32f), foot + new Vector3(.32f, .52f, .32f), new Vector3(.4f, .28f, .1f), true));
            var bark = new Look(0x4a3626, .9f);
            Turnery(bark, x, z, 10, (.06f, .4f), (.045f, 1.2f), (.04f, 1.55f));
            const float middle = 2.25f;
            for (int i = 0; i < 6; i++)
            {
                float angle = i * 1.05f + .3f;
                Tube(new Vector3(x, 1.5f, z), new Vector3(x + MathF.Cos(angle) * .6f, 2.1f + i % 2 * .25f, z + MathF.Sin(angle) * .6f), .02f, bark, 6);
            }
            Look leaf = new Look(0x3d6a46, .7f, Stuff.Leaf), bulb = new Look(0xffe0a8, 1.9f, Stuff.Lamp);
            for (int i = 0; i < 230; i++)
            {
                float y = 1 - 2 * (i + .5f) / 230, flat = MathF.Sqrt(1 - y * y), angle = i * 2.39996f, far = .62f + .38f * _luck.Next();
                var way = new Vector3(MathF.Cos(angle) * flat, y, MathF.Sin(angle) * flat);
                Vector3 at = new Vector3(x, middle, z) + way * new Vector3(1.0f, .58f, 1.0f) * far;
                if (i % 7 == 3)
                {
                    Turnery(bulb, at.X, at.Z, 5, (0, at.Y - .03f), (.026f, at.Y), (0, at.Y + .03f));
                    continue;
                }
                Vector3 side = Vector3.Normalize(Vector3.Cross(way, new Vector3(_luck.Next() - .5f, .4f, _luck.Next() - .5f))) * .075f, tip = Vector3.Normalize(way + new Vector3(0, -.25f + _luck.Next() * .4f, 0)) * .2f;
                int first = _to.Places.Count;
                Vector3 up = Vector3.Normalize(way + Vector3.UnitY * .6f);
                foreach ((Vector3 off, Vector2 spot) in new[] { (Vector3.Zero, new Vector2(.5f, 0)), (tip * .55f + side, new Vector2(1, .6f)), (tip, new Vector2(.5f, 1)), (tip * .55f - side, new Vector2(0, .6f)) }) _to.Add(Out(at.X + off.X, at.Y + off.Y, at.Z + off.Z), up, leaf.Color, spot);
                _to.Quad(first, first + 1, first + 2, first + 3);
            }
            Lamps.Add((Out(x, middle - .5f, z), new Vector3(1f, .76f, .48f) * 1.1f));
        }

        /// <summary>A bar at the wall: bottles on lit boards, somebody behind the counter, and stools.</summary>
        private void Bar(float x, float z, int turn, float length)
        {
            At(x, z, turn);
            float half = length / 2;
            Put(_dark, -half, 0, 0, half, 3, .03f, false);
            Soft(_wood, -half, 0, .03f, half, .9f, .5f, .01f);
            foreach (float y in new[] { 1.25f, 1.7f, 2.15f })
            {
                Put(Glows, -half + .15f, y - .03f, .04f, half - .15f, y, .06f, false);
                Put(_wood, -half + .1f, y, .03f, half - .1f, y + .03f, .28f, false);
                for (float at = -half + .3f; at < half - .3f; at += .15f + _luck.Next() * .05f)
                {
                    var glass = new Look(Spirits[_luck.Below(Spirits.Length)], .1f);
                    float high = .22f + _luck.Next() * .07f;
                    Turnery(glass, at, .16f, 8, (.038f, y + .03f), (.038f, y + .03f + high * .6f), (.014f, y + .03f + high * .8f), (.014f, y + .03f + high), (0, y + .03f + high));
                }
            }
            Sign("BAR", 0, 2.74f, .04f, .22f, 1.4f);
            Soft(_wood, -half, 0, 1.5f, half, 1.02f, 2, .012f);
            for (int i = 0; i < (int)(length / .6f); i++) Put(_dark, -half + .08f + i * .6f, .12f, 2, -half + .6f + i * .6f, .9f, 2.008f, false);
            Soft(_counter, -half - .04f, 1.02f, 1.42f, half + .04f, 1.07f, 2.12f, .012f, false);
            Tube(new Vector3(-half, .2f, 2.14f), new Vector3(half, .2f, 2.14f), .02f, Brass, 8);
            for (int i = 0; i < (int)(length / .85f); i++) Stool(-half + .5f + i * .85f, 2.52f, .74f);
            for (int i = 0; i < 3; i++) Cup(-half + .7f + i * 1.3f, 1.07f, 1.9f, Glass);
            Stand(-.4f, 1.0f, 3);
            Sit(-half + .5f + .85f * 2, 2.48f, 180, .76f, 1.12f);
            Lamps.Add((Out(-half * .5f, 2.3f, 1.3f), new Vector3(1f, .72f, .42f) * .8f));
            Lamps.Add((Out(half * .5f, 2.3f, 1.3f), new Vector3(1f, .72f, .42f) * .8f));
        }

        /// <summary>Where chips are bought: bars of brass over a counter.</summary>
        private void Cashier(float x, float z, int turn)
        {
            At(x, z, turn);
            const float half = 1.9f;
            Put(_accent, -half, 0, 0, half, 3, .03f, false);
            Soft(_wood, -half, 0, 1, half, 1.05f, 1.35f, .012f);
            Soft(_counter, -half - .04f, 1.05f, .92f, half + .04f, 1.1f, 1.45f, .012f, false);
            foreach (int side in new[] { -1, 1 }) Put(_wood, side * half - .06f, 0, 0, side * half + .06f, 2.7f, 1.38f);
            Put(_wood, -half, 2.45f, 1.1f, half, 2.85f, 1.3f, false);
            for (int i = 1; i < 34; i++)
            {
                float at = -half + i * 2 * half / 34;
                if (MathF.Abs(MathF.Abs(at) - .95f) < .32f) Put(Brass, at - .007f, 1.55f, 1.19f, at + .007f, 2.45f, 1.204f, false);
                else Put(Brass, at - .007f, 1.1f, 1.19f, at + .007f, 2.45f, 1.204f, false);
            }
            Sign("CASHIER", 0, 2.65f, 1.31f, .2f, 2.2f);
            Stand(.95f, .5f, 1);
            for (int i = 0; i < 8; i++) Chips(-.4f + i * .07f, 1.1f, 1.02f, 12, i);
            Lamps.Add((Out(0, 2.3f, .6f), new Vector3(1f, .8f, .55f) * .7f));
        }
    }
}
