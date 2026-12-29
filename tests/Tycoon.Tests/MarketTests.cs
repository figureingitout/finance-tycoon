using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Markets;
using Xunit;

namespace Tycoon.Tests;

/// <summary>The exchange on its own, with a few traders whose every order is known.</summary>
public class MarketTests
{
    private const long Dollar = 10_000;
    private static readonly GameDate Monday = GameDate.Of(2027, 1, 4);

    private readonly LedgerBook _ledger = new();
    private readonly Exchange _exchange;
    private readonly AccountId _bank;

    public MarketTests()
    {
        _exchange = new Exchange(_ledger);
        _bank = _ledger.Open(new ActorId(0), AccountKind.Outside);
        _exchange.AddListing(100 * Dollar, 1_000);
        _exchange.SetTime(Monday, 9);
    }

    private int Trader(long dollars, long shares, bool mayShort = false)
    {
        var actor = new ActorId(_exchange.Traders.Count + 1);
        AccountId cash = _ledger.Open(actor, AccountKind.Cash);
        _ledger.Transfer(_bank, cash, Money.FromUnits(dollars));
        int trader = _exchange.AddTrader(actor, cash, mayShort);
        _exchange.Issue(0, trader, shares);
        return trader;
    }

    private long Shares(int trader) => _exchange.Traders[trader].SharesOf(0);
    private Listing Book => _exchange.Listings[0];

    [Fact]
    public void The_best_price_trades_first_and_then_the_oldest_order()
    {
        int early = Trader(0, 100), late = Trader(0, 100), dear = Trader(0, 100), buyer = Trader(100_000, 0);
        _exchange.Open();
        _exchange.Place(0, dear, false, 102 * Dollar, 50);
        _exchange.Place(0, early, false, 101 * Dollar, 50);
        _exchange.Place(0, late, false, 101 * Dollar, 50);
        long order = _exchange.Place(0, buyer, true, 101 * Dollar, 70);
        Assert.Equal((50L, 80L, 100L, 70L), (Shares(early), Shares(late), Shares(dear), Shares(buyer)));
        Assert.Equal(Money.FromUnits(100_000 - 70 * 101), _exchange.CashOf(buyer));
        Assert.Equal(0, _exchange.Remaining(0, order));

        // It pays what the sellers ask, not its own limit, and what does not trade waits.
        order = _exchange.Place(0, buyer, true, 105 * Dollar, 100);
        Assert.Equal(Money.FromUnits(100_000 - 100 * 101 - 50 * 102), _exchange.CashOf(buyer));
        Assert.Equal(20, _exchange.Remaining(0, order));
        Assert.Equal((102 * Dollar, 150L), (Book.Last, Book.VolumeToday));
        Assert.True(_exchange.Cancel(0, order));
        Assert.False(_exchange.Cancel(0, order));
    }

    [Fact]
    public void The_opening_auction_uses_one_price_for_everyone()
    {
        int a = Trader(100_000, 0), b = Trader(100_000, 0), c = Trader(0, 1_000), d = Trader(0, 1_000);
        _exchange.Place(0, a, true, 103 * Dollar, 100);
        _exchange.Place(0, b, true, 101 * Dollar, 100);
        _exchange.Place(0, c, false, 99 * Dollar, 120);
        _exchange.Place(0, d, false, 102 * Dollar, 100);
        Assert.Equal(0, Shares(a));
        _exchange.Open();

        // 120 shares can trade at any price from 101 down to 99. The buyers want more, so it is 101.
        Assert.Equal((100L, 20L, 880L, 1_000L), (Shares(a), Shares(b), Shares(c), Shares(d)));
        Assert.Equal(101 * Dollar, Book.Last);
        Assert.Equal(Money.FromUnits(120 * 101), _exchange.CashOf(c));
    }

