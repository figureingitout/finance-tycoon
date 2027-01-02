using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;

namespace Tycoon.Screens
{
    /// <summary>
    /// The ranch land outside a city, on foot: fields with a fence and a gate around each ranch, dirt lanes between them, ponds, and a house in the
    /// corner that is farthest from the lane. The same places as on the map, see RangeMap.cs. Meters like in <see cref="WalkTown"/>: a field is as
    /// wide as two blocks with their streets, and the lanes lie where every other street of a city is.
    /// </summary>
    public sealed class WalkRange
    {
        /// <summary>From one field to the next, a field without its lane, and how far out in the lane a fence stands.</summary>
        public const float Field = 2 * WalkTown.Pitch, Inside = Field - WalkTown.Street, Out = 1.1f;

        /// <summary>So many fields, and so many blocks with their streets, from one side to the other.</summary>
        internal const int Fields = LotMaker.Fields, Blocks = 2 * Fields;

        /// <summary>How far the whole land goes before it begins again.</summary>
        public const float Around = Fields * Field;

        /// <summary>From the left edge of a ranch: where its gate begins and ends, and the middle of the drive. The same as in walk/models/pasture.py.</summary>
        internal const float GateFrom = 16.1f, GateTo = 19.9f, Drive = (GateFrom + GateTo) / 2;

        /// <summary>How high the ground is, and the yard of a house.</summary>
        internal const float Low = 0.02f, Yard = 0.18f;

        /// <summary>The places on the map count from the middle of the lanes.</summary>
        private const float Half = WalkTown.Street / 2;

        /// <summary>The picture of the ground has so many dots to a side.</summary>
        public const int Dots = 640;

        /// <summary>One ranch with everything that belongs to it.</summary>
        internal sealed class Ranch
        {
            public readonly LotQuote Lot;

            /// <summary>Its nearest left corner and its size, without the lanes around it.</summary>
            public readonly float X, Y, Wide, Deep;
            public readonly bool HasHouse;

            public Ranch(LotQuote lot)
            {
                Lot = lot;
                (X, Y) = ((lot.Block % Fields) * Field, (Fields - lot.Block / Fields - lot.FieldsDeep) * Field);
                (Wide, Deep) = (lot.FieldsWide * Field - WalkTown.Street, lot.FieldsDeep * Field - WalkTown.Street);
                HasHouse = lot.Building.Length > 0 || lot.Works >= Fix.Zero;
            }

            /// <summary>How far a place is outside of its edges, or less than 0 inside.</summary>
            public float Away(float x, float y) => MathF.Max(MathF.Max(X - x, x - X - Wide), MathF.Max(Y - y, y - Y - Deep));
        }

        // Where a field has a worn path, trees, a pond, and bales of hay and a windmill. The same numbers as in art/country.py, from the middle of its lanes.
        private static readonly (float X, float Y)[][] Paths =
        {
            new[] { (40f, 2f), (38f, 26f), (52f, 44f), (66f, 74f) }, new[] { (4f, 24f), (30f, 18f), (44f, 20f) }, new[] { (40f, 40f), (56f, 58f), (75f, 60f) },
        };
        private static readonly (float X, float Y)[][] Trees =
        {
            new[] { (68f, 12f), (72f, 19f), (71f, 60f), (74f, 52f), (48f, 8f), (44f, 12f), (20f, 9f) }, new[] { (67f, 39f), (72f, 33f), (72f, 60f), (20f, 12f), (46f, 62f), (27f, 8f), (73f, 10f) },
            new[] { (72f, 10f), (30f, 10f), (37f, 8f), (66f, 46f), (73f, 40f), (20f, 13f), (74f, 62f) },
        };
        private const int WithPond = 1, WithMill = 2;
        private const float PondX = 54 - Half, PondY = 24 - Half, PondWide = 13, PondDeep = 9;

        /// <summary>What a herd walks around in each kind of field: the pond, or the windmill with its tank and the hay.</summary>
        private static readonly (float X, float Y, float Far)[][] Things =
        {
            Array.Empty<(float, float, float)>(), new[] { (PondX, PondY, 14.2f) }, new[] { (53.2f - Half, 56.6f - Half, 6f), (58 - Half, 23 - Half, 11.5f) },
        };

        internal readonly List<Ranch> Ranches = new List<Ranch>();
        private readonly Ranch[] _owners = new Ranch[Fields * Fields];
        private readonly int[] _kinds = new int[Fields * Fields];

