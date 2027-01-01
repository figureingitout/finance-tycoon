using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>An asset manager that the player starts, and the ETFs it takes public.</summary>
public sealed class EtfTests
{
    private readonly GameWorld _world = new(5, TestPack.Modern.Settings, new RunRules { Surprises = false, StartingCash = Money.FromUnits(400_000_000) });

    private static MakerRules Rules => TestPack.Modern.Settings.Assets!.Makers!;
    private Money Cash => _world.GetAccount(_world.PlayerCash).Balance;
    private AssetManager House => _world.ManagerOf(_world.Player)!;
    private Fund Etf => _world.EtfsOf(House)[0];
    private Listing Book => _world.Exchange.Listings[Etf.Listing];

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
    private long At(string id) => _world.FindListing(id);
    private LaunchEtf New(string ticker = "QUIL", long seed = 5_000_000, MixWay way = MixWay.Equal, Fix? fee = null, params string[] inside) =>
        new("Quillfeather " + ticker + " ETF", ticker, fee ?? Fix.Ratio(5, 1000), way, (inside.Length == 0 ? new[] { "peach", "orinoco", "gold_fund" } : inside).Select(At), null, Dollars(seed));

    private void Begin(LaunchEtf? etf = null)
    {
        if (!_world.PlayerPerson.HasBrokerage) Ok(new OpenBrokerage(Dollars(1_000_000)));
        Ok(new StartManager("Quillfeather Asset Management"));
        Ok(etf ?? New());
    }

    /// <summary>To noon of a workday, when most people trade.</summary>
    private void Noon()
    {
        do _world.Tick(); while (_world.Hour != 12 || _world.Today.IsWeekend);
    }

