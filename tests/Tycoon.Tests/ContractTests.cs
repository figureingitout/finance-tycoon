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
        Assert.Equal(44, _world.Contracts.Contracts.Count);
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
        Assert.True(Trade(TradeSide.Buy, "florin", 100).Accepted);
        Assert.True(Trade(TradeSide.Short, "gold_future_1", 5).Accepted);
        Assert.Equal((100L, -5L), (Held("florin"), Held("gold_future_1")));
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
        foreach (string id in new[] { "florin", "gold_future_1" })
        {
            ContractPosition item = Broker.ContractOf(Mine, At(id))!;
            made += Broker.ValueOf(At(id), Held(id)) - item.Entry + item.Interest;
        }
        Assert.Equal(before + made, Broker.Equity(Mine));
        Assert.True(Broker.ContractOf(Mine, At("florin"))!.Interest < Money.Zero, "The florin pays less than money at home.");
        RunTo(11);
        Assert.True(Trade(TradeSide.Sell, "florin", 100).Accepted);
        Assert.True(Trade(TradeSide.Cover, "gold_future_1", 5).Accepted);
        Assert.Empty(Mine.Contracts);
        Assert.Equal(Broker.Cash(Mine), Broker.Equity(Mine));
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void Nobody_can_trade_more_than_the_deposit_allows_or_hold_too_much_of_one()
    {
        Fund(10_000);
        Money power = Broker.BuyingPower(Mine, At("mirra"));
        Near(10_000 / 0.15m, power.Cents / 100m, 5);
        long full = Broker.ValueOf(At("mirra"), 1).Cents;
        Assert.Contains("buying power", Trade(TradeSide.Buy, "mirra", power.Cents / full + 1).Message);
        Assert.True(Trade(TradeSide.Buy, "mirra", power.Cents * 95 / 100 / full).Accepted);
        Assert.Equal(CommandCode.NotAvailable, Trade(TradeSide.Short, "mirra", 1).Code);
        Assert.False(Trade(TradeSide.Buy, "florin", 200).Accepted);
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
        foreach ((string id, TradeSide side, int count) in new[] { ("mirra", TradeSide.Buy, 50), ("crude_oil_future_1", TradeSide.Short, 10) })
        {
            int listing = At(id);
            long price = _world.Exchange.Listings[listing].Terms!.Mark, size = _world.Exchange.Listings[listing].Terms!.Size;
            TradePreview view = ContractReader.Preview(_world, id, side, count, price)!;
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
        TradePreview plain = ContractReader.Preview(_world, share, TradeSide.Buy, 1, last)!;
        Assert.False(plain.IsLeveraged);
        TradePreview borrowed = ContractReader.Preview(_world, share, TradeSide.Buy, 350_000_000 / last, last)!;
        Assert.True(borrowed.IsLeveraged);
        Near(last * (1 - 20 / 35m) / 0.75m, borrowed.CallPrice, last * 0.02m);
        await Task.CompletedTask;
    }

    [Fact]
    public void Losses_lead_to_a_call_and_then_to_forced_sales_and_what_is_missing_becomes_a_debt()
    {
        Fund(20_000);
        long most = Broker.BuyingPower(Mine, At("mirra")).Cents * 95 / 100 / Broker.ValueOf(At("mirra"), 1).Cents;
        Assert.True(Trade(TradeSide.Buy, "mirra", most).Accepted);
        var seen = new HashSet<MarginState>();
        bool forced = false;
        for (int hour = 0; hour < 24 * 365 * 3 && !forced; hour++)
        {
            long before = Held("mirra");
            _world.Tick();
            seen.Add(Mine.State);
            forced = Held("mirra") < before;
            if (Mine.State == MarginState.Fine && _world.IsStockMarketOpen && _world.Hour == 12)
            {
                // Always as much as the broker allows, so that some fall comes too soon.
                long more = Broker.BuyingPower(Mine, At("mirra")).Cents * 95 / 100 / Broker.ValueOf(At("mirra"), 1).Cents;
                if (more > 0) Trade(TradeSide.Buy, "mirra", more);
            }
        }
        Assert.True(forced);
        Assert.Contains(MarginState.Called, seen);
        Assert.Equal(Money.Zero, _world.LedgerSum());
        Assert.True(Broker.Backing(Mine) >= Broker.MustBack(Mine));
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
        foreach (string id in new[] { "ryn", "grain_future_2", "base_rate_future_3" }) Assert.True((await game.SubmitAsync(new PlaceOrder(id, TradeSide.Buy, TradeType.Market, 2, 0, false))).Accepted);
        LocalGameService copy = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern);
        Assert.Equal(world.StateHash(), copy.World.StateHash());
        for (int hour = 0; hour < 24 * 100; hour++)
        {
            game.Step();
            copy.Step();
        }
        Assert.Equal(world.StateHash(), copy.World.StateHash());
        Assert.Equal(8, (await copy.GetCountriesAsync()).Count);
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
        Says(new TestPack().Replace("contracts.json", "\"country\": \"merovane\"", "\"country\": \"nowhere\""), "is not one of the countries");
        Says(new TestPack().Replace("contracts.json", "\"good\": \"crude_oil\"", "\"good\": \"moon_dust\""), "is not one of the goods");
        static void Says(TestPack files, string word) => Assert.Contains(word, Assert.ThrowsAny<Exception>(() => EraPack.Load(files)).Message);
    }
}