        public readonly LandLook Look;

        /// <summary>
        /// The ground seen from above, from the south west, with four numbers for each dot: how bare it is, water (more than a half) and the mud around it, how far
        /// the middle of a lane is away in quarters of a meter times 1 / 255, and how much grass grows there. It repeats like the land.
        /// </summary>
        public readonly byte[] Ground;

        // The colors of each kind of land, the same as in art/country.py: the ground, where it is lighter and darker, bare earth, and three kinds of grass.
        private static readonly uint[][] Soils =
        {
            new uint[] { 0x596a34, 0x758045, 0x44562a, 0x736049, 0x5f7a30, 0x7a8b3e, 0x47602a }, new uint[] { 0x80784a, 0x9f935e, 0x67693c, 0x80694c, 0x9a8c4a, 0xb3a35e, 0x74753a },
            new uint[] { 0x8f7a57, 0xb0946a, 0x7a6a43, 0x957c5f, 0xa08f5c, 0xbba673, 0x7c7d55 },
        };

        /// <summary>The colors of the ground and the grass, linear. In the fourth place of the first is how thick the grass stands, up to 1.</summary>
        public Vector4[] Soil
        {
            get
            {
                static float Linear(uint value) => MathF.Pow((value & 255) / 255f, 2.2f);
                Vector4[] colors = Array.ConvertAll(Soils[(int)Look], color => new Vector4(Linear(color >> 16), Linear(color >> 8), Linear(color), 1));
                colors[0].W = Look == LandLook.Green ? 1 : Look == LandLook.Prairie ? 0.85f : 0.45f;
                return colors;
            }
        }

        internal WalkRange(TownView town)
        {
            Look = town.Quote.Range!.Look;
            foreach (LotQuote lot in town.Lots)
            {
                var ranch = new Ranch(lot);
                Ranches.Add(ranch);
                int column = lot.Block % Fields, back = lot.Block / Fields;
                for (int y = 0; y < lot.FieldsDeep; y++)
                {
                    for (int x = 0; x < lot.FieldsWide; x++)
                    {
                        int at = (Fields - 1 - back - y) * Fields + column + x;
                        _owners[at] = ranch;
                        _kinds[at] = RangeMap.FieldAt(town.Quote.Index, column + x + 1, back + y + 1, ranch.HasHouse && x == 0 && y == 0);
                    }
                }
            }
            Ground = Paint();
        }

        /// <summary>True if the land can be walked on: every field belongs to somebody.</summary>
        internal static bool Fits(TownView town)
        {
            int fields = 0;
            foreach (LotQuote lot in town.Lots) fields += lot.FieldsWide * lot.FieldsDeep;
            return fields == Fields * Fields;
        }

        private static int Wrap(int value) => (value % Fields + Fields) % Fields;

        private static float Wrap(float value) => value - MathF.Floor(value / Around) * Around;

        /// <summary>Where the middle of a drive is so many meters from the front of a ranch, from its left edge. It bends a little.</summary>
        internal static float DriveAt(float inY) => Drive - 0.8f * MathF.Sin(inY * 0.14f) * Share(inY / 8);

        /// <summary>Where to begin a walk: at a ranch with a house and many animals.</summary>
        internal LotQuote Nicest
        {
            get
            {
                (Ranch best, int most) = (Ranches[0], -1);
                foreach (Ranch ranch in Ranches)
                {
                    int animals = ranch.HasHouse ? 1 : 0;
                    foreach (GrazingView herd in ranch.Lot.Grazing) animals += RangeMap.Shown(herd.Grown, ranch.Lot) * (ranch.HasHouse ? 4 : 1);
                    if (animals > most) (best, most) = (ranch, animals);
                }
                return best.Lot;
            }
        }

        /// <summary>The ranch of a lot.</summary>
        internal Ranch Of(LotQuote lot) => _owners[(Fields - 1 - lot.Block / Fields) * Fields + lot.Block % Fields];

