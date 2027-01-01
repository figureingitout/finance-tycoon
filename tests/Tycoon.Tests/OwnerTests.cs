using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Whoever owns more than 5% of a company is named on its page.</summary>
public sealed class OwnerTests
{
    private const string Id = "kiln";
    private readonly GameWorld _world = new(5, TestPack.Modern.Settings, new RunRules { Surprises = false, StartingCash = Money.FromUnits(40_000_000) });

    private Company Kiln => _world.Companies.Find(Id)!;
    private CompanyView Page(string id = Id) => MarketReader.Company(_world, id, 0)!;

    private void Ok(Command command)
    {
        CommandResult result = _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command);
        Assert.True(result.Accepted, command.Kind + ": " + result.Message);
    }

    /// <summary>Hands them shares of small investors, a part of the company in thousandths.</summary>
    private void Give(int trader, int thousandths)
    {
        long shares = Kiln.Shares * thousandths / 1_000;
        _world.Exchange.TakeBack(Kiln.Listing, TraderCrowd.Public, shares);
        _world.Exchange.Issue(Kiln.Listing, trader, shares);
        Assert.Equal(Kiln.Shares, _world.Exchange.CountShares(Kiln.Listing));
    }

    [Fact]
    public void Families_and_hedge_funds_above_five_percent_are_named_and_nobody_else()
    {
        var kinds = new HashSet<BigOwnerKind>();
        foreach (Company company in _world.Companies.Companies)
        {
            CompanyView view = Page(company.Settings.Id);
            Assert.True(view.ShowsOwners);
            var expected = new List<string>();
            foreach (RichPlace place in _world.RichList())
                if (place.Person.Stakes.Where(stake => stake.Listing == company.Listing).Sum(stake => stake.Shares) * 20 > company.Shares) expected.Add(place.Person.Name);
            foreach (HedgeFund fund in _world.HedgeFunds.Funds)
                if (_world.HedgeFunds.SharesOf(fund, company.Listing) * 20 > company.Shares) expected.Add(_world.HedgeFunds.NameOf(fund));
            Assert.Equal(expected.OrderBy(name => name, StringComparer.Ordinal), view.Owners.Select(owner => owner.Name).OrderBy(name => name, StringComparer.Ordinal));
            Assert.All(view.Owners, owner => Assert.True(owner.Part > Fix.Ratio(5, 100) && owner.Value > Money.Zero));
            Assert.Equal(view.Owners.OrderByDescending(owner => owner.Part).Select(owner => owner.Name), view.Owners.Select(owner => owner.Name));
            Assert.InRange(view.EveryoneElse.ToDecimal() + view.Owners.Sum(owner => owner.Part.ToDecimal()), 0.99999m, 1.00001m);
            kinds.UnionWith(view.Owners.Select(owner => owner.Kind));
        }
        Assert.Contains(BigOwnerKind.Person, kinds);
        Assert.Contains(BigOwnerKind.HedgeFund, kinds);
        // A fund on the exchange is not a company, and nobody is named there.
        Assert.False(Page("whole_market_fund").ShowsOwners);
    }

    [Fact]
    public void The_player_is_named_alone_and_with_everything_they_run()
    {
        Ok(new OpenBrokerage(Money.FromUnits(1_000_000)));
        Ok(new StartFund("Quillfeather Capital", Money.FromUnits(10_000_000)));
        Assert.Empty(Page().Owners);
        Assert.Equal(Fix.One, Page().EveryoneElse);

        int mine = _world.PlayerBroker!.Trader, fund = _world.Broker.AccountOf(_world.FundOf(_world.Player)!.Actor)!.Trader;
        Give(mine, 30);
        Assert.Empty(Page().Owners);

        // Two small parts in one hand.
        Give(fund, 40);
        BigOwnerView both = Assert.Single(Page().Owners);
        Assert.Equal(BigOwnerKind.YouTogether, both.Kind);
        Assert.InRange(both.Part.ToDecimal(), 0.0699m, 0.0701m);
        Assert.Equal(Fix.One, Page().EveryoneElse);

        Give(fund, 40);
        Give(mine, 30);
        Assert.Equal(new[] { BigOwnerKind.YouTogether, BigOwnerKind.YourFund, BigOwnerKind.You }, Page().Owners.Select(owner => owner.Kind));
        Assert.Equal("Quillfeather Capital", Page().Owners[1].Name);
        Assert.InRange(Page().EveryoneElse.ToDecimal(), 0.8599m, 0.8601m);
    }
}
