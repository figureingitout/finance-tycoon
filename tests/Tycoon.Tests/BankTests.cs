using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Banks: their books, their owners, runs, the Central Bank's supervision and how they end.</summary>
public class BankTests
{
    private static readonly string Region = TestPack.Modern.Settings.Banks!.RegionIds[0];

    private static GameWorld World(ulong seed = 3, long cash = 3_000_000_000, bool whole = false)
    {
        var rules = new RunRules { Surprises = false, StartingCash = Money.FromUnits(cash) };
        return new GameWorld(seed, whole ? TestPack.Modern.Settings : TestPack.Modern.Settings.OnlyBanks(), rules);
    }

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);
    private static CommandResult ByOwner(GameWorld world, Command command) => world.Submit(world.GameOwner, world.Actors.LastNumber(world.GameOwner) + 1, new OwnerAction(OwnerReason.Test, command));

    private static string Good(CommandResult result)
    {
        Assert.True(result.Accepted, result.Message);
        return result.Message;
    }

    private static string Ok(GameWorld world, Command command)
    {
        string message = Good(Do(world, command));
        CheckBooks(world);
        return message;
    }

    private static void Between(Fix value, Fix low, Fix high) => Assert.True(value >= low && value <= high, value + " is not from " + low + " to " + high);
    private static void Between(Money value, Money low, Money high) => Assert.True(value >= low && value <= high, value + " is not from " + low + " to " + high);

    private static void Refused(CommandResult result, string because)
    {
        Assert.False(result.Accepted);
        Assert.Contains(because, result.Message);
    }

    private static List<string> Days(GameWorld world, int days, bool news = false)
    {
        var told = new List<string>();
        for (int hour = 0; hour < days * GameClock.TicksPerDay; hour++)
        {
            world.Tick();
            told.AddRange(world.TakeEvents().Where(e => e.Kind == (news ? GameEventKind.BankNews : GameEventKind.Personal)).Select(e => e.Message));
            if (world.Hour == 7) CheckBooks(world);
        }
        return told;
    }

    /// <summary>No money comes from nowhere, the Central Bank's books hold all of it, and each bank's parts add up.</summary>
    private static void CheckBooks(GameWorld world)
    {
        Assert.Equal(Money.Zero, world.LedgerSum());
        Reserve reserve = world.Reserve;
        Assert.Equal(world.MoneySupply, reserve.Bonds + reserve.LoansLeft() + reserve.SharesCost() + reserve.Losses);
        foreach (Bank bank in world.Banks.Banks)
        {
            Assert.True(world.Banks.CashOf(bank) >= Money.Zero && bank.Insured >= Money.Zero && bank.Uninsured >= Money.Zero && bank.Bonds >= Money.Zero && bank.OwnerLoans >= Money.Zero && bank.Property >= Money.Zero, bank.Name);
            Assert.All(bank.Loans, book => Assert.True(book.Balance >= Money.Zero));
            if (bank.Owner == null) continue;
            Money booked = Money.Zero;
            foreach (OwnerLoan loan in world.Banks.OwnerLoans.Where(loan => loan.Lender == bank.Number)) booked += loan.Booked;
            Assert.Equal(bank.OwnerLoans, booked);
        }
    }

    private static Bank Own(GameWorld world, string size = "community", long capital = 60_000_000)
    {
        Ok(world, new ApplyForBank(size, Region, "Test Bank", Money.FromUnits(capital)));
        Days(world, world.Banks.Settings.FindSize(size)!.ReviewDays + 1);
        return world.Banks.Banks.Single(bank => bank.Owner == world.Player);
    }

    /// <summary>A bank that people know, with the books of one that has been around for long.</summary>
    private static Bank Bought(GameWorld world, string size = "community")
    {
        Bank bank = world.Banks.Banks.First(item => item.Size.Id == size && !item.IsListed && item.Stage == BankStage.Sound && item.TalksFrom <= world.Today);
        Ok(world, new ApplyToBuyBank(bank.Number, world.Banks.WantedFor(bank)));
        Days(world, BankEngine.ReviewToBuy + 1);
        Assert.Equal(world.Player, bank.Owner);
        return bank;
    }

    private static void SaveAndGoOn(GameWorld world, int days = 40)
    {
        SaveFile save = SaveFile.FromBytes(SaveFile.Create(new SaveHeader { RunId = "test", EraId = "modern", EraName = "Modern", GameDate = world.Today }, world, new RunRecord(), false).ToBytes());
        GameWorld copy = save.Restore(world.Settings);
        Assert.Equal(world.StateHash(), copy.StateHash());
        Days(world, days);
        Days(copy, days);
        Assert.Equal(world.StateHash(), copy.StateHash());
    }

    [Fact]
    public void Banks_open_with_books_that_add_up_and_enough_capital()
    {
        GameWorld world = World(whole: true);
        CheckBooks(world);
        BankEngine banks = world.Banks;
        Assert.Equal(23, banks.Banks.Count);
        Assert.Equal(2, banks.Banks.Count(bank => bank.IsListed));
        Assert.Contains(banks.Banks, bank => bank.Name == world.Companies.Find("hartwick")!.Settings.Name);
        foreach (Bank bank in banks.Banks)
        {
            Between(banks.RatioOf(bank), banks.NeededBy(bank), Fix.FromInt(3));
            Assert.True(banks.CapitalOf(bank) >= bank.Size.Capital);
            Assert.True(banks.CashOf(bank) >= banks.ReservesNeeded(bank));
            Assert.Equal(banks.AssetsOf(bank), bank.Deposits + banks.CapitalOf(bank));
        }
        Assert.Equal(banks.Banks.Count, banks.Banks.Select(bank => bank.Name).Distinct().Count());
    }

    [Fact]
    public void Risky_assets_need_more_capital()
    {
        GameWorld world = World();
        BankEngine banks = world.Banks;
        Bank bank = banks.Banks.First(item => item.Size.Id == "regional");
        foreach (LoanBook book in bank.Loans) book.Balance = Money.Zero;
        bank.Bonds = Money.Zero;
        bank.OwnerLoans = Money.FromUnits(1_000_000_000);
        bank.Property = Money.Zero;
        Money cash = banks.CashOf(bank);
        Assert.Equal(Money.FromUnits(4_000_000_000), banks.RiskAssets(bank));
        bank.OwnerLoans = Money.Zero;

        // Even cash counts for something, so that a bank cannot grow without end on safe assets.
        Assert.Equal(cash * Fix.Ratio(40, 100), banks.RiskAssets(bank));
        bank.Of(LoanKind.Mortgage).Balance = Money.FromUnits(200_000_000_000);
        Assert.Equal(Money.FromUnits(100_000_000_000), banks.RiskAssets(bank));
        bank.Of(LoanKind.Business).Balance = Money.FromUnits(10_000_000_000);
        Assert.Equal(Money.FromUnits(110_000_000_000), banks.RiskAssets(bank));
        bank.Insured = banks.AssetsOf(bank) - Money.FromUnits(11_000_000_000);
        bank.Uninsured = Money.Zero;
        Assert.Equal(Fix.Ratio(10, 100), banks.RatioOf(bank));
        Assert.Equal(Money.FromUnits(2_200_000_000), banks.MissingFor(bank, Fix.Ratio(12, 100)));
    }

    [Fact]
    public void Opening_a_bank_takes_money_a_fee_and_time()
    {
        GameWorld world = World(cash: 65_000_000);
        Money before = world.GetAccount(world.PlayerCash).Balance;
        Refused(Do(world, new ApplyForBank("community", Region, "Test Bank", Money.FromUnits(5_000_000))), "at least");
        Refused(Do(world, new ApplyForBank("national", "", "Test Bank", Money.FromUnits(5_000_000_000))), "you need");
        Refused(Do(world, new ApplyForBank("large", "", "Test Bank", Money.FromUnits(50_000_000))), "size");
        Refused(Do(world, new ApplyForBank("community", Region, world.Banks.Banks[0].Name, Money.FromUnits(50_000_000))), "taken");
        Assert.Equal(before, world.GetAccount(world.PlayerCash).Balance);

        Ok(world, new ApplyForBank("community", Region, " Test Bank ", Money.FromUnits(50_000_000)));
        Assert.Equal(before - Money.FromUnits(250_000), world.GetAccount(world.PlayerCash).Balance);
        Refused(Do(world, new ApplyForBank("community", Region, "Second Bank", Money.FromUnits(50_000_000))), "already waiting");
        SaveAndGoOn(world, 60);
        Assert.DoesNotContain(world.Banks.Banks, bank => bank.Owner != null);
        List<string> told = Days(world, 31);
        Assert.Contains(told, text => text.Contains("said yes"));
        Bank bank = world.Banks.Banks.Single(item => item.Owner == world.Player);
        Assert.Equal("Test Bank", bank.Name);
        Assert.Equal(1, bank.Branches);
        Assert.Equal(Bank.HoursNeeded, bank.OwnerHours);
        Between(world.Banks.CapitalOf(bank), Money.FromUnits(49_000_000), Money.FromUnits(50_100_000));
        Assert.True(world.BankWorth(world.PlayerPerson) > Money.FromUnits(45_000_000));
        SaveAndGoOn(world);
    }

    [Fact]
    public void Without_the_money_on_the_day_the_answer_waits_and_then_ends()
    {
        GameWorld world = World(cash: 60_000_000);
        Ok(world, new ApplyForBank("community", Region, "Test Bank", Money.FromUnits(50_000_000)));
        Good(ByOwner(world, new TakeBack(world.Player, Money.FromUnits(40_000_000))));
        Assert.Contains(Days(world, 92), text => text.Contains("says yes") && text.Contains("waits until"));
        Assert.True(world.Banks.Applications.Single().WaitsForMoney);
        Assert.Contains(Days(world, BankEngine.DaysForMoney + 1), text => text.Contains("did not come in time"));
        Assert.Empty(world.Banks.Applications);
    }

    [Fact]
    public void A_bad_past_can_be_made_up_for_with_more_capital()
    {
        GameWorld world = World();
        BankSize size = world.Banks.Settings.Sizes[0];
        int clean = world.BankPointsOf(world.PlayerPerson);
        Money usual = world.Banks.CapitalFor(size, clean);
        world.PlayerPerson.Credit.Bankruptcies.Add(new BankruptcyReport(world.Today, Money.FromUnits(1), Money.Zero, Money.Zero));
        world.Banks.Marks.Add(new OwnerMark(world.Player, world.Today, 3, "A bank failed."));
        Assert.Equal(clean + 6, world.BankPointsOf(world.PlayerPerson));
        Money more = world.Banks.CapitalFor(size, clean + 6);
        Assert.True(more > usual);
        Refused(Do(world, new ApplyForBank("community", Region, "Test Bank", usual)), "at least");
        Ok(world, new ApplyForBank("community", Region, "Test Bank", more * Fix.Ratio(12, 10)));
    }

    [Fact]
    public void Buying_a_bank_needs_a_fair_price_and_a_yes()
    {
        GameWorld world = World();
        Bank bank = world.Banks.Banks.First(item => item.Size.Id == "community");
        Money value = world.Banks.ValueOf(bank);
        Refused(Do(world, new ApplyToBuyBank(bank.Number, value * Fix.Ratio(1, 2))), "said no");
        Refused(Do(world, new ApplyToBuyBank(bank.Number, world.Banks.WantedFor(bank))), "talk again");
        Refused(Do(world, new ApplyToBuyBank(world.Banks.Banks.First(item => item.IsListed).Number, value)), "stock market");
        Refused(Do(world, new SetBankBoss(bank.Number, 1)), "do not own");
        Bank other = Bought(world, "community");
        Assert.NotEqual(bank, other);
        Assert.Equal(2, other.ManagerLevel);
        Assert.True(world.BankWorth(world.PlayerPerson) > Money.Zero);
        SaveAndGoOn(world);
    }

    [Fact]
    public void The_plan_changes_what_savers_bring_and_borrowers_want()
    {
        GameWorld world = World();
        Bank bank = Bought(world);
        BankEngine banks = world.Banks;
        BankPlan usual = BankPlan.Usual, plan = usual;
        plan.DepositExtra = Fix.Ratio(1, 100);
        Assert.True(banks.DepositsWanted(bank, plan) > banks.DepositsWanted(bank, usual) * Fix.Ratio(12, 10));
        plan.Fees = Fix.FromInt(2);
        Assert.True(banks.DepositsWanted(bank, plan) < banks.DepositsWanted(bank, usual) * Fix.Ratio(12, 10));
        plan = usual;
        plan.SetExtra(LoanKind.Mortgage, Fix.Ratio(2, 100));
        Assert.True(banks.LoansWanted(bank, plan, LoanKind.Mortgage) < banks.LoansWanted(bank, usual, LoanKind.Mortgage));
        Assert.True(banks.NewRate(plan, LoanKind.Mortgage) > banks.NewRate(usual, LoanKind.Mortgage));
        plan.LowestBand = 1;
        Assert.True(banks.NewLoss(plan, LoanKind.Personal) > banks.NewLoss(usual, LoanKind.Personal) * Fix.Ratio(12, 10));
        Assert.True(banks.LoansWanted(bank, plan, LoanKind.Personal) > banks.LoansWanted(bank, usual, LoanKind.Personal));

        plan = usual;
        plan.Mortgage = 60;
        Refused(Do(world, new SetBankPlan(bank.Number, plan, false)), "100%");
        plan.Business = 25;
        Ok(world, new SetBankPlan(bank.Number, plan, false));
        Assert.Equal(60, bank.Plan.Mortgage);
        Days(world, 200);
        Assert.Equal(60, bank.Plan.Mortgage); // Nobody else touches it.
        Ok(world, new SetBankPlan(bank.Number, plan, true));
        Days(world, 100);
        Assert.NotEqual(60, bank.Plan.Mortgage);
    }

    /// <summary>Careful, balanced or aggressive sets everything else, and whoever sets a rate by hand is on their own again.</summary>
    [Fact]
    public void One_choice_sets_the_whole_plan()
    {
        GameWorld world = World();
        Bank bank = Bought(world);
        Assert.Equal(BankStyle.Own, bank.Style);
        Refused(Do(world, new SetBankStyle(bank.Number, BankStyle.Own)), "careful, balanced or aggressive");
        Refused(Do(world, new SetBankStyle(world.Banks.Banks.First(item => item.Owner == null).Number, BankStyle.Careful)), "");

        var outlooks = new List<BankOutlook>();
        foreach (BankStyle style in BankEngine.Styles)
        {
            BankPlan foreseen = world.Banks.PlanFor(bank, style);
            outlooks.Add(world.Banks.OutlookOf(bank, foreseen, style));
            Ok(world, new SetBankStyle(bank.Number, style));
            Assert.Equal(style, bank.Style);
            Assert.Equal(PlanControl.Manager, bank.Control);
            Assert.True(bank.Plan.Same(foreseen));
        }
        for (int i = 1; i < outlooks.Count; i++)
        {
            Assert.True(outlooks[i].Normal > outlooks[i - 1].Normal, "More risk brings more in a normal year.");
            Assert.True(outlooks[i].Crisis < outlooks[i - 1].Crisis, "And less in a deep crisis.");
        }
        Assert.True(world.Banks.PlanFor(bank, BankStyle.Careful).LowestBand > world.Banks.PlanFor(bank, BankStyle.Aggressive).LowestBand);

        // Who wants to be asked is still asked after choosing another way.
        Ok(world, new SetBankControl(bank.Number, PlanControl.Asks));
        Ok(world, new SetBankStyle(bank.Number, BankStyle.Balanced));
        Assert.Equal((BankStyle.Balanced, PlanControl.Asks), (bank.Style, bank.Control));

        BankPlan mine = bank.Plan;
        mine.Fees += Fix.Ratio(10, 100);
        Ok(world, new SetBankPlan(bank.Number, mine, false));
        Assert.Equal(BankStyle.Own, bank.Style);
        Ok(world, new SetBankStyle(bank.Number, BankStyle.Careful));
        Ok(world, new SetBankControl(bank.Number, PlanControl.Owner));
        Assert.Equal(BankStyle.Own, bank.Style);
    }

    /// <summary>Nobody has to look after a bank that runs in one of the three ways: it stays above the rules and passes its exam.</summary>
    [Theory]
    [InlineData(BankStyle.Careful)]
    [InlineData(BankStyle.Balanced)]
    public void A_bank_left_alone_passes_its_exam(BankStyle style)
    {
        GameWorld world = World();
        Bank bank = Bought(world);
        Ok(world, new SetBankStyle(bank.Number, style));
        Days(world, 500);
        Assert.Equal(style, bank.Style);
        Assert.Equal(BankStage.Sound, bank.Stage);
        Assert.True(Money.FromCents(bank.Reports.Sum(report => report.Profit.Cents)) > Money.Zero);
        Assert.Equal(Money.Zero, bank.LastYear(report => report.Fines));
    }

    [Fact]
    public void A_bank_manager_asks_first()
    {
        GameWorld world = World();
        Bank bank = Bought(world);
        Assert.Equal(PlanControl.Asks, bank.Control);
        BankPlan mine = bank.Plan;
        int branches = bank.Branches;
        for (int day = 0; day < 200 && !bank.HasIdea; day++) Days(world, 1);
        Assert.True(bank.HasIdea);
        Assert.True(bank.Plan.Same(mine));
        Assert.Equal(branches, bank.Branches);
        BankPlan idea = bank.Idea;
        Ok(world, new AnswerBankIdea(bank.Number, true));
        Assert.True(bank.Plan.Same(idea) && !bank.HasIdea);
        Refused(Do(world, new AnswerBankIdea(bank.Number, false)), "Nothing is waiting");
        Ok(world, new SetBankControl(bank.Number, PlanControl.Owner));
        Days(world, 200);
        Assert.True(bank.Plan.Same(idea) && !bank.HasIdea);
        SaveAndGoOn(world);
    }

    [Fact]
    public void Money_in_is_capital_and_money_out_stops_at_the_buffer()
    {
        GameWorld world = World();
        Bank bank = Bought(world);
        BankEngine banks = world.Banks;
        Money capital = banks.CapitalOf(bank);
        Ok(world, new MoveBankMoney(bank.Number, Money.FromUnits(50_000_000), true));
        Assert.Equal(capital + Money.FromUnits(50_000_000), banks.CapitalOf(bank));
        Assert.Equal(Money.Zero, banks.NotCounted(bank));
        Money most = banks.MostOut(bank);
        Assert.True(most > Money.Zero);
        Refused(Do(world, new MoveBankMoney(bank.Number, most + Money.FromUnits(1), false)), "up to");
        Ok(world, new MoveBankMoney(bank.Number, most, false));
        Assert.True(banks.RatioOf(bank) >= banks.NeededBy(bank));
        Refused(Do(world, new TransferMoney(world.PlayerCash, bank.Account, Money.FromUnits(5))), "its own page");
        Refused(Do(world, new MoveBankMoney(bank.Number, Money.Zero, true)), "above");
    }

    [Fact]
    public void A_bank_may_lend_its_owner_far_more_than_its_capital_but_must_hold_capital_behind_it()
    {
        GameWorld world = World();
        Bank bank = Bought(world);
        BankEngine banks = world.Banks;
        Ok(world, new MoveBankMoney(bank.Number, Money.FromUnits(500_000_000), true));
        Days(world, 1);
        bank.Bonds += bank.Lent; // Hardly any risk, and much that could be sold.
        foreach (LoanBook book in bank.Loans) book.Balance = Money.Zero;
        Money more = Money.FromUnits(5_000_000_000); // Enough cash that only capital sets the limit.
        bank.Insured += more;
        bank.Bonds += more;
        Money most = banks.MostToOwner(bank), capital = banks.CapitalOf(bank);
        Assert.True(most > capital, most + " of " + capital);
        Refused(Do(world, new BorrowFromBank(bank.Number, most + Money.FromUnits(1), 60)), "allow up to");
        Refused(Do(world, new BorrowFromBank(bank.Number, most, 3)), "months");
        Money before = world.GetAccount(world.PlayerCash).Balance;
        Ok(world, new BorrowFromBank(bank.Number, most, 60));
        Assert.Equal(before + most, world.GetAccount(world.PlayerCash).Balance);
        Between(banks.CapitalOf(bank), capital * Fix.Ratio(95, 100), capital); // Bonds may bring less than the books said.
        Between(banks.RatioOf(bank), banks.NeededBy(bank) - Fix.Ratio(1, 10_000), banks.NeededBy(bank) + Fix.Ratio(1, 1000));
        Assert.Equal(Money.Zero, Money.FromCents(banks.MostToOwner(bank).Cents / 100_000_000));

        // Putting the borrowed money back in does not make room for the next loan.
        Ok(world, new MoveBankMoney(bank.Number, most, true));
        Assert.Equal(most, banks.NotCounted(bank));
        Assert.True(banks.MostToOwner(bank) < Money.FromUnits(1_000_000));
        SaveAndGoOn(world, 70);
        Assert.True(banks.OwnerLoans.Single().Left < most);
        Assert.True(banks.NotCounted(bank) <= banks.OwnerLoans.Single().Left);
    }

    [Fact]
    public void Borrowing_from_an_own_bank_does_not_make_it_worth_more_than_the_interest_paid()
    {
        Money[] After(bool borrow)
        {
            GameWorld world = World();
            Bank bank = Bought(world);
            Ok(world, new MoveBankMoney(bank.Number, Money.FromUnits(60_000_000), true));
            Days(world, 1);
            if (borrow) Ok(world, new BorrowFromBank(bank.Number, world.Banks.MostToOwner(bank) * Fix.Ratio(9, 10), 120));
            Days(world, 700);
            Money during = world.NetWorthOf(world.PlayerPerson);
            if (borrow) Ok(world, new PayDebt(world.Banks.OwnerLoans.Single().Account, Money.FromUnits(2_000_000_000)));
            Days(world, 1);
            Assert.Empty(world.Banks.OwnerLoans);
            return new[] { during, world.NetWorthOf(world.PlayerPerson), world.Banks.ValueOf(bank) };
        }
        Money[] quiet = After(false), circle = After(true);
        Money little = quiet[2] * Fix.Ratio(5, 100);
        Assert.True(circle[0] <= quiet[0] + little, circle[0] + " with the loan, " + quiet[0] + " without");
        Assert.True(circle[1] <= quiet[1] + little, circle[1] + " after the loan, " + quiet[1] + " without");
    }

    [Fact]
    public void Capital_that_a_bank_does_not_need_is_worth_nearly_what_it_is_and_no_more()
    {
        GameWorld world = World();
        Bank bank = Bought(world);
        Money before = world.Banks.ValueOf(bank), more = Money.FromUnits(300_000_000);
        Ok(world, new MoveBankMoney(bank.Number, more, true));
        Between(world.Banks.ValueOf(bank) - before, more * Fix.Ratio(85, 100), more * Fix.Ratio(95, 100));
    }

    [Fact]
    public void New_branches_are_paid_with_bonds_when_there_is_too_little_cash()
    {
        GameWorld world = World();
        Bank bank = Own(world);
        Days(world, 40);
        Money price = world.Banks.BranchPriceFor(bank.Size) * Fix.FromInt(5);
        Assert.True(world.Banks.CashOf(bank) < price && bank.Bonds > price);
        Ok(world, new ChangeBranches(bank.Number, 5));
        Assert.Equal(6, bank.Branches);
    }

    [Fact]
    public void The_owner_pays_interest_to_the_bank_and_missed_payments_cost_it()
    {
        GameWorld world = World();
        Bank bank = Bought(world);
        BankEngine banks = world.Banks;
        Ok(world, new MoveBankMoney(bank.Number, Money.FromUnits(100_000_000), true));
        Ok(world, new BorrowFromBank(bank.Number, Money.FromUnits(20_000_000), 24));
        Days(world, 65);
        OwnerLoan loan = banks.OwnerLoans.Single();
        Assert.True(loan.Left < Money.FromUnits(19_500_000));
        Assert.Equal(loan.Left, loan.Booked);
        Assert.Contains(world.PlayerPerson.Credit.Accounts, account => account.Kind == CreditKind.BankLoan && account.Balance == loan.Left);

        // Without money the debt stays, and after three months the bank stops counting on all of it.
        Good(ByOwner(world, new TakeBack(world.Player, world.GetAccount(world.PlayerCash).Balance)));
        Days(world, 170);
        loan = banks.OwnerLoans.Single();
        Assert.True(loan.Booked < loan.Left);
        Refused(Do(world, new BorrowFromBank(bank.Number, Money.FromUnits(1_000), 24)), "overdue");
    }

    [Fact]
    public void Losses_start_a_run_and_new_capital_ends_it()
    {
        GameWorld world = World();
        Bank bank = Bought(world);
        BankEngine banks = world.Banks;
        bank.Of(LoanKind.Business).Balance = bank.Of(LoanKind.Business).Balance - banks.CapitalOf(bank) * Fix.Ratio(55, 100);
        bank.Current.Losses = banks.CapitalOf(bank);
        Money deposits = bank.Deposits;
        List<string> told = Days(world, 12);
        Assert.Contains(told, text => text.StartsWith("People are taking their money out", StringComparison.Ordinal));
        Assert.True(bank.Trust < BankEngine.RunBelow);
        Assert.True(bank.Deposits < deposits * Fix.Ratio(97, 100));
        Assert.True(bank.Stage >= BankStage.Limited);
        Refused(Do(world, new BorrowFromBank(bank.Number, Money.FromUnits(1), 12)), "too little capital");
        SaveAndGoOn(world, 2);
        Ok(world, new MoveBankMoney(bank.Number, banks.MissingFor(bank, banks.NeededBy(bank)) * Fix.Ratio(13, 10), true));
        told = Days(world, 60);
        Assert.Contains(told, text => text.EndsWith("the run is over.", StringComparison.Ordinal));
        Assert.Equal(BankStage.Sound, bank.Stage);
    }

    [Fact]
    public void A_bank_short_of_cash_sells_bonds_and_then_asks_the_Central_Bank()
    {
        GameWorld world = World();
        Bank bank = Bought(world);
        BankEngine banks = world.Banks;
        foreach (Bank other in banks.Banks) if (other != bank) other.Stage = BankStage.Warned; // Nobody else lends.
        bank.Of(LoanKind.Mortgage).Balance += bank.Bonds - Money.FromUnits(1_000_000);
        bank.Bonds = Money.FromUnits(1_000_000);
        Money room = banks.WindowRoom(bank);
        Assert.True(room > Money.Zero);
        BankPlan plan = bank.Plan;
        plan.DepositExtra = Fix.Ratio(-3, 100);
        plan.Fees = Fix.FromInt(3);
        Ok(world, new SetBankPlan(bank.Number, plan, false));
        bank.Trust = Fix.Zero; // Something people heard.
        for (int day = 0; day < 200 && bank.Emergency == Money.Zero && banks.Find(bank.Number) != null; day++) Days(world, 1);
        Assert.True(bank.Emergency > Money.Zero);
        Assert.Equal(Money.Zero, bank.Bonds);
        ReserveLoan loan = world.Reserve.Loans.Single(item => item.Kind == BorrowerKind.Bank && item.Borrower == bank.Number);
        Assert.Equal(bank.Emergency, loan.Left);
        Assert.True(bank.EmergencyRate > world.Macro.BaseRate);
        Assert.True(banks.CashOf(bank) >= Money.Zero);
        SaveAndGoOn(world, 5);
        Ok(world, new MoveBankMoney(bank.Number, Money.FromUnits(500_000_000), true));
        Ok(world, new RepayReserveForBank(bank.Number, Money.FromUnits(500_000_000)));
        Days(world, 2);
        Assert.Equal(Money.Zero, bank.Emergency);
        Assert.DoesNotContain(world.Reserve.Loans, item => item.Kind == BorrowerKind.Bank && item.Borrower == bank.Number);

        // Someone the Central Bank refuses gets nothing.
        Good(ByOwner(world, new SetCreditStop(BorrowerKind.Bank, bank.Number, true)));
        Refused(Do(world, new AskReserveForBank(bank.Number, Money.FromUnits(1_000))), "does not lend");
    }

    [Fact]
    public void Too_little_cash_for_long_stops_new_lending()
    {
        GameWorld world = World();
        Bank bank = Bought(world);
        foreach (Bank other in world.Banks.Banks) if (other != bank) other.Stage = BankStage.Warned;
        Good(ByOwner(world, new SetCreditStop(BorrowerKind.Bank, bank.Number, true)));
        bank.Of(LoanKind.Mortgage).Balance += bank.Bonds;
        bank.Bonds = Money.Zero;
        Good(ByOwner(world, new SetBankRules(Fix.Ratio(8, 100), Fix.Ratio(25, 1000), Fix.Ratio(30, 100), Money.FromUnits(250_000), false)));
        List<string> told = Days(world, BankEngine.DaysShort + 2);
        Assert.Contains(told, text => text.Contains("too little cash"));
        Assert.Equal(BankStage.Limited, bank.Stage);
    }

    [Fact]
    public void The_stress_test_sees_risk_and_weak_controls_cost_a_fine()
    {
        GameWorld world = World();
        Bank bank = Bought(world);
        BankEngine banks = world.Banks;
        Fix before = banks.StressTest(bank);
        Assert.True(before < banks.RatioOf(bank));
        foreach (LoanBook book in bank.Loans) book.Loss *= Fix.FromInt(4);
        Fix after = banks.StressTest(bank);
        Assert.True(after < before);
        bank.ControlScore = Fix.FromInt(30);
        Good(ByOwner(world, new DecideBank(bank.Number, BankStep.Examine)));
        Assert.True(bank.HasStress);
        Assert.True(bank.ExtraBuffer > Fix.Zero);
        Assert.True(bank.Current.Fines > Money.Zero);
        Assert.Equal(1, banks.MarkPoints(world.Player));
        Assert.Contains("Fine", bank.Notes.Last().Text);
        Assert.Equal(banks.Rules.Lowest + banks.Rules.Buffer + bank.ExtraBuffer, banks.NeededBy(bank));
    }

    [Fact]
    public void The_Central_Bank_orders_new_money_takes_over_and_gives_the_bank_back()
    {
        GameWorld world = World();
        Bank bank = Bought(world);
        BankEngine banks = world.Banks;
        bank.Of(LoanKind.Mortgage).Balance -= banks.CapitalOf(bank) - banks.RiskAssets(bank) * Fix.Ratio(5, 100);
        Days(world, 1);
        Assert.Equal(BankStage.MustRaise, bank.Stage);
        Assert.Equal(BankEngine.DaysToRaise - 1, bank.RaiseBy.DayNumber - world.Today.DayNumber);
        Good(ByOwner(world, new DecideBank(bank.Number, BankStep.TakeOver)));
        Assert.Equal(BankStage.Managed, bank.Stage);
        Refused(Do(world, new SetBankPlan(bank.Number, BankPlan.Usual, false)), "runs this bank");
        Assert.Equal(0, bank.OwnerHours);
        Ok(world, new MoveBankMoney(bank.Number, banks.MissingFor(bank, banks.NeededBy(bank)) * Fix.Ratio(12, 10), true));
        Days(world, 2);
        Assert.Equal(BankStage.Managed, bank.Stage); // By hand it stays so until it is given back.
        Good(ByOwner(world, new DecideBank(bank.Number, BankStep.GiveBack)));
        Days(world, 1);
        Assert.Equal(BankStage.Sound, bank.Stage);
        Assert.Equal(2, banks.MarkPoints(world.Player));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_failed_bank_is_taken_over_or_paid_out_in_order(bool buyer)
    {
        GameWorld world = World();
        Bank bank = Bought(world);
        BankEngine banks = world.Banks;
        if (!buyer) foreach (Bank other in banks.Banks) if (other != bank) other.Trust = Fix.Ratio(70, 100);
        Good(ByOwner(world, new LendByHand(BorrowerKind.Bank, bank.Number, Money.FromUnits(10_000_000), Fix.Ratio(5, 100))));
        bank.Of(LoanKind.Business).Balance = Money.Zero;
        bank.Of(LoanKind.Personal).Balance = Money.Zero;
        bank.Of(LoanKind.Mortgage).Balance *= Fix.Ratio(70, 100);
        Money insured = bank.Insured, uninsured = bank.Uninsured;
        List<string> told = Days(world, 1);
        Assert.Null(banks.Find(bank.Number));
        BankFailure report = banks.Failures.Last();
        Assert.Equal(buyer ? BankEnd.Sold : BankEnd.Closed, report.End);
        Assert.Equal(Money.Zero, report.CentralBankLost);
        Assert.Equal(Money.Zero, report.OwnerGot);
        Assert.Contains(told, text => text.Contains("has failed") && text.Contains("Nothing was left"));
        if (buyer) Assert.Equal(Money.Zero, report.SaversLost);
        else
        {
            Assert.True(report.SaversLost > Money.Zero);
            Assert.True(report.FromInsurance == Money.Zero || report.SaversLost > uninsured * Fix.Ratio(80, 100)); // Insured savers come first.
            Assert.True(insured > Money.Zero);
        }
        Assert.Equal(3, banks.MarkPoints(world.Player));
        Assert.True(banks.Worry > Fix.Zero);
        Assert.Equal(Money.Zero, world.BankWorth(world.PlayerPerson));
        SaveAndGoOn(world);
    }

    [Fact]
    public void A_rescue_costs_the_owner_nine_tenths_which_can_be_bought_back()
    {
        GameWorld world = World(cash: 400_000_000_000);
        Bank bank = Bought(world, "regional");
        BankEngine banks = world.Banks;
        bank.Of(LoanKind.Business).Balance -= banks.CapitalOf(bank) - banks.RiskAssets(bank) * Fix.Ratio(3, 100);
        Good(ByOwner(world, new DecideBank(bank.Number, BankStep.Rescue)));
        Assert.Equal(Fix.Ratio(10, 100), bank.OwnerPart);
        Assert.Contains(world.Reserve.Stakes, stake => stake.Bank == bank.Number && stake.Cost > Money.Zero);
        CheckBooks(world);
        SaveAndGoOn(world, 3);
        Assert.Equal(BankStage.Sound, bank.Stage);
        Refused(Do(world, new SellBank(bank.Number)), "owns most of it");
        Money price = banks.BuyBackPrice(bank);
        Assert.True(price > Money.Zero);
        Ok(world, new BuyBackBank(bank.Number));
        Assert.Equal(Fix.One, bank.OwnerPart);
        Assert.DoesNotContain(world.Reserve.Stakes, stake => stake.Bank == bank.Number);
        Days(world, 95);
    }

    [Fact]
    public void Without_a_buy_back_the_Central_Bank_sells_the_bank_after_three_years()
    {
        GameWorld world = World(cash: 400_000_000_000);
        Bank bank = Bought(world, "regional");
        Ok(world, new BorrowFromBank(bank.Number, Money.FromUnits(1_000_000), 120));
        bank.Of(LoanKind.Business).Balance -= world.Banks.CapitalOf(bank) - world.Banks.RiskAssets(bank) * Fix.Ratio(3, 100);
        Good(ByOwner(world, new DecideBank(bank.Number, BankStep.Rescue)));
        List<string> told = Days(world, 3 * 365 + 40);
        Assert.Contains(told, text => text.Contains("for your tenth"));
        Assert.Null(bank.Owner);
        Assert.Equal(Fix.One, bank.OwnerPart);
        Assert.Empty(world.Banks.OwnerLoans);
        Assert.Empty(world.Reserve.Stakes);
        Assert.Contains(world.PlayerPerson.Credit.Accounts, account => account.Kind == CreditKind.BankLoan && !account.IsClosed); // Still owed, to someone else.
    }

    [Fact]
    public void Selling_a_bank_pays_the_owner_and_settles_the_tax()
    {
        GameWorld world = World();
        Bank bank = Bought(world);
        Ok(world, new BorrowFromBank(bank.Number, Money.FromUnits(100_000), 12));
        Refused(Do(world, new SellBank(bank.Number)), "pay back");
        Ok(world, new PayDebt(world.Banks.OwnerLoans.Single().Account, Money.FromUnits(200_000)));
        Days(world, 1);
        Assert.Empty(world.Banks.OwnerLoans);
        Money price = world.Banks.QuickPrice(bank), before = world.GetAccount(world.PlayerCash).Balance, basis = bank.Basis;
        Ok(world, new SellBank(bank.Number));
        Assert.Equal(before + price, world.GetAccount(world.PlayerCash).Balance);
        Assert.Null(bank.Owner);
        Assert.Equal(price - basis, world.Taxes.FileOf(world.Player).Year.ShortGains);

        Bank second = Bought(world, "community");
        Ok(world, new OfferBank(second.Number, Money.FromUnits(1)));
        Assert.Contains(Days(world, 90), text => text.StartsWith("You sold " + second.Name, StringComparison.Ordinal));
    }

    [Fact]
    public void A_bank_can_grow_into_the_next_size()
    {
        GameWorld world = World();
        Bank bank = Bought(world);
        Refused(Do(world, new ApplyForBankSize(bank.Number)), "needs");
        Ok(world, new MoveBankMoney(bank.Number, Money.FromUnits(600_000_000), true));
        Ok(world, new ChangeBranches(bank.Number, 5));
        Refused(Do(world, new ChangeBranches(bank.Number, 5_000)), "up to");
        Refused(Do(world, new ChangeBranches(bank.Number, int.MinValue)), "stay open");
        int branches = bank.Branches;
        Ok(world, new ChangeBranches(bank.Number, -1));
        Assert.Equal(branches - 1, bank.Branches);
        Ok(world, new ApplyForBankSize(bank.Number));
        Days(world, 122);
        Assert.Equal("regional", bank.Size.Id);
        Ok(world, new RenameBank(bank.Number, "Larger Bank"));
        Assert.Equal("Larger Bank", bank.Name);
    }

    [Fact]
    public void Bankruptcy_takes_the_bank_and_clears_what_the_owner_borrowed_from_it()
    {
        GameWorld world = World();
        Bank bank = Bought(world);
        Ok(world, new MoveBankMoney(bank.Number, Money.FromUnits(400_000_000), true));
        Ok(world, new BorrowFromBank(bank.Number, world.Banks.MostToOwner(bank), 60));
        Good(ByOwner(world, new TakeBack(world.Player, world.GetAccount(world.PlayerCash).Balance)));
        bank.Of(LoanKind.Business).Balance = Money.Zero;
        bank.Of(LoanKind.Mortgage).Balance = Money.Zero;
        bank.Bonds = Money.Zero;
        Ok(world, new FileBankruptcy());
        Assert.Null(bank.Owner);
        Assert.Empty(world.Banks.OwnerLoans);
        Days(world, 3);
        Assert.Equal(Money.Zero, world.PlayerPerson.Credit.Owed());
    }

    [Fact]
    public void A_loss_at_a_listed_bank_hurts_its_company()
    {
        GameWorld world = World(whole: true);
        Bank bank = world.Banks.Banks.First(item => item.IsListed);
        Money damage = world.Companies.Find(bank.Company)!.Damage;
        foreach (LoanBook book in bank.Loans) book.Balance *= Fix.Ratio(85, 100);
        Days(world, 1);
        Assert.NotNull(world.Banks.Find(bank.Number));
        Assert.True(world.Banks.RatioOf(bank) > world.Banks.Rules.Lowest);
        Assert.True(world.Companies.Find(bank.Company)!.Damage > damage);
        Refused(ByOwner(world, new DecideBank(bank.Number, BankStep.Close)), "stock market");
    }

    [Fact]
    public void Rules_and_answers_can_be_set_by_hand()
    {
        GameWorld world = World();
        Refused(Do(world, new SetBankRules(Fix.Ratio(8, 100), Fix.Zero, Fix.Zero, Money.FromUnits(250_000), true)), "does not know");
        Refused(ByOwner(world, new SetBankRules(Fix.Ratio(90, 100), Fix.Zero, Fix.Zero, Money.FromUnits(250_000), true)), "2% to 30%");
        Good(ByOwner(world, new SetBankRules(Fix.Ratio(6, 100), Fix.Ratio(1, 100), Fix.Ratio(4, 100), Money.FromUnits(100_000), false)));
        Assert.Equal(Fix.Ratio(6, 100), world.Banks.Rules.Lowest);
        Days(world, 100);
        Assert.Equal(Fix.Ratio(1, 100), world.Banks.Rules.Buffer);
        Ok(world, new ApplyForBank("community", Region, "Test Bank", Money.FromUnits(50_000_000)));
        Good(ByOwner(world, new DecideBankApplication(world.Banks.Applications.Single().Number, false)));
        Assert.Empty(world.Banks.Applications);
        Ok(world, new ApplyForBank("community", Region, "Test Bank", Money.FromUnits(50_000_000)));
        Good(ByOwner(world, new DecideBankApplication(world.Banks.Applications.Single().Number, true)));
        Assert.Contains(world.Banks.Banks, bank => bank.Owner == world.Player);
        Ok(world, new ApplyForBank("community", Region, "Other Bank", Money.FromUnits(50_000_000)));
        Ok(world, new WithdrawBankApplication());
    }

    /// <summary>Whatever is asked of banks in any order, money never appears and the books always add up.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Any_order_of_actions_keeps_the_books_right(int seed)
    {
        GameWorld world = World((ulong)seed);
        var random = new Random(seed);
        Bought(world);
        Money Some() => Money.FromCents((long)(Math.Pow(random.NextDouble(), 6) * 5e13) - 5);
        int accepted = 0;
        for (int i = 0; i < 700; i++)
        {
            List<Bank> mine = world.Banks.Banks.Where(bank => bank.Owner == world.Player).ToList();
            int number = mine.Count == 0 || random.Next(12) == 0 ? world.Banks.Banks[random.Next(world.Banks.Banks.Count)].Number : mine[random.Next(mine.Count)].Number;
            BankPlan plan = BankPlan.Usual;
            plan.DepositExtra = Fix.Ratio(random.Next(-3, 5), 100);
            plan.Lend = Fix.Ratio(random.Next(0, 96), 100);
            plan.Cash = Fix.Ratio(random.Next(0, 61), 100);
            plan.LowestBand = random.Next(1, 6);
            plan.Payout = Fix.Ratio(random.Next(0, 101), 100);
            plan.Controls = Fix.Ratio(random.Next(30, 201), 100);
            Command command = random.Next(16) switch
            {
                0 => new SetBankPlan(number, plan, random.Next(3) == 0),
                1 or 2 => new BorrowFromBank(number, Some(), random.Next(6, 121)),
                3 or 4 => new MoveBankMoney(number, Some(), random.Next(2) == 0),
                5 => new ChangeBranches(number, random.Next(-3, 6)),
                6 => new SellBankBonds(number, Some()),
                7 => new AskReserveForBank(number, Some()),
                8 => new RepayReserveForBank(number, Some()),
                9 => new ApplyToBuyBank(number, world.Banks.Find(number) is { } bank ? world.Banks.WantedFor(bank) : Money.Zero),
                10 => new ApplyForBank("community", Region, "Bank " + i, Money.FromUnits(40_000_000)),
                11 => random.Next(4) == 0 ? new SellBank(number) : new OfferBank(number, Some()),
                12 => new SetBankBoss(number, random.Next(0, 4)),
                13 => new ApplyForBankSize(number),
                14 => world.Banks.OwnerLoans.Count > 0 ? new PayDebt(world.Banks.OwnerLoans[0].Account, Some()) : new BuyBackBank(number),
                _ => new SetBankRules(default, default, default, default, false),
            };
            if (Do(world, command).Accepted) accepted++;
            CheckBooks(world);
            if (random.Next(5) == 0) ByOwner(world, new DecideBank(number, (BankStep)random.Next(1, 7), random.Next(0, 90)));
            CheckBooks(world);
            Days(world, random.Next(1, 8));
        }
        Assert.InRange(accepted, 40, 700);
        SaveAndGoOn(world, 5);
    }
}
