using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>The reports that a test build sends by itself: at the right time, about the right time, and without a name.</summary>
public sealed class ReportTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
    private readonly FeedbackTests.FakeMail _mail = new();
    private readonly DeviceSettings _settings = new() { Tips = false };
    private readonly FeedbackBox _box;
    private readonly GameSession _session;
    private GameDate _today = GameDate.Of(2027, 1, 13); // A Wednesday.
    private ReportBook _book;
    private AppScreens _app;
    private ulong _seed = 5;

    private readonly Xunit.Abstractions.ITestOutputHelper _output;

    public ReportTests(Xunit.Abstractions.ITestOutputHelper output)
    {
        _output = output;
        _session = new GameSession(TestPack.Modern, new SaveStore(Path.Combine(_folder, "saves")), "phone", () => 1_000_000, Path.Combine(_folder, "shared"));
        _box = new FeedbackBox(Path.Combine(_folder, "feedback.json"), _mail, () => 1_000_000, "0.27.1", "iPhone, iOS");
        _book = new ReportBook(() => _today, "0.27.1");
        _app = NewApp();
    }

    private AppScreens NewApp() => new(_session, _settings, PageTests.Guide, new AppTools { NewSeed = () => _seed++, Feedback = _box, Reports = _book, Version = "0.27.1" });

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private string[] Waiting() => _box.Waiting.Select(note => note.Text).ToArray();

    private async Task<Page> Front()
    {
        AppFrame frame = await _app.BuildAsync();
        return frame.Sheet ?? frame.Page;
    }

    private async Task<string> Tap(string label, string? key = null)
    {
        Page page = await Front();
        return await (key == null ? page.AllButtons() : page.Items.Single(item => item.Key == key).Buttons).First(button => button.Label == label).Run();
    }

    private async Task StartRun()
    {
        await Tap("Change", "beginning");
        await Tap("Pick", "start fresh_start");
        await Tap("Start playing");
    }

    private async Task Visit(string place, int milliseconds)
    {
        _app.Show(place);
        await Front();
        _app.Played(milliseconds);
    }

    [Fact]
    public async Task Each_day_week_and_month_gets_a_report_of_its_own_and_only_once()
    {
        _book.Opened();
        await Front();
        await StartRun();
        await Front(); // The run opens on its first page.
        await Visit("market", 60_000);
        await _app.LeaveAsync(1_000_000);
        Assert.False(_book.Update(_box, true));
        Assert.Empty(Waiting());

        _today = GameDate.Of(2027, 1, 14);
        Assert.True(_book.Update(_box, true));
        Assert.False(_book.Update(_box, true));
        string day = Assert.Single(Waiting());
        Assert.StartsWith("DAILY REPORT, Jan 13, 2027\nVersion 0.27.1\n", day);
        Assert.Contains("the stock market: 1, 60, 0, 0, 0", day);
        Assert.Contains("seed: 5", day);
        Assert.Contains("began as: fresh_start", day);
        Assert.Contains("shares listed, gone, halted: ", day);
        Assert.DoesNotContain(_session.Game!.World.Actors.NameOf(_session.Game.World.Player), day);

        // Nobody played on Thursday, so there is nothing to tell about it.
        _today = GameDate.Of(2027, 1, 18);
        _book.Update(_box, true);
        Assert.Equal(2, Waiting().Length);
        Assert.StartsWith("WEEKLY REPORT, Jan 13, 2027 to Jan 17, 2027\n", Waiting()[1]);

        _today = GameDate.Of(2027, 2, 1);
        _book.Update(_box, true);
        Assert.Equal(3, Waiting().Length);
        Assert.StartsWith("MONTHLY REPORT, Jan 13, 2027 to Jan 31, 2027\n", Waiting()[2]);
        Assert.Contains("the stock market: 1, 60, 0, 0, 0", Waiting()[2]);

        await _box.UpdateAsync();
        Assert.Equal("report", (string?)Assert.Single(_mail.Sent)["kind"]);
    }

    [Fact]
    public async Task It_tells_what_is_used_what_is_not_and_what_got_in_the_way()
    {
        await Front();
        await StartRun();
        await Front(); // The run opens on its first page.
        await Visit("market", 30_000);
        await Visit("journal", 1_500);
        await Visit("credit", 9_000);
        Assert.False((await _app.Kit.SubmitAsync(new Sim.World.BuyLot(-1, Money.FromUnits(5), Money.Zero, 0, false))).Accepted);
        string text = _book.SoFar(_session.Game);
        string used = text[text.IndexOf("\nUSED", StringComparison.Ordinal)..text.IndexOf("\nNOT OPENED", StringComparison.Ordinal)], unused = text[text.IndexOf("\nNOT OPENED", StringComparison.Ordinal)..text.IndexOf("\nREFUSED", StringComparison.Ordinal)];
        Assert.Contains("the stock market: 1, 30, 0, 0, 0", used);
        Assert.Contains("your trade journal: 1, 1, 0, 1, 0", used);
        Assert.True(used.IndexOf("the stock market", StringComparison.Ordinal) < used.IndexOf("your trade journal", StringComparison.Ordinal));
        Assert.Contains("  the news\n", unused);
        Assert.Matches("owning a bank \\(out of reach, it takes about ", unused);
        Assert.DoesNotContain("  the stock market\n", unused);
        Assert.Matches("1x BuyLot on credit: [A-Z]", text);
        Assert.DoesNotMatch("BuyLot on credit: [^\n]*[0-9]", text);
    }

    [Fact]
    public async Task Every_part_of_the_run_is_watched_and_what_looks_wrong_stands_first()
    {
        await Front();
        await StartRun();
        await Front(); // The run opens on its first page.
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        Assert.Contains("LOOKS WRONG (times, the largest one)\n  nothing\n", _book.SoFar(game));

        game.Pass(24 * 40);
        Assert.True(world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(5_000_000))).Accepted);
        game.Pass(24);
        Company company = world.Companies.Companies.First(c => c.State == CompanyState.Listed && c.Settings.Risk <= Fix.One);
        foreach (Command command in new Command[] { new OpenBrokerage(Money.FromUnits(1_000_000)), new PlaceOrder(company.Settings.Id, TradeSide.Buy, TradeType.Market, 100, 0, false) }) Assert.True((await game.SubmitAsync(command)).Accepted);
        game.Pass(24 * 3);
        Assert.True((await game.SubmitAsync(new PlaceOrder(company.Settings.Id, TradeSide.Sell, TradeType.Market, 100, 0, false))).Accepted);
        game.Pass(24 * 3);
        string text = _book.SoFar(game);
        _output.WriteLine(text);
        Assert.Contains("\nDAYS ON WHICH THE NET WORTH CHANGED BY 20% OR MORE", text);
        Assert.Matches("to \\$5[^\n]* million, most of it cash, savings and debts", text);
        Assert.Matches("  money out: Living \\$[1-9]", text);
        Assert.Contains("  trades: Share, Buy 1; ", text);
        Assert.Matches("closed with a (gain|loss) 1", text);
        Assert.Matches("game days 47", text);
        Assert.Matches("inflation, least -?[0-9.]+%", text);
        foreach (string title in new[] { "WHAT THE PLAYER OWNS", "THE PLAYER'S LIFE", "THE WORLD", "WHAT HAPPENED IN THE RUN" }) Assert.Contains("\n" + title, text);

        // The same things are still known after the app was closed.
        string kept = ReportBook.Read(_book.Write(), () => _today, "0.27.1").SoFar(null);
        Assert.Equal(text, kept);
        Assert.True(text.Length < 16_000, text.Length + " letters");
    }

    [Fact]
    public async Task Property_and_goods_in_other_countries_are_in_the_report()
    {
        await Front();
        await StartRun();
        await Front();
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        _book.SoFar(game); // From here on it is watched.
        Assert.True(world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(50_000_000))).Accepted);
        Assert.True((await game.SubmitAsync(new BuyGoods("grain", "south", 200_000))).Accepted);
        Assert.True((await game.SubmitAsync(new BuyAbroad("motors", "west", "DEU", "plane", 5_000))).Accepted);
        Assert.True((await game.SubmitAsync(new SendAbroad("grain", "south", "JPN", "ship", 100_000))).Accepted);
        int city = world.Estate.Map.States[world.Estate.Map.Nations.First(n => world.Estate.Map.States[n.State].Name == "Germany").State].Cities[0];
        var estate = world.Estate;
        var lot = Enumerable.Range(estate.Map.Cities[city].First, Tycoon.Sim.Property.MapSettings.PerCity).SelectMany(estate.Lots.In).Select(estate.Of)
            .First(item => item.Building >= 0 && item.Owner == null && estate.AuctionOf(item.Lot) == null && !world.IsWorkedOn(item.Lot) && estate.ListingOf(item).Asking < Money.FromUnits(20_000_000));
        Assert.True((await game.SubmitAsync(new BuyLot(lot.Lot, estate.ListingOf(lot).Asking, Money.Zero, 0, false))).Accepted);
        Assert.Contains("loads from other countries, to them, for businesses, late, what they cost: 1, 1, 0, ", _book.SoFar(game));
        game.Pass(24 * 90);
        string text = _book.SoFar(game);
        _output.WriteLine(text);
        Assert.Matches("  in Germany, buildings and lots, worth, last month's rent and costs: 1, \\$[1-9]", text);
        Assert.Matches("\n  goods abroad: [^\n]*loads from Germany by plane 1", text);
        Assert.Matches("\n  goods abroad: [^\n]*loads to Japan by ship 1", text);
        Assert.Matches("loads arrived (on time|late) [12]", text);
        Assert.Matches("goods in other countries against home, least [0-9.]+%", text);
        foreach (string wrong in new[] { "too dear", "should have arrived", "days late" }) Assert.DoesNotContain(wrong, text);
        Assert.True(text.Length < 16_000, text.Length + " letters");
    }

    [Fact]
    public async Task The_players_own_orders_that_move_a_price_a_lot_are_listed_the_furthest_first()
    {
        await Front();
        await StartRun();
        await Front(); // The run opens on its first page.
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        Assert.DoesNotContain("OWN ORDERS", _book.SoFar(game));
        var gift = new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(900_000_000_000));
        Assert.True(world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, gift).Accepted);
        Do(new OpenBrokerage(Money.FromUnits(900_000_000_000)));
        do world.Tick();
        while (world.Hour != 11 || world.Today.IsWeekend);

        Company[] calm = world.Companies.Companies.Where(c => c.State == CompanyState.Listed && c.Settings.Risk <= Fix.FromInt(2)).OrderBy(c => Exchange.Cost(Book(c).Last, Book(c).Shares).Cents).ToArray();
        long large = Book(calm[^1]).NormalVolume / 1_000, some = Book(calm[^2]).NormalVolume * 3, many = Book(calm[5]).NormalVolume * 3;
        Buy(calm[^1], large);
        Buy(calm[^2], some);
        Buy(calm[5], many);
        _app.Played(16);

        string text = _book.SoFar(game);
        string[] lines = text[text.IndexOf("\nOWN ORDERS", StringComparison.Ordinal)..].Split('\n')[2..4];
        Assert.Matches("^  [A-Z][a-z]{2} [0-9]+, 2[0-9]{3} 11:00, .+, bought [0-9,]+ \\([0-9.]+ usual days\\), [0-9.]+ to [0-9.]+, \\+[0-9.]+%$", lines[0]);
        foreach (Company moved in new[] { calm[5], calm[^2] }) Assert.Single(lines, line => line.Contains(moved.Settings.Name + ", bought"));
        Assert.True(Percent(lines[0]) >= Percent(lines[1]) && Percent(lines[1]) >= 1, string.Join("\n", lines));
        Assert.DoesNotContain(calm[^1].Settings.Name + ", bought", text);
        Assert.Contains("orders that moved a price 1% or more: 2\n", text);
        Assert.Empty(game.Moves.Take());

        // They are still there after the app was closed.
        Assert.Contains(lines[0], ReportBook.Read(_book.Write(), () => _today, "0.28.0").SoFar(null));

        static double Percent(string line) => double.Parse(line[(line.LastIndexOf('+') + 1)..^1], System.Globalization.CultureInfo.InvariantCulture);
        Listing Book(Company company) => world.Exchange.Listings[company.Listing];
        void Do(Command command) => Assert.True(world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command).Accepted);
        void Buy(Company company, long shares) => Do(new PlaceOrder(company.Settings.Id, TradeSide.Buy, TradeType.Market, shares, 0, false));
    }

    [Fact]
    public void Slow_frames_and_faults_are_counted_and_everything_survives_a_restart()
    {
        for (int i = 0; i < 9; i++) _book.Frame("town", 16.6);
        _book.Frame("town", 80);
        _book.Time("page market", 12, 33);
        _book.Broke("town", "It broke.\nin MapView");
        _book.Broke("town", "It broke.\nin MapView");
        _book.Most("most memory, MB", 700);
        _book.Most("most memory, MB", 500);
        _book.Opened();
        string text = _book.SoFar(null);
        Assert.Contains("  town: 10, 22.9, 80, 1\n", text);
        Assert.Contains("  market: 1, 12.0, 12, 0\n", text);
        Assert.Contains("  2x on town: It broke.\n    in MapView\n", text);
        Assert.Contains("  most memory, MB: 700\n", text);

        // It was never left, so it must have crashed.
        _book = ReportBook.Read(_book.Write(), () => _today, "0.28.0");
        Assert.Equal(text.Replace("Version 0.27.1", "Version 0.28.0"), _book.SoFar(null));
        _book.Opened();
        Assert.Contains("closed by a crash or by the phone: 1\n", _book.SoFar(null));
        Assert.Contains("opened with version 0.27.1: 1\n", _book.SoFar(null));

        // Whatever is in the file, the app starts.
        foreach (string broken in new[] { "", "\n\n", "since\t", "since\tx\nuse\ta\nfault\t\t\t\ntime\ta\t1\t1\tNaN\t", "since\t99999999999999999999\n", string.Join("\n", Enumerable.Repeat("since\t5", 9)) })
            Assert.StartsWith("WEEKLY REPORT", ReportBook.Read(broken, () => _today, "1.0").SoFar(null));
    }

    [Fact]
    public void A_new_fault_is_told_at_once_but_the_same_one_only_once_a_day()
    {
        _book.Opened();
        Assert.False(_book.Update(_box, true, null, 100));
        _book.Broke("order", "A trade could not be paid: 1,234.\nat Settle");
        _book.Broke("order", "Cannot draw.\nat Begin");
        Assert.False(_book.Update(_box, true, null, 101));
        Assert.False(_book.Update(_box, true, null, 120));
        for (int i = 0; i < 50; i++) _book.Broke("desk", "A trade could not be paid: " + i + ".\nat Settle");
        Assert.True(_book.Update(_box, true, null, 121.5));
        string told = Assert.Single(Waiting());
        Assert.StartsWith("REPORT ABOUT A FAULT, Jan 13, 2027\nVersion 0.27.1\n", told);
        Assert.Contains("1x on order: A trade could not be paid: 1,234.", told);
        Assert.Contains("1x on order: Cannot draw.", told);

        // The same again, also after the app was closed, says nothing new.
        _book = ReportBook.Read(_book.Write(), () => _today, "0.27.1");
        _book.Broke("desk", "A trade could not be paid: 99.\nat Settle");
        for (int i = 0; i < 100; i++) _book.Update(_box, true, null, i);
        Assert.Single(Waiting());

        // At most three a day, whatever breaks.
        for (int i = 0; i < 9; i++)
        {
            _book.Broke("market", "Another fault " + (char)('a' + i));
            _book.Update(_box, true, null, 200 + i * 50);
            _book.Update(_box, true, null, 230 + i * 50);
        }
        Assert.Equal(ReportBook.MostAboutFaults, Waiting().Length);

        // One that came just before the app closed is told the next time.
        _today = _today.AddDays(1);
        _book.Update(_box, true, null, 1_000);
        int before = Waiting().Length;
        _book.Broke("desk", "A trade could not be paid: 99.\nat Settle");
        _book = ReportBook.Read(_book.Write(), () => _today, "0.27.1");
        _book.Update(_box, true, null, 3);
        Assert.True(_book.Update(_box, true, null, 24));
        Assert.Equal(before + 1, Waiting().Length);
    }

    [Fact]
    public async Task A_report_goes_out_once_for_each_request()
    {
        await Front();
        await StartRun();
        await Front();
        _book.Asked(0);
        Assert.False(_book.Update(_box, true, _session.Game, 1));
        _book.Asked(7);
        Assert.True(_book.Update(_box, true, _session.Game, 2));
        string sent = Assert.Single(Waiting());
        Assert.StartsWith("REPORT ON REQUEST 7, this week, Jan 13, 2027\n", sent);
        Assert.Contains("seed: 5", sent);

        _book = ReportBook.Read(_book.Write(), () => _today, "0.27.1");
        _book.Asked(7);
        Assert.False(_book.Update(_box, true, _session.Game, 3));
        Assert.Single(Waiting());
        _book.Asked(8);
        _book.Update(_box, false, _session.Game, 4);
        _book.Update(_box, true, _session.Game, 5);
        Assert.Single(Waiting()); // Reports were off when it came.

        // On the start page it waits for a run, because it only knows old numbers there. In the end it says so.
        Assert.DoesNotContain("No run is open", sent);
        _book.Asked(9);
        Assert.False(_book.Update(_box, true, null, 6));
        Assert.True(_book.Update(_box, true, _session.Game, 7));
        Assert.Equal(2, Waiting().Length);
        _book.Left(_session.Game);
        _book.Asked(10);
        Assert.False(_book.Update(_box, true, null, 8));
        Assert.False(_book.Update(_box, true, null, 7 + ReportBook.SecondsForRun));
        Assert.True(_book.Update(_box, true, null, 8 + ReportBook.SecondsForRun));
        Assert.Contains(Waiting(), text => text.StartsWith("REPORT ON REQUEST 10,") && text.Contains("No run is open. Its numbers are from when one was last open.\n") && text.Contains("seed: 5"));
    }

    [Fact]
    public async Task Nothing_is_sent_for_a_child_or_by_a_player_who_turned_it_off_or_from_a_build_for_players()
    {
        await Front();
        await StartRun();
        await Front(); // The run opens on its first page.
        await Visit("settings", 10_000);
        await Tap("Open", "report");
        Assert.True((await Front()).Items.OfType<ToggleItem>().Single().On);
        await Tap("Send reports by itself");
        Assert.False(_settings.Reports);
        Assert.False(DeviceSettings.Read(_settings.Write()).Reports);
        _today = _today.AddDays(1);
        Assert.True(_book.Update(_box, _settings.Reports));
        Assert.Empty(Waiting());

        await Tap("Send now");
        Assert.StartsWith("WEEKLY REPORT", Assert.Single(Waiting()));
        _box.Delete(_box.Waiting[0].Id);

        await Visit("market", 10_000);
        _box.IsClosed = true;
        _today = _today.AddDays(1);
        Assert.True(_book.Update(_box, true));
        _box.IsClosed = false;
        Assert.Empty(Waiting());

        var plain = new AppScreens(_session, new DeviceSettings(), PageTests.Guide, new AppTools { Feedback = _box });
        plain.Show("settings");
        Assert.DoesNotContain((await plain.BuildAsync()).Page.Items, item => item.Key == "report");
        plain.Show("report");
        Assert.DoesNotContain((await plain.BuildAsync()).Page.AllButtons(), button => button.Label == "Send now");
    }

    [Fact]
    public void A_long_time_without_internet_never_crowds_out_the_players_own_notes()
    {
        _box.Add(FeedbackKind.Idea, "More boats, please.", "", out _);
        for (int day = 0; day < 40; day++)
        {
            _book.Use("screen market");
            _today = _today.AddDays(1);
            _book.Update(_box, true);
        }
        Assert.Equal(ReportBook.MostWaiting, _box.Waiting.Count(note => note.Kind == FeedbackKind.Report));
        Assert.Equal(FeedbackKind.Idea, _box.Waiting[0].Kind);
        Assert.Contains("Feb 21, 2027", _box.Waiting[^1].Text);

        // A clock that was far ahead and is set right again must not stop the reports.
        _today = GameDate.Of(2027, 1, 20);
        Assert.True(_book.Update(_box, true));
        _book.Use("screen market");
        _today = GameDate.Of(2027, 1, 21);
        Assert.True(_book.Update(_box, true));
        Assert.StartsWith("DAILY REPORT, Jan 20, 2027\n", _box.Waiting[^1].Text);
    }

    /// <summary>A page that belongs to no part would look unused for ever.</summary>
    [Fact]
    public void Every_page_named_in_a_part_exists_and_belongs_to_one_part_only()
    {
        string source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppScreens.txt"));
        var pages = new HashSet<string>(Regex.Matches(source, "case \"([a-z]+)\"").Select(match => match.Groups[1].Value));
        string[] named = UsageLog.Parts.SelectMany(part => part.Pages).ToArray();
        Assert.Equal("", string.Join(" ", named.Except(pages)));
        Assert.Equal(named.Length, named.Distinct().Count());
        string[] everyday = { "profile", "settings", "statistics", "privacy", "versions", "report", "explain", "term", "warning", "result", "beginnings", "copies" };
        Assert.Equal("", string.Join(" ", pages.Except(named).Except(everyday).Order()));
    }
}