        /// <summary>How far outside the nearest ranch a place is, or less than 0 on a ranch. In a lane there is at most one of them closer than the middle.</summary>
        /// <param name="ranch">The nearest one, and where the place is from its nearest left corner.</param>
        internal float Away(float x, float y, out Ranch ranch, out float inX, out float inY)
        {
            int column = (int)MathF.Floor(x / Field), row = (int)MathF.Floor(y / Field);
            float best = float.MaxValue;
            (ranch, inX, inY) = (null!, 0, 0);
            for (int i = 0; i < 4; i++)
            {
                int atColumn = column + i % 2, atRow = row + i / 2;
                Ranch one = _owners[Wrap(atRow) * Fields + Wrap(atColumn)];

                // Its corner in the round where this field is.
                float toX = one.X + (atColumn - Wrap(atColumn)) * Field, toY = one.Y + (atRow - Wrap(atRow)) * Field, far = one.Away(x - toX + one.X, y - toY + one.Y);
                if (far < best) (best, ranch, inX, inY) = (far, one, x - toX, y - toY);
            }
            return best;
        }

        /// <summary>True in a lane, as far from the fences as the sidewalks of a street are wide.</summary>
        internal bool IsRoad(float x, float y, float more) => Away(x, y, out _, out _, out _) > WalkTown.Sidewalk - more;

        internal float HighAt(float x, float y)
        {
            float far = Away(x, y, out Ranch ranch, out float inX, out float inY);
            return far < 0 && ranch.HasHouse && inX < WalkTown.Block && inY > ranch.Deep - WalkTown.Block ? Yard : Low;
        }

        /// <summary>True at a fence or in a pond. What has a model knows that by itself.</summary>
        internal bool IsSolid(float x, float y)
        {
            float far = Away(x, y, out _, out float inX, out float inY);
            if (MathF.Abs(far - Out) < 0.13f) return !(inY < 0 && inX > GateFrom && inX < GateTo);
            return far < 0 && InPond(x, y) < 1;
        }

        /// <summary>How far a place is from the middle of a pond: less than 1 in the water, and a large number where there is none.</summary>
        internal float InPond(float x, float y)
        {
            int column = (int)MathF.Floor(x / Field), row = (int)MathF.Floor(y / Field);
            if (_kinds[Wrap(row) * Fields + Wrap(column)] != WithPond) return 99;
            float offX = (x - column * Field - PondX) / PondWide, offY = (y - row * Field - PondY) / PondDeep, angle = MathF.Atan2(offY, offX);
            return MathF.Sqrt(offX * offX + offY * offY) / (0.86f + 0.09f * MathF.Sin(3 * angle) + 0.05f * MathF.Sin(5 * angle + 1));
        }

        /// <summary>What a herd goes around on a ranch: round places, in meters from the same corner as everything.</summary>
        internal List<(float X, float Y, float Far)> AroundOf(Ranch ranch)
        {
            var around = new List<(float X, float Y, float Far)>();
            int column = (int)(ranch.X / Field + 0.5f), row = (int)(ranch.Y / Field + 0.5f);
            for (int y = 0; y < ranch.Lot.FieldsDeep; y++)
            {
                for (int x = 0; x < ranch.Lot.FieldsWide; x++)
                {
                    int kind = _kinds[(row + y) * Fields + column + x];
                    float left = (column + x) * Field, near = (row + y) * Field;
                    for (int k = 0; k < TreesOf(Look); k++)
                    {
                        (float treeX, float treeY) = (left + Trees[kind][k].X - Half, near + Trees[kind][k].Y - Half);
                        if (!InYard(ranch, treeX, treeY)) around.Add((treeX, treeY, 1.5f));
                    }
                    foreach ((float atX, float atY, float far) in Things[kind]) around.Add((left + atX, near + atY, far));
                }
            }
            if (ranch.HasHouse) around.Add((ranch.X + WalkTown.Block / 2 - 1, ranch.Y + ranch.Deep - WalkTown.Block / 2 + 1, 23.5f));
            return around;
        }

        private static bool InYard(Ranch ranch, float x, float y) => ranch.HasHouse && x < ranch.X + WalkTown.Block + 2 && y > ranch.Y + ranch.Deep - WalkTown.Block - 2;

        private static int TreesOf(LandLook look) => look == LandLook.Green ? 7 : look == LandLook.Prairie ? 4 : 2;