    [Fact]
    public void Nobody_sells_what_they_lack_buys_what_they_cannot_pay_or_trades_with_themselves()
    {
        int poor = Trader(150, 0), owner = Trader(10_000, 30), rich = Trader(10_000, 0);
        _exchange.Open();
        Assert.Equal(0, _exchange.Place(0, poor, false, 90 * Dollar, 5));
        _exchange.Place(0, owner, false, 100 * Dollar, 40);
        Assert.Equal(30, Book.SellAt(0).Shares);
        _exchange.Place(0, poor, true, 100 * Dollar, 10);
        Assert.Equal((1L, 0), (Shares(poor), Book.BuyOrders));
        _exchange.Place(0, owner, true, 100 * Dollar, 5);
        Assert.Equal((0, 1), (Book.SellOrders, Book.BuyOrders));
        Assert.Equal(29, Shares(owner));
        foreach ((long price, long shares) in new[] { (0L, 1L), (99L, 1L), (Dollar + 50, 1L), (Dollar, 0L), (Dollar, -1L), (Exchange.HighestPrice + 100, 1L), (Dollar, Exchange.MostShares + 1) })
            Assert.Equal(0, _exchange.Place(0, rich, true, price, shares));
        _exchange.Close();
        Assert.Equal(0, Book.BuyOrders);
    }

    /// <summary>Thousands of random orders, checked after every one.</summary>
    [Fact]
    public void Random_trading_never_makes_or_loses_a_share_or_a_cent()
    {
        for (ulong seed = 1; seed <= 6; seed++)
        {
            var test = new MarketTests();
            test.Shuffle(Rng.ForStream(seed, "orders"));
        }
    }

    private void Shuffle(Rng rng)
    {
        for (int i = 0; i < 6; i++) Trader(200_000, 500, i == 0);
        for (int day = 0; day < 40; day++)
        {
            _exchange.SetTime(Monday.AddDays(day), 9);
            _exchange.StartDay();
            for (int i = 0; i < 30; i++) PlaceAny(rng);
            _exchange.Open();
            for (int i = 0; i < 150; i++)
            {
                PlaceAny(rng);
                Assert.True(Book.BuyOrders == 0 || Book.SellOrders == 0 || Book.BuyAt(0).Price < Book.SellAt(0).Price, "The book is crossed.");
            }
            _exchange.Close();
            Assert.Equal(3_000, _exchange.CountShares(0));
            Assert.Equal(Money.Zero, _ledger.Sum());
            for (int i = 1; i < 6; i++) Assert.True(Shares(i) >= 0);
            for (int i = 0; i < 6; i++) Assert.True(_exchange.CashOf(i) >= Money.Zero);
            Assert.Equal(Math.Max(0, -Shares(0)), Book.Shorted);
        }
    }

    [Fact]
    public void The_auction_price_trades_as_many_shares_as_any_price_could()
    {
        for (ulong seed = 1; seed <= 200; seed++)
        {
            var test = new MarketTests();
            Rng rng = Rng.ForStream(seed, "auction");
            for (int i = 0; i < 24; i++)
            {
                int trader = test.Trader(1_000_000, 1_000);
                test._exchange.Place(0, trader, i % 2 == 0, (95 + rng.NextBelow(11)) * Dollar, 1 + rng.NextBelow(80));
            }
            long most = test.MostThatCanTrade();
            test._exchange.Open();
            Assert.Equal(most, test.Book.VolumeToday);
        }
    }

    private void PlaceAny(Rng rng) =>
        _exchange.Place(0, (int)rng.NextBelow(6), rng.NextBelow(2) == 0, (95 + rng.NextBelow(11)) * Dollar, 1 + rng.NextBelow(80), rng.NextBelow(5) == 0);

    private long MostThatCanTrade()
    {
        long best = 0;
        for (long price = 90 * Dollar; price <= 110 * Dollar; price += Dollar)
        {
            long buys = 0, sells = 0;
            for (int i = 0; i < Book.BuyOrders; i++) if (Book.BuyAt(i).Price >= price) buys += Book.BuyAt(i).Shares;
            for (int i = 0; i < Book.SellOrders; i++) if (Book.SellAt(i).Price <= price) sells += Book.SellAt(i).Shares;
            best = Math.Max(best, Math.Min(buys, sells));
        }
        return best;
    }

