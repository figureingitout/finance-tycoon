using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Casinos as buildings on the map: where they stand, how they go up, and what a tap does.</summary>
public sealed class CasinoMapTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-casinos-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private static MapSettings Map => TestPack.Modern.Settings.Map!;
    private static string CityOf(int neighborhood) => Map.Cities[Map.Neighborhoods[neighborhood].City].Id;
    private static Money Dollars(long amount) => Money.FromUnits(amount);

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);

    private static void Ok(GameWorld world, Command command)
    {
        CommandResult result = Do(world, command);
        Assert.True(result.Accepted, command.Kind + ": " + result.Message);
    }

    private static GameWorld Rich(ulong seed = 6) => TestPack.NewBusinessWorld(seed, new RunRules { Surprises = false, StartingCash = Dollars(1_000_000_000_000) });

    private static Firm Build(GameWorld world, string kind, string region, string city = "", string name = "Own Luck", int times = 4)
    {
        (Money site, Money papers, Money reserve) = world.Firms.StartCosts(world.Firms.Settings.Find(kind)!);
        Ok(world, new FoundFirm(kind, region, name, (site + papers + reserve) * Fix.FromInt(times), 0, city: city));
        Firm firm = world.Firms.OwnersFirms(world.Player).Last();
        Ok(world, new SetFirmBoss(firm.Number, 2, 0));
        return firm;
    }

    private static string RegionOf(string city) => TestPack.Modern.Settings.Goods!.Settings.Regions[Map.Cities.First(item => item.Id == city).Region].Id;

    /// <summary>No two casinos share a block, and none stands where somebody has a lot.</summary>
    private static void OnlyOnParks(GameWorld world)
    {
        var used = new HashSet<(int, int)>();
        IEnumerable<(int, int)> all = world.Settings.Casinos!.Places.Select(place => world.GroundOf(place)!.Value).Concat(world.Grounds.Select(ground => (ground.Neighborhood, ground.Block)));
        foreach ((int town, int block) in all)
        {
            Assert.True(used.Add((town, block)), "Two casinos in one block.");
            Assert.InRange(block, 0, LotMaker.Blocks - 1);
            Assert.DoesNotContain(world.Estate.Lots.In(town), lot => lot.Block == block);
        }
    }

    [Fact]
    public void The_three_casinos_stand_on_parks_of_their_cities_in_every_game()
    {
        string[] cities = { "neonmere", "bayoumere", "new_yarrow" };
        for (ulong seed = 1; seed <= 40; seed++)
        {
            GameWorld world = TestPack.NewBusinessWorld(seed);
            Assert.Equal(cities, world.Settings.Casinos!.Places.Select(place => CityOf(world.GroundOf(place)!.Value.Neighborhood)));
            OnlyOnParks(world);
        }
    }

    [Fact]
    public async Task An_own_casino_goes_up_in_the_chosen_city_and_opens_there()
    {
        var game = new LocalGameService(6, TestPack.Modern, new RunRules { Surprises = false, StartingCash = Dollars(1_000_000_000_000) });
        GameWorld world = game.World;
        Assert.False(Do(world, new FoundFirm("casino", "north", "Nowhere", Dollars(1_000_000_000), 0, city: "atlantis")).Accepted);
        Assert.False(Do(world, new FoundFirm("casino", "north", "Too far", Dollars(1_000_000_000), 0, city: "neonmere")).Accepted);
        Assert.Empty(world.Grounds);

        Firm firm = Build(world, "casino", RegionOf("neonmere"), "neonmere");
        CasinoGround ground = Assert.Single(world.Grounds);
        Assert.Equal(("neonmere", firm.Number, "casino", firm.Opening[0]), (CityOf(ground.Neighborhood), ground.Firm, ground.Kind, ground.Opens));
        OnlyOnParks(world);

        async Task<LotQuote> Look() => (await game.GetTownAsync(ground.Neighborhood))!.Casinos.Single(lot => lot.Mine);
        LotQuote lot = await Look();
        Assert.Equal((Fix.Zero, "OWN LUCK"), (lot.Works, lot.Sign));
        Assert.Equal("site0-4", CityMap.PictureOf(lot));
        var pictures = new List<string>();
        while (firm.Sites == 0)
        {
            string picture = CityMap.PictureOf(await Look());
            if (pictures.Count == 0 || pictures[^1] != picture) pictures.Add(picture);
            game.Pass(24);
        }
        Assert.Equal(new[] { "site0-4", "site1-4" }, pictures);
        lot = await Look();
        Assert.Equal(("casino_casino-0", "own-" + firm.Number), (CityMap.PictureOf(lot), lot.Casino));
        Assert.Equal(lot.Number, (await game.GetCasinosAsync()).Places.Single(place => place.Firm == firm.Number).Lot);

        // The second one goes to another city of the region.
        Ok(world, new OpenFirmSites(firm.Number, 1));
        game.Pass(24);
        Assert.Equal(2, world.Grounds.Select(item => CityOf(item.Neighborhood)).Distinct().Count());
        Assert.Equal(2, (await game.GetFirmAsync(firm.Number))!.Grounds.Count);
        OnlyOnParks(world);
    }

    [Fact]
    public async Task Casinos_stand_at_home_only()
    {
        var game = new LocalGameService(6, TestPack.Modern, new RunRules { Surprises = false, StartingCash = Dollars(1_000_000_000_000) });
        GameWorld world = game.World;
        Assert.All(new[] { ("north", "munich"), ("DEU", "munich"), ("DEU", "") }, at => Assert.False(Do(world, new FoundFirm("casino", at.Item1, "Glück", Dollars(1_000_000_000), 0, city: at.Item2)).Accepted));
        StartFirmView starts = await game.GetStartsAsync();
        Assert.Equal(Map.HomeCities, starts.Cities.Count);
        Assert.All(starts.Cities, city => Assert.True(Map.IsHomeCity(city.Id)));
        Assert.DoesNotContain((await game.GetStartsAsync("DEU")).Kinds, kind => kind.HasCity);

        // A chain that fills its whole region never goes on in another country.
        Firm firm = Build(world, "card_room", "west", times: 400);
        TestPack.Run(world, firm.Kind.DaysToOpen + 1);
        for (int i = 0; i < 5; i++)
        {
            Ok(world, new OpenFirmSites(firm.Number, Math.Max(1, firm.Sites)));
            TestPack.Run(world, firm.Kind.DaysToOpen + 1);
        }
        Assert.All(world.Grounds, ground => Assert.True(ground.Neighborhood < Map.HomeNeighborhoods));
        OnlyOnParks(world);
    }

    [Fact]
    public void A_sold_casino_stays_and_a_closed_one_becomes_a_park_again()
    {
        GameWorld world = Rich();
        Firm sold = Build(world, "card_room", RegionOf("bayoumere"), "bayoumere", "River Room"), closed = Build(world, "card_room", RegionOf("bayoumere"), "bayoumere", "Other Room");
        OnlyOnParks(world);
        TestPack.Run(world, sold.Kind.DaysToOpen + 2);
        Ok(world, new RenameFirm(sold.Number, "Delta Room"));
        Ok(world, new SellFirm(sold.Number));
        Ok(world, new CloseFirm(closed.Number));
        TestPack.Run(world, 40);
        CasinoGround left = Assert.Single(world.Grounds);
        Assert.Equal((0, "Delta Room"), (left.Firm, left.Name));
        OnlyOnParks(world);
    }

    [Fact]
    public void The_map_finds_room_for_as_many_casinos_as_it_shows()
    {
        GameWorld world = Rich();
        Firm firm = Build(world, "card_room", "north", times: 400);
        TestPack.Run(world, firm.Kind.DaysToOpen + 1);
        for (int i = 0; i < 12; i++)
        {
            if (!Do(world, new OpenFirmSites(firm.Number, Math.Max(2, firm.Sites))).Accepted) break;
            TestPack.Run(world, firm.Kind.DaysToOpen + 1);
        }
        int sites = firm.Sites + firm.Opening.Count;
        Assert.True(sites > 10, sites + " places");
        Assert.Equal(Math.Min(sites, GameWorld.MostGrounds), world.Grounds.Count);
        OnlyOnParks(world);
        while (firm.Sites > 3) Ok(world, new CloseFirmSite(firm.Number));
        TestPack.Run(world, 1);
        Assert.Equal(firm.Sites + firm.Opening.Count, world.Grounds.Count);
    }

    [Fact]
    public void A_save_keeps_every_casino_where_it_stands()
    {
        var game = new LocalGameService(6, TestPack.Modern, new RunRules { Surprises = false, StartingCash = Dollars(1_000_000_000_000) });
        Build(game.World, "casino", RegionOf("new_yarrow"), "new_yarrow");
        game.Pass(24 * 30);
        LocalGameService again = LocalGameService.Open(SaveFile.FromBytes(game.Save("own", 1).ToBytes()), TestPack.Modern);
        Assert.Equal(game.World.StateHash(), again.World.StateHash());
        Assert.Equal(Places(game.World), Places(again.World));
        game.Pass(24 * 40);
        again.Pass(24 * 40);
        Assert.Equal(game.World.StateHash(), again.World.StateHash());
    }

    private static List<(int, int)> Places(GameWorld world) => world.Settings.Casinos!.Places.Select(place => world.GroundOf(place)!.Value).Concat(world.Grounds.Select(ground => (ground.Neighborhood, ground.Block))).ToList();

    [Fact]
    public void Old_saves_open_with_every_casino_in_place_and_no_lot_touched()
    {
        foreach (string file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "golden", "saves")))
        {
            GameWorld world = LocalGameService.Open(SaveFile.FromBytes(File.ReadAllBytes(file)), TestPack.Modern).World;
            OnlyOnParks(world);
            List<Firm> mine = world.Firms.Firms.Where(firm => firm.Owner != null && firm.Kind.IsCasino).ToList();
            Assert.Equal(mine.Sum(firm => firm.Sites + firm.Opening.Count), world.Grounds.Count);
            if (file.Contains("format-36")) Assert.NotEmpty(world.Grounds);
        }
    }

    [Fact]
    public async Task The_map_shows_casinos_and_a_tap_opens_them()
    {
        var game = new LocalGameService(3, TestPack.Modern);
        foreach (CasinoPlace place in game.World.Settings.Casinos!.Places)
        {
            (int index, int block) = game.World.GroundOf(place)!.Value;
            TownView town = (await game.GetTownAsync(index))!;
            LotQuote lot = Assert.Single(town.Casinos);
            var opened = new List<LotQuote>();
            for (int turn = 0; turn < 4; turn++)
            {
                MapScene scene = CityMap.Town(town, Sky.Plain, MapLayer.Price, lot.Number, turn, false, picked => { opened.Add(picked); return PageButton.Do("Open", "Open", () => ""); }, out _, out _);
                Assert.Contains(scene.Sprites, sprite => sprite.Name.EndsWith("/casino_" + place.Id + "-0", StringComparison.Ordinal));
                Assert.Contains(scene.Pins, pin => pin.Text == place.Name && pin.Style == PinStyle.Light);
                Assert.DoesNotContain(scene.Sprites, sprite => sprite.Name.Contains("/park") && sprite.Place.Block == block);
            }
            Assert.Equal(4, opened.Count(item => item.Casino == place.Id));

            CityView city = (await game.GetCityAsync(Map.Neighborhoods[index].City))!;
            TownQuote quote = city.Towns.Single(item => item.Index == index);
            Assert.InRange(block / LotMaker.Side - quote.Row, 0, 1);
            Assert.InRange(block % LotMaker.Side - quote.Column, 0, 1);
            Assert.All(quote.Middle, item => Assert.NotEqual(block, item.Block));
            Assert.Contains(CityMap.City(city, Sky.Plain, _ => PageButton.Do("Open", "Open", () => "")).Sprites, sprite => sprite.Name == "city/casino_" + place.Id + "-0");
        }
    }

    [Fact]
    public async Task The_owner_chooses_a_city_and_finds_the_building_from_every_page()
    {
        var session = new GameSession(TestPack.Modern, new SaveStore(Path.Combine(_folder, "saves")), "tests", () => 1, _folder);
        session.Start(6, new RunRules { Surprises = false, StartingCash = Dollars(10_000_000_000) });
        LocalGameService game = session.Game!;
        var app = new AppScreens(session, new DeviceSettings { Tips = false, Lessons = false, FirstSteps = false }, PageTests.Guide, new AppTools());

        await app.BuildAsync();
        async Task<Page> Open(string path)
        {
            app.Show(path);
            return (await app.BuildAsync()).Page;
        }
        async Task Tap(string label) => await (await app.BuildAsync()).Page.AllButtons().First(button => button.Label.StartsWith(label, StringComparison.Ordinal)).Run();

        Page page = await Open("casino:marigold_court");
        Assert.Contains(page.Items, item => item is RowItem row && row.Title.Contains("New Orleans"));
        await Tap("Map");
        page = (await app.BuildAsync()).Page;
        Assert.Contains(page.Items.OfType<MapItem>(), item => item.Scene!.Pins.Exists(pin => pin.Text == "Marigold Court" && pin.Style == PinStyle.Light));
        int town = game.World.GroundOf(game.World.Settings.Casinos!.Places[1])!.Value.Neighborhood;
        Assert.Contains((await Open("town:" + town)).Items, item => item is RowItem row && row.Title == "Marigold Court");
        Assert.Contains((await Open("city:" + Map.Neighborhoods[town].City)).Items, item => item is RowItem row && row.Title == "Marigold Court");

        page = await Open("founding:casino");
        PageButton city = page.AllButtons().First(button => button.Spoken.StartsWith("Build it in ", StringComparison.Ordinal));
        Assert.Equal("Las Vegas, NV", city.Label);
        Assert.True(city.Selected);
    }
}
