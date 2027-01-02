using System;
using System.Collections.Generic;
using System.Numerics;

namespace Tycoon.Screens
{
    /// <summary>Somebody in a room: where, the way they look, to the left from x, and which kind. See <see cref="WalkPeople"/>.</summary>
    public readonly struct WalkWho
    {
        public readonly float X, Z, Angle;
        public readonly int Kind;

        /// <summary>How high the seat is, or 0 for somebody who stands, and how high the hands lie, or 0 if they hang down.</summary>
        public readonly float Seat, Hands;

        public WalkWho(float x, float z, float angle, int kind, float seat = 0, float hands = 0)
        {
            (X, Z, Angle, Kind, Seat, Hands) = (x, z, angle, kind, seat, hands);
        }
    }

    /// <summary>The insides of shops and offices, with the people who work there.</summary>
    public sealed partial class WalkHome
    {
        /// <summary>The middle of the door of a shop.</summary>
        private const float DoorAt = 1.5f, ShopDoor = 1.15f;

        /// <summary>People who stand or sit in these rooms.</summary>
        public readonly List<WalkWho> People = new List<WalkWho>();

        private static readonly Look Glass = new Look(0x0e1418, .04f), Chalk = new Look(0xd9d6cc, .9f), Gold = new Look(0xd2a75c, .22f, Stuff.Metal), Panel = new Look(0xf4f1ea, 1.25f, Stuff.Lamp);
        private static readonly uint[] Goods = { 0xb8452fu, 0xd8a23au, 0x3f6f94u, 0x5d8a4cu, 0xe0d8c4u, 0x7a3c5cu, 0xc66a33u, 0x2f5d56u, 0x8f2f34u, 0xcfc9bbu };
        private static readonly uint[] Covers = { 0x2b4560u, 0x6b2a2cu, 0xcfc6b2u, 0x35523fu, 0x2a2c2fu, 0xa5563cu, 0x8c8a80u, 0xb8923fu, 0xe2ddd0u };
        private static readonly uint[] Garments = { 0x2b3444u, 0x6b6f75u, 0xc8bda9u, 0x7a3a34u, 0x3f5a4au, 0xe2ded5u, 0x4b4038u, 0x8a9bb0u, 0xb48a5au, 0x1d1e22u };

        private static (float Wide, float Deep, float High) SizeOf(WalkHomePlan plan) => plan.Trade switch
        {
            WalkTrade.Cafe => (9.4f, 10.2f, 3.4f),
            WalkTrade.Grocer => (12.4f, 11.6f, 3.5f),
            WalkTrade.Clothes => (plan.Class == 2 ? 12.6f : 10.6f, 11, plan.Class == 2 ? 3.9f : 3.4f),
            WalkTrade.Books => (10.2f, 11, 3.5f),
            WalkTrade.Jeweler => (11.2f, 9.6f, 3.9f),
            WalkTrade.Cars => (26, 10.8f, 4.6f),
            WalkTrade.Bikes => (12.8f, 10.6f, 4),
            _ => (13.2f, 11.8f, plan.Class == 2 ? 3.1f : 2.9f),
        };

        /// <summary>Everything between the walls.</summary>
        private void Work()
        {
            if (Plan.Trade == WalkTrade.Office)
            {
                Offices();
                return;
            }
            Rooms.Add(new Room("shop", 0, 0, Wide, Deep));
            ShopShell();
            switch (Plan.Trade)
            {
                case WalkTrade.Cafe: Cafe(); break;
                case WalkTrade.Grocer: Grocer(); break;
                case WalkTrade.Clothes: Clothes(); break;
                case WalkTrade.Books: BookShop(); break;
                case WalkTrade.Cars: CarDealer(); break;
                case WalkTrade.Bikes: BikeDealer(); break;
                default: Jeweler(); break;
            }
        }

        private void ShopShell()
        {
            At(0, 0, 0);
            Put(_floor, -.1f, -.2f, -.1f, Wide + .1f, 0, Deep + .1f);
            _to = Ceiling;
            Put(_ceilingLook, -Outer, High, -Outer, Wide + Outer, High + .2f, Deep + Outer);
            _to = Shape;
            float top = High - .45f, from = DoorAt + ShopDoor / 2 + .25f;
            Wall(0, -Outer / 2, -Outer, Wide + Outer, Outer, new List<(float, float, float, float)> { (DoorAt - ShopDoor / 2, DoorAt + ShopDoor / 2, 0, top), (from, Wide - .35f, .4f, top) }, true);
            Wall(0, Deep + Outer / 2, -Outer, Wide + Outer, Outer, new List<(float, float, float, float)>(), false);
            foreach (float side in new[] { -Outer / 2, Wide + Outer / 2 }) Wall(1, side, -Outer, Deep + Outer, Outer, new List<(float, float, float, float)>(), false);
            At(DoorAt, 0, 0);
            Put(new Look(0x3a3b3d, 1, Stuff.Rug), -.7f, .002f, .1f, .7f, .014f, 1.1f, false);
        }

        /// <summary>A door of glass stands open to the inside, so that only its frame is seen.</summary>
        private void GlassDoor(float half, float high)
        {
            const float bar = .06f;
            foreach (int side in new[] { -1, 1 }) Put(Black, side < 0 ? -half : half - bar, 0, 0, side < 0 ? -half + bar : half, high, .05f, false);
            Put(Black, -half, high - bar, 0, half, high, .05f, false);
            Put(Black, -half, 2.2f, 0, half, 2.2f + bar, .05f, false);
            Put(Black, -half, 0, 0, half, .14f, .05f, false);
            Put(_metal, half - .16f, .85f, .05f, half - .13f, 1.35f, .1f, false);
        }

        private void Stand(float x, float z, int kind, int turn = 0)
        {
            Vector3 at = Out(x, 0, z);
            People.Add(new WalkWho(at.X, at.Z, (((_turn + turn) & 3) switch { 0 => .5f, 1 => 0, 2 => -.5f, _ => 1 }) * MathF.PI, kind));
            Blocks.Add(new Block(at + new Vector3(-.16f, 0, -.16f), at + new Vector3(.16f, 1.75f, .16f), new Vector3(.2f), true));
        }

        private Look Any(uint[] list, float rough, Stuff stuff = Stuff.Plain) => new Look(list[_luck.Below(list.Length)], rough, stuff);

        /// <summary>Rows of lamps under the ceiling.</summary>
        private void Spots(int across, int away, float strength)
        {
            for (int i = 0; i < across; i++) for (int k = 0; k < away; k++) Downlight(Wide * (i + .5f) / across, Deep * (k + .5f) / away, strength);
        }

