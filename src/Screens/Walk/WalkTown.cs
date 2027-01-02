using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;

namespace Tycoon.Screens
{
    /// <summary>Something that stands in a block: a lot with its building, a park, or a piece of street.</summary>
    public sealed class WalkThing
    {
        public WalkModel Model = null!;

        /// <summary>From the nearest left corner of the block, in meters.</summary>
        public float X, Y;

        /// <summary>True if it was turned around, so that it looks at the street to the north.</summary>
        public bool Back;
        public bool IsStreet;

        /// <summary>True for a piece of beach, which is wider than its block and lies in front of it. See <see cref="WalkShore"/>.</summary>
        public bool IsBeach;

        /// <summary>True for a side of a fence on ranch land, which reaches over several blocks, and for the gate in it. See <see cref="WalkRange"/>.</summary>
        public bool IsFence, IsGate;

        /// <summary>The lot, or null for a park or a street.</summary>
        public LotQuote? Lot;
        public float Wide, Deep;

        /// <summary>From the nearest left corner of the block.</summary>
        public WalkTree[] Trees = Array.Empty<WalkTree>();

        /// <summary>What a dealer shows behind the windows. Meters from the corner of the block, like everything here.</summary>
        public WalkRide[] Shown = Array.Empty<WalkRide>();
        public WalkCar[] Cars = Array.Empty<WalkCar>();

        /// <summary>The colors of walls, roof and front door. Linear, with 1 in the fourth place, or 0 there if that part looks as it was made. Null if nothing was painted.</summary>
        public Vector4[]? Paints;

        /// <summary>The colors behind the name of a picture, such as "house-1#f1efe9,,a52a2a" for white walls and a red door.</summary>
        internal static Vector4[]? PaintsOf(string picture, WalkModel model)
        {
            int sign = picture.IndexOf('#');
            string[] colors = sign < 0 ? Array.Empty<string>() : picture.Substring(sign + 1).Split(',');
            if (colors.Length != 3) return model.Paints;
            var paints = (Vector4[])(model.Paints?.Clone() ?? new Vector4[3]);
            for (int part = 0; part < 3; part++)
            {
                if (colors[part].Length != 6 || !int.TryParse(colors[part], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int color)) continue;
                static float Linear(int value) => MathF.Pow((value & 255) / 255f, 2.2f);
                paints[part] = new Vector4(Linear(color >> 16), Linear(color >> 8), Linear(color), 1);
            }
            if (picture.StartsWith("townhouse", StringComparison.Ordinal)) paints[1] = paints[0]; // Two houses with flat roofs: the second one has its walls where others have a roof.
            return paints;
        }

        /// <summary>The name of a picture without its colors.</summary>
        internal static string Bare(string picture)
        {
            int sign = picture.IndexOf('#');
            return sign < 0 ? picture : picture.Substring(0, sign);
        }
    }

    /// <summary>
    /// A neighborhood to walk through, the same as on the map. Meters: x goes east and y goes north from the nearest left corner of the map, z
    /// goes up. Beyond its edge the neighborhood begins again, so that no street ends in nothing. At the sea it does not go on to the south: there
    /// the blocks at the beach are row -1, and after them comes the beach. Ranch land has no streets, but lanes between its fields.
    /// </summary>
    public sealed class WalkTown
    {
        public const float Lot = 14.6f, Block = 2 * Lot, Street = 11, Pitch = Block + Street, Sidewalk = 2.2f;

        /// <summary>So many blocks from west to east before the neighborhood begins again.</summary>
        public readonly int Columns = LotMaker.Side;

        /// <summary>The size of the squares it remembers as free or not. Fine enough for a fence.</summary>
        private const float Fine = 0.15f;
        private static readonly int FineSide = (int)MathF.Ceiling(Pitch / Fine);

        private readonly List<WalkThing>[] _blocks;
        private readonly Dictionary<(int Column, int Row), byte[]> _known = new Dictionary<(int, int), byte[]>();

        private readonly WalkModels _models;
        private WalkAir? _air;

        /// <summary>The beach, or null inland.</summary>
        public readonly WalkShore? Shore;

        /// <summary>The fields of ranch land, or null in a city.</summary>
        public readonly WalkRange? Range;

        public readonly TownView View;

