using System;
using System.Collections.Generic;
using System.Text;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;

namespace Tycoon.Screens
{
    /// <summary>The map of the ranch land outside a city: fields with fences and dirt roads, houses and barns, and animals that roam.</summary>
    internal static class RangeMap
    {
        // Meters. A field goes from the middle of one lane to the middle of the next.
        private const float Field = 80.4f, Lane = 11, Half = Lane / 2, Inside = Field - Lane;

        /// <summary>The houses stand in the corner of a ranch that is farthest from the viewer, this far from the middle of the lanes.</summary>
        private const float HouseGap = 6.5f, HouseSide = 29.2f, DriveAt = 15, DriveLong = 42;
        private const float Scale = 1 / 4f, CityScale = 0.112f;
        private const string Folder = "country/";
        private static readonly string[] Looks = { "green", "prairie", "dry" };
        private static readonly CitySprite FieldPicture = new CitySprite(1672, 1092, 5.8f, 595.9f), LanePicture = new CitySprite(844, 524, 5.8f, 96.2f), LaneTurned = new CitySprite(844, 524, 5.8f, 450.6f),
            CrossingPicture = new CitySprite(240, 172, 5.8f, 96.2f), DrivePicture = new CitySprite(508, 312, 5.8f, 266.6f);

        /// <summary>What animals go around in each of the fields, as x, y and how far they stay away: ponds, the water tank and hay. The same places are in art/country.py.</summary>
        private static readonly float[][] Things = { new float[0], new[] { 54f, 24, 15 }, new[] { 54.5f, 56, 6, 58, 23, 9 } };

        /// <summary>Which of the fields is drawn there. The one with the houses is always an open one.</summary>
        internal static int FieldAt(int town, int column, int row, bool hasHouse) => hasHouse ? 0 : (town * 7 + column * 5 + row * 11 + column * row) % 3;

        private static float Left(int column) => column * Field;
        private static float Near(int row) => (LotMaker.Fields - 1 - row) * Field;
        private static (int Column, int Row) PlaceOf(LotQuote lot) => (lot.Block % LotMaker.Fields, lot.Block / LotMaker.Fields);

