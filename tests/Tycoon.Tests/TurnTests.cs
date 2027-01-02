using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>The map of a neighborhood, seen from its four sides.</summary>
public class TurnTests
{
    private static readonly GameWorld World = new(3, TestPack.Modern.Settings.WithoutMarket(), new RunRules { Surprises = false });
    private static readonly List<TownView> Towns = Enumerable.Range(0, World.Settings.Map!.HomeNeighborhoods).Select(n => EstateReader.Town(World, n)!).ToList();

    private static MapScene Scene(TownView town, int turn, int picked = -1, Sky? sky = null) => CityMap.Town(town, sky ?? Sky.Plain, MapLayer.Price, picked, turn, false, lot => PageButton.Do("Look", lot.Number.ToString(), () => ""), out _, out _);

    private static (float X, float Y) Middle(float[] outline) => ((outline[0] + outline[4]) / 2, (outline[1] + outline[5]) / 2);

    [Fact]
    public void Every_lot_stays_where_it_is_on_the_ground()
    {
        foreach (TownView town in Towns.Take(40))
        {
            MapScene still = Scene(town, 0);
            Dictionary<string, (float X, float Y)> places = still.Spots.ToDictionary(spot => spot.Tap.Spoken, spot => { (float x, float y) = Middle(spot.Corners); return still.Ground(x, y); });
            for (int turn = 1; turn < 4; turn++)
            {
                MapScene scene = Scene(town, turn);
                Assert.Equal(turn, scene.Turn);
                Assert.NotEqual(still.Key, scene.Key);
                Assert.Equal(places.Count, scene.Spots.Count);
                foreach (MapSpot spot in scene.Spots)
                {
                    (float x, float y) = Middle(spot.Corners);
                    (float groundX, float groundY) = scene.Ground(x, y);
                    (float wasX, float wasY) = places[spot.Tap.Spoken];
                    Assert.InRange(groundX - wasX, -0.1f, 0.1f);
                    Assert.InRange(groundY - wasY, -0.1f, 0.1f);
                    (float backX, float backY) = scene.Point(groundX, groundY);
                    Assert.InRange(backX - x, -0.1f, 0.1f);
                    Assert.InRange(backY - y, -0.1f, 0.1f);
                    Assert.True(spot.Corners.Where((_, i) => i % 2 == 0).All(c => c >= 0 && c <= scene.Width) && spot.Corners.Where((_, i) => i % 2 == 1).All(c => c >= 0 && c <= scene.Height));
                }
            }
        }
    }

    [Fact]
    public void Another_side_shows_a_lot_that_a_tower_hides()
    {
        // How much of a lot's front corner row can be tapped, from its best side and from the usual one.
        int hidden = 0, found = 0;
        foreach (TownView town in Towns.Take(60))
        {
            List<HashSet<string>> seen = Enumerable.Range(0, 4).Select(turn =>
            {
                MapScene scene = Scene(town, turn);
                var all = new HashSet<string>();
                foreach (MapSpot spot in scene.Spots)
                {
                    // The point on the ground in the middle of the lot, as someone would aim for it.
                    (float x, float y) = Middle(spot.Corners);
                    if (scene.At(x, y)?.Spoken == spot.Tap.Spoken) all.Add(spot.Tap.Spoken);
                }
                return all;
            }).ToList();
            foreach (LotQuote lot in town.Lots)
            {
                string name = lot.Number.ToString();
                if (seen[0].Contains(name)) continue;
                hidden++;
                if (seen.Skip(1).Any(side => side.Contains(name))) found++;
            }
        }
        Assert.True(hidden > 20, hidden + " lots are hidden from the usual side.");
        Assert.True(found > hidden * 0.7, found + " of " + hidden + " hidden lots show from another side.");
    }

    [Fact]
    public void What_stands_in_front_is_drawn_last()
    {
        foreach (TownView town in Towns.Take(40))
        {
            for (int turn = 0; turn < 4; turn++)
            {
                MapScene scene = Scene(town, turn);
                for (int i = 0; i < scene.Spots.Count; i++)
                {
                    (float x, float y) = Middle(scene.Spots[i].Corners);
                    for (int before = 0; before < i; before++)
                    {
                        // Only what lies above another on the screen can be covered by it.
                        (float otherX, float otherY) = Middle(scene.Spots[before].Corners);
                        if (Math.Abs(otherX - x) < 20) Assert.True(otherY < y + 0.1f, town.Quote.Name + " from side " + turn);
                    }
                }
            }
        }
    }

    /// <summary>The tower of a giant project stands on the maps of its city and its district, which do not turn.</summary>
    private const string OnlyInFront = "landmark-0";

