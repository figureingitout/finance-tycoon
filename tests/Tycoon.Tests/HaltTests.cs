using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;
using Xunit.Abstractions;

namespace Tycoon.Tests;

/// <summary>Orders with no price limit that are large enough to move a price, pauses, and the SEC.</summary>
public class HaltTests
{
    private readonly GameWorld _world = TestPack.NewWorld(3, new RunRules { Surprises = false });
    private readonly ITestOutputHelper _out;

    public HaltTests(ITestOutputHelper output)
    {
        _out = output;
        var gift = new TransferMoney(_world.MoneyIssuer, _world.PlayerCash, Money.FromUnits(900_000_000_000));
        Assert.True(_world.Submit(_world.CentralBank, _world.Actors.LastNumber(_world.CentralBank) + 1, gift).Accepted);
        Do(new OpenBrokerage(Money.FromUnits(900_000_000_000)));
        RunTo(11);
    }

    private BrokerAccount Mine => _world.PlayerBroker!;
    private Broker Broker => _world.Broker;
    private CommandResult Do(Command command) => _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command);
    private Listing Book(Company company) => _world.Exchange.Listings[company.Listing];
    private CommandResult Trade(TradeSide side, Company company, long shares, TradeType type = TradeType.Market, long price = 0) => Do(new PlaceOrder(company.Settings.Id, side, type, shares, price, true));

    private void RunTo(int hour)
    {
        do _world.Tick();
        while (_world.Hour != hour || _world.Today.IsWeekend);
    }

    /// <summary>An ordinary company, neither wild nor in the news.</summary>
    private Company Calm(int skip = 0) =>
        _world.Companies.Companies.Where(c => c.State == CompanyState.Listed && c.Settings.Risk <= Fix.FromInt(2)).OrderBy(c => Exchange.Cost(Book(c).Last, Book(c).Shares).Cents).ElementAt(skip);

    private static double Ratio(long a, long b) => (double)a / b;

    [Fact]
    public void A_new_share_waits_for_the_next_opening_bell()
    {
        int listing = -1;
        for (int hour = 0; hour < 24 * 1_500 && listing < 0; hour++)
        {
            _world.Tick();
            foreach (GameEvent item in _world.TakeEvents())
                if (item.Kind == GameEventKind.CompanyNews && item.Company.Kind == CompanyNewsKind.Launched) listing = item.Company.Listing;
        }
        Assert.True(listing >= 0, "No company joined the market.");
        Company company = _world.Companies.At(listing)!;
        long price = Book(company).Last;
        GameDate opens = _world.Today.AddDays(1).NextWorkday();
        Assert.Equal(HaltKind.NotOpenYet, Book(company).Halted);
        CommandResult refused = Trade(TradeSide.Buy, company, 10);
        Assert.Equal(company.Settings.Name + " starts trading on " + opens.Words + " at 9:30 AM. An order at your own price can wait until then.", refused.Message);
        Assert.True(Trade(TradeSide.Buy, company, 10, TradeType.Limit, price * 2 / 100 * 100).Accepted);

        // All evening and all night, and through the news of the morning, nothing happens to its price.
        while (_world.Today != opens || _world.Hour < 9)
        {
            Assert.Equal((price, 0L), (Book(company).Last, Broker.SharesOf(Mine, listing)));
            _world.Tick();
        }
        Assert.Equal((price, 0L), (Book(company).Last, Broker.SharesOf(Mine, listing)));
        _world.Tick();
        _out.WriteLine($"{company.Settings.Id}: {price} -> {Book(company).Last}, worth {company.Value}");
        Assert.False(Book(company).IsHalted);
        Assert.NotEqual(price, Book(company).Last);
        Assert.InRange(Ratio(Book(company).Last, company.Value), 0.95, 1.05);
        Assert.Equal(10, Broker.SharesOf(Mine, listing));
    }

    [Fact]
    public void Buying_a_tenth_of_a_company_makes_its_price_jump_and_pauses_it()
    {
        Company company = Calm();
        long before = Book(company).Last, shares = Book(company).Shares / 10;
        SweepPlan plan = Broker.Estimate(Mine, company.Listing, TradeSide.Buy, shares, 0);
        ulong state = _world.StateHash();
        Broker.Estimate(Mine, company.Listing, TradeSide.Buy, shares, 0);
        Assert.Equal(state, _world.StateHash());

        CommandResult bought = Trade(TradeSide.Buy, company, shares);
        Assert.True(bought.Accepted, bought.Message);
        long after = Book(company).Last;
        _out.WriteLine($"{company.Settings.Id}: {before} -> {after}, {bought.Message}");
        Assert.InRange(Ratio(after, before), 1.4, 2.5);
        Assert.Equal(shares, Broker.SharesOf(Mine, company.Listing));
        Assert.Equal((plan.Shares, plan.LastPrice), (shares, after));
        Assert.Equal(plan.Value, Mine.Lots.Single(l => l.Listing == company.Listing).Cost);

        // The exchange pauses it for an hour. Only orders with a price can wait.
        Assert.Equal(HaltKind.Pause, Book(company).Halted);
        CommandResult refused = Trade(TradeSide.Sell, company, 10);
        _out.WriteLine(refused.Message);
        Assert.False(refused.Accepted);
        Assert.StartsWith("Trading in " + company.Settings.Name + " is paused until 12:00 PM.", refused.Message);
        Assert.True(Trade(TradeSide.Sell, company, 10, TradeType.Limit, before / 100 * 100).Accepted);
        Assert.Equal(shares, Broker.SharesOf(Mine, company.Listing));
        Assert.Contains(_world.TakeEvents(), e => e.Kind == GameEventKind.CompanyNews && e.Company.Kind == CompanyNewsKind.Halted && e.Message.StartsWith("Trading in "));

        // Afterwards it trades again, and falls back over the next days.
        _world.Tick();
        Assert.False(Book(company).IsHalted);
        Assert.Equal(shares - 10, Broker.SharesOf(Mine, company.Listing));
        _out.WriteLine("an hour later " + Book(company).Last);
        Assert.InRange(Ratio(Book(company).Last, after), 0.4, 0.999);
        for (int day = 0; day < 20; day++) RunTo(11);
        _out.WriteLine("a month later " + Book(company).Last + ", worth " + company.Value);
        Assert.InRange(Ratio(Book(company).Last, company.Value), 0.9, 1.1);
        Assert.Equal(Fix.Zero, Book(company).Push);
    }

    [Theory]
    [InlineData(1, 100)]
    [InlineData(1, 10)]
    [InlineData(10, 10)]
    [InlineData(1, 3)]
    public void Pushing_a_price_and_getting_out_again_loses_money(int slices, int part)
    {
        // A hundredth of a company hardly moves its price, so overnight the news of the day decides. Only the middle of many tells.
        bool small = part == 100;
        var nights = new List<Fix>();
        foreach (int skip in small ? new[] { 0, 8, 16, 24, 32, 40, 48, 56, 64 } : new[] { 0, 30 })
        {
            foreach (bool wait in new[] { false, true })
            {
                Company company = Calm(skip);
                Money before = Broker.Equity(Mine);
                long all = Book(company).Shares / part, worth = company.Value;
                for (int i = 0; i < slices; i++)
                {
                    while (Book(company).IsHalted) _world.Tick();
                    Trade(TradeSide.Buy, company, all / slices);
                }
                Money paid = Mine.Lots.Where(l => l.Listing == company.Listing).Aggregate(Money.Zero, (sum, l) => sum + l.Cost);
                if (wait) RunTo(11);
                for (int i = 0; i < 40 && Broker.SharesOf(Mine, company.Listing) > 0; i++)
                {
                    while (Book(company).IsHalted) _world.Tick();
                    Trade(TradeSide.Sell, company, Math.Min(Broker.SharesOf(Mine, company.Listing), all / slices + 1));
                }

                // What the company itself gained overnight is luck, not something the pushing earned.
                Money luck = Exchange.Cost(Math.Max(0, company.Value - worth) / 100 * 100, all), lost = before - Broker.Equity(Mine) + luck;
                _out.WriteLine($"{company.Settings.Id} 1/{part} in {slices}, wait {wait}: paid {paid}, lost {lost}, luck {luck}");
                Assert.Equal(0, Broker.SharesOf(Mine, company.Listing));
                if (small && wait) nights.Add(Fix.Ratio(lost.Cents, paid.Cents));
                else Assert.True(lost > Money.Zero, $"{company.Settings.Id} made {-lost} of {paid}");
                for (int day = 0; day < 15; day++) RunTo(11);
            }
        }
        if (!small) return;
        nights.Sort((a, b) => a.Raw.CompareTo(b.Raw));
        Assert.True(nights[nights.Count / 2] > Fix.Zero, "In the middle it made " + -nights[nights.Count / 2]);
    }

    [Fact]
    public void Pushing_a_price_down_with_borrowed_shares_loses_money()
    {
        Do(new SetMargin(true));
        Company company = Calm();
        Money before = Broker.Equity(Mine);
        long shares = Book(company).Shares / 10, price = Book(company).Last;
        Assert.True(Trade(TradeSide.Short, company, shares).Accepted);
        _out.WriteLine(price + " -> " + Book(company).Last);
        Assert.InRange(Ratio(Book(company).Last, price), 0.3, 0.75);

        // What is owed counts at the price from before, so the push does not make anybody richer.
        Assert.True(Broker.Equity(Mine) < before);
        while (Book(company).IsHalted) _world.Tick();
        for (int i = 0; i < 20 && Broker.SharesOf(Mine, company.Listing) != 0; i++)
        {
            while (Book(company).IsHalted) _world.Tick();
            Trade(TradeSide.Cover, company, -Broker.SharesOf(Mine, company.Listing));
        }
        _out.WriteLine("lost " + (before - Broker.Equity(Mine)));
        Assert.True(Broker.Equity(Mine) < before);
    }

    [Fact]
    public void Nobody_gets_richer_by_paying_more()
    {
        Company company = Calm();
        Money before = _world.NetWorthOf(_world.PlayerPerson);
        Trade(TradeSide.Buy, company, Book(company).Shares / 50);
        while (Book(company).IsHalted) _world.Tick();
        Money after = _world.NetWorthOf(_world.PlayerPerson);
        Trade(TradeSide.Buy, company, Book(company).Shares / 50);
        _out.WriteLine($"{before} {after} {_world.NetWorthOf(_world.PlayerPerson)}");
        Assert.True(after < before);
        Assert.True(_world.NetWorthOf(_world.PlayerPerson) < after);
    }

    [Fact]
    public void The_SEC_stops_trading_for_two_weeks_after_a_push_to_three_times_the_price()
    {
        Company company = Calm();
        long before = Book(company).Last;
        CommandResult bought = Trade(TradeSide.Buy, company, Book(company).Shares * 3 / 10);
        _out.WriteLine(bought.Message + " " + before + " -> " + Book(company).Last);
        Assert.Equal(HaltKind.Suspension, Book(company).Halted);
        GameDate start = _world.Today;
        CommandResult refused = Trade(TradeSide.Sell, company, 1);
        Assert.StartsWith("The SEC has stopped trading in " + company.Settings.Name + " until ", refused.Message);
        long at = Book(company).Last;
        int days = 0;
        while (Book(company).Halted == HaltKind.Suspension)
        {
            Assert.Equal(at, Book(company).Last);
            _world.Tick();
            if (_world.Hour == 0 && !_world.Today.IsWeekend) days++;
        }
        _out.WriteLine(start.Words + " to " + _world.Today.Words + " " + _world.Hour + ", opens at " + Book(company).Last);
        Assert.Equal(GameWorld.SuspensionDays, days);
        Assert.InRange(_world.Hour, 9, 10);
        Assert.True(Book(company).Last < at * 6 / 10);
        Assert.True(Trade(TradeSide.Sell, company, 1).Accepted);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void The_same_order_moves_a_price_more_at_night()
    {
        Company company = Calm();
        long shares = Book(company).Shares / 100, day = Broker.Estimate(Mine, company.Listing, TradeSide.Buy, shares, 0).LastPrice - Book(company).Last;
        RunTo(23);
        long night = Broker.Estimate(Mine, company.Listing, TradeSide.Buy, shares, 0).LastPrice - Book(company).Last;
        _out.WriteLine(day + " by day, " + night + " at night");
        Assert.True(night > day * 3 / 2 && night < day * 4);
    }

    [Fact]
    public void Money_and_sellers_can_run_out()
    {
        Company large = _world.Companies.Companies.Where(c => c.State == CompanyState.Listed).OrderByDescending(c => Exchange.Cost(Book(c).Last, Book(c).Shares).Cents).First();
        long most = Broker.BuyingPower(Mine).Cents * 100 / Book(large).Last;
        CommandResult some = Trade(TradeSide.Buy, large, Math.Min(most, Book(large).Shares));
        _out.WriteLine(some.Message);
        Assert.True(some.Accepted);
        Assert.Contains("did not trade", some.Message);
        Assert.Empty(Mine.Orders);
        Assert.Equal(Money.Zero, _world.LedgerSum());
        Assert.True(Broker.Cash(Mine) >= Money.Zero);
    }

    [Fact]
    public void Funds_and_currencies_take_large_orders_too()
    {
        foreach (string id in new[] { "whole_market_fund" })
        {
            int listing = _world.FindListing(id);
            Listing book = _world.Exchange.Listings[listing];
            long before = book.Last;
            SweepPlan plan = Broker.Estimate(Mine, listing, TradeSide.Buy, book.NormalVolume * 3, 0);
            _out.WriteLine(plan.Shares + " at " + plan.LastPrice + ", makers hold " + _world.Exchange.Traders[0].SharesOf(listing) + ", public " + _world.Exchange.Traders[Tycoon.Sim.Actors.TraderCrowd.Public].SharesOf(listing) + " " + string.Join(" ", Enumerable.Range(0, book.SellOrders).Select(i => book.SellAt(i).Trader + ":" + book.SellAt(i).Shares + "@" + book.SellAt(i).Price)));
            CommandResult bought = Do(new PlaceOrder(id, TradeSide.Buy, TradeType.Market, book.NormalVolume * 3, 0, false));
            _out.WriteLine(bought.Message + " " + before + " -> " + book.Last);
            Assert.Equal(book.NormalVolume * 3, Broker.SharesOf(Mine, listing));
            Assert.InRange(Ratio(book.Last, before), 1.0, 1.06);
            Assert.False(book.IsHalted);
        }
    }

    [Fact]
    public void A_halted_game_goes_on_the_same_after_loading()
    {
        Trade(TradeSide.Buy, Calm(), Book(Calm()).Shares * 3 / 10);
        Trade(TradeSide.Buy, Calm(5), Book(Calm(5)).Shares / 12);
        GameWorld loaded = SaveFile.FromBytes(SaveFile.Create(new SaveHeader { EraId = "modern" }, _world, new RunRecord(), false).ToBytes()).Restore(TestPack.Modern);
        for (int hour = 0; hour < 24 * 20; hour++)
        {
            _world.Tick();
            loaded.Tick();
        }
        Assert.Equal(_world.StateHash(), loaded.StateHash());
    }

    private CommandResult Open(TradeSide side, Company company, long shares, long stop, long target) =>
        Do(new PlaceOrder(company.Settings.Id, side, TradeType.Market, shares, 0, false, exitStop: stop, exitTarget: target));

    private static long Part(long price, int percent) => price * percent / 100 / Exchange.Tick * Exchange.Tick;

    [Theory]
    [InlineData(TradeSide.Buy)]
    [InlineData(TradeSide.Short)]
    public void An_order_can_bring_its_own_way_out(TradeSide side)
    {
        bool rises = side == TradeSide.Buy;
        Do(new SetMargin(true));
        var opened = new Dictionary<int, (long Stop, long Target, long All)>();
        foreach (Company company in Enumerable.Range(60, 24).Select(Calm).ToArray())
        {
            long price = Book(company).Last, stop = Part(price, rises ? 94 : 106), target = Part(price, rises ? 109 : 91);
            if (!Open(side, company, 100, stop, target).Accepted) continue;
            PlayerOrder exit = Assert.Single(Mine.Orders, o => o.Listing == company.Listing);
            Assert.Equal((TradeType.Exit, rises ? TradeSide.Sell : TradeSide.Cover, 100L, stop, target), (exit.Type, exit.Side, exit.Remaining, exit.ExitStop, exit.ExitTarget));
            Assert.True(exit.IsAsleep);
            opened.Add(company.Listing, (stop, target, Book(company).Shares));
        }
        Assert.InRange(opened.Count, 12, 24);
        GameWorld loaded = SaveFile.FromBytes(SaveFile.Create(new SaveHeader { EraId = "modern" }, _world, new RunRecord(), false).ToBytes()).Restore(TestPack.Modern);
        int won = 0, lost = 0, open = opened.Count;
        for (int hour = 0; hour < 24 * 120 && open > 0; hour++)
        {
            _world.Tick();
            loaded.Tick();
            foreach ((int listing, (long stop, long target, long all)) in opened.ToArray())
            {
                // After a split the prices from here no longer fit.
                if (Math.Abs(Ratio(_world.Exchange.Listings[listing].Shares, all) - 1) > 0.4)
                {
                    opened.Remove(listing);
                    open--;
                    continue;
                }
                if (Broker.SharesOf(Mine, listing) != 0) continue;
                Assert.DoesNotContain(Mine.Orders, o => o.Listing == listing);
                Lots(listing, stop, target);
                opened.Remove(listing);
                open--;
            }
        }
        _out.WriteLine($"{side}: {won} won, {lost} lost, {open} still open");
        Assert.Equal(_world.StateHash(), loaded.StateHash());
        Assert.True(won > 0 && lost > 0);

        void Lots(int listing, long stop, long target)
        {
            long last = _world.Exchange.Listings[listing].Last;
            if (Math.Abs(last - stop) < Math.Abs(last - target)) lost++;
            else won++;
        }
    }

    [Fact]
    public void A_way_out_follows_what_is_left_and_can_be_added_later()
    {
        Company company = Calm(30);
        long price = Book(company).Last, stop = Part(price, 80), target = Part(price, 150);

        // On the wrong side of the price, or with nothing to protect.
        Assert.False(Open(TradeSide.Buy, company, 100, target, stop).Accepted);
        Assert.False(Do(new PlaceOrder(company.Settings.Id, TradeSide.Sell, TradeType.Exit, 100, 0, true, exitStop: stop)).Accepted);
        Assert.True(Trade(TradeSide.Buy, company, 100).Accepted);
        CommandResult added = Do(new PlaceOrder(company.Settings.Id, TradeSide.Sell, TradeType.Exit, 100, 0, true, exitStop: stop, exitTarget: target));
        _out.WriteLine(added.Message);
        Assert.True(added.Accepted, added.Message);
        Assert.False(Do(new PlaceOrder(company.Settings.Id, TradeSide.Sell, TradeType.Exit, 100, 0, true, exitStop: stop)).Accepted);

        Assert.True(Trade(TradeSide.Sell, company, 40).Accepted);
        Assert.Equal(60, Assert.Single(Mine.Orders).Remaining);
        Assert.True(Open(TradeSide.Buy, company, 50, Part(price, 90), 0).Accepted);
        Assert.Equal(new long[] { 60, 50 }, Mine.Orders.Select(o => o.Remaining));
        Assert.True(Trade(TradeSide.Sell, company, 80).Accepted);
        Assert.Equal(30, Assert.Single(Mine.Orders).Remaining);
        Assert.Equal(Part(price, 90), Mine.Orders[0].ExitStop);
        Assert.True(Trade(TradeSide.Sell, company, 30).Accepted);
        Assert.Empty(Mine.Orders);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    private CommandResult Change(PlayerOrder order, long shares, long price, bool lasting = true, long stop = 0, long target = 0) => Do(new ChangeOrder(order.Number, shares, price, lasting, 0, stop, target));

    [Fact]
    public void A_waiting_order_can_be_changed_and_holds_back_only_what_its_new_form_needs()
    {
        Company company = Calm(30);
        long price = Book(company).Last;
        Assert.True(Trade(TradeSide.Buy, company, 100, TradeType.Limit, Part(price, 60)).Accepted);
        PlayerOrder order = Assert.Single(Mine.Orders);
        long number = order.Number;
        Money power = Broker.BuyingPower(Mine) + Exchange.Cost(Part(price, 60), 100);

        CommandResult changed = Change(order, 250, Part(price, 50), true, Part(price, 40), Part(price, 90));
        _out.WriteLine(changed.Message);
        Assert.True(changed.Accepted, changed.Message);
        Assert.Same(order, Assert.Single(Mine.Orders));
        Assert.Equal((number, 250L, Part(price, 50), Part(price, 40), Part(price, 90)), (order.Number, order.Remaining, order.Limit, order.ExitStop, order.ExitTarget));
        Assert.Equal(power - Exchange.Cost(Part(price, 50), 250), Broker.BuyingPower(Mine));

        // What cannot be leaves everything as it was: an odd price, no shares, a stop-loss above the price, more than the money.
        Assert.False(Change(order, 250, Part(price, 50) + 1).Accepted);
        Assert.False(Change(order, 0, Part(price, 50)).Accepted);
        Assert.False(Change(order, 250, Part(price, 50), true, Part(price, 55)).Accepted);
        Assert.False(Change(order, Exchange.MostShares, Part(price, 50)).Accepted);
        Assert.Equal((250L, Part(price, 50), Part(price, 40), Part(price, 90)), (order.Remaining, order.Limit, order.ExitStop, order.ExitTarget));
        Assert.Equal(250, _world.Exchange.Remaining(company.Listing, BookId(order)));

        // At a price others ask it trades right away, once, and brings its way out along.
        changed = Change(order, 80, Part(price, 104), true, Part(price, 40), Part(price, 190));
        _out.WriteLine(changed.Message);
        Assert.StartsWith("Changed. Bought 80 shares", changed.Message);
        Assert.Equal(80, Broker.SharesOf(Mine, company.Listing));
        PlayerOrder exit = Assert.Single(Mine.Orders);
        Assert.Equal((TradeType.Exit, 80L), (exit.Type, exit.Remaining));
        Assert.False(Change(order, 10, Part(price, 50)).Accepted); // It is finished.

        // The way out itself can be moved, and it cannot sell more than there is.
        Assert.False(Change(exit, 81, 0, true, Part(price, 70)).Accepted);
        Assert.False(Change(exit, 80, 0).Accepted);
        Assert.True(Change(exit, 50, 0, true, Part(price, 70), Part(price, 160)).Accepted);
        Assert.Equal((50L, Part(price, 70), Part(price, 160), true), (exit.Remaining, exit.ExitStop, exit.ExitTarget, exit.Lasting));
        Assert.Equal(Money.Zero, _world.LedgerSum());

        GameWorld loaded = SaveFile.FromBytes(SaveFile.Create(new SaveHeader { EraId = "modern" }, _world, new RunRecord(), false).ToBytes()).Restore(TestPack.Modern);
        for (int hour = 0; hour < 48; hour++)
        {
            _world.Tick();
            loaded.Tick();
        }
        Assert.Equal(_world.StateHash(), loaded.StateHash());
    }

    private static long BookId(PlayerOrder order) => (long)typeof(PlayerOrder).GetField("BookId", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(order)!;

    [Fact]
    public void Changing_an_order_that_has_partly_traded_changes_the_rest_and_its_way_out_together()
    {
        Company company = Calm(20);
        long price = Book(company).Last, limit = Part(price, 103), all = Book(company).Shares / 25;
        Assert.True(Do(new PlaceOrder(company.Settings.Id, TradeSide.Buy, TradeType.Limit, all, limit, true, 0, Part(price, 60), Part(price, 180))).Accepted);
        PlayerOrder order = Mine.Orders[0], exit = Mine.Orders[1];
        _out.WriteLine(order.Filled + " of " + all + " traded");
        Assert.InRange(order.Filled, 1, all - 1);
        long filled = order.Filled;
        Assert.Equal((TradeType.Exit, filled), (exit.Type, exit.Remaining));

        Assert.True(Change(order, 500, Part(price, 80), true, Part(price, 50), Part(price, 200)).Accepted);
        Assert.Equal((filled, 500L, filled + 500), (order.Filled, order.Remaining, order.Shares));
        Assert.Equal((Part(price, 50), Part(price, 200), filled), (exit.ExitStop, exit.ExitTarget, exit.Remaining));

        // The other way round too, as long as it suits the price the order still waits for.
        Assert.True(Change(exit, filled, 0, true, Part(price, 55), Part(price, 210)).Accepted);
        Assert.Equal((Part(price, 55), Part(price, 210)), (order.ExitStop, order.ExitTarget));
        Assert.True(Change(exit, filled, 0, true, Part(price, 85), Part(price, 210)).Accepted);
        Assert.Equal((Part(price, 55), Part(price, 210)), (order.ExitStop, order.ExitTarget));
        Assert.True(Do(new CancelOrder(order.Number)).Accepted);
        Assert.Same(exit, Assert.Single(Mine.Orders));
    }

    [Fact]
    public void A_stop_order_can_be_changed_too()
    {
        Company company = Calm(25);
        long price = Book(company).Last;
        Assert.True(Trade(TradeSide.Buy, company, 100).Accepted);
        Assert.True(Trade(TradeSide.Sell, company, 100, TradeType.Stop, Part(price, 80)).Accepted);
        PlayerOrder order = Assert.Single(Mine.Orders);
        Assert.False(Change(order, 100, Part(price, 120)).Accepted); // It would trade at once.
        Assert.False(Change(order, 101, Part(price, 70)).Accepted);
        Assert.True(Change(order, 60, Part(price, 70), false).Accepted);
        Assert.Equal((60L, Part(price, 70), false, true), (order.Remaining, order.Stop, order.Lasting, order.IsAsleep));
    }

    [Fact]
    public void Watching_small_shares_at_night_does_not_drive_their_prices()
    {
        RunTo(20);
        Company[] small = _world.Companies.Companies.Where(c => c.State == CompanyState.Listed && _world.Companies.IsSmall(c) && c.Settings.Hype == Fix.Zero).Take(3).ToArray();
        long[] before = small.Select(c => Book(c).Last).ToArray();
        Assert.True(Do(new WatchMarket(small.Select(c => (long)c.Listing).ToArray())).Accepted);
        for (int hour = 0; hour < 8; hour++)
        {
            _world.PassMinutes(60);
            for (int i = 0; i < small.Length; i++) Assert.InRange(Ratio(Book(small[i]).Last, before[i]), 0.95, 1.05);
        }
    }

    [Fact]
    public void A_watched_index_fund_moves_within_the_hour_and_meets_its_shares_at_the_end_of_it()
    {
        int listing = _world.FindListing(_world.Assets.Funds.First(f => f.Settings.Kind == Tycoon.Sim.Assets.FundKind.Shares && f.Settings.Multiple == 1).Settings.Id);
        Assert.True(Do(new WatchMarket(new[] { (long)listing })).Accepted);
        int moved = 0;
        for (int hour = 0; hour < 4; hour++)
        {
            for (int minute = 0; minute < 60; minute++)
            {
                long last = _world.Exchange.Listings[listing].Last;
                _world.PassMinutes(1);
                if (_world.Exchange.Listings[listing].Last != last) moved++;
            }
            // The shares inside have just made their last moves of the hour. The fund follows in the next minute.
            Assert.InRange(Ratio(_world.Exchange.Listings[listing].Last, _world.Assets.ValueOf(listing)), 0.994, 1.006);
            _world.PassMinutes(1);
            Assert.InRange(Ratio(_world.Exchange.Listings[listing].Last, _world.Assets.ValueOf(listing)), 0.997, 1.003);
            _world.PassMinutes(59);
        }
        Assert.True(moved > 120, moved + " of 240 minutes");
    }

    /// <summary>If prices dipped at the opening bell by habit, buying then and selling in the evening would be free money.</summary>
    [Fact]
    public void No_hour_of_the_day_moves_shares_one_way_by_habit()
    {
        var moves = new double[24];
        var last = new double[_world.Exchange.Listings.Count];
        const int Days = 200;
        for (int day = 0; day < Days; _world.TakeEvents())
        {
            _world.Tick();
            double sum = 0;
            int count = 0;
            foreach (Company company in _world.Companies.Companies)
            {
                int listing = company.Listing;
                if (listing >= last.Length) continue;
                double move = last[listing] == 0 ? 0 : Math.Log(Book(company).Last / last[listing]);
                last[listing] = Book(company).Last;
                if (Math.Abs(move) > 0.2) continue;
                sum += move;
                count++;
            }
            if (!_world.Today.IsWeekend) moves[_world.Hour] += sum / count / Days;
            if (_world.Hour == 23 && !_world.Today.IsWeekend) day++;
        }
        for (int hour = 0; hour < 24; hour++) _out.WriteLine($"{hour}: {moves[hour]:P3}");
        Assert.All(moves, move => Assert.InRange(move, -0.0008, 0.0008));
    }
}
