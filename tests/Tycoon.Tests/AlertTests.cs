using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Tycoon.Charts;
using Tycoon.Content;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Price alerts, notifications and the widget.</summary>
public sealed class AlertTests : IDisposable
{
    private const long Hour = LocalGameService.MillisecondsPerDayAway / 24, Day = LocalGameService.MillisecondsPerDayAway;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
    private readonly DeviceSettings _settings = new() { Tips = false, Lessons = false };
    private readonly FakePhone _phone = new();
    private readonly GameSession _session;
    private readonly AppScreens _app;
    private long _now = 1_000_000;

    public AlertTests()
    {
        _session = NewSession();
        _app = NewApp(_session);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private GameSession NewSession() => new(TestPack.Modern, new SaveStore(Path.Combine(_folder, "saves")), "phone", () => _now, Path.Combine(_folder, "shared"));
    private AppScreens NewApp(GameSession session) => new(session, _settings, PageTests.Guide, new AppTools { Notes = _phone, Widget = _phone });

    private async Task<LocalGameService> Start(ulong seed = 3)
    {
        Assert.Equal("", _session.Start(seed, new RunRules { Start = "graduate", Surprises = false }));
        await _app.BuildAsync();
        return _session.Game!;
    }

    private static LocalGameService NewGame(ulong seed = 3) => new(seed, TestPack.Modern, new RunRules { Start = "graduate" });
    private static async Task<long> PriceAsync(LocalGameService game, string id) => (await game.GetCompanyAsync(id))!.Quote.Price;

    private static async Task<List<NewsItem>> ToldAsync(LocalGameService game) => (await game.GetNewsAsync(NewsGroup.You)).Where(item => item.Topic == NoticeTopic.PriceAlert).ToList();

    private async Task<Page> Front()
    {
        AppFrame frame = await _app.BuildAsync();
        return frame.Sheet ?? frame.Page;
    }

    private async Task<string> Tap(string label) => await (await Front()).AllButtons().First(button => button.Label == label).Run();

    // ---- Price alerts ---------------------------------------------------------------------------------------

    [Fact]
    public async Task An_alert_speaks_once_when_the_price_gets_there()
    {
        LocalGameService game = NewGame();
        long start = await PriceAsync(game, "peach"), up = start * 1_005 / 1_000, down = start * 995 / 1_000;
        Assert.True((await game.AddPriceAlertAsync("peach", up)).Accepted);
        Assert.True((await game.AddPriceAlertAsync("peach", down)).Accepted);
        Assert.Equal(new[] { true, false }, (await game.GetPriceAlertsAsync()).Select(alert => alert.Rises));
        bool high = false, low = false;
        var told = new List<NewsItem>();
        for (int hour = 0; hour < 24 * 1_500 && !(high && low); hour++)
        {
            told.AddRange(game.Step().Where(item => item.Topic == NoticeTopic.PriceAlert));
            long now = await PriceAsync(game, "peach");
            Candle last = game.World.Exchange.Listings[game.World.Companies.Find("peach")!.Listing].Candles.Hourly[^1];
            IReadOnlyList<PriceAlertView> waiting = await game.GetPriceAlertsAsync();
            Check(ref high, waiting.Any(alert => alert.Rises), now >= up, last.High >= up);
            Check(ref low, waiting.Any(alert => !alert.Rises), now <= down, last.Low <= down);
        }
        Assert.True(high && low);

        // It has spoken once the price is there, and never without the price having been there within the hour.
        void Check(ref bool spoke, bool waits, bool isThere, bool wasThere)
        {
            Assert.False(waits && (spoke || isThere));
            Assert.True(waits || spoke || wasThere);
            spoke |= !waits;
        }
        Assert.Equal(2, told.Count);
        Assert.Contains(told, item => item.Text.StartsWith("Medlarine rose to $") && item.Company == "peach" && item.Kind != NoticeKind.Quiet);
        Assert.Contains(told, item => item.Text.StartsWith("Medlarine fell to $"));
    }

    [Fact]
    public async Task An_alert_that_makes_no_sense_is_refused()
    {
        LocalGameService game = NewGame();
        long now = await PriceAsync(game, "peach");
        foreach ((string about, long price) in new[] { ("peach", now), ("peach", 0), ("peach", -5), ("peach", long.MaxValue), ("nobody", 50_000), ("good:nothing", 50_000), ("", 50_000) })
            Assert.False((await game.AddPriceAlertAsync(about, price)).Accepted, about + " " + price);
        Assert.True((await game.AddPriceAlertAsync("peach", now + 10_000)).Accepted);
        Assert.False((await game.AddPriceAlertAsync("peach", now + 10_000)).Accepted);
        for (int i = 2; i <= 30; i++) Assert.True((await game.AddPriceAlertAsync("peach", now + i * 10_000)).Accepted);
        Assert.Contains("most", (await game.AddPriceAlertAsync("peach", now + 990_000)).Message);
        Assert.True(await game.RemovePriceAlertAsync(1));
        Assert.False(await game.RemovePriceAlertAsync(1));
        Assert.True((await game.AddPriceAlertAsync("peach", now + 990_000)).Accepted);
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(10, true)]
    public async Task A_split_moves_the_price_to_wait_for(int parts, bool merged)
    {
        LocalGameService game = NewGame();
        long before = await PriceAsync(game, "peach"), wanted = before * 2 / 100 * 100;
        await game.AddPriceAlertAsync("peach", wanted);
        int listing = game.World.FindListing("peach");
        if (merged) game.World.Exchange.Merge(listing, parts, game.World.MoneyIssuer, (_, _, _) => { });
        else game.World.Exchange.Split(listing, parts);
        Assert.Empty(game.Record.Alerts.Look(game.World));
        Assert.Equal(merged ? wanted * parts : wanted / parts, (await game.GetPriceAlertsAsync()).Single().Price);
        Assert.Empty(game.World.Exchange.Resized);
    }

    [Fact]
    public async Task Everything_with_a_price_can_be_watched_and_is_told_when_it_ends()
    {
        LocalGameService game = NewGame();
        MarketView market = await game.GetMarketAsync();
        QuoteView bond = market.Quotes.First(quote => quote.Kind == AssetKind.Bond), fund = market.Quotes.First(quote => quote.Kind == AssetKind.Fund);
        foreach (string id in new[] { bond.Id, fund.Id, "crude_oil_future_1", "yen" }) Assert.True((await game.AddPriceAlertAsync(id, 1)).Accepted, id);
        long steel = (await game.GetGoodAsync("structural_steel"))!.Quote.Price.Cents * 100;
        Assert.True((await game.AddPriceAlertAsync("good:structural_steel", steel * 1001 / 1000)).Accepted);
        var told = new List<NewsItem>();
        for (int hour = 0; hour < 24 * 200; hour++) told.AddRange(game.Step().Where(item => item.Topic == NoticeTopic.PriceAlert));
        Assert.Contains(told, item => item.Company == "crude_oil_future_1" && item.Text.Contains("has ended"));
        Assert.Contains(told, item => item.Company == "good:structural_steel" && item.Text.StartsWith("Structural steel rose to $"));
        Assert.DoesNotContain(told, item => item.Company == "yen" || item.Company == fund.Id);
        Assert.Contains(await game.GetPriceAlertsAsync(), alert => alert.About == "yen");
    }

    [Fact]
    public async Task Alerts_never_change_the_game_and_come_back_from_a_save()
    {
        LocalGameService plain = NewGame(), watched = NewGame();
        long now = await PriceAsync(watched, "peach");
        await watched.AddPriceAlertAsync("peach", now * 101 / 100);
        await watched.AddPriceAlertAsync("peach", now * 5);
        TestPackRun(plain, 24 * 40);
        TestPackRun(watched, 24 * 40);
        Assert.Equal(plain.World.StateHash(), watched.World.StateHash());
        LocalGameService back = LocalGameService.Open(SaveFile.FromBytes(watched.Save("phone", 1).ToBytes()), TestPack.Modern);
        PriceAlertView alert = Assert.Single(await back.GetPriceAlertsAsync());
        Assert.Equal((2, "peach", now * 5, true), (alert.Number, alert.About, alert.Price, alert.Rises));
        Assert.True((await back.AddPriceAlertAsync("peach", now * 6)).Accepted);
        Assert.Equal(3, (await back.GetPriceAlertsAsync())[1].Number);
    }

    [Fact]
    public async Task Skipping_stops_at_an_alert_only_if_the_player_wants_that()
    {
        foreach (bool stop in new[] { true, false })
        {
            LocalGameService game = NewGame();
            await game.AddPriceAlertAsync("peach", await PriceAsync(game, "peach") * 1005 / 1000);
            await game.AddPriceAlertAsync("peach", await PriceAsync(game, "peach") * 995 / 1000);
            AwayReport report = game.SkipToNextQuarter(stop);
            Assert.Contains(report.Yours, item => item.Topic == NoticeTopic.PriceAlert);
            if (stop) Assert.True(report.StoppedEarly && report.Days < 60);
            else Assert.Equal(2, report.Yours.Count(item => item.Topic == NoticeTopic.PriceAlert));
        }
    }

    [Fact]
    public async Task An_alert_is_set_seen_and_deleted_on_the_screen()
    {
        LocalGameService game = await Start();
        foreach (string place in new[] { "company:peach", "good:structural_steel", "company:gold_fund" })
        {
            _app.Show(place);
            string about = place.StartsWith("good:") ? place : place.Substring("company:".Length);
            await ((RowItem)(await Front()).Items.Single(item => item.Key == "alert")).Tap!.Run();
            Page sheet = await Front();
            Assert.Equal("Price alert", sheet.Title);
            Assert.Equal("Enter a price such as 12.50.", await Tap("Set alert"));
            await Tap("+5%");
            Assert.True((await Front()).Items.OfType<ChipsItem>().Single().Choices.Single(chip => chip.Label == "+5%").Selected);
            Assert.StartsWith("You will hear when", await Tap("Set alert"));
            Assert.Null((await _app.BuildAsync()).Sheet);
            Assert.StartsWith("Waiting for $", ((RowItem)(await Front()).Items.Single(item => item.Key == "alert")).Detail);
            Assert.Contains(await game.GetPriceAlertsAsync(), alert => alert.About == about && alert.Rises);
        }
        _app.Show("alerts");
        Assert.Equal(3, (await Front()).AllButtons().Count(button => button.Label == "Delete this alert"));
        await ((RowItem)(await Front()).Items.Single(item => item.Key == "open 2")).Tap!.Run();
        Assert.Equal("Structural steel", (await Front()).Title);
        _app.Show("alerts");
        for (int left = 2; left >= 0; left--)
        {
            Assert.Equal("The alert is deleted.", await Tap("Delete this alert"));
            Assert.Equal(left, (await game.GetPriceAlertsAsync()).Count);
        }
        Assert.Contains((await Front()).Items, item => item.Key == "none");
    }

    // ---- Notifications --------------------------------------------------------------------------------------

    [Fact]
    public void What_the_phone_tells_is_what_happens()
    {
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var session = new GameSession(TestPack.Modern, new SaveStore(Path.Combine(_folder, "seed" + seed)), "phone", () => _now, Path.Combine(_folder, "shared"));
            session.Start(seed, new RunRules { Start = "graduate" });
            LocalGameService game = session.Game!;
            game.SkipToNextQuarter();
            game.CatchUpAllowed = true;
            session.Pause();
            ulong before = game.World.StateHash();
            AwayForecast forecast = session.Foresee()!;
            Assert.Equal(before, game.World.StateHash());
            Assert.Equal(_now, forecast.From);
            Assert.True(forecast.Until <= _now + 7 * Day && (forecast.StoppedEarly || forecast.Days.Count == 7));
            _now += 30 * Day;
            session.ComeBack();
            Assert.Equal(forecast.Ends, game.World.Today);
            Assert.Equal(forecast.StoppedEarly, session.Away!.StoppedEarly);
            Assert.Equal(session.Away.Yours.Concat(session.Away.News).Select(item => item.Text).Order(), forecast.Items.Select(item => item.Item.Text).Order());
            Assert.Equal(forecast.Days.Count, session.Away.Days);
        }
    }