        /// <summary>All of the ranch land, or the surroundings of one ranch.</summary>
        /// <param name="picked">The number of the lot with a gold plate, or -1.</param>
        /// <param name="only">A lot to look at from close by, or -1 for the whole map.</param>
        /// <param name="strip">True for a strip over a list, which looks at where the signs are.</param>
        public static MapScene Country(TownView town, Sky sky, int picked, int only, bool strip, Func<LotQuote, PageButton> tap)
        {
            const float margin = 24, top = 60;
            float scale = only >= 0 ? 1 / 2.6f : Scale, side = LotMaker.Fields * Field + Lane;
            var scene = new MapScene { Width = 2 * side * CityMap.Across * scale + 2 * margin, Height = 2 * side * CityMap.Down * scale + top + 2 * margin, Area = "range:" + town.Quote.Index + (only >= 0 ? ":" + only : ""), Sky = sky };
            var draw = new CityMap.Drawer(scene, scale, margin + Lane * CityMap.Across * scale, top + margin + side * CityMap.Down * scale);
            scene.LookX = scene.Width / 2;
            scene.LookY = scene.MiddleY = top + (scene.Height - top) / 2;
            string look = Looks[(int)town.Quote.Range!.Look];
            LotQuote? close = town.Lots.Find(lot => lot.Number == only);
            bool IsNear(int column, int row, int far)
            {
                if (close == null) return true;
                (int atColumn, int atRow) = PlaceOf(close);
                return column >= atColumn - far && column < atColumn + close.FieldsWide + far && row >= atRow - far && row < atRow + close.FieldsDeep + far;
            }

            // Which ranch a field belongs to. The land goes on around the map, where nobody can buy it.
            var owners = new LotQuote?[LotMaker.Fields, LotMaker.Fields];
            foreach (LotQuote lot in town.Lots)
            {
                (int column, int row) = PlaceOf(lot);
                for (int y = 0; y < lot.FieldsDeep; y++) for (int x = 0; x < lot.FieldsWide; x++) owners[column + x, row + y] = lot;
            }
            LotQuote? OwnerOf(int column, int row) => column < 0 || row < 0 || column >= LotMaker.Fields || row >= LotMaker.Fields ? null : owners[column, row];
            bool IsLand(int column, int row) => OwnerOf(column, row) is LotQuote lot && (lot.Building.Length > 0 || lot.Works >= Fix.Zero) && PlaceOf(lot) == (column, row);
            void EachField(Action<int, int> draws)
            {
                for (int line = -2; line <= 2 * LotMaker.Fields; line++)
                    for (int column = -1; column <= LotMaker.Fields; column++)
                    {
                        int row = line - column;
                        if (row >= -1 && row <= LotMaker.Fields && IsNear(column, row, 2)) draws(column, row);
                    }
            }
            EachField((column, row) => draw.Put(Folder, FieldPicture, "field-" + look + "-" + FieldAt(town.Quote.Index, column + 1, row + 1, IsLand(column, row)), Left(column), Near(row)));
            if (sky.Shows(Coat.Snow)) EachField((column, row) => draw.Put(Folder, FieldPicture, "snow-" + look + "-" + FieldAt(town.Quote.Index, column + 1, row + 1, IsLand(column, row)), Left(column), Near(row), null, Coat.Snow));
            DrawLanes(draw, look, OwnerOf, IsNear);

            var key = new StringBuilder(scene.Area).Append(sky.Shown).Append(':').Append(picked);
            var pins = new List<MapPin>();
            var herds = new List<Roaming.Herd>();
            int signs = 0;
            var lots = new List<LotQuote>(town.Lots);
            lots.Sort((a, b) => (PlaceOf(a).Column + PlaceOf(a).Row, a.Block).CompareTo((PlaceOf(b).Column + PlaceOf(b).Row, b.Block)));
            foreach (LotQuote lot in lots)
            {
                (int column, int row) = PlaceOf(lot);
                float x = Left(column) + Half, y = Near(row + lot.FieldsDeep - 1) + Half, wide = lot.FieldsWide * Field - Lane, deep = lot.FieldsDeep * Field - Lane;
                if (!IsNear(column, row, 1) && !IsNear(column + lot.FieldsWide - 1, row + lot.FieldsDeep - 1, 1)) continue;
                bool isPicked = lot.Number == picked;
                string picture = "";
                if (isPicked || lot.Mine) draw.Put(Folder, Rim(lot.FieldsWide, lot.FieldsDeep), "rim-" + lot.FieldsWide + lot.FieldsDeep, x, y, isPicked ? Ink.EdgeTop : Ink.Text);
                if (lot.Building.Length > 0 || lot.Works >= Fix.Zero) picture = PutHouses(draw, lot, look, x - Half, y - Half, deep);
                if (close == null || lot == close || IsNear(column, row, 1)) herds.AddRange(HerdsOf(town, lot, x, y, wide, deep, picture.Length > 0));
                scene.Spots.Add(new MapSpot(draw.Outline(x, y, wide, deep, 2), tap(lot)));
                float pinX = draw.X(x + wide / 2, y + deep / 2), pinY = draw.Y(x + wide / 2, y + deep / 2);
                string words = lot.Mine ? lot.IsHome ? "Home" : "Yours" : lot.HasAuction ? "Auction" : lot.ForSale || isPicked ? Words.Short(lot.ForSale ? lot.Asking : lot.Value) : "";
                if (lot.ForSale || lot.HasAuction) signs++;
                if (isPicked || lot.Number == only)
                {
                    scene.Place = Words.Number(lot.Number);
                    scene.LookX = pinX;
                    scene.LookY = pinY;
                }
                key.Append('|').Append(picture).Append(lot.Mine ? 1 : 0).Append(words);
                foreach (GrazingView herd in lot.Grazing) key.Append(herd.Kind).Append(Shown(herd.Grown, lot)).Append(',').Append(Math.Min(herd.Young, 9));
                if (words.Length > 0 && only < 0) pins.Add(new MapPin(words, pinX, pinY, isPicked ? PinStyle.Light : PinStyle.Dark, lot: lot.Number));
            }
            if (strip && pins.Count > 0) LookAtPins(scene, pins);
            pins.Sort((a, b) => a.Style != b.Style ? a.Style.CompareTo(b.Style) : a.Y.CompareTo(b.Y));
            scene.Pins.AddRange(pins);
            if (herds.Count > 0) scene.Movers = new Roaming(herds, draw.X(0, 0), draw.Y(0, 0), CityMap.Across * scale, CityMap.Down * scale, CitySprites.Pixels * scale);
            scene.Key = key.ToString();
            scene.Words = only >= 0 ? "Your land from above, with " + Roaming.Count(close) + "." : "Map of the ranch country outside " + town.Quote.CityName + ". " + Words.Number(signs) + (signs == 1 ? " ranch" : " ranches") + " for sale. The list shows each of them.";
            return scene;
        }

