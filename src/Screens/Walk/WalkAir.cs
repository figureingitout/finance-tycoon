using System;

namespace Tycoon.Screens
{
    /// <summary>
    /// How much light reaches each spot of a neighborhood, worked out once when it opens: how much of the sky one sees from the ground between the
    /// buildings, how high these are, and the glow of shop windows and street lamps. It is a picture seen from above that repeats like the neighborhood.
    /// At the sea the rows of the first blocks and the beach come after all the others, since they are there only once.
    /// </summary>
    public sealed class WalkAir
    {
        /// <summary>Squares to a block with its street. The sky is worked out for every other one.</summary>
        private const int Fine = 64;
        private const float Cell = WalkTown.Pitch / Fine, Highest = 64, HighestSkyline = 40;

        /// <summary>Lights higher than this many meters do not reach the ground.</summary>
        private const float LightsTo = 6.5f;
        private const int Ways = 12;

        /// <summary>In meters: where it looks for buildings in each direction.</summary>
        private static readonly float[] Steps = { 1.3f, 2.6f, 4.2f, 6.5f, 9.5f, 13, 18, 25, 35 };

        public readonly int Wide, Deep;

        /// <summary>So many rows of blocks south of the neighborhood are in the picture: none, or the one at the beach and two for the sand and the sea.</summary>
        public readonly int South;
        private readonly int _town;

        /// <summary>Four numbers for each spot, from the south west: the sky, the glow, the skyline around it, and the height of what stands there.</summary>
        public readonly byte[] Dots;

        internal WalkAir(WalkTown town, WalkModels models)
        {
            South = town.Shore != null ? 3 : 0;
            (Wide, Deep, _town) = (WalkTown.Columns * Fine, (town.Rows + South) * Fine, town.Rows * Fine);
            Dots = new byte[4 * Wide * Deep];
            var high = new float[Wide * Deep];
            var glow = new float[Wide * Deep];
            for (int row = town.FirstRow; row < town.Rows; row++)
            {
                for (int column = 0; column < WalkTown.Columns; column++)
                {
                    foreach (WalkThing thing in town.Things(column, row)) Add(thing, column * WalkTown.Pitch + thing.X, row * WalkTown.Pitch + thing.Y, models.Looks, high, glow);
                }
            }

            // Every other square is enough for something as soft as the sky.
            int wide = Wide / 2, deep = Deep / 2;
            var sky = new float[wide * deep];
            var line = new float[wide * deep];
            for (int y = 0; y < deep; y++)
            {
                for (int x = 0; x < wide; x++)
                {
                    float open = 0, over = 0;
                    for (int way = 0; way < Ways; way++)
                    {
                        float angle = (way + 0.5f) * 2 * MathF.PI / Ways, across = MathF.Cos(angle) / Cell, up = MathF.Sin(angle) / Cell, steep = 0, top = 0;
                        foreach (float step in Steps)
                        {
                            float there = high[RowOf((2 * y < _town ? 2 * y : 2 * y - Deep) + (int)MathF.Round(up * step)) * Wide + Wrap(2 * x + (int)MathF.Round(across * step), Wide)];
                            if (there / step <= steep) continue;
                            (steep, top) = (there / step, there);
                        }
                        open += 1 / (1 + steep * steep); // The share of the sky over a wall, for a floor.
                        over += top;
                    }
                    (sky[y * wide + x], line[y * wide + x]) = (open / Ways, over / Ways);
                }
            }
            sky = Soften(sky, wide, deep);
            line = Soften(line, wide, deep);
            for (int y = 0; y < Deep; y++)
            {
                for (int x = 0; x < Wide; x++)
                {
                    int at = y * Wide + x, coarse = y / 2 * wide + x / 2;
                    Dots[4 * at] = Level(sky[coarse]);
                    Dots[4 * at + 1] = Level(1 - MathF.Exp(-glow[at]));
                    Dots[4 * at + 2] = Level(line[coarse] / HighestSkyline);
                    Dots[4 * at + 3] = Level(high[at] / Highest);
                }
            }
        }

