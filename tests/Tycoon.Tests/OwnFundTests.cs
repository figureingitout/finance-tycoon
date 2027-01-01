using System;
using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>A hedge fund that the player starts and runs.</summary>
public sealed class OwnFundTests
{
    private const int F = GameWorld.FundNumber;
    private readonly GameWorld _world = new(5, TestPack.Modern.Settings, new RunRules { Surprises = false, StartingCash = Money.FromUnits(40_000_000) });

    private static OwnFundSettings Rules => TestPack.Modern.Settings.Investors!.Own;
    private Money Cash => _world.GetAccount(_world.PlayerCash).Balance;
    private OwnFund Fund => _world.FundOf(_world.Player)!;
    private BrokerAccount Account => _world.Broker.AccountOf(Fund.Actor)!;

    private CommandResult Do(Command command) => _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command);

    private string Ok(Command command)
    {
        CommandResult result = Do(command);
        Assert.True(result.Accepted, command.Kind + ": " + result.Message);
        Assert.Equal(Money.Zero, _world.LedgerSum());
        return result.Message;
    }

    private string No(Command command)
    {
        Money cash = Cash;
        CommandResult result = Do(command);
        Assert.False(result.Accepted, command.Kind);
        Assert.EndsWith(".", result.Message);
        Assert.Equal(cash, Cash);
        return result.Message;
    }

    private static Money Dollars(long amount) => Money.FromUnits(amount);

    private void Begin(long amount = 10_000_000)
    {
        Ok(new StartFund("Quillfeather Capital", Dollars(amount)));
        Noon();
    }

    /// <summary>To noon of a workday, when most people trade.</summary>
    private void Noon()
    {
        do _world.Tick(); while (_world.Hour != 12 || _world.Today.IsWeekend);
    }

    private void Pass(int days)
    {
        for (int i = 0; i < days * 24; i++) _world.Tick();
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    private void Months(int count)
    {
        for (int i = 0; i < count; i++)
        {
            int month = _world.Today.Month;
            while (_world.Today.Month == month) _world.Tick();
        }
        _world.Tick();
    }

    /// <summary>As if its shares had done well: money from nowhere that belongs to everyone in the fund.</summary>
    private void Gains(Money amount) => Assert.Equal(TransferOutcome.Done, _world.Books.Transfer(_world.MoneyIssuer, Fund.Account, amount));
    private void Loses(Money amount) => Assert.Equal(TransferOutcome.Done, _world.Books.Transfer(Fund.Account, _world.MoneyIssuer, amount));

    [Fact]
    public void Only_someone_with_money_can_start_one_and_only_one()
    {
        Money cash = Cash;
        Assert.Contains("$250,000.00", No(new StartFund("Quillfeather Capital", Dollars(100_000))));
        Assert.Contains("name", No(new StartFund("Thornmantle Capital", Dollars(300_000))));
        Assert.Contains("name", No(new StartFund(" x", Dollars(300_000))));
        Assert.Contains("lawyers", No(new StartFund("Quillfeather Capital", cash)));
        Assert.Equal("You do not have a hedge fund.", No(new CloseFund()));
        Money before = _world.NetWorthOf(_world.PlayerPerson), setup = _world.FundSetup;
        Ok(new StartFund("Quillfeather Capital", Dollars(5_000_000)));
        Assert.Equal(cash - Dollars(5_000_000) - setup, Cash);
        Assert.Equal(before - setup, _world.NetWorthOf(_world.PlayerPerson));
        Assert.Equal("You already have a hedge fund.", No(new StartFund("Another One", Dollars(300_000))));

        var poor = new GameWorld(5, TestPack.Modern.Settings, new RunRules { StartingCash = Dollars(600_000) });
        Assert.Contains("net worth of $1 million", poor.WhyNoFund(poor.PlayerPerson));
    }

    [Fact]
    public void It_trades_like_the_player_and_may_sell_short()
    {
        Begin();
        Ok(new PlaceOrder("peach", TradeSide.Buy, TradeType.Market, 1_000, 0, false, F));
        int peach = _world.FindListing("peach"), other = _world.FindListing("orinoco");
        Assert.Equal(1_000, _world.Broker.SharesOf(Account, peach));
        Assert.Null(_world.PlayerBroker);
        Ok(new PlaceOrder("orinoco", TradeSide.Short, TradeType.Market, 500, 0, false, F));
        Assert.Equal(-500, _world.Broker.SharesOf(Account, other));
        Assert.Contains("buying power", No(new PlaceOrder("peach", TradeSide.Buy, TradeType.Market, 5_000_000, 0, false, F)));

        // What it holds counts for the player when it comes to running a company.
        Assert.True(_world.PartOf(_world.Player, _world.Companies.Find("peach")!) > Fix.Zero);
        Ok(new PlaceOrder("peach", TradeSide.Buy, TradeType.Limit, 100, _world.Exchange.Listings[peach].Last / 2 / 100 * 100, true, F));
        Ok(new CancelOrder(Account.Orders[0].Number, F));
        Assert.Empty(Account.Orders);

        SaveFile save = SaveFile.FromBytes(SaveFile.Create(new SaveHeader { RunId = "t", EraId = "modern", EraName = "Modern", GameDate = _world.Today }, _world, new RunRecord(), false).ToBytes());
        GameWorld later = save.Restore(TestPack.Modern);
        Assert.Equal(_world.StateHash(), later.StateHash());
        Assert.Equal(_world.WorthOf(Fund), later.WorthOf(later.FundOf(later.Player)!));
    }

    [Fact]
    public void Money_goes_in_and_out_without_changing_what_a_dollar_became()
    {
        Begin();
        Gains(Dollars(5_000_000));
        Assert.Equal(Dollars(15_000_000), _world.StakeIn(Fund));
        Ok(new MoveFundMoney(Dollars(3_000_000), true));
        Assert.Equal(Dollars(18_000_000), _world.StakeIn(Fund));
        Assert.Equal(12_000_000_00, Fund.Units);
        Ok(new MoveFundMoney(Dollars(6_000_000), false));
        Assert.Equal(Dollars(12_000_000), _world.StakeIn(Fund));
        Assert.Contains("Your part is", No(new MoveFundMoney(Dollars(13_000_000), false)));
        No(new MoveFundMoney(Money.Zero, true));
        No(new MoveFundMoney(Cash + Dollars(1), true));
    }

    [Fact]
    public void Clients_come_after_good_months_pay_fees_and_leave_after_a_fall()
    {
        Begin();
        Assert.Contains("Nobody new", Ok(new SetFundClients(false)));
        Gains(Dollars(3_000_000));
        Months(5);
        Assert.Equal(Money.Zero, _world.ClientsMoney(Fund));
        Ok(new SetFundClients(true));
        Months(1);
        Money first = _world.ClientsMoney(Fund);
        Assert.InRange(first.Cents, Dollars(100_000).Cents, Dollars(1_200_000).Cents);
        Assert.InRange(first.Cents - Fund.Came.Cents, -1, 1); // Units are whole, which can make a cent of difference.
        Months(1);
        Assert.True(Fund.Fees > Money.Zero && Fund.Costs > Fund.Fees);
        Assert.Contains("Leave at least $250,000.00", No(new MoveFundMoney(_world.StakeIn(Fund), false)));

        // The cut comes on New Year's Day and only for what is above the best there was.
        while (_world.Today.Month != 1) Months(1);
        Money cut = Fund.Cuts;
        Assert.True(cut > Money.Zero);
        Assert.True(Fund.Best > Fix.Ratio(125, 100), Fund.Best.ToString());
        Money there = _world.ClientsMoney(Fund);
        Assert.True(there > first);

        Loses(_world.WorthOf(Fund) * Fix.Ratio(40, 100));
        Months(1);
        Assert.True(Fund.Went > Money.Zero);
        Assert.Equal(Money.Zero, Fund.Asked); // All of it is cash, so they get it at once.
        for (int i = 0; i < 12; i++) Months(1);
        Assert.Equal(cut, Fund.Cuts);
        Assert.True(_world.ClientsMoney(Fund) < there * Fix.Ratio(1, 3));
    }

    [Fact]
    public void The_broker_sells_when_clients_wait_for_too_long()
    {
        Begin();
        Gains(Dollars(5_000_000));
        Months(8);
        Noon();
        Loses(_world.WorthOf(Fund) * Fix.Ratio(35, 100));

        // Half as much again as it has, so nothing is free.
        int peach = _world.FindListing("peach");
        Ok(new PlaceOrder("peach", TradeSide.Buy, TradeType.Market, Exchange.Affordable(_world.WorthOf(Fund) * Fix.Ratio(3, 2), _world.Exchange.Listings[peach].Last), 0, false, F));
        Assert.True(Account.Loan > Money.Zero);

        // Counted in units, because the share may have gone up in the meantime.
        long clients = Fund.Units - Fund.Mine;
        Months(1);
        Assert.True(Fund.Asked > Money.Zero);
        long held = _world.Broker.SharesOf(Account, peach);
        Pass(10);
        Assert.Equal(held, _world.Broker.SharesOf(Account, peach));
        Pass(10);
        Assert.True(_world.Broker.SharesOf(Account, peach) < held);
        Assert.Equal(Money.Zero, Fund.Asked);
        Assert.True(Fund.Units - Fund.Mine < clients);
    }

    [Fact]
    public void Closing_it_pays_everyone_out()
    {
        Begin();
        Gains(Dollars(5_000_000));
        Months(8);
        Noon();
        Ok(new PlaceOrder("peach", TradeSide.Buy, TradeType.Market, 2_000, 0, false, F));
        Money stake = _world.StakeIn(Fund), cash = Cash;
        Assert.True(_world.ClientsMoney(Fund) > Money.Zero);
        Ok(new CloseFund());
        for (int day = 0; day < 10 && _world.FundOf(_world.Player) != null; day++) Pass(1);
        Assert.Null(_world.FundOf(_world.Player));
        Assert.InRange((Cash - cash).Cents, (stake * Fix.Ratio(95, 100)).Cents, (stake * Fix.Ratio(105, 100)).Cents);
        Assert.Contains("ended not long ago", No(new StartFund("Second Try", Dollars(300_000))));
        Pass(366);
        Ok(new StartFund("Second Try", Dollars(300_000)));
    }

    [Fact]
    public void It_can_lose_everything_and_the_founder_owes_nothing()
    {
        Begin(300_000);
        Money cash = Cash;
        Loses(Dollars(300_000));
        Pass(1);
        Assert.Null(_world.FundOf(_world.Player));
        Assert.Contains(_world.TakeEvents(), item => item.Kind == GameEventKind.Personal && item.Message.Contains("lost everything"));
        Assert.True(cash - Cash < Dollars(20_000));
    }

    [Fact]
    public void Its_founder_pays_tax_on_their_own_part_of_the_gains()
    {
        Begin();
        Ok(new PlaceOrder("peach", TradeSide.Buy, TradeType.Market, 2_000, 0, false, F));
        Noon();
        Ok(new PlaceOrder("peach", TradeSide.Sell, TradeType.Market, 2_000, 0, false, F));
        Assert.Equal(Account.GainsTaken, _world.Taxes.FileOf(_world.Player).Year.ShortGains);
    }
}