        /// <summary>A strip looks at the price tag that has the most others around it.</summary>
        private static void LookAtPins(MapScene scene, List<MapPin> pins)
        {
            MapPin best = pins[0];
            float least = float.MaxValue;
            foreach (MapPin pin in pins)
            {
                float far = Math.Abs(pin.X - scene.LookX) + 2 * Math.Abs(pin.Y - scene.LookY);
                if (far >= least) continue;
                least = far;
                best = pin;
            }
            (scene.LookX, scene.LookY) = (best.X, best.Y);
        }

        /// <summary>The lanes between the ranches and around all of them, with their fences. Two fields of one ranch have none between them.</summary>
        private static void DrawLanes(CityMap.Drawer draw, string look, Func<int, int, LotQuote?> ownerOf, Func<int, int, int, bool> isNear)
        {
            const int last = LotMaker.Fields;
            bool Across(int column, int row) => column >= 0 && column < last && !(ownerOf(column, row - 1) is LotQuote behind && behind == ownerOf(column, row)); // behind this row of fields
            bool Along(int column, int row) => row >= 0 && row < last && !(ownerOf(column - 1, row) is LotQuote before && before == ownerOf(column, row)); // to the left of this column
            for (int line = 0; line <= 2 * last; line++)
                for (int column = 0; column <= last; column++)
                {
                    int row = line - column;
                    if (row < 0 || row > last || !isNear(column, row, 2)) continue;

                    // The corner that is farthest back of a field: lanes go on from there to the front right and the front left.
                    float x = Left(column), y = Near(row) + Field;
                    int sides = (Across(column, row) ? 1 : 0) + (Across(column - 1, row) ? 2 : 0) + (Along(column, row - 1) ? 4 : 0) + (Along(column, row) ? 8 : 0);
                    if (sides != 0) draw.Put(Folder, CrossingPicture, "crossing-" + look + "-" + sides, x - Half, y - Half);
                    if (Across(column, row)) draw.Put(Folder, LanePicture, "lane-" + look, x + Half, y - Half);
                    if (Along(column, row)) draw.Put(Folder, LaneTurned, "lane-" + look + "_turned", x - Half, y - Field + Half);
                }
        }

        private static CitySprite Rim(int wide, int deep)
        {
            float across = CityMap.Across, down = CityMap.Down, x = wide * Field - Lane, y = deep * Field - Lane;
            return new CitySprite((int)((x + y) * across), (int)((x + y) * down), 0, y * down);
        }

