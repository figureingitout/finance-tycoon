using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Life;
using Tycoon.Sim.Tax;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public class CreditTests
{
    private readonly GameWorld _world = TestPack.NewQuietWorld(4, new RunRules { Surprises = false });

    private Person Me => _world.PlayerPerson;
    private Money Cash => _world.GetAccount(_world.PlayerCash).Balance;
    private int Score => _world.Life.ScoreOf(Me, _world.Today).Value;
    private CreditSettings Lenders => _world.Life.Settings.Credit;

    private CommandResult Do(Command command) => _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command);

    private void Ok(Command command)
    {
        CommandResult result = Do(command);
        Assert.True(result.Accepted, result.Message);
    }

    private void Give(long dollars) => Assert.True(_world.Submit(_world.CentralBank, _world.Actors.LastNumber(_world.CentralBank) + 1,
        new TransferMoney(_world.MoneyIssuer, _world.PlayerCash, Money.FromUnits(dollars))).Accepted);

    private void Work(int yearlyPay = 60_000)
    {
        Me.Job = "office_clerk";
        Me.YearlyPay = Money.FromUnits(yearlyPay);
        Me.JobStarted = Me.PaidThrough = _world.Today;
    }

    private List<string> Run(int days)
    {
        TestPack.Run(_world, days);
        Assert.Equal(Money.Zero, _world.LedgerSum());
        return _world.TakeEvents().Where(e => e.Kind == GameEventKind.Personal).Select(e => e.Message).ToList();
    }

    private CreditAccount Open(string product) => Me.Credit.Accounts.Single(a => a.Product == product && !a.IsClosed);

    // ---- The score -----------------------------------------------------------------------------------------

    [Fact]
    public void Someone_new_has_a_fair_score_and_bands_meet_at_the_right_numbers()
    {
        Assert.InRange(Score, 580, 600);
        Assert.Equal(CreditBand.Fair, CreditScore.BandOf(Score));
        (int, CreditBand)[] edges = { (300, CreditBand.Poor), (579, CreditBand.Poor), (580, CreditBand.Fair), (669, CreditBand.Fair), (670, CreditBand.Good), (739, CreditBand.Good), (740, CreditBand.VeryGood), (799, CreditBand.VeryGood), (800, CreditBand.Exceptional), (850, CreditBand.Exceptional) };
        foreach ((int score, CreditBand band) in edges) Assert.Equal(band, CreditScore.BandOf(score));
        Assert.Equal(Fix.One, Enum.GetValues<CreditFactor>().Aggregate(Fix.Zero, (sum, f) => sum + CreditScore.WeightOf(f)));
    }

    [Fact]
    public void Paying_on_time_for_years_reaches_the_top_and_late_bills_bring_it_down_for_a_while()
    {
        Work();
        Give(20_000);
        Ok(new OpenCard("secured_card", Money.FromUnits(1_000)));
        int start = Score;
        Run(400);
        int year = Score;
        Assert.InRange(year, start + 40, 760);
        Ok(new TakeLoan("personal_loan", Money.FromUnits(3_000), 36));
        Run(365 * 9);
        int decade = Score;
        Assert.InRange(decade, 800, 850);

        _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, new QuitJob());
        Ok(new TransferMoney(_world.PlayerCash, _world.GovernmentCash, Cash));
        Me.TurnedDown.Clear();
        Run(130);
        Assert.Contains(Me.Credit.Marks, m => m.Kind == MarkKind.Default);
        int fallen = Score;
        Assert.InRange(fallen, 300, decade - 120);
        Give(500_000);
        Run(365 * 5 + 60);
        Assert.InRange(Score, decade - 60, 850);
        Assert.Empty(Me.Credit.Marks);
    }

    [Fact]
    public void Opening_and_closing_accounts_does_not_farm_a_score()
    {
        Work();
        Give(100_000);
        Run(60);
        int before = Score;
        for (int i = 0; i < 12; i++)
        {
            Ok(new OpenCard("secured_card", Money.FromUnits(200)));
            Ok(new CloseCard(Open("secured_card").Number));
            Run(5);
        }
        Assert.True(Score <= before + 5, before + " became " + Score);

        // All of these fall into two groups of 30 days, so the file shows them but only two count.
        Assert.Equal(12, Me.Credit.Inquiries.Count);
        Assert.True(CreditScore.Of(Me.Credit, _world.Today, false).Of(CreditFactor.NewCredit) > Fix.Ratio(25, 100));
    }

    [Fact]
    public void A_card_that_is_nearly_full_lowers_the_score_until_it_is_paid()
    {
        Work();
        Give(5_000);
        Ok(new OpenCard("secured_card", Money.FromUnits(1_000)));
        CreditAccount card = Open("secured_card");
        Ok(new SetCard(card.Number, CardUse.Nothing, false));
        while (_world.Today.Day != 24) Run(1);
        int before = Score;
        Ok(new TakeCardCash(card.Number, Money.FromUnits(900)));
        Run(31);
        Assert.InRange(Score, 300, before - 60);
        Ok(new PayDebt(card.Number, Money.FromUnits(5_000)));
        Run(31);
        Assert.True(Score >= before);
    }

    // ---- Loans ---------------------------------------------------------------------------------------------

    [Fact]
    public void A_loan_costs_its_rate_and_ends_on_time()
    {
        Work();
        Give(1_000);
        Money before = Cash;
        CreditOffer offer = _world.Life.OfferFor(Me, Lenders.FindLoan("starter_loan")!, 12, _world.Today);
        Assert.True(offer.Approved, offer.Refusal);
        Assert.Equal(Money.FromUnits(1_000), offer.Most);
        Ok(new TakeLoan("starter_loan", Money.FromUnits(600), 12));
        Assert.Equal(before + Money.FromUnits(600), Cash);
        CreditAccount loan = Open("starter_loan");
        Assert.Equal(offer.Rate, loan.Rate);
        Assert.Equal(CommandCode.NotAvailable, Do(new TakeLoan("starter_loan", Money.FromUnits(600), 12)).Code);

        // Twelve equal payments at this rate cost about half a year of interest on the whole amount.
        Money total = loan.Payment * Fix.FromInt(12), interest = Money.FromUnits(600) * (offer.Rate * Fix.Ratio(56, 100));
        Assert.InRange((total - Money.FromUnits(600) - interest).Cents, -400, 400);
        List<string> said = Run(400);
        Assert.True(loan.IsClosed);
        Assert.Equal(Money.Zero, loan.Balance);
        Assert.Equal(12, loan.OnTime);
        Assert.Contains(said, text => text.Contains("last payment", StringComparison.Ordinal));
    }

    [Fact]
    public void Better_scores_get_lower_rates_and_larger_loans_and_refusals_say_why()
    {
        LoanProduct personal = Lenders.FindLoan("personal_loan")!;
        Assert.Contains("job", _world.Life.OfferFor(Me, personal, 36, _world.Today).Refusal, StringComparison.Ordinal);
        Work();
        CreditOffer fair = _world.Life.OfferFor(Me, personal, 36, _world.Today);
        Assert.InRange(fair.Most.Cents, 700_000, 900_000);
        Me.Credit.MonthsOnTime = 60;
        Me.Credit.Add(new CreditAccount { Kind = CreditKind.Card, Opened = _world.Today.AddDays(-4_000), Limit = Money.FromUnits(5_000), OnTime = 100 });
        CreditOffer strong = _world.Life.OfferFor(Me, personal, 36, _world.Today);
        Assert.True(Score > 740);
        Assert.True(strong.Rate < fair.Rate - Fix.Ratio(5, 100));
        Assert.True(strong.Most > fair.Most * Fix.FromInt(2));

        Me.Overdue.Add(new OverdueBill { Name = "Rent", Owed = Money.FromUnits(50), Since = _world.Today.AddDays(-40) });
        Assert.Contains("30 days late", _world.Life.OfferFor(Me, personal, 36, _world.Today).Refusal, StringComparison.Ordinal);
        Assert.True(_world.Life.OfferFor(Me, Lenders.FindCard("secured_card")!, _world.Today).Approved);
    }

    [Fact]
    public void Borrowing_again_and_again_stops_at_the_limit()
    {
        Work(100_000);
        Me.Credit.MonthsOnTime = 60;
        for (int i = 0; i < 20; i++)
        {
            CreditOffer offer = _world.Life.OfferFor(Me, Lenders.FindLoan("personal_loan")!, 60, _world.Today);
            if (!offer.Approved) break;
            Ok(new TakeLoan("personal_loan", offer.Most, 60));
        }
        Assert.InRange(Me.Credit.Owed().Cents, 100_00, 100_000_00 * 45 / 100);
        Assert.False(_world.Life.OfferFor(Me, Lenders.FindLoan("personal_loan")!, 60, _world.Today).Approved);
    }

    // ---- Cards ---------------------------------------------------------------------------------------------

    [Fact]
    public void A_card_paid_in_full_costs_nothing_and_paying_the_minimum_costs_interest()
    {
        Money Spent(bool full)
        {
            GameWorld world = TestPack.NewQuietWorld(4, new RunRules { Surprises = false });
            world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(20_000)));
            Assert.True(world.Submit(world.Player, 1, new OpenCard("secured_card", Money.FromUnits(2_500))).Accepted);
            CreditAccount card = world.PlayerPerson.Credit.Accounts[0];
            Assert.True(world.Submit(world.Player, 2, new SetCard(card.Number, CardUse.EverydayBills, full)).Accepted);
            TestPack.Run(world, 200);
            Assert.Equal(Money.Zero, world.LedgerSum());
            Assert.True(card.OnTime >= 5);
            return Money.FromUnits(20_400) - world.Life.NetWorth(world.PlayerPerson, world.Today);
        }

        GameWorld plain = TestPack.NewQuietWorld(4, new RunRules { Surprises = false });
        plain.Submit(plain.CentralBank, 1, new TransferMoney(plain.MoneyIssuer, plain.PlayerCash, Money.FromUnits(20_000)));
        TestPack.Run(plain, 200);
        Money without = Money.FromUnits(20_400) - plain.Life.NetWorth(plain.PlayerPerson, plain.Today);
        Assert.Equal(without, Spent(true));
        Assert.True(Spent(false) > without + Money.FromUnits(20));
    }

    [Fact]
    public void The_minimum_payment_always_clears_a_card_in_the_end()
    {
        Work(120_000);
        Give(10_000);
        Ok(new OpenCard("secured_card", Money.FromUnits(2_500)));
        CreditAccount card = Open("secured_card");
        Ok(new SetCard(card.Number, CardUse.Nothing, false));
        Ok(new TakeCardCash(card.Number, Money.FromUnits(2_000)));
        Assert.Equal(Money.FromUnits(2_060), card.Balance);
        Money last = card.Balance;
        for (int i = 0; i < 150 && card.Balance > Money.Zero; i++)
        {
            Run(31);
            Assert.True(card.Balance < last + Money.FromUnits(60));
            last = card.Balance;
        }
        Assert.Equal(Money.Zero, card.Balance);
    }

    [Fact]
    public void A_secured_card_becomes_an_ordinary_one_and_gives_the_deposit_back()
    {
        Work();
        Give(5_000);
        Ok(new OpenCard("secured_card", Money.FromUnits(500)));
        CreditAccount card = Open("secured_card");
        Assert.Equal(Money.FromUnits(500), card.Limit);
        List<string> said = Run(365 * 3);
        Assert.Equal(CreditKind.Card, card.Kind);
        Assert.Equal(Money.Zero, card.Deposit);
        Assert.Contains(said, text => text.Contains("deposit", StringComparison.Ordinal));
        Ok(new OpenCard("everyday_card", Money.Zero));
        Assert.True(Open("everyday_card").Limit >= Money.FromUnits(5_000));
    }

    // ---- Landlords -----------------------------------------------------------------------------------------

    [Fact]
    public void Landlords_ask_for_a_deposit_or_say_no_and_the_deposit_comes_back()
    {
        Work();
        Give(20_000);
        Assert.Contains("680", Do(new ChooseLiving("housing", "townhouse")).Message, StringComparison.Ordinal);
        LivingOption flat = _world.Life.Settings.FindLiving("housing")!.Find("one_bedroom")!;
        Assert.Equal(LandlordAnswer.Deposit, _world.Life.AskLandlord(Me, flat, _world.Today));
        Money worth = _world.Life.NetWorth(Me, _world.Today), deposit = _world.Life.DepositFor(Me, flat);
        CommandResult moved = Do(new ChooseLiving("housing", "one_bedroom"));
        Assert.True(moved.Accepted);
        Assert.Contains("deposit", moved.Message, StringComparison.Ordinal);
        Assert.Equal(deposit, Me.RentDeposit);
        Money cost = worth - _world.Life.NetWorth(Me, _world.Today);
        Assert.Equal(flat.MoveCost * _world.Macro.PriceLevel + _world.Life.MonthlyCost(Me, _world.Life.Settings.FindLiving("housing")!, flat), cost);
        Ok(new ChooseLiving("housing", "couch"));
        Assert.Equal(Money.Zero, Me.RentDeposit);
        Assert.Equal(worth - cost, _world.Life.NetWorth(Me, _world.Today));
    }

    // ---- Bankruptcy ----------------------------------------------------------------------------------------

    [Fact]
    public void Bankruptcy_clears_debts_keeps_a_little_and_leaves_a_way_back()
    {
        Assert.Equal(CommandCode.NotAvailable, Do(new FileBankruptcy()).Code);
        Work();
        Ok(new TakeLoan("personal_loan", Money.FromUnits(7_000), 36));
        Ok(new OpenCard("secured_card", Money.FromUnits(300)));
        Ok(new TransferMoney(_world.PlayerCash, _world.GovernmentCash, Cash - Money.FromUnits(3_000)));
        Ok(new FileBankruptcy());
        Assert.Equal(Money.Zero, _world.LedgerSum());
        Assert.Equal(Money.Zero, Me.Credit.Owed());
        Assert.Equal(_world.Life.ProtectedCash, Cash);
        BankruptcyReport report = Assert.Single(Me.Credit.Bankruptcies);
        Assert.Equal(Money.FromUnits(800), report.Paid);
        Assert.Equal("office_clerk", Me.Job);
        Assert.InRange(Score, 300, 500);
        Assert.False(Me.Credit.Filing);

        // Only a secured card for two years, and paying it builds the score back up.
        Assert.False(_world.Life.OfferFor(Me, Lenders.FindLoan("starter_loan")!, 12, _world.Today).Approved);
        Ok(new OpenCard("secured_card", Money.FromUnits(300)));
        int low = Score;
        Run(760);
        Assert.True(_world.Life.OfferFor(Me, Lenders.FindLoan("starter_loan")!, 12, _world.Today).Approved);
        Assert.InRange(Score, low + 60, 700);
        Run(365 * 6);
        Assert.InRange(Score, 720, 850);
    }

    [Fact]
    public void Bankruptcy_is_possible_once_in_four_years()
    {
        void GoBroke()
        {
            if (Cash > Money.Zero) Ok(new TransferMoney(_world.PlayerCash, _world.GovernmentCash, Cash));
            Me.Overdue.Add(new OverdueBill { Number = 9_000, Name = "Old bill", Owed = Money.FromUnits(400_000), Since = _world.Today });
        }

        Work();
        GoBroke();
        Ok(new FileBankruptcy());
        GameDate again = _world.Today.AddDays(4 * 365);
        Run(300);
        GoBroke();
        CommandResult refused = Do(new FileBankruptcy());
        Assert.Equal("Your last bankruptcy was not long ago. You can file again from " + again.Words + ".", refused.Message);
        while (_world.Today < again) _world.Tick();
        GoBroke();
        Ok(new FileBankruptcy());
        Assert.Empty(Me.Overdue);
    }

    [Fact]
    public void Bankruptcy_clears_tax_once_and_never_pays_tax_back()
    {
        Work(200_000);
        Run(90);
        TaxFile file = _world.Taxes.FileOf(_world.Player);
        file.Year.BusinessIncome += Money.FromUnits(80_000);
        Ok(new TransferMoney(_world.PlayerCash, _world.GovernmentCash, Cash - Money.FromUnits(10)));
        Money owed = _world.Life.AllOwed(Me, _world.Today);
        Assert.True(owed > Money.FromUnits(20_000));
        Ok(new FileBankruptcy());
        Assert.InRange(_world.Life.AllOwed(Me, _world.Today).Cents, 0, 100);
        Do(new QuitJob());
        Money paid = Me.Credit.Bankruptcies[0].Paid;
        Run(400);
        Assert.True(paid <= Money.FromUnits(10));
        Assert.True(file.Refund <= Money.FromUnits(1));
        Assert.True(file.Reports[^1].Total > Money.Zero);
    }

    [Fact]
    public void The_same_choices_give_the_same_world()
    {
        ulong Play()
        {
            GameWorld world = TestPack.NewQuietWorld(9);
            world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(9_000)));
            world.Submit(world.Player, 1, new OpenCard("secured_card", Money.FromUnits(700)));
            TestPack.Run(world, 300);
            return world.StateHash();
        }

        Assert.Equal(Play(), Play());
    }
}
