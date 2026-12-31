using System;
using System.Collections.Generic;
using System.Numerics;

namespace Tycoon.Screens
{
    /// <summary>The insides of the dealers of cars and of motorcycles.</summary>
    public sealed partial class WalkHome
    {
        /// <summary>What stands on the floor to look at: its color, where it stands, how high, and the way it looks, to the left from x.</summary>
        public readonly List<(WalkRideKind Kind, uint Paint, float X, float Up, float Z, float Angle)> Rides = new List<(WalkRideKind, uint, float, float, float, float)>();

        private static readonly Look Glows = new Look(0xff9a52, 1.6f, Stuff.Lamp), Cream = new Look(0xf3efe6, .12f);

        /// <param name="degrees">The way it looks, to the left from x. The street is at -90.</param>
        private void Show(WalkRideKind kind, uint paint, float x, float z, float degrees, float up = 0)
        {
            float angle = degrees * MathF.PI / 180;
            var ride = new WalkRide("", kind, paint);
            Rides.Add((kind, paint, x, up, z, angle));

            // What one cannot walk through follows it, however it is turned.
            float half = ride.WideHalf, ends = MathF.Max(0, ride.LongHalf - half);
            int parts = Math.Max(1, (int)MathF.Ceiling(ends * 2 / .7f));
            var color = new Vector3(MathF.Pow((paint >> 16 & 255) / 255f, 2.2f), MathF.Pow((paint >> 8 & 255) / 255f, 2.2f), MathF.Pow((paint & 255) / 255f, 2.2f));
            for (int i = 0; i <= parts; i++)
            {
                float ahead = ends * (2f * i / parts - 1);
                var at = new Vector3(x + MathF.Cos(angle) * ahead, up, z + MathF.Sin(angle) * ahead);
                Blocks.Add(new Block(at + new Vector3(-half * .9f, .14f, -half * .9f), at + new Vector3(half * .9f, ride.High * .75f, half * .9f), color * .7f, true));
            }
        }

        /// <summary>A round stage with a line of light under its edge.</summary>
        private void Stage(float x, float z, float radius, float high)
        {
            At(x, z, 0);
            Turnery(Glows, 0, 0, 56, (radius - .06f, .004f), (radius - .06f, high - .045f));
            Turnery(Cream, 0, 0, 56, (radius, high - .045f), (radius, high - .008f), (radius - .01f, high), (0, high));
            Mind(new Vector3(x - radius * .72f, 0, z - radius * .72f), new Vector3(x + radius * .72f, high, z + radius * .72f), Cream, false);
            At(0, 0, 0);
        }

        /// <summary>Rows of light that lie in the paint of what stands below. See Shown in WalkThings.shader.</summary>
        private void Rows()
        {
            for (float x = 1.5f; x < Wide - .5f; x += 3) Panels(x, Deep / 2, Deep - 1.8f);
        }

        private void CarDealer()
        {
            Stage(13, 5.1f, 2.95f, .16f);
            Show(WalkRideKind.Supercar, 0xb3401a, 13, 5.1f, -62, .16f);
            Show(WalkRideKind.Sports, 0x1f3f73, 6.9f, 5, -112);
            Show(WalkRideKind.Classic, 0x7a1f24, 18.9f, 5, -118);
            Show(WalkRideKind.Sedan, 0x22262b, 23.3f, 4.9f, -78);

            // The desk is near the door, in front of a wall of wood with light behind it.
            At(4.1f, Deep, 2);
            Slats(3.4f);
            Till(0, 2.8f, 1.15f);
            Stand(.3f, .62f, 1);

            // The middle of the back wall is dark, so that what is in front of it shines.
            At(13, Deep, 2);
            Put(_accent, -4.2f, 0, 0, 4.2f, High - .1f, .03f, false);
            foreach (int side in new[] { -1, 1 }) Put(Glows, side * 4.23f - .012f, .1f, .005f, side * 4.23f + .012f, High - .2f, .02f, false);
            Pictures(0, 2.5f, .032f, 3.6f, 1.7f);
            Soft(_wood, -2.6f, 0, .05f, 2.6f, .5f, .42f, .01f);
            foreach (float x in new[] { -2.1f, -1.05f, 0, 1.05f, 2.1f }) Rim(x, .5f, .24f, .2f);

            // A place to sit and sign.
            At(20.6f, Deep, 2);
            Slats(3.6f);
            Put(_rug, -2.1f, .002f, .5f, 2.1f, .016f, 2.7f, false);
            Sofa(0, .25f, 2.5f);
            CoffeeTable(0, 1.75f);
            At(20.6f - 2.4f, Deep - .9f, 1);
            Armchair(0, -.4f);

            // Paints to choose from, on the right wall.
            At(Wide, 5.2f, 3);
            Put(_accent, -2.5f, 0, 0, 2.5f, High - .1f, .02f, false);
            uint[] paints = { 0xb3401a, 0x7a1f24, 0xc9a227, 0x2c5a3f, 0x1f3f73, 0x5a7fa8, 0xd9d6cf, 0x8c9096, 0x22262b, 0x4b2f5c };
            for (int i = 0; i < paints.Length; i++) Soft(new Look(paints[i], .1f), -2.2f + i % 5 * .9f, 1.15f + i / 5 * .75f, .02f, -1.4f + i % 5 * .9f, 1.8f + i / 5 * .75f, .07f, .03f, false);
            Bright(0, 4.4f, 2.8f);

            At(9.7f, 6.7f, 0);
            Stand(0, 0, 4, 2);
            At(16.3f, 7.4f, 0);
            Stand(0, 0, 0, 2);
            At(0, 0, 0);
            foreach (float x in new[] { 3.4f, 10, 16, 25.4f }) Plant(x, .6f, 1.35f);
            Rows();
        }

