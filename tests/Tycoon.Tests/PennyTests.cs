using System;
using System.Linq;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Shares for a few cents, and shares that cost more than a house.</summary>
public class PennyTests
{
    private const long Dollar = 10_000, Cent = 100;
    private readonly GameWorld _world = TestPack.NewWorld(3, new RunRules { Surprises = false });

    private BrokerAccount Mine => _world.PlayerBroker!;
    private CommandResult Do(Command command) => _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command);
    private Company Named(string id) => _world.Companies.Companies.Single(c => c.Settings.Id == id);
    private Listing Book(Company company) => _world.Exchange.Listings[company.Listing];

    private void Fund(long dollars)
    {
        var gift = new TransferMoney(_world.MoneyIssuer, _world.PlayerCash, Money.FromUnits(dollars));
        Assert.True(_world.Submit(_world.CentralBank, _world.Actors.LastNumber(_world.CentralBank) + 1, gift).Accepted);
        Assert.True(Do(new OpenBrokerage(Money.FromUnits(dollars))).Accepted);
    }

    private void RunTo(int hour)
    {
        do _world.Tick();
        while (_world.Hour != hour || _world.Today.IsWeekend);
    }

    [Theory]
    [InlineData(1, 100)]
    [InlineData(612, 612)]
    [InlineData(9_999, 9_999)]
    [InlineData(10_049, 10_000)]
    [InlineData(4_567_899, 4_567_900)]
    public void Prices_below_a_dollar_are_finer_than_a_cent(long price, long rounded) => Assert.Equal(rounded, Exchange.RoundPrice(price));

    [Theory]
    [InlineData(612, "$0.0612")]
    [InlineData(1_400, "$0.14")]
    [InlineData(6_900_000_000, "$690,000.00")]
    public void Small_and_large_prices_are_written_out(long price, string text) => Assert.Equal(text, Words.Price(price));

    [Fact]
    public void The_market_has_everything_from_pennies_to_six_figures()
    {
        Assert.Equal(250, _world.Companies.Companies.Count);
        Assert.True(_world.Companies.Companies.Count(c => Book(c).Last < Dollar) >= 10);
        Assert.Equal(2, _world.Companies.Companies.Count(c => Book(c).Last > 100_000 * Dollar));
        TestPack.Run(_world, 60);
        Assert.Equal(Money.Zero, _world.LedgerSum());
        foreach (Company company in _world.Companies.Companies)
        {
            Listing book = Book(company);
            Assert.Equal(book.Shares, _world.Exchange.CountShares(company.Listing));
            Assert.Equal(company.Shares, book.Shares);
            Assert.Equal(book.Last, Exchange.RoundPrice(book.Last));
        }

        // Pennies trade between whole cents, or a share for six cents could only move by a sixth of its price.
        Assert.Contains(_world.Companies.Companies, c => Book(c).Last < Dollar && Book(c).Last % Cent != 0);
        Assert.All(new[] { "nutterby", "oakshire" }, id => Assert.Equal(Named(id).Settings.Shares, Book(Named(id)).Shares, Named(id).Settings.Shares * 0.02));
    }

    [Fact]
    public void A_million_penny_shares_and_a_single_very_dear_one_cost_what_they_should()
    {
        Fund(3_000_000);
        RunTo(11);
        Company penny = Named("dustpan"), dear = Named("oakshire");
        Money before = _world.Exchange.CashOf(Mine.Trader);
        long price = Book(penny).Last;
        Assert.True(Do(new PlaceOrder("dustpan", TradeSide.Buy, TradeType.Market, 100_000, 0, true)).Accepted);
        RunTo(15);
        Assert.Equal(100_000, _world.Broker.SharesOf(Mine, penny.Listing));
        Money paid = before - _world.Exchange.CashOf(Mine.Trader);
        Assert.InRange((double)paid.Cents / Exchange.Cost(price, 100_000).Cents, 0.8, 1.3);

        CommandResult bought = Do(new PlaceOrder("oakshire", TradeSide.Buy, TradeType.Market, 1, 0, true));
        Assert.True(bought.Accepted, bought.Message);
        RunTo(15);
        Assert.Equal(1, _world.Broker.SharesOf(Mine, dear.Listing));
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void A_small_company_stays_a_penny_stock_until_two_cents_and_a_large_one_never_becomes_one()
    {
        Company small = Named("fibber"), tiny = Named("dustpan"), large = _world.Companies.Companies.Where(c => c.Settings.Price > 50 * Dollar && c.Settings.Price < 200 * Dollar).OrderByDescending(c => c.Settings.Shares).First();
        long before = Book(small).Shares, few = Book(tiny).Shares, many = Book(large).Shares;

        // Dividends, splits and merges come at the start of a day.
        RunTo(CompanyEngine.ResultsHour - 1);
        Book(small).Last = 5 * Cent;
        Book(tiny).Last = Cent * 3 / 2;
        Book(large).Last = 60 * Cent;
        _world.Tick();
        Assert.Equal(before, Book(small).Shares);
        Assert.True(Book(tiny).Shares < few / 5, "A share for less than two cents was not merged.");
        Assert.True(Book(large).Shares < many / 5, "A large company stayed below a dollar.");
    }
}
