using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Content;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Stocks inside a real game, with every company and AI trader.</summary>
public class TradingTests
{
    private readonly GameWorld _world = TestPack.NewWorld(3, new RunRules { Surprises = false });

    private BrokerAccount Mine => _world.PlayerBroker!;
    private CommandResult Do(Command command) => _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command);
    private string Id(int company) => _world.Companies.At(company)!.Settings.Id;
    private CommandResult Trade(TradeSide side, int company, long shares, TradeType type = TradeType.Market, long price = 0, bool lasting = false) =>
        Do(new PlaceOrder(Id(company), side, type, shares, price, lasting));

    private void Fund(long dollars)
    {
        var gift = new TransferMoney(_world.MoneyIssuer, _world.PlayerCash, Money.FromUnits(dollars));
        Assert.True(_world.Submit(_world.CentralBank, _world.Actors.LastNumber(_world.CentralBank) + 1, gift).Accepted);
        CommandResult opened = Do(new OpenBrokerage(Money.FromUnits(dollars)));
        Assert.True(opened.Accepted, opened.Message);
    }

    /// <summary>Moves to a weekday hour when the market trades.</summary>
    private void RunToTrading(int days = 0)
    {
        TestPack.Run(_world, days);
        while (!_world.IsStockMarketOpen || _world.Hour != 11) _world.Tick();
    }

    private void CheckEverything(GameWorld world)
    {
        Assert.Equal(Money.Zero, world.LedgerSum());
        for (int i = 0; i < world.Exchange.Listings.Count; i++)
        {
            Assert.Equal(world.Exchange.Listings[i].Shares, world.Exchange.CountShares(i));
            if (world.Companies.At(i) is Company company) Assert.Equal(company.Shares, world.Exchange.Listings[i].Shares);
        }
    }

    [Fact]
    public void Orders_need_an_account_a_company_and_enough_money()
    {
        Assert.Equal("Open a brokerage account first.", Trade(TradeSide.Buy, 0, 1).Message);
        Fund(10_000);
        Assert.Equal("That is not listed.", Do(new PlaceOrder("nobody", TradeSide.Buy, TradeType.Market, 1, 0, false)).Message);
        Assert.Equal(CommandCode.OutOfRange, Do(new PlaceOrder(Id(0), (TradeSide)9, TradeType.Market, 1, 0, false)).Code);
        Assert.StartsWith("That is more than your buying power of $10,000.00.", Trade(TradeSide.Buy, 0, 1_000).Message);
        Assert.StartsWith("Selling short needs a margin account.", Trade(TradeSide.Short, 0, 1).Message);
        Assert.Equal(CommandCode.NotAllowed, _world.Submit(_world.CentralBank, 99, new PlaceOrder(Id(0), TradeSide.Buy, TradeType.Market, 1, 0, false)).Code);
        Assert.NotEqual(CommandCode.Accepted, Do(new TransferMoney(_world.PlayerPerson.Brokerage, _world.PlayerCash, Money.FromUnits(1))).Code);
        Assert.Empty(Mine.Orders);
        CheckEverything(_world);
    }

    [Fact]
    public void An_order_trades_at_any_hour()
    {
        Fund(100_000);
        Assert.Equal(MarketSession.Night, _world.Session);
        Assert.StartsWith("Bought 10 shares of " + _world.Companies.Companies[0].Settings.Name + " for $", Trade(TradeSide.Buy, 0, 10).Message);
        Assert.Equal(10, _world.Broker.SharesOf(Mine, 0));
        RunToTrading();

        Money before = _world.NetWorthOf(_world.PlayerPerson);
        Assert.StartsWith("Bought 20 shares", Trade(TradeSide.Buy, 1, 20).Message);
        Money lost = before - _world.NetWorthOf(_world.PlayerPerson);
        Assert.InRange(lost.Cents, -5_000, 5_000); // Trading costs only the gap between buyers and sellers.
        CheckEverything(_world);
    }

    [Fact]
    public void Dividends_and_gains_reach_the_tax_file()
    {
        Fund(1_000_000);
        RunToTrading();
        int payer = Enumerable.Range(0, 60).First(i => _world.Companies.At(i)!.Dividend > 5_000);
        long shares = 500;
        Assert.True(Trade(TradeSide.Buy, payer, shares).Accepted);
        TestPack.Run(_world, 200);
        Assert.True(Mine.DividendsPaid > Money.Zero);
        Assert.Equal(Mine.DividendsPaid, _world.Taxes.FileOf(_world.Player).Year.Dividends);
        RunToTrading();
        shares = _world.Broker.SharesOf(Mine, payer);
        Assert.True(Trade(TradeSide.Sell, payer, shares).Accepted);
        Assert.Equal(Mine.GainsTaken, _world.Taxes.FileOf(_world.Player).Year.ShortGains);
        Assert.NotEqual(Money.Zero, Mine.GainsTaken);
        Assert.Empty(Mine.Lots);
    }

    [Fact]
    public void Books_balance_every_quarter_and_cash_is_real()
    {
        TestPack.Run(_world, 365 * 3);
        foreach (Company company in _world.Companies.Companies)
        {
            string name = company.Settings.Name;
            Assert.Equal(company.Statements.Count, company.Statements.Select(s => (s.Year, s.Quarter)).Distinct().Count());
            if (TestPack.Modern.Settings.Companies!.Companies.Exists(c => c.Id == company.Settings.Id)) Assert.InRange(company.Statements.Count, 14, 16);
            for (int i = 0; i < company.Statements.Count; i++)
            {
                Statement now = company.Statements[i];
                Assert.True(now.Equity == now.Assets - now.Debt, name);
                Assert.True((now.Materials > Money.Zero || company.Settings.Sector == Sector.Financials) && now.Revenue > Money.Zero, name);
                if (i < 4) continue;
                Statement before = company.Statements[i - 1];
                Assert.Equal((before.Year * 4 + before.Quarter) + 1, now.Year * 4 + now.Quarter);
                Money cash = before.Cash + now.OperatingCash - now.Invested + now.Borrowed - now.Dividends - now.Buybacks;
                Assert.True(now.Cash == cash || TestPack.TookOver(_world, company, now), name + " " + now.Year + " " + now.Quarter + ": " + now.Cash + " and " + cash);
                Assert.True(now.Published > before.Published && now.Published.DayNumber - GameDate.Of(now.Year, now.Quarter * 3, 1).DayNumber is > 30 and < 80);
            }
        }
        CheckEverything(_world);
    }

    [Fact]
    public void A_huge_buyer_moves_the_price_but_breaks_nothing()
    {
        Fund(2_000_000_000_000);
        Assert.True(Do(new SetMargin(true)).Accepted);
        GameWorld without = TestPack.NewWorld(3, new RunRules { Surprises = false });
        for (int day = 0; day < 30; day++)
        {
            RunToTrading(1);
            for (int i = 35; i < 45; i++) Trade(TradeSide.Buy, i, _world.Exchange.Listings[i].NormalVolume);
            CheckEverything(_world);
        }
        while (without.CurrentTick < _world.CurrentTick) without.Tick();
        double push = Enumerable.Range(35, 10).Average(i => _world.Exchange.Listings[i].Last / (double)without.Exchange.Listings[i].Last);
        Assert.InRange(push, 1.01, 1.4);
        for (int day = 0; day < 60; day++)
        {
            RunToTrading(1);
            for (int i = 35; i < 45; i++) Trade(TradeSide.Sell, i, Math.Min(_world.Broker.SharesOf(Mine, i), _world.Exchange.Listings[i].NormalVolume));
        }
        Assert.All(Enumerable.Range(35, 10), i => Assert.Equal(0, _world.Broker.SharesOf(Mine, i)));
        CheckEverything(_world);
    }

    [Fact]
    public void Money_moved_back_and_forth_never_gets_lost()
    {
        Fund(100_000);
        Do(new SetMargin(true));
        RunToTrading();
        for (int i = 0; i < 20; i++) Trade(TradeSide.Buy, i, Math.Max(1, (long)(6_000m / (_world.Exchange.Listings[i].Last / 10_000m))));
        Assert.InRange(Mine.Loan.Cents, 1_000_000, 3_000_000);
        Assert.True(_world.Submit(_world.CentralBank, _world.Actors.LastNumber(_world.CentralBank) + 1, new TransferMoney(_world.MoneyIssuer, _world.PlayerCash, Money.FromUnits(50_000))).Accepted);
        Money All() => _world.GetAccount(_world.PlayerCash).Balance + _world.Broker.Cash(Mine) - Mine.Loan;
        Money all = All(), loan = Mine.Loan;

        CommandResult part = Do(new MoveBrokerageCash(Money.FromUnits(5_000), true));
        Assert.Equal("Moved $5,000.00 to your brokerage account. All of it went to pay back your broker's loan. You still owe " + (loan - Money.FromUnits(5_000)) + ".", part.Message);
        CommandResult rest = Do(new MoveBrokerageCash(Money.FromUnits(40_000), true));
        Assert.Equal("Moved $40,000.00 to your brokerage account. " + (loan - Money.FromUnits(5_000)) + " went to pay back your broker's loan.", rest.Message);
        Assert.Equal(all, All());
        Assert.Equal(Money.FromUnits(45_000) - loan, _world.Broker.FreeCash(Mine));
        Assert.True(Do(new MoveBrokerageCash(_world.Broker.FreeCash(Mine), false)).Accepted);
        Assert.Equal("Moved $1,000.00 to your brokerage account.", Do(new MoveBrokerageCash(Money.FromUnits(1_000), true)).Message);
        Assert.Equal(all, All());
        Assert.Equal(Money.Zero, Mine.Loan);
    }

    [Fact]
    public void Everything_borrowed_in_a_crash_ends_in_an_ordinary_debt()
    {
        Fund(100_000);
        Do(new SetMargin(true));
        RunToTrading();
        for (int i = 0; i < 60; i++) Trade(TradeSide.Buy, i, Math.Max(1, (long)(3_000m / (_world.Exchange.Listings[i].Last / 10_000m))));
        Assert.True(Mine.Loan > Money.FromUnits(60_000), Mine.Loan.ToString());
        var news = new List<string>();
        long number = 100;
        for (int week = 0; week < 60 && Mine.Loan > Money.Zero; week++)
        {
            _world.Submit(_world.CentralBank, ++number, new SetBaseRate(Fix.Ratio(25, 100)));
            _world.Submit(_world.CentralBank, ++number, new TriggerMacroShock(MacroShockKind.Demand, Fix.Ratio(-10, 100)));
            TestPack.Run(_world, 7);
            news.AddRange(_world.TakeEvents().Where(e => e.Kind == GameEventKind.Personal).Select(e => e.Message));
        }
        Assert.Contains(news, n => n.StartsWith("Margin call: add $"));
        Assert.Contains(news, n => n.StartsWith("Your broker is closing positions"));
        Assert.Contains(news, n => n.StartsWith("Your broker has finished"));
        CheckEverything(_world);
        TestPack.Run(_world, 60);
        CheckEverything(_world);
    }

    [Fact]
    public void The_market_keeps_working_through_decades_of_extremes()
    {
        GameWorld world = TestPack.NewWorld(5);
        Rng rng = Rng.ForStream(5, "extremes");
        for (int i = 0; i < 12 * 12; i++)
        {
            TestPack.Run(world, 30);
            world.TakeEvents();
            Command command = rng.NextBelow(3) == 0 ? new SetBaseRate(Fix.BasisPoints(rng.NextBelow(2_501)))
                : new TriggerMacroShock((MacroShockKind)(int)(1 + rng.NextBelow(2)), Fix.BasisPoints(rng.NextBelow(2_001) - 1_000));
            world.Submit(world.CentralBank, i + 1, command);
        }
        CheckEverything(world);
        // Dear shares split, unless the company never does that. Futures and currencies never do.
        Assert.All(Enumerable.Range(0, world.Exchange.Listings.Count), i =>
        {
            Listing l = world.Exchange.Listings[i];
            Assert.InRange(l.Last, Exchange.Tick, l.Terms == null && !(world.Companies.At(i)?.Settings.Price >= 15_000_000) ? 15_000_000 * 2 : Exchange.HighestPrice / 2);
        });
        Assert.True(world.Index.Value > 0);
    }

    [Fact]
    public void An_index_ignores_splits_and_a_company_page_stays_in_step()
    {
        GameWorld world = _world;
        long shares = world.Exchange.Listings[2].Shares;
        long index = world.Index.Value;
        world.Index.Split(2, 4);
        world.Exchange.Split(2, 4);
        Assert.Equal(shares * 4, world.Exchange.CountShares(2));
        world.Index.Update(world.Exchange.Listings, world.Today, 9, 30, 0);
        Assert.InRange(world.Index.Value, index - index / 10_000, index + index / 10_000);
    }

    [Fact]
    public void Trading_continues_exactly_the_same_after_loading()
    {
        Fund(500_000);
        Do(new SetMargin(true));
        RunToTrading();
        for (int i = 0; i < 20; i++) Trade(i % 3 == 0 ? TradeSide.Short : TradeSide.Buy, i, 30 + i, (TradeType)(1 + i % 2), _world.Exchange.Listings[i].Last / 100 * 100, true);
        GameWorld loaded = SaveFile.FromBytes(SaveFile.Create(new SaveHeader { EraId = "modern" }, _world, new RunRecord(), false).ToBytes()).Restore(TestPack.Modern);
        Assert.Equal(_world.ModuleHashes(), loaded.ModuleHashes());
        for (int i = 0; i < 24 * 120; i++)
        {
            _world.Tick();
            loaded.Tick();
        }
        Assert.Equal(_world.ModuleHashes(), loaded.ModuleHashes());
        Assert.NotEmpty(Mine.Lots);
    }

    [Theory]
    [InlineData("\"id\": \"peach\"", "\"id\": \"paneworks\"", null)]
    [InlineData("\"price\": 330", "\"price\": -1", "must be")]
    [InlineData("\"ticker\": \"MDLR\"", "\"ticker\": \"\"", null)]
    public void A_bad_company_file_is_refused(string old, string with, string? expected)
    {
        string[] problems = EraPack.Validate(new TestPack().Replace("companies.json", old, with)).Select(p => p.ToString()).ToArray();
        Assert.NotEmpty(problems);
        Assert.StartsWith("companies.json", problems[0]);
        if (expected != null) Assert.Contains(problems, p => p.Contains(expected));
    }

    [Fact]
    public void Two_hundred_and_fifty_fictional_companies_have_their_own_names_tickers_and_sectors()
    {
        var all = TestPack.Modern.Settings.Companies!.Companies;
        Assert.Equal(250, all.Count);
        Assert.Equal(250, all.Select(c => c.Name).Distinct().Count());
        Assert.Equal(250, all.Select(c => c.Ticker).Distinct().Count());
        Assert.True(all.Select(c => c.Sector).Distinct().Count() >= 10);
    }
}