        /// <summary>So many rows of blocks before the neighborhood begins again to the north. The row at the beach does not count.</summary>
        public readonly int Rows;

        /// <summary>The row in the south that is not repeated, or 0 if all of them are.</summary>
        public int FirstRow => Shore != null ? -1 : 0;

        /// <summary>Everything that decides how the neighborhood looks. Two with the same key look the same.</summary>
        public readonly string Key;

        public WalkTown(TownView town, WalkModels models)
        {
            _models = models;
            View = town;
            Key = KeyOf(town);
            if (town.Quote.Range != null)
            {
                Range = new WalkRange(town);
                Rows = Columns = WalkRange.Blocks;
                _blocks = new List<WalkThing>[Columns * Rows];
                for (int i = 0; i < _blocks.Length; i++) _blocks[i] = new List<WalkThing>();
                Range.Furnish(_blocks, models);
                return;
            }
            Rows = town.Lots.Exists(lot => lot.IsGrand) ? LotMaker.Side + 1 : LotMaker.Side;
            if (town.Lots.Exists(lot => lot.IsShore)) Shore = new WalkShore(town.Quote.Index, town.Quote.Sky.North < Mild, models);
            _blocks = new List<WalkThing>[LotMaker.Side * (Rows - FirstRow)];
            for (int i = 0; i < _blocks.Length; i++) _blocks[i] = new List<WalkThing>();
            foreach (LotQuote lot in All(town))
            {
                string picture = CityMap.PictureOf(lot);
                WalkModel model = models.Get(WalkThing.Bare(picture));
                _blocks[NumberOf(lot.Block)].Add(new WalkThing
                {
                    Model = model, Paints = WalkThing.PaintsOf(picture, model), Lot = lot, X = lot.Corner % 2 * Lot, Y = lot.Size == 4 || lot.Corner >= 2 ? 0 : Lot,
                    Wide = lot.Size == 1 ? Lot : Block, Deep = lot.Size == 4 ? Block : Lot, Back = lot.Size < 4 && lot.Corner < 2, // Those in the north of a block look at the street there.
                });
            }
            for (int block = 0; block < _blocks.Length; block++)
            {
                List<WalkThing> things = _blocks[block];
                int column = block % LotMaker.Side;
                bool isShore = block >= LotMaker.Side * Rows;
                if (things.Count == 0) things.Add(new WalkThing { Model = models.Get(CitySprites.Pick("park", block, worn: town.Quote.IsPoor)), Wide = Block, Deep = Block });
                things.Add(new WalkThing { Model = models.Get((CitySprites.Pick("street", block * 7 + town.Quote.Index, worn: town.Quote.IsPoor) is var street && isShore ? street.Replace("street", "street_shore") : street)), IsStreet = true });
                things.Add(new WalkThing { Model = models.Get(CitySprites.Pick("front", block * 5 + town.Quote.Index)), IsStreet = true });
                foreach (WalkThing thing in things)
                {
                    Furnish(thing);
                    Show(thing);
                }
                if (isShore) AddBeach(things, column);
                if (!things.Exists(IsSpecial)) continue;
                foreach (WalkThing thing in things)
                {
                    // Nothing stands between the street and the doors of a casino, a stadium or a hospital, or the windows of a dealer.
                    if (!thing.IsStreet) continue;
                    thing.Trees = Array.FindAll(thing.Trees, tree => tree.Y > 0 || MathF.Abs(tree.X - Lot) > 7);
                    thing.Cars = Array.FindAll(thing.Cars, car => car.Y > 0 || MathF.Abs(car.X - Lot) > 7);
                }
            }
        }

        /// <summary>Palms grow south of here. The same as on the map.</summary>
        private const int Mild = 3500;

        /// <summary>The beach in front of a block, with palms on the dunes instead of the trees at the street.</summary>
        private void AddBeach(List<WalkThing> things, int column)
        {
            things.Add(new WalkThing { Model = Shore!.ModelAt(column), X = -Sidewalk, Y = WalkShore.Far + Pitch, Wide = Pitch, Deep = 2 * Pitch, IsBeach = true });
            if (!Shore.HasPalms) return;
            foreach (WalkThing thing in things) if (thing.IsStreet) thing.Trees = Array.FindAll(thing.Trees, tree => tree.Y > 0);
            for (int i = 0; i < 2; i++)
            {
                WalkModel palm = _models.Get("palm-" + (column + i) % 2);
                things.Add(new WalkThing { Model = palm, X = i == 0 ? 3 + column * 5 % 7 : 24 - column * 3 % 5, Y = -Sidewalk - 4 + (column + i) % 2, Wide = palm.Wide, Deep = palm.Deep });
            }
        }