    [Fact]
    public void Splits_and_dividends_keep_everyone_whole()
    {
        int holder = Trader(0, 300), borrower = Trader(1_000, 0, true), buyer = Trader(50_000, 0);
        _exchange.Open();
        _exchange.Place(0, buyer, true, 100 * Dollar, 100);
        _exchange.Place(0, borrower, false, 100 * Dollar, 100);
        Assert.Equal((-100L, 100L), (Shares(borrower), Book.Shorted));

        AccountId company = _ledger.Open(new ActorId(50), AccountKind.Cash);
        _ledger.Transfer(_bank, company, Money.FromUnits(1_000));
        Money before = _exchange.CashOf(borrower);
        Money paid = _exchange.PayDividend(0, company, 5_000, (_, _) => { });
        Assert.Equal(Money.FromUnits(150), paid); // 50 cents on 400 shares, less 100 paid by the borrower.
        Assert.Equal(before - Money.FromUnits(50), _exchange.CashOf(borrower));
        Assert.Equal(995_000, Book.Last);

        _exchange.Split(0, 5);
        Assert.Equal((1_500L, -500L, 500L, 199_000L, 500L), (Shares(holder), Shares(borrower), Shares(buyer), Book.Last, Book.Shorted));
        Assert.Equal(1_500, _exchange.CountShares(0));
        Assert.Equal(Money.Zero, _ledger.Sum());
    }

    // ---- The broker ----------------------------------------------------------------------------------------

    private sealed class Desk
    {
        public readonly MarketTests Market = new();
        public readonly Broker Broker;
        public readonly BrokerAccount Account;
        public readonly int Dealer;
        public GameDate Today = Monday;
        private readonly AccountId _lender;

        public Desk(long dollars, bool margin)
        {
            _lender = Market._ledger.Open(new ActorId(90), AccountKind.Outside);
            Dealer = Market.Trader(1_000_000_000, 1_000_000);
            Broker = new Broker(Market._ledger, Market._exchange, _lender);
            AccountId cash = Market._ledger.Open(new ActorId(91), AccountKind.Brokerage);
            Market._ledger.Transfer(Market._bank, cash, Money.FromUnits(dollars));
            Account = Broker.Open(new ActorId(91), cash);
            if (margin) Assert.Equal(TradeOutcome.Done, Broker.SetMargin(Account, true));
            Broker.SetTime(Today, 9);
            Market._exchange.Open();
            Quote(100);
        }

        public Exchange Exchange => Market._exchange;
        public long Shares => Broker.SharesOf(Account, 0);

        /// <summary>The dealer moves the price and offers to trade there.</summary>
        public void Quote(long dollars, long shares = 100_000)
        {
            Exchange.CancelAll(0, Dealer);
            Market.Book.Last = dollars * Dollar;
            Exchange.Place(0, Dealer, true, dollars * Dollar, shares);
            Exchange.Place(0, Dealer, false, dollars * Dollar + 100, shares);
        }

        public void NextDay(int days = 1)
        {
            Exchange.Close();
            Broker.EndDay();
            Today = Today.AddDays(days);
            Exchange.SetTime(Today, 9);
            Broker.SetTime(Today, 9);
            Exchange.StartDay();
            Broker.StartDay();
            Exchange.Open();
        }

        public void Hour(int hour)
        {
            Exchange.SetTime(Today, hour);
            Broker.SetTime(Today, hour);
            Broker.StepHour(true);
        }

        public TradeOutcome Place(TradeSide side, TradeType type, long shares, long price = 0, bool lasting = false) =>
            Broker.Place(Account, 0, side, type, shares, price, lasting, out _);

        public Money Sum(BrokerEventKind kind) => Broker.Events.Where(e => e.Kind == kind).Aggregate(Money.Zero, (sum, e) => sum + e.Amount);
        public bool Saw(BrokerEventKind kind) => Broker.Events.Any(e => e.Kind == kind);
    }

