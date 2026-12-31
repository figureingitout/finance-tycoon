using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Walking through a neighborhood.</summary>
public class WalkTests
{
    private static readonly WalkModels Models = new(File.ReadAllBytes(Path.Combine(Repository(), "app/Unity/Assets/Resources/Art/city-models.bytes")));
    private static readonly GameWorld World = new(3, TestPack.Modern.Settings.WithoutMarket(), new RunRules { Surprises = false });
    private static readonly List<TownView> Towns = Enumerable.Range(0, World.Settings.Map!.Neighborhoods.Count).Select(n => EstateReader.Town(World, n)!).ToList();

    private static string Repository([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    [Fact]
    public void Every_picture_of_the_map_has_a_model()
    {
        IEnumerable<string> pictures = Directory.GetFiles(Path.Combine(Repository(), "app/Unity/Assets/Resources/Art/city"), "*.png").Select(file => Path.GetFileNameWithoutExtension(file)!).Where(name => !name.StartsWith("edge"));
        Assert.DoesNotContain(pictures, name => !Models.Has(name));
        foreach (string name in Models.Names)
        {
            WalkModel model = Models.Get(name);
            Assert.InRange(model.FarFaces, 1, model.Faces);
            Assert.All(model.Corners, corner => Assert.InRange(corner.Look * WalkModels.PartsOfALook, 0, Models.Looks.Length - 1));
        }
    }

    // A rich, a poor and a country neighborhood, and one with a grand street.
    public static TheoryData<int> Kinds
    {
        get
        {
            var data = new TheoryData<int>();
            foreach (Predicate<TownView> kind in new Predicate<TownView>[] { town => !town.Quote.IsPoor && !town.Quote.IsCountry, town => town.Quote.IsPoor, town => town.Quote.IsCountry, town => town.Lots.Exists(lot => lot.IsGrand) && town != Towns[0] })
                if (Towns.FindIndex(kind) is int found && found >= 0) data.Add(found);
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void One_can_walk_to_every_address_and_the_view_stays_calm(int number)
    {
        TownView town = Towns[number];
        var walk = new Walk(new WalkTown(town, Models));
        const float moment = 1 / 30f;
        for (int i = number % 7; i < town.Lots.Count; i += 7)
        {
            LotQuote lot = town.Lots[i];
            walk.GoTo(lot);
            WalkCamera before = walk.Camera(0.5f);
            for (int step = 0; walk.IsOnTheWay && step < 12_000; step++)
            {
                walk.Step(moment);
                WalkCamera now = walk.Camera(0.5f);
                Assert.InRange(MathF.Abs(now.Angle - before.Angle) / moment, 0, Walk.TurnsAtMost + 0.02f);
                Assert.InRange(Vector3.Distance(new Vector3(now.X, now.Y, now.Z), new Vector3(before.X, before.Y, before.Z)), 0, 0.6f);
                before = now;
            }
            // The neighborhood repeats, so the nearest of its copies counts.
            (float x, float y, _) = WalkTown.InFrontOf(lot);
            (x, y) = (x + walk.PlaceOf(lot).X - WalkTown.PlaceOf(lot).X, y + walk.PlaceOf(lot).Y - WalkTown.PlaceOf(lot).Y);
            Assert.True(MathF.Abs(walk.Player.X - x) < 1.6f && MathF.Abs(walk.Player.Y - y) < 1.6f, "Did not reach " + lot.Address + " (" + lot.Kind + ") at " + x + ", " + y + " but " + walk.Player.X + ", " + walk.Player.Y);
        }
    }

    [Fact]
    public void The_thumb_walks_into_nothing_and_a_tap_finds_the_building_in_front()
    {
        TownView town = Towns[0];
        var walk = new Walk(new WalkTown(town, Models));
        var luck = new WalkLuck(1);
        for (int i = 0; i < 6_000; i++)
        {
            if (i % 60 == 0) (walk.PushRight, walk.PushAhead) = (luck.Next() * 2 - 1, luck.Next() * 2 - 1);
            if (i % 400 == 0) walk.See((WalkSight)(i / 400 % 3));
            walk.Step(1 / 30f);
            Assert.False(walk.Town.IsSolid(walk.Player.X, walk.Player.Y));
        }
        int found = 0, tried = 0;
        foreach (LotQuote lot in town.Lots.Where(lot => lot.Building.Length > 0).Take(24))
        {
            walk = new Walk(walk.Town, lot);
            walk.See(WalkSight.Eyes);
            tried++;
            if (walk.At(0.5f, 0.42f, 0.5f, out _) == lot) found++;
        }
        Assert.True(found >= tried * 0.9, found + " of " + tried);
    }

    [Fact]
    public void A_place_shows_where_a_tap_finds_it()
    {
        var walk = new Walk(new WalkTown(Towns[0], Models));
        foreach (WalkSight sight in new[] { WalkSight.Behind, WalkSight.Eyes, WalkSight.Above })
        {
            walk.See(sight);
            float low = sight == WalkSight.Above ? 0.5f : 0.93f; // From above the player stands in the middle, on the sidewalk.
            walk.At(0.51f, low, 0.5f, out (float X, float Y)? ground);
            Assert.NotNull(ground);
            Assert.True(walk.Camera(0.5f).Shows(ground!.Value.X, ground.Value.Y, 0.05f, 0.5f, out float across, out float down));
            Assert.InRange(across, 0.46f, 0.56f);
            Assert.InRange(down, low - 0.05f, low + 0.05f);
            Assert.True(walk.Camera(0.5f).MaySee(ground.Value.X, ground.Value.Y, 0, 0.1f, 0.5f));
        }
    }

    /// <summary>Tall buildings between the eye and the player would hide the street.</summary>
    [Fact]
    public void From_above_the_street_is_never_hidden()
    {
        Assert.Equal(0, WalkTown.GoneOf(-5, 100));
        Assert.Equal(1, WalkTown.GoneOf(8, 100));
        Assert.Equal(0, WalkTown.GoneOf(25, 9));
        foreach (TownView town in Towns)
        {
            var start = new Walk(new WalkTown(town, Models));
            foreach (LotQuote lot in town.Lots.Where(lot => lot.Building.Length > 0))
            {
                var walk = new Walk(start.Town, lot);
                walk.See(WalkSight.Above);
                walk.Camera(0.5f).Shows(walk.Player.X, walk.Player.Y, 0.05f, 0.5f, out float across, out float down);
                LotQuote? met = walk.At(across, down, 0.5f, out (float X, float Y)? ground);
                Assert.True(met == null, lot.Address + " " + " hidden by " + met?.Building + " " + met?.Number + " seen from " + lot.Number + " block " + lot.Block + "/" + met?.Block + " at " + walk.Player.X + ", " + walk.Player.Y);
                Assert.InRange(MathF.Abs(ground!.Value.X - walk.Player.X) + MathF.Abs(ground.Value.Y - walk.Player.Y), 0, 1.5f);
            }
        }
    }

    [Fact]
    public void A_person_stands_on_the_sidewalk_and_looks_ahead()
    {
        var one = new WalkCrowd.Person { X = 5, Y = 7, Angle = MathF.PI / 2 };
        var joints = new Matrix4x4[WalkCrowd.Joints];
        WalkCrowd.Pose(one, joints);
        WalkShape shape = WalkShapes.Person();
        List<Vector3> places = shape.Places.Select((place, i) => Vector3.Transform(place, joints[(int)shape.Spots[i].X])).ToList();
        Assert.InRange(places.Min(place => place.Y), 0.1f, 0.24f);
        Assert.InRange(places.Max(place => place.Y), 1.75f, 2.05f);
        Vector3 nose = places[shape.Places.FindIndex(place => place.Z > 0.13f && place.Y > 0.6f)];
        Assert.True(nose.Z > 7.1f && MathF.Abs(nose.X - 5) < 0.05f);
        foreach (WalkShape any in new[] { shape, WalkShapes.Car(), WalkShapes.Trunk(), WalkShapes.Crown(0) })
        {
            Assert.All(any.Normals, normal => Assert.InRange(normal.Length(), 0.99f, 1.01f));
            Assert.All(any.Triangles, corner => Assert.InRange(corner, 0, any.Places.Count - 1));
        }
    }
}
