using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Walking through a neighborhood.</summary>
public class WalkTests
{
    private static readonly WalkModels Models = new(File.ReadAllBytes(Path.Combine(Repository(), "app/Unity/Assets/Resources/Art/city-models.bytes")));
    private static readonly GameWorld World = new(3, TestPack.Modern.Settings, new RunRules { Surprises = false });
    private static readonly List<TownView> Towns = Enumerable.Range(0, World.Settings.Map!.Neighborhoods.Count).Select(n => EstateReader.Town(World, n)!).ToList();

    internal static string Repository([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    [Fact]
    public void Homes_keep_their_paint()
    {
        foreach (string style in new[] { "villa_tuscan", "villa_japanese", "mansion_tudor", "mansion_glass", "estate_castle", "estate_curves" })
        {
            foreach (string look in new[] { "", "_tall", "_wide", "_tall_wide", "_worn" })
            {
                WalkModel home = Models.Get(style + look + "-0");
                Assert.Equal(3, home.Paints!.Length);
                foreach (int part in new[] { 1, 2, 3 }) Assert.Contains(home.Corners, corner => corner.Part / 32 == part);
            }
        }

        WalkModel house = Models.Get("house-1"), castle = Models.Get("estate_castle-0");
        Assert.Null(WalkThing.PaintsOf("house-1", house));
        Assert.Equal("house-1", WalkThing.Bare("house-1#ffffff,,000000"));
        System.Numerics.Vector4[] paints = WalkThing.PaintsOf("house-1#ffffff,,000000", house)!;
        Assert.Equal(new System.Numerics.Vector4(1, 1, 1, 1), paints[0]);
        Assert.Equal(0, paints[1].W);
        Assert.Equal(new System.Numerics.Vector4(0, 0, 0, 1), paints[2]);

        // A home in a style keeps its own colors where nobody painted, and the model stays as it was for the neighbors.
        paints = WalkThing.PaintsOf("estate_castle-0#,ffffff,", castle)!;
        Assert.Equal(castle.Paints![0], paints[0]);
        Assert.NotEqual(castle.Paints[1], paints[1]);
        paints = WalkThing.PaintsOf("townhouse-0#ff0000,,", Models.Get("townhouse-0"))!;
        Assert.Equal(paints[0], paints[1]);
    }

    [Fact]
    public void Every_picture_of_the_map_has_a_model()
    {
        IEnumerable<string> pictures = Directory.GetFiles(Path.Combine(Repository(), "app/Unity/Assets/Resources/Art/city"), "*.png").Select(file => Path.GetFileNameWithoutExtension(file)!).Where(name => !name.StartsWith("edge") && !name.StartsWith("beach_calm") && !name.StartsWith("landmark")); // The landmark stands in a district of its own, where nobody walks.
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
            foreach (Predicate<TownView> kind in new Predicate<TownView>[] { town => !town.Quote.IsPoor && !town.Quote.IsCountry, town => town.Quote.IsPoor, town => town.Quote.IsCountry, town => town.Lots.Exists(lot => lot.IsGrand) && town != Towns[0], town => town.Quote.Name == "Deco Beach" })
                if (Towns.FindIndex(kind) is int found && found >= 0) data.Add(found);
            foreach (LandLook look in Enum.GetValues<LandLook>()) data.Add(FirstRange(look));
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
            (x, y) = town.Quote.Range != null ? (WalkTraffic.Near(x, walk.Player.X, WalkRange.Around), WalkTraffic.Near(y, walk.Player.Y, WalkRange.Around)) : (x + walk.PlaceOf(lot).X - WalkTown.PlaceOf(lot).X, y + walk.PlaceOf(lot).Y - WalkTown.PlaceOf(lot).Y);
            Assert.True(MathF.Abs(walk.Player.X - x) < 1.6f && MathF.Abs(walk.Player.Y - y) < 1.6f, "Did not reach " + lot.Address + " (" + lot.Kind + ") at " + x + ", " + y + " but " + walk.Player.X + ", " + walk.Player.Y);
        }
    }

    public static TheoryData<int> Shores
    {
        get
        {
            var data = new TheoryData<int>();
            for (int i = 0; i < Towns.Count; i++) if (Towns[i].Lots.Exists(lot => lot.IsShore)) data.Add(i);
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Shores))]
    public void At_the_sea_one_walks_on_the_sand_and_out_on_the_pier_but_not_into_the_water(int number)
    {
        TownView town = Towns[number];
        var streets = new WalkTown(town, Models);
        Assert.NotNull(streets.Shore);
        Assert.All(town.Lots.Where(lot => lot.IsShore), lot => Assert.True(WalkTown.PlaceOf(lot).Y < -10));
        LotQuote first = town.Lots.First(lot => lot.IsOceanfront);
        var walk = new Walk(streets, first);
        Assert.InRange(walk.Player.Y, WalkShore.Sand, WalkShore.Boards);
        Assert.Equal(WalkShore.BoardsHigh, walk.Player.Ground, 2);

        // Out to the end of the pier and back to the street, without falling down.
        float pier = streets.Shore!.PierAt;
        foreach ((float x, float y) in new[] { (pier - 4.3f, WalkShore.Far + 10), (pier + 30, WalkShore.Water + 6), (pier + 30, WalkShore.Far), (pier + 60, -5.5f), (pier, WalkShore.Top - 8) })
        {
            walk.GoTo(x, y);
            for (int i = 0; i < 9_000 && walk.IsOnTheWay; i++)
            {
                walk.Step(1 / 30f);
                Assert.False(streets.IsSolid(walk.Player.X, walk.Player.Y));
                Assert.InRange(MathF.Abs(walk.Player.Ground - streets.HighAt(walk.Player.X, walk.Player.Y)), 0, 0.5f);
            }
            for (int i = 0; i < 30; i++) walk.Step(1 / 30f);
            float goal = y == WalkShore.Far ? WalkShore.WaterAt(x) : y;
            Assert.True(MathF.Abs(walk.Player.X - x) < 1.6f && MathF.Abs(walk.Player.Y - goal) < 1.6f, "Wanted " + x + ", " + goal + " but got " + walk.Player.X + ", " + walk.Player.Y);
            Assert.Equal(streets.HighAt(walk.Player.X, walk.Player.Y), walk.Player.Ground, 2);
            if (x < pier + 1) Assert.Equal(WalkShore.PierHigh, walk.Player.Ground, 2);
        }

        // Wherever the thumb points.
        var luck = new WalkLuck((uint)number);
        for (int i = 0; i < 6_000; i++)
        {
            if (i % 90 == 0) (walk.PushRight, walk.PushAhead) = (luck.Next() * 2 - 1, luck.Next() * 2 - 1);
            walk.Step(1 / 30f);
            Assert.False(streets.IsSolid(walk.Player.X, walk.Player.Y));
        }
    }