    [Fact]
    public void Gains_use_the_oldest_shares_first_and_a_year_decides_the_tax()
    {
        var desk = new Desk(100_000, false);
        Assert.Equal(TradeOutcome.Done, desk.Place(TradeSide.Buy, TradeType.Market, 10));
        desk.NextDay(200);
        desk.Quote(150);
        Assert.Equal(TradeOutcome.Done, desk.Place(TradeSide.Buy, TradeType.Market, 10));
        desk.NextDay(166);
        desk.Quote(200);
        Assert.Equal(TradeOutcome.Done, desk.Place(TradeSide.Sell, TradeType.Market, 15));
        Assert.Equal(Money.FromCents(10 * (20_000 - 10_001)), desk.Sum(BrokerEventKind.LongTermGain));
        Assert.Equal(Money.FromCents(5 * (20_000 - 15_001)), desk.Sum(BrokerEventKind.ShortTermGain));
        Assert.Equal((5L, Money.FromCents(5 * 15_001)), (desk.Account.Lots.Single().Shares, desk.Account.Lots.Single().Cost));
        Assert.Equal(3, desk.Account.History.Count);

        // Exactly 365 days is still short-term.
        var exact = new Desk(100_000, false);
        exact.Place(TradeSide.Buy, TradeType.Market, 1);
        exact.NextDay(365);
        exact.Quote(120);
        exact.Place(TradeSide.Sell, TradeType.Market, 1);
        Assert.False(exact.Saw(BrokerEventKind.LongTermGain));
    }

    [Fact]
    public void Money_in_waiting_orders_cannot_be_spent_twice()
    {
        var desk = new Desk(1_000, false);
        Assert.Equal(TradeOutcome.Done, desk.Place(TradeSide.Buy, TradeType.Limit, 10, 90 * Dollar, true));
        Assert.Equal((Money.FromUnits(100), Money.FromUnits(100)), (desk.Broker.BuyingPower(desk.Account), desk.Broker.FreeCash(desk.Account)));
        Assert.Equal(TradeOutcome.NotEnoughMoney, desk.Place(TradeSide.Buy, TradeType.Limit, 2, 90 * Dollar));
        Assert.Equal(TradeOutcome.Done, desk.Place(TradeSide.Buy, TradeType.Limit, 1, 80 * Dollar));
        Assert.Equal(TradeOutcome.WrongWay, desk.Place(TradeSide.Short, TradeType.Limit, 1, 120 * Dollar));
        desk.NextDay();
        Assert.Equal(10, desk.Account.Orders.Single().Shares); // The order for one day is gone.
        desk.Quote(89);
        desk.Hour(10);
        Assert.Equal((10L, 0), (desk.Shares, desk.Account.Orders.Count));
        Assert.Equal(Money.FromUnits(100), desk.Broker.Cash(desk.Account));
        Assert.Equal(TradeOutcome.Done, desk.Place(TradeSide.Sell, TradeType.Limit, 6, 200 * Dollar, true));
        Assert.Equal(TradeOutcome.NotEnoughShares, desk.Place(TradeSide.Sell, TradeType.Market, 5));
        Assert.Equal(TradeOutcome.Done, desk.Broker.Cancel(desk.Account, desk.Account.Orders[0].Number));
        Assert.Equal(TradeOutcome.Done, desk.Place(TradeSide.Sell, TradeType.Market, 10));
        Assert.Equal((0L, 0), (desk.Shares, desk.Account.Lots.Count));
    }

    [Theory]
    [InlineData(TradeSide.Buy, TradeType.Limit, 0, 100, TradeOutcome.BadAmount)]
    [InlineData(TradeSide.Buy, TradeType.Limit, -5, 100, TradeOutcome.BadAmount)]
    [InlineData(TradeSide.Buy, TradeType.Limit, long.MaxValue, 100, TradeOutcome.BadAmount)]
    [InlineData(TradeSide.Buy, TradeType.Limit, 1, 0, TradeOutcome.BadPrice)]
    [InlineData(TradeSide.Buy, TradeType.Limit, 1, 123_450_050, TradeOutcome.BadPrice)]
    [InlineData(TradeSide.Buy, TradeType.Limit, Exchange.MostShares, Exchange.HighestPrice, TradeOutcome.BadAmount)]
    [InlineData(TradeSide.Buy, TradeType.Stop, 1, 90 * Dollar, TradeOutcome.BadPrice)]
    [InlineData(TradeSide.Sell, TradeType.Stop, 1, 110 * Dollar, TradeOutcome.BadPrice)]
    [InlineData(TradeSide.Sell, TradeType.Market, 1, 0, TradeOutcome.NotEnoughShares)]
    [InlineData(TradeSide.Cover, TradeType.Market, 1, 0, TradeOutcome.NotEnoughShares)]
    [InlineData(TradeSide.Short, TradeType.Market, 1, 0, TradeOutcome.NeedsMargin)]
    [InlineData(TradeSide.Buy, TradeType.Market, 1_000, 0, TradeOutcome.NotEnoughMoney)]
    public void Nonsense_orders_are_refused_and_change_nothing(TradeSide side, TradeType type, long shares, long price, TradeOutcome expected)
    {
        var desk = new Desk(10_000, false);
        Assert.Equal(expected, desk.Place(side, type, shares, price));
        Assert.Empty(desk.Account.Orders);
        Assert.Equal(Money.FromUnits(10_000), desk.Broker.Equity(desk.Account));
    }

