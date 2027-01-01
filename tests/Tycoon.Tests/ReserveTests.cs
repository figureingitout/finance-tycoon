using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.Tax;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>The Central Bank's books, companies that cannot pay, and the tools of the game's owner.</summary>
public class ReserveTests
{
    private static GameWorld World(ulong seed = 3, long cash = 3_000_000_000, bool broker = true)
    {
        GameWorld world = TestPack.NewWorld(seed, new RunRules { Surprises = false, StartingCash = Money.FromUnits(cash) });
        if (broker) Ok(world, new OpenBrokerage(Money.FromUnits(cash * 9 / 10)));
        return world;
    }

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);

    private static CommandResult ByOwner(GameWorld world, Command command, OwnerReason reason = OwnerReason.Test) =>
        world.Submit(world.GameOwner, world.Actors.LastNumber(world.GameOwner) + 1, new OwnerAction(reason, command));

    private static string Good(CommandResult result)
    {
        Assert.True(result.Accepted, result.Message);
        return result.Message;
    }

    private static string Ok(GameWorld world, Command command) => Good(Do(world, command));
    private static string OwnerOk(GameWorld world, Command command) => Good(ByOwner(world, command));

    private static void Refused(CommandResult result, string because)
    {
        Assert.False(result.Accepted);
        Assert.Contains(because, result.Message);
    }

    private static List<string> Days(GameWorld world, int days)
    {
        var told = new List<string>();
        for (int hour = 0; hour < days * GameClock.TicksPerDay; hour++)
        {
            world.Tick();
            told.AddRange(world.TakeEvents().Where(e => e.Kind == GameEventKind.Personal).Select(e => e.Message));
            if (world.Hour == 0) CheckBooks(world);
        }
        return told;
    }

    /// <summary>All money that exists is on the Central Bank's books, nobody's money came from nowhere, and every share has an owner.</summary>
    private static void CheckBooks(GameWorld world)
    {
        Reserve reserve = world.Reserve;
        Assert.Equal(Money.Zero, world.LedgerSum());
        Assert.Equal(world.MoneySupply, reserve.Bonds + reserve.LoansLeft() + reserve.SharesCost() + reserve.Losses);
        if (!world.HasMarket) return;
        foreach (Company company in world.Companies.Companies) Assert.Equal(company.Shares, world.Exchange.CountShares(company.Listing));
    }

    private static void SaveAndGoOn(GameWorld world, int days = 10)
    {
        SaveFile save = SaveFile.FromBytes(SaveFile.Create(new SaveHeader { RunId = "test", EraId = "modern", EraName = "Modern", GameDate = world.Today }, world, new RunRecord(), false).ToBytes());
        GameWorld copy = save.Restore(TestPack.Modern);
        Assert.Equal(world.StateHash(), copy.StateHash());
        Days(world, days);
        Days(copy, days);
        Assert.Equal(world.StateHash(), copy.StateHash());
    }

    private static bool HasBonds(GameWorld world, Company company) => world.Assets.HasBonds(company.Listing);

    /// <summary>The listed company with the most debt for its size.</summary>
    private static Company Deepest(GameWorld world, bool bonds) => world.Companies.Companies
        .Where(c => c.State == CompanyState.Listed && c.Debt > Money.Zero && c.Rating < CreditRating.B && world.IsImportant(c) && HasBonds(world, c) == bonds)
        .OrderByDescending(c => (double)c.Debt.Cents / Exchange.Cost(c.Value, c.Shares).Cents).First();

    private static long Buy(GameWorld world, string id, long shares)
    {
        int listing = world.Companies.Find(id)?.Listing ?? world.Assets.Find(id);
        while (!world.IsStockMarketOpen) world.Tick();
        Ok(world, new PlaceOrder(id, TradeSide.Buy, TradeType.Market, shares, 0, true));
        Days(world, 3);
        long held = world.Broker.SharesOf(world.PlayerBroker!, listing);
        Assert.True(held > 0);
        return held;
    }

    // ---- The Central Bank's books --------------------------------------------------------------------------

    [Fact]
    public void Money_comes_from_the_central_bank_and_its_profit_goes_to_the_government()
    {
        GameWorld world = World(broker: false);
        Money bonds = world.Reserve.Bonds;
        Assert.True(bonds > world.Macro.AnnualGdp * Fix.Ratio(20, 100));
        Days(world, 200);
        Assert.True(world.Reserve.PaidToGovernment > Money.Zero);
        Assert.Equal(Fix.Zero, world.ExtraBonds);
        Assert.False(world.Reserve.OwnerActed);
    }

    [Fact]
    public void Buying_bonds_lowers_long_rates_and_lets_go_slowly()
    {
        GameWorld with = World(broker: false), without = World(broker: false);
        OwnerOk(with, new SetBondGoal(Fix.Ratio(30, 100), false));
        Refused(ByOwner(with, new SetBondGoal(Fix.Ratio(20, 100), false)), "last game day");
        Refused(ByOwner(with, new SetBondGoal(Fix.Ratio(90, 100), false)), "last game day");
        Money before = with.MoneySupply;
        Days(with, 120);
        Days(without, 120);
        Assert.True(with.MoneySupply > before * Fix.Ratio(110, 100));
        Assert.True(with.Macro.Yield10Year < without.Macro.Yield10Year);
        Assert.Contains(with.Reserve.Notices, n => n.Text.Contains("buys bonds"));
        OwnerOk(with, new SetBondGoal(Fix.Zero, true));
        OwnerOk(with, new SetBaseRate(Fix.Ratio(5, 100)));
        Money most = with.Reserve.Bonds;
        Days(with, 90);
        Assert.True(with.Reserve.Bonds < most);
        SaveAndGoOn(with);
    }

    // ---- Companies that cannot pay -------------------------------------------------------------------------

    [Fact]
    public void A_rescue_keeps_the_company_going_and_costs_its_shareholders_most_of_it()
    {
        GameWorld world = World();
        Company company = Deepest(world, false);
        long held = Buy(world, company.Settings.Id, 1_000), shares = company.Shares, price = world.Exchange.Listings[company.Listing].Last;
        Money debt = company.Debt;
        Refused(ByOwner(world, new DecideCompany(company.Settings.Id, CompanyStep.Rescue)), "needs no rescue");
        typeof(Company).GetProperty(nameof(Company.Rating))!.SetValue(company, CreditRating.CCC);
        OwnerOk(world, new DecideCompany(company.Settings.Id, CompanyStep.Rescue));
        CourtCase made = world.CaseOf(company.Listing)!;
        Assert.Equal(CaseKind.Rescue, made.Kind);
        Assert.False(made.IsOver);
        SaveAndGoOn(world, 3);
        Refused(ByOwner(world, new DecideCompany(company.Settings.Id, CompanyStep.Close)), "already being settled");
        List<string> told = Days(world, 25);
        Assert.True(made.IsOver || world.CaseOf(company.Listing)!.IsOver);
        Assert.Contains(told, text => text.Contains("is rescued"));
        Assert.Equal(CompanyState.Listed, company.State);
        Assert.True(company.Shares > shares);
        Assert.True(company.Debt < debt);
        Assert.True(world.ReservePartOf(company) > Fix.Ratio(40, 100));
        Assert.Equal(held, world.Broker.SharesOf(world.PlayerBroker!, company.Listing));
        Assert.True(world.Exchange.Listings[company.Listing].Last < price * 45 / 100, "Shareholders must lose most of it.");
        ReserveLoan loan = world.LoanOf(BorrowerKind.Company, company.Listing)!;
        Assert.True(loan.IsRescue && loan.Left > Money.Zero && company.PaysNothingOut);
        Assert.Contains(world.Reserve.Notices, n => n.Text.Contains("rescues " + company.Settings.Name));

        // In a normal economy it repays its loan, and the bank then sells its shares.
        Days(world, 365 * 5);
        Assert.Null(world.LoanOf(BorrowerKind.Company, company.Listing));
        Assert.True(world.ReservePartOf(company) < Fix.Ratio(20, 100));
        Assert.Contains(world.Reserve.Notices, n => n.Text.Contains("sold a fifth of its shares"));
    }

    [Fact]
    public void In_court_lenders_take_most_of_the_company_and_bondholders_get_part_of_their_money()
    {
        GameWorld world = World();
        Company company = Deepest(world, true);
        var bond = world.Assets.Bonds.First(b => b.Issuer == company.Listing);
        string bondId = world.IdOf(bond.Listing);
        long held = Buy(world, company.Settings.Id, 1_000), bonds = Buy(world, bondId, 10);
        long price = world.Exchange.Listings[company.Listing].Last, shares = company.Shares;
        Money debt = company.Debt;
        Refused(ByOwner(world, new DecideCompany(company.Settings.Id, CompanyStep.Close)), "bonds");
        Refused(ByOwner(world, new DecideCompany(company.Settings.Id, CompanyStep.Delist)), "bonds");
        OwnerOk(world, new DecideCompany(company.Settings.Id, CompanyStep.Reorganize));
        CourtCase made = world.CaseOf(company.Listing)!;
        CaseLine lenders = made.Lines.Single(line => line.Who == Creditor.Lenders);
        Assert.InRange((double)lenders.Got.Cents / lenders.Owed.Cents, 0.19, 0.61);
        Assert.Equal(0, world.Broker.SharesOf(world.PlayerBroker!, bond.Listing));
        SaveAndGoOn(world, 5);
        Days(world, 40);
        made = world.CaseOf(company.Listing)!;
        Assert.True(made.IsOver && made.WorkersLeft > 0 && made.WorkersLeft < made.Workers);
        Assert.True(company.Shares > shares && company.Debt < debt);
        Assert.Equal(held, world.Broker.SharesOf(world.PlayerBroker!, company.Listing));
        Assert.True(world.Exchange.Listings[company.Listing].Last < price * 35 / 100);
        Assert.InRange((double)Fix.Ratio(held, company.Shares).Raw / Fix.Ratio(held, shares).Raw, 0, (double)made.Kept.Raw / Fix.Scale * 1.01 + 0.01);
        Assert.True(bonds > 0);
    }

    [Fact]
    public void When_a_company_is_closed_everyone_is_paid_in_turn()
    {
        GameWorld world = World();
        Company company = world.Companies.Companies.Where(c => c.State == CompanyState.Listed && c.Debt > Money.Zero && !HasBonds(world, c)).OrderByDescending(c => (double)c.Debt.Cents / c.YearRevenue().Cents).First();
        long held = Buy(world, company.Settings.Id, 500);
        Money lent = company.Debt * Fix.Ratio(10, 100);
        OwnerOk(world, new LendByHand(BorrowerKind.Company, company.Listing, lent, Fix.Ratio(4, 100)));
        Days(world, 2);
        Assert.Equal(lent, world.LoanOf(BorrowerKind.Company, company.Listing)!.Left);
        OwnerOk(world, new DecideCompany(company.Settings.Id, CompanyStep.Close));
        CourtCase made = world.CaseOf(company.Listing)!;
        Assert.Equal(new[] { Creditor.Court, Creditor.Workers, Creditor.CentralBank, Creditor.Secured }, made.Lines.Take(4).Select(line => line.Who));
        Money paid = Money.Zero;
        foreach (CaseLine line in made.Lines) paid += line.Got;
        Assert.InRange((made.Worth - paid).Cents, 0, company.Shares);
        for (int i = 1; i < 4; i++) if (made.Lines[i].Got > Money.Zero) Assert.Equal(made.Lines[i - 1].Owed, made.Lines[i - 1].Got);
        SaveAndGoOn(world, 2);
        Days(world, 12);
        Assert.Equal(CompanyState.Failed, company.State);
        Assert.Null(world.LoanOf(BorrowerKind.Company, company.Listing));
        Assert.Equal(0, world.Broker.SharesOf(world.PlayerBroker!, company.Listing));
        Assert.True(held > 0);
    }

    [Fact]
    public void A_delisted_company_pays_its_shareholders_the_last_price()
    {
        GameWorld world = World();
        Company company = world.Companies.Companies.First(c => c.State == CompanyState.Listed && world.Companies.IsSmall(c));
        long held = Buy(world, company.Settings.Id, 200);
        Money before = world.NetWorthOf(world.PlayerPerson);
        long price = Exchange.RoundPrice(world.Exchange.Listings[company.Listing].Last);
        OwnerOk(world, new DecideCompany(company.Settings.Id, CompanyStep.Delist));
        Assert.Equal(price, company.PaidPerShare);
        Days(world, 35);
        Assert.Equal(CompanyState.Bought, company.State);
        Assert.Equal(0, world.Broker.SharesOf(world.PlayerBroker!, company.Listing));
        Assert.True(held > 0 && before > Money.Zero);
    }

    // ---- Loans ---------------------------------------------------------------------------------------------

    [Fact]
    public void A_business_that_banks_turn_away_can_ask_the_central_bank()
    {
        // Not every world has a fitting one for sale at the start.
        static bool Fits(Firm f) => f.IsForSale && f.Kind.Inputs.Count > 0 && f.Asking < Money.FromUnits(2_000_000) && f.Asking > Money.FromUnits(150_000);
        ulong seed = 4;
        GameWorld world;
        do world = TestPack.NewWorld(seed++, new RunRules { Surprises = false, StartingCash = Money.FromUnits(3_000_000) });
        while (!world.Firms.Firms.Any(Fits) && seed < 40);
        Firm firm = world.Firms.Firms.Where(Fits).OrderByDescending(f => (double)f.LastYear(q => q.Profit).Cents / f.Asking.Cents).First();
        Ok(world, new BuyFirm(firm.Number, firm.Asking));
        Refused(Do(world, new AskReserveForFirm(firm.Number, Money.FromUnits(1_000))), "Ordinary lenders");
        Ok(world, new BorrowForFirm(firm.Number, world.Firms.LoanFor(firm, false).Most, false));
        CreditOffer offer = world.ReserveOfferFor(firm);
        Money cash = world.Firms.CashOf(firm);
        if (offer.Approved)
        {
            Ok(world, new AskReserveForFirm(firm.Number, offer.Most));
            Assert.Equal(cash + offer.Most, world.Firms.CashOf(firm));
            Assert.Equal(offer.Most, firm.Emergency);
            Refused(Do(world, new MoveFirmMoney(firm.Number, Money.FromUnits(100), false)), "Central Bank");
            Days(world, 70);
            Assert.True(firm.Emergency < offer.Most);
            Assert.Equal(firm.Emergency, world.LoanOf(BorrowerKind.Firm, firm.Number)!.Left);
            SaveAndGoOn(world);
            OwnerOk(world, new CallLoan(world.LoanOf(BorrowerKind.Firm, firm.Number)!.Number));
            Days(world, 2);
            Assert.Null(world.LoanOf(BorrowerKind.Firm, firm.Number));
        }
        else Assert.True(offer.Refusal.Length > 0);
        OwnerOk(world, new SetCreditStop(BorrowerKind.Firm, firm.Number, true));
        Refused(Do(world, new AskReserveForFirm(firm.Number, Money.FromUnits(1_000))), "does not lend to you");
    }

    [Fact]
    public void Somebody_banks_turn_away_can_borrow_on_a_lot_and_loses_it_by_not_paying()
    {
        GameWorld world = TestPack.NewWorld(1, new RunRules { Surprises = false, StartingCash = Money.FromUnits(400_000) });
        Holding? lot = null;
        for (int n = 0; n < world.Estate.Map.Neighborhoods.Count && lot == null; n++)
        {
            foreach (Tycoon.Sim.Property.Lot ground in world.Estate.Lots.In(n))
            {
                Holding item = world.Estate.Of(ground);
                if (item.Building < 0 || item.Owner != null || !world.Estate.ListingOf(item).ForSale || world.Estate.AuctionOf(item.Lot) != null) continue;
                if (world.Estate.ListingOf(item).Asking > Money.FromUnits(350_000)) continue;
                lot = item;
                break;
            }
        }
        Money price = world.Estate.ListingOf(lot!).Asking;
        Ok(world, new BuyLot(lot!.Lot, price, Money.Zero, 30, false));
        lot = world.Estate.Find(lot.Lot)!;
        OwnerOk(world, new CorrectScore(world.Player, -300));
        Assert.Equal(CreditBand.Poor, world.Life.ScoreOf(world.PlayerPerson, world.Today).Band);
        CreditOffer offer = world.ReserveOfferFor(world.PlayerPerson, lot);
        Assert.True(offer.Approved, offer.Refusal);
        Refused(Do(world, new AskReserveForLot(lot.Lot, offer.Most + Money.FromUnits(1_000))), "up to");
        Money cash = world.GetAccount(world.PlayerCash).Balance;
        Ok(world, new AskReserveForLot(lot.Lot, offer.Most));
        Assert.Equal(cash + offer.Most, world.GetAccount(world.PlayerCash).Balance);
        Refused(Do(world, new AskReserveForLot(lot.Lot, Money.FromUnits(1_000))), "already a loan");
        SaveAndGoOn(world, 40);
        ReserveLoan loan = world.Reserve.Loans.Single();
        Assert.True(loan.Left < loan.Lent);

        OwnerOk(world, new CallLoan(loan.Number));
        Days(world, 1);
        OwnerOk(world, new TakeBack(world.Player, world.GetAccount(world.PlayerCash).Balance));
        Days(world, 400);
        Assert.DoesNotContain(world.Reserve.Loans, other => other.Number == loan.Number); // Companies in trouble may have loans there too.
        Assert.NotEqual(world.Player, world.Estate.Find(lot.Lot)?.Owner);
    }

    // ---- The owner's tools ---------------------------------------------------------------------------------

    [Fact]
    public void Owner_tools_need_the_right_role_a_reason_and_a_day_between_heavy_steps()
    {
        GameWorld world = World(broker: false);
        Refused(Do(world, new OwnerAction(OwnerReason.Test, new SetBaseRate(Fix.Ratio(5, 100)))), "Only the game's owner");
        Refused(Do(world, new SetCreditStop(BorrowerKind.Person, 0, false)), "does not know");
        Refused(ByOwner(world, new SetBaseRate(Fix.Ratio(5, 100)), default), "reason");
        Refused(world.Submit(world.GameOwner, 50, new SetBaseRate(Fix.Ratio(5, 100))), "reason");
        Refused(world.Submit(world.GameOwner, 51, new PlaceOrder("peach", TradeSide.Buy, TradeType.Market, 5, 0, false)), "Only people");
        Refused(ByOwner(world, new PayTaxes()), "not one of the owner's tools");
        Refused(ByOwner(world, new SetBaseRate(Fix.FromInt(3))), "between");
        OwnerOk(world, new SetBaseRate(Fix.Ratio(5, 100)));
        Refused(ByOwner(world, new SetBaseRate(Fix.Ratio(6, 100))), "last game day");
        Days(world, 1);
        OwnerOk(world, new SetBaseRate(Fix.Ratio(6, 100)));
        OwnerOk(world, new SetTaxRate(TaxRateKind.Corporate, 0, Fix.Ratio(25, 100)));
        Assert.Contains(world.Reserve.Notices, n => n.Text.Contains("tax on company profit is now 25%"));
        Assert.True(world.Reserve.OwnerActed);

        // Roles: a moderator can only stop accounts, an admin cannot hand out rights, and nobody becomes an owner.
        Refused(ByOwner(world, new GrantRole(world.Player, Role.Owner)), "Choose player");
        OwnerOk(world, new GrantRole(world.Player, Role.Moderator));
        Refused(Do(world, new OwnerAction(OwnerReason.Test, new SetRatePolicy(true))), "Only the game's owner");
        Good(Do(world, new OwnerAction(OwnerReason.RulesBroken, new SetAccountState(world.Player, AccountState.Open))));
        Days(world, 1);
        OwnerOk(world, new GrantRole(world.Player, Role.Admin));
        Good(Do(world, new OwnerAction(OwnerReason.Test, new SetRatePolicy(true))));
        Refused(Do(world, new OwnerAction(OwnerReason.Test, new GrantRole(world.Player, Role.Player))), "Only the owner");
        SaveAndGoOn(world, 3);
        Assert.True(Replay.FromJson(Replay.Record(world).ToJson()).Run(TestPack.Modern.Settings).Matched);
    }

    /// <summary>Justin gives up to $100 trillion at a time. However often that is done, every cent can still be counted.</summary>
    [Fact]
    public void The_largest_gifts_and_loans_stop_before_money_can_no_longer_be_counted()
    {
        GameWorld world = World(broker: false);
        // Gifts are new money that nobody owes, so they are not on the Central Bank's books and the usual check does not fit.
        void Pass(int days)
        {
            for (int hour = 0; hour < days * GameClock.TicksPerDay; hour++) world.Tick();
            world.TakeEvents();
        }

        Money most = Money.FromUnits(100_000_000_000_000);
        Refused(ByOwner(world, new GiveMoney(world.Player, most + Money.FromCents(1))), "up to $100,000,000,000,000.00");
        OwnerOk(world, new GiveMoney(world.Player, most));
        Refused(ByOwner(world, new GiveMoney(world.Player, most)), "already used");

        // Borrowed money counts too, also after it has left the bank account.
        Ok(world, new OpenBrokerage(most));
        int loans = 0;
        CommandResult last;
        while ((last = ByOwner(world, new LendByHand(BorrowerKind.Person, world.Player.Value, most, Fix.Zero))).Accepted)
        {
            Ok(world, new MoveBrokerageCash(most, true));
            Assert.True(++loans < 110, "Loans never stop.");
            Pass(1);
        }
        Assert.Contains("a fortune of $10,000 trillion", last.Message);
        Assert.InRange(loans, 97, 99);
        Pass(60);
        Assert.Equal(Money.Zero, world.LedgerSum());
        SaveFile save = SaveFile.FromBytes(SaveFile.Create(new SaveHeader { RunId = "test", EraId = "modern", EraName = "Modern", GameDate = world.Today }, world, new RunRecord(), false).ToBytes());
        Assert.Equal(world.StateHash(), save.Restore(TestPack.Modern).StateHash());
    }

    [Fact]
    public void Accounts_can_be_frozen_suspended_and_corrected()
    {
        GameWorld world = World(cash: 100_000);
        int score = world.Life.ScoreOf(world.PlayerPerson, world.Today).Value;
        OwnerOk(world, new SetAccountState(world.Player, AccountState.Frozen));
        Refused(Do(world, new MoveBrokerageCash(Money.FromUnits(10), true)), "frozen");
        Refused(Do(world, new TransferMoney(world.PlayerCash, world.OutsideAccount, Money.FromUnits(10))), "frozen");
        Ok(world, new SetTaxSaving(true));
        OwnerOk(world, new SetAccountState(world.Player, AccountState.Suspended));
        Refused(Do(world, new SetTaxSaving(false)), "suspended");
        OwnerOk(world, new SetAccountState(world.Player, AccountState.Open));
        Ok(world, new MoveBrokerageCash(Money.FromUnits(10), true));

        OwnerOk(world, new CorrectScore(world.Player, 40));
        Assert.Equal(score + 40, world.Life.ScoreOf(world.PlayerPerson, world.Today).Value);
        Refused(ByOwner(world, new CorrectScore(world.Player, 4_000)), "300");
        Money cash = world.GetAccount(world.PlayerCash).Balance, government = world.GetAccount(world.GovernmentCash).Balance;
        Refused(ByOwner(world, new TakeBack(world.Player, cash + Money.FromUnits(1))), "There is");
        OwnerOk(world, new TakeBack(world.Player, Money.FromUnits(50)));
        Assert.Equal(cash - Money.FromUnits(50), world.GetAccount(world.PlayerCash).Balance);
        Assert.Equal(government + Money.FromUnits(50), world.GetAccount(world.GovernmentCash).Balance);
        Refused(ByOwner(world, new CorrectScore(world.GameOwner, 1)), "does not exist");
    }

    [Fact]
    public void Launches_wait_for_a_yes_when_they_need_one()
    {
        GameWorld world = World();
        OwnerOk(world, new SetLaunchApproval(true));
        for (int day = 0; world.Launches.Count < 2; day++)
        {
            Assert.True(day < 900);
            Days(world, 1);
        }
        Launch first = world.Launches[0], second = world.Launches[1];
        Ok(world, new BidForLaunch(first.Number, 100, first.High));
        Days(world, 40);
        Assert.Contains(first, world.Launches);
        OwnerOk(world, new DecideLaunch(second.Number, false));
        Assert.DoesNotContain(second, world.Launches);
        Assert.True(world.PlayerBroker!.SetAside > Money.Zero);
        SaveAndGoOn(world, 3);
        OwnerOk(world, new DecideLaunch(first.Number, true));
        Days(world, 4);
        Assert.DoesNotContain(first, world.Launches);
        Assert.Equal(Money.Zero, world.PlayerBroker!.SetAside);
        Refused(ByOwner(world, new DecideLaunch(first.Number, true)), "not taking bids");
    }

    [Fact]
    public void Companies_can_be_renamed_and_makers_stopped()
    {
        GameWorld world = World();
        Company company = world.Companies.Find("peach")!, other = world.Companies.Companies.First(c => c != company);
        Refused(ByOwner(world, new RenameCompany("peach", "Quincey", other.Settings.Ticker)), "already uses");
        Refused(ByOwner(world, new RenameCompany("peach", "<b>", "QUIN")), "A name has");
        OwnerOk(world, new RenameCompany("peach", "Quincey", "QUIN"));
        Assert.Equal("Quincey", world.Companies.Find("peach")!.Settings.Name);

        string good = world.Goods.Settings.Goods[0].Id, region = world.Goods.Settings.Regions[0].Id;
        Refused(ByOwner(world, new StopMakers(good, region, Fix.One, 20)), "90%");
        long made = world.Goods.Goods[0].Markets[0].Made;
        OwnerOk(world, new StopMakers(good, region, Fix.Ratio(80, 100), 20));
        Days(world, 2);
        Assert.True(world.Goods.Goods[0].Markets[0].Made < made / 2);
        SaveAndGoOn(world);
        Assert.Equal("Quincey", world.Companies.Find("peach")!.Settings.Name);
    }
}
