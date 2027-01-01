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
        Ok(new PlaceOrder(Etf.Settings.Id, TradeSide.Buy, TradeType.Market, 10_000, 0, false));
        Ok(new PlaceOrder(Etf.Settings.Id, TradeSide.Sell, TradeType.Market, 50_000, 0, false));
        Months(14);
        foreach (string line in new[] { Etf.Settings.Name, Etf.Value.ToString(), Book.Last.ToString(), _world.Assets.OthersIn(Etf).ToString(), _world.Assets.PlayersIn(Etf).ToString(), House.Fees.ToString(), House.Costs.ToString(), _world.YearOf(Etf).ToString(), _world.PullOf(Etf).ToString() }) Console.WriteLine(line);
    }
}