    [Fact]
    public async Task Coming_back_halfway_finds_what_the_phone_said_so_far()
    {
        LocalGameService game = await Start();
        await game.AddPriceAlertAsync("peach", await PriceAsync(game, "peach") * 1002 / 1000);
        await game.AddPriceAlertAsync("peach", await PriceAsync(game, "peach") * 998 / 1000);
        _settings.Notes = game.CatchUpAllowed = true;
        await _app.LeaveAsync(_now);
        PhoneNote told = _phone.Planned.Single(note => note.Title == "Price alert");
        Assert.False(told.Quiet);
        Assert.Equal(0, (told.At - _now) % Hour);
        _now = told.At - 1;
        _app.ComeBack();
        Assert.Empty(_phone.Planned);
        Assert.Equal(2, (await game.GetPriceAlertsAsync()).Count);

        // The part of an hour that had passed starts again, so the same thing is at most an hour later.
        _session.Away = null;
        await _app.LeaveAsync(_now);
        PhoneNote again = _phone.Planned.Single(note => note.Title == "Price alert");
        Assert.Equal(told.Text, again.Text);
        Assert.InRange(again.At, told.At, told.At + Hour);
        _now = again.At;
        _app.ComeBack();
        Assert.True(_session.Away!.StoppedEarly);
        Page away = await Front();
        Assert.Contains(away.Items.OfType<CardItem>(), card => card.Title == "Time stopped for your price alert" && card.Detail == told.Text);
    }

