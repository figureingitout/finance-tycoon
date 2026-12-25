using System.Collections.Generic;
using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Macro;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public class WorldTests
{
    private readonly GameWorld _world = TestPack.NewWorld();

    private Money Cash => _world.GetAccount(_world.PlayerCash).Balance;

    [Fact]
    public void A_new_game_starts_with_the_pack_cash_and_a_balanced_ledger()
    {
        Assert.Equal(Money.FromUnits(400), Cash);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Theory]
    [InlineData(40_001, CommandCode.NotEnoughMoney, "Needs $0.01 more.")]
    [InlineData(0, CommandCode.InvalidAmount, "Enter an amount above $0.00.")]
    [InlineData(-500, CommandCode.InvalidAmount, "Enter an amount above $0.00.")]
    [InlineData(long.MinValue, CommandCode.InvalidAmount, "Enter an amount above $0.00.")]
    public void A_refused_transfer_changes_no_balance(long cents, CommandCode code, string message)
    {
        CommandResult result = _world.Submit(_world.Player, 1, new TransferMoney(_world.PlayerCash, _world.MoneyIssuer, Money.FromCents(cents)));
        Assert.Equal((code, message), (result.Code, result.Message));
        Assert.Equal(Money.FromUnits(400), Cash);
    }

    [Fact]
    public void Nobody_can_spend_from_an_account_they_do_not_own()
    {
        var theft = new TransferMoney(_world.MoneyIssuer, _world.PlayerCash, Money.FromUnits(1_000_000));
        Assert.Equal(CommandCode.NotYourAccount, _world.Submit(_world.Player, 1, theft).Code);
        var missing = new TransferMoney(_world.PlayerCash, new AccountId(9_999), Money.FromUnits(1));
        Assert.Equal(CommandCode.UnknownAccount, _world.Submit(_world.Player, 2, missing).Code);
        var toSelf = new TransferMoney(_world.PlayerCash, _world.PlayerCash, Money.FromUnits(1));
        Assert.Equal(CommandCode.SameAccount, _world.Submit(_world.Player, 3, toSelf).Code);
        Assert.Equal(Money.FromUnits(400), Cash);
    }

    [Fact]
    public void Issuing_money_can_never_overflow_a_balance()
    {
        var huge = new TransferMoney(_world.MoneyIssuer, _world.PlayerCash, Money.FromCents(long.MaxValue));
        Assert.Equal(CommandCode.OutOfRange, _world.Submit(_world.CentralBank, 1, huge).Code);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void Players_cannot_use_central_bank_powers()
    {
        Fix before = _world.Macro.BaseRate;
        Command[] powers = { new SetBaseRate(Fix.Zero), new SetRatePolicy(false), new TriggerMacroShock(MacroShockKind.Demand, Fix.Ratio(-1, 10)) };
        for (int i = 0; i < powers.Length; i++)
            Assert.Equal(CommandCode.NotAllowed, _world.Submit(_world.Player, i + 1, powers[i]).Code);
        Assert.Equal(before, _world.Macro.BaseRate);
        Assert.True(_world.Macro.AutomaticPolicy);
    }

    [Fact]
    public void A_repeated_command_applies_once()
    {
        var pay = new TransferMoney(_world.PlayerCash, _world.MoneyIssuer, Money.FromUnits(100));
        Assert.True(_world.Submit(_world.Player, 1, pay).Accepted);
        ulong after = _world.StateHash();
        Assert.Equal(CommandCode.AlreadyHandled, _world.Submit(_world.Player, 1, pay).Code);
        Assert.Equal(CommandCode.AlreadyHandled, _world.Submit(_world.Player, 0, pay).Code);
        Assert.Equal(Money.FromUnits(300), Cash);
        Assert.Equal(after, _world.StateHash());
        Assert.Equal(CommandCode.UnknownActor, _world.Submit(new ActorId(9_999), 1, pay).Code);
    }

    [Fact]
    public void A_rate_set_by_hand_is_announced_and_stays_until_changed()
    {
        Fix rate = Fix.BasisPoints(1_000);
        Assert.True(_world.Submit(_world.CentralBank, 1, new SetBaseRate(rate)).Accepted);
        GameEvent news = Assert.Single(_world.TakeEvents(), e => e.Kind == GameEventKind.MacroNews);
        Assert.Equal((MacroNewsKind.RateDecision, rate), (news.News.Kind, news.News.Actual));
        TestPack.Run(_world, 400);
        Assert.Equal(rate, _world.Macro.BaseRate);
        Assert.Equal(CommandCode.OutOfRange, _world.Submit(_world.CentralBank, 2, new SetBaseRate(Fix.BasisPoints(2_501))).Code);
        Assert.Equal(CommandCode.OutOfRange, _world.Submit(_world.CentralBank, 3, new SetBaseRate(Fix.BasisPoints(-1))).Code);
    }

    [Fact]
    public void The_same_seed_gives_the_same_game_and_another_seed_does_not()
    {
        ulong a = ScriptedRun.Play(9, TestPack.Modern.Settings, 5).StateHash();
        Assert.Equal(a, ScriptedRun.Play(9, TestPack.Modern.Settings, 5).StateHash());
        Assert.NotEqual(a, ScriptedRun.Play(10, TestPack.Modern.Settings, 5).StateHash());
    }

    [Fact]
    public void A_drift_report_names_the_first_day_and_module_that_differ()
    {
        GameWorld a = TestPack.NewWorld(3), b = TestPack.NewWorld(3);
        DriftLog left = new(), right = new();
        for (int i = 0; i < 40 * 24; i++)
        {
            a.Tick();
            b.Tick();
            if (i == 20 * 24) b.Submit(b.CentralBank, 1, new TransferMoney(b.MoneyIssuer, b.PlayerCash, Money.FromCents(1)));
            left.Observe(a);
            right.Observe(b);
        }
        Assert.Equal("2027-01-22: actors differs", DriftLog.FirstDifference(left, right));
        Assert.Null(DriftLog.FirstDifference(left, left));
    }

    [Fact]
    public void Ledger_conserves_money_through_thousands_of_random_transfers()
    {
        var ledger = new LedgerBook();
        Rng rng = Rng.ForStream(1, "ledger-test");
        var accounts = new List<AccountId> { ledger.Open(new ActorId(0), AccountKind.Issuer) };
        for (int i = 1; i < 20; i++) accounts.Add(ledger.Open(new ActorId(i), AccountKind.Cash));
        for (int i = 0; i < 50_000; i++)
        {
            ledger.Transfer(accounts[(int)rng.NextBelow(20)], accounts[(int)rng.NextBelow(20)], Money.FromCents(rng.NextBelow(100_000) - 1_000));
        }
        Assert.True(ledger.TransferCount > 10_000);
        Assert.Equal(Money.Zero, ledger.Sum());
        Assert.All(accounts.Skip(1), id => Assert.True(ledger.Get(id).Balance >= Money.Zero));
    }
}
