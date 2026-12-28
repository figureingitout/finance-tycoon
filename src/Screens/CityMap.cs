using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;

namespace Tycoon.Screens
{
    /// <summary>What the edges of the lots show.</summary>
    internal enum MapLayer
    {
        RentYield = 0,
        Price = 1,
        Condition = 2,
    }

    /// <summary>Puts the maps together: the country with its cities, a city with its neighborhoods, and a neighborhood with its lots.</summary>
    internal static class CityMap
    {
        // The city is seen from above at an angle, with both street directions going down to the sides. Meters.
        private const float Lot = 14.6f, Block = 2 * Lot, Street = 11, Pitch = Block + Street;
        private const float Across = 0.70710678f * CitySprites.Pixels, Down = 0.41562694f * CitySprites.Pixels;

        /// <summary>Points for one pixel of a picture at zoom 1.</summary>
        private const float TownScale = 1 / 3.6f;
        private static readonly Ink[] Edges = { Ink.EdgeLow, Ink.EdgeMiddle, Ink.EdgeHigh, Ink.EdgeTop };

        /// <summary>Draws one part of a city.</summary>
        private sealed class Drawer
        {
            private readonly MapScene _scene;
            private readonly float _scale, _left, _top;

            public Drawer(MapScene scene, float scale, float left, float top)
            {
                _scene = scene;
                _scale = scale;
                _left = left;
                _top = top;
            }

            public float X(float x, float y) => _left + (x + y) * Across * _scale;
            public float Y(float x, float y) => _top + (x - y) * Down * _scale;

            public void Put(string name, float x, float y, Ink? tint = null)
            {
                CitySprite sprite = CitySprites.Of(name);
                _scene.Sprites.Add(new MapSprite("city/" + name, X(x, y) - sprite.X * _scale, Y(x, y) - sprite.Y * _scale, sprite.Width * _scale, sprite.Height * _scale, tint));
            }

            /// <summary>Points from a lot's nearest left corner up to the top of its picture.</summary>
            public float Rise(string name) => CitySprites.Of(name).Y * _scale;

            /// <param name="rise">How high the building stands, in points.</param>
            public float[] Outline(float x, float y, float wide, float deep, float rise)
            {
                float left = X(x, y), bottom = X(x + wide, y), right = X(x + wide, y + deep), top = X(x, y + deep);
                return new[]
                {
                    left, Y(x, y), bottom, Y(x + wide, y), right, Y(x + wide, y + deep), right, Y(x + wide, y + deep) - rise, top, Y(x, y + deep) - rise, left, Y(x, y) - rise,
                };
            }
        }

        private static (float X, float Y, float Wide, float Deep) Ground(LotQuote lot, float x, float y) =>
            (x + lot.Corner % 2 * Lot, y + (lot.Size == 4 || lot.Corner >= 2 ? 0 : Lot), lot.Size == 1 ? Lot : Block, lot.Size == 4 ? Block : Lot);

        public static string PictureOf(LotQuote lot)
        {
            if (lot.Works >= Fix.Ratio(35, 100)) return "site1-" + lot.Size;
            if (lot.Works >= Fix.Zero) return "site0-" + lot.Size;
            return lot.Building.Length == 0 ? "land-" + lot.Size : CitySprites.Pick(lot.Building, lot.Number / 3, lot.Tall, lot.Wide, lot.Pool, lot.Worn);
        }

        // ---- A neighborhood --------------------------------------------------------------------------------

