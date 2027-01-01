using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Businesses that own shares and other businesses, and businesses in a trust.</summary>
public class GroupTests
{
    private readonly GameWorld _world = TestPack.NewWorld(4, new RunRules { Surprises = false, Aging = true, StartingCash = Money.FromUnits(100_000_000) });
    private int _given;

    private Money Cash => _world.GetAccount(_world.PlayerCash).Balance;
    private FirmEngine Firms => _world.Firms;
    private Person Me => _world.PlayerPerson;
    private Money Worth => _world.NetWorthOf(Me);

    public GroupTests() => TestPack.Run(_world, 10);

    private CommandResult Do(Command command) => _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command);

    private string Ok(Command command)
    {
        CommandResult result = Do(command);
        Assert.True(result.Accepted, command.Kind + ": " + result.Message);
        return result.Message;
    }

    private string No(Command command)
    {
        CommandResult result = Do(command);
        Assert.False(result.Accepted, command.Kind);
        Assert.EndsWith(".", result.Message);
        return result.Message;
    }

    private void Run(int days)
    {
        TestPack.Run(_world, days);
        Assert.Equal(Money.Zero, _world.LedgerSum());
        foreach (Firm firm in Firms.Firms) CheckBooks(firm);
    }

    private static void CheckBooks(Firm firm)
    {
        for (int i = 1; i < firm.Reports.Count; i++)
        {
            FirmReport was = firm.Reports[i - 1], now = firm.Reports[i];
            Assert.True(now.Cash == was.Cash + now.CashChange, firm.Name + " cash " + (now.Cash - was.Cash - now.CashChange));
            Assert.True(now.Equity == was.Equity + now.Profit + now.PaidIn - now.PaidOut, firm.Name + " equity " + (now.Equity - was.Equity - now.Profit - now.PaidIn + now.PaidOut));
        }
    }

    /// <summary>Only a few businesses are for sale at a time. Another one comes up within a few weeks.</summary>
    private void WaitForOffer(long most = 4_000_000)
    {
        for (int days = 0; days < 200 && !Firms.Firms.Any(f => f.IsForSale && f.Asking < Money.FromUnits(most) && f.Asking > Money.FromUnits(50_000) && f.LastYear(q => q.Profit) > Money.Zero && f.TalksFrom <= _world.Today); days++) TestPack.Run(_world, 1);
    }

    private Firm Buy(int parent = 0, long most = 4_000_000)
    {
        WaitForOffer(most);
        Firm firm = Firms.Firms.Where(f => f.IsForSale && f.Asking < Money.FromUnits(most) && f.Asking > Money.FromUnits(50_000) && f.LastYear(q => q.Profit) > Money.Zero && f.TalksFrom <= _world.Today).OrderByDescending(f => (double)f.LastYear(q => q.Profit).Cents / f.Asking.Cents).FirstOrDefault()
            ?? throw new InvalidOperationException(string.Join(", ", Firms.Firms.Where(f => f.IsForSale).Select(f => f.Asking + " " + f.LastYear(q => q.Profit) + " " + f.TalksFrom)));
        Ok(new BuyFirm(firm.Number, firm.Asking, parent));
        return firm;
    }

    private Firm BuyWithCash(long dollars)
    {
        Firm firm = Buy();
        Ok(new MoveFirmMoney(firm.Number, Money.FromUnits(dollars), true));
        return firm;
    }

    private void ToOpenMarket()
    {
        while (!_world.IsStockMarketOpen || _world.Hour != 11) _world.Tick();
    }

    private void HaveChild()
    {
        Ok(new PlanChild(true, ""));
        Run(TestPack.Modern.Settings.Family!.AdoptionDays + 1);
    }

    private Trust NewTrust()
    {
        HaveChild();
        Ok(new OpenTrust("Later", "cash", Money.FromUnits(100_000)));
        return _world.FamilyOf(_world.Player).Trusts[0];
    }

    // ---- Shares ---------------------------------------------------------------------------------------------

    [Fact]
    public void A_business_buys_shares_with_its_own_cash_and_the_books_show_what_they_bring()
    {
        Firm firm = BuyWithCash(1_000_000);
        ToOpenMarket();
        Money mine = Cash, before = Firms.CashOf(firm);
        Ok(new PlaceOrder("peach", TradeSide.Buy, TradeType.Market, 1_000, 0, false, firm.Number));
        Run(1);
        BrokerAccount account = _world.Broker.AccountOf(firm.Actor)!;
        int peach = _world.FindListing("peach");
        Assert.Equal(1_000, _world.Broker.SharesOf(account, peach));
        Assert.True(Cash >= mine - Money.FromUnits(5_000), "The player paid.");
        Assert.True(Firms.CashOf(firm) < before - Money.FromUnits(10_000));
        Assert.Equal(Money.Zero, _world.Broker.Cash(account));
        Assert.Equal(1_000, _world.SharesOfGroup(_world.Player, peach));

        Run(200);
        Assert.Contains(firm.Reports, q => q.Dividends > Money.Zero);
        Assert.True(firm.Reports[^1].Investments > Money.Zero);
        ToOpenMarket();
        Ok(new PlaceOrder("peach", TradeSide.Sell, TradeType.Market, 1_000, 0, false, firm.Number));
        Run(100);
        Assert.Equal(0, _world.Broker.SharesOf(account, peach));
        Assert.Contains(firm.Reports, q => q.Gains != Money.Zero);
        Assert.Equal(Money.Zero, firm.Reports[^1].Investments);
        Assert.Equal(Money.Zero, _world.Broker.Cash(account));
    }

    [Fact]
    public void A_business_cannot_borrow_from_the_broker_or_bet_on_falling_prices()
    {
        Firm firm = BuyWithCash(50_000);
        ToOpenMarket();
        No(new PlaceOrder("peach", TradeSide.Short, TradeType.Market, 1, 0, false, firm.Number));
        No(new PlaceOrder("yen", TradeSide.Buy, TradeType.Market, 1, 0, false, firm.Number));
        No(new PlaceOrder("peach", TradeSide.Buy, TradeType.Market, 1_000_000, 0, false, firm.Number));
        No(new PlaceOrder("peach", TradeSide.Sell, TradeType.Market, 1, 0, false, firm.Number));
        Assert.Contains("do not own", No(new PlaceOrder("peach", TradeSide.Buy, TradeType.Market, 1, 0, false, Firms.Firms.First(f => f.Owner != _world.Player).Number)));
    }

    [Fact]
    public void Shares_are_sold_for_unpaid_bills_and_do_not_go_along_in_a_sale()
    {
        Firm firm = BuyWithCash(1_000_000);
        ToOpenMarket();
        Ok(new PlaceOrder("whole_market_fund", TradeSide.Buy, TradeType.Market, 2_000, 0, false, firm.Number));
        Run(1);
        Assert.Contains("Shares do not go along", No(new SellFirm(firm.Number)));
        Assert.Contains("Shares do not go along", No(new CloseFirm(firm.Number)));
        BrokerAccount account = _world.Broker.AccountOf(firm.Actor)!;
        long held = _world.Broker.SharesOf(account, _world.FindListing("whole_market_fund"));
        Assert.Equal(2_000, held);

        // The player takes out all the cash and pays far too much, so bills pile up.
        Ok(new MoveFirmMoney(firm.Number, Firms.CashOf(firm), false));
        FirmPlan plan = firm.NextPlan;
        plan.Pay = Fix.FromInt(2);
        plan.Price = Fix.Ratio(1, 2);
        Ok(new SetFirmControl(firm.Number, PlanControl.Owner));
        Ok(new SetFirmPlan(firm.Number, plan, false));
        for (int week = 0; week < 60 && _world.Broker.SharesOf(account, _world.FindListing("whole_market_fund")) == held; week++) Run(7);
        Assert.True(_world.Broker.SharesOf(account, _world.FindListing("whole_market_fund")) < held);
        Assert.Equal(_world.Player, firm.Owner);
    }

    // ---- Businesses that own businesses ---------------------------------------------------------------------

    [Fact]
    public void A_business_buys_another_one_and_gets_its_payouts()
    {
        Firm parent = BuyWithCash(4_000_000);
        WaitForOffer();
        Money mine = Cash, before = Firms.CashOf(parent), worth = Worth;
        Firm child = Buy(parent.Number);
        Assert.Equal(mine, Cash);
        Assert.Equal(before - child.Bought, Firms.CashOf(parent));
        Assert.Equal(parent.Number, child.Parent);
        Assert.Equal(_world.Player, child.Owner);

        // It counts once, inside the business above it. Only the fee and the bargaining are gone.
        Assert.Equal(Firms.ValueOf(parent), _world.BusinessWorth(Me));
        Assert.InRange((double)Worth.Cents / worth.Cents, 0.95, 1.05);

        FirmPlan plan = child.NextPlan;
        plan.Payout = Fix.One;
        Ok(new SetFirmControl(child.Number, PlanControl.Owner));
        Ok(new SetFirmPlan(child.Number, plan, false));
        mine = Cash;
        Run(300);
        Assert.Contains(parent.Reports, q => q.FromOwned > Money.Zero);
        Assert.False(child.PassesThrough);
        No(new SetFirmTax(child.Number, true));

        // What goes up inside is free of tax there: the parent pays tax on no more than its own work.
        FirmReport last = parent.Reports.Last(q => q.FromOwned > Money.Zero);
        Assert.True(last.Tax <= Money.Max(Money.Zero, last.BeforeTax - last.FromOwned) * Fix.Ratio(30, 100) + Money.FromUnits(1));
    }

    [Fact]
    public void Businesses_never_own_themselves_and_go_only_so_deep()
    {
        var chain = new List<Firm> { Buy(), Buy(), Buy(0, 40_000_000), Buy(0, 40_000_000), Buy(0, 40_000_000) };
        Assert.Contains("itself", No(new MoveFirm(chain[0].Number, chain[0].Number)));
        for (int i = 1; i < 4; i++) Ok(new MoveFirm(chain[i].Number, chain[i - 1].Number));
        Assert.Contains("already owns", No(new MoveFirm(chain[0].Number, chain[3].Number)));
        Assert.Contains("levels", No(new MoveFirm(chain[4].Number, chain[3].Number)));
        Money before = Worth;
        Ok(new MoveFirm(chain[4].Number, chain[1].Number));
        Assert.InRange((Worth - before).Cents, -200, 200);
    }

    [Fact]
    public void Taking_a_business_out_counts_as_a_sale_and_a_payout()
    {
        Firm parent = Buy(), child = Buy();
        Ok(new MoveFirm(child.Number, parent.Number));
        Assert.Contains("belongs to", No(new MoveFirm(child.Number, parent.Number)));
        Run(200);
        Money value = Firms.ValueOf(child), basis = FirmEngine.Basis(child), gains = parent.Current.Gains, cash = Cash;
        Ok(new MoveFirm(child.Number, 0));
        Assert.Equal(0, child.Parent);
        Assert.Equal(value, FirmEngine.Basis(child));
        Assert.Equal(value - basis, parent.Current.Gains - gains);
        Assert.InRange((Cash - cash).Cents, -100_000_000, 0);
        Assert.Contains("yours already", No(new MoveFirm(child.Number, 0)));
        Run(200);
    }

    [Fact]
    public void Selling_a_business_takes_what_it_owns_along()
    {
        Firm parent = Buy(), child = Buy();
        Ok(new MoveFirm(child.Number, parent.Number));
        Money cash = Cash, price = Firms.QuickPrice(parent);
        Assert.True(price > Money.Zero);
        Ok(new SellFirm(parent.Number));
        Assert.True(Cash > cash);
        Assert.DoesNotContain(parent, Firms.Firms);
        Assert.DoesNotContain(child, Firms.Firms);
        Assert.Equal(0, Firms.OwnedBy(_world.Player));
        Assert.Equal(Money.Zero, _world.BusinessWorth(Me));
        Run(100);
    }

    [Fact]
    public void A_promise_for_an_owned_business_pulls_on_the_one_above()
    {
        Firm parent = BuyWithCash(2_500_000), child = Buy(parent.Number, 2_000_000);
        FirmLoanOffer offer = Firms.LoanFor(child, true);
        Assert.True(offer.Most > Money.FromUnits(1_000));
        Ok(new BorrowForFirm(child.Number, offer.Most, true));
        Assert.True(child.Guaranteed);
        Assert.Contains("Pay the loan back first", No(new MoveFirm(child.Number, 0)));
        Money cash = Cash;
        int debts = Me.Credit.Accounts.Count;
        Ok(new MoveFirmMoney(child.Number, Firms.MostOut(child), false));
        CommandResult closed = Do(new CloseFirm(child.Number));
        Assert.True(closed.Accepted, closed.Message);
        Assert.Equal(cash, Cash);
        Assert.Equal(debts, Me.Credit.Accounts.Count);
        Run(120);
    }

    // ---- Trusts ---------------------------------------------------------------------------------------------

    [Fact]
    public void A_business_in_a_trust_leaves_the_estate_and_pays_the_trust()
    {
        Trust trust = NewTrust();
        Firm firm = Buy();
        Money worth = Worth, value = Firms.ValueOf(firm), held = _world.TrustWorth(trust), estate = _world.EstateOf(Me).Worth;
        Ok(new MoveFirm(firm.Number, -trust.Number));
        Assert.Equal(value, _world.TrustWorth(trust) - held);
        Assert.Equal(Money.Zero, _world.BusinessWorth(Me));
        Assert.InRange((worth - value - Worth).Cents, -100, 100);
        Assert.True(_world.EstateOf(Me).Worth < estate);
        Assert.Contains("no longer yours", No(new MoveFirm(firm.Number, 0)));
        Assert.Contains("trust", No(new BorrowForFirm(firm.Number, Money.FromUnits(5_000), true)));

        FirmPlan plan = firm.NextPlan;
        plan.Payout = Fix.One;
        Ok(new SetFirmControl(firm.Number, PlanControl.Owner));
        Ok(new SetFirmPlan(firm.Number, plan, false));
        Money before = _world.TrustMoney(trust);
        Run(300);
        Assert.True(_world.TrustMoney(trust) > before);
        Money inside = Firms.CashOf(firm) * Fix.Ratio(1, 2), own = Cash;
        before = _world.GetAccount(trust.Cash).Balance;
        Ok(new MoveFirmMoney(firm.Number, inside, false));
        Assert.Equal(own, Cash);
        Assert.Equal(inside, _world.GetAccount(trust.Cash).Balance - before);
    }

    [Fact]
    public void The_next_generation_keeps_the_business_and_may_take_it_out()
    {
        Trust trust = NewTrust();
        Firm kept = Buy(), given = BuyWithCash(10_000_000); // Enough to live through decades.
        Ok(new MoveFirm(given.Number, -trust.Number));
        Assert.Contains("trust", No(new MoveFirm(kept.Number, given.Number)));
        Assert.True(_world.Submit(_world.GameOwner, ++_given, new OwnerAction(OwnerReason.Test, new AgeFamily(_world.Player, 20))).Accepted);
        Assert.True(_world.Submit(_world.GameOwner, ++_given, new OwnerAction(OwnerReason.Test, new AgeFamily(_world.Player, 10))).Accepted);
        Family family = _world.FamilyOf(_world.Player);
        while (Me.AgeOn(_world.Today) < 80) Assert.True(_world.Submit(_world.GameOwner, ++_given, new OwnerAction(OwnerReason.Test, new AgeFamily(_world.Player, 10))).Accepted);
        for (int month = 0; !family.IsWaiting; month++)
        {
            Assert.True(month < 12 * 30);
            for (int hour = 0; hour < 31 * 24 && !family.IsWaiting; hour++) _world.Tick();
        }
        Ok(new ContinueAs(family.Children()[0].Number));
        Assert.Equal(_world.Player, given.Owner);
        Assert.Equal(trust.Actor.Value, given.Trust);
        Money mine = _world.BusinessWorth(Me);
        Ok(new MoveFirm(given.Number, 0));
        Assert.True(given.IsHeldDirectly);
        Assert.True(_world.BusinessWorth(Me) > mine);
        Run(30);
    }

    // ---- No free money --------------------------------------------------------------------------------------

    [Fact]
    public void Moving_businesses_and_cash_around_never_makes_anyone_richer()
    {
        Firm a = Buy(), b = Buy();
        Money before = Worth;
        for (int i = 0; i < 10; i++)
        {
            Ok(new MoveFirmMoney(a.Number, Money.FromUnits(500_000), true));
            Ok(new MoveFirm(b.Number, a.Number));
            Ok(new MoveFirmMoney(b.Number, Money.FromUnits(200_000), true));
            Ok(new MoveFirmMoney(b.Number, Money.FromUnits(200_000), false));
            Ok(new MoveFirm(b.Number, 0));
            Ok(new MoveFirmMoney(a.Number, Money.FromUnits(500_000), false));
            Assert.True(Worth <= before + Money.FromUnits(1), "Round " + i + " gained " + (Worth - before));
        }
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void Nobody_can_borrow_take_the_money_and_leave_an_empty_business()
    {
        Firm firm = Buy();
        for (int i = 0; i < 12; i++)
        {
            Money most = Firms.LoanFor(firm, false).Most;
            if (most > Money.FromUnits(1_000)) Ok(new BorrowForFirm(firm.Number, most, false));
            Money before = Worth, all = Firms.CashOf(firm), out_ = Firms.MostOut(firm);
            if (out_ < all) Assert.Contains("owes", No(new MoveFirmMoney(firm.Number, all, false)));
            if (out_ > Money.Zero) Ok(new MoveFirmMoney(firm.Number, out_, false));
            Assert.True(Worth <= before + Money.FromUnits(1), "Gained " + (Worth - before));
            Run(31);
        }
    }

    [Fact]
    public void Closing_the_one_on_top_ends_those_below_with_it()
    {
        Firm top = Buy(), middle = Buy(), last = Buy(0, 40_000_000);
        Ok(new MoveFirm(middle.Number, top.Number));
        Ok(new MoveFirm(last.Number, middle.Number));
        Run(120);
        Ok(new CloseFirm(top.Number));
        Assert.Equal(0, Firms.OwnedBy(_world.Player));
        Run(120);
    }

    [Fact]
    public void A_trust_cannot_hide_the_tax_it_owes_in_its_business()
    {
        Trust trust = NewTrust();
        Firm firm = BuyWithCash(3_000_000);
        Run(100);
        Ok(new MoveFirm(firm.Number, -trust.Number));
        Ok(new MoveFirmMoney(firm.Number, Firms.MostOut(firm), false));
        Money cash = _world.GetAccount(trust.Cash).Balance, worth = _world.TrustWorth(trust);
        Assert.True(_world.TrustMoney(trust) < cash, "No tax is owed on " + cash);
        Assert.Contains("for tax", No(new MoveFirmMoney(firm.Number, cash, true)));
        Ok(new MoveFirmMoney(firm.Number, cash * Fix.Ratio(1, 10), true));
        Assert.True(_world.TrustWorth(trust) <= worth + Money.FromUnits(1), _world.TrustWorth(trust) + " after " + worth);
    }

    [Fact]
    public void A_manager_who_takes_over_adds_no_value()
    {
        Firm small = Firms.Firms.First(f => f.IsForSale && f.RunByOwner);
        Money price = small.Asking;
        Ok(new BuyFirm(small.Number, price));
        Assert.True(Firms.QuickPrice(small) < price, Firms.QuickPrice(small) + " for " + price);
    }

    [Fact]
    public void Cash_parked_in_a_business_for_sale_comes_back_as_it_was()
    {
        Firm firm = Buy();
        Money cash = Money.FromUnits(3_000_000), without = Firms.QuickPrice(firm);
        Ok(new MoveFirmMoney(firm.Number, cash, true));
        Assert.InRange((Firms.QuickPrice(firm) - without - cash).Cents, -200, 200);
    }

    [Fact]
    public void A_group_survives_saving_and_goes_on_the_same()
    {
        Firm parent = BuyWithCash(3_000_000);
        Buy(parent.Number);
        ToOpenMarket();
        Ok(new PlaceOrder("whole_market_fund", TradeSide.Buy, TradeType.Limit, 300, _world.Exchange.Listings[_world.FindListing("whole_market_fund")].Last, true, parent.Number));
        Run(3);
        byte[] saved = SaveFile.Create(new SaveHeader { RunId = "group", PlayerName = "Ada", EraId = TestPack.Modern.Id, Seed = _world.Seed }, _world, new RunRecord(), true).ToBytes();
        GameWorld copy = LocalGameService.Open(SaveFile.FromBytes(saved), TestPack.Modern).World;
        Assert.Equal(_world.StateHash(), copy.StateHash());
        TestPack.Run(_world, 100);
        TestPack.Run(copy, 100);
        Assert.Equal(_world.StateHash(), copy.StateHash());
    }
}
