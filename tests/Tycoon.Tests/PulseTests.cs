using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Sounds, scenes for big moments, and money that runs to its new amount.</summary>
public sealed class PulseTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
    private readonly DeviceSettings _settings = new();
    private readonly GameSession _session;
    private AppScreens _app;

    public PulseTests()
    {
        _session = new GameSession(TestPack.Modern, new SaveStore(Path.Combine(_folder, "saves")), "phone", () => 1_000_000, Path.Combine(_folder, "shared"));
        _app = NewApp();
        _settings.Lessons = _settings.Tips = false;
        _session.Start(5, RunRules.WealthTarget(Money.FromUnits(1_000_000_000_000)));
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private AppScreens NewApp() => new(_session, _settings, PageTests.Guide, new AppTools());
    private LocalGameService Game => _session.Game!;
    private GameWorld World => Game.World;

    private void Give(long dollars) => World.Submit(World.CentralBank, World.Actors.LastNumber(World.CentralBank) + 1, new TransferMoney(World.MoneyIssuer, World.PlayerCash, Money.FromUnits(dollars)));

    private async Task Do(Command command)
    {
        CommandResult result = await Game.SubmitAsync(command);
        Assert.True(result.Accepted, result.Message);
    }

    /// <summary>Plays like the phone does, and lists every sound with the time it came at.</summary>
    private async Task<List<(Cue Cue, int Hour, int Minute, bool Weekend)>> Play(Func<bool> until, int step = 250)
    {
        var heard = new List<(Cue, int, int, bool)>();
        for (int i = 0; i < 20_000 && !until(); i++)
        {
            Game.Update(step);
            AppFrame frame = await _app.BuildAsync();
            if (frame.Cue != Cue.None) heard.Add((frame.Cue, World.Hour, World.Minute, World.Today.IsWeekend));
        }
        Assert.True(until());
        return heard;
    }

    [Fact]
    public async Task The_bells_ring_once_a_workday_and_only_on_the_page_of_a_share()
    {
        await _app.BuildAsync();
        string id = World.Companies.Companies[0].Settings.Id;
        _app.Show("company:" + id);
        await _app.BuildAsync();
        GameDate until = World.Today.AddDays(5);
        var heard = await Play(() => World.Today >= until);
        var bells = heard.Where(item => item.Cue is Cue.OpeningBell or Cue.ClosingBell).ToList();
        Assert.NotEmpty(bells);
        Assert.DoesNotContain(bells, bell => bell.Weekend);
        for (int i = 0; i < bells.Count; i++) Assert.Equal(i % 2 == 0 ? Cue.OpeningBell : Cue.ClosingBell, bells[i].Cue);
        Assert.All(bells.Where(bell => bell.Cue == Cue.OpeningBell), bell => Assert.InRange(bell.Hour * 60 + bell.Minute, 570, 575));
        Assert.All(bells.Where(bell => bell.Cue == Cue.ClosingBell), bell => Assert.InRange(bell.Hour * 60 + bell.Minute, 960, 990));
        int workdays = Enumerable.Range(0, 5).Count(day => !until.AddDays(day - 5).IsWeekend);
        Assert.InRange(bells.Count, 2 * workdays - 1, 2 * workdays);

        _app.Show("portfolio");
        until = World.Today.AddDays(4);
        Assert.DoesNotContain(await Play(() => World.Today >= until), item => item.Cue is Cue.OpeningBell or Cue.ClosingBell);
    }

    [Fact]
    public async Task Orders_property_and_alerts_have_a_sound_that_comes_once()
    {
        Give(900_000);
        await Do(new OpenBrokerage(Money.FromUnits(300_000)));
        while (World.Today.IsWeekend || World.Hour != 12) Game.Pass(1);
        Assert.Equal(Cue.None, (await _app.BuildAsync()).Cue);
        string id = World.Companies.Companies.First(c => World.Exchange.Listings[c.Listing].Last is > 200_000 and < 3_000_000).Settings.Id;
        await Do(new PlaceOrder(id, TradeSide.Buy, TradeType.Market, 10, 0, false));
        AppFrame frame = await _app.BuildAsync();
        Assert.Equal(Cue.Order, frame.Cue);
        Assert.Null(frame.Result);
        Assert.Equal(Cue.None, (await _app.BuildAsync()).Cue);

        LotQuote lot = Enumerable.Range(0, World.Estate.Map.Cities.Count).SelectMany(city => Game.GetForSaleAsync(city).Result).First(item => item.Asking < Money.FromUnits(450_000) && item.ForSale && !item.HasAuction && item.Leaseback.Length == 0);
        await Do(new BuyLot(lot.Number, (await Game.GetLotAsync(lot.Number))!.PriceNow, Money.Zero, 0, false));
        Assert.Equal(Cue.Deed, (await _app.BuildAsync()).Cue);
        Assert.Equal(Cue.None, (await _app.BuildAsync()).Cue);

        long price = World.Exchange.Listings[World.FindListing(id)].Last;
        Assert.True((await Game.AddPriceAlertAsync(id, price + price / 50)).Accepted);
        Assert.True((await Game.AddPriceAlertAsync(id, price - price / 50)).Accepted);
        var heard = await Play(() => Game.GetPriceAlertsAsync().Result.Count < 2, 1_000);
        Assert.Contains(heard, item => item.Cue == Cue.PriceAlert);
    }

    [Fact]
    public async Task A_trade_is_shown_large_once_if_it_made_or_lost_a_lot()
    {
        Give(100_000);
        await Do(new OpenBrokerage(Money.FromUnits(90_000)));
        while (World.Today.IsWeekend || World.Hour != 12) Game.Pass(1);
        var results = new List<TradeResult>();
        foreach (string id in World.Companies.Companies.Where(c => World.Exchange.Listings[c.Listing].Last is > 200_000 and < 1_000_000).Take(4).Select(c => c.Settings.Id).ToArray())
        {
            await Do(new PlaceOrder(id, TradeSide.Buy, TradeType.Market, 200, 0, false));
            Assert.Null((await _app.BuildAsync()).Result);
            Game.Pass(24 * 90);
            while (World.Today.IsWeekend || World.Hour != 12) Game.Pass(1);
            await _app.BuildAsync();
            await Do(new PlaceOrder(id, TradeSide.Sell, TradeType.Market, 200, 0, false));
            while (World.PlayerBroker!.Orders.Count > 0)
            {
                Assert.Null((await _app.BuildAsync()).Result); // Not before all of it is sold.
                Game.Pass(1);
            }
            AppFrame frame = await _app.BuildAsync();
            TradeRecord trade = World.PlayerBroker!.History[^1];
            Money size = Money.Max(trade.Gain, -trade.Gain), worth = World.NetWorthOf(World.PlayerPerson);
            if (size > worth * Fix.Ratio(15, 1_000)) Assert.NotNull(frame.Result);
            if (size < worth * Fix.Ratio(5, 10_000)) Assert.Null(frame.Result);
            Assert.Null((await _app.BuildAsync()).Result);
            if (frame.Result == null) continue;
            results.Add(frame.Result);
            Assert.Equal(trade.Gain, frame.Result.Gain);
            foreach (float large in new[] { 1, 2.2f })
            {
                var options = new LayoutOptions { TextScale = large };
                View card = new PageLayout(options).Screen(frame, PageButton.Do(frame.Result.Words, frame.Result.Words, () => ""), frame.Result).All().Single(view => view.Key == "result");
                View figure = card.All().Single(view => view.Amount != null);
                Assert.Equal(trade.Gain.Cents, figure.Amount);
                Assert.StartsWith(frame.Result.IsWin ? "+$" : "-$", figure.Words, StringComparison.Ordinal);
                Assert.Equal(frame.Result.IsWin ? Entrance.Shines : Entrance.Sinks, card.Enters);
            }
        }
        Assert.NotEmpty(results);
    }

    [Fact]
    public async Task The_first_million_has_a_scene_that_comes_once_and_ends_with_a_tap_or_by_itself()
    {
        await _app.BuildAsync();
        Give(1_500_000);
        Game.Pass(24);
        AppFrame frame = await _app.BuildAsync();
        MomentScene scene = Assert.IsType<MomentScene>(frame.Moment);
        Assert.Equal((MomentKind.FirstMillion, Cue.Moment), (scene.Kind, frame.Cue));
        Assert.True(scene.From < scene.Amount && scene.Amount >= Money.FromUnits(1_500_000));
        Assert.True(_app.HoldsTime);
        Assert.False(_app.Played(5_000));
        frame = await _app.BuildAsync();
        Assert.Same(scene, frame.Moment);
        Assert.Equal(Cue.None, frame.Cue);
        Assert.True(_app.Played(10_000));
        Assert.Null((await _app.BuildAsync()).Moment);
        Assert.False(_app.HoldsTime);

        // Losing it and making it again is no first million, and neither is bringing the help back or starting the app again.
        Game.Pass(24 * 3);
        _settings.ResetHelp();
        Assert.Null((await _app.BuildAsync()).Moment);
        _app = NewApp();
        Assert.Null((await _app.BuildAsync()).Moment);
    }

    [Fact]
    public async Task What_was_reached_while_the_app_was_closed_is_still_shown_but_nothing_from_before_the_scenes()
    {
        Give(2_000_000);
        Game.Pass(24);
        Assert.Null((await _app.BuildAsync()).Moment); // The first look at a run only notes what is behind the player.
        DeviceSettings kept = DeviceSettings.Read(_settings.Write());
        Assert.True(kept.HasSeenMoment(_session.RunId, MomentKind.FirstMillion));
        Assert.False(kept.HasSeenMoment(_session.RunId, MomentKind.FirstSkyscraper));

        _session.Start(6, RunRules.WealthTarget(Money.FromUnits(1_500_000)));
        await _app.BuildAsync();
        Give(2_000_000);
        Game.Pass(24);
        _app = NewApp();
        AppFrame frame = await _app.BuildAsync();
        Assert.Equal("result", frame.Sheet!.Screen); // The goal of the run was reached the same day. The scene lies over its result.
        Assert.Equal(MomentKind.FirstMillion, frame.Moment!.Kind);
        await frame.Moment.Done.Run();
        frame = await _app.BuildAsync();
        Assert.Null(frame.Moment);
        Assert.Equal("result", frame.Sheet!.Screen);
    }

    [Fact]
    public async Task A_skyscraper_is_celebrated_at_once_and_has_an_achievement()
    {
        Give(60_000_000_000);
        Game.Pass(24);
        await _app.BuildAsync();
        LotQuote? tower = null;
        for (int day = 0; day < 1_500 && tower == null; day++)
        {
            tower = (await Game.GetGrandAsync()).FirstOrDefault(lot => lot.Building == "skyscraper" && lot.ForSale && !lot.HasAuction && lot.Leaseback.Length == 0);
            if (tower == null) Game.Pass(24);
        }
        await _app.BuildAsync();
        await Do(new BuyLot(tower!.Number, (await Game.GetLotAsync(tower.Number))!.PriceNow, Money.Zero, 0, false));
        AppFrame frame = await _app.BuildAsync();
        Assert.Equal((MomentKind.FirstSkyscraper, Cue.Moment), (frame.Moment!.Kind, frame.Cue));
        Assert.True(frame.Moment.Rises);
        Assert.StartsWith(tower.Address, frame.Moment.Small, StringComparison.Ordinal);
        Assert.StartsWith("40 floors", frame.Moment.Line, StringComparison.Ordinal);
        await frame.Moment.Done.Run();
        Game.Pass(24);
        Assert.Contains(await Game.GetAchievementsAsync(), item => item.Id == "skyscraper" && item.IsEarned);
        Assert.Null((await _app.BuildAsync()).Moment);
    }

    [Fact]
    public async Task The_city_is_heard_on_its_maps_by_day_and_by_night()
    {
        await _app.BuildAsync();
        foreach ((string place, bool heard) in new[] { ("town:0", true), ("townmap:0", true), ("city:0", true), ("property", false), ("portfolio", false) })
        {
            _app.Show(place);
            foreach (int hour in new[] { 3, 12, 21 })
            {
                while (World.Hour != hour) Game.Pass(1);
                Assert.Equal(!heard ? Ambience.None : hour == 12 ? Ambience.CityDay : Ambience.CityNight, (await _app.BuildAsync()).Around);
            }
        }
    }

    [Fact]
    public async Task Sounds_can_be_turned_off_and_stay_off()
    {
        Assert.True(DeviceSettings.Read("").Sounds);
        await _app.BuildAsync();
        _app.Show("settings");
        Page page = (await _app.BuildAsync()).Page;
        await ((ToggleItem)page.Items.Single(item => item.Key == "sounds")).Tap.Run();
        Assert.False(_settings.Sounds);
        Assert.False(DeviceSettings.Read(_settings.Write()).Sounds);
    }

    [Fact]
    public async Task Every_amount_that_runs_ends_on_its_own_words()
    {
        await _app.BuildAsync();
        foreach (string place in new[] { "portfolio", "market" })
        {
            _app.Show(place);
            var amounts = new PageLayout(new LayoutOptions()).Screen(await _app.BuildAsync()).All().Where(view => view.Amount != null).ToList();
            Assert.Equal(place == "portfolio" ? 2 : 1, amounts.Count);
            Assert.All(amounts, view => Assert.Equal(view.Words, view.Reads!(view.Amount!.Value)));
        }
    }

    [Theory]
    [InlineData(MomentKind.FirstMillion, 440, 956, 1)]
    [InlineData(MomentKind.GoingPublic, 390, 844, 1)]
    [InlineData(MomentKind.GoingPublic, 375, 812, 2.2)]
    public void A_scene_covers_everything_and_its_files_are_there(MomentKind kind, float width, float height, float scale)
    {
        string name = kind == MomentKind.FirstMillion ? "million" : "public";
        var frame = new AppFrame { Moment = new MomentScene { Kind = kind, Dark = "moment/" + name + "-dim", Lit = "moment/" + name + "-lit", Small = "Mon, Jan 4, 2027", Amount = Money.FromUnits(340_000_000), Title = "A title", Line = "A line.", Board = kind == MomentKind.GoingPublic ? "Riverside Construction Company" : "", Price = 240_000, Done = PageButton.Do("Keep playing", "Keep playing", () => "") } };
        var options = new LayoutOptions { Width = width, Height = height, Safe = new Edges(47, 0, 34, 0), TextScale = scale };
        View screen = new PageLayout(options).Screen(frame);
        View scene = screen.Children[^1];
        Assert.StartsWith(PageLayout.MomentKey, scene.Key, StringComparison.Ordinal);
        Assert.True(scene.Covers);
        Assert.Same(frame.Moment.Done, scene.Tap);
        Assert.DoesNotContain(scene.All(), view => view != scene && view.Tap != null);
        Assert.All(scene.All().Where(view => view.Kind == ViewKind.Text && view.Words.Length > 0), view => Assert.True(view.Size >= PageLayout.SmallestText));
        string art = Path.Combine(Repository, "app", "Unity", "Assets", "Resources", "Art");
        Assert.All(scene.All().Where(view => view.Kind == ViewKind.Picture), view => Assert.True(File.Exists(Path.Combine(art, view.Name + ".jpg.bytes"))));

        // The last words come in before the scene goes by itself.
        Assert.True(scene.All().Max(view => view.After + view.Lasts) < 14_000);
    }

    [Fact]
    public void Every_sound_the_phone_plays_has_a_file()
    {
        string unity = Path.Combine(Repository, "app", "Unity", "Assets");
        string code = File.ReadAllText(Path.Combine(unity, "App", "PhoneSound.cs"));
        string[] files = Directory.GetFiles(Path.Combine(unity, "Resources", "Sound"), "*.ogg").Select(file => Path.GetFileNameWithoutExtension(file)!).ToArray();
        Assert.Equal(13, files.Length);
        Assert.All(files, name => Assert.Contains("\"" + name + "\"", code, StringComparison.Ordinal));
        Assert.All(Enum.GetNames<Cue>().Where(name => name != nameof(Cue.None)), name => Assert.Contains("case Cue." + name + ":", code, StringComparison.Ordinal));
    }

    internal static string Repository
    {
        get
        {
            string at = AppContext.BaseDirectory;
            while (!Directory.Exists(Path.Combine(at, "app", "Unity"))) at = Path.GetDirectoryName(at) ?? throw new DirectoryNotFoundException("The repository was not found.");
            return at;
        }
    }
}
