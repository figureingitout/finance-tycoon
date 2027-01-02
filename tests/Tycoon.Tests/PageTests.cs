using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Content;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public sealed class PageTests : IDisposable
{
    internal static readonly GuideBook Guide = GuideBook.Load(new FolderPackFiles(Path.Combine(AppContext.BaseDirectory, "content", "guide")));

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
    private readonly GameSession _session;
    private readonly DeviceSettings _settings = new();
    private readonly AppScreens _app;
    private readonly FeedbackTests.FakeMail _mail = new();
    private readonly FeedbackBox _box;
    private readonly List<string> _links = new();
    private long _now = 1_000_000;
    private ulong _seed;

    public PageTests()
    {
        _session = NewSession();
        _box = new FeedbackBox(Path.Combine(_folder, "feedback.json"), _mail, () => _now, "1.0", "Test phone");
        _app = new AppScreens(_session, _settings, Guide, new AppTools { NewSeed = () => ++_seed, Feedback = _box, OpenLink = _links.Add, Share = (_, _) => { } });
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private GameSession NewSession() => new(TestPack.Modern, new SaveStore(Path.Combine(_folder, "saves")), "phone", () => _now, Path.Combine(_folder, "shared"));

    /// <summary>The sheet if one is open, or else the page.</summary>
    private async Task<Page> Front()
    {
        AppFrame frame = await _app.BuildAsync();
        return frame.Sheet ?? frame.Page;
    }

    private async Task<string> Tap(string label, string? key = null)
    {
        Page page = await Front();
        IEnumerable<PageButton> buttons = key == null ? page.AllButtons() : page.Items.Single(i => i.Key == key).Buttons;
        PageButton? found = buttons.FirstOrDefault(b => b.Label == label);
        Assert.True(found != null, "No button \"" + label + "\" on the page \"" + page.Title + "\", only " + string.Join(", ", buttons.Select(b => b.Label)));
        return await found!.Run();
    }

    private async Task<T> Item<T>(string key) where T : PageItem => (T)(await Front()).Items.Single(i => i.Key == key);

    private async Task<string> Start(string start = "fresh_start")
    {
        await Tap("Change", "beginning");
        await Tap("Pick", "start " + start);
        string message = await Tap("Start playing");
        await Front();
        return message;
    }

    [Fact]
    public async Task Selling_short_can_be_found_on_a_share_and_turned_on_right_there()
    {
        await Start();
        LocalGameService game = _session.Game!;
        game.World.Submit(game.World.CentralBank, 1, new TransferMoney(game.World.MoneyIssuer, game.World.PlayerCash, Money.FromUnits(100_000)));
        _app.Show("company:peach");
        await Tap("Sell short"); // Without an account, it offers to open one.
        Assert.Contains((await Front()).AllButtons(), button => button.Label == "Open account");
        await Tap("Open account");
        Assert.True((await game.SubmitAsync(new MoveBrokerageCash(Money.FromUnits(50_000), true))).Accepted);
        Assert.DoesNotContain((await Front()).Items, item => item.Key == "shares");
        await Tap("Turn on borrowing");
        Assert.Equal("warning", (await Front()).Screen);
        await Tap("Turn on borrowing");
        Assert.True((await game.GetPortfolioAsync()).Margin);
        Assert.Equal("order", (await Front()).Screen);
        ((FieldItem)(await Front()).Items.Single(item => item.Key == "shares")).Typed("5");
        await Tap((await Front()).Footer.Single().Label);
        await Tap((await Front()).Footer.Last().Label); // The warning before the first short sale.
        TestPack.Run(game.World, 1);
        Assert.Equal(-5, (await game.GetCompanyAsync("peach"))!.Quote.Held);
    }

    [Fact]
    public async Task A_company_bought_by_a_group_of_investors_has_no_buyer_to_open()
    {
        await Start();
        GameWorld world = _session.Game!.World;
        world.Companies.BeginToBeBought(world.Companies.Find("peach")!, null, 1_000_000, world.Today.AddDays(30), world.Today);
        _app.Show("company:peach");
        Page page = await Front();
        var bought = (CardItem)page.Items.Single(item => item.Key == "bought");
        Assert.Equal("A group of investors is buying this company", bought.Title);
        Assert.DoesNotContain(page.AllButtons(), button => button.Label == "Open the buyer");

        world.Companies.BeginToBeBought(world.Companies.Find("peach")!, world.Companies.Companies.First(c => c.Settings.Id != "peach"), 1_000_000, world.Today.AddDays(30), world.Today);
        await Tap("Open the buyer");
        Assert.Contains((await Front()).Items, item => item.Key == "price");

        _app.Show("company:nobody");
        Assert.Contains((await Front()).Items, item => item.Key == "gone");
    }

    [Fact]
    public async Task A_waiting_order_can_be_changed_as_well_as_cancelled()
    {
        await Start();
        LocalGameService game = _session.Game!;
        game.World.Submit(game.World.CentralBank, 1, new TransferMoney(game.World.MoneyIssuer, game.World.PlayerCash, Money.FromUnits(300_000)));
        Assert.True((await game.SubmitAsync(new OpenBrokerage(Money.FromUnits(200_000)))).Accepted);
        long price = (await game.GetCompanyAsync("peach"))!.Quote.Price, low = price / 2 / 100 * 100;
        Assert.True((await game.SubmitAsync(new PlaceOrder("peach", TradeSide.Buy, TradeType.Limit, 20, low, false))).Accepted);

        _app.Show("orders");
        await Tap("Change");
        Page page = await Front();
        Assert.Equal("change", page.Screen);
        Assert.Equal("20", Field(page, "shares").Value);
        Assert.Equal(Words(low), Field(page, "price").Value);
        Field(page, "shares").Typed("35");
        Field(page, "price").Typed(Words(low - 100));
        await ((ToggleItem)(await Front()).Items.Single(item => item.Key == "lasting")).Tap.Run();
        await ((ToggleItem)(await Front()).Items.Single(item => item.Key == "exits")).Tap.Run();
        Field(await Front(), "exit-stop").Typed("99999");
        await Tap("Save changes");
        Assert.Equal("change", (await Front()).Screen); // That stop-loss is on the wrong side, so nothing changed.
        Assert.Equal(20, (await game.GetPortfolioAsync()).Orders.Single().Shares);
        Field(await Front(), "exit-stop").Typed("1");
        await Tap("Save changes");
        Assert.Equal("orders", (await Front()).Screen);
        OrderView order = (await game.GetPortfolioAsync()).Orders.Single();
        Assert.Equal((35L, low - 100, true, 10_000L, 0L), (order.Shares, order.Price, order.Lasting, order.ExitStop, order.ExitTarget));

        await Tap("Change");
        await Tap("Cancel order");
        Assert.Empty((await game.GetPortfolioAsync()).Orders);
        Assert.Contains((await Front()).Items, item => item.Key == "none");

        static FieldItem Field(Page page, string key) => (FieldItem)page.Items.Single(item => item.Key == key);
        static string Words(long price) => (price / 10_000m).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task The_desk_trades_at_once_without_opening_a_page_and_shows_what_was_won()
    {
        await Start();
        LocalGameService game = _session.Game!;
        game.World.Submit(game.World.CentralBank, 1, new TransferMoney(game.World.MoneyIssuer, game.World.PlayerCash, Money.FromUnits(300_000)));
        _app.Show("desk:peach");
        Assert.Null((await Desk()).Pad); // Without an account, the buttons lead to where one is opened.
        await Tap("Buy");
        await Tap("Open account");
        await (await Front()).Help!.Run();
        Assert.True((await game.SubmitAsync(new MoveBrokerageCash(Money.FromUnits(200_000), true))).Accepted);
        while ((await game.GetClockAsync()).Session != MarketSession.Main) game.Pass(1);

        Assert.Equal(("You have none", ""), ((await Pad()).Held, (await Pad()).Gain));
        Assert.Equal(new[] { "Sell short", "Buy" }, (await Pad()).Trades.Select(trade => trade.Button.Label));
        await Trade("Sell short"); // Borrowing is off, so once it takes a page to turn it on.
        Assert.Equal("order", (await Front()).Screen);
        await (await Front()).Help!.Run();
        Assert.True((await game.SubmitAsync(new SetMargin(true))).Accepted);

        (await Pad()).Amount.Typed("30");
        Assert.StartsWith("Bought 30", await Trade("Buy"));
        PositionView mine = (await game.GetPortfolioAsync()).Positions.Single();
        Assert.Equal(30, mine.Shares);
        Assert.Contains("You own 30 at " + Words.Price(mine.AveragePrice), (await Pad()).Held);
        Assert.Contains("Your average is $", (await Desk()).Draw(390, 300, 13).Summary);
        Assert.Equal(new[] { "Sell all", "Buy" }, (await Pad()).Trades.Select(trade => trade.Button.Label));
        (await Pad()).Amount.Typed("10");
        Assert.Equal(new[] { "Sell", "Sell all", "Buy" }, (await Pad()).Trades.Select(trade => trade.Button.Label));
        Assert.StartsWith("Sold 10", await Trade("Sell"));
        Assert.StartsWith("Sold 20", await Trade("Sell all"));
        Assert.StartsWith("Sold short 10", await Trade("Sell short"));
        Assert.StartsWith("Short 10 at $", (await Pad()).Held);
        game.Pass(2);

        PortfolioView now = await game.GetPortfolioAsync();
        Assert.Equal(Words.Money(Words.Size(now.GainToday)), (await Pad()).Today);
        Assert.StartsWith("Bought back 10", await Trade("Buy back all"));
        now = await game.GetPortfolioAsync();
        Assert.Equal((now.GainsTaken, now.GainsTaken), (now.GainToday, now.Today.Single().Gain)); // Nothing is held, and all of it happened today.
        Assert.EndsWith(" today", (await Pad()).Gain);
        while (game.World.Hour != 0) game.Pass(1);
        Assert.Equal(Money.Zero, (await game.GetPortfolioAsync()).GainToday);

        (await Pad()).Amount.Typed("");
        Assert.Equal("Enter a whole number above zero.", await Trade("Buy"));
        await (await Pad()).Amounts.Single(button => button.Label == "Max").Run();
        Assert.True(long.Parse((await Pad()).Amount.Value) > 0);
        Assert.Equal("desk", (await Front()).Screen);
        foreach (LayoutOptions options in new[] { new LayoutOptions { Width = 390, Height = 844 }, new LayoutOptions { Width = 844, Height = 390 }, new LayoutOptions { Width = 390, Height = 520 }, new LayoutOptions { Width = 390, Height = 844, TextScale = 1.8f } })
        {
            View[] all = new PageLayout(options).Screen(await _app.BuildAsync()).All().ToArray();
            foreach (PageButton button in (await Pad()).Trades.Select(trade => trade.Button)) Assert.Contains(all, view => view.Tap?.Label == button.Label);
            Assert.Contains(all, view => view.Kind == ViewKind.Field);
        }

        async Task<DeskItem> Desk() => (await Front()).Items.OfType<DeskItem>().Single();
        async Task<DeskPad> Pad() => (await Desk()).Pad!;
        async Task<string> Trade(string label) => await (await Pad()).Trades.Single(trade => trade.Button.Label == label).Button.Run();
    }

    [Fact]
    public async Task A_business_plan_moves_in_steps_of_one_and_its_manager_waits_for_an_answer()
    {
        await Start();
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        TestPack.Run(world, 5);
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(8_000_000)));
        Firm[] mine = world.Firms.Firms.Where(f => f.IsForSale && f.Asking < Money.FromUnits(1_500_000)).Take(3).ToArray();
        foreach (Firm firm in mine) Assert.True((await game.SubmitAsync(new BuyFirm(firm.Number, firm.Asking))).Accepted);
        Assert.True((await game.SubmitAsync(new SetFirmPlan(mine[0].Number, FirmPlan.Usual, false))).Accepted);
        _app.Show("firmplan:" + mine[0].Number);
        Assert.Equal("100%", (await Item<StepperItem>("price")).Value);
        await Tap("More", "price");
        Assert.Equal("101%", (await Item<StepperItem>("price")).Value);
        await Tap("Less", "price");
        await Tap("Less", "price");
        Assert.Equal("99%", (await Item<StepperItem>("price")).Value);
        Assert.Equal(new[] { false, true, false }, (await Item<ChipsItem>("control")).Choices.Select(chip => chip.Selected));

        for (int day = 0; day < 400 && mine.Count(f => f.HasIdea) < 2; day++) TestPack.Run(world, 1);
        Firm asking = mine.First(f => f.HasIdea);
        FirmPlan before = asking.NextPlan;
        await Front(); // The goal is reached on the way, and its result comes first.
        await Tap("Keep playing");
        _app.Show("firm:" + asking.Number);
        CardItem card = await Item<CardItem>("idea");
        Assert.NotEmpty(card.Detail);
        Assert.DoesNotContain(card.Detail.Split('\n'), line => line.Contains(" to ", StringComparison.Ordinal) && line.Split(": ")[1].Split(" to ") is var ends && ends[0] == ends[1]);
        await Tap("No", "idea");
        Assert.True(asking.NextPlan.Same(before));
        Assert.DoesNotContain((await Front()).Items, item => item.Key == "idea");

        for (int day = 0; day < 400 && mine.Count(f => f.HasIdea) < 2; day++) TestPack.Run(world, 1);
        _app.Show("companies");
        await Tap("Yes to all", "asking");
        Assert.DoesNotContain(mine, f => f.HasIdea);
    }

    [Fact]
    public async Task A_building_business_without_money_for_jobs_says_so()
    {
        await Start();
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(9_000_000)));
        FirmKind kind = world.Firms.Settings.Find("home_builder")!;
        (Money site, _, Money reserve) = world.Firms.StartCosts(kind);
        Assert.True((await game.SubmitAsync(new FoundFirm(kind.Id, world.Goods.Settings.Regions[0].Id, "Thin Walls", site + reserve, 30))).Accepted);
        int firm = world.Firms.Firms[^1].Number;
        async Task<JobsView> Jobs() => (await game.GetBuildingJobsAsync(firm))!;
        bool Short(JobsView jobs) => jobs.Under.Count == 0 && jobs.Open.Count > 0 && jobs.Open.All(job => !job.CanCarry);
        for (int day = 0; day < 200 && !Short(await Jobs()); day++) TestPack.Run(world, 1);
        Assert.True(Short(await Jobs()));
        await Front(); // A goal may be reached on the way, and its result comes first.
        if ((await Front()).AllButtons().Any(button => button.Label == "Keep playing")) await Tap("Keep playing");
        _app.Show("firmjobs:" + firm);
        Assert.Contains((await Front()).Items, item => item.Key == "short");

        Assert.True((await game.SubmitAsync(new MoveFirmMoney(firm, Money.FromUnits(8_000_000), true))).Accepted);
        Assert.Contains((await Jobs()).Open, job => job.CanCarry);
        Assert.DoesNotContain((await Front()).Items, item => item.Key == "short");
    }

    [Fact]
    public async Task The_desk_shows_the_list_and_the_list_chooses_the_chart()
    {
        await Start();
        LocalGameService game = _session.Game!;
        TestPack.Run(game.World, 3);
        string[] ids = game.World.Companies.Companies.Where(c => c.State == CompanyState.Listed).Take(3).Select(c => c.Settings.Id).ToArray();
        foreach (string id in ids)
        {
            _app.Show("company:" + id);
            Assert.False((await Item<ToggleItem>("pin")).On);
            await (await Item<ToggleItem>("pin")).Tap.Run();
            Assert.True((await Item<ToggleItem>("pin")).On);
        }
        Assert.Equal(ids, await game.GetPinnedAsync());
        await Tap("Open", "desk");
        Page page = await Front();
        Assert.Equal("desk", page.Screen);
        DeskItem desk = page.Items.OfType<DeskItem>().Single();
        Assert.Equal(6, desk.List.Count); // Three of them were put there, and the day's biggest moves fill it up.
        Assert.Equal(1, desk.List.Count(quote => quote.IsShown));
        Assert.NotEmpty(desk.News);
        Assert.NotEmpty(desk.Buyers);
        Assert.NotEmpty(desk.Sellers);
        Assert.Contains(page.AllButtons(), button => button.Label == "Buy");

        // Every monitor fills the phone, and going back leads to the desk again.
        foreach ((PageButton button, string screen) in new[] { (desk.OpenList, "yourlist"), (desk.OpenNews, "news"), (desk.OpenChart, "chart"), (desk.OpenOrders, "book") })
        {
            await button.Run();
            Assert.Equal(screen, (await Front()).Screen);
            AppFrame frame = await _app.BuildAsync();
            if (frame.Sheet == null) await frame.Page.Back!.Run();
            else _app.Show("desk:" + ids[2]);
            Assert.Equal("desk", (await Front()).Screen);
        }
        await desk.OpenList.Run();
        await Tap("Show", "list " + ids[0]);
        page = await Front();
        Assert.Equal("desk", page.Screen);
        Assert.Equal(game.World.Companies.Companies.Single(c => c.Settings.Id == ids[0]).Settings.Name, page.Items.OfType<DeskItem>().Single().Name);
        await (await Front()).Back!.Run();
        Assert.Equal("company", (await Front()).Screen); // Choosing on the desk is not a step to go back through.

        // The list is saved with the game.
        LocalGameService opened = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern);
        Assert.Equal(ids, await opened.GetPinnedAsync());
        Assert.True(await game.PinAsync(ids[1], false));
        Assert.False(await game.PinAsync(ids[1], false));
        Assert.Equal(new[] { ids[0], ids[2] }, await game.GetPinnedAsync());
    }

    [Fact]
    public async Task Lists_of_property_can_be_sorted_and_land_is_in_acres()
    {
        await Start();
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(60_000_000)));
        TestPack.Run(world, 1);
        await Front(); // The goal is reached with so much money, and its result comes first.
        await Tap("Keep playing");
        var lots = new Dictionary<string, LotQuote>();
        async Task Learn(int town)
        {
            foreach (LotQuote lot in (await game.GetTownAsync(town))!.Lots) lots["lot " + lot.Number] = lot;
        }
        for (int town = 0; town < 8; town++) await Learn(town);
        foreach (LotQuote lot in await game.GetGrandAsync()) lots["lot " + lot.Number] = lot;
        foreach (LotQuote lot in await game.GetShoreAsync()) lots["lot " + lot.Number] = lot;
        async Task<List<LotQuote>> Shown() => (await Front()).Items.Where(item => item.Key.StartsWith("lot ", StringComparison.Ordinal)).Select(item => lots[item.Key]).ToList();
        async Task Ordered(Func<LotQuote, decimal> by, bool up = false)
        {
            List<decimal> values = (await Shown()).Select(by).ToList();
            Assert.True(values.Count > 1);
            Assert.Equal(up ? values.OrderBy(value => value) : values.OrderByDescending(value => value), values);
        }
        static decimal Price(LotQuote lot) => (lot.Mine ? lot.Value : lot.HasAuction ? lot.AuctionStart : lot.Asking).Cents;
        async Task Sort(string by)
        {
            await (await Item<HeadingItem>("sort")).Link!.Run();
            await (await Front()).Items.OfType<RowItem>().Single(row => row.Title == by).Tap!.Run();
            Assert.Equal(by + " first", (await Item<HeadingItem>("sort")).Link!.Label);
        }

        foreach (string place in new[] { "town:0", "grand", "ranches", "shore", "citylots:0" })
        {
            _app.Show(place);
            int all = (await Shown()).Count;
            await Sort("Cheapest");
            await Ordered(Price, true);
            await Sort("Most expensive");
            await Ordered(Price);
            await Sort("Best rent yield");
            await Ordered(lot => lot.Yield.ToDecimal());
            await Sort("Largest");
            await Ordered(lot => (lot.IsRange ? lot.Ground : lot.Area) * 1_000_000_000_000m + lot.Ground);
            await Sort("Best condition");
            await Ordered(lot => lot.Building.Length == 0 ? -1 : lot.Condition.ToDecimal());
            Assert.Equal(all, (await Shown()).Count);
            if (place != "citylots:0") continue;

            // A whole city comes in parts of thirty.
            int whole = int.Parse((await Item<HeadingItem>("sort")).Title.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(Math.Min(30, whole), all);
            while ((await Shown()).Count < whole) await Tap("Show more");
            await Ordered(lot => lot.Building.Length == 0 ? -1 : lot.Condition.ToDecimal());
        }
        _app.Show("ranches");
        await Sort("City");
        List<string> cities = (await Shown()).Select(lot => lot.City).ToList();
        Assert.Equal(cities.OrderBy(city => city, StringComparer.Ordinal), cities);

        _app.Show("town:0");
        await Tap("Empty land", "show");
        await Tap("All", "show");
        await Tap("Empty land", "show");
        LotQuote land = (await Shown())[0];
        Assert.Contains((land.Size == 1 ? "0.29" : land.Size == 2 ? "0.57" : "1.15") + " acres", (await Front()).Items.Single(item => item.Key == "lot " + land.Number).Words);
        Assert.DoesNotContain("sq ft", (await Front()).Items.Single(item => item.Key == "lot " + land.Number).Words);
        _app.Show("lot:" + land.Number);
        Assert.Contains((await Item<FiguresItem>("facts")).Figures, figure => figure.Label == "Land" && figure.Value.EndsWith(" acres", StringComparison.Ordinal));

        // What you own, with land and a worn building among it.
        List<LotQuote> wanted = lots.Values.Where(lot => lot.ForSale && lot.Asking < Money.FromUnits(3_000_000)).OrderBy(lot => lot.Condition).Take(5).Append(land).ToList();
        foreach (LotQuote lot in wanted) Assert.True((await game.SubmitAsync(new BuyLot(lot.Number, (await game.GetLotAsync(lot.Number))!.PriceNow, Money.Zero, 0, false))).Accepted);
        TestPack.Run(world, 40);
        foreach (LotQuote lot in (await game.GetEstateAsync()).Mine) lots["lot " + lot.Number] = lot;
        _app.Show("property");
        await Tap("See all 6 and sort");
        await Ordered(lot => lot.Value.Cents);
        await Tap("Earns most", "sort");
        await Ordered(lot => (lot.LastRent - lot.LastCosts).Cents);
        await Tap("Needs repair", "sort");
        await Ordered(lot => lot.Condition.ToDecimal(), true);
        Assert.Contains("Condition ", (await Item<RowItem>("lot " + (await Shown())[0].Number)).Detail);
        Assert.Equal(land.Number, (await Shown())[^1].Number);
        await Tap("Largest", "sort");
        await Ordered(lot => (lot.IsRange ? lot.Ground : lot.Area) * 1_000_000_000_000m + lot.Ground);
        await Tap("Most valuable", "sort");
        await Ordered(lot => lot.Value.Cents);
    }

    [Fact]
    public async Task Homes_for_sale_have_photos_a_heart_and_a_view_from_above()
    {
        await Start();
        LocalGameService game = _session.Game!;
        _app.Show("town:0");
        List<ListingItem> cards = (await Front()).Items.OfType<ListingItem>().ToList();
        Assert.NotEmpty(cards);
        Assert.All(cards, card => Assert.StartsWith("$", card.Price));

        // From the list to the map and back again, as one place.
        await (await Front()).Pulled!.Run();
        Assert.Equal("townmap", (await Front()).Screen);
        await (await Item<GripItem>("grip")).Tap.Run();
        Assert.Equal("town", (await Front()).Screen);

        // The heart keeps a place, also after saving and loading, and takes it off again.
        string key = (await Front()).Items.OfType<ListingItem>().First().Key;
        int number = int.Parse(key[4..], System.Globalization.CultureInfo.InvariantCulture);
        await cards[0].Heart!.Run();
        Assert.True((await Item<ListingItem>(key)).Heart!.Selected);
        Assert.Equal(new[] { number }, await game.GetSavedLotsAsync());
        _app.Show("property");
        await Tap("Open", "saved");
        Assert.Equal("savedlots", (await Front()).Screen);
        await (await Item<ListingItem>(key)).Heart!.Run();
        Assert.Empty(await game.GetSavedLotsAsync());
        Assert.Contains((await Front()).Items, item => item.Key == "none");

        // Its page: the price, all photos in turn, a month of costs that adds up, and the way to the map.
        LotView lot = (await game.GetLotAsync(number))!;
        _app.Show("lot:" + number);
        Assert.Equal(cards[0].Price, (await Item<SummaryItem>("price")).Value);
        PhotoItem first = await Item<PhotoItem>("picture");
        var seen = new HashSet<string>();
        while (seen.Add((await Item<PhotoItem>("picture")).Name)) await (await Item<PhotoItem>("picture")).Next!.Run();
        Assert.Equal(first.Name, (await Item<PhotoItem>("picture")).Name);
        Assert.True(seen.Count >= 2);
        Assert.Contains((await Front()).Items, item => item.Key == "mortgage");
        await first.CornerTap!.Run();
        Assert.Equal("townmap:" + lot.TownIndex, (await Front()).Subject);
        Assert.Contains((await Front()).Items, item => item is PanelItem);
        Assert.Equal(lot.Quote.Address, (await Item<PanelItem>("picked")).About.Items.OfType<RowItem>().First().Title);
    }

    [Fact]
    public async Task On_a_walk_one_can_buy_the_building_one_stands_in_front_of()
    {
        await Start();
        GameWorld world = _session.Game!.World;
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(50_000_000)));
        _app.Show("townmap:0");
        await (await Item<MapItem>("map")).Walk!.Run();
        Assert.Equal("walk:0", (await Front()).Subject);
        WalkScene scene = (await Item<WalkItem>("walk")).Scene;
        Assert.Null(scene.Picked);
        LotQuote house = scene.Town.Lots.Where(lot => lot.ForSale && !lot.HasAuction && lot.Building.Length > 0).MinBy(lot => lot.Asking.Cents)!;
        Assert.Contains(scene.Signs, sign => sign.Lot == house.Number && sign.Text.StartsWith('$'));

        // Over a place that is not for sale stands what its owner would ask, like on the card.
        LotQuote kept = scene.Town.Lots.First(lot => !lot.ForSale && !lot.Mine && !lot.HasAuction && lot.Leaseback.Length == 0 && lot.Building.Length > 0);
        await scene.Tap(kept).Run();
        Money asked = (await _session.Game.GetLotAsync(kept.Number))!.PriceNow;
        Assert.NotEqual(Words.Short(kept.Value), Words.Short(asked));
        Assert.Contains((await Item<WalkItem>("walk")).Scene.Signs, sign => sign.Lot == kept.Number && sign.Light && sign.Text == Words.Short(asked));
        Assert.Equal(Words.Money(asked), (await Item<PanelItem>("picked")).About.Items.OfType<RowItem>().First().Value);

        await scene.Tap(house).Run();
        await Tap("From above", "sight");
        await Tap("Walk there", "picked");
        WalkScene after = (await Item<WalkItem>("walk")).Scene;
        Assert.Equal((house.Number, WalkSight.Above, scene.Visit, scene.Goes + 1), (after.Picked!.Number, after.Sight, after.Visit, after.Goes));

        await Tap("Offer", "picked");
        Page offer = await Front();
        Assert.Equal("buylot:" + house.Number, offer.Subject);
        await offer.AllButtons().Single(button => button.Label.StartsWith("Offer $")).Run();
        if ((await Front()).Screen == "warning") await (await Front()).AllButtons().First(button => button.Style == ButtonStyle.Main).Run();
        Assert.Contains(world.Estate.Holdings, holding => holding.Owner == world.Player && holding.Lot == house.Number);
        _app.Show("walk:0");
        after = (await Item<WalkItem>("walk")).Scene;
        Assert.Contains(after.Signs, sign => sign.Lot == house.Number && sign.Text == "Yours");
        Assert.Contains((await Item<PanelItem>("picked")).Actions, button => button.Label == "Manage it");
        await after.Leave!.Run();
        Assert.DoesNotContain((await Front()).Items, item => item is PanelItem);

        // A car that the player owns waits in the street.
        Assert.Empty((await Item<WalkItem>("walk")).Scene.Owned);
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(20_000_000)));
        foreach (string thing in new[] { "dayboat", "scooter", "supercar" }) Assert.True((await _session.Game.SubmitAsync(new BuyThing(thing))).Accepted);
        after = (await Item<WalkItem>("walk")).Scene;
        Assert.Equal("", after.Drives);
        Assert.Equal(new[] { WalkRideKind.Supercar, WalkRideKind.Scooter }, after.Owned.Select(one => one.Kind));
        await after.Take(after.Owned[0]).Run();
        Assert.Equal(after.Owned[0].Id, (await Item<WalkItem>("walk")).Scene.Drives);
        await Tap("Get out", "drive");
        Assert.Equal("", (await Item<WalkItem>("walk")).Scene.Drives);
    }

    [Fact]
    public async Task On_a_walk_one_goes_into_a_casino_and_plays_at_the_table_one_stands_at()
    {
        await Start();
        GameWorld world = _session.Game!.World;
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(50_000)));
        CasinoView place = (await _session.Game.GetCasinosAsync()).Places.Single(one => one.Id == "brass_magpie");
        _app.Show("walk:" + LotMaker.PlaceOf(place.Lot));
        WalkScene scene = (await Item<WalkItem>("walk")).Scene;
        LotQuote lot = Assert.Single(scene.Town.Casinos);
        Assert.Contains(scene.Signs, sign => sign.Lot == lot.Number && sign.Text == place.Name);
        await scene.Tap(lot).Run();
        await Tap("Go in", "picked");
        CasinoGuest guest = world.GuestOf(world.Player)!;
        Assert.True(guest.IsThere);
        scene = (await Item<WalkItem>("walk")).Scene;
        Assert.Equal(lot.Number, scene.Inside!.Number);
        Assert.True(scene.HasRooms(scene.Inside));

        // The page offers the game of the table one stands at, and nothing else.
        Assert.DoesNotContain((await Front()).AllButtons(), button => button.Label.StartsWith("Play", StringComparison.Ordinal));
        await scene.At!(CasinoGame.Blackjack).Run();
        await Tap("Play blackjack", "inside");
        Assert.Equal("blackjack", (await Front()).Screen);
        int tries = 0;
        do
        {
            while (guest.IsPlaying) await Tap("Stand");
            await Tap("Deal for $10");
        }
        while (!guest.IsPlaying && tries++ < 20); // Somebody with 21 has nothing to decide.
        Assert.True(guest.IsPlaying);

        // Nobody leaves in the middle of a hand, but one may look around and come back to it.
        await (await Front()).Back!.Run();
        await Tap("Go out", "inside");
        Assert.True(guest.IsThere);
        Assert.NotNull((await Item<WalkItem>("walk")).Scene.Inside);
        await Tap("Play on", "inside");
        while (guest.IsPlaying) await Tap("Stand");
        await (await Front()).Back!.Run();
        await (await Item<WalkItem>("walk")).Scene.At!(CasinoGame.Slots).Run();
        Assert.Contains((await Front()).AllButtons(), button => button.Label == "Play the slot machines");
        await Tap("Go out", "inside");
        Assert.False(guest.IsThere);
        Assert.Null((await Item<WalkItem>("walk")).Scene.Inside);

        // The casino's own page leads in as well.
        _app.Show("casino:" + place.Id);
        await Tap("Walk in");
        Assert.True(guest.IsThere);
        Assert.Equal(lot.Number, (await Item<WalkItem>("walk")).Scene.Inside!.Number);
    }

    [Fact]
    public async Task On_a_walk_one_finds_the_dealers_of_the_city_and_sees_what_they_sell()
    {
        await Start();
        foreach (string id in new[] { "cardealer", "bikedealer", "jeweler" })
        {
            _app.Show("dealer:" + id);
            string name = (await Front()).Title;
            await Tap("Walk there", "walk");
            WalkScene scene = (await Item<WalkItem>("walk")).Scene;
            LotQuote lot = scene.Town.Dealers.Single(one => one.Dealer == id);
            Assert.Equal((lot.Number, name, _session.Game!.World.PlayerPerson.City), (scene.Picked!.Number, lot.Address, lot.CityIndex));
            Assert.Contains(scene.Signs, sign => sign.Lot == lot.Number && sign.Text == name);
            await Tap("Go in", "picked");
            scene = (await Item<WalkItem>("walk")).Scene;
            Assert.True(scene.HasRooms(scene.Inside!));
            Assert.Equal(id == "cardealer" ? WalkTrade.Cars : id == "bikedealer" ? WalkTrade.Bikes : WalkTrade.Jeweler, scene.PlanOf(scene.Inside!).Trade);
            await Tap("See what they sell", "inside");
            Assert.Equal("dealer:" + id, (await Front()).Subject);
            _app.Show("walk:" + LotMaker.PlaceOf(lot.Number));
            await Tap("Go out", "inside");
            Assert.Null((await Item<WalkItem>("walk")).Scene.Inside);
        }
    }

    [Fact]
    public async Task A_guest_goes_into_a_casino_plays_all_three_games_and_leaves()
    {
        await Start();
        GameWorld world = _session.Game!.World;
        _app.Show("casinos");
        Assert.Equal(7, (await Front()).Items.OfType<ListingItem>().Count());
        _app.Show("casino:midnight_orchard");
        Assert.DoesNotContain((await Front()).AllButtons(), button => button.Label == "Go in");
        _app.Show("blackjack");
        Assert.DoesNotContain((await Front()).AllButtons(), button => button.Label.StartsWith("Deal", StringComparison.Ordinal));

        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(50_000)));
        _app.Show("casino:brass_magpie");
        await Tap("Go in");
        CasinoGuest guest = world.GuestOf(world.Player)!;
        Assert.True(guest.IsThere);

        _app.Show("blackjack");
        await Tap("Deal for $10");
        Assert.Equal(CasinoGame.Blackjack, guest.Game);
        while (guest.IsPlaying) await Tap("Stand");
        Assert.Equal(Money.FromUnits(10), guest.Staked);

        _app.Show("roulette");
        Assert.DoesNotContain((await Front()).AllButtons(), button => button.Label.StartsWith("Spin", StringComparison.Ordinal));
        await Tap("Red");
        await Tap("17");
        await (await Front()).AllButtons().First(button => button.Label.StartsWith("Spin", StringComparison.Ordinal)).Run();
        Assert.Equal(CasinoGame.Roulette, guest.Game);
        Assert.Equal(Money.FromUnits(20), guest.Staked);

        _app.Show("holdem");
        await Tap("Sit down");
        for (int hand = 0; hand < 12 || guest.IsPlaying; hand++)
        {
            Page page = await Front();
            Assert.Equal(CasinoGame.Holdem, guest.Game);
            string[] labels = page.AllButtons().Select(button => button.Label).ToArray();
            if (!guest.IsPlaying) await Tap("Next hand");
            else if (hand % 4 == 3 && guest.Poker!.CanRaise(0)) await page.AllButtons().First(button => button.Label.StartsWith("Raise to $", StringComparison.Ordinal) || button.Label.StartsWith("Bet $", StringComparison.Ordinal) || button.Label.StartsWith("All in with", StringComparison.Ordinal)).Run();
            else await page.AllButtons().First(button => button.Label == "Check" || button.Label.StartsWith("Call $", StringComparison.Ordinal) || button.Label.StartsWith("All in for", StringComparison.Ordinal)).Run();
            if (!guest.IsPlaying) continue;
            _app.Show("slots");
            await Tap("Texas hold 'em"); // A hand that waits is the only way on.
        }

        _app.Show("slots");
        await Tap("Pull for $10");
        Assert.Equal(CasinoGame.Slots, guest.Game);
        _app.Show("casino:brass_magpie");
        await Tap("Leave");
        Assert.False(guest.IsThere);
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    /// <summary>The bank, the figures and the pictures say nothing about a round before its movement has ended.</summary>
    [Fact]
    public async Task Cards_wheel_and_reels_move_and_a_touch_skips_them()
    {
        await Start();
        GameWorld world = _session.Game!.World;
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(5_000_000)));
        await _session.Game!.SubmitAsync(new VisitCasino("brass_magpie"));
        CasinoGuest guest = world.GuestOf(world.Player)!;
        Money InTheBank() => world.GetAccount(world.PlayerCash).Balance;
        List<Cue> Cues()
        {
            var all = new List<Cue>();
            for (Cue cue = _app.TakeCue(); cue != Cue.None; cue = _app.TakeCue()) all.Add(cue);
            return all;
        }

        // Where nothing may move, the end is there at once.
        _app.Show("slots");
        await Tap("Pull for $10");
        Assert.DoesNotContain((await Front()).AllButtons(), button => button.Label == "Skip");
        Assert.Equal(guest.Paid > guest.Staked ? Cue.Winnings : Cue.ReelStop, Assert.Single(Cues()));

        _app.TablesMove = true;
        int won = 0, skipped = 0;
        for (int round = 0; round < 90; round++)
        {
            string game = new[] { "slots", "roulette", "blackjack" }[round % 3];
            _app.Show(game);
            if (game == "roulette" && round == 1) await Tap("Red");
            Money before = InTheBank();
            await (await Front()).AllButtons().First(button => button.Label.StartsWith("Pull for", StringComparison.Ordinal) || button.Label.StartsWith("Spin for", StringComparison.Ordinal) || button.Label.StartsWith("Deal for", StringComparison.Ordinal)).Run();
            while (true)
            {
                AppFrame frame = await _app.BuildAsync();
                ChartItem table = frame.Page.Items.OfType<ChartItem>().Single();
                Assert.True(table.Lives && table.Skips != null);
                Assert.Contains("Going on", frame.Page.Items.OfType<FiguresItem>().Single().Words);
                if (!guest.IsPlaying) Assert.Equal(InTheBank() - guest.Paid, frame.Money!.Value);
                Drawing start = table.Draw(400, table.Height, 14);
                Assert.DoesNotContain(start.Labels, label => label.Text.Contains("won") || label.Text.Contains("lost") || label.Text.Contains("even"));

                // Halfway through it looks different. Then it ends by itself, or with a touch.
                Assert.NotEqual(Cue.None, _app.TakeCue());
                Assert.False(_app.Played(250));
                Assert.NotEqual(start.Boxes.Count + start.Lines.Sum(line => line.X1 + line.Y1) + start.Boxes.Sum(box => box.X + box.Y), Sum(table.Draw(400, table.Height, 14)));
                bool wins = !guest.IsPlaying && guest.Paid > guest.Staked;
                if (round % 2 == 0)
                {
                    int waited = 250;
                    while (!_app.Played(50)) waited += 50;
                    Assert.InRange(waited, 400, 9_000);
                }
                else
                {
                    Cues();
                    Assert.Equal("", await table.Skips!.Run());
                    Assert.Equal(wins ? new[] { Cue.Hush, Cue.Winnings } : new[] { Cue.Hush }, Cues());
                    skipped++;
                }
                if (round % 2 == 0) Assert.Equal(wins, Cues().Contains(Cue.Winnings));
                if (wins) won++;
                frame = await _app.BuildAsync();
                Assert.False(frame.Page.Items.OfType<ChartItem>().Single().Lives);
                Assert.DoesNotContain(frame.Page.AllButtons(), button => button.Label == "Skip");
                Assert.Equal(InTheBank(), frame.Money!.Value);
                if (!guest.IsPlaying) break;
                await Tap(round % 4 < 2 ? "Hit" : "Stand");
            }
            Assert.Equal(before - guest.Staked + guest.Paid, InTheBank());
        }
        Assert.True(won > 5 && skipped > 40, won + " won, " + skipped + " skipped");

        // Whoever looks at something else hears nothing more of it.
        _app.Show("slots");
        await (await Front()).AllButtons().First(button => button.Label.StartsWith("Pull for", StringComparison.Ordinal)).Run();
        Cues();
        _app.Show("casinos");
        await _app.BuildAsync();
        Assert.Equal(Cue.Hush, Assert.Single(Cues()));
        Assert.False(_app.Played(10_000));

        static float Sum(Drawing drawing) => drawing.Boxes.Count + drawing.Lines.Sum(line => line.X1 + line.Y1) + drawing.Boxes.Sum(box => box.X + box.Y);
    }

    /// <summary>The last frame of every movement is what then lies there, so nothing jumps. And no card shows before it is turned over.</summary>
    [Fact]
    public async Task Movement_at_the_casino_ends_exactly_where_things_lie()
    {
        await Start();
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(5_000_000)));
        await game.SubmitAsync(new VisitCasino("brass_magpie"));
        CasinoGuest guest = world.GuestOf(world.Player)!;
        Money bet = Money.FromUnits(10);
        var show = new CasinoShow { Moves = true };
        int splits = 0, doubles = 0;
        for (int round = 0; round < 1_500; round++)
        {
            CasinosView before = await game.GetCasinosAsync();
            Command command = guest.IsPlaying ? new PlayBlackjack(world.CanSplit(guest) ? BlackjackMove.Split : world.CanDouble(guest) && round % 3 == 0 ? BlackjackMove.Double : round % 5 < 2 ? BlackjackMove.Hit : BlackjackMove.Stand)
                : (round % 7) switch { 0 => new SpinRoulette(new RouletteBet(RouletteSpot.Red, 0, bet)), 1 => new PullSlots(bet), _ => new DealBlackjack(bet) };
            Assert.True((await game.SubmitAsync(command)).Accepted);
            if (command is PlayBlackjack { Move: BlackjackMove.Split }) splits++;
            if (command is PlayBlackjack { Move: BlackjackMove.Double }) doubles++;
            CasinosView after = await game.GetCasinosAsync();
            show.Start(before, after);
            Func<Drawing> draw = after.Game == CasinoGame.Blackjack ? () => CasinoDrawings.Table(after, show, 400, 340, 14) : after.Game == CasinoGame.Roulette ? () => CasinoDrawings.Wheel(after, show, 400, 320, 14) : () => CasinoDrawings.Reels(after, show, 400, 190, 14);
            Drawing last = draw();
            int faces = 0, known = before.IsPlaying ? before.Dealer.Cards.Count + before.Hands.Sum(hand => hand.Cards.Count) : 0;
            while (show.IsRunning)
            {
                last = draw();
                foreach (BoxShape box in last.Boxes) Assert.True(box.Width > 0 && box.Height > 0 && box.Y >= -2 && box.Y + box.Height <= last.Height + 2, after.Game + " at " + show.Seconds);
                if (after.Game == CasinoGame.Blackjack)
                {
                    int now = last.Labels.Count(label => label.Text.Length <= 2 && label.Align == Charts.TextAlign.Center && label.Ink is Ink.PaperRed or Ink.PaperText);
                    Assert.True(now >= faces && now >= known, "A card went away.");
                    faces = now;
                }
                show.Pass(16);
            }
            Drawing still = draw();
            Assert.Equal(still.Boxes.Count, last.Boxes.Count);
            for (int i = 0; i < still.Boxes.Count; i++) Assert.True(Math.Abs(still.Boxes[i].X - last.Boxes[i].X) + Math.Abs(still.Boxes[i].Y - last.Boxes[i].Y) + Math.Abs(still.Boxes[i].Width - last.Boxes[i].Width) < 0.2f && still.Boxes[i].Ink == last.Boxes[i].Ink);
            Assert.Equal(still.Lines.Count, last.Lines.Count);
            for (int i = 0; i < still.Lines.Count; i++) Assert.True(Math.Abs(still.Lines[i].X1 - last.Lines[i].X1) + Math.Abs(still.Lines[i].Y1 - last.Lines[i].Y1) < 0.2f && still.Lines[i].Ink == last.Lines[i].Ink);
        }
        Assert.True(splits > 5 && doubles > 50, splits + " splits, " + doubles + " doubles");
    }

    /// <summary>What is seen of a hand of poker adds up at every moment, tells nothing too early, and ends as the table lies.</summary>
    [Fact]
    public async Task A_hand_of_poker_plays_back_exactly_as_it_happened()
    {
        await Start();
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(5_000_000)));
        await game.SubmitAsync(new VisitCasino("brass_magpie"));
        CasinoGuest guest = world.GuestOf(world.Player)!;
        var show = new CasinoShow { Moves = true };
        int shown = 0, folded = 0;
        for (int round = 0; round < 700; round++)
        {
            CasinosView before = await game.GetCasinosAsync();
            PokerTable? poker = guest.Poker;
            Command command = !guest.IsPlaying ? new DealHoldem(Money.FromUnits(10)) : round % 9 == 0 && poker!.ToCall(0) > 0 ? new PlayHoldem(PokerMove.Fold) : round % 7 == 0 && poker!.CanRaise(0) ? new PlayHoldem(PokerMove.Raise, Money.FromUnits(poker.RaiseOf(0).Least)) : new PlayHoldem(PokerMove.Call);
            Assert.True((await game.SubmitAsync(command)).Accepted);
            CasinosView after = await game.GetCasinosAsync();
            PokerView table = after.Poker!;
            if (!table.IsShown) Assert.All(table.Seats.Skip(1), seat => Assert.Empty(seat.Cards));
            shown += table.IsShown ? 1 : 0;
            folded += table.Me.Folded ? 1 : 0;
            show.Start(before, after);
            PokerMoment first = show.Poker!.At(0), still = PokerShow.Still(table);
            if (before.IsPlaying)
            {
                Assert.Equal(before.Poker!.Board.Count, first.OldBoard);
                for (int i = 1; i < 6; i++) if (show.After.Poker!.Steps[0].Who != i) Assert.Equal((before.Poker.Seats[i].Stack, before.Poker.Seats[i].Folded), (first.Stacks[i], first.Folded[i]));
            }
            Money all = first.Stacks.Aggregate(Money.Zero, (sum, stack) => sum + stack) + first.Pot;
            Drawing last = CasinoDrawings.Holdem(table, show, 358, 420, 14);
            while (show.IsRunning)
            {
                PokerMoment now = show.Poker.At(show.Seconds);
                if (!now.IsPaid) Assert.Equal(all, now.Stacks.Aggregate(Money.Zero, (sum, stack) => sum + stack) + now.Pot);
                Assert.True(now.Bets.All(bet => bet >= Money.Zero) && now.Stacks.All(stack => stack >= Money.Zero) && now.Pot >= Money.Zero && (now.IsPaid || now.Bets.Aggregate(Money.Zero, (sum, bet) => sum + bet) <= now.Pot));
                last = CasinoDrawings.Holdem(table, show, 358, 420, 14);
                if (!now.IsPaid) Assert.DoesNotContain(last.Labels, label => label.Text.Contains("wins") || label.Text == "You get");
                foreach (BoxShape box in last.Boxes) Assert.True(box.Width > 0 && box.Height > 0 && box.Y >= 0 && box.Y + box.Height <= 420.1f);
                show.Pass(40);
            }
            Assert.InRange(show.Poker.Ends, 0.1f, 25f);
            Drawing end = CasinoDrawings.Holdem(table, show, 358, 420, 14);
            Assert.Equal(end.Labels.Select(label => label.Text), last.Labels.Select(label => label.Text));
            Assert.Equal(table.Seats.Select(seat => seat.Stack), still.Stacks);
            Assert.Equal(table.Pot, still.Pot);
        }
        Assert.True(shown > 30 && folded > 20, shown + " shown, " + folded + " folded");
    }

    /// <summary>Every kind of building in every condition has its photos in the app.</summary>
    [Fact]
    public void Every_building_for_sale_has_its_photos()
    {
        string art = Path.Combine(AppContext.BaseDirectory, "art");
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string name in CitySprites.Names)
        {
            if (!Listings.HasPhoto(name) || new[] { "park", "street", "front", "edge", "palm", "beach-", "beach_calm", "casino_", "stadium_", "giving_", "landmark" }.Any(kind => name.StartsWith(kind, StringComparison.Ordinal))) continue;
            foreach (string side in HomeColors.HasStyle(name) ? new[] { "-a" } : new[] { "-a", "-b" }) if (!File.Exists(Path.Combine(art, "photo", name + side + ".jpg"))) missing.Add(name + side);
        }
        // Nobody can buy a hospital or a school, but the pages about giving show one photo of each.
        foreach (string name in CitySprites.Names.Where(name => name.StartsWith("giving_", StringComparison.Ordinal)))
        {
            string photo = "cause-" + name.Substring(7, name.Length - 9);
            if (!File.Exists(Path.Combine(art, "photo", photo + ".jpg"))) missing.Add(photo);
        }
        Assert.True(missing.Count == 0, missing.Count + " missing: " + string.Join(", ", missing));
    }

    [Fact]
    public async Task The_portfolio_lists_property_and_businesses_and_net_worth_adds_up()
    {
        await Start();
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        async Task Must(Command command)
        {
            CommandResult result = await game.SubmitAsync(command);
            Assert.True(result.Accepted, result.Message);
        }
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(30_000_000)));
        _app.Show("portfolio");
        Assert.DoesNotContain((await Front()).Items, item => item.Key is "heading Your property" or "heading Your businesses" or "heading Your banks");

        CityView city = (await game.GetCityAsync(0))!;
        var all = new List<LotQuote>();
        foreach (TownQuote town in city.Towns) all.AddRange((await game.GetTownAsync(town.Index))!.Lots);
        List<LotQuote> lots = all.Where(lot => lot.Building == "house" && !lot.HasAuction && lot.Leaseback.Length == 0 && lot.Works < Fix.Zero).OrderBy(lot => lot.Value).Take(5).ToList();
        Assert.Equal(5, lots.Count);
        foreach (LotQuote lot in lots)
        {
            Money price = (await game.GetLotAsync(lot.Number))!.PriceNow;
            bool owes = lot == lots[4];
            await Must(new BuyLot(lot.Number, price, owes ? price * Fix.Ratio(1, 10) : Money.Zero, owes ? 30 : 0, false));
        }
        Firm[] firms = world.Firms.Firms.Where(firm => firm.IsForSale && firm.Asking < Money.FromUnits(1_500_000)).Take(2).ToArray();
        foreach (Firm firm in firms) await Must(new BuyFirm(firm.Number, firm.Asking));
        await Must(new OpenBrokerage(Money.FromUnits(50_000)));
        while (!world.IsStockMarketOpen) world.Tick();
        await Must(new PlaceOrder("peach", TradeSide.Buy, TradeType.Market, 20, 0, false));
        TestPack.Run(world, 40);
        await Front(); // The goal is reached with so much money, and its result comes first.
        await Tap("Keep playing");

        async Task AddsUp()
        {
            _app.Show("worth");
            Page page = await Front();
            LifeView life = await game.GetLifeAsync();
            decimal total = 0;
            int sign = 0, rows = 0;
            foreach (PageItem item in page.Items)
            {
                if (item is HeadingItem heading) sign = heading.Title == "You own" ? 1 : heading.Title == "You owe" ? -1 : 0;
                else if (item is RowItem row && sign != 0)
                {
                    total += sign * decimal.Parse(row.Value.Replace("$", "", StringComparison.Ordinal), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture);
                    rows++;
                }
            }
            Assert.True(rows > 5);
            Assert.InRange(total - life.NetWorth.Cents / 100m, -rows, rows);
        }
        await AddsUp();
        Assert.Equal("Before mortgages, which are listed below", (await Item<RowItem>("property")).Detail);

        _app.Show("portfolio");
        EstateView estate = await game.GetEstateAsync();
        Page front = await Front();
        Assert.Equal(estate.Mine.Take(3).Select(lot => "lot " + lot.Number), front.Items.Where(item => item.Key.StartsWith("lot ", StringComparison.Ordinal)).Select(item => item.Key));
        Assert.Equal(2, front.Items.Count(item => item.Key.StartsWith("firm ", StringComparison.Ordinal)));
        Assert.Equal(front.Items.Count, front.Items.Select(item => item.Key).Distinct().Count());
        await Tap("Open", "lot " + estate.Mine[0].Number);
        Assert.Equal("lot", (await Front()).Screen);
        _app.Show("portfolio");
        await Front();
        await Tap("See all 5", "heading Your property");
        Assert.Equal(5, (await Front()).Items.Count(item => item.Key.StartsWith("lot ", StringComparison.Ordinal)));

        // A business inside another one counts there, so it is not listed a second time.
        await Must(new MoveFirm(firms[1].Number, firms[0].Number));
        _app.Show("portfolio");
        Assert.Equal("firm " + firms[0].Number, Assert.Single((await Front()).Items, item => item.Key.StartsWith("firm ", StringComparison.Ordinal)).Key);
        await AddsUp();
    }

    [Theory]
    [InlineData(812, 375, 50)]
    [InlineData(844, 390, 47)]
    [InlineData(956, 440, 59)]
    public async Task Above_a_sideways_chart_the_name_stays_on_one_line(float width, float height, float notch)
    {
        await Start();
        QuoteView longest = (await _session.Game!.GetMarketAsync()).Quotes.Where(quote => quote.Kind == AssetKind.Share).OrderByDescending(quote => quote.Name.Length).First();
        _app.Show("chart:" + longest.Id);
        var options = new LayoutOptions { Width = width, Height = height, Safe = new Edges(0, notch, 21, notch) };
        View title = new PageLayout(options).Screen(await _app.BuildAsync()).All().First(view => view.Key == "title");
        View name = title.All().Single(view => view.Words == longest.Name && view.Kind == ViewKind.Text);

        // The back arrow, eight choices with their gaps and the help leave this much. A letter is a little over half as wide as it is tall.
        Assert.True(name.Words.Length * name.Size * 0.55f <= width - 2 * notch - 540, longest.Name + " is " + name.Size + " tall");
        View beside = title.Children.Single(view => view.All().Contains(name));
        Assert.Contains(beside.All(), view => view.Words.EndsWith(" to spend", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_long_list_of_companies_opens_a_part_at_a_time()
    {
        await Start();
        _app.Show("market");
        List<QuoteView> shares = (await _session.Game!.GetMarketAsync()).Quotes.FindAll(quote => quote.Kind == AssetKind.Share);
        async Task<int> Shown() => (await Front()).Items.Count(item => shares.Exists(share => item.Key == "quote " + share.Id));
        async Task Choose(string label) => await (await Item<ChipsItem>("order")).Choices.Find(chip => chip.Label == label)!.Run();
        Assert.True(shares.Count > 200);
        Assert.Equal(40, await Shown());
        await (await Item<ButtonsItem>("rows")).Buttons.First().Run();
        Assert.Equal(80, await Shown());

        // What a beginner does not need waits behind "More", until it was opened once.
        Assert.DoesNotContain((await Item<ChipsItem>("order")).Choices, chip => chip.Label == "Under $5");
        await Choose("More");
        Assert.DoesNotContain((await Item<ChipsItem>("order")).Choices, chip => chip.Label == "More");
        await Choose("Under $5");
        int cheap = shares.Count(share => share.Price < 50_000);
        Assert.True(cheap >= 10);
        Assert.Equal(Math.Min(40, cheap), await Shown());
        await Choose("Busy");
        Assert.Equal(40, await Shown());
        RowItem first = (RowItem)(await Front()).Items.First(item => shares.Exists(share => item.Key == "quote " + share.Id));
        Assert.EndsWith("its usual trading", first.Detail);

        // A search goes through all of them, also those further down.
        QuoteView last = shares.OrderBy(share => share.Worth).First();
        await Choose("Largest");
        (await Item<FieldItem>("search")).Typed!(last.Name);
        Assert.Contains((await Front()).Items, item => item.Key == "quote " + last.Id);
    }

    [Fact]
    public async Task Money_free_to_spend_is_on_every_screen_and_leaves_out_the_brokerage()
    {
        Assert.Null((await _app.BuildAsync()).Money);
        await Start();
        LocalGameService game = _session.Game!;
        static bool Says(View view, string words) => view.Words == words || view.All().Any(child => child.Words == words);
        game.World.Submit(game.World.CentralBank, 1, new TransferMoney(game.World.MoneyIssuer, game.World.PlayerCash, Money.FromUnits(50_000)));
        Assert.True((await game.SubmitAsync(new OpenBrokerage(Money.FromUnits(20_000)))).Accepted);
        Assert.True((await game.SubmitAsync(new SetMargin(true))).Accepted);
        PortfolioView mine = await game.GetPortfolioAsync();
        Assert.True(mine.FreeCash > Money.Zero);
        Assert.Equal(mine.BankCash, mine.FreeToSpend);

        foreach (string place in new[] { "market", "portfolio", "property", "companies", "news", "profile", "company:peach", "settings", "chart:peach" })
        {
            foreach (bool sideways in new[] { false, true })
            {
                _app.Show(place);
                AppFrame frame = await _app.BuildAsync();
                string amount = frame.Money!.Amount;
                View screen = new PageLayout(new LayoutOptions { Width = sideways ? 844 : 390, Height = sideways ? 390 : 844 }).Screen(frame);
                Assert.True(Says(screen, amount) || Says(screen, amount + " to spend"), place);
                Assert.EndsWith(game.World.Hour < 12 ? " AM" : " PM", frame.Clock!.Time);
                Assert.True(Says(screen, frame.Clock.Time + ", " + frame.Clock.Date), place + " does not show the time");
            }
        }
        _app.Show("market");
        AppFrame upright = await _app.BuildAsync();
        Assert.True(Says(new PageLayout(new LayoutOptions { Width = 390, Height = 844 }).Screen(upright), upright.Clock!.Note));
        Assert.True(Says(new PageLayout(new LayoutOptions { Width = 390, Height = 844 }).Screen(upright), upright.Clock.Countdown));
        _app.ShowSheet("order:peach:buy");
        AppFrame open = await _app.BuildAsync();
        Assert.True(Says(new PageLayout(new LayoutOptions { Width = 390, Height = 844 }).Screen(open), open.Money!.Amount + " free to spend"));
        Assert.True(Says(new PageLayout(new LayoutOptions { Width = 390, Height = 844 }).Screen(open), open.Clock!.Time + ", " + open.Clock.Date + ". " + open.Clock.Note));
        _app.Show("market");
        await (await _app.BuildAsync()).Money!.Tap.Run();
        Assert.Equal("free", (await Front()).Screen);
    }

    [Fact]
    public async Task A_future_is_ordered_in_whole_contracts_or_micros_and_says_what_a_tick_is_worth()
    {
        await Start();
        GameWorld world = _session.Game!.World;
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(900_000)));
        Assert.True((await _session.Game.SubmitAsync(new OpenBrokerage(Money.FromUnits(800_000)))).Accepted);
        while (world.Hour != 11 || world.Today.IsWeekend) world.Tick();
        _app.ShowSheet("order:market_future_1:buy");
        Page page = await Front();
        ChipsItem sizes = (ChipsItem)page.Items.Find(item => item.Key == "size")!;
        Assert.Equal(new[] { "Contract: $12.50 a tick", "Micro: $1.25 a tick" }, sizes.Choices.ConvertAll(chip => chip.Label));
        Assert.True(sizes.Choices[0].Selected);
        ((FieldItem)page.Items.Find(item => item.Key == "shares")!).Typed!("3");
        page = await Front();
        Assert.Contains(((FiguresItem)page.Items.Find(item => item.Key == "deposit")!).Figures, figure => figure.Value == "$37.50");
        Assert.Contains(page.Footer, button => button.Label == "Buy 3 contracts");
        await ((ChipsItem)page.Items.Find(item => item.Key == "size")!).Choices[1].Run();
        ((FieldItem)(await Front()).Items.Find(item => item.Key == "shares")!).Typed!("12");
        page = await Front();
        Assert.Equal("Buy 1 contract and 2 micros", page.Footer[^1].Label);
    }

    [Fact]
    public void The_countdown_reaches_zero_on_the_last_day_of_each_quarter()
    {
        Assert.Equal("Q1 ends in 89 days", AppScreens.QuarterEnd(GameDate.Of(2027, 1, 1)));
        Assert.Equal("Q1 ends in 90 days", AppScreens.QuarterEnd(GameDate.Of(2028, 1, 1)));
        Assert.Equal("Q2 ends tomorrow", AppScreens.QuarterEnd(GameDate.Of(2027, 6, 29)));
        Assert.Equal("Q3 ends today", AppScreens.QuarterEnd(GameDate.Of(2027, 9, 30)));
        Assert.Equal("Q4 ends in 91 days", AppScreens.QuarterEnd(GameDate.Of(2027, 10, 1)));
        Assert.Equal("Q4 ends today", AppScreens.QuarterEnd(GameDate.Of(2027, 12, 31)));
    }

    [Fact]
    public async Task A_message_never_covers_the_way_back_and_goes_away_when_tapped()
    {
        await Start();
        GameWorld world = _session.Game!.World;
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(50_000)));
        Assert.Equal("", (await _session.Game.SubmitAsync(new OpenBrokerage(Money.FromUnits(20_000)))) is { Accepted: false } no ? no.Message : "");
        foreach (string place in new[] { "company:peach", "chart:peach", "settings", "city:0", "order:peach:buy" })
        {
            foreach (bool sideways in new[] { false, true })
            {
                if (place.StartsWith("order")) _app.ShowSheet(place);
                else _app.Show(place);
                AppFrame frame = await _app.BuildAsync();
                string answer = "";
                View screen = new PageLayout(new LayoutOptions { Width = sideways ? 844 : 390, Height = sideways ? 390 : 844 }).Screen(frame, PageButton.Do("Done.", "Done.", () => answer = "away"), dismiss: PageButton.Do("Put away", "Put away", () => ""));
                Assert.Equal("Put away", screen.All().Single(view => view.Key == "toast").Swiped!.Label);
                View toast = Assert.Single(screen.All(), view => view.Key == "toast");
                await toast.Tap!.Run();
                Assert.Equal("away", answer);

                // What it lies over holds only what scrolls. The way back and the buttons at the bottom are outside.
                PageButton back = frame.Sheet?.Help ?? frame.Page.Back!;
                View parent = screen.All().Single(view => view.Children.Contains(toast));
                View around = parent.Covers ? screen.All().Single(view => view.Children.Contains(parent)) : toast;
                Assert.DoesNotContain(around.All(), view => view.Tap == back || view.Key == "footer" || view.Key == "title");
                Assert.Contains(screen.All(), view => view.Tap == back);
            }
        }
    }

    [Fact]
    public async Task A_run_can_be_named_started_left_opened_copied_and_deleted()
    {
        (await Item<FieldItem>("name")).Typed("  Ana/Lu: ");
        Assert.Equal("", await Start("graduate"));
        Assert.Equal("Ana/Lu:", (await _session.Game!.GetPlayerAsync()).Name);
        _app.Show("work");
        Assert.StartsWith("You applied", await Tap("Apply", "job fast_food_worker"));
        _app.Show("settings");
        Assert.Equal("Saved a copy named AnaLu 2027-01-01.tycoonsave.", await Tap("Save a copy to Files"));
        ulong hash = _session.Game.World.StateHash();
        _app.Show("profile");
        await Tap("Open", "runs");
        Assert.Null(_session.Game);

        await Tap("Open", "copies");
        Assert.Equal("Added Ana/Lu:'s run.", await Tap("Add", "copy AnaLu 2027-01-01.tycoonsave"));
        Assert.Equal("", await Tap("Open", "slot 2"));
        Assert.Equal(hash, _session.Game!.World.StateHash());
        _session.Close();

        await Tap("Delete", "slot 1");
        Assert.Equal("Nothing was deleted.", await Tap("Keep", "slot 1"));
        await Tap("Delete", "slot 1");
        Assert.Equal("The run was deleted.", await Tap("Delete for good", "slot 1"));
        Page after = await Front();
        Assert.DoesNotContain(after.Items, i => i.Key == "slot 1");
        Assert.Contains(after.Items, i => i.Key == "slot 2");
    }

    /// <summary>Wanders through the app for years, tapping and typing at random, and checks every screen on the way.</summary>
    [Theory]
    [InlineData("fresh_start", 1.0f, 440, false)]
    [InlineData("graduate", 2.2f, 375, false)]
    [InlineData("trade_school", 1.4f, 390, true)]
    public async Task Every_button_works_or_says_why_not(string start, float scale, float width, bool richest)
    {
        Rng choices = Rng.ForStream(3, "taps " + start);
        await Start(start);
        await _app.BuildAsync();
        _session.Game!.World.Submit(_session.Game.World.CentralBank, 1, new TransferMoney(_session.Game.World.MoneyIssuer, _session.Game.World.PlayerCash, Money.FromUnits(200_000)));
        var layout = new PageLayout(new LayoutOptions { Width = width, Height = 812, TextScale = scale });
        var seen = new SortedSet<string>();
        var tapped = new SortedDictionary<string, int>();
        Company? target = null;
        // The buttons of the owner's menu send things for the same actors, so numbers cannot be made up here.
        CommandResult Send(ActorId actor, Command command)
        {
            GameWorld world = _session.Game!.World;
            return world.Submit(actor, world.Actors.LastNumber(actor) + 1, command);
        }

        // One of the three plays with the largest fortune the owner's menu can hand out, and types amounts to match.
        if (richest)
        {
            GameWorld world = _session.Game!.World;
            int gifts = 0;
            CommandResult gift;
            for (; (gift = Send(world.GameOwner, new OwnerAction(OwnerReason.Test, new GiveMoney(world.Player, GameWorld.MostByHand)))).Accepted; gifts++) Pass(24);
            Assert.Contains("count every cent", gift.Message);
            Assert.InRange(gifts, 99, 100);
            Assert.True((await _session.Game.SubmitAsync(new OpenBrokerage(Money.FromUnits(3_000_000_000_000_000)))).Accepted);
        }
        string[] amounts = richest
            ? new[] { "1", "3000", "12.5", "", "250000000", "100000000000000", "2500000000000000", "99999999999999999999" }
            : new[] { "1", "25", "3000", "12.5", "", "abc", "99999999999999999999" };

        for (int step = 0; step < 6_000; step++)
        {
            AppFrame frame = await _app.BuildAsync();
            Page page = frame.Sheet ?? frame.Page;
            if (seen.Add(page.Screen) || step % 10 == 0 || frame.Moment != null || frame.Result != null) Check(layout, frame);
            if (frame.Moment != null) await frame.Moment.Done.Run();
            foreach (FieldItem field in page.Items.OfType<FieldItem>())
            {
                if (choices.NextBelow(2) == 0) field.Typed(field.Numeric ? amounts[choices.NextBelow(amounts.Length)] : "a");
            }

            List<PageButton> buttons = page.AllButtons().ToList();
            if (frame.Sheet == null || choices.NextBelow(12) == 0) buttons.AddRange(frame.Tabs);
            if (frame.Sheet == null && step % 25 == 0) buttons = new List<PageButton> { frame.Money!.Tap };

            // Quitting work and leaving the run every few minutes would make this a dull life.
            buttons.RemoveAll(b => b.Spoken.StartsWith("Save and go", StringComparison.Ordinal) || b.Label is "Hide all" or "No more tips" || (b.Label == "Quit" && step % 50 != 0));
            // Of three at random, the one tapped least, so that rare corners are reached too.
            string Name(PageButton b) => page.Screen + " " + (b.Label);
            PageButton button = Enumerable.Range(0, 3).Select(_ => buttons[(int)choices.NextBelow(buttons.Count)]).MinBy(b => tapped.GetValueOrDefault(Name(b)))!;
            string message = await button.Run();
            Assert.True(message.Length == 0 || message[^1] is '.' or '\u201d', button.Spoken + ": " + message);
            tapped[Name(button)] = tapped.GetValueOrDefault(Name(button)) + 1;
            if (step % 4 == 0) Pass(24);
            if (step == 20)
            {
                await _session.Game!.SubmitAsync(new OpenCard("secured_card", Money.FromUnits(500)));
                await _session.Game.SubmitAsync(new OpenBrokerage(Money.FromUnits(20_000)));
                await _session.Game.SubmitAsync(new MoveBrokerageCash(Money.FromUnits(10_000), true));
                await _session.Game.SubmitAsync(new PlaceOrder("peach", TradeSide.Buy, TradeType.Market, 5, 0, false));
            }
            if (step % 200 == 20 && (await _session.Game!.GetFirmsAsync()) is { Mine: { Count: 0 }, ForSale: { Count: > 0 } offers })
            {
                _session.Game.World.Submit(_session.Game.World.CentralBank, step, new TransferMoney(_session.Game.World.MoneyIssuer, _session.Game.World.PlayerCash, Money.FromUnits(150_000)));
                await _session.Game.SubmitAsync(new BuyFirm(offers[0].Number, offers[0].Asking));
            }
            if (step % 40 == 25 && (await _session.Game!.GetFirmsAsync()).Mine is { Count: > 0 } mine)
            {
                string[] places = { "firm", "firmplan", "firmboss", "firmmoney", "firmgoods", "firmsites", "firmsell", "gopublic", "firmsheet", "firmshares", "firmowner" };
                _app.Show((places.FirstOrDefault(place => !seen.Contains(place)) ?? places[(step / 40 + step / 440) % places.Length]) + ":" + mine[step / 40 % mine.Count].Number);
            }
            if (step % 200 == 130)
            {
                // Not every business needs something that comes in loads.
                foreach (var buyer in (await _session.Game!.GetFirmsAsync()).Mine)
                    if ((await _session.Game.GetFirmAsync(buyer.Number))!.Materials.Find(m => m.CanOrder) is { } wanted) _app.Show("firmorder:" + buyer.Number + ":" + wanted.Good);
            }
            if (step % 400 == 210 && (await _session.Game!.GetFirmsAsync()) is { Mine: { Count: > 0 and < 4 } holders, ForSale: { Count: > 0 } targets })
            {
                // Money for a business, so that it can buy shares and another business.
                _session.Game.World.Submit(_session.Game.World.CentralBank, 8_000_000 + step, new TransferMoney(_session.Game.World.MoneyIssuer, _session.Game.World.PlayerCash, Money.FromUnits(5_000_000)));
                await _session.Game.SubmitAsync(new MoveFirmMoney(holders[0].Number, Money.FromUnits(5_000_000), true));
                await _session.Game.SubmitAsync(new BuyFirm(targets[0].Number, targets[0].Asking, holders[0].Number));
                await _session.Game.SubmitAsync(new PlaceOrder("peach", TradeSide.Buy, TradeType.Market, 100, 0, false, holders[0].Number));
                _app.ShowSheet("order:peach:buy:" + holders[0].Number);
            }
            if (step % 100 == 65) _app.Show(new[] { "shipping", "goodabroad:motors", "import:motors:DEU", "goodabroad:grain", "import:coffee:BRA" }[(step / 100) % 5]);
            if (step % 150 == 95 && (await _session.Game!.GetLaunchesAsync()).Coming is { Count: > 0 } coming) _app.Show("soon:" + coming[0].Name);
            if (step % 300 == 140) _app.Show("feedback");
            if (step % 400 == 250) _app.Show("years");
            if (step % 200 == 134)
            {
                // A button picked at random may have turned them off. Step 130 already opens an order for a business.
                if (!seen.Contains("rival")) await _session.Game!.SubmitAsync(new RaceRivals(true));
                _app.Show("rivals");
            }
            if (step % 200 == 135 && (await _session.Game!.GetRivalsAsync()).All is { Count: > 0 } rivals) _app.ShowSheet("rival:" + rivals[0].Number);
            if (step % 200 == 40) _app.Show("weekly");
            if (step % 200 == 70) _app.Show("things");
            if (step % 100 == 74) _app.Show("dealer:" + new[] { "boatdealer", "cardealer", "bikedealer", "jeweler", "auctionhouse", "aircraftdealer" }[choices.NextBelow(6)]);
            if (step % 200 == 15) _app.Show("investors");
            if (step % 200 == 16 && _session.Game!.HasInvestors) _app.Show(new[] { "investor:7", "hedgefund:3", "traders:peach" }[choices.NextBelow(3)]);
            if (step % 100 == 85) _app.Show("myfund");
            if (step % 200 == 89) _app.ShowSheet("fundmoney");
            if (step % 100 == 39)
            {
                // Most buttons need an ETF, and a player who taps at random rarely has the money for one. No other page opens on this step.
                GameWorld world = _session.Game!.World;
                Send(world.CentralBank, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(2_000_000)));
                await _session.Game.SubmitAsync(new StartManager("Quillfeather Funds"));
                string ticker = "Q" + (char)('A' + step / 100 / 26) + (char)('A' + step / 100 % 26);
                await _session.Game.SubmitAsync(new LaunchEtf("Quillfeather " + ticker, ticker, Fix.Ratio(1, 200), (MixWay)(1 + step / 100 % 2), new long[] { world.FindListing("peach"), world.FindListing("gold_fund") }, null, Money.FromUnits(500_000)));
                if ((await _session.Game.GetManagerAsync()).Etfs is { Count: > 0 } etfs)
                {
                    string etf = etfs[(int)choices.NextBelow(etfs.Count)].Quote.Id;
                    _app.Show(new[] { "assetmanager", "etfbuild", "etfpick", "etf:" + etf, "etfbuild:" + etf, "company:" + etf }[step / 100 % 6]);
                }
            }
            if (step % 200 == 43)
            {
                if (step % 400 == 43) _app.ShowSheet("managermoney");
                else if ((await _session.Game!.GetManagerAsync()).Etfs is { Count: > 0 } run) _app.ShowSheet("etffee:" + run[^1].Quote.Id);
            }
            if (step % 100 == 72) _app.Show("thing:" + new[] { "dayboat", "goldwatch", "landscape", "superyacht", "lightjet" }[choices.NextBelow(5)]);
            if (step % 40 == 32)
            {
                // Not on a step that opens the player's own bank, which would cover it.
                GameWorld world = _session.Game!.World;
                string place = new[] { "brass_magpie", "marigold_court", "midnight_orchard" }[choices.NextBelow(3)];
                Send(world.CentralBank, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(2_000_000)));
                await _session.Game.SubmitAsync(new VisitCasino(place));
                _app.Show(new[] { "casinos", "casino:" + place, "blackjack", "roulette", "slots", "holdem" }[step / 40 % 6]);
            }
            if (step % 200 == 90)
            {
                GameWorld world = _session.Game!.World;
                if (world.Firms.OwnersFirms(world.Player).FirstOrDefault(f => f.Kind.IsCasino) is { } house) _app.Show("firmtables:" + house.Number);
                else
                {
                    Send(world.CentralBank, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(6_000_000)));
                    await _session.Game.SubmitAsync(new FoundFirm("card_room", world.Goods.Settings.Regions[0].Id, "Back Room " + step, Money.FromUnits(5_000_000), 0));
                }
            }
            if (step % 200 == 45) _app.Show("choices");
            if (step % 50 == 25 && _session.Game!.World.Choices is { Count: > 0 } stories) _app.ShowSheet("choice:" + stories[^1].Number);
            if (step % 400 == 330 && (await _session.Game!.GetYearsAsync()) is { Count: > 0 } years) _app.ShowSheet("year:" + years[0].Year);
            if (step % 200 == 110) _app.ShowSheet("statistics");
            if (step % 200 == 160) _app.ShowSheet("privacy");
            if (step % 200 == 190 && _session.Game!.World.Banks.Failures is { Count: > 0 } failures) _app.ShowSheet("bankfailure:" + failures[^1].Bank + ":" + failures[^1].Date.DayNumber);
            if (step % 200 == 170 && _session.Game!.World.Firms.Firms.FirstOrDefault(f => f.Owner == _session.Game.World.Player && f.Reports.Count > 0) is { } reporting)
                _app.ShowSheet("firmbooks:" + reporting.Number + ":" + reporting.Reports[^1].Year + "-" + reporting.Reports[^1].Quarter);
            if (step == 30 || (step % 400 == 230 && !seen.Contains("boss")))
            {
                // Enough to take over a company, so that running one is tried too. A rival may bid more, then another company is tried.
                GameWorld world = _session.Game!.World;
                Send(world.CentralBank, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(20_000_000_000)));
                await _session.Game.SubmitAsync(new MoveBrokerageCash(Money.FromUnits(20_000_000_000), true));
                target = world.Companies.Companies.First(c => world.Companies.IsSmall(c) && c.State == CompanyState.Listed);
                await _session.Game.SubmitAsync(new MakeOffer(target.Settings.Id, world.BoardPrice(target) * 2 / 100 * 100, Fix.Ratio(80, 100)));
            }
            if (step == 30)
            {
                _app.Show("launches");
                Assert.StartsWith("Saved as", await Tap("Save an example file"));
                File.WriteAllText(Path.Combine(_folder, "shared", "good.csv"), LaunchPack.Example);
                File.WriteAllText(Path.Combine(_folder, "shared", "bad.csv"), LaunchPack.Example.Replace("EXRO", "?"));
            }
            if (step % 200 == 35 && target is { State: CompanyState.Bought })
            {
                // Somebody else was quicker, so the next one it is.
                GameWorld world = _session.Game!.World;
                target = world.Companies.Companies.First(c => world.Companies.IsSmall(c) && c.State == CompanyState.Listed);
                await _session.Game.SubmitAsync(new MakeOffer(target.Settings.Id, world.BoardPrice(target) * 2 / 100 * 100, Fix.Ratio(80, 100)));
            }
            // Every fifteenth step opens another page further down, which would cover this one.
            if (step % 60 == 50 && target != null) _app.Show((target.Boss == _session.Game!.World.Player.Value && choices.NextBelow(4) > 0 ? "boss:" : "company:") + target.Settings.Id);
            if (step % 150 == 77) _app.Show("offer:" + _session.Game!.World.Companies.Companies[(int)choices.NextBelow(_session.Game.World.Companies.Companies.Count)].Settings.Id);
            if (step % 30 == 16 && _session.Game!.World.Launches is { Count: > 0 } launches) _app.Show("launch:" + launches[0].Number);
            if (step % 40 == 35) _app.Show(new[] { "freight", "keep:chips", "keep:paper", "keep:electricity", "kept:chips:north", "route:sea-east-west" }[choices.NextBelow(6)]);
            if (step % 120 == 36 && (await _session.Game!.GetFreightAsync()).Kept is { Count: > 0 } kept) _app.Show("kept:" + kept[0].Good + ":" + kept[0].RegionId);
            if (step % 200 == 30 && (await _session.Game!.GetCreditAsync()).Accounts.Find(account => account.IsCard) is { } card) _app.Show("card:" + card.Number);
            if (step % 15 == 0) _app.Show(new[] { "work", "study", "living", "debts", "taxes", "settings", "help", "economy", "journal", "coming", "orders", "credit", "borrow", "bankruptcy", "firms", "companies", "good:coffee", "company:peach", "sheet:peach", "launches", "founding", "founding:coffee_shop", "launchpack:good.csv", "launchpack:bad.csv", "loan:personal_loan", "newcard:preferred_card", "book:peach", "reserve", "cases" }[choices.NextBelow(29)]);
            if (step == 60)
            {
                foreach ((string company, CompanyStep what) in new[] { ("vantree", CompanyStep.Reorganize), ("quernhollow", CompanyStep.Close) })
                    Send(_session.Game!.World.GameOwner, new OwnerAction(OwnerReason.Test, new DecideCompany(company, what)));
            }
            if (step % 90 == 62 && (await _session.Game!.GetReserveAsync()).Cases is { Count: > 0 } cases) _app.Show("case:" + cases[(int)choices.NextBelow(cases.Count)].Case.Number);
            if (step % 50 == 47)
            {
                GameWorld world = _session.Game!.World;
                var own = world.Estate.Holdings.FirstOrDefault(h => h.Owner == world.Player);
                var firm = world.Firms.Firms.FirstOrDefault(f => f.Owner == world.Player);
                if (own != null && step % 100 == 47) _app.ShowSheet("askreserve:lot:" + own.Lot);
                else if (firm != null) _app.ShowSheet("askreserve:firm:" + firm.Number);
            }
            if (step % 200 == 65 && (await _session.Game!.GetBanksAsync()) is { Mine: { Count: 0 }, Waiting: null } banks)
            {
                // The Central Bank answers at once, so that running a bank is tried for long.
                GameWorld world = _session.Game!.World;
                BankQuote cheap = banks.Others.Where(b => b.Wanted > Money.Zero).MinBy(b => b.Wanted.Cents)!;
                Send(world.CentralBank, new TransferMoney(world.MoneyIssuer, world.PlayerCash, cheap.Wanted * Fix.FromInt(3)));
                CommandResult asked = await _session.Game.SubmitAsync(new ApplyToBuyBank(cheap.Number, cheap.Wanted));
                if (asked.Accepted) Send(world.GameOwner, new OwnerAction(OwnerReason.Test, new DecideBankApplication(world.Banks.Applications[^1].Number, true)));
                BankQuote other = banks.Others.Where(b => b.CompanyId.Length == 0 && b != cheap).MaxBy(b => b.Deposits.Cents)!;
                Send(world.GameOwner, new OwnerAction(OwnerReason.Test, new DecideBank(other.Number, BankStep.Close)));
            }
            if (step % 50 == 23)
            {
                // Most of what can be given costs more than somebody has who taps at random.
                GameWorld world = _session.Game!.World;
                Send(world.CentralBank, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(3_000_000)));
                string cause = new[] { "hospital", "school", "college", "library", "museum", "shelter" }[step / 50 % 6], name = world.Actors.NameOf(world.Player);
                GiftKind gift = world.Giving.Find(cause)!.Gifts.Last(item => item.Price <= Money.FromUnits(2_500_000));
                await _session.Game.SubmitAsync(new GiveNamed(cause, gift.Id, world.Estate.Map.Cities[0].Id, name, step % 100 == 23));
                _app.Show(new[] { "giving", "cause:" + cause, "gift:" + cause + ":" + gift.Id, "reputation", "named:" + (world.NamedGifts.Count > 0 ? world.NamedGifts[^1].Number : 1) }[step / 50 % 5]);
            }
            if (step % 200 == 173) _app.ShowSheet(step % 400 == 173 ? "give:school" : "givecity");
            if (step % 20 == 8 && (await _session.Game!.GetBanksAsync()).Mine is { Count: > 0 } myBanks)
                _app.Show(new[] { "bank", "bankplan", "bankadvanced", "bankboss", "bankmoney", "bankloan", "bankbranches", "bankrules", "banksell" }[step / 20 % 9] + ":" + myBanks[0].Number);
            if (step % 40 == 21) _app.Show("stories");
            if (step % 200 == 117) _app.Show("worth");
            if (step % 120 == 101) _app.Show(new[] { "desk:peach", "desk:vantree" }[step / 120 % 2]);
            if (step % 200 == 115) _app.ShowSheet("yourlist:peach");
            if (step % 40 == 6) _app.Show(new[] { "town:0", "townmap:3", "citylots:0", "savedlots", "town:9", "lot:12", "citysales:0", "walk:4" }[step / 40 % 8]);
            if (step % 200 == 7) _app.ShowSheet("sortlots:town");
            if (step % 50 == 11) _app.Show(new[] { "goal", "richlist", "achievements", "records" }[choices.NextBelow(4)]);
            if (step % 100 == 61 && (await _session.Game!.GetRichListAsync()).Rows.Find(row => row.Number > 0) is { } someone) _app.Show("rich:" + someone.Number);
            if (step % 30 == 27)
            {
                FamilyView family = await _session.Game!.GetFamilyAsync();
                var places = new List<string> { "family", "partner", "newchild", "passing", "trusts", "newtrust" };
                places.AddRange(family.Children.Concat(family.Others).Take(3).Select(item => "relative:" + item.Number));
                places.AddRange(family.Trusts.Take(2).Select(item => "trust:" + item.Number));
                _app.Show(places.Find(place => !seen.Contains(place.Split(':')[0])) ?? places[(int)choices.NextBelow(places.Count)]);
            }
            if (step > 1_000 && step % 60 == 27)
            {
                GameWorld world = _session.Game!.World;
                Send(world.CentralBank, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(1_000_000)));
                if ((await _session.Game.GetFamilyAsync()).Children.Count == 0) await _session.Game.SubmitAsync(new PlanChild(true, ""));
                else await _session.Game.SubmitAsync(new OpenTrust("For later", "mix", Money.FromUnits(50_000)));
            }
            if (step == 1_000)
            {
                // A long life goes by, a child comes at the very end, and then somebody new carries on.
                GameWorld world = _session.Game!.World;
                for (int i = 0; i < 5; i++) Assert.True(Send(world.GameOwner, new OwnerAction(OwnerReason.Test, new AgeFamily(world.Player, 20))).Accepted);
                Send(world.CentralBank, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(1_000_000)));
                CommandResult asked = await _session.Game.SubmitAsync(new PlanChild(true, ""));
                Assert.True(asked.Accepted || asked.Message.Contains("on the way"), asked.Message);
            }
            if (step > 1_000 && step % 50 == 13 && _session.Game!.World.PlayerPerson.IsMinor)
                Send(_session.Game.World.GameOwner, new OwnerAction(OwnerReason.Test, new AgeFamily(_session.Game.World.Player, 20)));
            if (step % 60 == 33) _app.Show(new[] { "banks", "openbank", "openbank:community", "openbank:regional", "bankguide" }[choices.NextBelow(5)]);
            if (step % 180 == 93 && (await _session.Game!.GetBanksAsync()).Others is { Count: > 0 } theirs) _app.Show("bank:" + theirs[(int)choices.NextBelow(theirs.Count)].Number);
            // Buttons picked at random rarely leave an order waiting, so one is placed far below the price.
            if (step % 150 == 57 && (await _session.Game!.GetPortfolioAsync()) is { HasAccount: true } held)
            {
                if (held.Orders.Count == 0) await _session.Game.SubmitAsync(new PlaceOrder("peach", TradeSide.Buy, TradeType.Limit, 1, (await _session.Game.GetCompanyAsync("peach"))!.Quote.Price / 200 * 100, true));
                held = await _session.Game.GetPortfolioAsync();
                if (held.Orders.Count > 0) _app.ShowSheet("change:" + held.Orders[(int)choices.NextBelow(held.Orders.Count)].Number);
            }
            if (step % 50 == 3)
            {
                // A giant project takes more money than a player who taps at random ever has, and years. The next month ends the step.
                GameWorld world = _session.Game!.World;
                string kind = new[] { "team", "island", "space", "district" }[step / 50 % 4];
                if (!richest) Send(world.CentralBank, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(20_000_000_000)));
                if (world.GiantOf(world.Player, kind) == null && seen.Contains("giantstart")) await _session.Game.SubmitAsync(new BeginGiant(kind, "Quill " + kind, "new_yarrow", 0, kind == "team" ? "soccer" : "", 1, 2));
                Giant? giant = world.GiantOf(world.Player, kind);
                if (giant is { IsBuilding: false } && world.StepOf(giant) != null) await _session.Game.SubmitAsync(new BuildGiant(giant.Number, 0));
                if (giant is { IsBuilding: true } && step % 100 == 53) GiantScreenTests.Hurry(giant, 0.99m);
                var places = new List<string> { "giants", "giantstart:" + kind };
                if (giant != null) places.Add("giant:" + giant.Number);
                if (giant?.Team != null) places.Add("giantteam:" + giant.Number);
                if (giant != null && world.StadiumOf(giant) is { } ground) places.Add("stadium:" + (ground.Neighborhood * LotMaker.NumbersPerPlace + ground.Block * 4));
                _app.Show(places.Find(place => !seen.Contains(place.Split(':')[0])) ?? places[(int)choices.NextBelow(places.Count)]);
            }
            if (step % 200 == 104) _app.ShowSheet("giantcity:" + new[] { "island", "space" }[step / 200 % 2]);
            if (step % 100 == 0 && (await _session.Game!.GetJournalAsync()).Entries is { Count: > 0 } trades) _app.ShowSheet("trade:" + trades[(int)choices.NextBelow(trades.Count)].Id);
        }
        string[] expected =
        {
            "market", "company", "chart", "statement", "sheet", "firmsheet", "book", "economy", "order", "change", "portfolio", "worth", "coming", "orders", "free", "money", "journal", "trade", "property", "companies", "news",
            "profile", "work", "study", "living", "debts", "taxes", "settings", "statistics", "privacy", "help", "glossary", "explain", "term", "warning",
            "credit", "borrow", "loan", "newcard", "card", "bankruptcy",
            "good", "firms", "firm", "firmplan", "firmboss", "firmmoney", "firmgoods", "firmsites", "firmsell", "firmbooks", "firmshares", "firmowner", "soon", "feedback", "freight", "route", "keep", "kept", "firmorder", "shipping", "goodabroad", "import",
            "stories", "launches", "launch", "launchpack", "founding", "gopublic", "offer", "boss", "reserve", "cases", "case", "askreserve",
            "banks", "openbank", "bank", "bankadvanced", "bankguide", "bankplan", "bankboss", "bankmoney", "bankloan", "bankbranches", "bankrules", "banksell", "bankbooks", "bankfailure", "goal", "result", "richlist", "rich", "achievements", "records",
            "desk", "yourlist", "rivals", "rival", "choices", "choice", "things", "thing", "dealer", "investors", "investor", "hedgefund", "traders", "citysales", "myfund", "fundmoney", "assetmanager", "managermoney", "etfbuild", "etfpick", "etf", "etffee", "casinos", "casino", "blackjack", "roulette", "slots", "holdem", "giving", "cause", "gift", "named", "reputation", "give", "givecity", "firmtables", "weekly", "years", "year", "family", "partner", "relative", "newchild", "passing", "trusts", "trust", "newtrust", "farewell",
            "giants", "giantstart", "giantcity", "giant", "giantteam", "stadium",
        };
        Assert.Empty(expected.Except(seen));
        Assert.True(tapped.Count > 150, tapped.Count + " different buttons");
        Assert.Equal(Money.Zero, _session.Game!.World.LedgerSum());
    }

    /// <summary>The world map, every country and city, and what can be done with a building in another country.</summary>
    [Theory]
    [InlineData(375, 1.0f)]
    [InlineData(440, 1.35f)]
    public async Task Every_page_about_another_country_fits_and_names_its_place(float width, float scale)
    {
        await Start();
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(200_000_000)));
        var layout = new PageLayout(new LayoutOptions { Width = width, TextScale = scale });
        async Task<Page> Look(string place)
        {
            _app.Show("property");
            if (place != "property") _app.Show(place);
            AppFrame frame = await _app.BuildAsync();
            Check(layout, frame);
            return frame.Sheet ?? frame.Page;
        }

        await Look("property");
        foreach (string part in new[] { "World", "Europe", "Asia and Australia", "The Americas", "United States" })
        {
            await Tap(part);
            Check(layout, await _app.BuildAsync());
            MapScene scene = (await Front()).Items.OfType<MapItem>().Single().Scene;
            Assert.All(scene.Pins, pin => Assert.True(pin.X >= 0 && pin.X <= scene.Width && pin.Y >= 0 && pin.Y <= scene.Height, part + " " + pin.Text));
            Assert.All(scene.Shapes, shape => Assert.True(shape.Corners.Length >= 6, part));
        }
        CountryView country = await game.GetCountryAsync();
        Assert.Equal(23, country.Abroad.Count);
        Page list = await Look("nations");
        foreach (StateView nation in country.Abroad)
        {
            Assert.Contains(list.Items.OfType<RowItem>(), row => row.Title == nation.Name);
            Page page = await Look("state:" + nation.Index);
            Assert.Equal(nation.Name, page.Title);
            Assert.DoesNotContain(page.Items.OfType<TextItem>(), text => text.Text.Contains(".."));
            foreach (int city in nation.Cities) Assert.Equal(country.Cities[city].Name, (await Look("city:" + city)).Title);
            await Look("trip:" + nation.Cities[0]);
        }
        await Look("offices");
        await Look("travel");

        // Goods from and to other countries, with loads on every map
        Assert.True((await game.SubmitAsync(new BuyGoods("grain", "south", 200_000))).Accepted);
        await Look("shipping");
        await Look("good:motors");
        await Look("goodabroad:motors");
        await Tap("Sell there");
        Check(layout, await _app.BuildAsync());
        await Look("import:motors:DEU");
        await Tap("$50,000");
        await Tap("Midwest");
        await Tap("Choose");
        Check(layout, await _app.BuildAsync());
        foreach ((string from, string way) in new[] { ("CHN", "ship"), ("DEU", "ship"), ("MEX", "truck"), ("ARE", "plane") }) Assert.True((await game.SubmitAsync(new BuyAbroad("motors", "west", from, way, 20_000))).Accepted);
        await Look("kept:grain:south");
        await Tap("Sell in another country");
        await Tap("All 23 countries");
        Check(layout, await _app.BuildAsync());
        Assert.True((await game.SubmitAsync(new SendAbroad("grain", "south", "JPN", "ship", 100_000))).Accepted);
        for (int days = 0; days < 3; days++)
        {
            Pass(48);
            if ((await _app.BuildAsync()).Sheet is Page { Title: "You reached your goal" }) await Tap("Close"); // The money given above reaches it.
            await Look("shipping");
            foreach (string part in new[] { "World", "Europe", "Asia and Australia", "The Americas" })
            {
                await Tap(part);
                Check(layout, await _app.BuildAsync());
                MapScene scene = (await Front()).Items.OfType<MapItem>().Single().Scene;
                Assert.All(scene.Pins, pin => Assert.True(pin.X >= 0 && pin.X <= scene.Width && pin.Y >= 0 && pin.Y <= scene.Height, part + " " + pin.Text));
                Assert.All(scene.Shapes, shape => Assert.True(shape.Corners.Length >= 6, part));
            }
        }
        await Look("freight");

        CityQuote munich = country.Cities.First(city => city.Id == "munich");
        LotQuote? lot = null;
        foreach (TownQuote town in (await game.GetCityAsync(munich.Index))!.Towns)
            lot ??= (await game.GetTownAsync(town.Index))!.Lots.FirstOrDefault(item => item.Building.Length > 0 && !item.HasAuction && item.Asking < Money.FromUnits(20_000_000));
        await Look("buylot:" + lot!.Number);
        await Look("townmap:" + (await game.GetCityAsync(munich.Index))!.Towns[0].Index);
        Assert.True((await game.SubmitAsync(new BuyLot(lot.Number, (await game.GetLotAsync(lot.Number))!.PriceNow, Money.Zero, 0, false))).Accepted);
        Assert.True((await game.SubmitAsync(new OpenOffice("munich", -1))).Accepted);
        foreach (string place in new[] { "lot:", "rentout:", "uselot:", "mortgage:", "selllot:", "upgrade:", "build:", "sign:" }) await Look(place + lot.Number);
        Page there = await Look("lot:" + lot.Number);
        Assert.Contains(there.Items.OfType<HeadingItem>(), item => item.Title == "In Germany");
        Assert.DoesNotContain(there.AllButtons(), button => button.Label.StartsWith("Live", StringComparison.Ordinal));
        await Look("office:" + munich.State);
        await Look("offices");
        await Look("state:" + munich.State);
    }

    [Fact]
    public async Task Pages_about_businesses_in_other_countries_say_and_do_what_they_should()
    {
        await Start();
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(200_000_000)));
        var layout = new PageLayout(new LayoutOptions { Width = 375 });
        async Task<Page> Look(string place)
        {
            _app.Show("market");
            _app.Show(place);
            AppFrame frame = await _app.BuildAsync();
            Check(layout, frame);
            return frame.Sheet ?? frame.Page;
        }
        async Task Tap(string label)
        {
            AppFrame frame = await _app.BuildAsync();
            Page page = frame.Sheet ?? frame.Page;
            PageButton button = page.AllButtons().FirstOrDefault(item => item.Label == label) ?? throw new InvalidOperationException(label + " is not on " + page.Screen);
            await button.Run();
            Check(layout, await _app.BuildAsync());
        }

        Pass(24 * 30);
        if ((await _app.BuildAsync()).Sheet is Page { Title: "You reached your goal" }) await Tap("Close"); // The starting money reaches it.
        Page list = await Look("firmnations");
        foreach (string sort in new[] { "Most customers", "Lowest tax", "Lowest pay", "Doing best", "Yours", "Name" }) await Tap(sort);
        List<FirmNationQuote> nations = await game.GetFirmNationsAsync();
        Assert.Equal(23, nations.Count);
        foreach (FirmNationQuote nation in nations)
        {
            Assert.Contains(list.Items.OfType<RowItem>(), row => row.Title == nation.Name);
            Page page = await Look("firmnation:" + nation.Id);
            Assert.Equal("Business in " + nation.Called, page.Title);
            Assert.Single(page.Items.OfType<RowItem>(), row => row.Key.StartsWith("offer ", StringComparison.Ordinal));
            Assert.Equal("Start in " + nation.Called, (await Look("founding:" + nation.Id)).Title);
            Assert.Contains((await Look("state:" + nation.State)).Items.OfType<RowItem>(), row => row.Key == "firmnation");
        }
        foreach (StartKindView kind in (await game.GetStartsAsync("NLD")).Kinds)
        {
            Page page = await Look("founding:NLD:" + kind.Id);
            Assert.Equal("Start in the Netherlands", page.Subtitle);
            Assert.DoesNotContain(page.Items, item => item.Key is "hours" or "region");
        }
        foreach (string nowhere in new[] { "founding:XXX", "founding:NLD:warehouse", "firmnation:XXX", "firmnation:" }) await Look(nowhere);

        await Look("founding:NLD:furniture_maker");
        FieldItem name = (await _app.BuildAsync()).Page.Items.OfType<FieldItem>().First(item => item.Key == "name");
        name.Typed!("Tulip Chairs");
        await Tap("Start it");
        if ((await _app.BuildAsync()).Sheet != null) await Tap("Start it");
        FirmQuote mine = Assert.Single((await game.GetFirmsAsync()).Mine);
        Assert.Equal(("Tulip Chairs", "in the Netherlands"), (mine.Name, mine.Where));
        FirmQuote offer = (await game.GetFirmNationAsync("JPN"))!.ForSale[0];
        await Look("firms");
        await Look("firm:" + offer.Number);
        Assert.True((await game.SubmitAsync(new BuyFirm(offer.Number, offer.Asking))).Accepted);
        Pass(24 * 100);
        foreach (FirmQuote firm in (await game.GetFirmsAsync()).Mine)
        {
            Page page = await Look("firm:" + firm.Number);
            Assert.Contains(page.Items.OfType<HeadingItem>(), item => item.Title == "In " + firm.Region);
            Assert.DoesNotContain(page.Items, item => item.Key == "gopublic");
            foreach (string place in new[] { "firmplan:", "firmboss:", "firmgoods:", "firmsites:", "firmmoney:", "firmsheet:", "firmshares:", "firmowner:", "firmsell:", "firmorder:" }) await Look(place + firm.Number);
            Assert.DoesNotContain((await Look("firmmoney:" + firm.Number)).Items, item => item.Key is "reserve" or "tax");
            Assert.DoesNotContain((await Look("firmboss:" + firm.Number)).AllButtons(), button => button.Label == "Run it myself");
        }
        Assert.Contains((await Look("firmnation:NLD")).Items.OfType<HeadingItem>(), item => item.Title == "Yours");
        await Look("companies");
        await Look("portfolio");
        await Look("property");
        await Tap("World");
        string report = game.GetRunReport();
        Assert.Contains("business furniture_maker in Netherlands", report);
        Assert.DoesNotContain("Tulip", report);
    }

    private void Pass(int hours)
    {
        _session.Game!.Pass(hours);
    }

    internal static void Check(PageLayout layout, AppFrame frame)
    {
        foreach (Page? page in new Page?[] { frame.Page, frame.Sheet })
        {
            if (page == null) continue;
            Assert.Empty(page.Items.GroupBy(i => i.Key).Where(g => g.Count() > 1 || g.Key.Length == 0).Select(g => page.Screen + " " + g.Key));
            Assert.True(page.Title.Length > 0, page.Screen);
            foreach (PageButton button in page.AllButtons()) Assert.True(button.Label.Length > 0 && button.Spoken.Length > 0, page.Screen + " " + button.Label);
        }
        View screen = layout.Screen(frame, PageButton.Do("Done.", "Done.", () => ""), frame.Result);
        foreach (View view in screen.All())
        {
            string where = frame.Page.Screen + " " + frame.Sheet?.Screen + ": " + view.Words + view.Spoken;
            if (view.Kind == ViewKind.Text) Assert.True(view.Size >= PageLayout.SmallestText && view.Words.Length > 0, "Text is too small or empty on " + where);
            if (view.Kind == ViewKind.Icon) Assert.NotEmpty(Icons.Steps(view.Name));
            if (view.Kind == ViewKind.Picture) Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "art", HomeColors.Bare(view.Name) + (view.Name.StartsWith("photo/", StringComparison.Ordinal) ? ".jpg" : view.Name.StartsWith("moment/", StringComparison.Ordinal) ? ".jpg.bytes" : ".png"))), view.Name);
            if (view.Tap == null) continue;
            Assert.True(view.Spoken.Length > 0, "VoiceOver has nothing to say on " + where);
            if (view.Key != "scrim" && !view.Covers) Assert.True(Math.Max(view.Height, view.MinHeight) >= PageLayout.Touch, "Too low to tap: " + where);
            Assert.DoesNotContain(view.Children.SelectMany(child => child.All()), inner => inner.Tap != null);
        }
    }

    private static string Dollars(Money amount) => (amount < Money.Zero ? "-$" : "$") + Math.Abs(amount.Cents / 100_000_000_000m).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "B";

    [Fact]
    public async Task The_sheet_of_a_company_shows_every_line_and_its_columns_add_up()
    {
        await Start();
        GameWorld world = _session.Game!.World;
        GameDate began = world.Today;
        TestPack.Run(world, 420);
        int quarters = 0;
        foreach (Company company in world.Companies.Companies.Take(12).ToArray())
        {
            for (int i = 1; i < company.Statements.Count; i++)
            {
                Statement before = company.Statements[i - 1], now = company.Statements[i];
                if (now.Year < began.Year || (now.Year == began.Year && now.Quarter < began.Quarter)) continue; // Made up when the run began, with the same cash all along.
                if (TestPack.TookOver(world, company, now)) continue; // Shown on its own line, "Other money in or out".
                quarters++;
                Assert.Equal(now.Cash - before.Cash, now.FreeCash + now.Borrowed - now.Dividends - now.Buybacks);
            }
        }

        Assert.True(quarters >= 36, quarters + " quarters");

        _app.Show("company:peach");
        await Tap("Open", "sheet");
        TableItem[] tables = (await Front()).Items.OfType<TableItem>().ToArray();
        Assert.Equal(new[] { "Profit and loss", "Cash flow", "Balance sheet" }, tables.Select(t => t.Title));
        Statement newest = world.Companies.Companies.First(c => c.Settings.Id == "peach").Statements[^1];
        Assert.Equal("Q" + newest.Quarter + " " + newest.Year, tables[0].Columns[0]);
        Assert.Equal(Dollars(newest.Revenue), tables[0].Lines[0].Values[0]);
        Assert.Equal(Dollars(newest.Profit), tables[0].Lines.Single(l => l.Label == "Profit").Values[0]);
        Assert.Equal(Dollars(newest.Assets), tables[2].Lines.Single(l => l.Label == "Everything it has").Values[0]);
        Assert.DoesNotContain(tables[1].Lines, l => l.Label == "Other money in or out");

        await Tap("Older");
        string[] older = (await Front()).Items.OfType<TableItem>().First().Columns.ToArray();
        Assert.NotEqual(tables[0].Columns, older);
        await Tap("Newer");
        Assert.Equal(tables[0].Columns, (await Front()).Items.OfType<TableItem>().First().Columns);

        await Tap("Years", "periods");
        TableItem year = (await Front()).Items.OfType<TableItem>().First();
        int shown = int.Parse(year.Columns[0]);
        Money sales = Money.Zero;
        foreach (Statement q in world.Companies.Companies.First(c => c.Settings.Id == "peach").Statements.Where(q => q.Year == shown)) sales += q.Revenue;
        Assert.Equal(Dollars(sales), year.Lines[0].Values[0]);
    }

    [Fact]
    public async Task Every_main_screen_has_an_explanation()
    {
        await Start();
        foreach (string screen in new[] { "walk:0", "market", "economy", "reserve", "cases", "case:1", "askreserve:lot:1", "portfolio", "worth", "coming", "orders", "money", "journal", "property", "companies", "news", "profile", "work", "study", "living", "debts", "taxes", "credit", "borrow", "bankruptcy", "loan:starter_loan", "newcard:secured_card", "company:gold_fund", "sheet:peach", "good:paper", "firms", "freight", "route:rail-north-east", "keep:paper", "stories", "launches", "launch:1", "launchpack:x.csv", "founding", "founding:coffee_shop", "gopublic:1", "firmshares:1", "firmowner:1", "soon:Nobody", "feedback", "offer:peach", "boss:peach", "banks", "openbank", "openbank:national", "bank:1", "bankadvanced:1", "bankguide", "bankguide:3", "bankguide:7", "bankplan:1", "bankboss:1", "bankmoney:1", "bankloan:1", "bankbranches:1", "bankrules:1", "banksell:1", "family", "partner", "newchild", "passing", "trusts", "newtrust", "town:0", "townmap:0", "citylots:0", "savedlots", "lot:0", "grand", "ranches", "shore", "auctions" })
        {
            _app.Show(screen);
            await Tap("?");
            Page help = await Front();
            Assert.Equal("explain", help.Screen);
            Assert.Contains(help.Items, item => item is TextItem);
            await Tap("Close");
        }
    }

    [Fact]
    public async Task Privacy_leads_to_the_policy_and_a_child_cannot_send_notes()
    {
        await Start();
        _app.Show("settings");
        Assert.Contains((await Front()).Items, item => item.Key == "feedback");
        _box.IsClosed = true;
        Assert.DoesNotContain((await Front()).Items, item => item.Key == "feedback");
        await Tap("Open", "privacy");
        Assert.Equal("privacy", (await Front()).Screen);
        await Tap("Read the full privacy policy");
        await Tap("Get help on our website");
        Assert.Equal(new[] { HelpScreens.PrivacyLink, HelpScreens.HelpLink }, _links);
        _app.Show("feedback");
        Assert.DoesNotContain((await Front()).Items, item => item is FieldItem);
    }

    [Fact]
    public async Task Settings_list_every_version_and_the_newest_is_the_one_being_built()
    {
        await Start();
        _app.Show("settings");
        await Tap("Open", "versions");
        Page page = await Front();
        Assert.Equal("versions", page.Screen);
        Assert.Equal(Guide.Versions.Count, page.Items.OfType<TextItem>().Count());
        Assert.DoesNotContain(page.Items.OfType<TextItem>(), item => item.Words.Contains("owner's menu"));

        // The era pack only gets a new number when something in it changes, so that recordings stay good.
        string build = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "iphone.yml")).Single(line => line.Trim().StartsWith("version: ", StringComparison.Ordinal)).Trim();
        Assert.Equal("version: \"" + Guide.Versions[0].Number + "\"", build);
        Assert.Contains(Guide.Versions, version => version.Number == TestPack.Modern.Settings.ContentVersion);
    }

    /// <summary>Ages the family until the player's character has died, and builds the screen that shows it.</summary>
    private async Task EndLife()
    {
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        for (int age; (age = world.PlayerPerson.AgeOn(world.Today)) < 110;)
            Assert.True(world.Submit(world.GameOwner, age, new OwnerAction(OwnerReason.Test, new AgeFamily(world.Player, Math.Min(20, 110 - age)))).Accepted);
        for (int day = 0; day < 33 && !game.IsStopped; day++) Pass(24);
        Assert.True(game.IsStopped);
        Assert.Equal("farewell", (await Front()).Screen);
        Assert.True(_app.HoldsTime);
    }

    [Fact]
    public async Task A_goodbye_waits_until_a_child_is_picked()
    {
        await Start();
        LocalGameService game = _session.Game!;
        GameWorld world = game.World;
        Assert.True(world.Rules.Aging);
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(300_000)));
        await game.SubmitAsync(new PlanChild(true, "Robin"));
        TestPack.Run(world, 400);
        Assert.Single((await game.GetFamilyAsync()).Children);
        await EndLife();
        Page farewell = await Front();
        Assert.Null(farewell.Help);
        Assert.Empty(farewell.Footer);
        _app.Show("market");
        Assert.Equal("farewell", (await Front()).Screen);
        await Tap("Carry on");
        Assert.Equal("market", (await Front()).Screen);
        Assert.False(_app.HoldsTime);
        Assert.StartsWith("Robin", world.Actors.NameOf(world.Player));
        long tick = world.CurrentTick;
        Pass(24);
        Assert.True(world.CurrentTick > tick);
    }

    [Fact]
    public async Task Without_children_the_run_ends_and_is_listed_with_those_who_grew_old()
    {
        await Start();
        string name = _session.Game!.World.Actors.NameOf(_session.Game.World.Player);
        await EndLife();
        await Tap("See the result");
        Assert.Equal("result", (await Front()).Screen);
        await Tap("Close");
        Assert.Contains((await Front()).Items, item => item.Key == "over");
        _app.Show("records");
        (await Front()).AllButtons().Single(button => button.Spoken == "Runs in which people grow old" || button.Label == "Growing old");
        Assert.DoesNotContain((await Front()).Items.OfType<RowItem>(), row => row.Title.Contains(name)); // A money goal that was not reached is no result.
        _app.Show("market");
        await Tap("All runs", "over");
        Assert.Equal("start", (await Front()).Screen);
    }

    [Fact]
    public async Task The_first_goal_leads_from_a_new_run_to_a_first_share()
    {
        await Start();
        _settings.Tips = false;
        _settings.Lessons = false;
        _app.Show("portfolio");
        Assert.Contains((await Front()).Items, item => item.Key == "step"); // First a job, then the account.
        Assert.DoesNotContain((await Front()).Items, item => item.Key == "brokerage");
        LocalGameService game = _session.Game!;
        game.World.Submit(game.World.CentralBank, 1, new TransferMoney(game.World.MoneyIssuer, game.World.PlayerCash, Money.FromUnits(5_000)));
        _app.ShowSheet("order:peach:buy"); // Buying something asks for it too.
        await Tap("Open account", "brokerage");
        TestPack.Run(game.World, 1);
        _app.HideSheets();
        while (!game.World.IsStockMarketOpen) game.World.Tick();
        await game.SubmitAsync(new MoveBrokerageCash(Money.FromUnits(3_000), true));

        string cheap = (await game.GetMarketAsync()).Quotes.OrderBy(q => q.Price).First().Id;
        _app.Show("company:" + cheap);
        await Tap("Buy");
        Assert.Equal("Enter a whole number above zero.", await Tap("Buy"));
        (await Item<FieldItem>("shares")).Typed("2");
        await Tap("Trying it out", "reasons");
        await Tap("Buy 2 shares");
        Page now = await Front();
        if (now.Screen == "warning") await now.Footer[1].Run();
        Assert.Equal("company", (await Front()).Screen);
        Pass(24);
        JournalEntry trade = Assert.Single((await game.GetJournalAsync()).Entries);
        Assert.Equal(2, trade.Shares);
        Assert.Equal(TradeReason.TryingItOut, trade.Reason);

        _app.Show("portfolio");
        await Front();
        Assert.True(_settings.IsStepDone("account") && _settings.IsStepDone("trade") && _settings.IsStepDone("note"));
    }

    [Fact]
    public async Task Tips_and_warnings_can_be_turned_off_and_brought_back()
    {
        await Start();
        _app.Show("portfolio");

        // A lesson that is offered comes first. The tips wait until it is answered.
        Assert.DoesNotContain((await Front()).Items, item => item.Key.StartsWith("tip ", StringComparison.Ordinal));
        await Tap("Not now");
        PageItem tip = (await Front()).Items.First(item => item.Key.StartsWith("tip ", StringComparison.Ordinal));
        await tip.Buttons.First().Run();
        Assert.DoesNotContain((await Front()).Items, item => item.Key == tip.Key);

        _session.Game!.World.Submit(_session.Game.World.CentralBank, 1, new TransferMoney(_session.Game.World.MoneyIssuer, _session.Game.World.PlayerCash, Money.FromUnits(5_000)));
        await _session.Game.SubmitAsync(new OpenBrokerage(Money.FromUnits(2_000)));
        _app.Show("money");
        ToggleItem margin = await Item<ToggleItem>("margin");
        await margin.Tap.Run();
        Assert.Equal("warning", (await Front()).Screen);
        await Tap("Go back");
        Assert.False((await _session.Game.GetPortfolioAsync()).Margin);

        await (await Item<ToggleItem>("margin")).Tap.Run();
        await (await Item<ToggleItem>("never")).Tap.Run();
        await (await Front()).Footer[1].Run();
        Assert.True((await _session.Game.GetPortfolioAsync()).Margin);
        Assert.True(_settings.IsWarningOff("margin"));

        await _session.Game.SubmitAsync(new SetMargin(false));
        await (await Item<ToggleItem>("margin")).Tap.Run();
        Assert.True((await _session.Game.GetPortfolioAsync()).Margin);
        _settings.ResetHelp();
        Assert.False(_settings.IsWarningOff("margin"));
    }

    [Fact]
    public async Task Leaving_and_returning_follows_the_time_away_setting()
    {
        await Start();
        await _app.BuildAsync();
        _app.Show("settings");
        await (await Item<ToggleItem>("away")).Tap.Run();
        _now += LocalGameService.MillisecondsPerDayAway * 2L;
        _session.ComeBack();
        Assert.Null(_session.Away);

        await (await Item<ToggleItem>("away")).Tap.Run();
        _now += LocalGameService.MillisecondsPerDayAway * 2L;
        _session.ComeBack();
        Assert.Equal(2, _session.Away!.Days);
        Page away = await Front();
        Assert.Equal("While you were away", away.Title);
        Assert.True(_session.Game!.IsSlow);
        await Tap("Done");
        await _app.BuildAsync();
        Assert.False(_session.Game.IsSlow);
        Assert.Null(_session.Away);

        // Opening the save again, as after a crash, must not run the same two days twice.
        GameSession reopened = NewSession();
        Assert.Equal("", reopened.Open(1));
        Assert.Null(reopened.Away);
        Assert.Equal(GameDate.Of(2027, 1, 3), reopened.Game!.World.Today);
    }

    [Fact]
    public async Task A_skipped_quarter_is_summed_up_and_every_line_opens_its_screen()
    {
        await Start("graduate");
        _app.Show("portfolio");
        var opened = new SortedSet<string>();
        for (int quarter = 0; quarter < 6; quarter++)
        {
            foreach (JobView job in (await _session.Game!.GetJobsAsync()).Where(job => job.Status == JobStatus.Open).Take(3)) await _session.Game.SubmitAsync(new ApplyForJob(job.Id));
            _session.Away = _session.Game.SkipToNextQuarter();
            AwayReport report = _session.Away!;
            Page page = await Front();
            var hero = (HeroItem)page.Items.Single(item => item is HeroItem);
            Assert.Equal((await _session.Game.GetWorthAsync()).Now, report.NetWorthAfter);
            Assert.NotEqual("", hero.Value);
            foreach (RowItem row in page.Items.OfType<RowItem>().Where(row => row.Tap != null).ToList())
            {
                _session.Away = report;
                await row.Tap!.Run();
                Assert.Null(_session.Away);
                opened.Add((await Front()).Screen);
            }
        }
        Assert.Contains("work", opened);
        Assert.Contains("economy", opened);
    }

    [Fact]
    public async Task Problems_become_sentences()
    {
        Assert.Equal("This slot is empty.", _session.Open(4));
        Directory.CreateDirectory(Path.Combine(_folder, "shared"));
        File.WriteAllText(Path.Combine(_folder, "shared", "bad.tycoonsave"), "hello");
        await Tap("Open", "copies");
        Assert.Contains("not a save from this game", await Tap("Add", "copy bad.tycoonsave"));
        await (await Front()).Help!.Run();
        for (int i = 0; i < SaveStore.Slots; i++)
        {
            Assert.Equal("", await Start());
            _session.Close();
        }
        Assert.Contains("slots are in use", await Start());
        Assert.Null(_session.Game);

        File.WriteAllText(Path.Combine(_folder, "saves", "slot-1.save"), "x");
        File.Delete(Path.Combine(_folder, "saves", "slot-1.backup"));
        Assert.Equal("Slot 1 is damaged", (await Item<CardItem>("slot 1")).Title);
    }

    [Fact]
    public void Text_reads_well_on_everything_it_is_written_on()
    {
        foreach (ColorChoice choice in Enum.GetValues<ColorChoice>())
        {
            foreach (Ink paper in new[] { Ink.Background, Ink.Sheet, Ink.Raised })
            foreach (Ink ink in new[] { Ink.Text, Ink.QuietText, Ink.Up, Ink.Down, Ink.Accent, Ink.Warning })
                Assert.True(Theme.Contrast(Theme.Color(ink, choice), Theme.Color(paper, choice)) >= 4.5, choice + ": " + ink + " on " + paper);
            Assert.True(Theme.Contrast(Theme.Color(Ink.MainButtonText, choice), Theme.Color(Ink.MainButton, choice)) >= 4.5);

            // The top of the screen runs from one color to another. Money and time begin under the phone's own clock, and what a page says begins under them.
            foreach ((float from, Ink[] inks) in new[] { (47f, new[] { Ink.Text, Ink.QuietText }), (120f, new[] { Ink.Up, Ink.Down, Ink.Accent, Ink.Warning }) })
            foreach (Ink ink in inks)
                Assert.True(Theme.Contrast(Theme.Color(ink, choice), Mix(Theme.Color(Ink.Sky), Theme.Color(Ink.Background), from / View.SkyHeight)) >= 4.5, choice + ": " + ink + " on the sky");
        }
        foreach (Ink ink in new[] { Ink.PaperText, Ink.PaperQuiet }) Assert.True(Theme.Contrast(Theme.Color(ink), Theme.Color(Ink.Paper)) >= 4.5, ink + " on a light card");
        foreach (Ink paper in new[] { Ink.Track, Ink.TabBar }) Assert.True(Theme.Contrast(Theme.Color(Ink.Text), Theme.Color(paper)) >= 4.5);
        foreach (Ink hue in new[] { Ink.Blue, Ink.Green, Ink.Gold, Ink.Coral, Ink.Violet, Ink.Teal })
            Assert.True(Theme.Contrast(Theme.Color(hue), Mix(Theme.Color(Ink.Raised), Theme.Color(hue), PageLayout.TileStrength)) >= 3, hue + " icon");

        static int Mix(int a, int b, float part)
        {
            int all = 0;
            for (int shift = 16; shift >= 0; shift -= 8) all |= (int)Math.Round(((a >> shift) & 255) * (1 - part) + ((b >> shift) & 255) * part) << shift;
            return all;
        }
    }

    /// <summary>Machado, Oliveira and Fernandes (2009), complete loss of one kind of color receptor.</summary>
    [Fact]
    public void The_standard_colors_stay_apart_with_color_blindness()
    {
        double[][] kinds =
        {
            new[] { 0.152286, 1.052583, -0.204868, 0.114503, 0.786281, 0.099216, -0.003882, -0.048116, 1.051998 },
            new[] { 0.367322, 0.860646, -0.227968, 0.280085, 0.672501, 0.047413, -0.011820, 0.042940, 0.968881 },
            new[] { 1.255528, -0.076749, -0.178779, -0.078411, 0.930809, 0.147602, 0.004733, 0.691367, 0.303900 },
        };
        foreach ((Ink up, Ink down) in new[] { (Ink.Up, Ink.Down), (Ink.UpCandle, Ink.DownCandle) })
        foreach (double[] kind in kinds)
        {
            double[] a = See(Theme.Color(up), kind), b = See(Theme.Color(down), kind);
            Assert.True(Math.Sqrt(a.Zip(b, (x, y) => (x - y) * (x - y)).Sum()) > 0.35);
        }

        static double[] See(int color, double[] m)
        {
            double[] c = { (color >> 16) / 255.0, ((color >> 8) & 255) / 255.0, (color & 255) / 255.0 };
            return Enumerable.Range(0, 3).Select(row => Math.Clamp(m[row * 3] * c[0] + m[row * 3 + 1] * c[1] + m[row * 3 + 2] * c[2], 0, 1)).ToArray();
        }
    }

    [Fact]
    public void Phone_settings_survive_a_restart_and_a_damaged_file()
    {
        _settings.Tips = false;
        _settings.Colors = ColorChoice.LightDark;
        _settings.SeeTip("clock");
        _settings.Count("action PlaceOrder", 3);
        DeviceSettings again = DeviceSettings.Read(_settings.Write());
        Assert.False(again.Tips);
        Assert.Equal(ColorChoice.LightDark, again.Colors);
        Assert.True(again.HasSeenTip("clock"));
        Assert.Equal(3, again.CountOf("action PlaceOrder"));
        Assert.False(again.Changed);
        Assert.True(DeviceSettings.Read("\0\u0001 nonsense\ncolors 99\ncount x y").Tips);
    }

    [Fact]
    public void A_full_disk_is_reported_and_play_goes_on()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "saves"), "a file where the folder should be");
        Assert.Equal("", _session.Start(1, new RunRules()));
        Assert.StartsWith("Saving failed", _session.SaveProblem);
        for (int i = 0; i < 90; i++) _session.Update(1_000);
        Assert.True(_session.Game!.World.CurrentTick > 24);
        Assert.StartsWith("Saving failed", _session.SaveProblem);
    }
}
