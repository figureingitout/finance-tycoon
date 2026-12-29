using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>What the pages say about coins: prices of one coin, amounts in coins, the wallet, and coins that are gone.</summary>
public sealed class CoinPageTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
    private readonly GameSession _session;
    private readonly AppScreens _app;
    private GameWorld World => _session.Game!.World;

    public CoinPageTests()
    {
        _session = new GameSession(TestPack.Modern, new SaveStore(Path.Combine(_folder, "saves")), "phone", () => 1_000_000, Path.Combine(_folder, "shared"));
        _app = new AppScreens(_session, new DeviceSettings(), PageTests.Guide, new AppTools());
        Assert.Equal("", _session.Start(3, new RunRules { Start = "graduate", Surprises = false }));
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private async Task Fund(long dollars)
    {
        World.Submit(World.CentralBank, World.Actors.LastNumber(World.CentralBank) + 1, new TransferMoney(World.MoneyIssuer, World.PlayerCash, Money.FromUnits(dollars)));
        Assert.True((await _session.Game!.SubmitAsync(new OpenBrokerage(Money.FromUnits(dollars / 2)))).Accepted);
        await Tap("No lessons");
    }

    private async Task<Page> Front()
    {
        AppFrame frame = await _app.BuildAsync();
        return frame.Sheet ?? frame.Page;
    }

    private async Task<string> Tap(string label) => await (await Front()).AllButtons().First(button => button.Label == label).Run();
    private async Task Type(string key, string text) => ((FieldItem)(await Front()).Items.Single(item => item.Key == key)).Typed!(text);
    private async Task<string> Figure(string key, string label) => ((FiguresItem)(await Front()).Items.Single(item => item.Key == key)).Figures.Single(figure => figure.Label == label).Value;
    private Coin Named(string id) => World.Coins.Find(id)!;

    [Theory]
    [InlineData(23_400, -4, "$23,400.00", "23400.00")]
    [InlineData(142_000, 1, "$1.42", "1.42")]
    [InlineData(37_120, 6, "$0.000003712", "0.000003712")]
    [InlineData(9_999, 1, "$0.09999", "0.09999")]
    public void The_price_of_one_coin_is_read_as_it_is_written(long price, int power, string text, string typed)
    {
        var quote = new QuoteView { Kind = AssetKind.Coin, Power = power };
        Assert.Equal(text, Words.Price(price, quote));
        Assert.Equal(typed, Words.Typed(price, quote));
        Assert.True(Words.TryPrice(typed, quote, out long read));
        Assert.Equal(price, read);
        Assert.False(Words.TryPrice("0", quote, out _));
        Assert.False(Words.TryPrice("-1", quote, out _));
        Assert.False(Words.TryPrice("99999999999999999999999999", quote, out _));
    }

    [Theory]
    [InlineData("0.25", -4, 2_500)]
    [InlineData("0.00019", -4, 1)]
    [InlineData("1,250,000", 4, 125)]
    public void Amounts_of_coins_become_units(string text, int power, long units)
    {
        Assert.True(Words.TryCoins(text, power, out long read));
        Assert.Equal(units, read);
        Assert.True(Words.TryCoins(Words.TypedCoins(units, power), power, out long again));
        Assert.Equal(units, again);
    }

    [Theory]
    [InlineData("0.00009", -4)]
    [InlineData("", -4)]
    [InlineData("abc", 2)]
    [InlineData("99", 2)]
    [InlineData("99999999999999999999999999999", 2)]
    public void Amounts_too_small_or_not_a_number_are_refused(string text, int power) => Assert.False(Words.TryCoins(text, power, out _));

    [Fact]
    public async Task Every_coin_has_a_page_a_chart_an_order_and_an_alert()
    {
        await Fund(500_000);
        TestPack.Run(World, 40);
        Coin[] coins = World.Coins.Coins.Where(coin => coin.State != CoinState.Dead).ToArray();
        Assert.True(coins.Length > 8);
        foreach (Coin coin in coins)
        {
            string id = coin.Settings.Id;
            foreach (string place in new[] { "company:", "chart:", "desk:" })
            {
                _app.Show(place + id);
                Assert.NotEmpty((await Front()).Items);
            }
            foreach (string sheet in new[] { "order:" + id + ":buy", "alert:" + id, "wallet:" + id, "book:" + id })
            {
                _app.Show("company:" + id);
                _app.ShowSheet(sheet);
                Page page = await Front();
                Assert.NotEmpty(page.Items);
                Assert.DoesNotContain(page.Items, item => item.Words.Contains("$0.00.", StringComparison.Ordinal) || item.Words.Contains("NaN", StringComparison.Ordinal));
            }
            CompanyView view = (await _session.Game!.GetCompanyAsync(id))!;
            foreach (ChartRange range in Enum.GetValues<ChartRange>())
            {
                Drawing drawing = ChartScreens.Price(coin.Settings.Name, view.Candles, range, ChartTools.Default, 400, 500, 14);
                Assert.True(drawing.Boxes.TrueForAll(box => !float.IsNaN(box.Y) && !float.IsInfinity(box.Height)), id + " " + range);
                Assert.DoesNotContain("$0.00.", drawing.Summary);
            }
        }
    }

    [Fact]
    public async Task A_part_of_a_coin_is_bought_moved_locked_and_sold()
    {
        await Fund(500_000);
        Coin coin = Named("vaporloom");
        _app.Show("company:vaporloom");
        _app.ShowSheet("order:vaporloom:buy");
        await Tap("$10,000");
        Page page = await Front();
        Assert.Matches(@"^Buy [0-9.]+ coins$", page.Footer[^1].Label);
        Assert.DoesNotContain(page.Items, item => item.Key == "quiet");
        await Type("shares", "0.0001");
        Assert.Contains("smallest is 0.001 coins", await Tap("Buy"));
        await Type("shares", "2.5");
        await page.Footer[^1].Run();
        Assert.Contains("lose most of its worth", string.Join(" ", (await Front()).Items.Select(item => item.Words)));
        await Tap("Buy it");
        int listing = coin.Listing;
        BrokerAccount account = World.PlayerBroker!;
        Assert.Equal(2_500, World.Broker.SharesOf(account, listing));

        _app.Show("company:vaporloom");
        Assert.Contains((await Front()).Items, item => item.Words.Contains("You own 2.5 coins", StringComparison.Ordinal));
        _app.ShowSheet("wallet:vaporloom");
        await Tap("All");
        await Tap("Move them");
        Assert.Equal(2_500, Broker.InWallet(account, listing));
        _app.ShowSheet("wallet:vaporloom");
        await Tap("Lock up");
        await Tap("Half");
        await Tap("Lock them up");
        Assert.Equal(1_250, Broker.WalletOf(account, listing)!.Locked);

        _app.ShowSheet("order:vaporloom:sell");
        Assert.Equal("0", await Figure("cost", "At your broker"));
        await Type("shares", "1");
        Assert.Contains("wallet", await Tap("Sell 1 coin"));
        _app.Show("worth");
        Assert.Contains("in your own wallet", (await Front()).Items.Single(item => item.Key == "held Coin").Words);
        _app.Show("journal");
        Assert.Contains((await Front()).Items, item => item.Words.Contains("2.5 coins at $", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_order_and_an_alert_for_a_coin_speak_of_the_price_of_one()
    {
        await Fund(500_000);
        Coin coin = Named("wobblegoose");
        long last = World.Exchange.Listings[coin.Listing].Last;
        string half = Words.Typed(last / 2, new QuoteView { Kind = AssetKind.Coin, Power = coin.UnitPower });
        CommandResult result = await _session.Game!.SubmitAsync(new PlaceOrder("wobblegoose", TradeSide.Buy, TradeType.Limit, 500, last / 2, true, 0, last / 4, last));
        Assert.True(result.Accepted, result.Message);
        _app.Show("orders");
        CardItem card = (await Front()).Items.OfType<CardItem>().First(item => item.Key.StartsWith("waiting", StringComparison.Ordinal));
        Assert.Contains(CoinEngine.PriceWords(last / 2, coin.UnitPower), card.Detail);
        Assert.Contains(CoinEngine.Words(500, coin.UnitPower) + " coins", card.Title);
        CommandResult set = await _session.Game.AddPriceAlertAsync("wobblegoose", last / 2);
        Assert.Contains(CoinEngine.PriceWords(last / 2, coin.UnitPower), set.Message);
        Assert.NotEmpty(half);
        _app.Show("alerts");
        Assert.Contains((await Front()).Items, item => item.Words.Contains(CoinEngine.PriceWords(last / 2, coin.UnitPower), StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_small_coin_warns_and_a_dead_one_cannot_be_bought()
    {
        await Fund(500_000);
        Coin small = World.Coins.Coins.First(coin => coin.IsSmall && coin.State == CoinState.Trading);
        string id = small.Settings.Id;
        _app.Show("company:" + id);
        Assert.Contains((await Front()).Items, item => item.Key == "small");
        for (int day = 0; day < 365 * 6 && small.State != CoinState.Dead; day++) TestPack.Run(World, 1);
        Assert.Equal(CoinState.Dead, small.State);
        CommandResult result = await _session.Game!.SubmitAsync(new PlaceOrder(id, TradeSide.Buy, TradeType.Market, 10, 0, false));
        Assert.False(result.Accepted);
        Assert.DoesNotContain((await _session.Game.GetMarketAsync()).Quotes, quote => quote.Id == id && !quote.IsDead);
    }

    [Fact]
    public async Task A_robbery_is_told_once_with_the_whole_loss()
    {
        await Fund(500_000);
        foreach (string id in new[] { "bytenugget", "vaporloom" }) Assert.True((await _session.Game!.SubmitAsync(new PlaceOrder(id, TradeSide.Buy, TradeType.Market, 500, 0, false))).Accepted);
        World.RobVault(Fix.Ratio(30, 100));
        _session.Game!.Step();
        Assert.Single(await _session.Game.GetNewsAsync(NewsGroup.You), item => item.Text.Contains("broke into your broker's vault", StringComparison.Ordinal));
        Assert.Contains(await _session.Game.GetNewsAsync(NewsGroup.Companies), item => item.Text.Contains("largest broker", StringComparison.Ordinal));
    }
}
