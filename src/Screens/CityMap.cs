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
        internal const float Lot = 14.6f, Block = 2 * Lot, Street = 11, Pitch = Block + Street;
        internal const float Across = 0.70710678f * CitySprites.Pixels, Down = 0.41562694f * CitySprites.Pixels, Upward = 0.80901699f * CitySprites.Pixels;

        /// <summary>Points for one pixel of a picture at zoom 1.</summary>
        private const float TownScale = 1 / 3.6f;
        private static readonly Ink[] Edges = { Ink.EdgeLow, Ink.EdgeMiddle, Ink.EdgeHigh, Ink.EdgeTop };

        /// <summary>Draws one part of a city.</summary>
        internal sealed class Drawer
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

            public Sky Sky => _scene.Sky;
            public float X(float x, float y) => _left + (x + y) * Across * _scale;
            public float Y(float x, float y) => _top + (x - y) * Down * _scale;

            public void Put(string name, float x, float y, Ink? tint = null, SpritePlace place = default) => Put("city/", CitySprites.Of(name), name, x, y, tint, place);

            /// <summary>A lot seen from the side that the map is turned to.</summary>
            public void PutTurned(string name, float x, float y, int size, int turn, int hue = 0, string sign = "", bool silver = false, SpritePlace place = default, bool dark = false)
            {
                Put(turn == 0 ? "city/" : "city" + turn + "/", CitySprites.Of(name, size, turn), name, x, y, null, place);
                Dress(name, x, y, turn, hue, place, dark);
                foreach (CityCoats.Letter letter in CityCoats.Write(sign, name, turn))
                {
                    float size1 = letter.Size * CitySprites.Pixels * _scale, atX = X(x + letter.X, y + letter.Y), atY = Y(x + letter.X, y + letter.Y) - letter.Up * Upward * _scale;
                    _scene.Sprites.Add(new MapSprite(silver ? "silver" + letter.Picture : letter.Picture, atX + letter.Cut.Left * size1, atY + letter.Cut.Top * size1, letter.Cut.Width * size1, letter.Cut.Height * size1, null,
                        new SpritePlace(SpriteKind.Sign, place.Block, place.Lot, x + letter.X, y + letter.Y, letter.IsRight ? 0 : 1, letter.IsRight ? 1 : 0, letter.Up), Coat.Bright));
                }
            }

            /// <summary>Something of the street, with its lamps and trees.</summary>
            public void PutDressed(string name, float x, float y, int hue = 0, SpritePlace place = default)
            {
                Put(name, x, y, null, place);
                Dress(name, x, y, 0, hue, place);
            }

            /// <summary>Leaves, snow and lights. A sky that shows none of them costs nothing.</summary>
            /// <param name="dark">True for a stadium on an evening without a game.</param>
            private void Dress(string name, float x, float y, int turn, int hue, SpritePlace place, bool dark = false)
            {
                name = CityCoats.NameOf(name);
                foreach ((Coat coat, string folder) in CityCoats.Kinds)
                {
                    if (!_scene.Sky.Shows(coat) || dark && coat == Coat.Lamps) continue;
                    if (!(CityCoats.Of(folder, turn, name) is CityCoats.Cut cut)) continue;
                    _scene.Sprites.Add(new MapSprite(folder + turn + "/" + name, X(x, y) + cut.Left * _scale, Y(x, y) + cut.Top * _scale, cut.Width * _scale, cut.Height * _scale, null, place, coat, hue));
                }
            }

            /// <summary>A picture from another folder than the city's.</summary>
            public void Put(string folder, CitySprite sprite, string name, float x, float y, Ink? tint = null, Coat coat = Coat.None) =>
                _scene.Sprites.Add(new MapSprite(folder + name, X(x, y) - sprite.X * _scale, Y(x, y) - sprite.Y * _scale, sprite.Width * _scale, sprite.Height * _scale, tint, default, coat));

            private void Put(string folder, CitySprite sprite, string name, float x, float y, Ink? tint, SpritePlace place) =>
                _scene.Sprites.Add(new MapSprite(folder + name, X(x, y) - sprite.X * _scale, Y(x, y) - sprite.Y * _scale, sprite.Width * _scale, sprite.Height * _scale, tint, place));

            /// <summary>Points from a lot's nearest left corner up to the top of its picture.</summary>
            public float Rise(string name, int size = 1, int turn = 0) => CitySprites.Of(name, size, turn).Y * _scale;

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

        /// <summary>What a neighborhood has besides its seven rows of blocks: a grand street behind them, and in front one more row and the sea.</summary>
        private readonly struct Land
        {
            public readonly bool HasGrand, HasShore;

            public Land(TownView town) => (HasGrand, HasShore) = (town.Lots.Exists(lot => lot.IsGrand), town.Lots.Exists(lot => lot.IsShore));

            /// <summary>Where the first row that every neighborhood has begins.</summary>
            private float First => HasShore ? Sea + Pitch : 0;
            public float Wide => LotMaker.Side * Pitch - Street;
            public float Deep => First + Wide + (HasGrand ? Pitch : 0);

            /// <summary>The grand street lies behind the other rows, and the row along the beach before them.</summary>
            public float Row(int block) => block >= LotMaker.AllBlocks ? Sea : First + (block >= LotMaker.Blocks ? LotMaker.Side : LotMaker.Side - 1 - block / LotMaker.Side) * Pitch;

            public bool Has(int block) => block < LotMaker.Blocks || (block < LotMaker.AllBlocks ? HasGrand : HasShore);
        }

        /// <summary>
        /// Where a piece of ground lies after the map was turned: each turn is a quarter to the left, so what was in front is now on the right.
        /// The roads lie on the right and in front of the blocks from every side.
        /// </summary>
        private static (float X, float Y, float Wide, float Deep) Turned((float X, float Y, float Wide, float Deep) at, Land land, int turn)
        {
            (float wide, float deep) = (land.Wide, land.Deep);
            for (int i = 0; i < turn; i++)
            {
                at = (deep - at.Y - at.Deep, at.X, at.Deep, at.Wide);
                (wide, deep) = (deep, wide);
            }
            return at;
        }

        /// <summary>The name of a lot's picture, with its colors if it is painted.</summary>
        public static string PictureOf(LotQuote lot)
        {
            if (lot.Works >= Fix.Ratio(35, 100)) return "site1-" + lot.Size;
            if (lot.Works >= Fix.Zero) return "site0-" + lot.Size;
            if (lot.Building.Length == 0) return "land-" + lot.Size;
            if (lot.IsLandmark || lot.Dealer.Length > 0) return CitySprites.Pick(lot.Building, 0);
            string picture = CitySprites.Pick(lot.Style.Length == 0 ? lot.Building : lot.Building + "_" + lot.Style, lot.Number / 3, lot.Tall, lot.Wide, lot.Pool, lot.Worn);
            return HomeColors.Paint(picture, lot.WallColor, lot.RoofColor, lot.DoorColor);
        }

        /// <summary>What stands on the plate over a lot, or nothing.</summary>
        internal static string SignOf(LotQuote lot, bool isPicked) =>
            lot.Dealer.Length > 0 ? lot.Address : lot.IsLandmark ? isPicked || !lot.Mine ? lot.Address : "Yours" : lot.Mine ? lot.IsHome ? "Home" : "Yours" : lot.HasAuction ? "Auction" : lot.ForSale || isPicked ? Words.Short(lot.ForSale ? lot.Asking : lot.Value) : lot.Leaseback.Length > 0 ? "Leaseback" : "";

        /// <summary>Buildings with a flat roof that looks right with a name on it.</summary>
        private static readonly string[] Signed =
        {
            "walkup", "apartments", "home_tower", "shop", "shop_row", "shopping_center", "office_small", "office_block", "office_tower", "warehouse", "logistics_hall", "factory", "hotel", "residence", "luxury_tower", "grand_hotel", "resort", "gallery", "grand_mall", "skyscraper", "beach_shop",
        };

        /// <summary>The name on the roof: gold for the player, silver for a rival.</summary>
        internal static string SignOn(LotQuote lot) => lot.Rival.Length == 0 || Array.IndexOf(Signed, lot.Building) >= 0 ? lot.Sign : "";

        /// <summary>True if the player can put a name on its roof.</summary>
        public static bool TakesSign(LotQuote lot) => lot.Mine && lot.Works < Fix.Zero && Array.IndexOf(Signed, lot.Building) >= 0 && CityCoats.HasRoof(PictureOf(lot));

        /// <summary>The lights of a stadium are only on for a game.</summary>
        private static bool IsDark(LotQuote lot) => lot.Stadium.Length > 0 && !lot.HasGame;

        // ---- A neighborhood --------------------------------------------------------------------------------

        /// <param name="turn">From which side it is seen, 0 to 3. One more turns it a quarter to the left.</param>
        /// <param name="strip">True for the strip above the list. It looks at the part with the most signs.</param>
        public static MapScene Town(TownView town, Sky sky, MapLayer layer, int picked, int turn, bool strip, Func<LotQuote, PageButton> tap, out string low, out string high)
        {
            var land = new Land(town);
            float width = land.Wide + Street, depth = land.Deep + Street, top = 230;
            if (turn % 2 == 1) (width, depth) = (depth, width);
            const float margin = 24;

            // Towers at the back need room above the city.
            var all = new List<LotQuote>(town.Lots);
            all.AddRange(town.Casinos);
            foreach (LotQuote lot in all)
            {
                (float atX, float atY, _, _) = Turned(Ground(lot, Column(lot.Block), land.Row(lot.Block)), land, turn);
                top = Math.Max(top, (CitySprites.Of(PictureOf(lot), lot.Size, turn).Y - (atX - atY + depth) * Down) * TownScale + 30);
            }
            var scene = new MapScene { Width = (width + depth) * Across * TownScale + 2 * margin, Height = (width + depth) * Down * TownScale + top + 2 * margin, Area = "town:" + town.Quote.Index, Sky = sky };
            var draw = new Drawer(scene, TownScale, margin + Street * Across * TownScale, top + margin + depth * Down * TownScale);
            scene.LieDown(turn, width - Street, depth - Street, draw.X(0, 0), draw.Y(0, 0), Across * TownScale, Down * TownScale);
            (Fix least, Fix most) = Range(town.Lots, layer, out low, out high);
            scene.LookX = scene.Width / 2;
            scene.LookY = scene.MiddleY = top + (scene.Height - top) / 2;
            if (land.HasShore && !strip)
            {
                // A place by the sea shows its beach first.
                (float seaX, float seaY, float seaWide, float seaDeep) = Turned((0, 2 * Pitch, land.Wide, Block), land, turn);
                scene.LookX = draw.X(seaX + seaWide / 2, seaY + seaDeep / 2);
                scene.LookY = draw.Y(seaX + seaWide / 2, seaY + seaDeep / 2);
            }

            var blocks = new List<LotQuote>[LotMaker.ShoreBlocks];
            for (int i = 0; i < blocks.Length; i++) blocks[i] = new List<LotQuote>();
            foreach (LotQuote lot in all) blocks[lot.Block].Add(lot);
            List<(int Block, float X, float Y)> order = BackToFront(land, turn);
            foreach ((int block, float x, float y) in order) draw.PutDressed(CitySprites.Pick("street", block * 7 + town.Quote.Index, worn: town.Quote.IsPoor), x, y, block, new SpritePlace(SpriteKind.Street, block, 0, x, y, Block, Block));
            var palms = new List<(int Block, float X, float Y)>();
            if (land.HasShore) PutSea(draw, town.Quote, land, turn, palms);
            var pins = new List<MapPin>();
            var key = new StringBuilder(scene.Area).Append(sky.Shown).Append(':').Append(picked).Append(':').Append((int)layer).Append(':').Append(turn);
            int signs = 0;
            order.AddRange(palms);
            Sort(order);
            foreach ((int block, float x, float y) in order)
            {
                if (block >= blocks.Length)
                {
                    draw.PutDressed(CitySprites.Pick("palm", block), x, y, block, new SpritePlace(SpriteKind.Front, block, 0, x, y, Palm, Palm));
                    continue;
                }
                if (blocks[block].Count == 0) draw.PutTurned(CitySprites.Pick("park", block, worn: town.Quote.IsPoor), x, y, 4, turn, block, place: new SpritePlace(SpriteKind.Lot, block, 0, x, y, Block, Block));
                var lots = new List<(LotQuote Lot, (float X, float Y, float Wide, float Deep) At)>();
                foreach (LotQuote lot in blocks[block])
                {
                    (float X, float Y, float Wide, float Deep) at = Turned(Ground(lot, Column(block), land.Row(block)), land, turn);
                    int before = lots.Count;
                    while (before > 0 && Front(lots[before - 1].At) > Front(at) + 1) before--;
                    lots.Insert(before, (lot, at));
                }
                foreach ((LotQuote lot, (float atX, float atY, float wide, float deep)) in lots)
                {
                    string picture = PictureOf(lot);
                    bool isPicked = lot.Number == picked, isCasino = lot.IsLandmark;
                    int step = StepOf(ValueOf(lot, layer), least, most);
                    draw.PutTurned(picture, atX, atY, lot.Size, turn, lot.Number, SignOn(lot), lot.Rival.Length > 0, new SpritePlace(SpriteKind.Lot, block, lot.Number, atX, atY, wide, deep), IsDark(lot));
                    draw.Put("edge-" + lot.Size + (lot.Size == 2 && turn % 2 == 1 ? "_turned" : ""), atX, atY, isPicked || lot.Mine ? Ink.Text : isCasino || lot.Building.Length == 0 && layer != MapLayer.Price ? Ink.Track : Edges[step], new SpritePlace(SpriteKind.Edge, block, lot.Number, atX, atY, wide, deep));
                    float rise = Math.Max(4, draw.Rise(picture, lot.Size, turn) - deep * Down * TownScale);
                    scene.Spots.Add(new MapSpot(draw.Outline(atX, atY, wide, deep, rise * 0.92f), tap(lot)));
                    float pinX = draw.X(atX + wide / 2, atY + deep / 2), pinY = draw.Y(atX + wide / 2, atY + deep / 2) - rise;
                    string words = SignOf(lot, isPicked);
                    if (lot.ForSale || lot.HasAuction) signs++;
                    if (isPicked)
                    {
                        scene.Place = Words.Number(picked);
                        scene.LookX = pinX;
                        scene.LookY = pinY + Math.Max(40, Math.Min(rise * 0.5f, 165)); // A tower shows as much of itself as fits, with its price on top.
                    }
                    if (words.Length > 0) pins.Add(new MapPin(words, pinX, pinY, isPicked ? PinStyle.Light : PinStyle.Dark, lot: lot.Number));
                    key.Append('|').Append(picture).Append(isPicked || lot.Mine ? 9 : step).Append(words).Append(lot.Sign).Append(lot.HasGame ? "*" : "");
                }
                if (block < LotMaker.AllBlocks || palms.Count == 0) draw.PutDressed(CitySprites.Pick("front", block * 5 + town.Quote.Index), x, y, block + 1, new SpritePlace(SpriteKind.Front, block, 0, x, y, Block, Block));
            }

            if (strip) LookAtSigns(scene, pins);

            // What is picked must not be covered by another plate.
            pins.Sort((a, b) => a.Style != b.Style ? a.Style.CompareTo(b.Style) : a.Y.CompareTo(b.Y));
            scene.Pins.AddRange(pins);
            scene.Key = key.ToString();
            scene.Words = "Map of " + town.Quote.Name + ". " + Words.Count(signs, "lot") + " for sale. The list shows each of them.";
            return scene;
        }

        /// <summary>Half of what a strip shows to each side and up and down, and how far from the middle it may look, in points.</summary>
        private const float StripWide = 270, StripHigh = 110, StripFar = 0.55f;

        /// <summary>Moves the middle of a strip to where most price tags are, but never to the empty corners of the diamond.</summary>
        private static void LookAtSigns(MapScene scene, List<MapPin> pins)
        {
            int most = 0;
            float wide = scene.Width / 2, high = scene.Height - scene.MiddleY, middleX = scene.LookX, middleY = scene.LookY;
            foreach (MapPin pin in pins)
            {
                float y = pin.Y + StripHigh / 2;
                if (Math.Abs(pin.X - middleX) / wide + Math.Abs(y - middleY) / high > StripFar) continue;
                int near = pins.FindAll(other => Math.Abs(other.X - pin.X) < StripWide - 40 && Math.Abs(other.Y - y) < StripHigh - 10).Count;
                if (near <= most) continue;
                most = near;
                scene.LookX = pin.X;
                scene.LookY = y;
            }
        }

        private static float Column(int block) => block % LotMaker.Side * Pitch;

        /// <summary>The sidewalk between the first row and the sand, how far it is from there to the end of the water, and the ground a palm needs.</summary>
        private const float Walk = 2.2f, Sea = 2 * Pitch + Walk, Palm = 3;

        /// <summary>The name of a piece of beach. Nobody swims while the trees are bare, and only one piece of a row has the pier.</summary>
        private static string BeachOf(Sky sky, int number) => CitySprites.Pick(sky.IsQuiet ? "beach_calm" : "beach", number);

        /// <summary>Palms grow where winters are mild.</summary>
        private static bool HasPalms(SkyPlace place) => place.North < 3500;

        /// <summary>Lays one piece of beach before each block of the first row, and finds the places for palms on the dunes.</summary>
        private static void PutSea(Drawer draw, TownQuote town, Land land, int turn, List<(int Block, float X, float Y)> palms)
        {
            var pieces = new List<(int Column, float X, float Y, float Wide, float Deep)>();
            for (int column = 0; column < LotMaker.Side; column++)
            {
                // Like the roads, a piece covers the street on the right or in front of its block from every side.
                (float x, float y, float wide, float deep) = Turned((column * Pitch, 0, Block, 2 * Pitch), land, turn);
                if (turn % 2 == 0) (x, wide) = (x - Walk, Pitch);
                else (y, deep) = (y - Street + Walk, Pitch);
                pieces.Add((column, x, y, wide, deep));
                for (int i = 0; i < 2 && HasPalms(town.Sky); i++)
                {
                    (x, y, _, _) = Turned((column * Pitch + (i == 0 ? 3 + column * 5 % 7 : 24 - column * 3 % 5), 2 * Pitch - 4 + (column + i) % 2, Palm, Palm), land, turn);
                    palms.Add((LotMaker.ShoreBlocks + LotMaker.Side + column * 2 + i, x, y));
                }
            }
            pieces.Sort((a, b) => (a.X - a.Y).CompareTo(b.X - b.Y));
            foreach ((int column, float x, float y, float wide, float deep) in pieces)
                draw.PutTurned(BeachOf(draw.Sky, Pieces[(column + town.Index * 2) % Pieces.Length]), x, y, CitySprites.Beach, turn, column, place: new SpritePlace(SpriteKind.Street, LotMaker.ShoreBlocks + column, 0, x, y, wide, deep));
        }

        /// <summary>Which pieces follow one another. Piece 3 has the pier, 1 the lifeguard.</summary>
        private static readonly int[] Pieces = { 1, 0, 2, 3, 0, 1, 2 };

        /// <summary>How far down on the screen the middle of a piece of ground lies, in meters.</summary>
        private static float Front((float X, float Y, float Wide, float Deep) at) => at.X + at.Wide / 2 - at.Y - at.Deep / 2;

        /// <summary>Blocks further down on the screen cover those behind them.</summary>
        private static List<(int Block, float X, float Y)> BackToFront(Land land, int turn)
        {
            var order = new List<(int Block, float X, float Y)>();
            for (int block = 0; block < LotMaker.ShoreBlocks; block++)
            {
                if (!land.Has(block)) continue;
                (float x, float y, _, _) = Turned((Column(block), land.Row(block), Block, Block), land, turn);
                order.Add((block, x, y));
            }
            Sort(order);
            return order;
        }

        private static void Sort(List<(int Block, float X, float Y)> order) => order.Sort((a, b) => Near(a) != Near(b) ? Near(a).CompareTo(Near(b)) : b.X != a.X ? b.X.CompareTo(a.X) : a.Block.CompareTo(b.Block));

        private static int Near((int Block, float X, float Y) at) => (int)Math.Round(at.X - at.Y);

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

        /// <summary>Where each neighborhood lies. Those with a beach change places with the ones in front, where the sea is.</summary>
        private static (int Column, int Row)[] CellsOf(CityView city, out int beaches)
        {
            var cells = ((int Column, int Row)[])Cells.Clone();
            beaches = 0;
            for (int i = 0; i < city.Towns.Count && i < Cells.Length && beaches < 2; i++)
            {
                if (!city.Towns[i].HasBeach) continue;
                int there = Array.IndexOf(cells, (2 - beaches++, 2));
                (cells[i], cells[there]) = (cells[there], cells[i]);
            }
            return cells;
        }

        public static MapScene City(CityView city, Sky sky, Func<TownQuote, PageButton> tap, Func<GiantView, PageButton>? open = null)
        {
            const float gap = 24, side = 2 * Pitch + gap, scale = 0.112f, margin = 8;
            GiantView? district = city.Giants.Find(giant => giant.Kind == "district");
            // A new part of the city lies in the corner on the right, behind everything else. Its tallest tower needs room.
            float top = district == null ? 44 : Math.Max(44, GiantMap.RoomInCity(district, side - gap) * scale + 10);
            (int Column, int Row)[] cells = CellsOf(city, out int beaches);
            int pieces = beaches == 0 ? 0 : beaches * 3 - 1;
            float middle = 3 * side - gap, shore = (3 - beaches) * side - Walk; // where the beach begins on the left
            // The ranch land lies in the corner on the left. Without it the map starts where the city does, or the beach.
            float cut = city.Outside == null ? side : 20;
            float left0 = pieces == 0 ? cut : Math.Min(cut, shore - Sea + Street), low = pieces == 0 ? middle : Math.Max(middle, shore + pieces * Pitch + Sea);
            var scene = new MapScene { Width = (2 * middle - left0) * Across * scale + 2 * margin, Height = (middle + low) * Down * scale + top + 2 * margin, Area = "city:" + city.Quote.Index, Sky = sky };
            var draw = new Drawer(scene, scale, margin + (Street - left0) * Across * scale, top + margin + middle * Down * scale);
            var order = new List<int>();
            for (int i = 0; i < city.Towns.Count && i < Cells.Length; i++) order.Add(i);
            order.Sort((a, b) => cells[a].Column + cells[a].Row != cells[b].Column + cells[b].Row ? (cells[a].Column + cells[a].Row).CompareTo(cells[b].Column + cells[b].Row) : a.CompareTo(b));
            var key = new StringBuilder(scene.Area).Append(sky.Shown);
            foreach (int i in order)
            {
                TownQuote town = city.Towns[i];
                float left = cells[i].Column * side, near = (2 - cells[i].Row) * side;
                for (int line = 0; line < 3; line++)
                {
                    for (int row = Math.Max(0, line - 1); row <= Math.Min(1, line); row++) draw.PutDressed(CitySprites.Pick("street", i + row, worn: town.IsPoor), left + (line - row) * Pitch, near + (1 - row) * Pitch);
                }
            }
            if (district != null) GiantMap.AddToCity(scene, draw, district, side, 3 * side, open?.Invoke(district), key);
            for (int i = 0; i < pieces; i++) draw.PutTurned(BeachOf(sky, Pieces[i]), shore + i * Pitch, -Sea, CitySprites.Beach, 0, i);
            foreach (int i in order)
            {
                TownQuote town = city.Towns[i];
                float left = cells[i].Column * side, near = (2 - cells[i].Row) * side, highest = 0;
                for (int line = 0; line < 3; line++)
                {
                    for (int row = Math.Max(0, line - 1); row <= Math.Min(1, line); row++)
                    {
                        int column = line - row, block = (row + town.Row) * LotMaker.Side + column + town.Column;
                        float x = left + column * Pitch, y = near + (1 - row) * Pitch;
                        List<LotQuote> lots = town.Middle.FindAll(lot => lot.Block == block);
                        lots.AddRange(town.Casinos.FindAll(lot => lot.Block == block));
                        if (lots.Count == 0) draw.PutDressed(CitySprites.Pick("park", block, worn: town.IsPoor), x, y, block);
                        foreach (LotQuote lot in lots)
                        {
                            (float atX, float atY, _, float deep) = Ground(lot, x, y);
                            string picture = PictureOf(lot);
                            draw.PutTurned(picture, atX, atY, lot.Size, 0, lot.Number, SignOn(lot), lot.Rival.Length > 0, dark: IsDark(lot));
                            key.Append(picture).Append(lot.Sign).Append(lot.HasGame ? "*" : "");
                            highest = Math.Max(highest, draw.Rise(picture) - deep * Down * scale);
                        }
                        draw.PutDressed(CitySprites.Pick("front", i + block), x, y, block);
                    }
                }
                float half = Pitch - Street / 2;
                scene.Pins.Add(new MapPin(town.Name, draw.X(left + half, near + half), draw.Y(left + half, near + half) - Math.Min(highest, 46) - 6, town.Mine > 0 ? PinStyle.Light : PinStyle.Dark));
                scene.Spots.Add(new MapSpot(draw.Outline(left, near, 2 * Pitch - Street, 2 * Pitch - Street, 12), tap(town)));
                key.Append(town.Mine > 0 ? '1' : '0');
            }
            if (city.Outside is TownQuote outside)
            {
                const float land = 2 * Pitch;
                scene.Movers = RangeMap.Corner(draw, outside, 0, 0, key);
                scene.Pins.Add(new MapPin(outside.Name, draw.X(land * 0.25f, land * 0.6f), draw.Y(land * 0.25f, land * 0.6f) + 6, outside.Mine > 0 ? PinStyle.Light : PinStyle.Dark));
                scene.Spots.Add(new MapSpot(draw.Outline(0, 0, land, land, 2), tap(outside)));
                key.Append(outside.Mine > 0 ? '1' : '0');
            }
            scene.Key = key.ToString();
            scene.Words = "Map of " + city.Quote.Name + " with its neighborhoods. The list below shows each of them.";
            return scene;
        }
    }
}