    [Fact]
    public void Small_things_of_a_day_come_together_and_switches_are_followed()
    {
        var day = GameDate.Of(2027, 3, 1);
        var forecast = new AwayForecast { From = 0, Until = 7 * Day, Ends = GameDate.Of(2027, 3, 8) };
        void Add(long hour, NewsGroup group, NoticeTopic topic, NoticeKind kind, string text, string about = "") =>
            forecast.Items.Add(new ForeseenNews(hour * Hour, GameDate.FromDayNumber(day.DayNumber + hour / 24), new NewsItem { Date = day, Group = group, Topic = topic, Kind = kind, Text = text, Company = about }));
        Add(9, NewsGroup.You, NoticeTopic.Orders, NoticeKind.Info, "Order one.", "peach");
        Add(10, NewsGroup.You, NoticeTopic.Living, NoticeKind.Quiet, "Food.");
        Add(11, NewsGroup.Economy, NoticeTopic.Orders, NoticeKind.Info, "Rates.");
        Add(12, NewsGroup.You, NoticeTopic.Family, NoticeKind.Info, "A birthday.");
        Add(13, NewsGroup.You, NoticeTopic.PriceAlert, NoticeKind.Info, "Medlarine rose.", "peach");
        Add(14, NewsGroup.Companies, NoticeTopic.Orders, NoticeKind.Info, "Results.", "peach");
        Add(15, NewsGroup.You, NoticeTopic.Dividends, NoticeKind.Income, "Dividend.", "peach");
        Add(30, NewsGroup.You, NoticeTopic.Work, NoticeKind.Income, "Pay.");
        Add(60, NewsGroup.You, NoticeTopic.Living, NoticeKind.Urgent, "You could not pay.");
        for (int i = 1; i <= 7; i++) forecast.Days.Add(new ForeseenDay(i * Day, GameDate.FromDayNumber(day.DayNumber + i), Money.Zero));

        Assert.Empty(NotePlan.Make(forecast, _settings, "r"));
        _settings.Notes = true;
        List<PhoneNote> notes = NotePlan.Make(forecast, _settings, "r");
        Assert.Equal(new[] { 13 * Hour, 15 * Hour, 60 * Hour, 7 * Day }, notes.Select(note => note.At));
        Assert.Equal(new[] { false, true, false, true }, notes.Select(note => note.Quiet));
        Assert.Equal(new[] { "r|company:peach", "r|" + Routes.NewsOf(day), "r|" + Routes.For(NoticeTopic.Living, ""), "r|" }, notes.Select(note => note.Opens));
        Assert.Equal("Order one.\nA birthday.\nResults.\nAnd 1 more.", notes[1].Text);
        Assert.Equal("Mar 1, 2027 in your game", notes[1].Title);
        Assert.Contains("Mar 8, 2027", notes[3].Text);

        _settings.Tell(NoteKind.Money, true);
        Assert.Contains(NotePlan.Make(forecast, _settings, "r"), note => note.Title == "Your job" && note.Text == "Pay." && note.At == 30 * Hour);
        foreach (NoteKind kind in Enum.GetValues<NoteKind>()) _settings.Tell(kind, false);
        Assert.Empty(NotePlan.Make(forecast, _settings, "r"));
        DeviceSettings read = DeviceSettings.Read(_settings.Write());
        Assert.True(read.Notes && Enum.GetValues<NoteKind>().All(kind => !read.Tells(kind)));
        Assert.True(new DeviceSettings().Tells(NoteKind.Prices) && !new DeviceSettings().Tells(NoteKind.Money) && !new DeviceSettings().Notes);
        Assert.True(DeviceSettings.Read("").Tells(NoteKind.Life));
    }