        public static MapScene Town(TownView town, MapLayer layer, int picked, Func<LotQuote, PageButton> tap, out string low, out string high)
        {
            bool hasGrand = town.Lots.Exists(lot => lot.IsGrand);
            float middle = LotMaker.Side * Pitch, depth = hasGrand ? middle + Pitch : middle, top = 230;
            const float margin = 24;

            // Towers at the back need room above the city.
            foreach (LotQuote lot in town.Lots)
            {
                (float atX, float atY, _, _) = Ground(lot, Column(lot.Block), Row(lot.Block));
                top = Math.Max(top, (CitySprites.Of(PictureOf(lot)).Y - (atX - atY + depth) * Down) * TownScale + 30);
            }
            var scene = new MapScene { Width = (middle + depth) * Across * TownScale + 2 * margin, Height = (middle + depth) * Down * TownScale + top + 2 * margin, Area = "town:" + town.Quote.Index };
            var draw = new Drawer(scene, TownScale, margin + Street * Across * TownScale, top + margin + depth * Down * TownScale);
            (Fix least, Fix most) = Range(town.Lots, layer, out low, out high);
            scene.LookX = scene.Width / 2;
            scene.LookY = scene.MiddleY = top + (scene.Height - top) / 2;

            var blocks = new List<LotQuote>[LotMaker.AllBlocks];
            for (int i = 0; i < blocks.Length; i++) blocks[i] = new List<LotQuote>();
            foreach (LotQuote lot in town.Lots) blocks[lot.Block].Add(lot);
            foreach (int block in BackToFront(hasGrand)) draw.Put(CitySprites.Pick("street", block * 7 + town.Quote.Index, worn: town.Quote.IsPoor), Column(block), Row(block));
            var pins = new List<MapPin>();
            var key = new StringBuilder(scene.Area).Append(':').Append(picked).Append(':').Append((int)layer);
            int signs = 0;
            foreach (int block in BackToFront(hasGrand))
            {
                float x = Column(block), y = Row(block);
                if (blocks[block].Count == 0) draw.Put(CitySprites.Pick("park", block, worn: town.Quote.IsPoor), x, y);
                foreach (LotQuote lot in blocks[block])
                {
                    (float atX, float atY, float wide, float deep) = Ground(lot, x, y);
                    string picture = PictureOf(lot);
                    bool isPicked = lot.Number == picked;
                    int step = StepOf(ValueOf(lot, layer), least, most);
                    draw.Put(picture, atX, atY);
                    draw.Put("edge-" + lot.Size, atX, atY, isPicked || lot.Mine ? Ink.Text : lot.Building.Length == 0 && layer != MapLayer.Price ? Ink.Track : Edges[step]);
                    float rise = Math.Max(4, draw.Rise(picture) - deep * Down * TownScale);
                    scene.Spots.Add(new MapSpot(draw.Outline(atX, atY, wide, deep, rise * 0.92f), tap(lot)));
                    float pinX = draw.X(atX + wide / 2, atY + deep / 2), pinY = draw.Y(atX + wide / 2, atY + deep / 2) - rise;
                    string words = lot.Mine ? lot.IsHome ? "Home" : "Yours" : lot.HasAuction ? "Auction" : lot.ForSale || isPicked ? Words.Short(lot.ForSale ? lot.Asking : lot.Value) : lot.Leaseback.Length > 0 ? "Leaseback" : "";
                    if (lot.ForSale || lot.HasAuction) signs++;
                    if (isPicked)
                    {
                        scene.Place = Words.Number(picked);
                        scene.LookX = pinX;
                        scene.LookY = pinY + Math.Max(40, Math.Min(rise * 0.5f, 165)); // A tower shows as much of itself as fits, with its price on top.
                    }
                    if (words.Length > 0) pins.Add(new MapPin(words, pinX, pinY, isPicked ? PinStyle.Light : PinStyle.Dark));
                    key.Append('|').Append(picture).Append(isPicked || lot.Mine ? 9 : step).Append(words);
                }
                draw.Put(CitySprites.Pick("front", block * 5 + town.Quote.Index), x, y);
            }

            // What is picked must not be covered by another plate.
            pins.Sort((a, b) => a.Style != b.Style ? a.Style.CompareTo(b.Style) : a.Y.CompareTo(b.Y));
            scene.Pins.AddRange(pins);
            scene.Key = key.ToString();
            scene.Words = "Map of " + town.Quote.Name + ". " + Words.Count(signs, "lot") + " for sale. The list shows each of them.";
            return scene;
        }

