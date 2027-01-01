using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Futures and currencies in the same books as shares, on a deposit, settled in cash every evening.</summary>
public class ContractTests
{
    private readonly GameWorld _world = TestPack.NewWorld(3, new RunRules { Surprises = false });

    private BrokerAccount Mine => _world.PlayerBroker!;
    private Broker Broker => _world.Broker;
    private CommandResult Do(Command command) => _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command);
    private CommandResult Trade(TradeSide side, string id, long count) => Do(new PlaceOrder(id, side, TradeType.Market, count, 0, false));
    private int At(string id) => _world.FindListing(id);
    private long Held(string id) => Broker.SharesOf(Mine, At(id));

    private void Fund(long dollars)
    {
        var gift = new TransferMoney(_world.MoneyIssuer, _world.PlayerCash, Money.FromUnits(dollars));
        Assert.True(_world.Submit(_world.CentralBank, _world.Actors.LastNumber(_world.CentralBank) + 1, gift).Accepted);
        Assert.True(Do(new OpenBrokerage(Money.FromUnits(dollars))).Accepted);
        RunTo(11);
    }

    /// <summary>Moves to an hour of the next weekday it comes up.</summary>
    private void RunTo(int hour)
    {
        do _world.Tick();
        while (_world.Today.IsWeekend || _world.Hour != hour);
    }

    private static void Near(decimal wanted, decimal found, decimal most) => Assert.True(Math.Abs(wanted - found) <= most, found + " is not near " + wanted);

    [Fact]
    public void Money_costs_what_its_contract_says()
    {
        foreach (ContractSettings item in _world.Contracts.Settings.Contracts.Where(item => item.Kind == ContractKind.Currency))
        {
            string[] words = item.PricedPer.Split(' ', item.PricedPer.Contains("million") ? 3 : 2);
            decimal amount = decimal.Parse(words[0].Replace(",", "")) * (words.Length == 3 ? 1_000_000 : 1);
            MoneySettings money = _world.Contracts.Settings.Countries[item.Of].Money;
            Near(item.Price / 10_000m, amount * money.Dollars.ToDecimal(), 0.01m * item.Price / 10_000m);
            Assert.EndsWith(words[^1], money.Many);
        }
    }

    [Fact]
    public void Money_with_a_fixed_price_keeps_it_and_its_prices_follow()
    {
        ForeignEngine foreign = _world.Contracts.Foreign;
        Country fixedPrice = foreign.Countries.First(country => country.Settings.FollowsDollar);
        for (int day = 0; day < 365 * 6; day++) RunDay();
        Assert.Equal(Fix.One, foreign.Level(fixedPrice.Index));
        Near(_world.Macro.BaseRate.ToDecimal(), fixedPrice.BaseRate.ToDecimal(), 0.02m);
        Near(0, foreign.Dearness(fixedPrice).ToDecimal(), 0.15m);

        void RunDay()
        {
            for (int hour = 0; hour < 24; hour++) _world.Tick();
            _world.TakeEvents();
        }
    }

    [Fact]
    public void Everything_ends_on_a_workday_of_the_right_month_and_quarters_take_turns()
    {
        for (GameDate day = GameDate.Of(2026, 1, 1); day.Year < 2032; day = day.AddDays(1))
        {
            var ends = new List<GameDate>();
            for (int slot = 0; slot < 4; slot++)
            {
                GameDate end = ContractEngine.EndOf(slot, 4, day);
                ends.Add(end);
                Assert.True(end >= day && !end.IsWeekend && end.Month % 3 == 0 && end.Day is >= 20 and <= 22);
                Assert.Equal(end, ContractEngine.EndOf(slot, 4, end));
            }
            Assert.Equal(4, ends.Distinct().Count());
            Assert.True(ends.Max().DayNumber - day.DayNumber < 370);
        }
    }

    [Fact]
    public void Prices_follow_what_they_stand_for_and_meet_it_on_the_last_day()
    {
        Assert.Equal(53, _world.Contracts.Contracts.Count);
        int ended = 0;
        for (int day = 0; day < 200; day++)
        {
            RunTo(15);
            foreach (Contract contract in _world.Contracts.Contracts)
            {
                Listing listing = _world.Exchange.Listings[contract.Listing];
                Near(contract.Quoted, listing.Last, contract.Quoted * 0.02m);
                Assert.True(!contract.HasEnd || contract.Ends >= _world.Today);
                if (!contract.HasEnd || contract.Ends != _world.Today) continue;
                ended++;
                Near(_world.Contracts.Spot(contract.Settings), _world.Contracts.LastPrice(contract), _world.Contracts.Spot(contract.Settings) * (contract.Settings.Kind == ContractKind.Good ? 0.12m : 0.004m));
            }
        }
        Assert.True(ended >= 30, ended + " ended.");
        Assert.Equal(Money.Zero, _world.LedgerSum());
        for (int i = 0; i < _world.Exchange.Listings.Count; i++) Assert.Equal(_world.Exchange.Listings[i].Terms == null ? _world.Exchange.Listings[i].Shares : 0, _world.Exchange.CountShares(i));
    }

    [Fact]
    public void A_deposit_is_enough_and_every_gain_and_loss_is_paid_in_the_evening()
    {
        Fund(50_000);
        Money before = Broker.Equity(Mine);
        Assert.True(Trade(TradeSide.Buy, "euro", 100).Accepted);
        Assert.True(Trade(TradeSide.Short, "gold_future_1", 5).Accepted);
        Assert.Equal((100L, -5L), (Held("euro"), Held("gold_future_1")));
        Assert.True(Broker.ContractValue(Mine) > Money.FromUnits(100_000));
        Assert.Equal(Money.Zero, Mine.Loan);
        Assert.True(before - Broker.Equity(Mine) < Money.FromUnits(400));
        for (int day = 0; day < 30; day++)
        {
            RunTo(16);
            Assert.Equal(Money.Zero, Broker.Unsettled(Mine));
            Assert.Equal(Broker.Cash(Mine), Broker.Equity(Mine));
        }

        // Every cent is explained by the two positions and the interest.
        Money made = Money.Zero;
        foreach (string id in new[] { "euro", "gold_future_1" })
        {
            ContractPosition item = Broker.ContractOf(Mine, At(id))!;
            made += Broker.ValueOf(At(id), Held(id)) - item.Entry + item.Interest;
        }
        Assert.Equal(before + made, Broker.Equity(Mine));
        Assert.True(Broker.ContractOf(Mine, At("euro"))!.Interest < Money.Zero, "The euro pays less than money at home.");
        RunTo(11);
        Assert.True(Trade(TradeSide.Sell, "euro", 100).Accepted);
        Assert.True(Trade(TradeSide.Cover, "gold_future_1", 5).Accepted);
        Assert.Empty(Mine.Contracts);
        Assert.Equal(Broker.Cash(Mine), Broker.Equity(Mine));
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void One_tick_of_the_index_is_worth_as_much_as_on_a_real_exchange()
    {
        Contract index = _world.Contracts.Contracts[_world.Contracts.Contracts.ToList().FindIndex(item => item.Settings.Id == "market_future")];
        Assert.Equal((2_500L, 5, 10), (index.Settings.Step, index.Settings.Size, index.Settings.Full));
        Assert.Equal(Money.FromCents(125), Broker.ValueOf(index.Listing, 1) * Fix.Ratio(index.Settings.Step, _world.Exchange.Listings[index.Listing].Terms!.Mark));

        // A contract of the usual size gains $12.50 for each tick.
        Fund(5_000_000);
        long before = _world.Exchange.Listings[index.Listing].Terms!.Mark;
        Assert.True(Trade(TradeSide.Buy, index.Id, 10).Accepted);
        Money open = Broker.Equity(Mine);
        long ticks = 0;
        while (Math.Abs(ticks) < 20)
        {
            _world.Tick();
            Assert.True(_world.Today.Day < 28);
            ticks = (_world.Exchange.Listings[index.Listing].Terms!.Mark - before) / 2_500;
        }
        Assert.InRange((Broker.Equity(Mine) - open).Cents, Money.FromCents(ticks * 1_250).Cents - 5 * 1_250, Money.FromCents(ticks * 1_250).Cents + 5 * 1_250);
    }

    [Fact]
    public void Every_price_of_a_future_is_a_whole_number_of_ticks()
    {
        for (int hour = 0; hour < 24 * 40; hour++)
        {
            _world.Tick();
            foreach (Contract contract in _world.Contracts.Contracts)
            {
                Listing book = _world.Exchange.Listings[contract.Listing];
                Assert.Equal(0, book.Terms!.Mark % contract.Settings.Step);
                Assert.Equal(0, book.Last % contract.Settings.Step);
                for (int i = 0; i < book.BuyOrders; i++) Assert.Equal(0, book.BuyAt(i).Price % contract.Settings.Step);
                for (int i = 0; i < book.SellOrders; i++) Assert.Equal(0, book.SellAt(i).Price % contract.Settings.Step);
            }
        }
    }

    [Fact]
    public void An_order_between_two_ticks_is_refused_with_the_reason()
    {
        Fund(1_000_000);
        long last = _world.Exchange.Listings[At("market_future_1")].Last;
        CommandResult odd = Do(new PlaceOrder("market_future_1", TradeSide.Buy, TradeType.Limit, 10, last - 2_600, false));
        Assert.False(odd.Accepted);
        Assert.StartsWith("This price moves in steps of $0.25.", odd.Message);
        Assert.False(Do(new PlaceOrder("market_future_1", TradeSide.Buy, TradeType.Limit, 10, last - 2_500, false, 0, last - 50_100)).Accepted);
        Assert.True(Do(new PlaceOrder("market_future_1", TradeSide.Buy, TradeType.Limit, 10, last - 2_500, false, 0, last - 50_000)).Accepted);
    }

    [Theory]
    [InlineData(1, 10, "1 micro")]
    [InlineData(12, 10, "1 contract and 2 micros")]
    [InlineData(30, 10, "3 contracts")]
    [InlineData(12_345, 10, "1,234 contracts and 5 micros")]
    public void Contracts_are_counted_the_way_people_say_it(long micros, int full, string words) => Assert.Equal(words, ContractEngine.Words(micros, full));

    [Fact]
    public void Nobody_can_trade_more_than_the_deposit_allows_or_hold_too_much_of_one()
    {
        Fund(10_000);
        Money power = Broker.BuyingPower(Mine, At("turkish_lira"));
        Near(10_000 / 0.15m, power.Cents / 100m, 5);
        long full = Broker.ValueOf(At("turkish_lira"), 1).Cents;
        Assert.Contains("buying power", Trade(TradeSide.Buy, "turkish_lira", power.Cents / full + 1).Message);
        Assert.True(Trade(TradeSide.Buy, "turkish_lira", power.Cents * 95 / 100 / full).Accepted);
        Assert.Equal(CommandCode.NotAvailable, Trade(TradeSide.Short, "turkish_lira", 1).Code);
        Assert.False(Trade(TradeSide.Buy, "euro", 200).Accepted);
        Assert.True(Broker.FreeCash(Mine) < Money.FromUnits(800));
        Fund2(900_000_000_000);
        Assert.StartsWith("Nobody may hold more than", Trade(TradeSide.Buy, "lithium_future_1", Broker.MostOf(At("lithium_future_1")) + 1).Message);

        void Fund2(long dollars)
        {
            var gift = new TransferMoney(_world.MoneyIssuer, _world.PlayerCash, Money.FromUnits(dollars));
            Assert.True(_world.Submit(_world.CentralBank, _world.Actors.LastNumber(_world.CentralBank) + 1, gift).Accepted);
            Assert.True(Do(new MoveBrokerageCash(Money.FromUnits(dollars), true)).Accepted);
        }
    }

    [Fact]
    public async Task The_price_shown_before_an_order_is_where_the_broker_steps_in()
    {
        Fund(20_000);
        foreach ((string id, TradeSide side, int count) in new[] { ("turkish_lira", TradeSide.Buy, 50), ("crude_oil_future_1", TradeSide.Short, 10) })
        {
            int listing = At(id);
            long price = _world.Exchange.Listings[listing].Terms!.Mark, size = _world.Exchange.Listings[listing].Terms!.Size;
            TradePreview view = ContractReader.Preview(_world, id, side, count, price, 0)!;
            Assert.True(view.IsLeveraged && view.Backing > view.MustKeep);
            decimal sign = side == TradeSide.Buy ? 1 : -1, keep = Broker.OwnMoneyToKeep(listing, false).ToDecimal();
            decimal left = view.Backing.Cents / 100m + sign * count * size * (view.CallPrice - price) / 10_000m;
            Near(count * size * view.CallPrice / 10_000m * keep, left, 5);
            Assert.True(side == TradeSide.Buy ? view.ClosePrice < view.CallPrice && view.CallPrice < price : view.ClosePrice > view.CallPrice && view.CallPrice > price);
        }

        // Shares on borrowed money show the same three things.
        Assert.True(Do(new SetMargin(true)).Accepted);
        string share = _world.Companies.At(0)!.Settings.Id;
        long last = _world.Exchange.Listings[0].Last;
        TradePreview plain = ContractReader.Preview(_world, share, TradeSide.Buy, 1, last, 0)!;
        Assert.False(plain.IsLeveraged);
        TradePreview borrowed = ContractReader.Preview(_world, share, TradeSide.Buy, 350_000_000 / last, last, 0)!;
        Assert.True(borrowed.IsLeveraged);
        Near(last * (1 - 20 / 35m) / 0.75m, borrowed.CallPrice, last * 0.02m);
        await Task.CompletedTask;
    }

    [Fact]
    public void Losses_lead_to_a_call_and_then_to_forced_sales_and_what_is_missing_becomes_a_debt()
    {
        Fund(20_000);
        long most = Broker.BuyingPower(Mine, At("turkish_lira")).Cents * 95 / 100 / Broker.ValueOf(At("turkish_lira"), 1).Cents;
        Assert.True(Trade(TradeSide.Buy, "turkish_lira", most).Accepted);
        var seen = new HashSet<MarginState>();
        bool forced = false;
        for (int hour = 0; hour < 24 * 365 * 3 && !forced; hour++)
        {
            long before = Held("turkish_lira");
            _world.Tick();
            seen.Add(Mine.State);
            forced = Held("turkish_lira") < before;
            if (Mine.State == MarginState.Fine && _world.IsStockMarketOpen && _world.Hour == 12)
            {
                // Always as much as the broker allows, so that some fall comes too soon.
                long more = Broker.BuyingPower(Mine, At("turkish_lira")).Cents * 95 / 100 / Broker.ValueOf(At("turkish_lira"), 1).Cents;
                if (more > 0) Trade(TradeSide.Buy, "turkish_lira", more);
            }
        }
        Assert.True(forced);
        Assert.Contains(MarginState.Called, seen);
        Assert.Equal(Money.Zero, _world.LedgerSum());
        Assert.True(Broker.Backing(Mine) >= Broker.MustBack(Mine));
    }

    [Theory]
    [InlineData(TradeSide.Buy)]
    [InlineData(TradeSide.Short)]
    public void Rolling_over_moves_everything_into_the_next_one_for_two_ticks(TradeSide side)
    {
        Fund(500_000);
        long way = side == TradeSide.Buy ? 1 : -1, last = _world.Exchange.Listings[At("crude_oil_future_1")].Last;
        string first = _world.Contracts.At(At("crude_oil_future_1"))!.Ends < _world.Contracts.At(At("crude_oil_future_2"))!.Ends ? "crude_oil_future_1" : "crude_oil_future_2";
        string next = first == "crude_oil_future_1" ? "crude_oil_future_2" : "crude_oil_future_1";
        Assert.Equal("You have none of these.", Do(new RollFuture(first, RollChoice.Now)).Message);
        Assert.Equal("Only futures have a last day.", Do(new RollFuture("euro", RollChoice.Now)).Message);
        last = _world.Exchange.Listings[At(first)].Last;
        long stop = Exchange.RoundTo(100, last - way * last / 5), target = Exchange.RoundTo(100, last + way * last / 5);
        Assert.True(Do(new PlaceOrder(first, side, TradeType.Market, 40, 0, false, 0, stop, target)).Accepted);
        Assert.True(Do(new PlaceOrder(first, side == TradeSide.Buy ? TradeSide.Sell : TradeSide.Cover, TradeType.Limit, 5, target, true)).Accepted);
        Money before = Broker.Equity(Mine);
        CommandResult rolled = Do(new RollFuture(first, RollChoice.Now));
        Assert.True(rolled.Accepted, rolled.Message);
        Assert.StartsWith("Rolled 4 contracts over from Crude oil", rolled.Message);
        Assert.Equal((0L, way * 40), (Held(first), Held(next)));
        PlayerOrder exit = Assert.Single(Mine.Orders);
        long opened = Broker.PriceOf(At(next), Broker.ContractOf(Mine, At(next))!.Entry, way * 40);
        Assert.Equal((At(next), TradeType.Exit, 40L), (exit.Listing, exit.Type, exit.Shares));
        Near(opened - last, exit.ExitStop - stop, 0.02m * last);
        Assert.Equal(exit.ExitStop - stop, exit.ExitTarget - target);

        // Two ticks of one cent for 100 barrels each, and what the last price was away from the quoted one.
        Near(0, (before - Broker.Equity(Mine)).Cents / 100m, 40 * 100 * last / 10_000m * 0.004m);
        Assert.Equal(Money.Zero, _world.LedgerSum());
        Assert.Equal(0, _world.Exchange.CountShares(At(first)));
        Assert.Equal(0, _world.Exchange.CountShares(At(next)));
        Assert.Equal((At(first), At(next)), (Mine.History[^2].Listing, Mine.History[^1].Listing));
        Assert.Equal(side, Mine.History[^1].Side);
        Assert.Contains("does not trade yet", Do(new RollFuture(next, RollChoice.Now)).Message);
    }

    [Fact]
    public void Rolling_a_very_large_position_over_is_no_free_money()
    {
        // The most anybody may hold. The price of the new one counts what the position itself does to it.
        Fund(9_000_000_000_000);
        string[] ids = { "crude_oil_future_1", "crude_oil_future_2" };
        Array.Sort(ids, (a, b) => _world.Contracts.At(At(a))!.Ends.CompareTo(_world.Contracts.At(At(b))!.Ends));
        Assert.True(Trade(TradeSide.Buy, ids[0], Broker.MostOf(At(ids[0])) * 9 / 10).Accepted);
        RunTo(12);
        RunTo(12);
        Contract next = _world.Contracts.At(At(ids[1]))!;
        long held = Held(ids[0]);
        decimal value = Broker.ValueOf(At(ids[0]), held).Cents;
        Money before = Broker.Equity(Mine);
        CommandResult rolled = Do(new RollFuture(ids[0], RollChoice.Now));
        Assert.True(rolled.Accepted, rolled.Message);
        Near(0, (Broker.Equity(Mine) - before).Cents / value, 0.004m);
        long price = _world.Exchange.Listings[At(ids[1])].Last;
        Assert.InRange(price, _world.Contracts.QuotedWith(next, 0), _world.Contracts.QuotedWith(next, 0) + 200);
        Assert.Equal(held, Held(ids[1]));
    }

    [Fact]
    public void The_broker_rolls_over_by_itself_until_told_to_stop_and_says_so()
    {
        Fund(100_000);
        string id = _world.Contracts.At(At("gold_future_1"))!.Ends < _world.Contracts.At(At("gold_future_2"))!.Ends ? "gold_future_1" : "gold_future_2", other = id == "gold_future_1" ? "gold_future_2" : "gold_future_1";
        Assert.True(Trade(TradeSide.Buy, id, 5).Accepted);
        Assert.False(Broker.Rolls(Mine, At(id)));
        Assert.True(Do(new RollFuture(id, RollChoice.Always)).Accepted);
        Assert.True(Do(new RollFuture(id, RollChoice.Always)).Accepted);
        Assert.Single(Mine.Orders);

        // A standing order is no reason not to trade, and closing everything ends it.
        Assert.True(Trade(TradeSide.Sell, id, 5).Accepted);
        Assert.Empty(Mine.Orders);
        Assert.True(Trade(TradeSide.Buy, id, 5).Accepted);
        Assert.True(Do(new RollFuture(id, RollChoice.Always)).Accepted);

        GameDate ends = _world.Contracts.At(At(id))!.Ends;
        while (_world.Today < ends) _world.Tick();
        Assert.Equal((0L, 5L), (Held(id), Held(other)));
        Assert.True(Broker.Rolls(Mine, At(other)));
        Assert.Contains(_world.TakeEvents(), item => item.Message.StartsWith("Rolled ", StringComparison.Ordinal));

        ends = _world.Contracts.At(At(other))!.Ends;
        while (_world.Today < ends) _world.Tick();
        Assert.Equal((5L, 0L), (Held(id), Held(other)));
        Assert.True(Do(new RollFuture(id, RollChoice.Never)).Accepted);
        ends = _world.Contracts.At(At(id))!.Ends;
        while (_world.Today <= ends) _world.Tick();
        Assert.Empty(Mine.Contracts);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Theory]
    [InlineData("market_future")]
    [InlineData("gold_future")]
    [InlineData("crude_oil_future")]
    [InlineData("base_rate_future")]
    public void Even_the_largest_position_can_always_be_rolled_over(string kind)
    {
        Fund(9_000_000_000_000);
        string[] ids = { kind + "_1", kind + "_2" };
        Array.Sort(ids, (a, b) => _world.Contracts.At(At(a))!.Ends.CompareTo(_world.Contracts.At(At(b))!.Ends));
        int from = At(ids[0]), to = At(ids[1]);
        Assert.True(Trade(TradeSide.Buy, ids[0], Broker.MostOf(from) / 2).Accepted);
        RunTo(12);
        while (_world.Today < _world.Contracts.At(from)!.Ends.AddDays(-5)) _world.Tick();

        // One more than anybody may order of the next one.
        long held = Held(ids[0]);
        Assert.True(held > 0);
        _world.Exchange.SetNormalVolume(to, held / Broker.MostDaysOfTrade - 1);
        Assert.True(Broker.MostOf(to) < held);
        CommandResult rolled = Do(new RollFuture(ids[0], RollChoice.Now));
        Assert.True(rolled.Accepted, rolled.Message);
        Assert.Equal((0L, held), (Held(ids[0]), Held(ids[1])));
        Assert.False(Trade(TradeSide.Buy, ids[1], 1).Accepted);
    }

    [Fact]
    public void Rolling_over_takes_no_more_money_than_keeping_it()
    {
        // All the money goes into it, and then it loses a little. Nobody could open it again, but it can be kept and so rolled.
        Fund(20_000);
        string id = _world.Contracts.At(At("crude_oil_future_1"))!.Ends < _world.Contracts.At(At("crude_oil_future_2"))!.Ends ? "crude_oil_future_1" : "crude_oil_future_2";
        Assert.True(Trade(TradeSide.Short, id, Broker.BuyingPower(Mine, At(id)).Cents * 98 / 100 / Broker.ValueOf(At(id), 1).Cents).Accepted);
        Assert.True(Do(new MoveBrokerageCash(Broker.FreeCash(Mine), false)).Accepted);
        long held = Held(id);
        for (int hour = 0; hour < 24 * 30 && Broker.BuyingPower(Mine, At(id)) > Money.Zero; hour++) _world.Tick();
        Assert.Equal((Money.Zero, held, MarginState.Fine), (Broker.BuyingPower(Mine, At(id)), Held(id), Mine.State));
        CommandResult rolled = Do(new RollFuture(id, RollChoice.Now));
        Assert.True(rolled.Accepted, rolled.Message);
        Assert.Equal(0, Held(id));
    }

    [Theory]
    [InlineData(TradeSide.Buy)]
    [InlineData(TradeSide.Short)]
    public void When_only_a_part_fits_that_part_rolls_over_and_keeps_its_stop_loss(TradeSide side)
    {
        Fund(9_000_000_000_000);
        long way = side == TradeSide.Buy ? 1 : -1;
        string[] ids = { "market_future_1", "market_future_2" };
        Array.Sort(ids, (a, b) => _world.Contracts.At(At(a))!.Ends.CompareTo(_world.Contracts.At(At(b))!.Ends));
        int from = At(ids[0]), to = At(ids[1]);
        long last = _world.Exchange.Listings[from].Last, stop = Exchange.RoundTo(2_500, last - way * last / 5);
        CommandResult placed = Do(new PlaceOrder(ids[0], side, TradeType.Market, 1_000, 0, false, 0, stop, 0));
        Assert.True(placed.Accepted, placed.Message);
        placed = Trade(side, ids[1], 400);
        Assert.True(placed.Accepted, placed.Message);
        Assert.Equal((way * 1_000, way * 400), (Held(ids[0]), Held(ids[1])));
        Assert.True(Do(new RollFuture(ids[0], RollChoice.Always)).Accepted);
        _world.Exchange.SetNormalVolume(to, 1_000 / Broker.MostDaysOfTrade);

        CommandResult rolled = Do(new RollFuture(ids[0], RollChoice.Now));
        Assert.True(rolled.Accepted, rolled.Message);
        Assert.Contains("nobody may hold more than", rolled.Message);
        Assert.Equal((way * 400, way * 1_000), (Held(ids[0]), Held(ids[1])));
        Assert.Equal(new[] { (from, 400L), (to, 600L) }, Mine.Orders.Where(o => o.Type == TradeType.Exit).Select(o => (o.Listing, o.Remaining)).OrderBy(o => o.Remaining));
        Assert.Equal(stop, Mine.Orders.Single(o => o.Type == TradeType.Exit && o.Listing == from).ExitStop);
        Assert.True(Broker.Rolls(Mine, from) && Broker.Rolls(Mine, to));

        // Nothing more fits now.
        Assert.Contains("the most one person may hold", Do(new RollFuture(ids[0], RollChoice.Now)).Message);
        Assert.Equal(Money.Zero, _world.LedgerSum());
        Assert.Equal(0, _world.Exchange.CountShares(from));
        Assert.Equal(0, _world.Exchange.CountShares(to));
    }

    [Theory]
    [InlineData("market_future", 100, 0)]
    [InlineData("market_future", 70, 70)]
    [InlineData("crude_oil_future", 100, 30)]
    [InlineData("crude_oil_future", 50, 10)]
    public void Nobody_gains_by_pushing_a_future_and_rolling_over(string kind, int first, int second)
    {
        string[] ids = { kind + "_1", kind + "_2" };
        Array.Sort(ids, (a, b) => _world.Contracts.At(At(a))!.Ends.CompareTo(_world.Contracts.At(At(b))!.Ends));
        Fund(9_000_000_000_000);
        foreach (TradeSide side in new[] { TradeSide.Buy, TradeSide.Short })
        {
            // Everything happens within one hour, so nothing but the orders themselves moves the prices.
            TradeSide back = side == TradeSide.Buy ? TradeSide.Sell : TradeSide.Cover;
            Money before = Broker.Equity(Mine);
            Assert.True(Trade(side, ids[0], Broker.MostOf(At(ids[0])) * first / 100).Accepted);
            if (second > 0) Assert.True(Trade(side, ids[1], Broker.MostOf(At(ids[1])) * second / 100).Accepted);
            long there = Held(ids[1]);
            CommandResult rolled = Do(new RollFuture(ids[0], RollChoice.Now));
            Assert.True(rolled.Accepted, rolled.Message);
            Assert.True(Math.Abs(Held(ids[1])) > Math.Abs(there));
            for (int i = 0; i < 20; i++)
            {
                foreach (string id in ids) if (Held(id) != 0) Trade(back, id, Math.Min(Math.Abs(Held(id)), Broker.MostOf(At(id))));
            }
            Assert.Equal((0L, 0L), (Held(ids[0]), Held(ids[1])));
            Assert.True(Broker.Equity(Mine) < before, $"{kind} {side}: {Broker.Equity(Mine) - before}");
            RunTo(12);
        }
    }

    [Fact]
    public void During_a_margin_call_nothing_rolls_over()
    {
        Fund(20_000);
        string id = _world.Contracts.At(At("crude_oil_future_1"))!.Ends < _world.Contracts.At(At("crude_oil_future_2"))!.Ends ? "crude_oil_future_1" : "crude_oil_future_2";
        Assert.True(Trade(TradeSide.Short, id, Broker.BuyingPower(Mine, At(id)).Cents * 98 / 100 / Broker.ValueOf(At(id), 1).Cents).Accepted);
        Assert.True(Do(new MoveBrokerageCash(Broker.FreeCash(Mine), false)).Accepted);
        long held = Held(id);
        for (int hour = 0; hour < 24 * 80 && Mine.State != MarginState.Called && Held(id) == held; hour++) _world.Tick();
        Assert.Equal((MarginState.Called, held), (Mine.State, Held(id)));
        CommandResult refused = Do(new RollFuture(id, RollChoice.Now));
        Assert.Equal(CommandCode.NotEnoughMoney, refused.Code);
        Assert.Contains("The deposit for the next one is $", refused.Message);
        Assert.Equal(held, Held(id));
    }

    [Theory]
    [InlineData("market_future_1", 11)]
    [InlineData("market_future_1", 2)]
    [InlineData("crude_oil_future_1", 11)]
    [InlineData("euro", 2)]
    public void Even_the_largest_order_moves_a_price_only_a_few_days_worth(string id, int hour)
    {
        // Before, the largest one moved the index by a quarter in the day and nearly tripled it at night.
        Fund(9_000_000_000_000);
        RunTo(hour);
        int listing = At(id);
        long before = _world.Contracts.At(listing)!.Quoted, most = Broker.MostOf(listing) * 95 / 100;
        decimal day = ContractEngine.DailySwing(_world.Contracts.At(listing)!.Settings).ToDecimal();
        Assert.True(Trade(TradeSide.Buy, id, most).Accepted);
        decimal up = _world.Exchange.Listings[listing].Last / (decimal)before - 1;
        Assert.InRange(up / day, 2.5m, 7.5m);
        CommandResult sold = Trade(TradeSide.Sell, id, most);
        Assert.True(sold.Accepted && Held(id) == 0, up / day + " " + sold.Message + " " + Held(id));
        decimal back = _world.Exchange.Listings[listing].Last / (decimal)before - 1;
        Assert.InRange(back / day, -7.5m, 2m);
        decimal traded = Exchange.Cost(before, most).Cents * (decimal)(_world.Exchange.Listings[listing].Terms?.Size ?? 1), lost = (Money.FromUnits(9_000_000_000_000) - Broker.Equity(Mine)).Cents / traded;
        Assert.True(lost > 0.002m, "Buying and selling at once must cost something, not " + lost.ToString("P3"));
    }

    [Fact]
    public void Several_orders_move_a_price_no_further_than_one()
    {
        long Together(int orders)
        {
            GameWorld world = TestPack.NewWorld(3, new RunRules { Surprises = false });
            CommandResult Send(Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);
            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(9_000_000_000_000)));
            Assert.True(Send(new OpenBrokerage(Money.FromUnits(9_000_000_000_000))).Accepted);
            do world.Tick();
            while (world.Today.IsWeekend || world.Hour != 11);
            int listing = world.FindListing("market_future_1");
            long all = world.Exchange.Listings[listing].NormalVolume * 4;
            for (int i = 0; i < orders; i++) Assert.True(Send(new PlaceOrder("market_future_1", TradeSide.Short, TradeType.Market, all / orders, 0, false)).Accepted);
            return world.Exchange.Listings[listing].Last;
        }
        long one = Together(1), eight = Together(8);
        Near(one, eight, one * 0.004m);
    }

    [Fact]
    public async Task A_future_ends_in_cash_and_the_journal_keeps_its_old_name()
    {
        var game = new LocalGameService(3, TestPack.Modern, new RunRules { Surprises = false });
        GameWorld world = game.World;
        Assert.True(world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(50_000))).Accepted);
        Assert.True((await game.SubmitAsync(new OpenBrokerage(Money.FromUnits(50_000)))).Accepted);
        do game.Step();
        while (!world.IsStockMarketOpen || world.Hour != 11);
        Assert.True((await game.SubmitAsync(new PlaceOrder("crude_oil_future_1", TradeSide.Buy, TradeType.Market, 3, 0, false))).Accepted);
        CompanyView view = (await game.GetCompanyAsync("crude_oil_future_1"))!;
        string name = view.Quote.Name;
        Assert.Contains(await game.GetComingUpAsync(), item => item.Text.Contains(name) || view.Contract!.Ends.DayNumber - world.Today.DayNumber > 45);
        while (world.Today <= view.Contract!.Ends) game.Step();
        Assert.Empty(world.PlayerBroker!.Contracts);
        Assert.Contains(await game.GetNewsAsync(NewsGroup.You), item => item.Text.StartsWith(name + " reached its last day", StringComparison.Ordinal));
        List<JournalEntry> entries = (await game.GetJournalAsync()).Entries;
        Assert.True(entries.Count == 2 && entries.TrueForAll(entry => entry.Company == name && entry.HasEnded) && entries[0].HasResult);
        Assert.NotEqual(name, (await game.GetCompanyAsync("crude_oil_future_1"))!.Quote.Name);
        Assert.True((await game.GetCompanyAsync("crude_oil_future_1"))!.Contract!.Ends > view.Contract.Ends);
    }

    [Fact]
    public async Task Saving_and_loading_changes_nothing()
    {
        var game = new LocalGameService(5, TestPack.Modern, new RunRules { Surprises = false });
        GameWorld world = game.World;
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(50_000)));
        await game.SubmitAsync(new OpenBrokerage(Money.FromUnits(50_000)));
        do game.Step();
        while (!world.IsStockMarketOpen || world.Hour != 11);
        foreach (string id in new[] { "yen", "grain_future_2", "base_rate_future_3" }) Assert.True((await game.SubmitAsync(new PlaceOrder(id, TradeSide.Buy, TradeType.Market, 2, 0, false))).Accepted);
        LocalGameService copy = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern);
        Assert.Equal(world.StateHash(), copy.World.StateHash());
        for (int hour = 0; hour < 24 * 100; hour++)
        {
            game.Step();
            copy.Step();
        }
        Assert.Equal(world.StateHash(), copy.World.StateHash());
        Assert.Equal(19, (await copy.GetCountriesAsync()).Count);
    }

    [Fact]
    public void Gains_count_as_mostly_long_term_for_tax()
    {
        Fund(50_000);
        Assert.True(Trade(TradeSide.Buy, "crude_oil_future_1", 10).Accepted);
        RunTo(18);
        Money made = Mine.GainsTaken;
        var year = _world.Taxes.FileOf(_world.Player).Year;
        Near(made.Cents * 0.6m, year.LongGains.Cents, 2);
        Near(made.Cents * 0.4m, year.ShortGains.Cents, 2);
    }

    [Fact]
    public void A_pack_with_mistakes_says_where()
    {
        Says(new TestPack().Replace("contracts.json", "\"country\": \"euro_area\"", "\"country\": \"nowhere\""), "is not one of the countries");
        Says(new TestPack().Replace("contracts.json", "\"good\": \"crude_oil\"", "\"good\": \"moon_dust\""), "is not one of the goods");
        static void Says(TestPack files, string word) => Assert.Contains(word, Assert.ThrowsAny<Exception>(() => EraPack.Load(files)).Message);
    }
}