        /// <summary>A counter to pay at, its front towards the room. Whoever works there stands behind it.</summary>
        private void Till(float x, float wide, float z)
        {
            float half = wide / 2;
            Soft(_wood, x - half, 0, z, x + half, 1f, z + .6f, .012f);
            for (int i = 1; i < (int)(wide / .5f); i++) Put(_dark, x - half + i * wide / (int)(wide / .5f) - .004f, .1f, z + .6f, x - half + i * wide / (int)(wide / .5f) + .004f, .95f, z + .604f, false);
            Soft(_counter, x - half - .04f, 1f, z - .03f, x + half + .04f, 1.045f, z + .66f, .01f, false);
            Register(x + half - .4f, 1.045f, z + .28f);
        }

        private void Register(float x, float y, float z)
        {
            Put(Black, x - .1f, y, z - .08f, x + .1f, y + .015f, z + .1f, false);
            Put(Black, x - .015f, y, z - .01f, x + .015f, y + .2f, z + .02f, false);
            Soft(Black, x - .17f, y + .14f, z - .03f, x + .17f, y + .38f, z, .006f, false);
            At(_x, _z, _turn);
            Put(Glow, x - .155f, y + .155f, z - .032f, x + .155f, y + .365f, z - .03f, false);
            Put(Black, x - .34f, y, z + .06f, x - .25f, y + .03f, z + .22f, false);
        }

        // ---- A place for coffee ---------------------------------------------------------------------------

        private void Cafe()
        {
            // The bar is on the right. Behind it are the machine, the shelves and the menu.
            const float length = 5.2f;
            At(Wide, Deep - .5f - length / 2, 3);
            float half = length / 2;
            Put(_accent, -half - .5f, 0, 0, half + .5f, High, .012f, false);
            Soft(_wood, -half, 0, .02f, half, .88f, .58f, .01f);
            Soft(_counter, -half, .88f, .01f, half, .92f, .62f, .008f, false);
            Soft(_wood, -half, 0, 1.62f, half - .9f, 1.06f, 2.2f, .012f);
            for (int i = 0; i < 28; i++) Put(_dark, -half + .1f + i * (length - 1.1f) / 28, .1f, 2.2f, -half + .115f + i * (length - 1.1f) / 28, 1f, 2.206f, false);
            Soft(_counter, -half - .05f, 1.06f, 1.55f, half - .85f, 1.11f, 2.28f, .012f, false);
            foreach (float y in new[] { 1.5f, 1.95f })
            {
                Put(_wood, -half + .2f, y, .01f, -.35f, y + .035f, .26f, false);
                for (int i = 0; i < 13; i++) Cup(-half + .32f + i * .145f, y + .035f, .13f, i % 5 == 3 ? _pillow : White);
            }
            for (int i = 0; i < 3; i++)
            {
                // The menu, written with chalk.
                float x = .1f + i * .86f;
                Put(Black, x - .02f, 1.62f, .012f, x + .78f, 2.62f, .04f, false);
                Put(Chalk, x + .12f, 2.46f, .04f, x + .5f, 2.52f, .042f, false);
                for (int k = 0; k < 6; k++)
                {
                    Put(Chalk, x + .06f, 2.3f - k * .11f, .04f, x + .3f + _luck.Next() * .2f, 2.322f - k * .11f, .042f, false);
                    Put(Chalk, x + .62f, 2.3f - k * .11f, .04f, x + .7f, 2.322f - k * .11f, .042f, false);
                }
            }
            Machine(-.9f, .92f, .32f);
            Turnery(Black, .1f, .3f, 14, (.07f, .92f), (.07f, 1.18f), (.09f, 1.2f), (.1f, 1.42f), (.0f, 1.42f));
            Turnery(Steel, .5f, .3f, 16, (.05f, .92f), (.06f, 1f), (.045f, 1.06f), (.0f, 1.06f));
            Cakes(-1.35f, 1.11f, 1.9f, 1.5f);
            Register(.9f, 1.11f, 1.88f);
            Jar(.2f, 1.11f, 1.95f);
            Jar(-.02f, 1.11f, 1.95f);
            Stand(.55f, 1.1f, 3);
            for (int i = 0; i < 4; i++) Pendant(-half + .5f + i * 1.15f, 1.92f, 2.15f, .75f);
            At(Wide, Deep - .5f - length / 2, 3);
            Stand(.85f, 2.75f, 0, 2);

            // A bench along the left wall, and small tables.
            At(0, Deep / 2 + 1.1f, 1);
            const float bench = 6.4f;
            Put(_accent, -bench / 2 - .1f, 0, 0, bench / 2 + .1f, 1.35f, .012f, false);
            Soft(_wood, -bench / 2, 0, .02f, bench / 2, .36f, .52f, .01f);
            Soft(_cloth, -bench / 2, .36f, .02f, bench / 2, .46f, .55f, .035f, false);
            Soft(_cloth, -bench / 2, .55f, .02f, bench / 2, .95f, .12f, .04f, false);
            for (int i = 0; i < 4; i++) SmallTable(0, Deep / 2 + 1.1f, 1, -bench / 2 + bench * (i + .5f) / 4, .98f, false);
            At(0, Deep / 2 + 1.1f, 1);
            Pictures(-1.6f, 2.05f, .014f, 1.1f, .8f);
            Pictures(1.6f, 2.05f, .014f, 1.1f, .8f);

            // A long table for many in the middle, and two small ones in the window.
            At(Wide * .47f, Deep * .56f, 0);
            Dining(6);
            foreach (float x in new[] { Wide * .5f, Wide * .5f + 2.3f }) SmallTable(x, 1.25f, 0, 0, 0, true);
            At(0, 0, 0);
            Plant(Wide - .55f, .6f, 1.25f);
            Plant(.5f, Deep - .55f, 1.3f);
            Spots(3, 3, .65f);
        }

        private void Cup(float x, float y, float z, in Look look) => Turnery(look, x, z, 10, (.025f, y), (.04f, y + .03f), (.043f, y + .085f), (.037f, y + .085f), (.03f, y + .03f));

        private void Machine(float x, float y, float z)
        {
            Soft(Steel, x - .42f, y + .1f, z - .22f, x + .42f, y + .5f, z + .2f, .03f, false);
            Put(Black, x - .4f, y, z - .2f, x + .4f, y + .1f, z + .26f, false);
            Put(Black, x - .4f, y + .14f, z + .2f, x + .4f, y + .34f, z + .204f, false);
            foreach (int side in new[] { -1, 1 })
            {
                Turnery(Steel, x + side * .19f, z + .24f, 12, (.0f, y + .28f), (.035f, y + .28f), (.035f, y + .34f));
                Put(Black, x + side * .19f - .014f, y + .29f, z + .24f, x + side * .19f + .014f, y + .315f, z + .4f, false);
                Cup(x + side * .19f, y + .1f, z + .24f, White);
            }
            for (int i = 0; i < 8; i++) Cup(x - .33f + i * .095f, y + .5f, z, White);
        }