        private static float Column(int block) => block % LotMaker.Side * Pitch;

        /// <summary>The grand street lies behind the first row.</summary>
        private static float Row(int block) => block >= LotMaker.Blocks ? LotMaker.Side * Pitch : (LotMaker.Side - 1 - block / LotMaker.Side) * Pitch;

        /// <summary>Blocks further down on the screen cover those behind them.</summary>
        private static IEnumerable<int> BackToFront(bool hasGrand)
        {
            if (hasGrand) yield return LotMaker.Blocks;
            for (int line = 0; line <= 2 * (LotMaker.Side - 1); line++)
            {
                if (hasGrand && line + 1 < LotMaker.Side) yield return LotMaker.Blocks + line + 1;
                for (int row = Math.Max(0, line - LotMaker.Side + 1); row <= Math.Min(line, LotMaker.Side - 1); row++) yield return row * LotMaker.Side + line - row;
            }
        }

        private static Fix ValueOf(LotQuote lot, MapLayer layer) =>
            layer == MapLayer.RentYield ? lot.Yield : layer == MapLayer.Condition ? lot.Condition : Fix.FromInt(Math.Min(1_000_000, lot.PerFoot.Cents / 100));

        private static (Fix Least, Fix Most) Range(List<LotQuote> lots, MapLayer layer, out string low, out string high)
        {
            var values = new List<Fix>();
            foreach (LotQuote lot in lots)
            {
                if (lot.Building.Length > 0) values.Add(ValueOf(lot, layer));
            }
            values.Sort((a, b) => a.CompareTo(b));
            Fix least = values.Count == 0 ? Fix.Zero : values[values.Count / 10], most = values.Count == 0 ? Fix.One : values[values.Count - 1 - values.Count / 10];
            string Say(Fix value) => layer == MapLayer.Price ? "$" + Words.Whole(value) : Words.Percent(value, layer == MapLayer.RentYield ? "0.#" : "0");
            low = Say(least);
            high = Say(most);
            return (least, most);
        }

        private static int StepOf(Fix value, Fix least, Fix most) =>
            most <= least || value <= least ? 0 : (int)Math.Min(3, ((value - least) / (most - least)).ToDecimal() * 4);

        // ---- A city ----------------------------------------------------------------------------------------

        /// <summary>The first neighborhood lies in the middle, and one corner in front stays open.</summary>
        private static readonly (int Column, int Row)[] Cells = { (1, 1), (0, 0), (1, 0), (2, 0), (0, 1), (2, 1), (1, 2), (2, 2) };