        /// <summary>A wall of narrow boards, with a line of light over it.</summary>
        private void Slats(float wide)
        {
            float half = wide / 2;
            Put(Black, -half, 0, 0, half, High - .5f, .01f, false);
            int count = (int)(wide / .11f);
            for (int i = 0; i < count; i++) Put(_wood, -half + wide * i / count + .015f, 0, .01f, -half + wide * (i + 1) / count - .015f, High - .5f, .05f, false);
            Put(Glows, -half, High - .48f, .005f, half, High - .465f, .04f, false);
            Lamp(0, High - .75f, .4f, .5f);
        }

        /// <summary>The metal part of a wheel, standing on something.</summary>
        private void Rim(float x, float y, float z, float radius)
        {
            Vector3 middle = Out(x, y + radius, z), across = Turned(Vector3.UnitX), out_ = Turned(Vector3.UnitZ);
            const int sides = 26;
            void Ring(in Look look, float inner, float innerZ, float outer, float outerZ, Vector3 lean)
            {
                int first = _to.Places.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float angle = i * 2 * MathF.PI / sides;
                    Vector3 way = across * MathF.Cos(angle) + Vector3.UnitY * MathF.Sin(angle), normal = Vector3.Normalize(way * lean.X + out_ * lean.Z);
                    _to.Add(middle + way * inner + out_ * innerZ, normal, look.Color, default);
                    _to.Add(middle + way * outer + out_ * outerZ, normal, look.Color, default);
                }
                for (int i = 0; i < sides; i++) _to.Quad(first + 2 * i, first + 2 * i + 1, first + 2 * i + 3, first + 2 * i + 2);
            }
            Ring(_metal, radius, -.08f, radius, .08f, Vector3.UnitX);
            Ring(_metal, radius * .88f, .08f, radius, .08f, Vector3.UnitZ);
            Ring(Black, 0, -.02f, radius * .9f, -.02f, Vector3.UnitZ);
            Ring(_metal, 0, .07f, radius * .2f, .06f, Vector3.UnitZ);
            for (int spoke = 0; spoke < 5; spoke++)
            {
                float angle = spoke * 2 * MathF.PI / 5 + MathF.PI / 2;
                Vector3 way = across * MathF.Cos(angle) + Vector3.UnitY * MathF.Sin(angle), side = across * -MathF.Sin(angle) + Vector3.UnitY * MathF.Cos(angle);
                int first = _to.Places.Count;
                foreach ((float along, float half) in new[] { (.12f, .032f), (.9f, .02f) }) foreach (int to in new[] { -1, 1 }) _to.Add(middle + way * (radius * along) + side * (half * to) + out_ * .065f, out_, _metal.Color, default);
                _to.Quad(first, first + 1, first + 3, first + 2);
            }
        }

