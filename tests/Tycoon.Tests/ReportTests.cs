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
using Tycoon.Sim.Firms;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Listing = Tycoon.Sim.Markets.Listing;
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
    public async Task It_tells_what_happened_on_walks_without_any_names()
    {
        await Front();
        await StartRun();
        await Front();
        Assert.DoesNotContain("ON WALKS", _book.SoFar(_session.Game));
        var models = new WalkModels(File.ReadAllBytes(Path.Combine(WalkTests.Repository(), "app/Unity/Assets/Resources/Art/city-models.bytes")));
        TownView town = EstateReader.Town(_session.Game!.World, 480)!;
        var walk = new Walk(new WalkTown(town, models));
        Assert.Equal("walk in ranch country", WalkNotes.Doing(walk));
        walk.PushAhead = 1;
        for (int i = 0; i < 300; i++) walk.Step(1 / 30f);
        walk.PushAhead = 0;
        LotQuote lot = town.Lots.First(WalkHomePlan.Has);
        var home = new WalkHome(WalkHomePlan.Of(lot));
        walk.GoIn(new WalkInside(home, new WalkGlow(home), lot, walk));
        Assert.Equal("walk inside", WalkNotes.Doing(walk));
        for (int i = 0; i < 90; i++) walk.Step(1 / 30f);
        walk.Notes.Take(_app.Kit.Usage.Walked);
        walk.Notes.Take(_app.Kit.Usage.Walked); // What was told is not told again.
        string text = _book.SoFar(_session.Game), walks = text[text.IndexOf("\nON WALKS", StringComparison.Ordinal)..text.IndexOf("\nREFUSED", StringComparison.Ordinal)];
        Assert.Matches("seconds on foot (9|10)\\b", walks);
        Assert.Matches("seconds inside [23]\\b", walks);
        Assert.Matches("seconds in ranch country 1[23]\\b", walks);
        Assert.Matches("meters on foot [1-9]", walks);
        Assert.Contains("went into a home 1", walks);
        Assert.DoesNotContain("solid", walks);
        Assert.DoesNotContain("stuck", walks);
        Assert.DoesNotContain(lot.Address, walks);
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
    public async Task Fancy_things_and_dealerships_are_in_the_report_and_it_stays_short()
    {
        await Front();
        await StartRun();
        await Front(); // The run opens on its first page.
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        _book.SoFar(game);
        CommandResult gift = world.Submit(world.GameOwner, world.Actors.LastNumber(world.GameOwner) + 1, new OwnerAction(OwnerReason.Test, new GiveMoney(world.Player, GameWorld.MostByHand)));
        Assert.True(gift.Accepted, gift.Message);
        game.Pass(24);
        async Task Do(Command command)
        {
            CommandResult result = await game.SubmitAsync(command);
            Assert.True(result.Accepted, result.Message);
        }
        foreach (DealerKind dealer in world.Settings.Things!.Dealers)
            if (dealer.Business.Length > 0) await Do(new FoundFirm(dealer.Business, world.Goods.Settings.Regions[0].Id, "Zebra " + dealer.Id, world.Firms.Settings.Find(dealer.Business)!.SiteCost * Fix.FromInt(4), 0));
        await Do(new BuyThing("smallbatch"));
        foreach (ThingKind kind in world.Settings.Things.Kinds) await Do(new BuyThing(kind.Id));
        await Do(new SellThing(world.Things.First(thing => thing.Kind == "scooter").Number));
        await Do(new RestOnBoard(world.Things.First(thing => thing.Kind == "moonhouse").Number));
        await Do(new ThrowParty(world.Things.First(thing => thing.Kind == "island").Number));
        for (int i = 0; i < 14; i++)
        {
            game.Pass(24 * 30);
            _book.SoFar(game);
        }
        await Do(new BuyThing("sports"));

        string text = _book.SoFar(game);
        _output.WriteLine(text);
        Assert.Contains("boats, cars and other things, 83 of 81 kinds: moonhouse $", text);
        Assert.Contains("and 51 more kinds", text);
        Assert.Contains("pays what dealers pay at: cardealer, bikedealer, boatdealer, aircraftdealer, jeweler, auctionhouse", text);
        foreach (string fact in new[] { "Motorcycle, bought 11", "Motorcycle, sold 1", "Bottle, bought 7", "weeks off on them 1", "parties on them 1", "bought for what dealers pay 1", "car_dealer, sales $", "car_dealer, profit " }) Assert.Contains(fact, text);
        Assert.DoesNotContain("sold for more than it cost", text);
        Assert.DoesNotContain("sold nothing for a quarter", text);
        Assert.DoesNotContain("Zebra", text);
        Assert.True(text.Length < 16_000, text.Length + " letters");
    }

    [Fact]
    public async Task Ordered_styles_and_painted_houses_are_in_the_report()
    {
        await Front();
        await StartRun();
        await Front(); // The run opens on its first page.
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        Estate estate = world.Estate;
        _book.SoFar(game);
        Assert.True(world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(900_000_000))).Accepted);
        async Task Do(Command command)
        {
            CommandResult result = await game.SubmitAsync(command);
            Assert.True(result.Accepted, result.Message);
        }
        async Task<Holding> Buy(Predicate<Holding> such)
        {
            Holding lot = Enumerable.Range(0, estate.Map.Neighborhoods.Count).SelectMany(n => estate.Lots.In(n)).Select(estate.Of).First(item => item.Owner == null && such(item) && world.JobOn(item.Lot) == null && estate.AuctionOf(item.Lot) == null && estate.LeasebackOf(item.Lot) == null);
            await Do(new BuyLot(lot.Lot, estate.ListingOf(lot).Asking * Fix.Ratio(12, 10), Money.Zero, 0, false));
            return estate.Find(lot.Lot)!;
        }
        int mansion = estate.Map.FindBuilding("mansion");
        Holding house = await Buy(item => estate.KindOf(item)?.Id == "house"), ground = await Buy(item => item.Building < 0 && estate.MayBuild(estate.GroundOf(item), mansion));
        await Do(new PaintLot(house.Lot, new HomePaint(1, 2, 3)));
        await Do(new OrderBuilding(ground.Lot, mansion, 2));
        game.Pass(24 * (estate.Map.Paints.Days + 2));
        string text = _book.SoFar(game);
        _output.WriteLine(text);
        foreach (string fact in new[] { "houses painted, painters at work: 1, 0", "ordered " + estate.Map.Buildings[mansion].Styles[1].Id + " 1", "painters called 1", "painted 1", "paid for paint $" }) Assert.Contains(fact, text);
        Assert.Contains("LOOKS WRONG (times, the largest one)\n  nothing\n", text);

        // What must never happen is told.
        house.Paint = default;
        house.Painting = true;
        house.PaintedOn = world.Today.AddDays(-3);
        await Do(new OpenBrokerage(Money.FromUnits(1_000)));
        text = _book.SoFar(game);
        Assert.Contains("painters who do not finish", text);
        Assert.Contains("a house in colors nobody ordered", text);
        Assert.True(text.Length < 16_000, text.Length + " letters");
    }

    [Fact]
    public async Task Casinos_are_in_the_report_and_a_game_that_pays_too_much_looks_wrong()
    {
        await Front();
        await StartRun();
        await Front(); // The run opens on its first page.
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        _book.SoFar(game);
        Assert.True(world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(900_000_000))).Accepted);
        async Task Do(Command command)
        {
            CommandResult result = await game.SubmitAsync(command);
            Assert.True(result.Accepted, result.Message);
        }
        FirmKind room = world.Firms.Settings.Kinds.First(kind => kind.IsCasino);
        await Do(new FoundFirm(room.Id, world.Goods.Settings.Regions[0].Id, "Zebra", room.SiteCost * Fix.FromInt(4), 0));
        CasinoPlace place = world.Settings.Casinos!.Places[0];
        Money bet = world.LowestBet(place);
        await Do(new VisitCasino(place.Id));
        for (int i = 0; i < 400; i++) await Do(new SpinRoulette(new RouletteBet(RouletteSpot.Red, 0, bet)));
        for (int i = 0; i < 2_100; i++)
        {
            await Do(new PullSlots(bet));
            if (i % 100 == 0) _book.SoFar(game); // The app looks far more often.
        }
        _book.SoFar(game);
        for (int i = 0; i < 400; i++)
        {
            await Do(new DealBlackjack(bet));
            while (world.GuestOf(world.Player)!.IsPlaying) await Do(new PlayBlackjack(BlackjackMove.Stand));
        }
        await Do(new LeaveCasino());
        _book.SoFar(game);
        for (int i = 0; i < 4; i++) game.Pass(24 * 30);
        string text = _book.SoFar(game);
        _output.WriteLine(text);
        foreach (string fact in new[] { "Roulette, rounds 400", "Slots, rounds 2,100", "Blackjack, rounds 400", "Roulette, bet $", "Slots, paid out $", "visits 1", "casino " + room.Id + ", limits", "casinos, visits, bet, won or lost" }) Assert.Contains(fact, text);
        Assert.DoesNotContain("far from its rules", text);
        Assert.DoesNotContain("Zebra", text);

        // A table that always pays is told.
        await Do(new VisitCasino(place.Id));
        await Do(new SpinRoulette(new RouletteBet(RouletteSpot.Red, 0, bet)));
        CasinoGuest guest = world.GuestOf(world.Player)!;
        for (int i = 0; i < 300; i++)
        {
            guest.Rounds++;
            guest.Paid = guest.Staked * Fix.FromInt(2);
            game.Deliver();
        }
        text = _book.SoFar(game);
        Assert.Contains("a casino game far from its rules", text);
        Assert.True(text.Length < 16_000, text.Length + " letters");
    }

    [Fact]
    public async Task Giant_projects_are_in_the_report_without_their_names()
    {
        await Front();
        await StartRun();
        await Front(); // The run opens on its first page.
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        _book.SoFar(game);
        for (int i = 0; i < 2; i++) Assert.True(world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(900_000_000_000))).Accepted);
        async Task Do(Command command)
        {
            CommandResult result = await game.SubmitAsync(command);
            Assert.True(result.Accepted, result.Message);
        }
        await Do(new BeginGiant("team", "Zebra", "new_yarrow", 0, "hockey", 1, 2));
        await Do(new BeginGiant("island", "Zebra Key", "flamingrove", 0));
        _book.SoFar(game);
        Giant team = world.GiantOf(world.Player, "team")!, island = world.GiantOf(world.Player, "island")!;
        await Do(new BuildGiant(team.Number, 0));
        for (int day = 0; day < 65 && team.Parts.Count < 2; day++)
        {
            GiantScreenTests.Hurry(team, 0.999m);
            game.Pass(24);
            _book.SoFar(game);
        }
        typeof(Giant).GetProperty(nameof(Giant.Trouble))!.SetValue(island, world.KindOf(island).Troubles[0].Id);
        game.Deliver();
        string text = _book.SoFar(game);
        foreach (string fact in new[] { "team, begun", "island, begun", "team stadium", "finished", "paid for building $", "island, trouble: " + world.KindOf(island).Troubles[0].Id, "giant project team in new_yarrow", "team hockey, pay and ticket levels" }) Assert.Contains(fact, text);
        Assert.DoesNotContain("Zebra", text);
        await Do(new SellGiant(team.Number));
        text = _book.SoFar(game);
        Assert.Contains("team, sold", text);
        Assert.Contains("sold for $", text);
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
        await Tap("Send reports automatically");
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

    /// <summary>Long enough to be asked about reports.</summary>
    private void PlayForAWhile()
    {
        while (_session.Game!.PlayMilliseconds < 21 * 60_000) _session.Update(1_000);
    }

    [Fact]
    public async Task A_build_for_players_asks_once_and_sends_nothing_before_a_yes()
    {
        _book.ForPlayers = true;
        await Front();
        await StartRun();
        await Front();
        _app.Show("portfolio");
        Assert.DoesNotContain((await Front()).Items, item => item.Key == "reports"); // Not before they know the game.
        await Visit("market", 10_000);
        PlayForAWhile();
        _book.Broke("market", "Something broke before the answer");
        _app.Show("portfolio");
        Page page = await Front();
        CardItem card = Assert.IsType<CardItem>(page.Items.Single(item => item.Key == "reports"));
        Assert.InRange(page.Items.IndexOf(card), 1, 3); // Near the top, where a lesson may stand above it.
        Assert.Equal(card.Actions[0].Style, card.Actions[1].Style); // Neither answer is pushed.

        // No answer is not a yes, not even in settings that a test build kept with reports on.
        Assert.True(_settings.Reports);
        Assert.Null(DeviceSettings.Read(_settings.Write()).Agreed);
        Assert.False(_book.MaySend(_settings));
        for (int day = 0; day < 9; day++)
        {
            _today = _today.AddDays(1);
            _book.Update(_box, _book.MaySend(_settings), _session.Game, day * 100);
        }
        Assert.Empty(Waiting());

        // A yes only counts from then on, and only the weekly report goes out.
        _book.Broke("market", "Something broke before the answer");
        await Visit("market", 10_000);
        _app.Show("portfolio");
        await Tap("Yes");
        Assert.True(DeviceSettings.Read(_settings.Write()).Agreed);
        Assert.DoesNotContain((await Front()).Items, item => item.Key == "reports");
        Assert.DoesNotContain("before the answer", _book.SoFar(_session.Game));
        _book.Update(_box, _book.MaySend(_settings), _session.Game, 2_000);
        _book.Update(_box, _book.MaySend(_settings), _session.Game, 2_000 + ReportBook.SecondsAfterFault);
        Assert.Empty(Waiting());
        for (int day = 0; day < 40; day++)
        {
            _book.Use("screen market");
            _today = _today.AddDays(1);
            _book.Update(_box, _book.MaySend(_settings), _session.Game, 3_000 + day * 100);
        }
        Assert.Equal(ReportBook.MostWaitingForPlayers, Waiting().Length);
        Assert.All(Waiting(), text => Assert.StartsWith("WEEKLY REPORT", text));

        // What breaks is told once a day at most, and the maker cannot ask such a phone for a report.
        foreach (FeedbackNote note in _box.Waiting.ToArray()) _box.Delete(note.Id);
        _book.Asked(50);
        foreach (string fault in new[] { "first", "second" })
        {
            _book.Broke("market", fault + " fault");
            _book.Update(_box, _book.MaySend(_settings), _session.Game, 9_000);
            _book.Update(_box, _book.MaySend(_settings), _session.Game, 9_000 + ReportBook.SecondsAfterFault);
        }
        Assert.StartsWith("REPORT ABOUT A FAULT", Assert.Single(Waiting()));

        // A change of mind also deletes what still waits, and the game does not ask again.
        _app.Show("settings");
        await Tap("Open", "report");
        await Tap("Send reports automatically");
        Assert.Empty(Waiting());
        Assert.False(DeviceSettings.Read(_settings.Write()).Agreed);
        _app.Show("portfolio");
        Assert.DoesNotContain((await Front()).Items, item => item.Key == "reports");
    }

    [Fact]
    public async Task A_child_is_never_asked_about_reports()
    {
        _book.ForPlayers = true;
        await Front();
        await StartRun();
        await Front();
        await Visit("market", 10_000);
        PlayForAWhile();
        _box.IsClosed = true;
        _app.Show("portfolio");
        Assert.DoesNotContain((await Front()).Items, item => item.Key == "reports");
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