        /// <summary>A lit case with cakes and bread. Its glass is so clean that only the edges are seen.</summary>
        private void Cakes(float x, float y, float z, float wide)
        {
            float half = wide / 2;
            Put(_metal, x - half, y, z - .27f, x + half, y + .03f, z + .27f, false);
            Put(_metal, x - half, y + .24f, z - .25f, x + half, y + .25f, z + .2f, false);
            Put(Panel, x - half + .02f, y + .455f, z - .2f, x + half - .02f, y + .47f, z - .16f, false);
            Put(_metal, x - half, y + .47f, z - .27f, x + half, y + .485f, z + .14f, false);
            foreach (int side in new[] { -1, 1 }) foreach (float to in new[] { -.26f, .13f }) Put(_metal, x + side * (half - .008f) - .008f, y, z + to, x + side * (half - .008f) + .008f, y + .47f, z + to + .014f, false);
            uint[] cakes = { 0x8a5a30, 0xc99a55, 0x5a3322, 0xd9b27a, 0xb8483a };
            foreach (float up in new[] { .03f, .25f })
            {
                for (int i = 0; i < 9; i++)
                {
                    Look cake = Any(cakes, .7f);
                    float at = x - half + .1f + i * (wide - .2f) / 8;
                    for (int k = 0; k < 2; k++) if (i % 3 == 0) Soft(cake, at - .06f, y + up, z - .14f + k * .15f, at + .06f, y + up + .08f, z - .02f + k * .15f, .03f, false);
                        else Turnery(cake, at, z - .08f + k * .15f, 10, (.045f, y + up), (.055f, y + up + .05f), (.03f, y + up + .085f), (.0f, y + up + .09f));
                }
            }
            Lamp(x, y + .4f, z + .3f, .3f);
        }

        private void Jar(float x, float y, float z)
        {
            Turnery(Any(Goods, .4f), x, z, 14, (.07f, y), (.075f, y + .16f), (.0f, y + .16f));
            Turnery(_metal, x, z, 14, (.06f, y + .17f), (.065f, y + .2f), (.0f, y + .22f));
        }

        /// <summary>A table for two. The other seat is on a bench, or another chair.</summary>
        private void SmallTable(float x, float z, int turn, float across, float into, bool hasBoth)
        {
            At(x, z, turn);
            Vector3 middle = Out(across, 0, into);
            At(middle.X, middle.Z, turn);
            Turnery(Black, 0, 0, 18, (.0f, .02f), (.21f, .02f), (.21f, 0));
            Turnery(Black, 0, 0, 10, (.025f, .02f), (.025f, .72f));
            Turnery(_counter, 0, 0, 28, (.0f, .72f), (.34f, .72f), (.345f, .735f), (.34f, .75f), (.0f, .75f));
            Mind(Out(-.3f, 0, -.3f), Out(.3f, .75f, .3f), _counter, true);
            Cup(.1f, .75f, .05f, White);
            Cup(-.12f, .75f, -.06f, White);
            Turnery(_metal, 0, .16f, 10, (.03f, .75f), (.025f, .87f), (.0f, .87f));
            Vector3 seat = Out(0, 0, .74f), other = Out(0, 0, -.74f);
            At(seat.X, seat.Z, turn + 2);
            Chair();
            if (!hasBoth) return;
            At(other.X, other.Z, turn);
            Chair();
        }

        // ---- Food --------------------------------------------------------------------------------------------

        private void Grocer()
        {
            // Tall shelves stand in rows, away from the street.
            float from = 4.1f, to = Deep - 2.3f, first = 3.5f, last = Wide - 3.4f;
            for (int i = 0; i < 3; i++)
            {
                float x = first + (last - first) * i / 2;
                Gondola(x, (from + to) / 2, to - from);
            }

            // Cold drinks along the right wall and bread at the back.
            At(Wide, Deep / 2 + .8f, 3);
            Fridges(6.6f);
            At(Wide / 2 - .6f, Deep, 2);
            Put(_accent, -4.6f, 0, 0, 4.6f, High, .012f, false);
            float half = 3.6f;
            Put(_wood, -half, 0, .012f, half, .5f, .6f);
            for (int r = 0; r < 4; r++)
            {
                float y = .5f + r * .42f, deep = .6f - r * .07f;
                Put(_wood, -half, y, .012f, half, y + .03f, deep, false);
                for (int i = 0; i < 26; i++) Soft(Any(new uint[] { 0xb07a42, 0xc99a55, 0x8a5a30, 0xd4ae74 }, .8f), -half + .08f + i * .275f, y + .03f, deep - .34f, -half + .3f + i * .275f, y + .13f + _luck.Next() * .05f, deep - .06f, .05f, false);
            }
            Mind(Out(-half, .5f, 0), Out(half, 1.8f, .5f), _wood, true);
            for (int i = 0; i < 4; i++) Pendant(-half + .9f + i * 1.8f, 1.1f, 2.45f, .7f);

            // Fruit and vegetables in the window, on slanted tables.
            At(0, 0, 0);
            foreach (float x in new[] { 4.6f, 7.5f, 10.3f }) Crates(x, 1.35f);

            // The till is beside the door.
            At(0, 4.4f, 1);
            Till(0, 2.2f, 1.15f);
            Stand(0, .7f, 2);
            At(0, 7.6f, 1);
            Shelf(0, 2.8f, 2.1f);
            for (int i = 0; i < 4; i++) Panels(Wide * (i + .5f) / 4, Deep / 2, Deep - 2.6f);
        }

        /// <summary>A long lamp under the ceiling, and the light it gives.</summary>
        private void Panels(float x, float z, float length)
        {
            At(0, 0, 0);
            _to = Ceiling;
            Put(Panel, x - .07f, High - .05f, z - length / 2, x + .07f, High - .03f, z + length / 2, false);
            Put(_trim, x - .09f, High - .03f, z - length / 2 - .02f, x + .09f, High, z + length / 2 + .02f, false);
            _to = Shape;
            int lamps = Math.Max(2, (int)(length / 2.3f));
            for (int i = 0; i < lamps; i++) Lamp(x, High - .35f, z - length / 2 + length * (i + .5f) / lamps, .95f);
        }

        /// <summary>Shelves with goods on both sides.</summary>
        private void Gondola(float x, float z, float length)
        {
            const float high = 1.62f, deep = .38f;
            At(x, z, 0);
            Look white = new Look(0xd5d3cc, .45f);
            Put(white, -.02f, 0, -length / 2, .02f, high, length / 2, false);
            Put(white, -deep, 0, -length / 2, deep, .14f, length / 2, false);
            Mind(Out(-deep, 0, -length / 2), Out(deep, high, length / 2), white, true);
            foreach (int end in new[] { -1, 1 }) Put(_accent, -deep, 0, end < 0 ? -length / 2 - .03f : length / 2, deep, high + .06f, end < 0 ? -length / 2 : length / 2 + .03f, false);
            for (int side = 0; side < 2; side++)
            {
                At(x, z, side == 0 ? 1 : 3);
                for (int r = 0; r < 4; r++)
                {
                    float y = .14f + r * .37f;
                    if (r > 0) Put(white, -length / 2, y - .02f, .02f, length / 2, y, deep - (r > 1 ? .06f : 0), false);
                    Put(Panel, -length / 2, y - .02f, deep - (r > 1 ? .06f : 0), length / 2, y + .015f, deep - (r > 1 ? .055f : -.005f), false);
                    Row(-length / 2 + .04f, length / 2 - .04f, y, deep - .1f - (r > 1 ? .06f : 0), .3f);
                }
            }
        }

