using System;
using System.Linq;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>What orders far larger than usual do to a price: enough to notice, never enough to break the market, and nothing to gain from.</summary>
public class LargeOrderTests
{
    private static readonly Fix Usual = Fix.Ratio(1, 100);

    [Fact]
    public void Four_times_the_size_goes_twice_as_far()
    {
        const long worth = 1_000_000, normal = 1_000_000;
        long near = LargeOrders.Between(worth, worth * 102 / 100, worth, Usual, normal, Fix.One, false), far = LargeOrders.Between(worth, worth * 104 / 100, worth, Usual, normal, Fix.One, false);
        Assert.InRange(far / (double)near, 3.99, 4.01);
        Assert.InRange(LargeOrders.Between(worth, worth * 1_009 / 1_000, worth, Usual, normal, Fix.One, false), 990_000, 1_010_000);

        // It does not matter how many orders it takes to get there.
        long parts = 0;
        for (long price = worth; price < worth * 104 / 100; price += 2_000) parts += LargeOrders.Between(price, price + 2_000, worth, Usual, normal, Fix.One, false);
        Assert.InRange(parts, far - 25, far + 25);

        // Three quarters of them are there on the way back, so a huge round trip always costs something.
        Assert.InRange(LargeOrders.Between(worth * 104 / 100, worth, worth, Usual, normal, Fix.One, true), far * 3 / 4 - 25, far * 3 / 4 + 25);
    }

    [Fact]
    public void Nobody_sells_for_less_than_something_is_worth_only_because_its_last_price_is_old()
    {
        Assert.Equal(0, LargeOrders.Between(950_000, 990_000, 1_000_000, Usual, 1_000_000, Fix.One, false));
        Assert.True(LargeOrders.Between(950_000, 990_000, 1_000_000, Usual, 1_000_000, Fix.One, true) > 0);
        Assert.True(LargeOrders.Between(950_000, 1_010_000, 1_000_000, Usual, 1_000_000, Fix.One, false) > 0);
    }

    [Fact]
    public void Holding_a_lot_moves_a_price_less_than_buying_it_did()
    {
        Assert.Equal(Fix.Zero, LargeOrders.Pressure(Fix.Zero));
        Assert.Equal(-LargeOrders.Pressure(Fix.FromInt(4)), LargeOrders.Pressure(Fix.FromInt(-4)));
        for (int days = 1; days <= 20; days++)
        {
            // On average an order pays two thirds of how far it moves the price.
            decimal paid = 0.9m * (decimal)Math.Sqrt(days) * 2 / 3;
            Assert.True(LargeOrders.Pressure(Fix.FromInt(days)).ToDecimal() / 2 < paid);
        }
    }

    // ---- 25 million shares ---------------------------------------------------------------------------------

    private const long Lot = 25_000_000;

    /// <summary>Sells 25 million shares of a company and says how far the price went.</summary>
    private static decimal Sell(Func<GameWorld, Company> which, int hour, int orders)
    {
        GameWorld world = TestPack.NewWorld(3, new RunRules { Surprises = false });
        CommandResult Do(Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);
        Money money = Money.FromUnits(9_000_000_000_000);
        world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, money));
        Assert.True(Do(new OpenBrokerage(money)).Accepted);
        Company company = which(world);
        string id = world.IdOf(company.Listing);
        Listing book = world.Exchange.Listings[company.Listing];
        long Held() => world.Broker.SharesOf(world.PlayerBroker!, company.Listing);
        for (int hours = 0; Held() < Lot && hours < 24 * 60; hours++)
        {
            if (world.Session == MarketSession.Main) Do(new PlaceOrder(id, TradeSide.Buy, TradeType.Market, Math.Min(Lot - Held(), Lot / 40), 0, false));
            world.Tick();
        }
        Assert.Equal(Lot, Held());
        for (int day = 0; day < 20; day++) for (int i = 0; i < 24; i++) world.Tick();
        while (world.Today.IsWeekend || world.Hour != hour || book.IsHalted) world.Tick();
        Do(new WatchMarket(company.Listing));
        long before = book.Last;
        for (int i = 0; i < orders; i++)
        {
            Assert.True(Do(new PlaceOrder(id, TradeSide.Sell, TradeType.Market, Lot / orders, 0, false)).Accepted);
            if (i < orders - 1) world.PassMinutes(1);
        }
        Assert.Equal(0, Held());
        return book.Last / (decimal)before - 1;
    }

    /// <summary>The company whose worth is closest to an amount, in billions.</summary>
    private static Func<GameWorld, Company> Worth(double billions) => world => world.Companies.Companies.Where(company => world.IsListed(company.Listing) && company.Shares > 4 * Lot && company.Settings.Risk <= Fix.FromInt(2))
        .OrderBy(company => Math.Abs(Math.Log((double)world.Exchange.Listings[company.Listing].Last * company.Shares / 10_000 / billions / 1e9))).First();

    [Theory]
    [InlineData(800, 11, 0.03)]
    [InlineData(800, 2, 0.08)]
    public void A_large_company_takes_25_million_shares_in_a_few_orders(double billions, int hour, double most)
    {
        // Before, five orders by night took more than a fifth off the price of such a company.
        decimal moved = Sell(Worth(billions), hour, 5);
        Assert.InRange(moved, -(decimal)most, 0.01m);
    }

    [Fact]
    public void Cutting_an_order_up_does_not_make_it_worse()
    {
        decimal one = Sell(Worth(800), 11, 1), five = Sell(Worth(800), 11, 5);
        Assert.True(five > one - 0.005m, five + " in five orders, and " + one + " in one.");
    }
}