    [Fact]
    public void A_stop_sleeps_until_its_price_and_then_sells()
    {
        var desk = new Desk(10_000, false);
        desk.Place(TradeSide.Buy, TradeType.Market, 50);
        Assert.Equal(TradeOutcome.Done, desk.Place(TradeSide.Sell, TradeType.Stop, 50, 90 * Dollar, true));
        desk.Quote(91);
        desk.Hour(10);
        Assert.Equal(50, desk.Shares);
        desk.Quote(88);
        desk.Hour(11);
        Assert.Equal(0, desk.Shares);
        Assert.Equal(Money.FromCents(50 * (8_800 - 10_001)), desk.Account.GainsTaken);
    }

    [Fact]
    public void Shorting_profits_from_a_fall_and_the_money_stays_as_security()
    {
        var desk = new Desk(10_000, true);
        Assert.Equal(TradeOutcome.NotEnoughMoney, desk.Place(TradeSide.Short, TradeType.Market, 201));
        Assert.Equal(TradeOutcome.Done, desk.Place(TradeSide.Short, TradeType.Market, 100));
        Assert.Equal((Money.FromUnits(20_000), Money.FromUnits(10_000)), (desk.Broker.Cash(desk.Account), desk.Broker.Equity(desk.Account)));
        Assert.True(desk.Broker.FreeCash(desk.Account) <= Money.FromUnits(5_000));
        Assert.Equal(TradeOutcome.WrongWay, desk.Place(TradeSide.Buy, TradeType.Market, 1));
        Assert.Equal(TradeOutcome.StillBorrowing, desk.Broker.SetMargin(desk.Account, false));
        desk.Quote(80);
        desk.Broker.ChargeInterest(Fix.Ratio(4, 100));
        Money fee = desk.Account.CostsPaid;
        Assert.InRange(fee.Cents, 10, 12); // Half a percent a year on $8,000, for a day.
        Assert.Equal(TradeOutcome.NotEnoughShares, desk.Place(TradeSide.Cover, TradeType.Market, 101));
        Assert.Equal(TradeOutcome.Done, desk.Place(TradeSide.Cover, TradeType.Market, 100));
        Assert.Equal(Money.FromUnits(12_000) - Money.FromUnits(1) - fee, desk.Broker.Equity(desk.Account));
        Assert.Equal(Money.FromUnits(1_999), desk.Sum(BrokerEventKind.ShortTermGain));
        Assert.Equal(Money.Zero, desk.Account.Loan);
        Assert.Equal(TradeOutcome.Done, desk.Broker.SetMargin(desk.Account, false));
    }

