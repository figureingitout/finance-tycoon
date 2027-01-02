using System;
using Tycoon.Sim.Property;

namespace Tycoon.Screens
{
    /// <summary>
    /// The beach of a neighborhood at the sea: dunes, a boardwalk, sand and the water, south of the first row of blocks. It never ends to the
    /// east and west. Meters like in <see cref="WalkTown"/>, so all of it lies below 0.
    /// </summary>
    public sealed class WalkShore
    {
        /// <summary>From north to south: where the streets end, the boardwalk, the sand, about where the water begins, and where the models end.</summary>
        public const float Ends = -WalkTown.Pitch - WalkTown.Sidewalk, Boards = Ends - 8.2f, Sand = Boards - 4.2f, Water = Sand - 27, Far = Ends - 2 * WalkTown.Pitch;

        /// <summary>How high one stands on the dunes, on the boardwalk, on the sand and on the pier.</summary>
        public const float DunesHigh = 0.19f, BoardsHigh = 0.47f, SandHigh = 0.07f, PierHigh = 2.63f;

        /// <summary>Seen from the middle of the pier: half as wide as its way and its wide end. Then from north to south: the foot and the top of the stairs, where the wide end begins, and where it ends.</summary>
        internal const float PierHalf = 1.72f, PierWide = 5.4f, Foot = Sand + 0.4f, Top = Sand - 4, Widens = Far + 17.35f, PierEnds = Far + 6.5f;

        /// <summary>Which pieces follow one another, as on the map. Piece 3 has the pier, 1 the lifeguard.</summary>
        private static readonly int[] Pieces = { 1, 0, 2, 3, 0, 1, 2 };
        private const int Pier = 3;

        private readonly WalkModel[] _pieces = new WalkModel[LotMaker.Side];
        private readonly int _first;

        /// <summary>Palms grow where winters are mild.</summary>
        internal readonly bool HasPalms;

        internal WalkShore(int town, bool hasPalms, WalkModels models)
        {
            (_first, HasPalms) = (town * 2, hasPalms);
            for (int column = 0; column < _pieces.Length; column++) _pieces[column] = models.Get("beach-" + PieceAt(column));
        }

        /// <summary>The middle of the pier, which there is once in a neighborhood.</summary>
        internal float PierAt
        {
            get
            {
                int column = 0;
                while (PieceAt(column) != Pier) column++;
                return (column + 0.5f) * WalkTown.Pitch - WalkTown.Sidewalk;
            }
        }

        private int PieceAt(int column) => Pieces[(Wrap(column) + _first) % Pieces.Length];

        internal WalkModel ModelAt(int column) => _pieces[Wrap(column)];

        private static int Wrap(int column) => (column % LotMaker.Side + LotMaker.Side) % LotMaker.Side;

        /// <summary>The column of the piece at a place, and how far the place is from its left edge. Each begins with the sidewalk left of its block.</summary>
        private static (int Column, float Inside) Column(float x)
        {
            int column = (int)MathF.Floor((x + WalkTown.Sidewalk) / WalkTown.Pitch);
            return (column, x + WalkTown.Sidewalk - column * WalkTown.Pitch);
        }

        /// <summary>Where the water begins, which goes in and out like a real beach. The same as in WalkThings.shader.</summary>
        internal static float WaterAt(float x)
        {
            float turn = x / (LotMaker.Side * WalkTown.Pitch) * 2 * MathF.PI;
            return Water + 1.6f * MathF.Sin(3 * turn + 0.6f) + 0.9f * MathF.Sin(7 * turn + 2) + 0.5f * MathF.Sin(16 * turn + 1);
        }

        /// <summary>True if one cannot stand here: in the water, at the railing of the pier, or where something stands.</summary>
        internal bool IsSolid(float x, float y)
        {
            (int column, float inside) = Column(x);
            if (PieceAt(column) == Pier)
            {
                float aside = MathF.Abs(inside - WalkTown.Pitch / 2);
                if (y < Foot && y >= Widens && aside < PierHalf + 0.4f) return aside > PierHalf; // On the pier, or right beside it.
                if (y < Widens && aside < PierWide + 0.4f) return aside > PierWide || y < PierEnds || (aside < 3.35f && y < Far + 13.6f && y > Far + 7.9f); // With a small house in the middle.
            }
            return y < WaterAt(x) || _pieces[Wrap(column)].IsSolid(inside, y - Far);
        }

        /// <summary>True out on the water, but not on the pier.</summary>
        internal bool IsWater(float x, float y)
        {
            (int column, float inside) = Column(x);
            return y < WaterAt(x) && !(PieceAt(column) == Pier && MathF.Abs(inside - WalkTown.Pitch / 2) < (y < Widens ? PierWide : PierHalf) && y > PierEnds);
        }

        /// <summary>How high the ground is.</summary>
        internal float HighAt(float x, float y)
        {
            (int column, float inside) = Column(x);
            float aside = MathF.Abs(inside - WalkTown.Pitch / 2);
            if (y > Boards) return aside < 1.2f ? 0.41f : DunesHigh; // A path leads through the dunes.
            bool isPier = PieceAt(column) == Pier;
            if (isPier && y < Foot && aside < (y < Widens ? PierWide + 0.3f : PierHalf + 0.3f)) return y < Top ? PierHigh : BoardsHigh + (PierHigh - BoardsHigh) * (Foot - y) / (Foot - Top);
            if (y > Sand) return BoardsHigh;
            return aside < 1.2f && y > Sand - 3.4f ? 0.25f : SandHigh;
        }
    }
}