        /// <summary>The house with its yard in the back, and the drive that leads out to the lane.</summary>
        private static string PutHouses(CityMap.Drawer draw, LotQuote lot, string look, float left, float near, float deep)
        {
            float y = near + deep + Lane - HouseGap - HouseSide;
            for (float end = y; end > near + Half + 4; end -= DriveLong - 3) draw.Put(Folder, DrivePicture, "drive-" + look, left + HouseGap + DriveAt, Math.Max(near + Half - 1, end - DriveLong));
            string picture = CityMap.PictureOf(lot);
            draw.PutTurned(picture, left + HouseGap, y, 4, 0, lot.Number, CityMap.SignOn(lot));
            return picture + lot.Sign;
        }

        /// <summary>A large herd shows as many animals as still look like one.</summary>
        internal static int Shown(int grown, LotQuote lot)
        {
            int most = 8 + 6 * lot.FieldsWide * lot.FieldsDeep;
            return grown <= 6 ? grown : Math.Min(most, 6 + (int)(4 * Math.Log(grown / 6.0)));
        }

        private static IEnumerable<Roaming.Herd> HerdsOf(TownView town, LotQuote lot, float x, float y, float wide, float deep, bool hasHouse)
        {
            (int column, int row) = PlaceOf(lot);
            var around = new List<(float X, float Y, float Far)>();
            for (int i = 0; i < lot.FieldsDeep; i++)
                for (int k = 0; k < lot.FieldsWide; k++)
                {
                    float[] things = Things[FieldAt(town.Quote.Index, column + k + 1, row + i + 1, hasHouse && i == 0 && k == 0)];
                    for (int n = 0; n < things.Length; n += 3) around.Add((Left(column + k) + things[n], Near(row + i) + things[n + 1], things[n + 2]));
                }
            if (hasHouse) around.Add((x - Half + HouseGap + HouseSide / 2 - 2, y + deep + Half - HouseGap - HouseSide / 2 + 2, 23));
            int number = 0;
            foreach (GrazingView herd in lot.Grazing)
            {
                int shown = Shown(herd.Grown, lot), young = Math.Min(herd.Young, (shown + 1) / 3);
                yield return new Roaming.Herd(herd.Looks, shown, young, lot.Number * 5 + number++, x + 4, y + 4, wide - 8, deep - 8, around);
            }
        }

        // ---- The corner of the city map --------------------------------------------------------------------

        /// <summary>A field with houses and a few animals, as large as two blocks with their streets, for the open corner of the city map.</summary>
        public static Roaming? Corner(CityMap.Drawer draw, TownQuote range, float left, float near, StringBuilder key)
        {
            LotQuote? shown = null;
            foreach (LotQuote lot in range.Middle) if (lot.Building.StartsWith("ranch", StringComparison.Ordinal) && lot.Works < Fix.Zero && (shown == null || lot.Mine && !shown.Mine || lot.Grazing.Count > 0 && shown.Grazing.Count == 0)) shown = lot;
            string look = Looks[(int)range.Range!.Look];
            draw.Put(Folder, FieldPicture, "field-" + look + "-0", left, near);
            if (draw.Sky.Shows(Coat.Snow)) draw.Put(Folder, FieldPicture, "snow-" + look + "-0", left, near, null, Coat.Snow);
            if (shown == null) return null;
            key.Append(PutHouses(draw, shown, look, left, near, Inside)).Append(shown.Number);
            if (shown.Grazing.Count == 0) return null;
            var around = new List<(float, float, float)> { (left + HouseGap + HouseSide / 2, near + Field - HouseGap - HouseSide / 2, 23) };
            GrazingView herd = shown.Grazing[0];
            key.Append(herd.Kind);
            return new Roaming(new List<Roaming.Herd> { new Roaming.Herd(herd.Looks, Math.Min(7, herd.Grown), 0, shown.Number, left + 6, near + 6, Field - 12, Field - 12, around) },
                draw.X(0, 0), draw.Y(0, 0), CityMap.Across * CityScale, CityMap.Down * CityScale, CitySprites.Pixels * CityScale * 1.25f);
        }
    }
}