        /// <summary>Goods next to each other: always a few of the same kind.</summary>
        private void Row(float from, float to, float y, float z, float high)
        {
            for (float x = from; x < to - .1f;)
            {
                Look look = Any(Goods, .4f), label = Any(Goods, .5f);
                int count = 3 + _luck.Below(4), shape = _luck.Below(3);
                float wide = shape == 0 ? .1f + _luck.Next() * .08f : .075f, tall = high * (.55f + _luck.Next() * .38f);
                for (int i = 0; i < count && x + wide < to; i++, x += wide + .008f)
                {
                    if (shape == 0)
                    {
                        Put(look, x, y, z - .1f, x + wide, y + tall, z + .08f, false);
                        Put(label, x + .01f, y + tall * .3f, z + .08f, x + wide - .01f, y + tall * .7f, z + .081f, false);
                    }
                    else
                    {
                        float radius = wide / 2;
                        if (shape == 1) Turnery(look, x + radius, z, 10, (radius, y), (radius, y + tall * .55f), (.0f, y + tall * .55f));
                        else Turnery(look, x + radius, z, 10, (radius, y), (radius, y + tall * .62f), (radius * .4f, y + tall * .8f), (radius * .4f, y + tall), (.0f, y + tall));
                        Turnery(label, x + radius, z, 10, (radius + .001f, y + tall * .15f), (radius + .001f, y + tall * .4f));
                    }
                }
            }
        }

        private void Fridges(float length)
        {
            float half = length / 2;
            int doors = (int)(length / .8f);
            Put(Black, -half, 0, .01f, half, .16f, .72f, false);
            Put(Black, -half, 2.02f, .01f, half, 2.3f, .74f, false);
            Put(new Look(0xc9ced2, .5f), -half, .16f, .01f, half, 2.02f, .06f, false);
            Mind(Out(-half, 0, 0), Out(half, 2.3f, .72f), new Look(0xb8c0c6, .5f), true);
            for (int i = 0; i <= doors; i++) Put(Black, -half + length * i / doors - .02f, .16f, .06f, -half + length * i / doors + .02f, 2.02f, .74f, false);
            for (int i = 0; i < doors; i++) Put(Steel, -half + length * (i + 1) / doors - .07f, .8f, .74f, -half + length * (i + 1) / doors - .05f, 1.4f, .78f, false);
            Put(Panel, -half + .02f, 1.98f, .56f, half - .02f, 2.0f, .6f, false);
            for (int r = 0; r < 5; r++)
            {
                Put(Steel, -half, .18f + r * .36f, .06f, half, .195f + r * .36f, .62f, false);
                Row(-half + .06f, half - .06f, .195f + r * .36f, .5f, .31f);
            }
            for (int i = 0; i < 3; i++) Lamp(-half + length * (i + .5f) / 3, 1.5f, 1f, .5f, true);
        }

        private void Crates(float x, float z)
        {
            Put(_wood, x - 1.15f, 0, z - .5f, x + 1.15f, .55f, z + .5f, false);
            Mind(Out(x - 1.15f, 0, z - .5f), Out(x + 1.15f, .85f, z + .5f), _wood, true);
            uint[] fruit = { 0xc33a2c, 0xe08a2e, 0x7da544, 0xd9c04a, 0x5a2f56, 0xb9502f };
            int start = _luck.Below(fruit.Length);
            for (int i = 0; i < 4; i++)
            {
                for (int k = 0; k < 2; k++)
                {
                    (float left, float near) = (x - 1.12f + i * .56f, z - .48f + k * .49f);
                    float up = .62f + k * .13f;
                    Put(_dark, left, .55f, near, left + .54f, up, near + .47f, false);
                    foreach (float side in new[] { 0, .52f }) Put(_wood, left + side, .55f, near, left + side + .02f, up + .08f, near + .47f, false);
                    foreach (float side in new[] { 0, .45f }) Put(_wood, left, .55f, near + side, left + .54f, up + .08f, near + side + .02f, false);
                    Look look = new Look(fruit[(start + i + k * 3) % fruit.Length], .4f);
                    for (int n = 0; n < 20; n++) Ball(look, left + .075f + n % 5 * .098f, up + .035f + (n % 5 % 2 + n / 5 % 2) * .012f, near + .08f + n / 5 * .105f, .05f);
                }
            }
            Pendant(x, z, 2.35f, .85f);
        }

        // ---- Clothes ----------------------------------------------------------------------------------------

        private void Clothes()
        {
            bool isFine = Plan.Class == 2;
            float side = Deep / 2 + .5f;

            // Along the left wall they hang, along the right one they lie.
            At(0, side, 1);
            Put(_accent, -3.4f, 0, 0, 3.4f, High, .012f, false);
            foreach (float x in new[] { -2.2f, 0, 2.2f }) Rail(x, 1.9f, .42f, 1.72f, true);
            foreach (float x in new[] { -2.2f, 0, 2.2f }) Bright(x, 1.9f, 2.15f);
            At(Wide, side, 3);
            for (int i = 0; i < 3; i++) Folded((i - 1) * 2.1f, 1.9f);

            // Racks and tables in the middle.
            At(Wide * .36f, Deep * .47f, 1);
            Rail(0, 1.5f, 0, 1.42f, false);
            At(Wide * .36f, Deep * .68f, 1);
            Rail(0, 1.5f, 0, 1.42f, false);
            foreach (float away in isFine ? new[] { .42f } : new[] { .4f, .66f })
            {
                At(Wide * .63f, Deep * away, 0);
                Rugs(0, 1.25f, .95f);
                Heap(1.6f, 1f);
                Pendant(-.35f, 0, 2.2f, .8f);
                Pendant(.35f, 0, 2.2f, .8f);
            }

            // The window looks to the street.
            At(0, 0, 0);
            Soft(_wood, 3f, 0, .12f, Wide - .5f, .16f, 1.15f, .01f);
            for (int i = 0; i < (isFine ? 4 : 3); i++) Bust(4f + i * (Wide - 5.4f) / (isFine ? 3 : 2), .16f, .62f);

            // Paying at the back, and a curtain to try things on behind.
            At(Wide * .36f, Deep, 2);
            Put(_accent, -1.9f, 0, 0, 1.9f, High, .012f, false);
            Pictures(0, 1.95f, .014f, 1.5f, .9f);
            Till(0, 2.3f, 1.1f);
            Stand(.2f, .62f, 1);
            At(Wide * .8f, Deep, 2);
            Put(_wood, -1.35f, 0, 0, -1.29f, 2.35f, 1.15f);
            Put(_wood, 1.29f, 0, 0, 1.35f, 2.35f, 1.15f);
            Put(_wood, -1.35f, 2.35f, 0, 1.35f, 2.42f, 1.18f, false);
            Mind(Out(-1.3f, 0, 0), Out(1.3f, 2.35f, 1.15f), _drape, true);
            Curtains(0, Deep - 1.12f, Wide * .8f - 1.1f, Wide * .8f - .02f, 2.28f, .06f);
            Curtains(0, Deep - 1.12f, Wide * .8f + .02f, Wide * .8f + 1.1f, 2.28f, .06f);
            Put(_drape, Wide * .8f - 1.28f, .06f, Deep - 1.08f, Wide * .8f + 1.28f, 2.25f, Deep - 1.06f, false);
            At(0, 0, 0);
            if (isFine)
            {
                At(Wide * .62f, Deep * .74f, 0);
                Rugs(0, 1.2f, .8f);
                Armchair(0, -.4f);
            }
            At(Wide * .84f, Deep * .53f, 0);
            Stand(0, 0, 3, 1);
            At(0, 0, 0);
            Plant(Wide - .55f, 1.75f, 1.2f);
            Spots(4, 4, .62f);
        }