    [Fact]
    public async Task The_settings_page_asks_once_and_says_what_is_missing()
    {
        LocalGameService game = await Start();
        _app.Show("settings");
        await ((RowItem)(await Front()).Items.Single(item => item.Key == "notifications")).Tap!.Run();
        Assert.Equal("Notifications", (await Front()).Title);
        Assert.DoesNotContain((await Front()).Items, item => item.Key.StartsWith("kind "));
        await Tap("Notifications");
        Assert.Equal(1, _phone.Asked);
        Assert.True(_settings.Notes);
        _phone.Permission = NotePermission.Denied;
        await Tap("Open settings");
        Assert.Equal(1, _phone.OpenedSettings);
        _phone.Permission = NotePermission.Allowed;
        Assert.True(game.CatchUpAllowed);
        Assert.DoesNotContain((await Front()).Items, item => item is CardItem);
        game.CatchUpAllowed = false;
        await Tap("Let time pass");
        Assert.True(game.CatchUpAllowed);
        Assert.DoesNotContain((await Front()).Items, item => item is CardItem);
        await Tap("Money in and out");
        Assert.True(_settings.Tells(NoteKind.Money));
        await _app.LeaveAsync(_now);
        Assert.NotEmpty(_phone.Planned);
        await Tap("Notifications");
        Assert.Empty(_phone.Planned);
        await Tap("Notifications");
        Assert.Equal(1, _phone.Asked);
        game.CatchUpAllowed = false;
        await _app.LeaveAsync(_now);
        Assert.Empty(_phone.Planned);
    }

