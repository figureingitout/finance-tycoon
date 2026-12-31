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
    private static readonly List<TownView> Towns = Enumerable.Range(0, World.Settings.Map!.Neighborhoods.Count).Select(n => EstateReader.Town(World, n)!).ToList();

    private static MapScene Scene(TownView town, int turn, int picked = -1) => CityMap.Town(town, Sky.Plain, MapLayer.Price, picked, turn, false, lot => PageButton.Do("Look", lot.Number.ToString(), () => ""), out _, out _);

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

    [Fact]
    public void Every_building_has_a_picture_from_every_side()
    {
        string art = Path.Combine(AppContext.BaseDirectory, "art");
        var missing = new List<string>();
        foreach (string name in CitySprites.Names)
        {
            // Roads, street trees and the colored edges look the same from everywhere.
            bool same = name.StartsWith("street", StringComparison.Ordinal) || name.StartsWith("front", StringComparison.Ordinal) || name.StartsWith("edge", StringComparison.Ordinal);
            for (int turn = 0; turn < (same ? 1 : 4); turn++)
            {
                string file = Path.Combine(art, turn == 0 ? "city" : "city" + turn, name + ".png");
                if (!File.Exists(file)) missing.Add(file);
                else if (turn > 0)
                {
                    // Bytes 16 to 23 of a PNG are its width and height. Pictures from other sides are a little smaller, but show the same part.
                    byte[] head = new byte[24];
                    using (FileStream open = File.OpenRead(file)) open.ReadExactly(head);
                    int wide = head[18] << 8 | head[19], high = head[22] << 8 | head[23];
                    CitySprite sprite = CitySprites.Of(name);
                    if (Math.Abs(wide - sprite.Width * 0.8f) > 1.5f || Math.Abs(high - sprite.Height * 0.8f) > 1.5f) missing.Add(file + " has another size: " + wide + " by " + high);
                }
            }
        }
        Assert.True(missing.Count == 0, missing.Count + " missing: " + string.Join(", ", missing.Take(20)));
    }
}
