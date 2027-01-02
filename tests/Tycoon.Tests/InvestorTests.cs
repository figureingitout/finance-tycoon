using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Thousands of private investors and the hedge funds.</summary>
public sealed class InvestorTests
{
    private static readonly RunRules Calm = new() { Surprises = false };

    /// <summary>What everyone has by their own count is what the exchange and the bank say.</summary>
    internal static void AddsUp(GameWorld world)
    {
        Assert.Equal((0L, Money.Zero), world.Investors.Difference());
        Assert.Equal(Money.Zero, world.LedgerSum());
        foreach (HedgeFund fund in world.HedgeFunds.Funds)
        {
            Assert.True(fund.IsOpen || fund.Bets.Count == 0, world.HedgeFunds.NameOf(fund));
            for (int i = 0; i < world.Exchange.Listings.Count; i++)
                if (world.HedgeFunds.SharesOf(fund, i) != 0) Assert.Contains(fund.Bets, bet => bet.Listing == i);
        }
        for (int i = 0; i < world.Exchange.Listings.Count; i++)
        {
            Listing book = world.Exchange.Listings[i];
            if (world.Companies.At(i) != null) Assert.Equal(book.Shares, world.Exchange.Traders.Sum(trader => trader.SharesOf(i)));
        }
    }

    [Fact]
    public void Everyone_has_money_shares_and_a_name_from_the_first_day()
    {
        GameWorld world = TestPack.NewWorld(3, Calm);
        InvestorsSettings settings = world.Settings.Investors!;
        Assert.Equal(10_000, world.Investors.Count);
        Assert.Equal(40, settings.Funds.Count);
        Assert.Equal(40, settings.Funds.Select(fund => fund.Name).Distinct().Count());
        Assert.Equal(40, settings.Funds.Select(fund => fund.Founder.Split(' ')[^1]).Distinct().Count());
        AddsUp(world);
        var kinds = new Dictionary<string, int>();
        for (int i = 0; i < world.Investors.Count; i++)
        {
            InvestorStyle kind = world.Investors.KindOf(i);
            kinds[kind.Id] = kinds.GetValueOrDefault(kind.Id) + 1;
            Assert.InRange(world.Investors.PutInBy(i).Cents, kind.Least.Cents, kind.Most.Cents);
        }
        Assert.All(settings.Kinds, kind => Assert.InRange(kinds[kind.Id], kind.Share * 8, kind.Share * 12));
        Money largest = world.HedgeFunds.Funds.Max(fund => world.HedgeFunds.WorthOf(fund)), smallest = world.HedgeFunds.Funds.Min(fund => world.HedgeFunds.WorthOf(fund));
        Assert.True(largest > Money.FromUnits(80_000_000_000) && smallest < Money.FromUnits(200_000_000), largest + " and " + smallest);
    }