        /// <summary>Where the things of a block are in the list.</summary>
        private int NumberOf(int block) => block >= LotMaker.AllBlocks ? LotMaker.Side * Rows + block - LotMaker.AllBlocks : block;

        /// <summary>Every lot one can walk to, and the casinos, stadiums, gifts and dealers, which nobody can buy.</summary>
        public static IEnumerable<LotQuote> All(TownView town)
        {
            foreach (LotQuote lot in town.Lots) yield return lot;
            foreach (LotQuote lot in town.Casinos) yield return lot;
            foreach (LotQuote lot in town.Dealers) yield return lot;
        }

        /// <summary>What stands in the windows of each dealer, in meters from the left front corner of its lot: where, and the way it looks, in degrees to the left from the right.</summary>
        private static readonly (string Dealer, WalkRideKind Kind, uint Paint, float X, float Y, float Degrees)[] Windows =
        {
            ("cardealer", WalkRideKind.Classic, 0x7a1f24, 5.4f, 9, -28), ("cardealer", WalkRideKind.Supercar, 0xb3401a, 11.3f, 8.8f, -28), ("cardealer", WalkRideKind.Convertible, 0x1f3f73, 17.3f, 9, -28), ("cardealer", WalkRideKind.Coachbuilt, 0x22262b, 23.4f, 9, -28),
            ("bikedealer", WalkRideKind.CruiseBike, 0x4a0f16, 2.9f, 5.4f, -25), ("bikedealer", WalkRideKind.GoldBike, 0xe0a23a, 5.2f, 7.4f, -35), ("bikedealer", WalkRideKind.SportBike, 0xc8d21a, 9.6f, 5.4f, -25), ("bikedealer", WalkRideKind.Scooter, 0x1f7f86, 12, 5.6f, -25),
        };

        private static void Show(WalkThing thing)
        {
            if (!(thing.Lot is LotQuote lot) || lot.Dealer.Length == 0) return;
            var shown = new List<WalkRide>();
            foreach ((string dealer, WalkRideKind kind, uint paint, float x, float y, float degrees) in Windows)
            {
                if (dealer != lot.Dealer) continue;
                float angle = degrees * MathF.PI / 180, ground = dealer == "cardealer" ? 0.33f : 0.23f; // The floors of dealers_light.py.
                shown.Add(thing.Back ? new WalkRide("", kind, paint) { Ground = ground, X = thing.X + thing.Model.Wide - x, Y = thing.Y + thing.Model.Deep - y, Angle = angle + MathF.PI } : new WalkRide("", kind, paint) { Ground = ground, X = thing.X + x, Y = thing.Y + y, Angle = angle });
            }
            thing.Shown = shown.ToArray();
        }

        private static bool IsSpecial(WalkThing thing) => thing.Lot != null && (thing.Lot.Dealer.Length > 0 || thing.Lot.IsLandmark);

        /// <summary>The light between the buildings. It takes a moment the first time.</summary>
        public WalkAir Air => _air ??= new WalkAir(this, _models);

        /// <summary>How high the building on a lot is, in meters.</summary>
        internal float HighOf(LotQuote lot) => lot.IsRange ? 0 : _blocks[NumberOf(lot.Block)].Find(thing => thing.Lot?.Number == lot.Number)?.Model.High ?? 0;

        /// <summary>Changes if a building looks different now, not if only a price does.</summary>
        public static string KeyOf(TownView town)
        {
            var key = new System.Text.StringBuilder().Append(town.Quote.Index);
            foreach (LotQuote lot in All(town)) key.Append('|').Append(CityMap.PictureOf(lot));
            foreach (LotQuote lot in town.Lots) foreach (GrazingView herd in lot.Grazing) key.Append('|').Append(lot.Number).Append(herd.Kind).Append(RangeMap.Shown(herd.Grown, lot)).Append(',').Append(Math.Min(herd.Young, 9));
            return key.ToString();
        }