        /// <summary>Light on the wall above something.</summary>
        private void Bright(float x, float wide, float y)
        {
            Put(Panel, x - wide / 2, y, .03f, x + wide / 2, y + .02f, .06f, false);
            Lamp(x, y - .1f, .35f, .45f);
        }

        /// <summary>Clothes on hangers. They hang from the wall, or from a rack that stands in the room.</summary>
        private void Rail(float x, float wide, float z, float high, bool isAtWall)
        {
            float half = wide / 2;
            Put(_metal, x - half, high, z - .012f, x + half, high + .024f, z + .012f, false);
            foreach (int side in new[] { -1, 1 })
            {
                if (isAtWall) Put(_metal, x + side * half - .012f, high, .01f, x + side * half + .012f, high + .024f, z, false);
                else
                {
                    Put(_metal, x + side * half - .012f, 0, z - .012f, x + side * half + .012f, high, z + .012f, false);
                    Put(_metal, x + side * half - .012f, 0, z - .24f, x + side * half + .012f, .024f, z + .24f, false);
                }
            }
            Mind(Out(x - half, .35f, z - .2f), Out(x + half, high, z + .2f), _cloth, true);
            for (float at = x - half + .06f; at < x + half - .08f;)
            {
                Look look = Any(Garments, .95f, Stuff.Cloth);
                float length = .62f + _luck.Below(3) * .18f;
                int count = 3 + _luck.Below(4);
                for (int i = 0; i < count && at < x + half - .05f; i++, at += .062f) Garment(look, at, high - .05f, z, length);
                at += .03f;
            }
        }

        /// <summary>One piece of clothing, seen from its side it is thin.</summary>
        private void Garment(in Look look, float x, float top, float z, float length)
        {
            Put(_metal, x - .003f, top, z - .003f, x + .003f, top + .06f, z + .003f, false);
            (float Z, float Y)[] edge = { (-.05f, 0), (-.2f, -.07f), (-.235f, -.4f), (-.2f, -length), (.2f, -length), (.235f, -.4f), (.2f, -.07f), (.05f, 0) };
            const float thick = .022f;
            foreach (int side in new[] { -1, 1 })
            {
                int first = _to.Places.Count;
                Vector3 normal = Turned(new Vector3(side, 0, 0));
                foreach ((float across, float y) in edge) _to.Add(Out(x + side * thick, top + y, z + across), normal, look.Color, new Vector2(across, y));
                for (int i = 1; i < 6; i += 2) _to.Quad(first, first + i, first + i + 1, first + i + 2);
            }
            for (int i = 0; i < edge.Length; i++)
            {
                (float Z, float Y) a = edge[i], b = edge[(i + 1) % edge.Length];
                Vector3 normal = Turned(Vector3.Normalize(new Vector3(0, a.Z - b.Z, b.Y - a.Y)));
                int first = _to.Places.Count;
                foreach ((float side, (float Z, float Y) at) in new[] { (-thick, a), (thick, a), (thick, b), (-thick, b) }) _to.Add(Out(x + side, top + at.Y, z + at.Z), normal, look.Color, new Vector2(side, at.Y));
                _to.Quad(first, first + 1, first + 2, first + 3);
            }
        }

        private void Folded(float x, float wide)
        {
            const float high = 2.2f, deep = .42f;
            Put(_wood, x - wide / 2, 0, 0, x + wide / 2, high, .02f, false);
            foreach (int side in new[] { -1, 1 }) Put(_wood, side < 0 ? x - wide / 2 : x + wide / 2 - .03f, 0, 0, side < 0 ? x - wide / 2 + .03f : x + wide / 2, high, deep, false);
            Mind(Out(x - wide / 2, 0, 0), Out(x + wide / 2, high, deep), _wood, true);
            for (int r = 0; r <= 5; r++)
            {
                float y = .08f + r * .42f;
                Put(_wood, x - wide / 2, y, 0, x + wide / 2, y + .025f, deep, false);
                if (r == 5) break;
                for (int i = 0; i < 4; i++) Pile(x - wide / 2 + .25f + i * (wide - .5f) / 3, y + .025f, deep / 2 + .02f, 3 + _luck.Below(4));
            }
            Lamp(x, 2.0f, .8f, .4f);
        }

        /// <summary>Folded clothes on top of each other.</summary>
        private void Pile(float x, float y, float z, int count)
        {
            Look look = Any(Garments, .95f, Stuff.Cloth);
            for (int i = 0; i < count; i++)
            {
                float off = _luck.Next() * .012f;
                Soft(i % 3 == 2 ? Any(Garments, .95f, Stuff.Cloth) : look, x - .15f + off, y + i * .042f, z - .16f, x + .15f + off, y + .043f + i * .042f, z + .16f, .016f, false);
            }
        }

        private void Heap(float half, float deep)
        {
            half /= 2;
            deep /= 2;
            foreach ((float grow, float y) in new[] { (0f, .78f), (-.12f, .38f) })
            {
                Soft(_wood, -half - grow, y - .04f, -deep - grow, half + grow, y, deep + grow, .01f, false);
                if (grow == 0) for (int i = 0; i < 4; i++) foreach (int side in new[] { -1, 1 }) Pile(-half + .22f + i * (2 * half - .44f) / 3, y, side * deep / 2, 2 + _luck.Below(4));
            }
            foreach (int side in new[] { -1, 1 }) foreach (int to in new[] { -1, 1 }) Put(Black, side * (half - .04f) - .02f, 0, to * (deep - .04f) - .02f, side * (half - .04f) + .02f, .74f, to * (deep - .04f) + .02f, false);
            Mind(Out(-half, 0, -deep), Out(half, .85f, deep), _wood, true);
        }