    [Theory]
    [MemberData(nameof(Shores))]
    public void At_the_sea_cars_turn_before_the_beach_and_people_stay_dry(int number)
    {
        var streets = new WalkTown(Towns[number], Models);
        foreach (float y in new[] { 30f, -50, 120 })
        {
            var walk = new Walk(streets);
            (walk.Player.X, walk.Player.Y) = (3 * WalkTown.Pitch + 9, y);
            for (int i = 0; i < 60; i++) walk.Step(1 / 30f);
            int turns = 0;
            var cars = (WalkTraffic.Car[])walk.Traffic.Cars.Clone();
            var people = walk.Crowd.People.Select(one => (one.X, one.Y)).ToArray();
            for (int i = 0; i < 12_000; i++)
            {
                (walk.Player.X, walk.Player.Y) = (3 * WalkTown.Pitch + 9 + 80 * MathF.Sin(i * 0.001f), y); // Up and down in front of the houses.
                walk.Step(1 / 30f);
                for (int c = 0; c < cars.Length; c++)
                {
                    WalkTraffic.Car car = walk.Traffic.Cars[c];
                    Assert.True(car.Y > -WalkTown.Street, "A car at " + car.X + ", " + car.Y);
                    Assert.True(streets.IsRoad(car.X, car.Y, 0), "A car on the sidewalk at " + car.X + ", " + car.Y);
                    float moved = MathF.Abs(car.X - cars[c].X) + MathF.Abs(car.Y - cars[c].Y), far = MathF.Min(MathF.Sqrt(Square(car.X - walk.Player.X) + Square(car.Y - y)), MathF.Sqrt(Square(cars[c].X - walk.Player.X) + Square(cars[c].Y - y)));
                    Assert.True(moved < 0.6f || far > 100, "A car jumped " + moved + " m, " + far + " m away");
                    Assert.InRange(MathF.Abs(MathF.IEEERemainder(car.Angle - cars[c].Angle, 2 * MathF.PI)), 0, moved < 0.6f ? 0.1f : 4);
                    if (car.GoesNorth != cars[c].GoesNorth && moved < 0.6f) turns++;
                    for (int other = 0; other < c; other++) Assert.True(MathF.Abs(car.X - walk.Traffic.Cars[other].X) > 1.5f || MathF.Abs(car.Y - walk.Traffic.Cars[other].Y) > 1.5f, "Two cars in one place, " + far + " m away");
                }
                cars = (WalkTraffic.Car[])walk.Traffic.Cars.Clone();
                for (int p = 0; p < people.Length; p++)
                {
                    WalkCrowd.Person one = walk.Crowd.People[p];
                    float moved = MathF.Abs(one.X - people[p].X) + MathF.Abs(one.Y - people[p].Y), far = MathF.Sqrt(Square(one.X - walk.Player.X) + Square(one.Y - y));
                    Assert.True(moved < 0.3f || far > 75, "Somebody jumped " + moved + " m, " + far + " m away");
                    if (one.Y < WalkShore.Ends) Assert.True(!streets.Shore!.IsWater(one.X, one.Y), "Somebody in the water at " + one.X + ", " + one.Y);
                    people[p] = (one.X, one.Y);
                }
            }
            Assert.True(turns > 3, turns + " turns");
            Assert.InRange(cars.Count(car => car.GoesNorth), 3, 13);
        }
    }

    private static float Square(float value) => value * value;

    // One of each kind of land outside the cities.
    public static TheoryData<int> Ranges
    {
        get
        {
            var data = new TheoryData<int>();
            foreach (LandLook look in Enum.GetValues<LandLook>()) data.Add(FirstRange(look));
            return data;
        }
    }

    private static int FirstRange(LandLook look) => Towns.FindIndex(town => town.Quote.Range?.Look == look);