        /// <summary>Places the trees and cars of a thing.</summary>
        internal static void Furnish(WalkThing thing)
        {
            WalkModel model = thing.Model;
            (float X, float Y) Turn(float x, float y) => thing.Back ? (thing.X + model.Wide - x, thing.Y + model.Deep - y) : (thing.X + x, thing.Y + y);
            thing.Trees = Array.ConvertAll(model.Trees, tree =>
            {
                // On the map the trees are small, so that one sees the buildings behind them. Next to a person they are as high as real ones.
                (float wide, float high) = tree.Z > 1 ? (1f, 1f) : thing.IsStreet ? (1.5f, 1.95f) : tree.Wide < 0.8f ? (1.35f, 1.5f) : (1f, 1f);
                (float x, float y) = Turn(tree.X, tree.Y);
                return new WalkTree(x, y, tree.Z, tree.Wide * wide, tree.High * high, tree.Angle);
            });
            var cars = new List<WalkCar>();
            foreach (WalkCar car in model.Cars)
            {
                // Those in the middle of the road drive here, see WalkTraffic.
                if (thing.IsStreet && !(car.X < Block + Street / 2 && car.Y > -Street / 2)) continue;
                (float x, float y) = Turn(car.X, car.Y);
                cars.Add(new WalkCar(x, y, car.GoesNorth, car.Color));
            }
            thing.Cars = cars.ToArray();
        }

        private static int Wrap(int value, int count) => (value % count + count) % count;

        private static readonly List<WalkThing> Nothing = new List<WalkThing>();

        /// <summary>The row that stands here. Only the north goes on and on if there is a beach.</summary>
        private int RowOf(int row) => Shore != null && row < 0 ? row : Wrap(row, Rows);

        /// <summary>The place of something in a row, as near to somebody as it gets, in meters. The row at the beach is there only once.</summary>
        /// <param name="y">Where it is if the neighborhood did not begin again.</param>
        internal float NearY(float y, float middle)
        {
            if (Shore != null && y < -Street) return y;
            float around = Rows * Pitch, near = WalkTraffic.Near(y, middle, around);
            return Shore != null && near < 0 ? near + around : near;
        }

        /// <summary>What stands in a block. The first one is in the south west.</summary>
        public List<WalkThing> Things(int column, int row)
        {
            (column, row) = (Wrap(column, Columns), RowOf(row));
            if (Range != null) return _blocks[row * Columns + column];
            if (row < 0) return row == -1 ? _blocks[LotMaker.Side * Rows + column] : Nothing;
            return _blocks[row == LotMaker.Side ? LotMaker.Blocks + column : (LotMaker.Side - 1 - row) * LotMaker.Side + column];
        }

        internal static (int Column, int Row) BlockAt(float x, float y) => ((int)MathF.Floor(x / Pitch), (int)MathF.Floor(y / Pitch));

        /// <summary>The nearest left corner of a lot.</summary>
        /// <remarks>On ranch land it is the one of the house, in the far left corner of the ranch.</remarks>
        public static (float X, float Y) PlaceOf(LotQuote lot)
        {
            if (lot.IsRange) return (lot.Block % WalkRange.Fields * WalkRange.Field, (WalkRange.Fields - 1 - lot.Block / WalkRange.Fields) * WalkRange.Field + Pitch);
            int column = lot.Block % LotMaker.Side, row = lot.Block >= LotMaker.AllBlocks ? -1 : lot.Block >= LotMaker.Blocks ? LotMaker.Side : LotMaker.Side - 1 - lot.Block / LotMaker.Side;
            return (column * Pitch + lot.Corner % 2 * Lot, row * Pitch + (lot.Size == 4 || lot.Corner >= 2 ? 0 : Lot));
        }