    [Fact]
    public void A_margin_call_can_be_met_with_cash()
    {
        var desk = new Desk(10_000, true);
        Assert.Equal(TradeOutcome.Done, desk.Place(TradeSide.Buy, TradeType.Market, 190));
        Assert.Equal(Money.FromCents(190 * 10_001 - 1_000_000), desk.Account.Loan);
        desk.Quote(62);
        desk.Hour(10);
        Assert.Equal(MarginState.Called, desk.Account.State);
        Money wanted = desk.Sum(BrokerEventKind.Called);
        Assert.Equal(desk.Broker.MustKeep(desk.Account) - desk.Broker.Equity(desk.Account), wanted);
        Assert.Equal(TradeOutcome.NotEnoughMoney, desk.Place(TradeSide.Buy, TradeType.Market, 1));
        Assert.Equal(Money.Zero, desk.Broker.FreeCash(desk.Account));

        desk.Market._ledger.Transfer(desk.Market._bank, desk.Exchange.Traders[desk.Account.Trader].Cash, wanted);
        desk.Broker.CashMoved(desk.Account);
        Assert.True(desk.Saw(BrokerEventKind.CallMet));
        desk.NextDay();
        desk.Hour(16);
        Assert.Equal(190, desk.Shares);
    }

    [Fact]
    public void An_unmet_call_sells_only_what_it_must_after_the_deadline()
    {
        var desk = new Desk(10_000, true);
        desk.Place(TradeSide.Buy, TradeType.Market, 190);
        desk.Quote(62);
        desk.Hour(10);
        desk.NextDay();
        desk.Quote(62);
        for (int hour = 9; hour < 15; hour++) desk.Hour(hour);
        Assert.Equal(190, desk.Shares);
        desk.Hour(15); // The last hour before the closing bell.
        Assert.True(desk.Saw(BrokerEventKind.SellingStarted));
        for (int day = 0; day < 5 && desk.Account.State == MarginState.Selling; day++)
        {
            desk.NextDay();
            desk.Quote(62);
            for (int hour = 9; hour < 17; hour++) desk.Hour(hour);
        }
        Assert.Equal(MarginState.Fine, desk.Account.State);
        Assert.InRange(desk.Shares, 1, 189);
        Assert.True(desk.Broker.Equity(desk.Account) >= desk.Broker.MustKeep(desk.Account));
        Assert.Equal(TradeOutcome.Done, desk.Place(TradeSide.Sell, TradeType.Market, 1));
    }

    [Theory]
    [InlineData(TradeSide.Buy, 40)]
    [InlineData(TradeSide.Short, 170)]
    public void A_crash_can_leave_a_debt_and_never_a_broken_account(TradeSide side, long price)
    {
        var desk = new Desk(10_000, true);
        Assert.Equal(TradeOutcome.Done, desk.Place(side, TradeType.Market, 190));
        desk.Quote(price);
        for (int hour = 10; hour < 16 && desk.Account.State != MarginState.Fine || hour == 10; hour++) desk.Hour(hour);
        Assert.True(desk.Saw(BrokerEventKind.SellingDone));
        Assert.Equal(0, desk.Shares);
        Assert.Equal((Money.Zero, Money.Zero), (desk.Account.Loan, desk.Broker.Cash(desk.Account)));
        Assert.True(desk.Sum(BrokerEventKind.Shortfall) > Money.FromUnits(1_000));
        Assert.Equal(Money.Zero, desk.Market._ledger.Sum());
        Assert.Empty(desk.Account.Lots);
    }

    [Fact]
    public void Random_trading_on_borrowed_money_always_adds_up()
    {
        for (ulong seed = 1; seed <= 12; seed++)
        {
            Rng rng = Rng.ForStream(seed, "margin");
            var desk = new Desk(50_000, true);
            long price = 100;
            Money added = Money.FromUnits(50_000), gains = Money.Zero;
            for (int day = 0; day < 120; day++)
            {
                for (int hour = 9; hour < 17; hour++)
                {
                    price = Math.Clamp(price * (90 + rng.NextBelow(21)) / 100, 5, 1_000);
                    desk.Quote(price, 1 + rng.NextBelow(2_000));
                    for (int i = 0; i < 3; i++)
                    {
                        long limit = Math.Max(1, price * (90 + rng.NextBelow(21)) / 100) * Dollar;
                        desk.Place((TradeSide)(1 + rng.NextBelow(4)), (TradeType)(1 + rng.NextBelow(3)), 1 + rng.NextBelow(800), limit, rng.NextBelow(2) == 0);
                        if (rng.NextBelow(20) == 0) desk.Broker.SetMargin(desk.Account, rng.NextBelow(3) != 0);
                    }
                    desk.Hour(hour);
                    Check(desk);
                }
                desk.Broker.ChargeInterest(Fix.Ratio(5, 100));
                Money shortfall = desk.Sum(BrokerEventKind.Shortfall);
                gains += desk.Sum(BrokerEventKind.LongTermGain) + desk.Sum(BrokerEventKind.ShortTermGain);
                added += shortfall;
                desk.Broker.Events.Clear();
                Assert.Equal(gains, desk.Account.GainsTaken);

                // Everything the account is worth comes from money put in, gains, open positions at the lender's price and costs.
                Money open = desk.Account.Lots.Aggregate(Money.Zero, (sum, lot) => sum + (lot.Shares > 0
                    ? Exchange.Cost(desk.Exchange.FairPrice(0, true), lot.Shares) - lot.Cost : lot.Cost - Exchange.Cost(desk.Exchange.FairPrice(0, false), -lot.Shares)));
                Assert.Equal(added + gains + open - desk.Account.CostsPaid, desk.Broker.Equity(desk.Account));
                desk.NextDay();
            }
        }
    }

