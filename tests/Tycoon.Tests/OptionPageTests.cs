using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>What the pages say about options, and that their buttons do what they say.</summary>
public sealed class OptionPageTests : IDisposable
{
    private const string Share = "peach", Fund = "whole_market_fund";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
    private readonly GameSession _session;
    private readonly AppScreens _app;
    private GameWorld World => _session.Game!.World;
    private LocalGameService Game => _session.Game!;

    public OptionPageTests()
    {
        _session = new GameSession(TestPack.Modern, new SaveStore(Path.Combine(_folder, "saves")), "phone", () => 1_000_000, Path.Combine(_folder, "shared"));
        _app = new AppScreens(_session, new DeviceSettings(), PageTests.Guide, new AppTools());
        Assert.Equal("", _session.Start(3, new RunRules { Start = "graduate", Surprises = false }));
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private async Task Ready(bool margin = false)
    {
        World.Submit(World.CentralBank, World.Actors.LastNumber(World.CentralBank) + 1, new TransferMoney(World.MoneyIssuer, World.PlayerCash, Money.FromUnits(2_000_000)));
        await Do(new OpenBrokerage(Money.FromUnits(1_000_000)));
        if (margin) await Do(new SetMargin(true));
        To(11);
        await Tap("No lessons");
    }

    private void To(int hour)
    {
        do World.Tick(); while (World.Hour != hour || World.Today.IsWeekend);
    }

    private async Task Do(Command command)
    {
        CommandResult result = await Game.SubmitAsync(command);
        Assert.True(result.Accepted, result.Message);
    }

    private async Task<Page> Front()
    {
        AppFrame frame = await _app.BuildAsync();
        return frame.Sheet ?? frame.Page;
    }

    private async Task<string> Tap(string label) => await (await Front()).AllButtons().First(button => button.Label == label).Run();
    private async Task Type(string key, string text) => ((FieldItem)(await Front()).Items.Single(item => item.Key == key)).Typed!(text);
    private async Task<string> Figure(string key, string label) => ((FiguresItem)(await Front()).Items.Single(item => item.Key == key)).Figures.Single(figure => figure.Label == label).Value;
    private async Task<string> Said() => string.Join("\n", (await Front()).Items.Select(item => item.Words));

    private async Task<string> Option(bool call, int beyond)
    {
        OptionChainView chain = (await Game.GetOptionsAsync(Share, call, default))!;
        int at = chain.Lines.FindIndex(line => line.Strike > chain.Quote.Price) + beyond;
        return ":" + Share + (call ? ":call:" : ":put:") + chain.Lines[at].Strike + ":" + chain.Day.DayNumber;
    }

    [Fact]
    public async Task An_option_is_found_bought_looked_at_and_sold()
    {
        await Ready();
        _app.Show("company:" + Share);
        await (await Front()).Items.OfType<RowItem>().Single(row => row.Key == "options").Tap!.Run();
        Page list = await Front();
        Assert.Equal("Options", list.Title);
        int near = list.Items.Count(item => item.Key.StartsWith("strike ", StringComparison.Ordinal));
        await (await Front()).AllButtons().Single(button => button.Label.StartsWith("Show all", StringComparison.Ordinal)).Run();
        Assert.True((await Front()).Items.Count(item => item.Key.StartsWith("strike ", StringComparison.Ordinal)) > near);
        await Tap("Show fewer");
        await (await Front()).Items.OfType<RowItem>().Last(row => row.Key.StartsWith("strike ", StringComparison.Ordinal)).Tap!.Run();
        await Type("sets", "3");
        string cost = await Figure("cost", "Costs");
        Assert.Equal(cost, await Figure("cost", "Most you can lose"));
        Assert.Equal("No limit", await Figure("cost", "Most you can win"));
        await Tap("Buy 3 contracts");
        Assert.Contains("end worthless", await Said());
        Money before = Money.FromUnits(0) + World.Broker.Cash(World.PlayerBroker!);
        await Tap("Buy options");
        OptionPosition mine = Assert.Single(World.PlayerBroker!.Options);
        Assert.Equal(3, mine.Contracts);
        Assert.Equal(cost, Words.Money(before - World.Broker.Cash(World.PlayerBroker!)));

        _app.Show("company:" + Share);
        await (await Front()).Items.OfType<RowItem>().Single(row => row.Key.StartsWith("optionown", StringComparison.Ordinal) || row.Key.StartsWith("own:", StringComparison.Ordinal)).Tap!.Run();
        Assert.Equal("3 contracts", await Figure("figures", "You own"));
        await Tap("Sell");
        Page order = await Front();
        Assert.Equal("Sell 3 contracts", order.Footer[^1].Label);
        Assert.DoesNotContain(order.Items, item => item.Key is "plan" or "results");
        await order.Footer[^1].Run();
        Assert.Empty(World.PlayerBroker!.Options);
        _app.Show("optionpast");
        Assert.Equal(2, (await Front()).Items.OfType<RowItem>().Count());
    }

    [Fact]
    public async Task What_can_be_lost_and_won_follows_from_the_strikes()
    {
        await Ready(margin: true);
        _app.Show("options:" + Share);
        _app.ShowSheet("option" + await Option(true, 0));
        await Tap("Another strike");
        OptionDealView spread = await Deal(true, 0, 2);
        Assert.False(spread.EndlessLoss || spread.EndlessGain);
        long apart = Math.Abs(await Strike(true, 2) - await Strike(true, 0));
        Assert.Equal(spread.Net, spread.MostLoss);
        Assert.Equal(Exchange.Cost(apart, 100), spread.MostGain + spread.MostLoss);
        long even = Assert.Single(spread.Even);
        Assert.InRange(even - await Strike(true, 0), spread.Net.Cents - 1, spread.Net.Cents + 1);
        Assert.Equal(Words.Money(spread.MostGain), await Figure("cost", "Most you can win"));

        await Tap("The put");
        Assert.Contains(" and ", await Figure("cost", "Break even at"));
        Assert.Equal("No limit", await Figure("cost", "Most you can win"));
        await Tap("Sell");
        Assert.Equal("No limit", await Figure("cost", "Most you can lose"));
        await Tap("Sell 1 pair");
        Assert.Contains("no limit", await Said());
        await Tap("Go back");
        Assert.Empty(World.PlayerBroker!.Options);
    }

    private async Task<long> Strike(bool call, int beyond) => long.Parse((await Option(call, beyond)).Split(':')[3]);

    private async Task<OptionDealView> Deal(bool call, int beyond, int other)
    {
        string[] parts = (await Option(call, beyond)).Split(':');
        GameDate day = GameDate.FromDayNumber(int.Parse(parts[4]));
        return (await Game.GetOptionDealAsync(new TradeOptions(Share, 1, null, false).Add(call, long.Parse(parts[3]), day, 1).Add(call, await Strike(call, other), day, -1)))!;
    }

    /// <summary>The chance of a profit is worked out piece by piece, so it is compared with adding up single prices.</summary>
    [Theory]
    [InlineData(1, 0, 0, 0)]
    [InlineData(-1, 0, 0, 0)]
    [InlineData(1, -1, 0, 0)]
    [InlineData(0, 0, 1, -1)]
    [InlineData(1, 0, 1, 0)]
    [InlineData(-1, 0, -1, 0)]
    [InlineData(-1, 1, -1, 0)]
    public async Task The_result_at_the_end_is_the_same_as_adding_it_up(int call, int farCall, int put, int farPut)
    {
        await Ready(margin: true);
        OptionChainView chain = (await Game.GetOptionsAsync(Share, true, default))!;
        int near = chain.Lines.FindIndex(line => line.Strike > chain.Quote.Price);
        var order = new TradeOptions(Share, 2, null, false);
        foreach ((bool isCall, int at, int many) in new[] { (true, near, call), (true, near + 3, farCall), (false, near, put), (false, near - 3, farPut) })
            if (many != 0) order.Add(isCall, chain.Lines[at].Strike, chain.Day, many);
        OptionDealView deal = (await Game.GetOptionDealAsync(order))!;
        Assert.Equal("", deal.Why);

        decimal Result(decimal price)
        {
            decimal sum = 0;
            for (int i = 0; i < order.Legs.Count; i += 4) sum += order.Legs[i + 3] * Math.Max(0, order.Legs[i] == 1 ? price - order.Legs[i + 1] : order.Legs[i + 1] - price);
            return sum * 2 * 100 / 10_000 - deal.Net.Cents / 100m;
        }

        foreach ((long price, Money result) in deal.Results) Assert.InRange(result.Cents / 100m - Result(price), -0.05m, 0.05m);
        foreach (long even in deal.Even) Assert.InRange(Result(even), -0.05m, 0.05m);
        decimal least = decimal.MaxValue, most = decimal.MinValue;
        Fix chance = Fix.Zero, below = Fix.Zero;
        OptionLife life = World.LifeOf(World.FindListing(Share), chain.Day);
        long step = chain.Quote.Price / 400;
        for (long price = 0; price < chain.Quote.Price * 4; price += step)
        {
            decimal here = Result(price);
            least = Math.Min(least, here);
            most = Math.Max(most, here);
            Fix above = Fix.One - OptionMath.ChanceAbove(chain.Quote.Price - life.Dividends, price + step, life.Swing, life.Interest);
            if (Result(price + step / 2) > 0) chance += above - below;
            below = above;
        }
        if (!deal.EndlessLoss) Assert.InRange(deal.MostLoss.Cents / 100m, -least - 1, -least + 200);
        if (!deal.EndlessGain) Assert.InRange(deal.MostGain.Cents / 100m, most - 1, most + 200);
        Assert.InRange(deal.Chance.ToDecimal() - chance.ToDecimal(), -0.02m, 0.02m);
    }

    [Fact]
    public async Task Calls_on_shares_the_player_owns_are_covered()
    {
        await Ready();
        await Do(new PlaceOrder(Share, TradeSide.Buy, TradeType.Market, 200, 0, false));
        string option = "option" + await Option(true, 2);
        _app.Show("options:" + Share);
        _app.ShowSheet(option);
        await Tap("Sell");
        Assert.Equal("Covered", await Figure("cost", "Most you can lose"));
        await Type("sets", "3");
        Assert.Equal("No limit", await Figure("cost", "Most you can lose"));
        Assert.Contains("needs a margin account", await Said());
        await Type("sets", "2");
        await Tap("Sell 2 contracts");
        await Tap("Sell calls");
        Assert.Equal(-2, World.PlayerBroker!.Options.Single().Contracts);
        _app.ShowSheet(option.Replace("option:", "optionown:"));
        Assert.Contains("Shares you own stand behind them", await Said());
        await Tap("Buy back");
        Assert.Equal("Buy 2 contracts", (await Front()).Footer[^1].Label);
        await Tap("Buy 2 contracts");
        Assert.Empty(World.PlayerBroker!.Options);
    }

    [Fact]
    public async Task At_night_an_order_waits_for_its_price_and_can_be_cancelled()
    {
        await Ready();
        To(20);
        _app.Show("options:" + Share);
        Assert.Contains("9:30 AM to 4 PM", await Said());
        _app.ShowSheet("option" + await Option(false, 0));
        Assert.Contains("9:30 AM to 4 PM", await Tap("Buy 1 contract") + await Said());
        await Tap("At my price");
        await Type("price", "0.05");
        await Tap("Keep waiting");
        await Tap("Buy 1 contract");
        if ((await Front()).Title == "Buy options?") await Tap("Buy options");
        OptionOrder order = Assert.Single(World.PlayerBroker!.OptionOrders);
        Assert.Equal(Money.FromCents(500), order.Limit);
        Assert.True(order.Lasting);
        foreach (string place in new[] { "orders", "company:" + Share })
        {
            _app.Show(place);
            Assert.Contains("Pays at most $0.05 a share", await Said());
        }
        await Tap("Cancel order");
        Assert.Empty(World.PlayerBroker!.OptionOrders);
    }

    [Fact]
    public async Task Every_share_and_fund_has_a_page_that_says_what_is_on_offer()
    {
        await Ready();
        int offered = 0;
        foreach (QuoteView quote in (await Game.GetMarketAsync()).Quotes)
        {
            if (quote.Kind != AssetKind.Share && quote.Kind != AssetKind.Fund) continue;
            _app.Show("options:" + quote.Id);
            Page page = await Front();
            if (page.Items.Exists(item => item.Key == "none")) continue;
            offered++;
            RowItem[] rows = page.Items.OfType<RowItem>().Where(row => row.Key.StartsWith("strike ", StringComparison.Ordinal)).ToArray();
            Assert.True(rows.Length >= 4, quote.Name);
            await rows[^1].Tap!.Run();
            Assert.DoesNotContain("NaN", await Said());
        }
        Assert.True(offered > 100, offered + " have options");
    }

    [Fact]
    public async Task Options_show_in_the_portfolio_in_net_worth_and_on_the_calendar()
    {
        await Ready();
        OptionChainView chain = (await Game.GetOptionsAsync(Fund, true, default))!;
        await Do(new TradeOptions(Fund, 4, null, false).Add(true, chain.Lines.First(line => line.Strike > chain.Quote.Price).Strike, chain.Day, 1));
        _app.Show("portfolio");
        Assert.Contains("call", await Said());
        Money worth = (await Game.GetPortfolioAsync()).OptionsOwned;
        Assert.True(worth > Money.Zero);
        _app.Show("worth");
        Assert.Contains(Words.Money(worth), (await Front()).Items.Single(item => item.Key == "options").Words);
        _app.Show("coming");
        Assert.Contains("Last day of 4 ", await Said());
    }
}