        /// <summary>A tailor's figure with a jacket or a dress.</summary>
        private void Bust(float x, float y, float z)
        {
            bool isDress = _luck.Next() < .5f;
            Look look = Any(Garments, .95f, Stuff.Cloth), body = new Look(0xd8cfbf, .8f, Stuff.Cloth);
            Turnery(_metal, x, z, 18, (.0f, y + .025f), (.16f, y + .025f), (.17f, y));
            Turnery(_metal, x, z, 8, (.014f, y), (.014f, y + .85f));
            Turnery(body, x, z, 20, (.12f, y + 1.38f), (.055f, y + 1.44f), (.05f, y + 1.52f), (.0f, y + 1.53f));
            if (isDress) Turnery(look, x, z, 26, (.0f, y + .4f), (.27f, y + .4f), (.2f, y + .75f), (.135f, y + .98f), (.165f, y + 1.18f), (.175f, y + 1.28f), (.12f, y + 1.39f), (.06f, y + 1.41f));
            else Turnery(look, x, z, 26, (.0f, y + .72f), (.18f, y + .72f), (.17f, y + .85f), (.15f, y + 1f), (.18f, y + 1.2f), (.185f, y + 1.29f), (.13f, y + 1.39f), (.065f, y + 1.42f));
            Turnery(_metal, x, z, 20, (isDress ? .139f : .154f, y + .97f), (isDress ? .139f : .154f, y + 1f));
            Mind(Out(x - .15f, y, z - .15f), Out(x + .15f, y + 1.5f, z + .15f), look, true);
            Lamp(x, y + 2.1f, z + .5f, .35f);
        }

        // ---- Books ------------------------------------------------------------------------------------------

        private void BookShop()
        {
            const float each = 1.35f;
            foreach (int turn in new[] { 1, 3 })
            {
                int count = (int)((Deep - 2f) / each);
                At(turn == 1 ? 0 : Wide, 0, turn);
                for (int i = 0; i < count; i++)
                {
                    At(turn == 1 ? 0 : Wide, 1.9f + (i + .5f) * each, turn);
                    Shelf(0, each, 2.55f);
                }
                At(turn == 1 ? 0 : Wide, 1.9f + count * each / 2, turn);
                for (int i = 0; i < 3; i++)
                {
                    float x = (i - 1) * count * each / 3;
                    Put(Black, x - .02f, 2.62f, 0, x + .02f, 2.66f, .45f, false);
                    Turnery(Gold, x, .45f, 14, (.09f, 2.52f), (.05f, 2.66f), (.0f, 2.68f));
                    Lamp(x, 2.42f, .55f, .55f);
                }
            }
            At(Wide * .66f, Deep, 2);
            for (int i = 0; i < 3; i++) Shelf((i - 1) * each, each, 2.55f);

            // Low shelves and tables in the middle.
            foreach (float z in new[] { 3.4f, 6.2f })
            {
                At(Wide * .52f, z, 0);
                Soft(_wood, -.95f, .7f, -.5f, .95f, .75f, .5f, .012f, false);
                foreach (int side in new[] { -1, 1 }) foreach (int to in new[] { -1, 1 }) Put(_dark, side * .86f - .03f, 0, to * .42f - .03f, side * .86f + .03f, .7f, to * .42f + .03f, false);
                Mind(Out(-.95f, 0, -.5f), Out(.95f, .85f, .5f), _wood, true);
                for (int i = 0; i < 6; i++)
                {
                    foreach (int side in new[] { -1, 1 })
                    {
                        int count = 1 + _luck.Below(5);
                        for (int k = 0; k < count; k++) Put(Any(Covers, .6f), -.86f + i * .3f, .75f + k * .032f, side * .24f - .13f, -.65f + i * .3f + _luck.Next() * .015f, .78f + k * .032f, side * .24f + .13f, false);
                    }
                }
                Pendant(-.5f, 0, 2.1f, .75f);
                Pendant(.5f, 0, 2.1f, .75f);
            }

            // A corner to read in, and the till.
            At(Wide * .7f, 1.6f, 0);
            Rugs(0, 1.5f, .95f);
            At(Wide * .7f - 1.1f, 1.6f, 1);
            Armchair(0, -.35f);
            At(Wide * .7f + 1.2f, 1.6f, 3);
            Armchair(0, -.35f);
            At(Wide * .7f, 1.6f, 0);
            Turnery(_wood, .05f, 0, 24, (.0f, .45f), (.25f, .45f), (.25f, .49f), (.0f, .49f));
            Turnery(_dark, .05f, 0, 10, (.12f, 0), (.03f, .06f), (.03f, .45f));
            Cup(.1f, .49f, .05f, White);
            FloorLamp(.05f, -.75f);
            At(Wide * .2f, Deep, 2);
            Put(_accent, -2f, 0, 0, 1.4f, High, .012f, false);
            Pictures(-.2f, 2f, .014f, 1.2f, .8f);
            Till(-.1f, 1.9f, 1.1f);
            Stand(.1f, .62f, 4);
            At(Wide * .52f, 4.7f, 0);
            Stand(1.9f, .3f, 2, 1);
            At(0, 0, 0);
            Spots(3, 3, .6f);
        }

        // ---- Jewels ------------------------------------------------------------------------------------------

        private void Jeweler()
        {
            At(Wide / 2, Deep, 2);
            Put(_accent, -Wide / 2 + .05f, 0, 0, Wide / 2 - .05f, High - .14f, .012f, false);
            foreach (int side in new[] { -1, 1 }) Niches(side * 3.6f);
            Pictures(0, 2.1f, .014f, 1.7f, 1.05f);

            // Cases in a half round. Whoever sells stands inside of it.
            foreach (float x in new[] { -1.85f, 0, 1.85f }) Case(x, 2.2f, 1.7f);
            Stand(0, 1.4f, 0);
            Stand(1.9f, 1.4f, 1);
            foreach (int turn in new[] { 1, 3 })
            {
                At(turn == 1 ? 0 : Wide, Deep * .42f, turn);
                Put(_accent, -1.9f, 0, 0, 1.9f, High - .14f, .012f, false);
                Case(-.95f, .7f, 1.7f);
                Case(.95f, .7f, 1.7f);
                Bright(0, 3.4f, 2.5f);
                Pictures(0, 1.85f, .014f, 1.6f, .9f);
            }

            // A place to sit under the big lamp.
            At(Wide / 2, Deep * .36f, 0);
            Rugs(0, 1.7f, 1.2f);
            Turnery(_counter, 0, 0, 32, (.0f, .44f), (.38f, .44f), (.39f, .46f), (.38f, .48f), (.0f, .48f));
            Turnery(Gold, 0, 0, 24, (.26f, 0), (.05f, .05f), (.05f, .44f));
            Mind(Out(-.35f, 0, -.35f), Out(.35f, .48f, .35f), _counter, true);
            Turnery(White, 0, 0, 16, (.05f, .48f), (.09f, .56f), (.05f, .7f), (.06f, .73f));
            for (int i = 0; i < 9; i++) Ball(new Look(0xe9e2dc, .8f), MathF.Cos(i * 2.4f) * .035f * (i % 3 + 1), .78f + i % 4 * .045f, MathF.Sin(i * 2.4f) * .035f * (i % 3 + 1), .045f);
            At(Wide / 2 - 1.2f, Deep * .36f, 1);
            Armchair(0, -.4f);
            At(Wide / 2 + 1.2f, Deep * .36f, 3);
            Armchair(0, -.4f);
            At(Wide / 2, Deep * .36f, 0);
            Chandelier(2.5f);
            At(0, 0, 0);
            foreach (float x in new[] { Wide - .6f, 3.1f }) Plant(x, .6f, 1.3f);
            Spots(4, 3, .6f);
        }