    [Fact]
    public void Every_building_has_a_picture_from_every_side()
    {
        string art = Path.Combine(AppContext.BaseDirectory, "art");
        var missing = new List<string>();
        foreach (string name in CitySprites.Names)
        {
            // Roads, street trees and the colored edges look the same from everywhere.
            bool same = name.StartsWith("street", StringComparison.Ordinal) || name.StartsWith("front", StringComparison.Ordinal) || name.StartsWith("edge", StringComparison.Ordinal) || name.StartsWith("palm", StringComparison.Ordinal) || name == OnlyInFront;
            bool isBeach = name.StartsWith("beach-", StringComparison.Ordinal) || name.StartsWith("beach_calm", StringComparison.Ordinal); // sand and sea hold little that is fine
            for (int turn = 0; turn < (same ? 1 : 4); turn++)
            {
                string file = Path.Combine(art, turn == 0 ? "city" : "city" + turn, name + ".png");
                if (!File.Exists(file)) missing.Add(file);
                else if (!name.StartsWith("edge", StringComparison.Ordinal))
                {
                    // Bytes 16 to 23 of a PNG are its width and height. The front is sharper than the usual size and the other sides are a little smaller, but all show the same part.
                    byte[] head = new byte[24];
                    using (FileStream open = File.OpenRead(file)) open.ReadExactly(head);
                    int wide = head[18] << 8 | head[19], high = head[22] << 8 | head[23];
                    CitySprite sprite = CitySprites.Of(name);
                    float size = turn == 0 ? isBeach ? 1.2f : 1.6f : HomeColors.HasStyle(name) ? 0.7f : 0.8f;
                    if (Math.Abs(wide - sprite.Width * size) > 1.5f || Math.Abs(high - sprite.Height * size) > 1.5f) missing.Add(file + " has another size: " + wide + " by " + high);
                }
            }
        }
        Assert.True(missing.Count == 0, missing.Count + " missing: " + string.Join(", ", missing.Take(20)));
    }

    private static readonly Sky WinterNight = new() { Night = 1, Snow = 1, Winter = 1 };

    // ---- On the way from side to side ----------------------------------------------------------------------

