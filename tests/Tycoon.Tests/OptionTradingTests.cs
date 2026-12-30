using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Buying, selling and using options in a real game.</summary>
public class OptionTradingTests
{
    private const string Share = "peach", Fund = "whole_market_fund";

    private static GameWorld World(long cash = 2_000_000, bool margin = false, int seed = 3)
    {
        var world = TestPack.NewWorld((ulong)seed, new RunRules { StartingCash = Money.FromUnits(cash), Surprises = false });
        Ok(world, new OpenBrokerage(Money.FromUnits(cash / 2)));
        if (margin) Ok(world, new SetMargin(true));
        To(world, 11);
        return world;
    }

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);

    private static string Ok(GameWorld world, Command command)
    {
        CommandResult result = Do(world, command);
        Assert.True(result.Accepted, result.Message);
        return result.Message;
    }

    private static void No(GameWorld world, Command command, string says)
    {
        CommandResult result = Do(world, command);
        Assert.False(result.Accepted, result.Message);
        Assert.Contains(says, result.Message);
    }

    /// <summary>On to an hour of trading, today or on the next workday.</summary>
    private static void To(GameWorld world, int hour)
    {
        do world.Tick(); while (world.Hour != hour || world.Today.IsWeekend);
    }

    private static BrokerAccount Mine(GameWorld world) => world.PlayerBroker!;
    private static int At(GameWorld world, string id) => world.FindListing(id);
    private static long Price(GameWorld world, string id) => world.Exchange.Listings[At(world, id)].Last;
    private static GameDate Day(GameWorld world, string id, int from) => world.OptionDays(At(world, id)).First(day => day.DayNumber - world.Today.DayNumber >= from);
    private static long Strike(GameWorld world, string id, GameDate last, double at) => world.OptionStrikes(At(world, id), last).MinBy(strike => Math.Abs(strike - at * Price(world, id)));
    private static TradeOptions Order(string id, long sets = 1, Money? limit = null, bool lasting = false) => new(id, sets, limit, lasting);

    private static OptionSeries Trade(GameWorld world, string id, bool call, int days, double at, long contracts)
    {
        GameDate last = Day(world, id, days);
        long strike = Strike(world, id, last, at);
        Ok(world, Order(id, Math.Abs(contracts)).Add(call, strike, last, Math.Sign(contracts)));
        return new OptionSeries(At(world, id), call, strike, last);
    }

    private static void Check(GameWorld world)
    {
        Assert.Equal(Money.Zero, world.LedgerSum());
        for (int i = 0; i < world.Exchange.Listings.Count; i++) Assert.Equal(world.Exchange.Listings[i].Shares, world.Exchange.CountShares(i));
    }

    [Fact]
    public void A_bought_option_costs_its_price_and_a_small_gap()
    {
        GameWorld world = World();
        Money before = world.NetWorthOf(world.PlayerPerson), cash = world.Broker.Cash(Mine(world));
        OptionSeries series = Trade(world, Share, true, 25, 1, 2);
        OptionPosition mine = Assert.Single(Mine(world).Options);
        Assert.Equal((series, 2L), (mine.Series, mine.Contracts));
        Assert.Equal(cash - mine.Cost, world.Broker.Cash(Mine(world)));

        // About 5% of the share for a month at today's price.
        double part = mine.Cost.Cents / 100.0 / 200 / (Price(world, Share) / 10_000.0);
        Assert.InRange(part, 0.02, 0.09);
        Money lost = before - world.NetWorthOf(world.PlayerPerson);
        Assert.InRange(lost.Cents, 1, mine.Cost.Cents / 10);

        // Selling it again costs about as much once more.
        Ok(world, Order(Share, 2).Add(true, series.Strike, series.LastDay, -1));
        Assert.Empty(Mine(world).Options);
        Money after = before - world.NetWorthOf(world.PlayerPerson);
        Assert.InRange(after.Cents, lost.Cents, lost.Cents * 3);
        Assert.Equal(-after, Mine(world).OptionHistory.Last().Gain);
        Assert.Equal(-after, world.Taxes.FileOf(world.Player).Year.ShortGains);
        Check(world);
    }

    [Fact]
    public void Options_only_trade_between_the_bells_and_orders_with_a_price_wait()
    {
        GameWorld world = World();
        To(world, 20);
        GameDate last = Day(world, Share, 20);
        long strike = Strike(world, Share, last, 1);
        No(world, Order(Share).Add(true, strike, last, 1), "9:30 AM to 4 PM");
        Assert.Contains("waiting", Ok(world, Order(Share, 1, Money.FromUnits(100_000), true).Add(true, strike, last, 1)));
        Assert.Contains("waiting", Ok(world, Order(Share, 1, Money.FromUnits(1), true).Add(true, strike, last, 1)));
        Assert.Contains("waiting", Ok(world, Order(Share, 1, Money.FromUnits(1), false).Add(true, strike, last, 1)));
        Assert.Equal(3, Mine(world).OptionOrders.Count);
        To(world, 12);
        Assert.Equal(1, Assert.Single(Mine(world).Options).Contracts);
        Assert.Equal(2, Mine(world).OptionOrders.Count);
        To(world, 17);
        OptionOrder left = Assert.Single(Mine(world).OptionOrders);
        Assert.True(left.Lasting);
        Ok(world, new CancelOptionOrder(left.Number));
        No(world, new CancelOptionOrder(left.Number), "already finished");
        Check(world);
    }

    [Fact]
    public void Orders_that_make_no_sense_are_refused()
    {
        GameWorld world = World();
        GameDate last = Day(world, Share, 20);
        long strike = Strike(world, Share, last, 1);
        No(world, Order(Share, 0).Add(true, strike, last, 1), "above zero");
        No(world, Order(Share), "not complete");
        No(world, Order(Share).Add(true, strike, last, 0), "not complete");
        No(world, Order(Share).Add(true, strike, last, long.MinValue), "not complete");
        No(world, Order(Share).Add(true, strike + 1, last, 1), "no longer on offer");
        No(world, Order(Share).Add(true, strike, last.AddDays(1), 1), "no longer on offer");
        No(world, Order(Share).Add(true, strike, last, 1).Add(true, strike, last, -1), "above zero");
        No(world, Order("nobody").Add(true, strike, last, 1), "not listed");
        No(world, Order("government_2_a").Add(true, strike, last, 1), "There are no options on this");
        No(world, Order("bytenugget").Add(true, strike, last, 1), "There are no options on this");
        No(world, Order(Share).Add(true, strike, last, -1), "margin account");
        No(world, Order(Share, 1_000_000).Add(true, strike, last, 100), "more than anyone may hold");
        No(world, Order(Share, 3_000).Add(true, strike, last, 1), "free for options");
        No(world, Order(Share, long.MaxValue).Add(true, strike, last, 1), "above zero");
        No(world, new UseOptions(Share, true, strike, last, 1), "would bring nothing");
        var poor = TestPack.NewWorld(3);
        No(poor, Order(Share).Add(true, strike, last, 1), "Open a brokerage account first");
        Assert.Empty(Mine(world).Options);
    }

    [Fact]
    public void A_sold_put_needs_the_money_for_the_shares_and_brings_them()
    {
        GameWorld world = World();
        int listing = At(world, Share);
        Money free = world.Broker.FreeCash(Mine(world)), cash = world.Broker.Cash(Mine(world));
        OptionSeries series = Trade(world, Share, false, 0, 1.06, -3);
        Money got = world.Broker.Cash(Mine(world)) - cash, strike = Exchange.Cost(series.Strike, 300);
        Assert.True(got > Money.Zero);
        Assert.True(world.Broker.FreeCash(Mine(world)) <= free + got - strike + Money.FromUnits(1));
        while (world.Today <= series.LastDay && Mine(world).Options.Count > 0) world.Tick();
        Assert.Empty(Mine(world).Options);
        Assert.Equal(300, world.Broker.SharesOf(Mine(world), listing));
        OptionRecord end = Mine(world).OptionHistory.Last();
        Assert.Equal(OptionAct.Assigned, end.Act);
        Assert.Equal(cash + got - strike, world.Broker.Cash(Mine(world)));

        // What selling them brought in makes the shares cheaper.
        Assert.Equal(strike - got, Mine(world).Lots.Aggregate(Money.Zero, (sum, lot) => sum + lot.Cost));
        Check(world);
    }

    [Fact]
    public void Calls_on_shares_held_need_nothing_else_and_lock_the_shares()
    {
        GameWorld world = World();
        int listing = At(world, Share);
        Ok(world, new PlaceOrder(Share, TradeSide.Buy, TradeType.Market, 500, 0, false));
        Money free = world.Broker.FreeCash(Mine(world)), cost = Mine(world).Lots[0].Cost;
        OptionSeries series = Trade(world, Share, true, 0, 0.94, -4);
        Assert.True(world.Broker.FreeCash(Mine(world)) > free);
        Assert.Equal(400, world.Broker.LockedByOptions(Mine(world), listing));
        No(world, new PlaceOrder(Share, TradeSide.Sell, TradeType.Market, 200, 0, false), "stand behind calls");
        Ok(world, new PlaceOrder(Share, TradeSide.Sell, TradeType.Market, 100, 0, false));
        while (Mine(world).Options.Count > 0) world.Tick();
        Assert.Equal(0, world.Broker.SharesOf(Mine(world), listing));
        TradeRecord sold = Mine(world).History.Last();
        Assert.Equal((TradeSide.Sell, 400L), (sold.Side, sold.Shares));
        Assert.True(sold.Value > Exchange.Cost(series.Strike, 400));
        Check(world);
    }

    [Fact]
    public void A_spread_needs_no_more_than_it_can_lose()
    {
        GameWorld world = World(20_000, true);
        GameDate last = Day(world, Fund, 25);
        long low = Strike(world, Fund, last, 1.0), high = Strike(world, Fund, last, 1.05);
        TradeOptions credit = Order(Fund).Add(true, low, last, -1).Add(true, high, last, 1);
        OptionDeal deal = world.EstimateOptions(credit)!.Value;
        Assert.Equal(OptionOutcome.Done, deal.Outcome);
        Assert.True(deal.Net < Money.Zero);
        Assert.Equal(Exchange.Cost(high - low, 100), deal.Deposit);
        Ok(world, credit);
        Assert.Equal(2, Mine(world).Options.Count);
        Assert.Equal(Exchange.Cost(high - low, 100), world.Broker.OptionDeposit(Mine(world)));

        // The other way round it can only lose what it cost.
        Ok(world, Order(Fund, 2).Add(true, low, last, 1).Add(true, high, last, -1));
        Assert.Equal(Money.Zero, world.Broker.OptionDeposit(Mine(world)));
        Assert.Equal((1L, -1L), (Mine(world).Options[0].Contracts, Mine(world).Options[1].Contracts));
        while (Mine(world).Options.Count > 0) world.Tick();
        Check(world);
    }

    [Fact]
    public void Bare_calls_need_a_fifth_of_the_share_and_a_crash_the_other_way_ends_in_a_margin_call()
    {
        GameWorld world = World(400_000, true);
        int listing = At(world, Share);
        GameDate last = Day(world, Share, 60);
        long strike = Strike(world, Share, last, 1);
        OptionDeal one = world.EstimateOptions(Order(Share).Add(true, strike, last, -1))!.Value;
        double part = (one.Deposit + one.Net).Cents / 100.0 / 100 / (Price(world, Share) / 10_000.0);
        Assert.InRange(part, 0.18, 0.35);

        long most = 1;
        while (world.EstimateOptions(Order(Share, most + 1).Add(true, strike, last, -1))!.Value.Outcome == OptionOutcome.Done) most++;
        Ok(world, Order(Share, most).Add(true, strike, last, -1));
        Assert.Equal(MarginState.Fine, Mine(world).State);
        Money before = world.NetWorthOf(world.PlayerPerson);

        // Everybody else gets much richer ideas about the share.
        for (int day = 0; day < 60 && Mine(world).Options.Count > 0; day++)
        {
            Company company = world.Companies.At(listing)!;
            company.Heat += Fix.Ratio(4, 100);
            To(world, 12);
        }
        Assert.Empty(Mine(world).Options);
        Assert.True(world.NetWorthOf(world.PlayerPerson) < before);
        Assert.Contains(Mine(world).OptionHistory, item => item.Act == OptionAct.Bought);
        Check(world);
    }

    [Fact]
    public void Using_a_call_early_buys_the_shares()
    {
        GameWorld world = World();
        int listing = At(world, Share);
        OptionSeries series = Trade(world, Share, true, 25, 0.9, 2);
        Money cash = world.Broker.Cash(Mine(world)), cost = Mine(world).Options[0].Cost;
        No(world, new UseOptions(Share, true, series.Strike, series.LastDay, 3), "bring nothing");
        Assert.Contains("You bought 100 shares for", Ok(world, new UseOptions(Share, true, series.Strike, series.LastDay, 1)));
        Assert.Equal(100, world.Broker.SharesOf(Mine(world), listing));
        Assert.Equal(cash - Exchange.Cost(series.Strike, 100), world.Broker.Cash(Mine(world)));
        Assert.Equal(Exchange.Cost(series.Strike, 100) + cost * Fix.Ratio(1, 2), Mine(world).Lots.Single().Cost);
        Assert.Equal(1, Mine(world).Options.Single().Contracts);
        Check(world);
    }

    [Fact]
    public void What_an_account_cannot_take_is_settled_in_money()
    {
        GameWorld world = World(24_000);
        OptionSeries series = Trade(world, Share, true, 0, 0.94, 3);
        Money cost = Mine(world).Options[0].Cost, cash = world.Broker.Cash(Mine(world));
        Assert.True(Exchange.Cost(series.Strike, 300) > cash);
        while (Mine(world).Options.Count > 0) world.Tick();
        OptionRecord end = Mine(world).OptionHistory.Last();
        Assert.True(end.InMoney);
        Assert.Equal(0, world.Broker.SharesOf(Mine(world), At(world, Share)));
        Money brought = Exchange.Cost(OptionMath.UsedNow(true, Price(world, Share), series.Strike), 300);
        Assert.Equal(cash + brought, world.Broker.Cash(Mine(world)));
        Assert.Equal(brought - cost, end.Gain);
        Assert.Equal(end.Gain, world.Taxes.FileOf(world.Player).Year.ShortGains);
        Check(world);
    }

    [Fact]
    public void Worthless_options_end_and_the_loss_counts_for_tax()
    {
        GameWorld world = World();
        OptionSeries series = Trade(world, Fund, true, 1, 1.07, 5);
        Money cost = Mine(world).Options[0].Cost;
        while (Mine(world).Options.Count > 0) world.Tick();
        Assert.Equal((series.LastDay, 16), (world.Today, world.Hour));
        OptionRecord end = Mine(world).OptionHistory.Last();
        Assert.Equal((OptionAct.Expired, -cost), (end.Act, end.Gain));
        Assert.Equal(-cost, world.Taxes.FileOf(world.Player).Year.ShortGains);
        Check(world);
    }

    [Fact]
    public void A_big_bet_moves_the_share_and_the_push_does_not_pay()
    {
        GameWorld world = World(2_000_000_000);
        string id = world.Companies.Companies.Where(item => item.State == CompanyState.Listed && Price(world, item.Settings.Id) > 200_000)
            .OrderBy(item => Exchange.Cost(world.Exchange.Listings[item.Listing].Last, world.Exchange.Listings[item.Listing].NormalVolume).Cents).Skip(20).First().Settings.Id;
        int listing = At(world, id);
        long before = Price(world, id), normal = world.Exchange.Listings[listing].NormalVolume;
        GameDate last = Day(world, id, 25);
        long strike = Strike(world, id, last, 1), sets = Math.Max(1, normal / 100);
        Money worth = world.NetWorthOf(world.PlayerPerson);
        OptionDeal plan = world.EstimateOptions(Order(id, sets).Add(true, strike, last, 1))!.Value;
        Ok(world, Order(id, sets).Add(true, strike, last, 1));
        Assert.True(Price(world, id) > before);
        Assert.Equal(plan.PriceAfter, Price(world, id));
        Assert.True(plan.Push > Money.Zero);
        Assert.Equal(plan.Hedge, world.Broker.HeldForOptions(listing));
        Assert.True(world.NetWorthOf(world.PlayerPerson) < worth);

        // Selling them again at once costs money, however far the price went.
        Ok(world, Order(id, sets).Add(true, strike, last, -1));
        Assert.True(world.NetWorthOf(world.PlayerPerson) < worth);
        To(world, 17);
        Check(world);
    }

    [Fact]
    public void Splits_change_options_with_the_shares()
    {
        GameWorld world = World();
        int listing = At(world, Share);
        OptionSeries series = Trade(world, Share, true, 60, 1, 2);
        Money cost = Mine(world).Options[0].Cost, value = world.Broker.OptionValue(Mine(world));
        world.Exchange.Split(listing, 4);
        world.Broker.RecordSplit(listing, 4);
        OptionPosition item = Mine(world).Options.Single();
        Assert.Equal((series.Strike / 4, 8L, cost), (item.Series.Strike, item.Contracts, item.Cost));
        Assert.InRange((double)world.Broker.OptionValue(Mine(world)).Cents / value.Cents, 0.98, 1.02);
        Check(world);
    }

    [Fact]
    public void Shares_that_end_pay_options_out()
    {
        GameWorld world = World(margin: true);
        int listing = At(world, Share);
        long price = Price(world, Share);
        OptionSeries call = Trade(world, Share, true, 60, 1, 1), put = Trade(world, Share, false, 60, 1.1, -1);
        Money cash = world.Broker.Cash(Mine(world));
        long ends = price * 13 / 10;
        world.Broker.PayOutOptions(listing, ends);
        Assert.Empty(Mine(world).Options);
        Assert.Equal(cash + Exchange.Cost(ends - call.Strike, 100), world.Broker.Cash(Mine(world)));
        Assert.Equal(2, Mine(world).OptionHistory.Count(item => item.Act == OptionAct.PaidOut));
        Check(world);
    }

    [Fact]
    public void Options_count_when_the_broker_closes_everything()
    {
        GameWorld world = World(margin: true);
        Trade(world, Share, true, 60, 1, 3);
        Trade(world, Fund, false, 25, 0.97, -2);
        Ok(world, new PlaceOrder(Share, TradeSide.Buy, TradeType.Market, 50, 0, false));
        Assert.False(world.Broker.IsEmpty(Mine(world)));
        Assert.True(world.Broker.CloseEverything(Mine(world)));
        for (int i = 0; i < 100 && !world.Broker.IsEmpty(Mine(world)); i++) world.Tick();
        Assert.True(world.Broker.IsEmpty(Mine(world)));
        Check(world);
    }

    [Fact]
    public void A_saved_game_goes_on_the_same_way()
    {
        var pack = TestPack.Modern;
        var game = new LocalGameService(8, pack, null);
        GameWorld world = game.World;
        world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(500_000)));
        Ok(world, new OpenBrokerage(Money.FromUnits(400_000)));
        Ok(world, new SetMargin(true));
        To(world, 11);
        Trade(world, Share, true, 3, 1, 3);
        Trade(world, Share, false, 25, 0.95, -4);
        Trade(world, Fund, false, 25, 1, 2);
        GameDate last = Day(world, Fund, 60);
        Ok(world, Order(Fund, 2, Money.FromUnits(5), true).Add(true, Strike(world, Fund, last, 1.02), last, 1).Add(true, Strike(world, Fund, last, 1.06), last, -1));
        for (int i = 0; i < 30; i++) world.Tick();
        LocalGameService copy = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), pack);
        for (int i = 0; i < 24 * 40; i++)
        {
            world.Tick();
            copy.World.Tick();
        }
        Assert.Equal(world.StateHash(), copy.World.StateHash());
        Assert.Equal(Mine(world).OptionHistory.Count, Mine(copy.World).OptionHistory.Count);
        Assert.True(Mine(world).OptionHistory.Count >= 4);
        Check(world);
    }

    [Fact]
    public void Shares_in_a_craze_are_dear_to_borrow_until_nobody_lends_them()
    {
        GameWorld world = World(margin: true);
        Company? hot = null;
        Fix highest = Fix.Zero;
        bool gone = false;
        for (int day = 0; day < 900 && !(gone && highest > Fix.One); day++)
        {
            To(world, 11);
            foreach (Company company in world.Companies.Companies)
            {
                if (!company.IsHot || company.State != CompanyState.Listed) continue;
                hot = company;
                highest = Fix.Max(highest, world.Broker.BorrowFee(company.Listing));
                gone |= world.Broker.SharesToBorrow(company.Listing) == 0;
            }
        }
        Assert.NotNull(hot);
        Assert.True(highest > Fix.One, "The highest fee was " + highest);
    }

    /// <summary>Months of careless trading in everything that has options, through splits, takeovers, crazes and failures.</summary>
    [Theory]
    [InlineData(11, false)]
    [InlineData(12, true)]
    public void Careless_trading_never_loses_track_of_money_or_shares(int seed, bool margin)
    {
        var game = new LocalGameService((ulong)seed, TestPack.Modern, new RunRules { StartingCash = Money.FromUnits(6_000_000) });
        GameWorld world = game.World;
        Ok(world, new OpenBrokerage(Money.FromUnits(3_000_000)));
        if (margin) Ok(world, new SetMargin(true));
        Rng choices = Rng.ForStream((ulong)seed, "careless");
        var acts = new Dictionary<OptionAct, int>();
        int accepted = 0, seen = 0;
        GameDate end = world.Today.AddDays(500);
        while (world.Today < end)
        {
            game.Step();
            if (world.PlayerBroker == null) break;
            if (world.Hour is < 9 or > 16 || choices.NextBelow(3) != 0) continue;
            int listing = (int)choices.NextBelow(world.Exchange.Listings.Count);
            foreach (Company company in world.Companies.Companies) if (company.IsHot && choices.NextBelow(4) == 0) listing = company.Listing;
            if (Mine(world).Options.Count > 0 && choices.NextBelow(3) == 0)
            {
                OptionPosition item = Mine(world).Options[(int)choices.NextBelow(Mine(world).Options.Count)];
                string held = world.IdOf(item.Series.Listing);
                bool uses = item.Contracts > 0 && choices.NextBelow(3) == 0;
                if (Do(world, uses ? new UseOptions(held, item.Series.Call, item.Series.Strike, item.Series.LastDay, 1 + choices.NextBelow(item.Contracts))
                    : Order(held, 1 + choices.NextBelow(Math.Abs(item.Contracts))).Add(item.Series.Call, item.Series.Strike, item.Series.LastDay, -Math.Sign(item.Contracts))).Accepted) accepted++;
                continue;
            }
            if (world.NoOptionsBecause(listing).Length > 0) continue;
            string id = world.IdOf(listing);
            List<GameDate> days = world.OptionDays(listing);
            GameDate last = days[(int)choices.NextBelow(choices.NextBelow(2) == 0 ? 2 : days.Count)];
            List<long> strikes = world.OptionStrikes(listing, last);
            Money? limit = choices.NextBelow(4) == 0 ? Money.FromUnits(choices.NextBelow(2_000) - 700) : null;
            TradeOptions order = Order(id, 1 + choices.NextBelow(30), limit, choices.NextBelow(2) == 0);
            for (long parts = 1 + choices.NextBelow(6) / 3 * choices.NextBelow(4); parts > 0; parts--)
                order.Add(choices.NextBelow(2) == 0, strikes[(int)choices.NextBelow(strikes.Count)], last, (choices.NextBelow(2) == 0 ? -1 : 1) * (1 + choices.NextBelow(2)));
            if (Do(world, order).Accepted) accepted++;
            if (choices.NextBelow(20) == 0) Do(world, new PlaceOrder(id, choices.NextBelow(2) == 0 ? TradeSide.Buy : TradeSide.Sell, TradeType.Market, 100 * (1 + choices.NextBelow(5)), 0, false));
            if (choices.NextBelow(50) != 0) continue;
            Check(world);
            Assert.True(world.NetWorthOf(world.PlayerPerson).Cents < 6_000_000_00L * 5);
            if (accepted < 60 * (seen + 1)) continue;

            // Opening a saved game gives exactly the same world.
            LocalGameService copy = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern);
            Assert.Equal(world.StateHash(), copy.World.StateHash());
            for (int i = 0; i < 24; i++)
            {
                world.Tick();
                copy.World.Tick();
            }
            Assert.Equal(world.StateHash(), copy.World.StateHash());
            seen++;
        }
        foreach (OptionRecord record in Mine(world).OptionHistory) acts[record.Act] = acts.GetValueOrDefault(record.Act) + 1;
        Check(world);
        Assert.True(accepted > 150 && seen >= 2 && acts.Count >= 4, accepted + " trades, " + seen + " saves, " + string.Join(", ", acts));
    }
}