        /// <summary>A case on a base of wood, with light on the jewels in it.</summary>
        private void Case(float x, float z, float wide)
        {
            float half = wide / 2;
            Soft(_wood, x - half, 0, z - .28f, x + half, .78f, z + .28f, .012f);
            Put(Gold, x - half - .005f, .1f, z - .285f, x + half + .005f, .115f, z + .285f, false);
            Put(new Look(0xe6dfd0, .95f, Stuff.Cloth), x - half + .02f, .78f, z - .26f, x + half - .02f, .8f, z + .26f, false);
            foreach (int side in new[] { -1, 1 }) foreach (int to in new[] { -1, 1 }) Put(Gold, x + side * (half - .008f) - .008f, .78f, z + to * .272f - .008f, x + side * (half - .008f) + .008f, 1.06f, z + to * .272f + .008f, false);
            foreach (int to in new[] { -1, 1 })
            {
                Put(Gold, x - half, 1.05f, z + to * .272f - .008f, x + half, 1.066f, z + to * .272f + .008f, false);
                Put(Gold, x + to * (half - .008f) - .008f, 1.05f, z - .28f, x + to * (half - .008f) + .008f, 1.066f, z + .28f, false);
            }
            Put(Panel, x - half + .03f, 1.035f, z - .262f, x + half - .03f, 1.048f, z - .25f, false);
            Mind(Out(x - half, .78f, z - .28f), Out(x + half, 1.06f, z + .28f), Gold, true);
            for (int i = 0; i < 7; i++)
            {
                float at = x - half + .15f + i * (wide - .3f) / 6;
                Look metal = _luck.Next() < .7f ? Gold : Steel;
                if (i % 2 == 0)
                {
                    // A necklace on a small bust.
                    Turnery(Black, at, z - .06f, 14, (.05f, .8f), (.06f, .86f), (.045f, .92f), (.02f, .95f), (.02f, .99f), (.0f, .99f));
                    Turnery(metal, at, z - .06f, 16, (.05f, .905f), (.047f, .918f));
                    Ball(new Look(new uint[] { 0x2f6fb0, 0xb02a3a, 0x2f8a5c, 0xe8eef2 }[_luck.Below(4)], .05f), at, .89f, z - .008f, .011f);
                }
                else for (int k = 0; k < 3; k++)
                    {
                        Soft(Black, at - .035f, .8f, z - .14f + k * .13f, at + .035f, .835f, z - .06f + k * .13f, .008f, false);
                        Turnery(metal, at, z - .1f + k * .13f, 12, (.014f, .835f), (.017f, .845f), (.014f, .855f));
                        Ball(new Look(0xf0f4f6, .02f), at, .862f, z - .1f + k * .13f, .008f);
                    }
            }
            Lamp(x, 1.2f, z + .1f, .3f);
        }

        private void Niches(float x)
        {
            for (int r = 0; r < 3; r++)
            {
                for (int i = 0; i < 3; i++)
                {
                    (float left, float low) = (x - 1.05f + i * .72f, 1f + r * .6f);
                    Put(Gold, left - .02f, low - .02f, .012f, left + .64f, low + .52f, .02f, false);
                    Put(new Look(0xd9cfba, .9f), left, low, .02f, left + .62f, low + .5f, .024f, false);
                    Put(Gold, left, low, .02f, left + .62f, low + .015f, .26f, false);
                    Put(Panel, left + .03f, low + .48f, .024f, left + .59f, low + .49f, .06f, false);
                    if ((r + i) % 2 == 0) Turnery(Black, left + .31f, .14f, 14, (.07f, low + .015f), (.085f, low + .1f), (.06f, low + .2f), (.03f, low + .25f), (.03f, low + .31f), (.0f, low + .31f));
                    else Soft(_accent, left + .16f, low + .015f, .06f, left + .46f, low + .16f, .22f, .015f, false);
                    if ((r + i) % 2 == 0) Turnery(Gold, left + .31f, .14f, 18, (.075f, low + .17f), (.066f, low + .19f));
                }
                Lamp(x, 1.35f + r * .6f, .4f, .22f);
            }
        }

        private void Chandelier(float y)
        {
            Turnery(Gold, 0, 0, 8, (.012f, y + .3f), (.012f, High));
            foreach ((float radius, float up, int count) in new[] { (.55f, 0f, 16), (.34f, .2f, 10) })
            {
                Turnery(Gold, 0, 0, 36, (radius - .012f, y + up), (radius + .012f, y + up), (radius + .012f, y + up + .035f), (radius - .012f, y + up + .035f), (radius - .012f, y + up));
                for (int i = 0; i < count; i++)
                {
                    float angle = i * 2 * MathF.PI / count;
                    Turnery(Bulb, MathF.Cos(angle) * radius, MathF.Sin(angle) * radius, 8, (.0f, y + up - .1f), (.018f, y + up - .06f), (.012f, y + up));
                }
            }
            for (int i = 0; i < 3; i++) Lamp(MathF.Cos(i * 2.1f) * .4f, y - .15f, MathF.Sin(i * 2.1f) * .4f, 1.1f);
        }

        // ---- An office --------------------------------------------------------------------------------------