        private void Add(WalkThing thing, float left, float near, float[] looks, float[] high, float[] glow)
        {
            WalkModel model = thing.Model;
            for (int face = 0; face < model.Faces; face++)
            {
                WalkCorner a = model.Corners[4 * face], c = model.Corners[4 * face + 2], b = model.Corners[4 * face + 1], d = model.Corners[4 * face + 3];
                float light = looks[a.Look * WalkModels.PartsOfALook + 3];
                float west = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)) / 100f, east = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)) / 100f;
                float south = Math.Min(Math.Min(a.Z, b.Z), Math.Min(c.Z, d.Z)) / 100f, north = Math.Max(Math.Max(a.Z, b.Z), Math.Max(c.Z, d.Z)) / 100f, middle = (a.Y + b.Y + c.Y + d.Y) / 400f;
                (float X, float Y) Turn(float x, float y) => thing.Back ? (left + model.Wide - x, near + model.Deep - y) : (left + x, near + y);
                if (light > 0)
                {
                    if (middle > LightsTo) continue;
                    float size = a.Wide * a.High / 100f;
                    if (size < 0.02f) continue;
                    (float x, float y) = Turn((west + east) / 2, (south + north) / 2);
                    float ahead = thing.Back ? -1 : 1, reach = 1.6f + middle * 0.75f;
                    Shine(glow, x + a.NormalX / 127f * ahead * 0.8f, y + a.NormalZ / 127f * ahead * 0.8f, reach, light * MathF.Min(size, 9) * (thing.IsStreet ? 3.2f : 0.16f) / (reach * reach));
                }
                else if (face < model.FarFaces && middle > 1.2f && Math.Abs((int)a.NormalY) > 80)
                {
                    (float x, float y) = Turn(west, south);
                    (float toX, float toY) = Turn(east, north);
                    if (thing.Back) (x, y, toX, toY) = (toX, toY, x, y);
                    for (int row = (int)MathF.Ceiling(y / Cell - 0.5f); (row + 0.5f) * Cell < toY; row++)
                    {
                        for (int column = (int)MathF.Ceiling(x / Cell - 0.5f); (column + 0.5f) * Cell < toX; column++)
                        {
                            int at = RowOf(row) * Wide + Wrap(column, Wide);
                            high[at] = MathF.Max(high[at], middle);
                        }
                    }
                }
            }
        }

        /// <summary>Where a row of squares is in the picture. 0 is the first one of the neighborhood, and those at the beach are less.</summary>
        private int RowOf(int row) => South == 0 || row >= 0 ? Wrap(row, _town) : Math.Max(row, -South * Fine) + Deep;

        private void Shine(float[] glow, float x, float y, float reach, float strong)
        {
            int far = (int)MathF.Ceiling(2.4f * reach / Cell), middleX = (int)MathF.Floor(x / Cell), middleY = (int)MathF.Floor(y / Cell);
            for (int row = middleY - far; row <= middleY + far; row++)
            {
                for (int column = middleX - far; column <= middleX + far; column++)
                {
                    float offX = (column + 0.5f) * Cell - x, offY = (row + 0.5f) * Cell - y, off = (offX * offX + offY * offY) / (reach * reach);
                    if (off < 5.8f) glow[RowOf(row) * Wide + Wrap(column, Wide)] += strong * MathF.Exp(-off);
                }
            }
        }

        private static float[] Soften(float[] all, int wide, int deep)
        {
            var soft = new float[all.Length];
            for (int y = 0; y < deep; y++)
            {
                for (int x = 0; x < wide; x++)
                {
                    float sum = 0;
                    for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) sum += all[Wrap(y + i, deep) * wide + Wrap(x + j, wide)];
                    soft[y * wide + x] = sum / 9;
                }
            }
            return soft;
        }

        private static int Wrap(int value, int count) => (value % count + count) % count;

        private static byte Level(float share) => (byte)Math.Max(0, Math.Min(255, (int)MathF.Round(share * 255)));
    }
}
