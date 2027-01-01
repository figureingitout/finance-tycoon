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
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Day and night, the weather, names on roofs, and the look back at a year.</summary>
public sealed class CityTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
    private readonly GameSession _session;
    private readonly DeviceSettings _settings = new() { Tips = false };
    private readonly List<(PosterItem Poster, string Words)> _shared = new();
    private readonly AppScreens _app;

    public CityTests()
    {
        _session = new GameSession(TestPack.Modern, new SaveStore(Path.Combine(_folder, "saves")), "phone", () => 1_000_000, Path.Combine(_folder, "shared"));
        _app = new AppScreens(_session, _settings, PageTests.Guide, new AppTools { NewSeed = () => 7, Share = (poster, words) => _shared.Add((poster, words)) });
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private static SkyPlace Place(string state, int north, int city = 0) => new() { State = state, City = city, North = north, Seed = 5 };

    private static IEnumerable<GameDate> Year(int month = 0) => Enumerable.Range(0, 365).Select(day => GameDate.Of(2027, 1, 1).AddDays(day)).Where(day => month == 0 || day.Month == month);

    [Fact]
    public void The_sun_goes_down_early_in_winter_and_late_in_summer()
    {
        SkyPlace north = Place("NY", 4_070);
        Assert.Equal(1, Sky.Over(north, GameDate.Of(2027, 12, 20), 18, 30).Night);
        Assert.True(Sky.Over(north, GameDate.Of(2027, 6, 20), 18, 30).Night < 0.05f);
        foreach (GameDate day in Year())
        {
            Assert.Equal(0, Sky.Over(north, day, 12, 0).Night);
            Assert.Equal(1, Sky.Over(north, day, 0, 0).Night);
        }
    }

    [Fact]
    public void The_weather_fits_the_state_and_the_month()
    {
        double Usual(SkyPlace place, int month) => Year(month).Average(day => Sky.Over(place, day, 12, 0).Degrees);
        double Falls(SkyPlace place, Weather weather, int month = 0) => Year(month).Average(day => Enumerable.Range(0, 24).Any(hour => Sky.Over(place, day, hour, 0).Weather == weather) ? 1.0 : 0);
        SkyPlace cold = Place("MN", 4_500), hot = Place("AZ", 3_350), warm = Place("FL", 2_580);

        Assert.InRange(Usual(cold, 1), 8, 32);
        Assert.InRange(Usual(hot, 7), 90, 108);
        Assert.True(Falls(cold, Weather.Snow, 1) > 0.1);
        Assert.Equal(0, Falls(warm, Weather.Snow));
        Assert.Equal(0, Falls(cold, Weather.Snow, 7));
        Assert.True(Falls(hot, Weather.Rain) < 0.6 * Falls(warm, Weather.Rain));
        Assert.All(Year(1), day => Assert.Equal(0, Sky.Over(warm, day, 12, 0).Winter));
        Assert.All(Year(1), day => Assert.Equal(1, Sky.Over(cold, day, 12, 0).Winter));
        Assert.Contains(Year(10), day => Sky.Over(cold, day, 12, 0).Autumn > 0.9f);
        Assert.All(Year(7), day => Assert.Equal(0, Sky.Over(cold, day, 12, 0).Autumn + Sky.Over(cold, day, 12, 0).Winter));
    }

    [Fact]
    public void The_light_changes_softly_and_is_the_same_every_time()
    {
        SkyPlace place = Place("IL", 4_190);
        Sky? last = null;
        for (int minute = 0; minute < 14 * 24 * 60; minute += 5)
        {
            GameDate day = GameDate.Of(2027, 11, 24).AddDays(minute / 1_440);
            Sky now = Sky.Over(place, day, minute / 60 % 24, minute % 60), again = Sky.Over(place, day, minute / 60 % 24, minute % 60);
            Assert.Equal(0, now.Apart(again));
            if (last != null) Assert.True(now.Apart(last) < 0.3f, day + " " + minute + ": " + now.Apart(last));
            foreach (Coat coat in Enum.GetValues<Coat>())
            {
                (float r, float g, float b, float a) = now.Of(coat, 3);
                Assert.All(new[] { r, g, b, a }, part => Assert.InRange(part, 0, 1));
            }
            last = now;
        }
    }

    [Theory]
    [InlineData("Miller & Sons", "MILLER & SONS")]
    [InlineData("  the   Miller\u2019s ", "THE MILLER'S")]
    [InlineData("Caf\u00E9 No. 5!", "CAFE NO. 5")]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "ABCDEFGHIJKLMN")]
    [InlineData("\u4F60\u597D;:|=", "")]
    public void A_sign_takes_only_what_can_be_made_of_gold_letters(string typed, string stands) => Assert.Equal(stands, LocalGameService.SignFrom(typed));

    [Fact]
    public async Task A_name_on_the_roof_stays_until_the_building_is_sold()
    {
        LocalGameService game = Rich();
        LotQuote tower = await BuyAsync(game, "office_tower");
        await _app.BuildAsync(); // The first page after a start is always the portfolio.
        _app.Show("lot:" + tower.Number);
        AppFrame frame = await PageAsync();
        Assert.True(frame.Page.AllButtons().Any(button => button.Label == "Put one up"), frame.Page.Screen + ": " + string.Join(", ", frame.Page.AllButtons().Select(button => button.Label)) + " " + tower.Mine + tower.Works + tower.Building);
        await frame.Page.AllButtons().First(button => button.Label == "Put one up").Run();
        frame = await PageAsync();
        Assert.Equal("REED", frame.Sheet!.Items.OfType<FieldItem>().Single().Value);
        frame.Sheet.Items.OfType<FieldItem>().Single().Typed("Reed Tower");
        Assert.Equal("REED TOWER is on the roof now.", await frame.Sheet.AllButtons().First(button => button.Label == "Put it up").Run());

        TownView town = (await game.GetTownAsync((await game.GetLotAsync(tower.Number))!.TownIndex))!;
        Assert.Equal("REED TOWER", town.Lots.Single(lot => lot.Number == tower.Number).Sign);
        for (int turn = 0; turn < 4; turn++)
        {
            MapScene Scene(TownView view) => CityMap.Town(view, view.Quote.Sky is { } place ? Sky.Over(place, game.World.Today, 22, 0) : Sky.Plain, MapLayer.Price, -1, turn, false, lot => PageButton.Do("Look", lot.Number.ToString(), () => ""), out _, out _);
            int Letters() => Scene(town).Sprites.Count(sprite => sprite.Name.StartsWith("letter", StringComparison.Ordinal));
            LotQuote signedLot = town.Lots.Single(lot => lot.Number == tower.Number);
            int all = Letters();
            signedLot.Sign = "";
            int others = Letters();
            signedLot.Sign = "REED TOWER";
            Assert.Equal(9, all - others); // The space has no letter.
            Assert.Equal(town.Casinos.Sum(casino => casino.Sign.Count(c => c != ' ')), others); // Only the names of casinos stand here too.
        }

        // It is in the save, and goes with the building.
        LocalGameService later = LocalGameService.Open(game.Save("run", 1_000_000), TestPack.Modern);
        Assert.Equal("REED TOWER", (await later.GetLotAsync(tower.Number))!.Quote.Sign);
        Assert.True((await later.SubmitAsync(new CloseSale(tower.Number, QuickSale.Now))).Accepted);
        later.Pass(24);
        Assert.Equal("", (await later.GetLotAsync(tower.Number))!.Quote.Sign);
        Assert.Null(await later.PutSignAsync(tower.Number, "MINE"));
    }

    /// <summary>Ten times this much would be more than an amount can hold.</summary>
    [Fact]
    public async Task The_largest_fortune_can_look_back_at_a_year_too()
    {
        LocalGameService game = Rich();
        GameWorld world = game.World;
        while (world.Submit(world.GameOwner, world.Actors.LastNumber(world.GameOwner) + 1, new OwnerAction(OwnerReason.Test, new GiveMoney(world.Player, GameWorld.MostByHand))).Accepted) game.Pass(24);
        while (world.Today.Year < 2029) game.Pass(24);
        IReadOnlyList<YearView> years = await game.GetYearsAsync();
        Assert.Equal(new[] { 2028, 2027 }, years.Select(year => year.Year));
        Assert.True(years[0].Start > Money.FromUnits(9_500_000_000_000_000), years[0].Start.ToString());
        Assert.Equal(YearKind.Steady, years[0].Kind);
    }

    [Fact]
    public async Task Each_year_can_be_looked_back_at_and_shared()
    {
        LocalGameService game = Rich();
        LotQuote tower = await BuyAsync(game, "office_tower");
        Assert.Empty(await game.GetYearsAsync());
        while (game.World.Today.Year == 2027) game.Pass(24);
        YearView year = Assert.Single(await game.GetYearsAsync());
        Assert.Equal((2027, 1, "Office tower"), (year.Year, year.Buildings, year.Bought));
        Assert.Contains(await game.GetNewsAsync(NewsGroup.You), news => news.Topic == NoticeTopic.Year);
        Assert.Equal(2027, await game.GetFreshYearAsync());

        await _app.BuildAsync();
        _app.Show("portfolio");
        AppFrame frame = await PageAsync();
        await frame.Page.AllButtons().First(button => button.Label == "See your year").Run();
        frame = await PageAsync();
        PosterItem poster = frame.Sheet!.Items.OfType<PosterItem>().Single();
        Assert.Equal((2027, "Alex Reed"), (poster.Year, poster.Name));
        Assert.StartsWith("city/", poster.Picture);
        Assert.InRange(poster.Facts.Count, 2, 6);
        await frame.Sheet.AllButtons().First(button => button.Label == "Share the picture").Run();
        Assert.Same(poster, Assert.Single(_shared).Poster);
        Assert.Equal(PageLayout.PosterWidth, PageLayout.Shared(poster).Width);
        Assert.Equal(0, await game.GetFreshYearAsync());

        // Four years later all of them are there, the newest first, also after the game was put away.
        for (int i = 0; i < 366 * 2; i++) game.Pass(24);
        LocalGameService later = LocalGameService.Open(game.Save("run", 1_000_000), TestPack.Modern);
        IReadOnlyList<YearView> years = await later.GetYearsAsync();
        Assert.Equal(new[] { 2029, 2028, 2027 }, years.Select(item => item.Year));
        for (int i = 1; i < years.Count; i++) Assert.Equal(years[i].End, years[i - 1].Start);
        Assert.Equal((await game.GetYearsAsync()).Select(item => (item.Year, item.Start, item.End, item.Kind, item.Bought, item.Trades, item.Worth.Count)), years.Select(item => (item.Year, item.Start, item.End, item.Kind, item.Bought, item.Trades, item.Worth.Count)));
        Assert.Equal(2029, await later.GetFreshYearAsync());
    }

    private LocalGameService Rich()
    {
        RunRules rules = RunRules.WealthTarget(Money.FromUnits(900_000_000_000));
        (rules.Start, rules.PlayerName) = ("graduate", "Alex Reed");
        _session.Start(7, rules);
        LocalGameService game = _session.Game!;
        game.World.Submit(game.World.CentralBank, 1, new TransferMoney(game.World.MoneyIssuer, game.World.PlayerCash, Money.FromUnits(3_000_000_000)));
        return game;
    }

    /// <summary>The page itself. A big moment would lie over it, so it is seen first.</summary>
    private async Task<AppFrame> PageAsync()
    {
        AppFrame frame = await _app.BuildAsync();
        while (frame.Moment != null)
        {
            await frame.Moment.Done.Run();
            frame = await _app.BuildAsync();
        }
        return frame;
    }

    private static async Task<LotQuote> BuyAsync(LocalGameService game, string kind)
    {
        foreach (int town in Enumerable.Range(0, 200))
        {
            foreach (LotQuote lot in ((await game.GetTownAsync(town))?.Lots ?? new List<LotQuote>()).Where(item => item.Building == kind && !item.Mine))
            {
                CommandResult bought = await game.SubmitAsync(new BuyLot(lot.Number, (await game.GetLotAsync(lot.Number))!.PriceNow, Money.Zero, 0, false));
                if (bought.Accepted) return (await game.GetLotAsync(lot.Number))!.Quote;
            }
        }
        throw new InvalidOperationException("No " + kind + " to buy.");
    }
}
