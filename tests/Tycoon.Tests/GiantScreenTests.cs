using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Giant projects in the app: every page at every stage, the maps, and the stadium in its city.</summary>
public sealed class GiantScreenTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-giants-" + Guid.NewGuid().ToString("N"));
    private readonly GameSession _session;
    private readonly AppScreens _app;

    public GiantScreenTests()
    {
        _session = new GameSession(TestPack.Modern, new SaveStore(Path.Combine(_folder, "saves")), "tests", () => 1, _folder);
        _session.Start(6, new RunRules { Surprises = false, StartingCash = Money.FromUnits(10_000_000_000) });
        Assert.True(World.Submit(World.CentralBank, 1, new TransferMoney(World.MoneyIssuer, World.PlayerCash, Money.FromUnits(3_000_000_000_000))).Accepted);
        _app = new AppScreens(_session, new DeviceSettings { Tips = false, Lessons = false, FirstSteps = false }, PageTests.Guide, new AppTools());
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private LocalGameService Game => _session.Game!;
    private GameWorld World => Game.World;
    private static MapSettings Map => TestPack.Modern.Settings.Map!;
    private Giant Of(string kind) => World.GiantOf(World.Player, kind)!;

    private async Task Ok(Command command)
    {
        CommandResult result = await Game.SubmitAsync(command);
        Assert.True(result.Accepted, command.Kind + ": " + result.Message);
    }

    /// <summary>Years of work in a day. The month that comes next ends the step.</summary>
    internal static void Hurry(Giant giant, decimal done)
    {
        typeof(Giant).GetProperty(nameof(Giant.Done))!.SetValue(giant, Fix.FromRaw((long)(done * Fix.Scale)));
        typeof(Giant).GetProperty(nameof(Giant.Trouble))!.SetValue(giant, "");
        typeof(Giant).GetProperty(nameof(Giant.Waits))!.SetValue(giant, 0);
    }

    private void Finish(Giant giant)
    {
        int parts = giant.Parts.Count;
        for (int day = 0; day < 70 && giant.Parts.Count == parts; day++)
        {
            Hurry(giant, 0.999m);
            Game.Pass(24);
        }
        Assert.Equal(parts + 1, giant.Parts.Count);
    }

    /// <summary>Opens a page and checks it at two sizes of text.</summary>
    private async Task<Page> Open(string path, bool sheet = false)
    {
        AppFrame old = await _app.BuildAsync();
        if (old.Sheet?.Footer.Find(button => button.Label == "Keep playing") is PageButton close) await close.Run();
        if (sheet) _app.ShowSheet(path); else _app.Show(path);
        AppFrame frame = await _app.BuildAsync();
        Assert.Equal(path.Split(':')[0], (sheet ? frame.Sheet! : frame.Page).Screen);
        foreach (float scale in new[] { 1f, 2.2f }) PageTests.Check(new PageLayout(new LayoutOptions { Width = 375, Height = 812, TextScale = scale }), frame);
        return sheet ? frame.Sheet! : frame.Page;
    }

    private static IEnumerable<string> Pictures(Page page) => page.Items.OfType<PhotoItem>().Select(item => item.Name);

    [Theory]
    [InlineData("island", "flamingrove")]
    [InlineData("space", "flamingrove")]
    [InlineData("district", "new_yarrow")]
    [InlineData("team", "new_yarrow")]
    public async Task Every_stage_has_its_page_and_its_picture(string kind, string city)
    {
        await Open("giants");
        await Open("giantstart:" + kind);
        await Open("giantcity:" + kind, true);
        await Ok(new BeginGiant(kind, "Quill Place", city, 0, kind == "team" ? "hockey" : "", 1, 2));
        Giant giant = Of(kind);
        int steps = World.KindOf(giant).Steps.Count;
        var pictures = new List<string>();
        while (true)
        {
            Page page = await Open("giant:" + giant.Number);
            pictures.AddRange(Pictures(page).Where(name => name.Contains("giant-" + kind)));
            await Open("giants");
            if (giant.Team != null) await Open("giantteam:" + giant.Number);
            if (giant.Parts.Count == steps) break;
            if (!giant.IsBuilding) await Ok(new BuildGiant(giant.Number, 0));
            Hurry(giant, 0.5m);
            await Open("giant:" + giant.Number);
            Finish(giant);
        }
        Assert.Equal(kind == "team" ? 2 : 5, pictures.Distinct().Count());
        foreach (string place in new[] { "property", "portfolio", "worth", "city:" + World.Estate.Map.Cities.FindIndex(item => item.Id == city) }) await Open(place);
        Assert.Contains((await Open("property")).Items, item => item is RowItem row && row.Title == "Quill Place");
        await Ok(new SellGiant(giant.Number));
        await Open("giants");
    }

    [Fact]
    public async Task Every_trouble_shows_its_ways_out()
    {
        foreach ((string kind, string city) in new[] { ("island", "flamingrove"), ("space", "flamingrove"), ("district", "new_yarrow"), ("team", "new_yarrow") })
        {
            await Ok(new BeginGiant(kind, "Quill Place", city, 0, kind == "team" ? "hockey" : "", 1, 2));
            Giant giant = Of(kind);
            if (!giant.IsBuilding) await Ok(new BuildGiant(giant.Number, 0));
            string step = World.KindOf(giant).Steps[giant.Parts.Count].Id;
            foreach (GiantTrouble trouble in World.KindOf(giant).Troubles.Where(item => item.Steps.Contains(step)))
            {
                typeof(Giant).GetProperty(nameof(Giant.Trouble))!.SetValue(giant, trouble.Id);
                Page page = await Open("giant:" + giant.Number);
                string[] buttons = page.AllButtons().Select(button => button.Spoken).ToArray();
                foreach (GiantAnswer answer in trouble.Answers) Assert.True(page.Items.OfType<RowItem>().Any(row => row.Title == answer.Name), trouble.Id + ": " + answer.Name + " is missing: " + string.Join(", ", buttons));
            }
        }
    }

    [Fact]
    public async Task A_stadium_stands_in_its_city_and_has_lights_on_for_games()
    {
        await Ok(new BeginGiant("team", "Quill Skaters", "new_yarrow", 0, "hockey", 1, 2));
        Giant team = Of("team");
        Assert.Null(World.StadiumOf(team));
        await Ok(new BuildGiant(team.Number, 0));
        StadiumGround ground = World.StadiumOf(team)!;
        Assert.Equal("new_yarrow", Map.Cities[Map.Neighborhoods[ground.Neighborhood].City].Id);
        Assert.DoesNotContain(World.Estate.Lots.In(ground.Neighborhood), lot => lot.Block == ground.Block);

        async Task<LotQuote> Look() => (await Game.GetTownAsync(ground.Neighborhood))!.Casinos.Single(lot => lot.Stadium.Length > 0);
        Hurry(team, 0.1m);
        Assert.Equal("site0-4", CityMap.PictureOf(await Look()));
        Hurry(team, 0.6m);
        Assert.Equal("site1-4", CityMap.PictureOf(await Look()));
        Finish(team);
        LotQuote stadium = await Look();
        Assert.Equal("stadium_arena-0", CityMap.PictureOf(stadium));
        Assert.True(stadium.Mine && stadium.Giant == team.Number);

        TownView town = (await Game.GetTownAsync(ground.Neighborhood))!;
        for (int turn = 0; turn < 4; turn++)
        {
            MapScene scene = CityMap.Town(town, Sky.Plain, MapLayer.Price, stadium.Number, turn, false, lot => PageButton.Do("Open", "Open", () => ""), out _, out _);
            Assert.Contains(scene.Sprites, sprite => sprite.Name.EndsWith("/stadium_arena-0", StringComparison.Ordinal));
            Assert.Contains(scene.Pins, pin => pin.Text == "Quill Skaters");
        }
        CityView city = (await Game.GetCityAsync(Map.Neighborhoods[ground.Neighborhood].City))!;
        Assert.Contains(CityMap.City(city, Sky.Plain, _ => PageButton.Do("Open", "Open", () => "")).Sprites, sprite => sprite.Name == "city/stadium_arena-0");

        // Games are on some evenings of the season, and never on every one.
        var nights = new List<bool>();
        for (int day = 0; day < 365; day++)
        {
            Hurry(team, 0);
            Game.Pass(24);
            while (World.Hour != 20) Game.Pass(1);
            nights.Add((await Look()).HasGame);
        }
        Assert.InRange(nights.Count(on => on), 40, 140);

        Page page = await Open("stadium:" + stadium.Number);
        await page.Footer.Single(button => button.Label == "See the project").Run();
        Assert.Equal("giant", (await _app.BuildAsync()).Page.Screen);
        Assert.Contains((await Open("town:" + ground.Neighborhood)).Items, item => item is RowItem row && row.Title == "Quill Skaters");

        // On a walk it stands in its block, with a card that leads to its page.
        WalkScene street = (await Open("walk:" + ground.Neighborhood)).Items.OfType<WalkItem>().Single().Scene;
        Assert.Contains(street.Signs, sign => sign.Lot == stadium.Number && sign.Text == "Yours");
        await street.Tap(stadium).Run();
        page = (await _app.BuildAsync()).Page;
        street = page.Items.OfType<WalkItem>().Single().Scene;
        Assert.Contains(street.Signs, sign => sign.Lot == stadium.Number && sign.Light && sign.Text == "Quill Skaters");
        await page.Items.OfType<PanelItem>().Single().Actions.Single(button => button.Label == "Walk there").Run();
        Assert.Equal(street.Goes + 1, (await _app.BuildAsync()).Page.Items.OfType<WalkItem>().Single().Scene.Goes);
        await page.Items.OfType<PanelItem>().Single().About.Items.OfType<RowItem>().Single().Tap!.Run();
        Assert.Equal("stadium:" + stadium.Number, (await _app.BuildAsync()).Page.Subject);

        // Once it is sold, the building stays and belongs to somebody else.
        await Ok(new SellGiant(team.Number));
        stadium = await Look();
        Assert.False(stadium.Mine);
        Assert.DoesNotContain((await Open("stadium:" + stadium.Number)).Footer, button => button.Label == "See the project");
    }

    [Fact]
    public async Task A_hospital_that_was_given_stands_in_the_street_from_its_first_day()
    {
        string building = TestPack.Modern.Settings.Giving!.Find("hospital")!.Gifts.First(gift => gift.IsBuilding).Id;
        await Ok(new GiveNamed("hospital", building, "new_yarrow", World.NamesFor(World.PlayerPerson)[0], false));
        NamedGift given = World.NamedGifts[0];
        LotQuote lot = (await Game.GetTownAsync(given.Neighborhood))!.Casinos.Single(one => one.IsGift);
        WalkScene scene = (await Open("walk:" + given.Neighborhood)).Items.OfType<WalkItem>().Single().Scene;
        await scene.Tap(lot).Run();
        Page page = (await _app.BuildAsync()).Page;
        Assert.Contains(page.Items.OfType<WalkItem>().Single().Scene.Signs, sign => sign.Lot == lot.Number && sign.Text == lot.Address);
        RowItem row = page.Items.OfType<PanelItem>().Single().About.Items.OfType<RowItem>().Single();
        Assert.StartsWith("Being built, opens on ", row.Detail);
        await row.Tap!.Run();
        Assert.Equal("named:" + given.Number, (await _app.BuildAsync()).Page.Subject);
    }

    [Fact]
    public async Task A_district_grows_on_its_own_map_and_beside_its_city()
    {
        await Ok(new BeginGiant("district", "Quill Park", "new_yarrow", 0));
        Giant giant = Of("district");
        var towers = new List<int>();
        for (int step = 0; step < 4; step++)
        {
            if (!giant.IsBuilding) await Ok(new BuildGiant(giant.Number, 0));
            foreach (decimal done in new[] { 0.3m, 0.7m })
            {
                Hurry(giant, done);
                towers.Add(Count(await Scene()));
            }
            Finish(giant);
            towers.Add(Count(await Scene()));
        }
        Assert.Equal(towers.OrderBy(count => count), towers);
        Assert.True(towers[^1] > towers[2] + 15, string.Join(" ", towers));
        MapScene scene = await Scene();
        Assert.Contains(scene.Sprites, sprite => sprite.Name.EndsWith("/landmark-0", StringComparison.Ordinal));
        Assert.All(scene.Sprites, sprite => Assert.True(sprite.Y >= -1 && sprite.X >= -1 && sprite.X + sprite.Width <= scene.Width + 1, sprite.Name + " sticks out at " + sprite.X + ", " + sprite.Y));
        CityView city = (await Game.GetCityAsync(0))!;
        bool opened = false;
        MapScene map = CityMap.City(city, Sky.Plain, _ => PageButton.Do("Open", "Open", () => ""), own => PageButton.Do("Open", "Open " + own.Name, () => { opened = own.Number == giant.Number; return ""; }));
        Assert.Contains(map.Pins, pin => pin.Text == "Quill Park");
        Assert.Contains(map.Sprites, sprite => sprite.Name == "city/landmark-0");
        Assert.All(map.Sprites, sprite => Assert.True(sprite.Y >= -1, sprite.Name + " sticks out at the top"));
        await map.Spots.Single(spot => spot.Tap.Spoken == "Open Quill Park").Tap.Run();
        Assert.True(opened);

        async Task<MapScene> Scene() => GiantMap.District((await Game.GetGiantsAsync()).Find("district")!.Mine!, Sky.Plain);
        static int Count(MapScene scene) => scene.Sprites.Count(sprite => sprite.Name.StartsWith("city/", StringComparison.Ordinal) && !new[] { "street", "front", "land", "site", "park" }.Any(part => sprite.Name.Contains("/" + part)));
    }

    [Fact]
    public async Task An_island_lies_in_the_sea_off_every_coast()
    {
        PageButton Go(string name) => PageButton.Do("Open", "Open " + name, () => "");
        Assert.DoesNotContain((await Game.GetGiantStartAsync("team", "", ""))!.Cities, city => city.Place.Contains("Germany", StringComparison.Ordinal) || city.Id == "munich");
        foreach (GiantCityView coast in (await Game.GetGiantStartAsync("island", "", ""))!.Cities)
        {
            await Ok(new BeginGiant("island", "Quill Key", coast.Id, 0));
            CountryView country = (await Game.GetCountryAsync())!;
            MapScene scene = CountryMap.Country(country, state => Go(state.Name), own => Go(own.Name));
            MapSpot island = scene.Spots.Single(spot => spot.Tap.Spoken == "Open Quill Key");
            float x = (island.Corners[0] + island.Corners[2]) / 2, y = (island.Corners[1] + island.Corners[5]) / 2;
            Assert.DoesNotContain(scene.Spots, spot => spot != island && spot.Holds(x, y));
            Assert.InRange(x, 0, scene.Width);
            Assert.InRange(y, 0, scene.Height);
            await Ok(new SellGiant(Of("island").Number));
        }
    }
}