    private static readonly SpriteShapes Shapes = new(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "art", "city-shapes.bytes")), File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "art", "city-coats.bytes")));

    [Fact]
    public void Every_picture_of_a_building_has_a_model_to_turn()
    {
        List<string> missing = CitySprites.Names.Where(name => !name.StartsWith("edge", StringComparison.Ordinal) && name != OnlyInFront && Shapes.Of("city/" + name) == null).ToList();
        Assert.True(missing.Count == 0, "No model: " + string.Join(", ", missing));
        foreach (string name in CitySprites.Names)
        {
            if (Shapes.Of("city/" + name) is not { } model) continue;
            foreach (byte[] order in model.Orders) Assert.Equal(Enumerable.Range(0, model.Tops.Length), order.Select(top => (int)top).OrderBy(top => top));
        }
    }

    [Fact]
    public void A_turn_starts_and_ends_exactly_on_the_two_sides()
    {
        // Also in a winter night, when lights, snow and names lie over everything.
        foreach ((TownView town, Sky sky) in Towns.Where((town, i) => i % 24 == 0 || town.Casinos.Count > 0).Select((town, i) => (town, i % 2 == 0 ? Sky.Plain : WinterNight)))
        {
            foreach (LotQuote lot in town.Lots.Where(lot => lot.Building.Contains("office"))) lot.Sign = "MILLER & CO.";
            for (int side = 0; side < 4; side++)
            {
                MapScene from = Scene(town, side, sky: sky), next = Scene(town, (side + 1) % 4, sky: sky);
                var way = new TurningMap(from, next, Shapes);
                (float groundX, float groundY) = from.Ground(from.LookX, from.LookY - 60);
                for (int end = 0; end < 2; end++)
                {
                    MapScene scene = end == 0 ? from : next;
                    way.Turn(end, groundX, groundY, 250, 400);
                    (float x, float y) = scene.Point(groundX, groundY);
                    Assert.True(way.Count > 500);
                    int first = end == 0 ? 0 : from.Sprites.Count, seen = 0;
                    var whole = new HashSet<int>();
                    for (int i = 0; i < way.Count; i++)
                    {
                        TurnedPiece piece = way.Pieces[i];
                        if (piece.Strength < 0.99f || piece.Picture < first || piece.Picture >= first + scene.Sprites.Count) continue;
                        seen++;
                        if (piece.U0 == 0 && piece.V0 == 0 && piece.U1 == 1 && piece.V1 == 0 && piece.U2 == 1 && piece.V2 == 1) whole.Add(piece.Picture - first);
                        MapSprite sprite = scene.Sprites[piece.Picture - first];
                        Assert.InRange(piece.X0 + x - (sprite.X + piece.U0 * sprite.Width), -0.2f, 0.2f);
                        Assert.InRange(piece.Y0 + y - (sprite.Y + piece.V0 * sprite.Height), -0.2f, 0.2f);
                        Assert.InRange(piece.X2 + x - (sprite.X + piece.U2 * sprite.Width), -0.2f, 0.2f);
                        Assert.InRange(piece.Y2 + y - (sprite.Y + piece.V2 * sprite.Height), -0.2f, 0.2f);
                    }
                    // Every picture that the screen shows lies there as a whole, so nothing changes when the drawing takes over.
                    for (int i = 0; i < scene.Sprites.Count; i++)
                    {
                        MapSprite sprite = scene.Sprites[i];
                        bool isShown = sprite.X < x + 249 && sprite.X + sprite.Width > x - 249 && sprite.Y < y + 399 && sprite.Y + sprite.Height > y - 399;
                        if (isShown && sprite.Place.Kind != SpriteKind.Edge) Assert.Contains(i, whole);
                    }
                    Assert.True(seen > way.Count * 0.9, seen + " of " + way.Count + " pieces are from the side that is shown.");
                    foreach (MapPin pin in scene.Pins)
                    {
                        Assert.True(way.Finds(pin.Lot, end, groundX, groundY, out float pinX, out float pinY));
                        Assert.InRange(pinX + x - pin.X, -0.2f, 0.2f);
                        Assert.InRange(pinY + y - pin.Y, -0.2f, 0.2f);
                    }
                }
            }
        }
    }

    [Fact]
    public void Nothing_jumps_on_the_way()
    {
        TownView town = Towns[0];
        var way = new TurningMap(Scene(town, 0), Scene(town, 1), Shapes);
        MapScene from = Scene(town, 0);
        (float groundX, float groundY) = from.Ground(from.LookX, from.LookY);
        foreach (MapPin pin in from.Pins)
        {
            (float lastX, float lastY) = (0, 0);
            for (int step = 0; step <= 90; step++)
            {
                way.Finds(pin.Lot, step / 90f, groundX, groundY, out float x, out float y);
                float far = MathF.Sqrt((pin.X - from.LookX) * (pin.X - from.LookX) + (pin.Y - from.LookY) * (pin.Y - from.LookY) * 3) + 400;
                if (step > 0) Assert.True(Math.Abs(x - lastX) + Math.Abs(y - lastY) < far * 0.05f);
                (lastX, lastY) = (x, y);
            }
        }

        // Even at the smallest size there is not much more to draw than usual.
        int most = 0;
        for (int step = 0; step <= 20; step++)
        {
            way.Turn(step / 20f, groundX, groundY, 220 / 0.6f, 440 / 0.6f);
            most = Math.Max(most, way.Count);
        }
        Assert.InRange(most, 5_000, 60_000);
    }

    [Fact]
    public void Lights_snow_and_leaves_come_along()
    {
        string art = Path.Combine(AppContext.BaseDirectory, "art");
        TownView town = Towns[0];
        for (int side = 0; side < 4; side++)
        {
            MapScene from = Scene(town, side, sky: WinterNight), next = Scene(town, (side + 1) % 4, sky: WinterNight);
            var way = new TurningMap(from, next, Shapes);
            (float x, float y) = from.Ground(from.LookX, from.LookY);
            for (int step = 0; step <= 10; step++)
            {
                way.Turn(step / 10f, x, y, 5_000, 5_000);
                var seen = new HashSet<Coat>();
                for (int i = 0; i < way.Count; i++)
                {
                    TurnedPiece piece = way.Pieces[i];
                    MapSprite sprite = way.Pictures[piece.Picture];
                    seen.Add(sprite.Coat);
                    if (sprite.Coat < Coat.Lamps) continue;
                    // Nothing sticks out of a picture, whose last pixels would be drawn on and on.
                    foreach (float at in new[] { piece.U0, piece.V0, piece.U1, piece.V1, piece.U2, piece.V2, piece.U3, piece.V3 }) Assert.InRange(at, -0.001f, 1.001f);
                }
                Assert.Superset(new HashSet<Coat> { Coat.None, Coat.Lamps, Coat.Snow, Coat.Leaves }, seen);
            }
            foreach (MapSprite sprite in from.Sprites.Where(sprite => sprite.Coat >= Coat.Lamps)) Assert.True(Shapes.Knows(sprite.Name), sprite.Name + " is missing in city-coats.bytes.");
        }
    }

    [Fact]
    public void The_ground_follows_the_fingers()
    {
        TownView town = Towns[5];
        for (int side = 0; side < 4; side++)
        {
            MapScene scene = Scene(town, side);
            (float x, float y) = scene.Ground(300, 400);
            (float toX, float toY) = scene.Ground(340, 385);
            for (int around = -4; around <= 4; around += 4)
            {
                (float overX, float overY) = scene.Apart(side + around, 40, -15);
                Assert.InRange(overX - (toX - x), -0.01f, 0.01f);
                Assert.InRange(overY - (toY - y), -0.01f, 0.01f);
            }
        }
    }
}