    [Fact]
    public void A_year_of_trading_adds_up_and_goes_on_the_same_after_a_save()
    {
        var game = new LocalGameService(11, TestPack.Modern, Calm);
        GameWorld world = game.World;
        var kinds = Enumerable.Range(0, world.Investors.Count).Select(i => world.Investors.KindOf(i).Id).ToArray();
        long trades = 0;
        for (int day = 0; day < 370; day++)
        {
            TestPack.Run(world, 1);
            trades += world.Investors.TradesYesterday;
            if (day % 60 == 59) AddsUp(world);
        }
        AddsUp(world);
        Assert.InRange(trades / 370, 300, 10_000);
        Assert.Equal(kinds, Enumerable.Range(0, world.Investors.Count).Select(i => world.Investors.KindOf(i).Id));
        Assert.Contains(world.HedgeFunds.Funds, fund => fund.Bets.Exists(bet => world.HedgeFunds.SharesOf(fund, bet.Listing) < 0));

        // All of them together stay small next to a company. Private investors stop at one eighth, and one large order can take them a little further.
        for (int i = 0; i < world.Exchange.Listings.Count; i++)
            if (world.Companies.At(i) != null) Assert.InRange((double)world.Investors.SharesOf(i) / Math.Max(1, world.Exchange.Listings[i].Shares), 0, 0.20);
        for (int i = 0; i < world.Exchange.Listings.Count; i++)
            if (world.Companies.At(i) != null) Assert.InRange((double)(world.HedgeFunds.HeldTogether(i) + world.Investors.SharesOf(i)) / Math.Max(1, world.Exchange.Listings[i].Shares), -0.30, 0.40);

        LocalGameService again = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern);
        Assert.Equal(world.StateHash(), again.World.StateHash());
        TestPack.Run(world, 40);
        TestPack.Run(again.World, 40);
        Assert.Equal(world.StateHash(), again.World.StateHash());
        AddsUp(again.World);
    }

    /// <summary>A large order of theirs at every full hour would push the price away for a moment, and the short runs of a share would be worth nothing to anyone who joins them.</summary>
    [Fact]
    public void Hedge_funds_trade_all_through_the_hour()
    {
        GameWorld world = TestPack.NewWorld(3, Calm);
        world.PassMinutes(60 * 24 * 7);
        while (world.Today.IsWeekend || world.Hour != 11) world.PassMinutes(60);
        long GapIn(int listing) => world.HedgeFunds.Funds.Sum(fund => fund.Bets.Where(bet => bet.Listing == listing).Sum(bet => Math.Abs(bet.Target - world.HedgeFunds.SharesOf(fund, listing))));
        int[] busy = world.Companies.Companies.Select(company => company.Listing).Where(world.IsListed).OrderByDescending(listing => (double)GapIn(listing) / world.Exchange.Listings[listing].NormalVolume).Take(GameWorld.MostWatched).ToArray();
        Assert.True(world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, new WatchMarket(busy.Select(listing => (long)listing).ToArray())).Accepted);

        List<long>[] each = busy.Select(_ => new List<long>()).ToArray();
        for (int minute = 0; minute < 120; minute++)
        {
            long[] before = busy.Select(GapIn).ToArray();
            world.PassMinutes(1);
            for (int i = 0; i < busy.Length; i++) each[i].Add(Math.Abs(GapIn(busy[i]) - before[i]));
        }

        // They wait while the price is not fair to them, so they don't trade in every minute, and in some shares not for hours.
        List<long> moved = each.OrderByDescending(one => one.Count(shares => shares > 0)).First();
        Assert.True(moved.Count(shares => shares > 0) >= 20, moved.Count(shares => shares > 0) + " minutes");
        Assert.True(moved.Max() * 10 < moved.Sum(), moved.Max() + " of " + moved.Sum());
    }

    [Fact]
    public void A_hedge_fund_that_loses_too_much_closes_and_its_founder_starts_again()
    {
        GameWorld world = TestPack.NewWorld(5, Calm);
        TestPack.Run(world, 20);
        Fix InCash(HedgeFund item) => Fix.Ratio(world.GetAccount(world.Exchange.Traders[item.Trader].Cash).Balance.Cents, world.HedgeFunds.WorthOf(item).Cents);
        HedgeFund fund = world.HedgeFunds.Funds.OrderByDescending(InCash).First(); // One that sold short has the money for it lying there.
        string name = world.HedgeFunds.NameOf(fund);

        // Most of what it had is gone.
        AccountId cash = world.Exchange.Traders[fund.Trader].Cash;
        Assert.Equal(TransferOutcome.Done, world.Books.Transfer(cash, world.MoneyIssuer, world.HedgeFunds.WorthOf(fund) * Fix.Ratio(6, 10)));
        var told = new List<string>();
        for (int day = 0; day < 2500 && (fund.Round == 1 || !fund.IsOpen); day++) // How long it takes until people trust the founder again is chance.
        {
            TestPack.Run(world, 1);
            told.AddRange(world.TakeEvents().Where(item => item.Kind == GameEventKind.CompanyNews).Select(item => item.Company.Text ?? ""));
        }
        Assert.Equal(2, fund.Round);
        Assert.Equal(name + " II", world.HedgeFunds.NameOf(fund));
        Assert.Contains(name + " closes after heavy losses", told);
        AddsUp(world);
    }

    [Fact]
    public async Task The_pages_tell_the_same_as_the_books()
    {
        var game = new LocalGameService(7, TestPack.Modern, Calm);
        GameWorld world = game.World;
        TestPack.Run(world, 45);
        InvestorsView all = await game.GetInvestorsAsync();
        Assert.True(all.Exist && game.HasInvestors);
        Assert.Equal(world.Investors.Count, all.Kinds.Sum(kind => kind.People));
        Assert.Equal(all.Worth, all.Kinds.Select(kind => kind.Worth).Aggregate((a, b) => a + b));
        Assert.Equal(all.Best.OrderByDescending(person => person.Gain).Select(person => person.Number), all.Best.Select(person => person.Number));
        Assert.Equal(40, all.Funds.Count);
        foreach (InvestorQuote best in all.Best.Take(GameWorld.MostWatched))
        {
            InvestorView person = (await game.GetInvestorAsync(best.Number))!;
            Money held = person.Held.Select(item => item.Value).Append(Money.Zero).Aggregate((a, b) => a + b);
            Assert.InRange((held + person.Cash - person.Quote.Worth).Cents, -10, 10);
        }
        int bets = 0;
        foreach (HedgeFundQuote quote in all.Funds)
        {
            HedgeFundView fund = (await game.GetHedgeFundAsync(quote.Number))!;
            foreach (HeldView held in fund.Bets.Take(3))
            {
                TradersView traders = (await game.GetTradersAsync(held.Quote.Id))!;
                Assert.Contains(traders.Funds, item => item.Fund.Number == quote.Number && item.Held.Shares == held.Shares);
                Assert.Equal(world.Investors.HoldersOf(world.FindListing(held.Quote.Id)).People, traders.People);
                bets++;
            }
        }
        Assert.True(bets > 60);
        Assert.Null(await game.GetInvestorAsync(-1));
        Assert.Null(await game.GetInvestorAsync(1_000_000));
        Assert.Null(await game.GetHedgeFundAsync(99));
        Assert.Null(await game.GetTradersAsync("nothing"));
    }

    [Fact]
    public void Patience_beats_running_after_the_crowd()
    {
        GameWorld world = TestPack.NewWorld(3, Calm);
        TestPack.Run(world, 365 * 4);
        Fix Made(string kind) => world.Investors.ResultOf(world.Settings.Investors!.Kinds.FindIndex(item => item.Id == kind)).InAll;
        string said = string.Join(", ", world.Settings.Investors!.Kinds.Select(kind => kind.Id + " " + Made(kind.Id).ToDecimal().ToString("P0")));
        Assert.True(Made("value_picker") > Made("beginner") && Made("saver") > Made("day_trader") && Made("saver") > Made("swing_trader") && Made("value_picker") > Made("meme_chaser"), said);
    }
}