        /// <summary>On the sidewalk across the street from a lot, where one sees all of its front, and the way one looks at it from there, as an angle to the left from the east.</summary>
        public static (float X, float Y, float Angle) InFrontOf(LotQuote lot)
        {
            (float x, float y) = PlaceOf(lot);
            float wide = lot.Size == 1 ? Lot : Block;
            if (lot.IsRange) return (x + WalkRange.Drive, NearOf(lot) - Street / 2, MathF.PI / 2); // In the lane in front of the gate.
            if (lot.IsOceanfront) return (x + wide / 2, WalkShore.Sand + 1, MathF.PI / 2); // From the boardwalk.
            return lot.Size < 4 && lot.Corner < 2 ? (x + wide / 2, y + Lot + Street - 1.7f, -MathF.PI / 2) : (x + wide / 2, y - Street + 1.7f, MathF.PI / 2);
        }

        /// <summary>Where a ranch ends at the lane with its gate, in the south.</summary>
        internal static float NearOf(LotQuote lot) => (WalkRange.Fields - lot.Block / WalkRange.Fields - lot.FieldsDeep) * WalkRange.Field;

        /// <summary>On the sidewalk right in front of a lot, looking away from it. On a ranch it is in front of the house.</summary>
        internal static (float X, float Y, float Angle) AtDoorOf(LotQuote lot)
        {
            (float x, float y, float angle) = InFrontOf(lot);
            if (lot.IsRange) return (PlaceOf(lot).X + Lot, PlaceOf(lot).Y - 1.5f, -angle);
            return (x, lot.IsOceanfront ? PlaceOf(lot).Y - 1.5f : y + (angle > 0 ? 1 : -1) * (Street - 3.2f), -angle);
        }

        /// <summary>How high the ground is for somebody who walks. In meters.</summary>
        internal float HighAt(float x, float y) => Range != null ? Range.HighAt(x, y) : Shore != null && y < WalkShore.Ends ? Shore.HighAt(x, y) : Outside;

        /// <summary>Who wants to go out on the water gets as far as its edge. From north to south.</summary>
        internal float Ashore(float x, float y) => Shore != null && Shore.IsWater(x, y) ? WalkShore.WaterAt(x) + 0.5f : y;

        /// <summary>The sidewalks.</summary>
        internal const float Outside = 0.18f;

        /// <summary>True on the street between the sidewalks.</summary>
        /// <param name="more">So many meters of the sidewalk count too.</param>
        internal bool IsRoad(float x, float y, float more)
        {
            if (Range != null) return Range.IsRoad(x, y, more);
            float inX = x - MathF.Floor(x / Pitch) * Pitch, inY = y - MathF.Floor(y / Pitch) * Pitch, low = Block + Sidewalk - more, high = Pitch - Sidewalk + more;
            if (Shore != null && y < WalkShore.Ends - more) return false;
            return (inX > low && inX < high) || (inY > low && inY < high && (Shore == null || y > -Pitch));
        }

        /// <summary>The lot at a place, with its nearest left corner, or null.</summary>
        public WalkThing? LotAt(float x, float y, out float left, out float near)
        {
            (int column, int row) = BlockAt(x, y);
            float inX = x - column * Pitch, inY = y - row * Pitch;
            (left, near) = (0, 0);
            if (Range == null && (inX > Block || inY > Block)) return null;
            foreach (WalkThing thing in Things(column, row))
            {
                if (thing.Lot == null || inX < thing.X || inX >= thing.X + thing.Wide || inY < thing.Y || inY >= thing.Y + thing.Deep) continue;
                (left, near) = (column * Pitch + thing.X, row * Pitch + thing.Y);
                return thing;
            }
            return null;
        }

        /// <summary>True if something stands here. It is remembered, so that long ways are found quickly.</summary>
        public bool IsSolid(float x, float y)
        {
            if (Shore != null && y < WalkShore.Water - 5 && Shore.IsSolid(x, y)) return true; // Far out nothing has to be remembered.
            (int column, int row) = BlockAt(x, y);
            (int, int) block = (Wrap(column, Columns), RowOf(row));
            if (!_known.TryGetValue(block, out byte[]? known)) _known[block] = known = new byte[FineSide * FineSide];
            int across = Math.Min(FineSide - 1, (int)((x - column * Pitch) / Fine)), down = Math.Min(FineSide - 1, (int)((y - row * Pitch) / Fine)), at = down * FineSide + across;
            if (known[at] == 0)
            {
                // The cars and trees along the south of the next block stand in the street in the north of this one.
                (float inX, float inY) = ((across + 0.5f) * Fine, (down + 0.5f) * Fine);
                bool stands = Stands(Things(column, row), inX, inY) || Stands(Things(column, row + 1), inX, inY - Pitch);
                if (!stands && Shore != null && row < -1) stands = row * Pitch + inY < WalkShore.Ends && Shore.IsSolid(column * Pitch + inX, row * Pitch + inY);
                if (!stands && Range != null) stands = Range.IsSolid(column * Pitch + inX, row * Pitch + inY);
                known[at] = (byte)(stands ? 2 : 1);
            }
            return known[at] == 2;
        }