        public static MapScene City(CityView city, Func<TownQuote, PageButton> tap)
        {
            const float gap = 24, side = 2 * Pitch + gap, scale = 0.112f, top = 44, margin = 8;
            float middle = 3 * side - gap;
            var scene = new MapScene { Width = (2 * middle - side) * Across * scale + 2 * margin, Height = 2 * middle * Down * scale + top + 2 * margin, Area = "city:" + city.Quote.Index };
            var draw = new Drawer(scene, scale, margin + (Street - side) * Across * scale, top + margin + middle * Down * scale);
            var order = new List<int>();
            for (int i = 0; i < city.Towns.Count && i < Cells.Length; i++) order.Add(i);
            order.Sort((a, b) => Cells[a].Column + Cells[a].Row != Cells[b].Column + Cells[b].Row ? (Cells[a].Column + Cells[a].Row).CompareTo(Cells[b].Column + Cells[b].Row) : a.CompareTo(b));
            var key = new StringBuilder(scene.Area);
            foreach (int i in order)
            {
                TownQuote town = city.Towns[i];
                float left = Cells[i].Column * side, near = (2 - Cells[i].Row) * side;
                for (int line = 0; line < 3; line++)
                {
                    for (int row = Math.Max(0, line - 1); row <= Math.Min(1, line); row++) draw.Put(CitySprites.Pick("street", i + row, worn: town.IsPoor), left + (line - row) * Pitch, near + (1 - row) * Pitch);
                }
                float highest = 0;
                for (int line = 0; line < 3; line++)
                {
                    for (int row = Math.Max(0, line - 1); row <= Math.Min(1, line); row++)
                    {
                        int column = line - row, block = (row + 2) * LotMaker.Side + column + 2;
                        float x = left + column * Pitch, y = near + (1 - row) * Pitch;
                        List<LotQuote> lots = town.Middle.FindAll(lot => lot.Block == block);
                        if (lots.Count == 0) draw.Put(CitySprites.Pick("park", block, worn: town.IsPoor), x, y);
                        foreach (LotQuote lot in lots)
                        {
                            (float atX, float atY, _, float deep) = Ground(lot, x, y);
                            string picture = PictureOf(lot);
                            draw.Put(picture, atX, atY);
                            key.Append(picture);
                            highest = Math.Max(highest, draw.Rise(picture) - deep * Down * scale);
                        }
                        draw.Put(CitySprites.Pick("front", i + block), x, y);
                    }
                }
                float half = Pitch - Street / 2;
                scene.Pins.Add(new MapPin(town.Name, draw.X(left + half, near + half), draw.Y(left + half, near + half) - Math.Min(highest, 46) - 6, town.Mine > 0 ? PinStyle.Light : PinStyle.Dark));
                scene.Spots.Add(new MapSpot(draw.Outline(left, near, 2 * Pitch - Street, 2 * Pitch - Street, 12), tap(town)));
                key.Append(town.Mine > 0 ? '1' : '0');
            }
            scene.Key = key.ToString();
            scene.Words = "Map of " + city.Quote.Name + " with its neighborhoods. The list below shows each of them.";
            return scene;
        }

        // ---- The country -----------------------------------------------------------------------------------

        private const float CountryScale = 3.8f;

        public static MapScene Country(CountryView country, Func<CityQuote, PageButton> tap)
        {
            var scene = new MapScene { Width = 100 * CountryScale + 10, Height = 127 * CountryScale, Area = "country", Words = "Map of the country with its " + country.Cities.Count + " cities. The list below shows each of them." };
            AddCoast(scene, country.Coast);
            var key = new StringBuilder(scene.Area);
            foreach (CityQuote city in country.Cities)
            {
                float x = city.X * CountryScale + 5, y = city.Y * CountryScale;
                float dot = 7 + (float)Math.Sqrt((double)city.Size.ToDecimal()) * 30;
                Ink ink = city.Mine > 0 ? Ink.Text : Ink.Accent;
                scene.Pins.Add(new MapPin(city.Name, x, y, PinStyle.Dot, ink, dot));
                scene.Spots.Add(new MapSpot(new[] { x - 38, y - 15, x + 38, y - 15, x + 38, y + 23, x - 38, y + 23 }, tap(city)));
                key.Append(city.Mine > 0 ? '1' : '0');
            }
            scene.Key = key.ToString();
            return scene;
        }

        /// <summary>Rounds the corners of the coast.</summary>
        private static void AddCoast(MapScene scene, IReadOnlyList<int> corners)
        {
            const int steps = 6;
            int count = corners.Count / 2;
            for (int i = 0; i < count; i++)
            {
                for (int s = 0; s < steps; s++)
                {
                    float t = (float)s / steps;
                    scene.Land.Add(Between(0, t) + 5);
                    scene.Land.Add(Between(1, t));
                }
                float Between(int axis, float t)
                {
                    float P(int at) => corners[(at + count) % count * 2 + axis] * CountryScale;
                    float a = P(i - 1), b = P(i), c = P(i + 1), d = P(i + 2);
                    return 0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
                }
            }
        }
    }
}