    /// <summary>A ranch is entered through its gate, and nobody climbs a fence or wades through a pond.</summary>
    [Fact]
    public void Every_ranch_is_entered_through_its_gate()
    {
        int ranches = 0, ponds = 0;
        foreach (TownView town in Towns.Where(town => town.Quote.Range != null))
        {
            var streets = new WalkTown(town, Models);
            Assert.Equal(WalkRange.Fields * WalkRange.Fields, town.Lots.Sum(lot => lot.FieldsWide * lot.FieldsDeep));
            const float step = 0.5f;
            const int side = (int)(WalkRange.Around / step);
            static int Of(float x, float y) => ((int)MathF.Floor(y / step) % side + side) % side * side + ((int)MathF.Floor(x / step) % side + side) % side;
            var reached = new bool[side * side];
            bool isOpen = false; // With the gates, or without them.
            void Spread(float fromX, float fromY)
            {
                Array.Clear(reached);
                var open = new Queue<int>();
                open.Enqueue(Of(fromX, fromY));
                reached[open.Peek()] = true;
                while (open.TryDequeue(out int at))
                {
                    (float x, float y) = ((at % side + 0.5f) * step, (at / side + 0.5f) * step);
                    foreach ((float toX, float toY) in new[] { (x + step, y), (x - step, y), (x, y + step), (x, y - step) })
                    {
                        int to = Of(toX, toY);
                        if (reached[to] || streets.IsSolid(toX, toY) || streets.IsSolid((x + toX) / 2, (y + toY) / 2)) continue;
                        if (!isOpen && streets.Range!.Ranches.Any(ranch => MathF.Abs(WalkTraffic.Near(toX, ranch.X + WalkRange.Drive, WalkRange.Around) - ranch.X - WalkRange.Drive) < 2.5f && MathF.Abs(WalkTraffic.Near(toY, ranch.Y, WalkRange.Around) - ranch.Y + WalkRange.Out) < 0.8f)) continue;
                        reached[to] = true;
                        open.Enqueue(to);
                    }
                }
            }
            (float startX, float startY, _) = WalkTown.InFrontOf(town.Lots[0]);
            Spread(startX, startY);
            foreach (WalkRange.Ranch ranch in streets.Range!.Ranches) Assert.False(reached[Of(ranch.X + WalkRange.Drive, ranch.Y + 4)], ranch.Lot.Address + " is open although its gate is shut");
            isOpen = true;
            Spread(startX, startY);
            foreach (WalkRange.Ranch ranch in streets.Range.Ranches)
            {
                ranches++;
                Assert.True(reached[Of(ranch.X + WalkRange.Drive, ranch.Y + 4)], ranch.Lot.Address + " is shut");
                (float doorX, float doorY, _) = WalkTown.AtDoorOf(ranch.Lot);
                if (ranch.HasHouse) Assert.True(reached[Of(doorX, doorY)], ranch.Lot.Address + ": no way to the house");
            }
            for (float y = 0.25f; y < WalkRange.Around; y += 2) for (float x = 0.25f; x < WalkRange.Around; x += 2)
            {
                if (streets.Range.InPond(x, y) >= 0.85f) continue;
                ponds++;
                Assert.False(reached[Of(x, y)], "walks on the water at " + x + ", " + y);
            }
        }
        Assert.True(ranches > 200 && ponds > 500, ranches + " ranches, " + ponds + " places in ponds");
    }