        /// <summary>Puts houses, fences, gates and everything else into the blocks.</summary>
        internal void Furnish(List<WalkThing>[] blocks, WalkModels models)
        {
            void Add(WalkThing thing, float x, float y)
            {
                (int column, int row) = WalkTown.BlockAt(x + 0.01f, y + 0.01f); // Rounding must not put a house into the block before. Some fences begin right before the first block, which is the end of the last one.
                (thing.X, thing.Y) = (x - column * WalkTown.Pitch, y - row * WalkTown.Pitch);
                blocks[(row + Blocks) % Blocks * Blocks + (column + Blocks) % Blocks].Add(thing);
            }
            WalkThing Of(string name) { WalkModel model = models.Get(name); return new WalkThing { Model = model, Wide = model.Wide, Deep = model.Deep }; }
            string wood = Look == LandLook.Green ? "fence-rails-" : "fence-wire-";
            foreach (Ranch ranch in Ranches)
            {
                LotQuote lot = ranch.Lot;
                if (ranch.HasHouse)
                {
                    string picture = CityMap.PictureOf(lot);
                    WalkModel model = models.Get(WalkThing.Bare(picture));
                    var house = new WalkThing { Model = model, Paints = WalkThing.PaintsOf(picture, model), Lot = lot, Wide = WalkTown.Block, Deep = WalkTown.Block };
                    Add(house, ranch.X, ranch.Y + ranch.Deep - WalkTown.Block);
                    WalkTown.Furnish(house);
                }
                foreach ((string name, float x, float y) in new[]
                {
                    (wood + lot.FieldsWide + "g", -Out, -Out - 0.12f), (wood + lot.FieldsWide + "x", -Out, ranch.Deep + Out - 0.12f), (wood + lot.FieldsDeep + "y", -Out - 0.12f, -Out), (wood + lot.FieldsDeep + "y", ranch.Wide + Out - 0.12f, -Out),
                })
                {
                    WalkThing fence = Of(name);
                    fence.IsFence = true;
                    Add(fence, ranch.X + x, ranch.Y + y);
                }
                WalkThing gate = Of("gateway-0");
                (gate.Lot, gate.IsGate) = (lot, true);
                Add(gate, ranch.X + Drive - gate.Wide / 2, ranch.Y - Out - gate.Deep / 2);
            }
            var luck = new WalkLuck((uint)(7 + Ranches[0].Lot.Number));
            for (int i = 0; i < _kinds.Length; i++)
            {
                (float left, float near, int kind, Ranch ranch) = (i % Fields * Field, i / Fields * Field, _kinds[i], _owners[i]);
                if (kind == WithMill)
                {
                    Add(Of("mill-0"), left + 44.5f, near + 47.5f);
                    Add(Of("bales-0"), left + 46.2f, near + 9.5f);
                }
                for (int k = 0; k < 4; k++)
                {
                    // Stones in every block, but not in a yard, on a drive or in a pond.
                    (float x, float y) = (left + k % 2 * WalkTown.Pitch, near + k / 2 * WalkTown.Pitch);
                    if (InYard(ranch, x + 1, y + 1) || (kind == WithMill && k % 2 == 1)) continue;
                    bool hasPond = kind == WithPond && k == 1;
                    Add(Of(x < ranch.X + 1 ? "rocks-2" : hasPond ? "rocks-0" : "rocks-" + luck.Below(3)), x, hasPond ? y + 14 : y);
                }

                // Trees, and bushes where the land is drier. They belong to something in their block.
                void Grow(float x, float y, float up, float wide, float high)
                {
                    (int column, int row) = WalkTown.BlockAt(x, y);
                    List<WalkThing> things = blocks[row * Blocks + column];
                    if (InYard(ranch, x, y) || things.Count == 0) return;
                    things[0].Trees = new List<WalkTree>(things[0].Trees) { new WalkTree(x - column * WalkTown.Pitch, y - row * WalkTown.Pitch, up, wide, high, luck.Next() * 6) }.ToArray();
                }
                for (int k = 0; k < TreesOf(Look); k++)
                {
                    float size = 0.85f + luck.Next() * 0.35f;
                    (float wide, float high) = Look == LandLook.Dry ? (1.05f, 0.62f) : (1.75f, 1.35f);
                    Grow(left + Trees[kind][k].X - Half, near + Trees[kind][k].Y - Half, 0, size * wide, size * high);
                }
                for (int k = Look == LandLook.Green ? 3 : Look == LandLook.Prairie ? 9 : 18; k > 0; k--)
                {
                    (float x, float y, float size) = (left + 3 + luck.Next() * (Inside - 6), near + 3 + luck.Next() * (Inside - 6), 0.2f + luck.Next() * 0.2f);
                    bool isFree = InPond(x, y) > 1.3f && MathF.Abs(x - ranch.X - Drive) > 4;
                    foreach ((float thingX, float thingY, float far) in Things[kind]) isFree &= (x - left - thingX) * (x - left - thingX) + (y - near - thingY) * (y - near - thingY) > far * far;
                    if (isFree) Grow(x, y, -2.6f * size, size, size); // Without its trunk.
                }
            }
        }