        private static bool Stands(List<WalkThing> things, float x, float y)
        {
            foreach (WalkThing thing in things)
            {
                foreach (WalkTree tree in thing.Trees) if (tree.Z < 1 && (x - tree.X) * (x - tree.X) + (y - tree.Y) * (y - tree.Y) < 0.09f) return true;
                foreach (WalkCar car in thing.Cars) if (WalkTraffic.Covers(x - car.X, y - car.Y, car.GoesNorth, 1, 2.35f)) return true;
                if (!thing.IsStreet && !thing.IsBeach && !thing.IsFence && In(thing, x - thing.X, y - thing.Y)) return true;
            }
            return false;
        }

        private static bool In(WalkThing thing, float x, float y) => thing.Back ? thing.Model.IsSolid(thing.Model.Wide - x, thing.Model.Deep - y) : thing.Model.IsSolid(x, y);

        /// <summary>True for walls only. The view may pass fences, trees and cars.</summary>
        internal bool IsWall(float x, float y)
        {
            WalkThing? thing = LotAt(x, y, out float left, out float near);
            return thing != null && !thing.IsGate && thing.Lot!.Building.Length > 0 && In(thing, x - left, y - near);
        }

        /// <summary>Up to here one still sees a building that is cut open because it hides the player from above. In meters.</summary>
        public const float CutAt = 3.2f;

        /// <summary>From above, a tall building between the eye and the player would hide the street, so everything over its ground floor goes away.</summary>
        /// <param name="ahead">How far the player is north of its back. In meters.</param>
        /// <returns>From 0, all of it is there, to 1.</returns>
        public static float GoneOf(float ahead, float high)
        {
            float allowed = MathF.Max(CutAt, (ahead - 7) * 1.4f), over = MathF.Max(0, MathF.Min(1, (high - allowed) / 5)), behind = MathF.Max(0, MathF.Min(1, ahead / 0.8f));
            return over * behind;
        }

        /// <summary>What a look meets first.</summary>
        /// <param name="playerY">Where the player is if seen from above, so that buildings are cut open. Otherwise not a number.</param>
        /// <param name="lot">The lot, or null for the ground.</param>
        /// <returns>False if it goes to the sky.</returns>
        internal bool Meets(float x, float y, float z, float wayX, float wayY, float wayZ, float playerY, out LotQuote? lot, out float atX, out float atY)
        {
            for (float far = 0; far < (Range == null ? 220 : 320); far += 0.4f)
            {
                (atX, atY) = (x + wayX * far, y + wayY * far);
                float high = z + wayZ * far;
                lot = null;
                if (high <= (Range != null ? 0 : Shore != null && atY < WalkShore.Ends ? Shore.HighAt(atX, atY) : 0.15f)) return true;
                WalkThing? thing = LotAt(atX, atY, out float left, out float near);
                if (thing == null || high >= thing.Model.High * 0.96f) continue;
                if (high >= CutAt && !float.IsNaN(playerY) && GoneOf(playerY - near - thing.Deep, thing.Model.High) > 0.5f) continue;
                if (thing.IsGate)
                {
                    lot = thing.Lot;
                    return true;
                }
                float side = MathF.Min(MathF.Min(atX - left, thing.Wide - atX + left), MathF.Min(atY - near, thing.Deep - atY + near));

                // Empty land has a fence around it. A house stands a little inside its lot, and over a low roof one sees what is behind it.
                if (thing.Lot!.Building.Length == 0 ? high >= 2.6f || side >= 1 : side <= 1.2f || (high >= 3 && thing.Model.High <= 9)) continue;
                lot = thing.Lot;
                return true;
            }
            (lot, atX, atY) = (null, 0, 0);
            return false;
        }
    }
}