    [Fact]
    public async Task A_tapped_notification_opens_its_place_even_from_a_cold_start()
    {
        await Start();
        string run = _session.RunId;
        _session.Close();
        await Start(9);
        Assert.Equal("", _app.OpenNote(run + "|company:peach"));
        Assert.Equal(run, _session.RunId);
        Assert.Equal("Medlarine", (await Front()).Title);
        _app.OpenNote(run + "|firm:12345");
        Assert.Equal("News", (await Front()).Title);
        _app.OpenNote(run + "|");
        await Front();

        GameSession later = NewSession();
        AppScreens app = NewApp(later);
        await app.BuildAsync();
        _session.Close();
        Assert.Equal("", app.OpenNote(run + "|good:structural_steel"));
        Assert.Equal("Structural steel", (await app.BuildAsync()).Page.Title);
        Assert.Contains("not on this iPhone", app.OpenNote("gone|news"));
        Assert.Equal("", app.OpenNote("nonsense"));
        Assert.Equal(run, later.RunId);
    }

    [Fact]
    public async Task A_tapped_notification_shows_its_page_and_not_the_summary_of_the_time_away()
    {
        await Start();
        LocalGameService game = _session.Game!;
        game.CatchUpAllowed = true;
        _session.Away = game.SkipToNextQuarter();
        Assert.NotNull((await _app.BuildAsync()).Sheet);
        long day = game.World.Today.DayNumber - 3;
        _app.OpenNote(_session.RunId + "|news:" + day);
        AppFrame frame = await _app.BuildAsync();
        Assert.Null(frame.Sheet);
        Assert.Equal(GameDate.FromDayNumber(day).Words, frame.Page.Title);
        Assert.Contains(frame.Page.Items, item => item.Key == "all");
    }

    [Fact]
    public async Task Every_line_of_news_and_every_message_in_the_game_leads_somewhere()
    {
        await Start();
        LocalGameService game = _session.Game!;
        await _app.BuildAsync();
        int opened = 0, seen = 0;
        for (int i = 0; i < 60 * 24; i++)
        {
            game.Step();
            AppFrame frame = await _app.BuildAsync();
            if (frame.News.Length == 0) continue;
            seen++;
            if (frame.NewsOpens == null) continue;
            await frame.NewsOpens.Run();
            opened++;
            Assert.NotEqual("", (await _app.BuildAsync()).Page.Title);
            _app.Show("home");
        }
        Assert.True(seen > 3 && opened >= seen - 1, opened + " of " + seen);
        foreach (NewsGroup group in Enum.GetValues<NewsGroup>())
        {
            foreach (NewsItem item in (await game.GetNewsAsync(group)).Take(40))
            {
                Assert.NotEqual("", Routes.For(item));
                _app.OpenNote(_session.RunId + "|" + Routes.For(item));
                Assert.NotEqual("", (await _app.BuildAsync()).Page.Title);
            }
        }
    }