        private static float Share(float value) => MathF.Max(0, MathF.Min(1, value));

        private static float Far(float x, float y, (float X, float Y)[] line)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 1 < line.Length; i++)
            {
                (float wayX, float wayY) = (line[i + 1].X - line[i].X, line[i + 1].Y - line[i].Y);
                float t = Share(((x - line[i].X) * wayX + (y - line[i].Y) * wayY) / (wayX * wayX + wayY * wayY));
                float offX = x - line[i].X - t * wayX + 1.6f * MathF.Sin(y * 0.21f), offY = y - line[i].Y - t * wayY + 1.6f * MathF.Sin(x * 0.17f);
                best = MathF.Min(best, MathF.Sqrt(offX * offX + offY * offY));
            }
            return best;
        }

        /// <summary>How far the middle of a lane is from a place between the ranches. Where lanes meet, each goes on as far as the middle.</summary>
        private float LaneAt(float x, float y, float away)
        {
            int column = (int)(x / Field), row = (int)(y / Field);
            (float offX, float offY) = (x - column * Field - Inside - Half, y - row * Field - Inside - Half);
            if (offX < -Half || offY < -Half) return Half - away;
            Ranch At(int right, int up) => _owners[Wrap(row + up) * Fields + Wrap(column + right)];
            (int toX, int toY) = (offX > 0 ? 1 : 0, offY > 0 ? 1 : 0);
            float best = At(toX, 0) != At(toX, 1) ? MathF.Abs(offY) : Half;
            return At(0, toY) != At(1, toY) ? MathF.Min(best, MathF.Abs(offX)) : best;
        }

        /// <summary>The same paths, mud and lanes as on the map, see worn in art/country.py.</summary>
        private byte[] Paint()
        {
            const float size = Around / Dots;
            var dots = new byte[4 * Dots * Dots];
            static byte Level(float share) => (byte)MathF.Round(Share(share) * 255);
            for (int row = 0; row < Dots; row++)
            {
                for (int column = 0; column < Dots; column++)
                {
                    (float x, float y) = ((column + 0.5f) * size, (row + 0.5f) * size);
                    int at = 4 * (row * Dots + column);
                    float away = Away(x, y, out Ranch ranch, out float inX, out float inY), bare = 0, water = 0, lane = 9, grass = 1;
                    if (away > 0) lane = LaneAt(x, y, away);
                    int kind = _kinds[(int)(y / Field) * Fields + (int)(x / Field)];
                    (float fieldX, float fieldY) = (x % Field + Half, y % Field + Half);
                    if (away <= 0)
                    {
                        bare = Share(1.1f - Far(fieldX, fieldY, Paths[kind]) / 1.5f) * 0.62f * Share(-away / 5);
                        if (kind == WithMill) bare = MathF.Max(bare, MathF.Min(0.9f, 1.3f - MathF.Sqrt((fieldX - 54) * (fieldX - 54) + (fieldY - 55) * (fieldY - 55)) / 6));
                        float pond = InPond(x, y);
                        water = Share(1.5f - pond);
                        bare = MathF.Max(bare, Share(3.1f - 2.1f * pond));
                    }

                    // The drive goes from the gate to the yard, and there the ground is the one of the house.
                    bool isHome = ranch.HasHouse && away < 0 && inX < WalkTown.Block && inY > ranch.Deep - WalkTown.Block;
                    if (ranch.HasHouse && !isHome && inY < ranch.Deep - WalkTown.Block + 2 && inY > -Half) lane = MathF.Min(lane, MathF.Abs(inX - DriveAt(inY)));
                    grass = isHome ? 0 : 1 - MathF.Max(Share(1.2f * bare), Share(1.5f - lane / 2));
                    if (water > 0.47f) grass = 0;
                    (dots[at], dots[at + 1], dots[at + 2], dots[at + 3]) = (Level(bare), Level(water), Level(lane / 4), Level(grass));
                }
            }
            return dots;
        }
    }
}