        private void Offices()
        {
            // Desks at the street, and behind walls of glass a room to meet and one for the boss.
            float back = Deep - 4.1f, split = Wide * .54f, sill = Plan.Class == 0 ? .85f : .35f, top = High - .3f;
            Rooms.Add(new Room("desks", 0, 0, Wide, back));
            Rooms.Add(new Room("meeting", 0, back, split, Deep));
            Rooms.Add(new Room("boss", split, back, Wide, Deep));
            At(0, 0, 0);
            Put(_floor, -.1f, -.2f, -.1f, Wide + .1f, 0, Deep + .1f);
            _to = Ceiling;
            Put(_ceilingLook, -Outer, High, -Outer, Wide + Outer, High + .2f, Deep + Outer);
            _to = Shape;
            var front = new List<(float, float, float, float)>();
            for (int i = 0; i < 4; i++) front.Add(Between(Wide * (i + .5f) / 4, Wide / 4 - .35f, sill, top));
            Wall(0, -Outer / 2, -Outer, Wide + Outer, Outer, front, false);
            Wall(0, Deep + Outer / 2, -Outer, Wide + Outer, Outer, new List<(float, float, float, float)> { Between(split / 2, split - 1.6f, sill, top), Between((split + Wide) / 2, Wide - split - 1.6f, sill, top) }, false);
            Wall(1, -Outer / 2, -Outer, Deep + Outer, Outer, new List<(float, float, float, float)>(), false);
            Wall(1, Wide + Outer / 2, -Outer, Deep + Outer, Outer, new List<(float, float, float, float)> { Between(back / 2, 3.4f, sill, top) }, false);
            Wall(0, back, 0, Wide, Inner, new List<(float, float, float, float)> { (.5f, .5f + DoorWide, 0, DoorHigh + .1f), (1.75f, split - .3f, .08f, High - .25f), (split + .35f, split + .35f + DoorWide, 0, DoorHigh + .1f), (split + 1.6f, Wide - .3f, .08f, High - .25f) }, false);
            Wall(1, split, back, Deep, Inner, new List<(float, float, float, float)>(), false);
            At(0, 1.6f, 1);
            Door(0, .03f, false);

            // The first desk is for guests.
            At(0, 4.6f, 1);
            Put(_accent, -1.6f, 0, 0, 1.6f, High - .05f, .012f, false);
            Pictures(0, 1.75f, .014f, 1.7f, .8f);
            Till(0, 2.2f, 1.25f);
            Stand(0, .75f, 1);

            // Four desks, two and two against each other.
            foreach (float x in new[] { Wide * .5f, Wide * .8f })
            {
                foreach (int turn in new[] { 1, 3 })
                {
                    foreach (float z in new[] { 1.75f, 4.15f })
                    {
                        At(x, z, turn);
                        Workplace();
                    }
                }
                At(x, 2.95f, 1);
                Put(_accent, -2.35f, .75f, -.015f, 2.35f, 1.12f, .015f, false);
            }
            At(0, 0, 0);
            Plant(Wide - .5f, .5f, 1.2f);
            Plant(3.1f, .5f, 1.15f);
            Plant(Wide - .5f, back - .55f, 1.2f);
            At(Wide * .65f, back - .55f, 0);
            Stand(0, -.6f, 2, 3);
            for (int i = 0; i < 3; i++) Tile(Wide * (i + .5f) / 3, back * .3f, .95f);
            for (int i = 0; i < 3; i++) Tile(Wide * (i + .5f) / 3, back * .75f, .95f);

            // The table to meet at, with a screen on the wall.
            float middle = (back + Deep) / 2 + .1f;
            At(split / 2 + .15f, middle, 1);
            Dining(6);
            At(split - Inner / 2, middle, 3);
            Soft(Black, -.95f, 1f, .02f, .95f, 2.05f, .06f, .008f, false);
            Sheet(Glow, -.93f, 1.02f, .93f, 2.03f, .0615f);
            Lamp(0, 1.5f, .5f, .3f, true);
            Tile(split / 2, middle, .7f);

            // The boss has a big desk, shelves and a sofa for guests.
            At(Wide, middle - .1f, 3);
            Put(_accent, -1.9f, 0, 0, 1.9f, High - .05f, .012f, false);
            Shelf(-1.15f, 1.2f, 2.1f);
            Shelf(1.15f, 1.2f, 2.1f);
            Pictures(0, 1.7f, .014f, .8f, 1f);
            At(Wide - 2.35f, middle - .1f, 1);
            Desk(0, Plan.Class == 2 ? 2.1f : 1.8f);
            At(split + Inner / 2, middle + .5f, 1);
            Sofa(0, .05f, 1.9f);
            Tile((split + Wide) / 2, middle, .8f);
            At(0, 0, 0);
            Plant(Wide - .5f, Deep - .5f, 1.15f);
        }

        /// <summary>A flat square lamp in the ceiling.</summary>
        private void Tile(float x, float z, float strength)
        {
            At(0, 0, 0);
            _to = Ceiling;
            Put(Panel, x - .3f, High - .012f, z - .3f, x + .3f, High - .004f, z + .3f, false);
            Put(_trim, x - .33f, High - .008f, z - .33f, x + .33f, High, z + .33f, false);
            _to = Shape;
            foreach (int side in new[] { -1, 1 }) Lamp(x + side * .2f, High - .35f, z, strength);
        }

        /// <summary>A desk with a screen, a lamp and a chair. Its back is where the next one begins.</summary>
        private void Workplace()
        {
            const float half = 1.1f;
            Soft(_wood, -half, .71f, .02f, half, .745f, .82f, .008f);
            foreach (int side in new[] { -1, 1 }) foreach (float to in new[] { .08f, .76f }) Put(White, side * (half - .05f) - .02f, 0, to - .02f, side * (half - .05f) + .02f, .71f, to + .02f, false);
            Mind(Out(-half, 0, 0), Out(half, .745f, .82f), _wood, true);
            float at = _luck.Next() * .3f - .15f;
            Put(Black, at - .1f, .745f, .16f, at + .1f, .757f, .34f, false);
            Put(Black, at - .02f, .755f, .2f, at + .02f, .95f, .23f, false);
            Soft(Black, at - .33f, .9f, .23f, at + .33f, 1.28f, .255f, .006f, false);
            Sheet(Glow, at - .32f, .91f, at + .32f, 1.27f, .257f);
            Put(Black, at - .2f, .745f, .5f, at + .2f, .758f, .62f, false);
            Soft(Black, at + .27f, .745f, .52f, at + .33f, .77f, .61f, .012f, false);
            Cup(at - .5f, .745f, .45f, _pillow);
            for (int i = 0; i < 1 + _luck.Below(4); i++) Put(i % 2 == 0 ? _linen : _pillow, half - .4f, .745f + i * .018f, .3f, half - .16f, .762f + i * .018f, .6f, false);
            Lamp(at, 1.08f, .5f, .16f, true);

            // The chair turns and rolls.
            float off = _luck.Next() * .3f - .15f;
            Soft(Black, off - .24f, .44f, .95f, off + .24f, .52f, 1.4f, .035f, false);
            Soft(Black, off - .22f, .6f, 1.36f, off + .22f, 1.08f, 1.42f, .03f, false);
            Turnery(Steel, off, 1.17f, 10, (.03f, .08f), (.025f, .44f));
            for (int i = 0; i < 5; i++)
            {
                float angle = i * 1.2566f;
                Ball(Black, off + MathF.Cos(angle) * .26f, .03f, 1.17f + MathF.Sin(angle) * .26f, .03f);
                Ball(Steel, off + MathF.Cos(angle) * .13f, .07f, 1.17f + MathF.Sin(angle) * .13f, .028f);
            }
            Turnery(Steel, off, 1.17f, 10, (.28f, .055f), (.06f, .09f));
            Mind(Out(off - .24f, 0, .95f), Out(off + .24f, 1.05f, 1.42f), Black, true);
        }
    }
}