    [Fact]
    public async Task What_a_rival_says_and_what_there_is_to_decide_opens_that_page()
    {
        await Start();
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(20_000_000)));
        game.Pass(24 * 120);
        foreach (NoticeTopic topic in new[] { NoticeTopic.Rival, NoticeTopic.Choice })
        {
            NewsItem news = (await game.GetNewsAsync(NewsGroup.You)).First(item => item.Topic == topic && item.Company.Length > 0);
            _app.OpenNote(_session.RunId + "|" + Routes.For(news));
            Page page = (await _app.BuildAsync()).Page;
            Assert.Equal((topic == NoticeTopic.Rival ? "rival:" : "choice:") + news.Company, page.Subject);
            Assert.DoesNotContain(page.Items, item => item.Key == "gone");
        }
    }

    /// <summary>Every place that news can lead to must open, or a tapped notification would show an error.</summary>
    [Fact]
    public async Task Every_kind_of_news_leads_to_a_page_that_opens()
    {
        await Start();
        foreach (NoticeTopic topic in Enum.GetValues<NoticeTopic>())
        {
            foreach (string about in new[] { "", "peach", "7", "good:structural_steel", "nobody" })
            {
                Assert.Equal("", _app.OpenNote(_session.RunId + "|" + Routes.For(topic, about)));
                Assert.NotEqual("", (await _app.BuildAsync()).Page.Title);
            }
        }
    }

    // ---- The widget -----------------------------------------------------------------------------------------

    [Fact]
    public async Task The_widget_gets_one_entry_for_every_day_that_passes()
    {
        LocalGameService game = await Start();
        TestPackRun(game, 24 * 5);
        game.CatchUpAllowed = true;
        await _app.LeaveAsync(_now);
        JObject shown = JObject.Parse(_phone.Shown);
        AwayForecast forecast = _session.Foresee()!;
        var entries = (JArray)shown["entries"]!;
        Assert.Equal(1 + forecast.Days.Count, entries.Count);
        Assert.Equal(new[] { _now }.Concat(forecast.Days.Select(day => day.At)), entries.Select(entry => (long)entry["at"]!));
        Assert.Equal(Words.Money((await game.GetWorthAsync()).Now), (string?)entries[0]["worth"]);
        Assert.Equal(Words.Money(forecast.Days[^1].Worth), (string?)entries.Last!["worth"]);
        Assert.All(entries, entry =>
        {
            Assert.InRange(entry["line"]!.Count(), 2, 61);
            Assert.All(entry["line"]!, point => Assert.InRange((int)point, 0, 1000));
            Assert.InRange(entry["next"]!.Count(), 0, 3);
        });
        Assert.Equal(Theme.Color(Ink.Up, _settings.Colors), (int)shown["up"]!);
        Assert.True(_phone.Shown.Length < 20_000);
        Assert.Equal(_session.RunId, _settings.WidgetRun);
        Assert.Equal(_settings.WidgetRun, DeviceSettings.Read(_settings.Write()).WidgetRun);

        // The game standing still leaves one entry. A deleted run leaves none, however the app is left.
        game.CatchUpAllowed = false;
        await _app.LeaveAsync(_now);
        Assert.Single(JObject.Parse(_phone.Shown)["entries"]!);
        _session.Close();
        await _app.LeaveAsync(_now);
        Assert.NotEqual("", _phone.Shown);
        _session.Delete(1);
        await _app.LeaveAsync(_now);
        Assert.Equal("", _phone.Shown);
        Assert.Equal("", _settings.WidgetRun);
    }

    [Fact]
    public async Task The_widget_never_breaks_on_strange_names()
    {
        Assert.Equal("", _session.Start(3, new RunRules { Start = "graduate" }));
        string data = await WidgetData.MakeAsync(_session.Game!, new AwayForecast(), _now, ColorChoice.GreenRed);
        Assert.Equal(1, (int)JObject.Parse(data)["version"]!);
        Assert.Equal("a\"b\\c\nd\u0001é", (string?)JToken.Parse(WidgetData.Quoted("a\"b\\c\nd\u0001é")));
    }

    private static void TestPackRun(LocalGameService game, int hours)
    {
        for (int hour = 0; hour < hours; hour++) game.Step();
    }

    private sealed class FakePhone : IPhoneNotes, IPhoneWidget
    {
        public int Asked, OpenedSettings;
        public IReadOnlyList<PhoneNote> Planned = Array.Empty<PhoneNote>();
        public string Shown = "";

        public NotePermission Permission { get; set; }
        public void Ask() => Asked++;
        public void OpenSettings() => OpenedSettings++;
        public void Plan(IReadOnlyList<PhoneNote> notes) => Planned = notes;
        public void Show(string data) => Shown = data;
        void IPhoneNotes.Clear() => Planned = Array.Empty<PhoneNote>();
        void IPhoneWidget.Clear() => Shown = "";
    }
}