    private void Months(int count)
    {
        for (int i = 0; i < count; i++)
        {
            int month = _world.Today.Month;
            while (_world.Today.Month == month) _world.Tick();
        }
        _world.Tick();
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void Going_public()
    {
        string gold = _world.Assets.Funds.First(fund => fund.Settings.Kind == FundKind.Gold).Settings.Id;
        Ok(new OpenBrokerage(Dollars(1_000_000)));
        Money before = _world.NetWorthOf(_world.PlayerPerson);
        Ok(new StartManager("Quillfeather Asset Management"));
        Assert.Equal(before - _world.ManagerSetup, _world.NetWorthOf(_world.PlayerPerson));
        Ok(New(inside: new[] { "peach", "orinoco", gold }));
        Money after = _world.NetWorthOf(_world.PlayerPerson);
        Money lost = before - after - _world.ManagerSetup - _world.LaunchCost;
        Assert.True(lost > Money.Zero && lost < Dollars(50_000), lost.ToString());
        Assert.Equal(HaltKind.NotOpenYet, Book.Halted);
        Noon();
        Assert.False(Book.IsHalted);
        Assert.InRange(Book.Last, Etf.Value * 99 / 100, Etf.Value * 101 / 100);
        Assert.True(Book.VolumeToday > 0);
        long had = Mine;
        Ok(new PlaceOrder(Etf.Settings.Id, TradeSide.Buy, TradeType.Market, 10_000, 0, false));
        Assert.Equal(had + 10_000, Mine);
        Ok(new PlaceOrder(Etf.Settings.Id, TradeSide.Sell, TradeType.Market, 50_000, 0, false));
        Assert.Equal(had - 40_000, Mine);

        // The fees of a month come in on the first of the next one, and staff is paid from them.
        Months(4);
        Assert.True(_world.Assets.OthersIn(Etf) > Dollars(1_000_000), _world.Assets.OthersIn(Etf).ToString());
        Assert.Equal(House.Fees, Etf.Made!.Fees);
        Assert.Equal(House.Fees.Cents, House.MonthlyFees.Sum());
        Assert.Equal(House.Costs.Cents, House.MonthlyCosts.Sum());
        Assert.InRange((double)House.MonthlyFees[^1] / (_world.Assets.WorthOf(Etf) * Etf.Settings.Fee).Cents * 12, 0.7, 1.2);
        Assert.True(House.Costs >= (Rules.Staff + Rules.StaffEach) * Fix.FromInt(4));
        Money later = LaterWorth();
        Assert.Equal(_world.NetWorthOf(_world.PlayerPerson), later);
    }

    private long Mine => _world.Broker.SharesOf(_world.PlayerBroker!, Etf.Listing);

    /// <summary>What the player is worth in the same game, saved and opened again. Everything about the ETFs must come through.</summary>
    private Money LaterWorth()
    {
        GameWorld later = Later();
        for (int i = 0; i < 30; i++)
        {
            _world.Tick();
            later.Tick();
        }
        Assert.Equal(_world.StateHash(), later.StateHash());
        return later.NetWorthOf(later.PlayerPerson);
    }

    private GameWorld Later()
    {
        SaveFile save = SaveFile.FromBytes(SaveFile.Create(new SaveHeader { RunId = "t", EraId = "modern", EraName = "Modern", GameDate = _world.Today }, _world, new RunRecord(), false).ToBytes());
        GameWorld later = save.Restore(TestPack.Modern);
        Assert.Equal(_world.StateHash(), later.StateHash());
        return later;
    }

    private void Close()
    {
        do _world.Tick(); while (_world.Hour != 17 || _world.Today.IsWeekend);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void What_cannot_be()
    {
        Assert.Contains("do not have an asset manager", No(New()));
        Assert.Contains("Choose a name", No(new StartManager(" ")));
        Assert.Contains("Choose a name", No(new StartManager("A")));
        Ok(new StartManager("Quillfeather Asset Management"));
        Assert.Contains("already have", No(new StartManager("Another One")));
        No(New());
        Ok(new OpenBrokerage(Dollars(1_000_000)));
        string[] inside = { "peach" };
        Assert.Contains("at least $250,000", No(New(seed: 249_999)));
        Assert.Contains("in the bank", No(New(seed: 398_970_000)));
        Assert.Contains("fee can be from 0%", No(New(fee: Fix.Ratio(21, 1000))));
        Assert.Contains("fee can be from 0%", No(New(fee: Fix.Ratio(-1, 1000))));
        foreach (string ticker in new[] { "", "quil", "QUILLS", "Q1" }) Assert.Contains("1 to 5 capital letters", No(New(ticker)));
        Assert.Contains("already taken", No(New(_world.Companies.Find("peach")!.Settings.Ticker)));
        Assert.Contains("already taken", No(New(_world.Assets.Funds[0].Settings.Ticker)));
        Assert.Contains("already has that name", No(new LaunchEtf(_world.Assets.Funds[0].Settings.Name, "QUIL", Fix.Zero, MixWay.Equal, inside.Select(At), null, Dollars(300_000))));
        LaunchEtf Of(MixWay way, long[] listings, params long[] parts) => new("Quillfeather", "QUIL", Fix.Zero, way, listings, parts, Dollars(300_000));
        long peach = At("peach"), gold = At("gold_fund");
        Assert.Contains("at least one", No(Of(MixWay.Equal, Array.Empty<long>())));
        Assert.Contains("twice", No(Of(MixWay.Equal, new[] { peach, peach })));
        Assert.Contains("at most 50", No(Of(MixWay.Equal, _world.Companies.Companies.Take(51).Select(c => (long)c.Listing).ToArray())));
        foreach (string id in new[] { "whole_market_fund", "big_30_double", "peach_bond" }) Assert.Contains("Only shares, gold funds and bond funds", No(Of(MixWay.Equal, new[] { At(id) })));
        foreach (long odd in new[] { -1, -7, long.MaxValue, 1_000_000 }) No(Of(MixWay.Equal, new[] { odd }));
        Assert.Contains("how much of each", No(Of(MixWay.Own, new[] { peach, gold }, 10_000)));
        Assert.Contains("above 0%", No(Of(MixWay.Own, new[] { peach, gold }, 10_000, 0)));
        Assert.Contains("add up to 90%", No(Of(MixWay.Own, new[] { peach, gold }, 5_000, 4_000)));
        Assert.Contains("how the money is shared out", No(Of((MixWay)9, new[] { peach })));
        Assert.Empty(_world.Assets.Made);

        Ok(New());
        Assert.Contains("already has that name", No(New()));
        Assert.Contains("already taken", No(new LaunchEtf("Another Name", "QUIL", Fix.Zero, MixWay.Equal, inside.Select(At), null, Dollars(300_000))));
        Assert.Contains("not one of your ETFs", No(new CloseEtf("gold_fund")));
        Assert.Contains("not one of your ETFs", No(new SetEtfFee("etf_9", Fix.Zero)));

        // Nobody can trade it before its first opening bell, and its maker may never bet against it.
        No(new PlaceOrder(Etf.Settings.Id, TradeSide.Buy, TradeType.Market, 100, 0, false));
        Noon();
        Ok(new SetMargin(true));
        Ok(new PlaceOrder(Etf.Settings.Id, TradeSide.Sell, TradeType.Market, Mine, 0, false));
        Assert.Contains("bet against", No(new PlaceOrder(Etf.Settings.Id, TradeSide.Short, TradeType.Market, 100, 0, false)));
        Ok(new StartFund("Silver Lantern", Dollars(20_000_000)));
        Assert.Contains("fee to you", No(new PlaceOrder(Etf.Settings.Id, TradeSide.Buy, TradeType.Market, 100, 0, false, GameWorld.FundNumber)));
    }

    [Fact]
    public void What_is_inside_follows_the_plan()
    {
        long peach = At("peach"), gold = At("gold_fund"), bonds = At("government_bond_fund");
        Ok(new OpenBrokerage(Dollars(1_000_000)));
        Ok(new StartManager("Quillfeather Asset Management"));
        Ok(new LaunchEtf("Quillfeather Mix", "QUIL", Fix.Zero, MixWay.Own, new[] { peach, gold, bonds }, new long[] { 5_000, 3_000, 2_000 }, Dollars(2_000_000)));
        double[] Parts() => Enumerable.Range(0, Etf.Members.Count).Select(i => (double)_world.Assets.PartOf(Etf, i).ToDecimal()).ToArray();
        void Are(params double[] parts)
        {
            Assert.Equal(parts.Length, Etf.Members.Count);
            Assert.All(Parts().Zip(parts), pair => Assert.InRange(pair.First, pair.Second - 0.02, pair.Second + 0.02));
        }

        Are(0.5, 0.3, 0.2);
        Noon();
        long value = Etf.Value;
        Assert.Contains("after the next close", Ok(new ChangeEtf(Etf.Settings.Id, MixWay.Equal, new[] { gold, bonds }, null)));
        Are(0.5, 0.3, 0.2);
        Later();
        Close();
        Are(0.5, 0.5);
        Assert.Null(Etf.Made!.Next);
        Assert.InRange(Etf.Value, value * 97 / 100, value * 103 / 100);
        Assert.Contains("stays as it is", Ok(new ChangeEtf(Etf.Settings.Id, MixWay.Equal, new[] { gold, bonds }, null)));

        // By size: gold and bonds get an equal part, and the companies share the rest.
        long orinoco = At("orinoco");
        Ok(new ChangeEtf(Etf.Settings.Id, MixWay.BySize, new[] { gold, peach, orinoco }, null));
        Close();
        double size(long listing) => (double)Exchange.Cost(_world.Exchange.Listings[(int)listing].Last, _world.Exchange.Listings[(int)listing].Shares).Cents;
        double whole = size(peach) + size(orinoco);
        Are(1 / 3.0, size(peach) / whole * 2 / 3, size(orinoco) / whole * 2 / 3);
    }

    [Fact]
    public void Buyers_like_low_fees()
    {
        Begin(New("CHEAP", fee: Fix.Zero));
        Ok(New("DEAR", fee: Rules.MostFee));
        Months(8);
        Fund cheap = _world.EtfsOf(House)[0], dear = _world.EtfsOf(House)[1];
        Assert.True(_world.PullOf(cheap) > _world.PullOf(dear));
        Assert.True(_world.Assets.OthersIn(cheap) > _world.Assets.OthersIn(dear) * Fix.FromInt(2), _world.Assets.OthersIn(cheap) + " and " + _world.Assets.OthersIn(dear));
        Assert.Equal(Money.Zero, cheap.Made!.Fees);
        Assert.True(dear.Made!.Fees > Money.Zero);

        // The same shares inside, so the difference is the fee.
        Assert.InRange((double)cheap.Made.Track.Grown.Raw / dear.Made.Track.Grown.Raw, 1.005, 1.03);
        Ok(new SetEtfFee(dear.Settings.Id, Fix.Zero));
        Assert.Equal(Fix.Zero, dear.Settings.Fee);
    }

    [Fact]
    public void Tiny_companies_cannot_take_all_the_money()
    {
        Company tiny = _world.Companies.Companies.Where(c => c.State == CompanyState.Listed && _world.Assets.MayHold(c.Listing)).MinBy(c => Exchange.Cost(_world.Exchange.Listings[c.Listing].Last, c.Shares).Cents)!;
        Begin(new LaunchEtf("Quillfeather Tiny", "QUIL", Fix.Zero, MixWay.Equal, new long[] { tiny.Listing }, null, Dollars(300_000_000)));
        Money most = Exchange.Cost(_world.Exchange.Listings[tiny.Listing].Last, _world.Exchange.Listings[tiny.Listing].Shares) * Rules.MostOfCompany;
        Assert.InRange(_world.Assets.SharesIn(Etf, tiny.Listing), 1, _world.Exchange.Listings[tiny.Listing].Shares / 20);
        Assert.True(most < Dollars(300_000_000) && Etf.Made!.Idle > Fix.Ratio(1, 2) && Etf.Members.Contains(Fund.Cash));
        Noon();

        // What lies idle is no reason for anybody to come.
        Close();
        Close();
        Assert.True(_world.Assets.OthersIn(Etf) < Dollars(1_000_000));
        Assert.Equal(Money.Zero, _world.MonthAhead(Etf));
    }

    [Fact]
    public void An_end_pays_everyone_out()
    {
        Begin();
        Months(2);
        Noon();
        Money worth = _world.NetWorthOf(_world.PlayerPerson), others = _world.Assets.OthersIn(Etf);
        Assert.True(others > Money.Zero);
        Fund etf = Etf;
        Assert.Contains("after the next close", Ok(new CloseEtf(etf.Settings.Id)));
        Assert.Contains("is closing", No(new SetEtfFee(etf.Settings.Id, Fix.Zero)));
        Later();
        Close();
        Assert.True(etf.Made!.IsOver && !etf.IsListed);
        Assert.Empty(_world.EtfsOf(House));
        Assert.Equal(0, _world.Broker.SharesOf(_world.PlayerBroker!, etf.Listing));
        Assert.InRange((double)_world.NetWorthOf(_world.PlayerPerson).Cents / worth.Cents, 0.99, 1.01);
        No(new PlaceOrder(etf.Settings.Id, TradeSide.Buy, TradeType.Market, 100, 0, false));
        Assert.Equal("Quillfeather QUIL ETF", _world.NameOf(etf.Listing));
        Assert.Contains("already taken", No(New()));
        Ok(New("QUILL"));
        Months(1);
        Later();
    }

    [Fact]
    public void The_business_can_be_sold()
    {
        Begin();
        Months(12);
        Fund etf = Etf;

        // As if it had been popular.
        _world.Exchange.Create(etf.Listing, TraderCrowd.Public, 20_000_000);
        Money price = _world.PriceOf(House), till = _world.TillOf(House), cash = Cash;
        Assert.True(price > Money.Zero, price.ToString());
        long mine = Mine;
        Ok(new SellManager());
        Assert.Null(_world.ManagerOf(_world.Player));
        Assert.Equal(cash + price + till, Cash);
        Assert.Equal(mine, _world.Broker.SharesOf(_world.PlayerBroker!, etf.Listing));
        Assert.Contains("for a year", No(new StartManager("Another One")));
        Money fees = etf.Made!.Fees;
        Months(2);
        Assert.True(etf.IsListed);
        Assert.Equal(fees, etf.Made.Fees);
        Noon();
        Ok(new PlaceOrder(etf.Settings.Id, TradeSide.Sell, TradeType.Market, mine, 0, false));
        Later();
        Months(11);
        Ok(new StartManager("Another One"));
    }

    [Fact]
    public void A_company_that_leaves_the_exchange_leaves_the_ETF()
    {
        Company gone = _world.Companies.Companies.First(c => _world.Companies.IsSmall(c) && _world.Assets.MayHold(c.Listing));
        Begin(new LaunchEtf("Quillfeather Two", "QUIL", Fix.Zero, MixWay.Equal, new[] { gone.Listing, At("gold_fund") }, null, Dollars(300_000)));
        Noon();
        long value = Etf.Value;
        Assert.True(_world.Submit(_world.GameOwner, _world.Actors.LastNumber(_world.GameOwner) + 1, new OwnerAction(OwnerReason.Test, new DecideCompany(gone.Settings.Id, CompanyStep.Delist))).Accepted);
        for (int day = 0; day < 60 && gone.State != CompanyState.Bought; day++) Close();
        Assert.Equal(CompanyState.Bought, gone.State);
        Assert.False(Etf.Members.Contains(gone.Listing) || Etf.Made!.Mix.Listings.Contains(gone.Listing));
        Assert.InRange(Etf.Value, value * 7 / 10, value * 13 / 10);
        Later();
        Months(3);
        Close();
        Assert.True(Etf.Members.SequenceEqual(new[] { At("gold_fund") }), string.Join(" ", Etf.Members) + " / " + string.Join(" ", Etf.Amounts) + " / " + string.Join(" ", Etf.Made.Mix.Listings) + " / " + Etf.Made.Idle + " " + _world.Today.Words);
    }

    [Fact]
    public void A_bankrupt_company_leaves_the_ETF_at_once()
    {
        Company gone = _world.Companies.Companies.First(c => _world.Companies.IsSmall(c) && _world.Assets.MayHold(c.Listing) && c.Debt > Money.Zero);
        Begin(new LaunchEtf("Quillfeather Two", "QUIL", Fix.Zero, MixWay.Equal, new[] { gone.Listing, At("gold_fund") }, null, Dollars(300_000)));
        Noon();
        _world.TakeEvents();
        Assert.True(_world.Submit(_world.GameOwner, _world.Actors.LastNumber(_world.GameOwner) + 1, new OwnerAction(OwnerReason.Test, new DecideCompany(gone.Settings.Id, CompanyStep.Close))).Accepted);
        for (int day = 0; day < 3 && !gone.InCourt && gone.State == CompanyState.Listed; day++) Close();
        Assert.DoesNotContain(gone.Listing, Etf.Members);
        _world.Tick();
        Assert.Contains(gone.Settings.Name + " is bankrupt, so it is no longer in Quillfeather Two.", string.Join(" / ", _world.TakeEvents().Select(item => item.Message)));
        Months(3);
        Close();
        Assert.True(Etf.Members.SequenceEqual(new[] { At("gold_fund") }));
    }

    [Fact]
    public void Bankruptcy_takes_the_business()
    {
        Begin(New(seed: 300_000));
        Months(1);
        Ok(new MoveManagerMoney(Dollars(5_000), true));
        Ok(new TransferMoney(_world.PlayerCash, _world.GovernmentCash, Cash));
        _world.PlayerPerson.Overdue.Add(new() { Number = 9_000, Name = "Old bill", Owed = Dollars(20_000_000), Since = _world.Today });
        Ok(new FileBankruptcy());
        Assert.Null(_world.ManagerOf(_world.Player));
        for (int day = 0; day < 10 && _world.PlayerPerson.Credit.Filing; day++) Close();
        Assert.False(_world.PlayerPerson.Credit.Filing);
        Assert.Equal(_world.Life.ProtectedCash, Cash);
    }
}