    /// <summary>The herds stay on their ranch and out of its ponds and its yard, never jump, and let the player through.</summary>
    [Theory]
    [MemberData(nameof(Ranges))]
    public void Herds_graze_inside_their_fences(int number)
    {
        var walk = new Walk(new WalkTown(Towns[number], Models));
        WalkRange range = walk.Town.Range!;
        WalkHerds herds = walk.Herds!;
        Assert.True(herds.Animals.Count > 20, herds.Animals.Count + " animals");
        const float moment = 1 / 30f;
        walk.Step(moment);
        List<(float X, float Y, float Angle, float Grazes)> before = herds.Animals.ConvertAll(one => (one.X, one.Y, one.Angle, one.Grazes));
        int grazing = 0, walking = 0;
        for (int step = 0; step < 9_000; step++)
        {
            if (step % 900 == 0) walk.GoTo(range.Nicest);
            if (step % 900 == 450 && herds.Animals[step / 900 * 7 % herds.Animals.Count] is WalkHerds.Animal near) walk.GoTo(near.X + 3, near.Y);
            walk.Step(moment);
            for (int i = 0; i < herds.Animals.Count; i++)
            {
                WalkHerds.Animal one = herds.Animals[i];
                (float x, float y, float angle, float grazes) = before[i];
                before[i] = (one.X, one.Y, one.Angle, one.Grazes);
                float moved = MathF.Sqrt(Square(WalkTraffic.Near(x, one.X, WalkRange.Around) - one.X) + Square(WalkTraffic.Near(y, one.Y, WalkRange.Around) - one.Y));
                Assert.True(moved < 4.2f * moment, $"{WalkAnimals.Looks[one.Look]} {i} ran {moved / moment:0.0} m/s at step {step}");
                Assert.True(MathF.Abs(WalkCrowd.Shortest(one.Angle - angle)) < 1.5f * moment, $"{WalkAnimals.Looks[one.Look]} {i} spun around at step {step}: {angle} {one.Angle}, walks {one.Walks}");
                Assert.InRange(MathF.Abs(one.Grazes - grazes), 0, 0.12f);
                (grazing, walking) = (grazing + (one.Grazes > 0.5f ? 1 : 0), walking + (one.Walks > 0.5f ? 1 : 0));
                if (step % 15 != 0 || one.Ground > 0.1f) continue; // Those in the pen of a barn are kept there.
                float away = range.Away(one.X, one.Y, out WalkRange.Ranch ranch, out float inX, out float inY);
                Assert.True(away < -0.5f && range.InPond(one.X, one.Y) > 1, $"{WalkAnimals.Looks[one.Look]} {i} is outside: {one.X} {one.Y}");
                Assert.False(ranch.HasHouse && inX < WalkTown.Block && inY > ranch.Deep - WalkTown.Block, $"{WalkAnimals.Looks[one.Look]} {i} stands in the yard");
            }
        }
        float all = 9_000f * herds.Animals.Count;
        Assert.InRange(grazing / all, 0.3f, 0.8f);
        Assert.InRange(walking / all, 0.03f, 0.5f);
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
                if (met?.Building.Length == 0) continue; // Only its fence is there.
                Assert.True(met == null, lot.Address + " hidden by " + met?.Building + " " + met?.Number + " seen from " + lot.Number + " block " + lot.Block + "/" + met?.Block + " at " + walk.Player.X + ", " + walk.Player.Y);
                Assert.InRange(MathF.Abs(ground!.Value.X - walk.Player.X) + MathF.Abs(ground.Value.Y - walk.Player.Y), 0, 1.5f);
            }
        }
    }

    private static readonly WalkBikes Bikes = new(File.ReadAllBytes(Path.Combine(Repository(), "app/Unity/Assets/Resources/Art/city-rides.bytes")));
    private static readonly WalkAnimals Animals = new(File.ReadAllBytes(Path.Combine(Repository(), "app/Unity/Assets/Resources/Art/city-animals.bytes")));
    private static readonly WalkPeople People = new(File.ReadAllBytes(Path.Combine(Repository(), "app/Unity/Assets/Resources/Art/city-people.bytes")));

    private static List<Vector3> Places(WalkCrowd.Person one, WalkRide? ride = null)
    {
        var joints = new Matrix4x4[WalkCrowd.Joints];
        WalkCrowd.Pose(one, People.Joints[one.Kind], joints, ride);
        float[] all = People.Far[one.Kind].Corners;
        var places = new List<Vector3>();
        for (int at = 0; at < all.Length; at += WalkPeople.Numbers)
        {
            var place = new Vector3(all[at], all[at + 1], all[at + 2]);
            int both = (int)all[at + 10];
            places.Add(Vector3.Lerp(Vector3.Transform(place, joints[both / 16]), Vector3.Transform(place, joints[both % 16]), all[at + 7]));
        }
        return places;
    }

    [Theory]
    [MemberData(nameof(BikeKinds))]
    public void Hands_are_on_the_handlebar_and_feet_on_the_pegs(WalkRideKind which)
    {
        var ride = new WalkRide("a", which, 0) { X = 0, Y = 0, Angle = MathF.PI / 2 };
        WalkBike bike = ride.Bike;
        for (int kind = 0; kind < WalkPeople.Kinds; kind++)
        {
            var joints = new Matrix4x4[WalkCrowd.Joints];
            Vector3[] rest = People.Joints[kind];
            WalkCrowd.Pose(new WalkCrowd.Person { Kind = kind }, rest, joints, ride);
            for (int side = 0; side < 2; side++)
            {
                int way = side * 2 - 1, upper = side * 4 + (int)WalkJoint.LeftUpper, foot = side + (int)WalkJoint.LeftFoot;
                Vector3 wrist = Vector3.Transform(rest[upper + 1] + Vector3.Normalize(rest[upper + 1] - rest[upper]) * 0.25f, joints[upper + 1]), ankle = Vector3.Transform(rest[foot], joints[foot]);
                Assert.InRange(Vector3.Distance(wrist, new Vector3(bike.Side + way * (bike.GripAside - 0.07f), bike.GripHigh + 0.02f, bike.GripAhead - 0.11f)), 0, 0.03f);
                Assert.InRange(Vector3.Distance(ankle, new Vector3(bike.Side + way * bike.PegAside, bike.PegHigh + 0.11f, bike.PegAhead - 0.06f)), 0, 0.03f);
            }
        }
    }

    [Fact]
    public void Feet_stay_on_the_ground_and_do_not_slide()
    {
        foreach (float pace in new[] { 0.6f, 1.3f, 2.2f })
        {
            var one = new WalkCrowd.Person { Pace = pace };
            var joints = new Matrix4x4[WalkCrowd.Joints];
            Vector3[] rest = People.Joints[0];
            var before = new Vector3[4];
            float slid = 0, low = 9, high = -9;
            for (int i = 0; i < 300; i++)
            {
                WalkCrowd.Step(one, 0.01f);
                one.X += pace * 0.01f;
                WalkCrowd.Pose(one, rest, joints);
                float best = 9;
                int which = 0;
                var now = new Vector3[4];
                for (int k = 0; k < 4; k++)
                {
                    int foot = (int)WalkJoint.LeftFoot + k / 2;
                    now[k] = Vector3.Transform(new Vector3(rest[foot].X, 0, rest[foot].Z + (k % 2 == 0 ? -0.055f : 0.115f)), joints[foot]);
                    if (now[k].Y < best) (best, which) = (now[k].Y, k);
                }
                Assert.InRange(best, 0.165f, 0.2f);
                if (i > 0) slid += now[which].X - before[which].X;
                float hips = Vector3.Transform(rest[(int)WalkJoint.Hips], joints[(int)WalkJoint.Hips]).Y;
                (low, high) = (MathF.Min(low, hips), MathF.Max(high, hips));
                before = now;
            }
            Assert.InRange(slid / (pace * 3), -0.15f, 0.15f);
            Assert.InRange(high - low, 0, 0.04f + 0.025f * pace); // Somebody in a hurry goes up and down more.
        }
    }

    [Fact]
    public void A_person_stands_on_the_sidewalk_and_looks_ahead()
    {
        for (int kind = 0; kind < WalkPeople.Kinds; kind++)
        {
            var one = new WalkCrowd.Person { X = 5, Y = 7, Angle = MathF.PI / 2, Kind = kind };
            List<Vector3> places = Places(one);
            Assert.InRange(places.Min(place => place.Y), 0.15f, 0.2f);
            Assert.InRange(places.Max(place => place.Y), 1.85f, 2.1f);
            Assert.InRange(places.Max(place => place.X) - places.Min(place => place.X), 0.4f, 0.8f); // The arms hang down.
            Vector3 nose = places.Where(place => place.Y is > 1.75f and < 1.9f && MathF.Abs(place.X - 5) < 0.02f).OrderBy(place => -place.Z).First();
            Assert.InRange(nose.Z, 7.08f, 7.2f);
        }
        foreach (WalkShape any in new[] { WalkShapes.Car(0, true), WalkShapes.Car(1, false), WalkShapes.Car(2, true), WalkShapes.Trunk(), WalkShapes.Crown(0) })
        {
            Assert.All(any.Normals, normal => Assert.InRange(normal.Length(), 0.99f, 1.01f));
            Assert.All(any.Triangles, corner => Assert.InRange(corner, 0, any.Places.Count - 1));
        }
    }

    [Fact]
    public void There_is_less_sky_between_buildings_than_on_a_crossing()
    {
        foreach (TownView view in Some)
        {
            var town = new WalkTown(view, Models);
            WalkAir air = town.Air;
            Assert.Equal(4 * air.Wide * air.Deep, air.Dots.Length);
            float[] open = Enumerable.Range(0, air.Wide * air.Deep).Select(i => air.Dots[4 * i] / 255f).ToArray();
            Assert.True(open.Min() < open.Max() - 0.15f);
            Assert.True(open.Average() > 0.2f);
            Assert.Contains(Enumerable.Range(0, air.Wide * air.Deep), i => air.Dots[4 * i + 1] > 20);
        }
    }

    private static IEnumerable<TownView> Some => new[] { 0, 5, 60, 112, FirstRange(LandLook.Green), FirstRange(LandLook.Dry) }.Select(number => Towns[number]);

    private static List<WalkRide> Owned() => new List<WalkRide> { new WalkRide("a", WalkRideKind.Supercar, 0xb3401a), new WalkRide("b", WalkRideKind.Motorcycle, 0x1d3a5f), new WalkRide("c", WalkRideKind.Sedan, 0x1d3a5f), new WalkRide("d", WalkRideKind.Classic, 0x8c1220), new WalkRide("e", WalkRideKind.Sports, 0x1d5fae) };

    [Fact]
    public void What_the_player_owns_stands_at_the_side_of_the_road()
    {
        foreach (TownView town in Some)
        {
            var walk = new Walk(new WalkTown(town, Models));
            walk.Bring(Owned());
            Assert.Equal(5, walk.Rides.Count);
            foreach (WalkRide ride in walk.Rides)
            {
                Assert.InRange(MathF.Abs(ride.X - walk.Player.X) + MathF.Abs(ride.Y - walk.Player.Y), 2, 70);
                Assert.True(ride.Fits(ride.X, ride.Y, ride.Angle, walk.Town, walk.Traffic));
            }
            Assert.False(walk.Rides[0].Covers(walk.Player.X, walk.Player.Y, 0.3f));
        }
    }

    /// <summary>Whoever pushes ahead but steers badly is never stuck for long: it backs up and drives around what is in the way.</summary>
    [Fact]
    public void Nobody_gets_stuck_while_driving()
    {
        for (uint seed = 1; seed <= 24; seed++)
        {
            var walk = new Walk(new WalkTown(Some.ElementAt((int)seed % 4), Models));
            walk.Bring(Owned());
            WalkRide ride = walk.Rides[(int)seed % 2];
            walk.GetIn(ride);
            for (int i = 0; i < 3000 && walk.Riding == null; i++) walk.Step(1 / 30f);
            var luck = new WalkLuck(seed);
            float since = 0, longest = 0;
            for (int i = 0; i < 30 * 60; i++)
            {
                if (i % 45 == 0)
                {
                    float turn = (luck.Next() - 0.5f) * 1.4f;
                    (walk.PushRight, walk.PushAhead) = (MathF.Sin(turn), MathF.Cos(turn));
                }
                walk.Step(1 / 30f);
                since = MathF.Abs(ride.Speed) < 0.3f ? since + 1 / 30f : 0;
                longest = MathF.Max(longest, since);
            }
            Assert.True(longest < 8, ride.Kind + " " + seed + " stood for " + longest + " s");
        }
    }

    /// <summary>Drives one thing after another and leaves each where it is, often in the middle of the road. The next one can still be reached.</summary>
    [Fact]
    public void Whoever_gets_out_anywhere_still_gets_to_the_next_one()
    {
        var missed = new List<string>();
        for (uint seed = 1; seed <= 24; seed++)
        {
            var walk = new Walk(new WalkTown(Some.ElementAt((int)seed % 4), Models));
            walk.Bring(Owned());
            var luck = new WalkLuck(seed);
            for (int turn = 0; turn < 10; turn++)
            {
                WalkRide ride = walk.Rides[turn % 5];
                float far = MathF.Abs(ride.X - walk.Player.X) + MathF.Abs(ride.Y - walk.Player.Y);
                walk.GetIn(ride);
                int steps = 0;
                while (walk.Riding == null && walk.GoingTo != null && steps++ < 30 * 240) walk.Step(1 / 30f);
                if (walk.Riding != ride) missed.Add($"seed {seed} turn {turn}: {ride.Kind} {far} m away, gave up after {steps / 30} s, now {MathF.Abs(ride.X - walk.Player.X) + MathF.Abs(ride.Y - walk.Player.Y)} m; me {walk.Player.X} {walk.Player.Y} it {ride.X} {ride.Y} {ride.Angle}");
                if (walk.Riding != ride) continue;
                for (int i = 0; i < 30 * 10; i++)
                {
                    if (i % 45 == 0) (walk.PushRight, walk.PushAhead) = ((luck.Next() - 0.5f) * 1.2f, 0.9f);
                    walk.Step(1 / 30f);
                }
                (walk.PushRight, walk.PushAhead) = (0, 0);
                walk.GetOut();
                for (int i = 0; i < 120 && walk.Riding != null; i++) walk.Step(1 / 30f);
            }
        }
        Assert.True(missed.Count == 0, missed.Count + " of 240\n" + string.Join("\n", missed));
    }

    /// <summary>Nothing stands where cars drive, and what the player owns is not parked in their way.</summary>
    [Fact]
    public void Lanes_are_free()
    {
        foreach (TownView quote in Some.Where(town => town.Quote.Range == null)) // Nobody drives on ranch land but the player.
        {
            var town = new WalkTown(quote, Models);
            var walk = new Walk(town);
            walk.Bring(Owned());
            for (int street = 0; street < 7; street++)
            {
                foreach (bool north in new[] { true, false })
                {
                    for (float along = 0; along < 7 * WalkTown.Pitch; along += 0.25f)
                    {
                        foreach (float side in new[] { -1.05f, 0, 1.05f })
                        {
                            float lane = street * WalkTown.Pitch + WalkTown.Block + WalkTraffic.LaneOf(north) + side;
                            (float x, float y) = north ? (lane, along) : (along, lane);
                            Assert.False(town.IsSolid(x, y), quote.Quote.Name + (north ? " north " : " east ") + x + ", " + y);
                            foreach (WalkRide ride in walk.Rides) Assert.False(ride.Covers(x, y), ride.Kind + " stands in the lane");
                        }
                    }
                }
            }
        }
    }

    /// <summary>The thumb straight up is enough to leave the curb, get past the cars that are parked there, and drive on.</summary>
    [Fact]
    public void Who_drives_straight_ahead_gets_away_from_the_curb()
    {
        foreach (TownView town in Some)
        {
            for (int which = 0; which < 5; which++)
            {
                var walk = new Walk(new WalkTown(town, Models));
                walk.Bring(Owned());
                WalkRide ride = walk.Rides[which];
                walk.GetIn(ride);
                for (int i = 0; i < 3000 && walk.Riding == null; i++) walk.Step(1 / 30f);
                (float x, float y) = (ride.X, ride.Y);
                walk.PushAhead = 1;
                for (int i = 0; i < 30 * 40; i++) walk.Step(1 / 30f);
                Assert.True(MathF.Abs(ride.X - x) + MathF.Abs(ride.Y - y) > 60, ride.Kind + " in " + town.Quote.Name + " got " + (MathF.Abs(ride.X - x) + MathF.Abs(ride.Y - y)) + " m");
            }
        }
    }

    /// <summary>A driver who pushes the thumb around without a plan. Nothing is ever hit, and the view never jumps or turns fast.</summary>
    [Theory]
    [InlineData(WalkSight.Behind, 0)]
    [InlineData(WalkSight.Eyes, 1)]
    [InlineData(WalkSight.Above, 0)]
    public void Driving_hits_nothing_and_the_view_stays_calm(WalkSight sight, int which)
    {
        foreach (TownView town in Some)
        {
            var walk = new Walk(new WalkTown(town, Models));
            walk.Bring(Owned());
            WalkRide ride = walk.Rides[which];
            walk.See(sight);
            walk.GetIn(ride);
            for (int i = 0; i < 3000 && walk.Riding == null; i++) walk.Step(1 / 30f);
            Assert.Same(ride, walk.Riding);
            var luck = new WalkLuck(9);
            WalkCamera before = walk.Camera(0.5f);
            float driven = 0, fastest = 0;
            for (int i = 0; i < 30 * 40; i++)
            {
                if (i % 45 == 0)
                {
                    float turn = (luck.Next() - 0.5f) * 1.4f;
                    (walk.PushRight, walk.PushAhead) = luck.Next() < 0.25f ? (0, -1) : sight == WalkSight.Above ? (MathF.Cos(luck.Next() * 6), MathF.Sin(luck.Next() * 6)) : (MathF.Sin(turn), MathF.Cos(turn));
                }
                (float x, float y) = (ride.X, ride.Y);
                walk.Step(1 / 30f);
                driven += MathF.Sqrt((ride.X - x) * (ride.X - x) + (ride.Y - y) * (ride.Y - y));
                fastest = MathF.Max(fastest, ride.Speed);
                Assert.True(walk.Town.IsRoad(ride.X, ride.Y, 0.5f));
                Assert.False(walk.Town.IsSolid(ride.X, ride.Y));
                if (ride.Speed > 0.5f) Assert.All(walk.Crowd.People, one => Assert.False(ride.Covers(one.X, one.Y)));
                WalkCamera now = walk.Camera(0.5f);
                Assert.InRange(MathF.Abs(WalkCrowd.Shortest(now.Angle - before.Angle)) * 30, 0, 0.75f);
                Assert.InRange(MathF.Sqrt((now.X - before.X) * (now.X - before.X) + (now.Y - before.Y) * (now.Y - before.Y)) * 30, 0, 26);
                before = now;
            }
            Assert.True(driven > 40, sight + " drove " + driven + " m");
            Assert.InRange(fastest, 4, WalkRide.Fastest);

            // Getting out brakes first and ends on free ground next to it.
            (walk.PushRight, walk.PushAhead) = (0, 0);
            walk.GetOut();
            for (int i = 0; i < 120 && walk.Riding != null; i++) walk.Step(1 / 30f);
            Assert.Null(walk.Riding);
            Assert.Equal(0, ride.Speed);
            Assert.InRange(MathF.Sqrt((ride.X - walk.Player.X) * (ride.X - walk.Player.X) + (ride.Y - walk.Player.Y) * (ride.Y - walk.Player.Y)), 0.6f, 5);
            Assert.False(walk.Town.IsSolid(walk.Player.X, walk.Player.Y));
        }
    }

    [Fact]
    public void Nobody_walks_or_parks_in_a_car_that_is_parked()
    {
        foreach (TownView town in Towns)
        {
            var streets = new WalkTown(town, Models);
            int cars = 0;
            for (int column = 0; column < streets.Columns; column++) for (int row = 0; row < streets.Rows; row++) foreach (WalkThing thing in streets.Things(column, row)) foreach (WalkCar car in thing.Cars)
            {
                cars++;
                Assert.True(streets.IsSolid(column * WalkTown.Pitch + car.X, row * WalkTown.Pitch + car.Y), $"{column} {row}: {car.X} {car.Y}");
            }
            Assert.True(cars > 20 || town.Quote.Range != null, cars + " cars");
        }
    }

    [Fact]
    public void Every_city_has_its_dealers_on_one_block_and_nobody_walks_through_their_windows()
    {
        foreach (IGrouping<int, TownView> city in Towns.GroupBy(town => town.Quote.City))
        {
            TownView town = Assert.Single(city, one => one.Dealers.Count > 0);
            Assert.Equal(new[] { "bikedealer", "jeweler", "cardealer" }, town.Dealers.Select(lot => lot.Dealer));
            int block = Assert.Single(town.Dealers.Select(lot => lot.Block).Distinct());
            Assert.DoesNotContain(WalkTown.All(town), lot => lot.Dealer.Length == 0 && lot.Block == block);
            Assert.Equal(WalkTown.All(town).Count(), WalkTown.All(town).Select(lot => lot.Number).Distinct().Count());
            var streets = new WalkTown(town, Models);
            foreach (LotQuote lot in town.Dealers)
            {
                WalkThing thing = streets.Things(block % streets.Columns, LotMaker.Side - 1 - block / streets.Columns).Single(one => one.Lot == lot);
                Assert.Equal(lot.Dealer == "jeweler" ? 0 : 4, thing.Shown.Length);
                Assert.All(thing.Shown, ride => Assert.True(ride.X > thing.X + 1 && ride.X < thing.X + thing.Wide - 1 && ride.Y > thing.Y + 1 && ride.Y < thing.Y + thing.Deep - 1));
                for (float x = 2; x < thing.Wide - 2; x += 0.1f)
                {
                    bool stops = false;
                    for (float y = 0; y < 7 && !stops; y += 0.1f) stops = thing.Model.IsSolid(x, y);
                    Assert.True(stops, $"{lot.Address} at {x}");
                }
            }
        }
    }

    [Fact]
    public void A_tap_finds_what_the_player_owns()
    {
        var walk = new Walk(new WalkTown(Towns[0], Models));
        walk.Bring(Owned());
        walk.See(WalkSight.Above);
        WalkRide ride = walk.Rides[0];
        Assert.True(walk.Camera(0.5f).Shows(ride.X, ride.Y, 0.5f, 0.5f, out float across, out float down));
        Assert.Same(ride, walk.RideAt(across, down, 0.5f));
        Assert.Null(walk.RideAt(0.5f, 0.02f, 0.5f));
        foreach (WalkRideKind kind in Enum.GetValues<WalkRideKind>())
        {
            WalkShape shape = kind == WalkRideKind.Motorcycle ? WalkShapes.Ride() : Bikes[kind];
            var one = new WalkRide("", kind, 0);
            Assert.All(shape.Normals, normal => Assert.InRange(normal.Length(), 0.99f, 1.01f));
            Assert.InRange(shape.Places.Max(place => MathF.Abs(place.Z)), one.LongHalf - 0.25f, one.LongHalf + 0.1f);
            if (kind > WalkRideKind.Motorcycle && one.IsBike) Assert.InRange(shape.Places.Max(place => MathF.Abs(place.X)), one.WideHalf - 0.01f, one.WideHalf + 0.01f);
            Assert.InRange(shape.Places.Min(place => place.Y), -0.06f, 0.07f);
            Assert.InRange(shape.Places.Count, 500, one.IsBike ? 9000 : 11_000);
        }
    }

    [Theory]
    [MemberData(nameof(Trades))]
    public void Every_corner_of_a_shop_or_an_office_can_be_reached(WalkTrade trade, int kind)
    {
        for (int seed = 1; seed <= 6; seed++) CanReach(new WalkHomePlan(kind, 0, seed, trade != WalkTrade.Office, trade), $"{trade}, {kind}, seed {seed}: ");
    }

    public static TheoryData<WalkTrade, int> Trades
    {
        get
        {
            var data = new TheoryData<WalkTrade, int>();
            foreach (WalkTrade trade in Enum.GetValues<WalkTrade>()) for (int kind = 0; kind < 3; kind++) if (trade != WalkTrade.Home && trade != WalkTrade.Casino) data.Add(trade, kind);
            return data;
        }
    }

    public static TheoryData<WalkRideKind> BikeKinds
    {
        get
        {
            var data = new TheoryData<WalkRideKind>();
            foreach (WalkRideKind kind in Enum.GetValues<WalkRideKind>()) if (new WalkRide("", kind, 0).IsOpen) data.Add(kind);
            return data;
        }
    }

    public static TheoryData<int, int, bool> Homes
    {
        get
        {
            var data = new TheoryData<int, int, bool>();
            for (int kind = 0; kind < 3; kind++) for (int beds = 0; beds <= 5; beds++) foreach (bool isHouse in new[] { false, true }) if (beds > 0 || !isHouse) data.Add(kind, beds, isHouse);
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Homes))]
    public void Every_room_of_a_home_can_be_reached(int kind, int beds, bool isHouse)
    {
        for (int seed = 1; seed <= 6; seed++) CanReach(new WalkHomePlan(kind, beds, seed, isHouse), $"{kind}, {beds} beds, house {isHouse}, seed {seed}: ");
    }

    private static void CanReach(WalkHomePlan plan, string about)
    {
        var home = new WalkHome(plan);
        Assert.Equal(0, home.Shape.Triangles.Count % 3);
        Assert.All(home.Shape.Normals, normal => Assert.InRange(normal.Length(), .99f, 1.01f));
        foreach (Vector3 place in home.Shape.Places)
        {
            Assert.InRange(place.X, -.4f, home.Wide + .4f);
            Assert.InRange(place.Y, -.21f, home.High + .01f);
            Assert.InRange(place.Z, -.4f, home.Deep + .4f);
        }
        foreach (bool back in new[] { false, true })
        {
            var lot = new LotQuote { Corner = back ? 0 : 2, Size = home.Wide < 14 ? 1 : 4 };
            var inside = new WalkInside(home, null!, lot, 100, 200, .5f);
            (float x, float y, _) = inside.Start;
            Assert.True(inside.IsFree(x, y), about + "the start is taken");
            foreach (WalkHome.Room room in home.Rooms)
            {
                (float toX, float toY) = inside.Out(room.Middle.X, room.Middle.Z);
                List<(float X, float Y)> way = inside.Find(x, y, toX, toY);
                (float X, float Y) end = way.Count > 0 ? way[^1] : (x, y);
                (float inX, float inZ) = inside.Into(end.X, end.Y);
                Assert.True(inX > room.Left - .1f && inX < room.Right + .1f && inZ > room.Near - .1f && inZ < room.Far + .1f, about + "no way to the " + room.Name + ", only to " + inX + ", " + inZ + "\n" + PlanOf(home, inside));
            }
            if (plan.Trade == WalkTrade.Home) continue;

            // Nearly every free place can be reached, but for the one behind a counter. Nobody stands in a table.
            const float step = .15f;
            var open = new Queue<(int, int)>();
            var seen = new HashSet<(int, int)>();
            bool Free(int i, int k) => inside.Out(i * step, k * step) is var (atX, atY) && inside.IsFree(atX, atY);
            int free = 0;
            for (int i = 0; i * step < home.Wide; i++) for (int k = 0; k * step < home.Deep; k++) if (Free(i, k)) free++;
            open.Enqueue(((int)(home.StartX / step), (int)(home.StartZ / step)));
            while (open.Count > 0)
            {
                (int i, int k) = open.Dequeue();
                if (i < 0 || k < 0 || !Free(i, k) || !seen.Add((i, k))) continue;
                foreach ((int a, int b) in new[] { (i + 1, k), (i - 1, k), (i, k + 1), (i, k - 1) }) open.Enqueue((a, b));
            }
            Assert.True(seen.Count > free * .8f, about + seen.Count + " of " + free + "\n" + PlanOf(home, inside));
            Assert.NotEmpty(home.People);
            foreach ((float atX, float atZ) in home.People.Where(one => one.Hands == 0).Select(one => (one.X, one.Z))) Assert.Equal(1, home.Blocks.Count(block => block.Stops && atX > block.Low.X - .12f && atX < block.High.X + .12f && atZ > block.Low.Z - .12f && atZ < block.High.Z + .12f));
        }
    }

    public static TheoryData<WalkHouse> Houses
    {
        get
        {
            var data = new TheoryData<WalkHouse>();
            foreach (WalkHouse house in Enum.GetValues<WalkHouse>()) if (house != WalkHouse.None) data.Add(house);
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Houses))]
    public void In_every_casino_one_can_walk_up_to_every_game(WalkHouse house)
    {
        CanReach(new WalkHomePlan(house, "Nine Lanterns & Co.", 5), house + ": ");
        var home = new WalkHome(new WalkHomePlan(house, "Nine Lanterns & Co.", 5));
        foreach (CasinoGame game in new[] { CasinoGame.Blackjack, CasinoGame.Roulette, CasinoGame.Slots, CasinoGame.Holdem }) Assert.Contains(home.Tables, one => one.Game == game);
        var walk = new Walk(new WalkTown(Towns[0], Models));
        LotQuote lot = Towns[0].Lots.First(one => one.Building.Length > 0);
        walk.GoIn(new WalkInside(home, null!, lot, 100, 200, .5f));
        walk.Step(.03f);
        Assert.Null(walk.Table);
        foreach (WalkTable table in home.Tables)
        {
            walk.GoTo(table);
            for (int i = 0; i < 1500; i++) walk.Step(.03f);
            (float x, float z) = walk.Inside!.Into(walk.Player.X, walk.Player.Y);
            (float atX, float atZ) = table.Nearest(x, z);
            Assert.True(table.Game == walk.Table?.Game, $"{house} {table.Game} {table.Low} {table.High}: stands at {x:0.00} {z:0.00}, {walk.Table?.Game}");

            // Once there, the player looks at it, and a tap in front of them means it too.
            Assert.InRange(MathF.Sqrt((atX - x) * (atX - x) + (atZ - z) * (atZ - z)), 0, 1.2f);
            walk.See(WalkSight.Eyes);
            for (int i = 0; i < 60; i++) walk.Step(.03f);
            WalkCamera eyes = walk.Camera(.7f);
            Assert.True(Enumerable.Range(10, 10).Any(down => walk.TableAt(.5f, down / 20f, .7f)?.Game == table.Game), $"{house} {table.Game} {table.Low} {table.High}: stands at {x:0.00} {z:0.00}, looks {eyes.Angle:0.00} down {eyes.Tilt:0.00}");
        }
        walk.GoOut();
        walk.Step(.03f);
        Assert.Null(walk.Table);
    }

    /// <summary>What is free, seen from above, with the street at the bottom.</summary>
    private static string PlanOf(WalkHome home, WalkInside inside)
    {
        var text = new System.Text.StringBuilder();
        for (float z = home.Deep; z >= 0; z -= .3f)
        {
            for (float x = 0; x <= home.Wide; x += .15f) text.Append(inside.Out(x, z) is var (atX, atY) && inside.IsFree(atX, atY) ? '.' : '#');
            text.Append('\n');
        }
        return text.ToString();
    }

    [Fact]
    public void One_can_go_inside_and_out_again()
    {
        TownView town = Towns[0];
        var walk = new Walk(new WalkTown(town, Models));
        List<LotQuote> homes = town.Lots.FindAll(WalkHomePlan.Has);
        Assert.NotEmpty(homes);
        foreach (LotQuote lot in homes.Take(6))
        {
            var home = new WalkHome(WalkHomePlan.Of(lot));
            var glow = new WalkGlow(home);
            Assert.Contains(glow.Light.Where((_, i) => i % 4 < 3), light => light > 60);
            var inside = new WalkInside(home, glow, lot, walk);
            (float left, float near) = walk.PlaceOf(lot);
            Assert.InRange(inside.West, left, left + WalkTown.Block);
            walk.GoIn(inside);
            Assert.Same(inside, walk.Inside);
            var luck = new WalkLuck((uint)lot.Number);
            for (int i = 0; i < 900; i++)
            {
                if (i % 40 == 0) (walk.PushAhead, walk.PushRight) = (luck.Next() * 2 - 1, luck.Next() * 2 - 1);
                walk.Step(1 / 30f);
                Assert.True(inside.IsFree(walk.Player.X, walk.Player.Y), lot.Address + ": walked into something");
                foreach (WalkSight sight in new[] { WalkSight.Behind, WalkSight.Eyes })
                {
                    walk.See(sight);
                    WalkCamera camera = walk.Camera(.5f);
                    (float x, float z) = inside.Into(camera.X, camera.Y);
                    Assert.True(x > 0 && z > 0 && x < home.Wide && z < home.Deep && camera.Z < inside.Z + home.High, lot.Address + ": sees through a wall from " + x + ", " + z);
                }
            }
            (walk.PushAhead, walk.PushRight) = (0, 0);
            walk.GoOut();
            Assert.Null(walk.Inside);
            (float outX, float outY, _) = WalkTown.InFrontOf(lot);
            (float startX, float startY) = WalkTown.PlaceOf(lot);
            Assert.InRange(MathF.Abs(walk.Player.X - (left + outX - startX)), 0, 3);
            Assert.InRange(MathF.Abs(walk.Player.Y - (near + outY - startY)), 0, WalkTown.Street);
        }
    }
}