        private void BikeDealer()
        {
            Stage(6.7f, 5.5f, 1.62f, .2f);
            Show(WalkRideKind.GoldBike, 0xe0a23a, 6.7f, 5.5f, -40, .2f);

            // In the window, all turned the same way.
            At(0, 0, 0);
            Soft(_wood, 3.35f, 0, .3f, Wide - .45f, .08f, 2.75f, .01f, false);
            Show(WalkRideKind.Scooter, 0x1f7f86, 4.4f, 1.5f, -52, .08f);
            Show(WalkRideKind.SportBike, 0xc8d21a, 6.6f, 1.5f, -52, .08f);
            Show(WalkRideKind.CruiseBike, 0x4a0f16, 8.8f, 1.5f, -52, .08f);
            Show(WalkRideKind.OneOff, 0x0a0b0e, 11, 1.5f, -52, .08f);
            Show(WalkRideKind.SideCar, 0x12291f, Wide - 1.75f, 4.9f, 188);
            Show(WalkRideKind.RecordBike, 0x173f86, Wide - 1.75f, 7.3f, 172);

            // Jackets, and helmets over them.
            At(0, 5.4f, 1);
            foreach (float x in new[] { -1.15f, 1.15f })
            {
                Rail(x, 1.9f, .42f, 1.5f, true);
                Put(_wood, x - .98f, 1.86f, .01f, x + .98f, 1.9f, .36f, false);
                for (int i = 0; i < 5; i++) Helmet(x - .76f + i * .38f, 1.9f, .19f);
                Bright(x, 1.9f, 2.4f);
            }

            // Paying at the back, and the bench of whoever repairs.
            At(4.1f, Deep, 2);
            Put(_accent, -2, 0, 0, 2, High - .1f, .02f, false);
            Pictures(0, 2.1f, .022f, 1.7f, 1);
            Till(0, 2.4f, 1.1f);
            Stand(.2f, .6f, 0);
            At(9.8f, Deep, 2);
            Bench();
            At(8.6f, 7.7f, 0);
            Stand(0, 0, 3, 2);
            At(3.6f, 4.4f, 0);
            Stand(0, 0, 2, 3);
            At(0, 0, 0);
            foreach (float x in new[] { 3.6f, 6.7f, 9.8f }) foreach (float z in new[] { 1.9f, 5.5f, 8.4f }) Pendant(x, z, 2.75f, 1.15f);
            Spots(4, 3, .5f);
            Plant(Wide - .5f, 9.1f, 1.2f);
        }

        private void Helmet(float x, float y, float z)
        {
            Look look = new Look(Covers[_luck.Below(Covers.Length)], .12f);
            Turnery(look, x, z, 20, (.085f, y), (.118f, y + .05f), (.128f, y + .12f), (.118f, y + .18f), (.085f, y + .225f), (.04f, y + .247f), (0, y + .25f));
            Soft(Glass, x - .085f, y + .095f, z + .06f, x + .085f, y + .165f, z + .131f, .03f, false);
        }

        /// <summary>A bench with drawers, and tools on the wall over it.</summary>
        private void Bench()
        {
            Look red = new Look(0x9a2a22, .3f), steel = new Look(0xb6babf, .3f, Stuff.Metal);
            Soft(red, -1.5f, .08f, .04f, 1.5f, .86f, .62f, .015f);
            Soft(_wood, -1.55f, .86f, .01f, 1.55f, .92f, .68f, .01f, false);
            for (int column = 0; column < 4; column++) for (int row = 0; row < 4; row++) Put(steel, -1.4f + column * .75f, .2f + row * .18f, .62f, -.88f + column * .75f, .215f + row * .18f, .64f, false);
            Put(new Look(0x2e3236, .6f), -1.5f, 1.2f, 0, 1.5f, 2.3f, .02f, false);
            for (int i = 0; i < 12; i++)
            {
                // Wrenches, from long to short.
                float x = -1.35f + i * .13f, length = .46f - i * .025f;
                Put(steel, x - .008f, 2.15f - length, .02f, x + .008f, 2.15f, .032f, false);
                Put(steel, x - .022f, 2.12f, .02f, x + .022f, 2.17f, .034f, false);
                Put(steel, x - .02f, 2.13f - length, .02f, x + .02f, 2.17f - length, .034f, false);
            }
            for (int i = 0; i < 4; i++)
            {
                Put(steel, .42f + i * .24f, 1.45f, .02f, .434f + i * .24f, 1.75f, .034f, false);
                Soft(i % 2 == 0 ? red : _pillow, .405f + i * .24f, 1.75f, .02f, .449f + i * .24f, 1.92f, .06f, .015f, false);
            }
            Rim(1.05f, .92f, .3f, .24f);
            Soft(steel, -1.2f, .92f, .2f, -.9f, 1.06f, .42f, .02f, false);
            Bright(0, 2.8f, 2.5f);
        }
    }
}