    private static void Check(Desk desk)
    {
        Assert.Equal(Money.Zero, desk.Market._ledger.Sum());
        Assert.Equal(1_000_000, desk.Exchange.CountShares(0));
        Assert.True(desk.Broker.Cash(desk.Account) >= Money.Zero && desk.Account.Loan >= Money.Zero);
        Assert.Equal(desk.Shares, desk.Account.Lots.Sum(lot => lot.Shares));
        Assert.True(desk.Account.Margin || (desk.Shares >= 0 && desk.Account.Loan == Money.Zero));
        Assert.True(desk.Account.Lots.All(lot => lot.Shares != 0 && lot.Shares > 0 == desk.Shares > 0));
    }

    // ---- Numbers -------------------------------------------------------------------------------------------

    private sealed class Pack
    {
        public List<long> Values = new();
        public CandleSeries Candles = new();
        public void Sync(StateSync s) { s.Packed("values", Values); s.Group("candles", Candles.Sync); }
    }

    [Fact]
    public void Price_history_and_packed_numbers_survive_saving()
    {
        var before = new Pack { Values = { 0, 1, -1, 63, 64, -64, -65, long.MaxValue, long.MinValue, 1_000_000 } };
        Rng rng = Rng.ForStream(1, "pack");
        for (int hour = 0; hour < 5_000; hour++) before.Candles.Add(Monday.AddDays(hour / 7), 9 + hour % 7, 30, (100 + rng.NextBelow(10_000)) * (hour < 2_500 ? 100 : 1), rng.NextBelow(50_000_000));
        var json = new JObject();
        before.Sync(new JsonStateWriter(json));
        var after = new Pack();
        after.Sync(new JsonStateReader(JObject.Parse(json.ToString())));
        Assert.Equal(before.Values, after.Values);
        Assert.Equal(before.Candles.Fine, after.Candles.Fine);
        Assert.Equal(before.Candles.Hourly, after.Candles.Hourly);
        Assert.Equal(before.Candles.Daily, after.Candles.Daily);
        Assert.Equal(before.Candles.Weekly, after.Candles.Weekly);
        foreach (string bad in new[] { "gA==", "////////////////", "%" })
        {
            json["values"] = bad;
            Assert.Throws<FormatException>(() => new Pack().Sync(new JsonStateReader(json)));
        }
    }

    [Fact]
    public void Exponentials_and_roots_are_close_to_exact()
    {
        for (double x = -7.9; x < 8; x += 0.0537)
        {
            double exact = Math.Exp(x), found = (double)FixMath.Exp(Fix.FromRaw((long)(x * Fix.Scale))).ToDecimal();
            Assert.True(Math.Abs(found - exact) <= exact * 0.00001 + 0.000001, x + ": " + found);
        }
        for (double x = 0; x < 9_000_000; x = x * 1.7 + 0.0003)
            Assert.Equal(Math.Sqrt(x), (double)FixMath.Sqrt(Fix.FromRaw((long)(x * Fix.Scale))).ToDecimal(), 5);
        Assert.Equal(Fix.Zero, FixMath.Sqrt(Fix.FromInt(-4)));
    }
}
