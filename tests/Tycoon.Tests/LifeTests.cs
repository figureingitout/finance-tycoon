using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Life;
using Tycoon.Sim.Tax;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public class LifeTests
{
    private readonly GameWorld _world = TestPack.NewWorld(4, new RunRules { Surprises = false });

    private Person Me => _world.PlayerPerson;
    private Money Cash => _world.GetAccount(_world.PlayerCash).Balance;

    private CommandResult Do(Command command) => _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command);

    private void Ok(Command command)
    {
        CommandResult result = Do(command);
        Assert.True(result.Accepted, result.Message);
    }

    private void Give(decimal dollars) => Assert.True(_world.Submit(_world.CentralBank, _world.Actors.LastNumber(_world.CentralBank) + 1,
        new TransferMoney(_world.MoneyIssuer, _world.PlayerCash, Money.FromCents((long)(dollars * 100)))).Accepted);

    private List<string> Run(int days)
    {
        TestPack.Run(_world, days);
        return _world.TakeEvents().Where(e => e.Kind == GameEventKind.Personal).Select(e => e.Message).ToList();
    }

    [Fact]
    public void A_new_player_can_get_work_and_is_paid_every_second_friday()
    {
        Ok(new ApplyForJob("fast_food_worker"));
        Run(2);
        Assert.Equal("fast_food_worker", Me.Job);
        GameDate started = Me.JobStarted;
        Money before = Cash;
        _world.TakeEvents();
        while (!LifeEngine.IsPayday(_world.Today) || _world.Hour < 7) _world.Tick();
        long days = _world.Today.DayNumber - started.DayNumber;
        TaxYear year = _world.Taxes.FileOf(_world.Player).Year;
        Assert.Equal(5, _world.Today.Weekday);
        Assert.Equal(Me.YearlyPay * Fix.Ratio(days, 364), year.Wages);
        Assert.True(year.Withheld > Money.Zero && year.Withheld < year.Wages * Fix.Ratio(25, 100));
        Assert.True(Cash > before);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void Changing_or_leaving_a_job_never_loses_or_repeats_a_days_pay()
    {
        Ok(new ApplyForJob("fast_food_worker"));
        Run(2);
        Money pay = Me.YearlyPay;
        GameDate started = Me.JobStarted;
        // Leave just after midnight on a payday, before wages are paid at six.
        while (!LifeEngine.IsPayday(_world.Today) || _world.Today.DayNumber - started.DayNumber < 20) _world.Tick();
        long days = _world.Today.DayNumber - started.DayNumber;
        Ok(new QuitJob());
        Run(30);
        Money expected = pay * Fix.Ratio(days, 364);
        Assert.InRange((_world.Taxes.FileOf(_world.Player).Year.Wages - expected).Cents, -2, 2);
    }

    [Fact]
    public void Every_job_can_be_applied_for_and_better_matches_have_better_odds()
    {
        foreach (JobInfo job in _world.Settings.Life.Jobs) Assert.True(_world.Life.OfferChance(Me, job) >= Fix.Ratio(2, 1_000), job.Id);
        JobInfo analyst = _world.Settings.Life.FindJob("analyst")!;
        Fix before = _world.Life.OfferChance(Me, analyst);
        Me.Credentials.Add("degree");
        Me.Skills.Finance = Fix.FromInt(60);
        Fix after = _world.Life.OfferChance(Me, analyst);
        Assert.True(after > before * Fix.FromInt(3));
        Ok(new ApplyForJob("chief_executive"));
        Assert.Equal(CommandCode.NotAvailable, Do(new ApplyForJob("chief_executive")).Code);
        Assert.Equal(CommandCode.NotAvailable, Do(new ApplyForJob("wizard")).Code);
    }

    [Fact]
    public void Turned_down_applicants_can_try_again_later_and_senior_jobs_take_longer()
    {
        Ok(new ApplyForJob("chief_executive"));
        List<string> news = Run(9);
        Assert.Contains(news, n => n.Contains("chose someone else"));
        Assert.Contains("apply here again", Do(new ApplyForJob("chief_executive")).Message);
        Run(31);
        Assert.Equal(CommandCode.NotAvailable, Do(new ApplyForJob("chief_executive")).Code);
        Run(110);
        Ok(new ApplyForJob("chief_executive"));
    }

    [Fact]
    public void One_tap_pays_at_once_until_the_week_is_full()
    {
        Money before = Cash;
        Ok(new WorkShift("dog_walking"));
        Assert.True(Cash > before + Money.FromUnits(40));
        CommandResult last = default;
        for (int i = 0; i < 40 && (last = Do(new WorkShift("delivery"))).Accepted; i++) { }
        Assert.Equal(CommandCode.NotEnoughTime, last.Code);
        Assert.True(_world.Life.PlannedHours(Me) + Me.ShiftHours <= LifeEngine.MostWeeklyHours);
        Assert.True(Me.Energy < Fix.FromInt(60));
        Run(7);
        Ok(new WorkShift("delivery"));
    }

    [Fact]
    public void Weekly_side_work_runs_by_itself_and_overwork_lowers_energy()
    {
        Ok(new ApplyForJob("fast_food_worker"));
        Run(5);
        Ok(new PlanSideWork("delivery", 30));
        Run(80);
        Fix tired = Me.Energy;
        TaxYear year = _world.Taxes.FileOf(_world.Player).Year;
        Assert.True(year.BusinessIncome > Money.FromUnits(3_000));
        Assert.True(year.BusinessCosts > Money.Zero && year.BusinessCosts < year.BusinessIncome);
        Ok(new PlanSideWork("delivery", 0));
        Run(80);
        Assert.True(Me.Energy > tired + Fix.FromInt(20), tired + " then " + Me.Energy);
        Assert.Equal(CommandCode.OutOfRange, Do(new PlanSideWork("delivery", 41)).Code);
        Assert.Equal(CommandCode.OutOfRange, Do(new PlanSideWork("delivery", -1)).Code);
    }

    [Fact]
    public void Courses_cost_money_take_time_and_teach()
    {
        Assert.Equal(CommandCode.NotEnoughMoney, Do(new StartCourse("degree", 10)).Code);
        Give(20_000);
        Ok(new StartCourse("money_basics", 20));
        Assert.Equal(CommandCode.NotAvailable, Do(new StartCourse("degree", 10)).Code);
        Fix before = Me.Skills.Finance;
        Run(40);
        Assert.Contains("money_basics", Me.FinishedCourses);
        Assert.True(Me.Skills.Finance > before + Fix.FromInt(10));
        Assert.Equal(0, Me.StudyHours);
        Assert.Equal(CommandCode.NotAvailable, Do(new StartCourse("money_basics", 10)).Code);
        Ok(new StartCourse("trade_license", 40));
        Run(120);
        Assert.Contains("trade_license", Me.Credentials);
    }

    [Fact]
    public void The_first_day_brings_no_bills()
    {
        List<string> news = Run(3);
        Assert.Empty(news);
        Assert.Equal(Money.FromUnits(400), Cash);
    }

    [Fact]
    public void Someone_who_does_nothing_for_years_ends_up_poor_but_never_stuck()
    {
        List<string> news = Run(800);
        Assert.Contains(news, n => n.Contains("60 days") && n.Contains("friend's couch"));
        Assert.Equal(new[] { "couch", "food_bank", "walk", "library", "nothing" }, Me.Living);
        Assert.Equal(Money.Zero, Cash);
        Money owed = Me.Overdue.Aggregate(Money.Zero, (sum, bill) => sum + bill.Owed);
        Run(400);
        Assert.Equal(owed, Me.Overdue.Aggregate(Money.Zero, (sum, bill) => sum + bill.Owed));

        Ok(new ApplyForJob("fast_food_worker"));
        Run(200);
        Assert.Empty(Me.Overdue);
        Assert.True(Cash > Money.FromUnits(1_000), Cash.ToString());
        Ok(new ChooseLiving("housing", "room"));
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void Moving_out_just_before_the_bill_saves_nothing()
    {
        Give(10_000);
        Run(26); // January 27
        Ok(new ChooseLiving("housing", "couch"));
        Run(7);
        Money before = Cash;
        Ok(new ChooseLiving("housing", "studio"));
        // 26 of February's 28 days, plus the moving cost. Rent follows the home city.
        Money price = Money.FromUnits(1_250) * _world.Macro.PriceLevel * _world.Life.LifeIn(Me.City).Rent * Fix.Ratio(26, 28) + Money.FromUnits(600) * _world.Macro.PriceLevel;
        Assert.InRange((before - Cash - price).Cents, -1, 1);
        Assert.Equal(CommandCode.NotEnoughMoney, Do(new ChooseLiving("transport", "new_car")).Code);
        Assert.Equal(CommandCode.NotAvailable, Do(new ChooseLiving("housing", "castle")).Code);
    }

    [Fact]
    public void A_starting_loan_is_paid_off_month_by_month_or_early()
    {
        GameWorld world = TestPack.NewWorld(1, new RunRules { Start = "graduate", Surprises = false, PlayerName = "Sam" });
        Person sam = world.PlayerPerson;
        Assert.Equal(22, sam.AgeOn(world.Today));
        Assert.Equal("Sam", world.Actors.NameOf(world.Player));
        CreditAccount loan = Assert.Single(sam.Credit.Accounts);
        TestPack.Run(world, 22);
        Money interest = Money.FromUnits(29_000) * Fix.Ratio(65, 12_000);
        Assert.InRange((loan.Balance - (Money.FromUnits(29_000 - 330) + interest)).Cents, -1, 1);
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(50_000)));
        CommandResult result = world.Submit(world.Player, 1, new PayDebt(loan.Number, Money.FromUnits(1_000_000)));
        Assert.True(result.Accepted);
        Assert.True(loan.IsClosed);
        Assert.Equal(CommandCode.NotAvailable, world.Submit(world.Player, 2, new PayDebt(loan.Number, Money.FromUnits(1))).Code);
    }

    [Fact]
    public void Retirement_saving_lowers_income_tax_stops_at_the_limit_and_is_taxed_when_taken_out()
    {
        Me.Job = "chief_executive";
        Me.YearlyPay = Money.FromUnits(300_000);
        Me.JobStarted = Me.PaidThrough = _world.Today;
        Ok(new SetRetirementShare(Fix.Ratio(1, 2)));
        Run(200);
        TaxYear year = _world.Taxes.FileOf(_world.Player).Year;
        Assert.Equal(Money.FromUnits(25_500), year.RetirementPaidIn);
        Assert.Equal(Money.FromUnits(25_500), _world.GetAccount(Me.Retirement).Balance);
        Money before = Cash;
        Ok(new WithdrawRetirement(Money.FromUnits(10_000)));
        Assert.Equal(before + Money.FromUnits(8_000), Cash);
        Assert.Equal(Money.FromUnits(10_000), year.RetirementTakenOut);
        Assert.Equal(CommandCode.NotAllowed, Do(new TransferMoney(Me.Retirement, _world.PlayerCash, Money.FromUnits(1))).Code);
        Assert.Equal(CommandCode.OutOfRange, Do(new SetRetirementShare(Fix.Ratio(51, 100))).Code);
    }

    [Fact]
    public void An_accountant_handles_tax_and_leaves_if_unpaid()
    {
        Give(5_000);
        Ok(new SetAccountant(true));
        Assert.True(_world.Taxes.FileOf(_world.Player).SetAside);
        Assert.Equal(CommandCode.NotAvailable, Do(new SetTaxSaving(false)).Code);
        Ok(new PlanSideWork("delivery", 40));
        Run(500);
        Assert.True(Me.Accountant);
        Assert.DoesNotContain(_world.Taxes.FileOf(_world.Player).Bills, bill => _world.Today > bill.Due);
        Ok(new PlanSideWork("delivery", 0));
        Money all = Cash;
        Ok(new TransferMoney(_world.PlayerCash, _world.MoneyIssuer, all));
        Assert.Contains(Run(40), n => n.StartsWith("Your accountant stopped"));
    }

    [Fact]
    public void The_first_goal_is_a_brokerage_account()
    {
        Assert.Equal(CommandCode.OutOfRange, Do(new OpenBrokerage(Money.FromUnits(999))).Code);
        Assert.Equal(CommandCode.NotEnoughMoney, Do(new OpenBrokerage(Money.FromUnits(1_000))).Code);
        Give(1_000);
        Money worth = _world.Life.NetWorth(Me, _world.Today);
        Ok(new OpenBrokerage(Money.FromUnits(1_200)));
        Assert.Equal(Money.FromUnits(1_200), _world.GetAccount(Me.Brokerage).Balance);
        Assert.Equal(worth, _world.Life.NetWorth(Me, _world.Today));
        Assert.Equal(CommandCode.NotAvailable, Do(new OpenBrokerage(Money.FromUnits(1_000))).Code);
    }

    [Fact]
    public void Layoffs_pay_two_weeks_and_never_hit_the_job_that_always_hires()
    {
        int layoffs = 0;
        for (ulong seed = 1; seed <= 40; seed++)
        {
            GameWorld world = TestPack.NewQuietWorld(seed);
            Person person = world.PlayerPerson;
            person.Job = seed % 4 == 0 ? "fast_food_worker" : "office_clerk";
            person.YearlyPay = Money.FromUnits(48_000);
            person.JobStarted = person.PaidThrough = world.Today;
            TestPack.Run(world, 1_000);
            bool laidOff = world.TakeEvents().Any(e => e.Message.StartsWith("You were laid off"));
            if (seed % 4 == 0) Assert.False(laidOff);
            if (laidOff) layoffs++;
        }
        Assert.InRange(layoffs, 2, 20);
    }

    [Fact]
    public void Turning_surprises_off_stops_events_and_layoffs()
    {
        Ok(new ApplyForJob("office_clerk"));
        List<string> news = Run(2_000);
        Assert.DoesNotContain(news, n => n.Contains("laid off") || _world.Settings.Life.Events.Any(e => n.StartsWith(e.Text)));
    }

    /// <summary>Justin's rule: trillionaires must be possible.</summary>
    [Fact]
    public void A_fortune_of_fifty_trillion_works_everywhere()
    {
        for (int i = 0; i < 5; i++) Give(10_000_000_000_000m);
        TaxFile file = _world.Taxes.FileOf(_world.Player);
        Ok(new SetTaxSaving(true));
        file.Year.LongGains = Money.FromUnits(20_000_000_000_000);
        Money tax = TaxMath.Work(_world.Taxes.Rules, file.Year).Total;
        Assert.True(tax > Money.FromUnits(4_500_000_000_000));
        Ok(new OpenBrokerage(Money.FromUnits(30_000_000_000_000)));
        Ok(new ApplyForJob("cashier"));
        Run(365 * 20);
        // The cashier's wages add a little on top.
        Assert.True(file.Reports[0].Total > tax && file.Reports[0].Total < tax + Money.FromUnits(20_000), file.Reports[0].Total + " and " + tax);
        Assert.Empty(file.Bills);
        Money worth = _world.Life.NetWorth(Me, _world.Today);
        Assert.True(worth > Money.FromUnits(45_300_000_000_000) && worth < Money.FromUnits(45_600_000_000_000), worth.ToString());
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void Admins_can_change_tax_rates_players_cannot_and_both_are_logged()
    {
        var change = new SetTaxRate(TaxRateKind.LocalIncome, 0, Fix.Ratio(8, 100));
        Assert.Equal(CommandCode.NotAllowed, Do(change).Code);
        Assert.True(_world.Submit(_world.CentralBank, 1, change).Accepted);
        Assert.Equal(Fix.Ratio(8, 100), _world.Taxes.Rules.LocalIncome);
        Assert.Equal(CommandCode.OutOfRange, _world.Submit(_world.CentralBank, 2, new SetTaxRate(TaxRateKind.Income, 9, Fix.Zero)).Code);
        Assert.Equal(CommandCode.OutOfRange, _world.Submit(_world.CentralBank, 3, new SetTaxRate((TaxRateKind)77, 0, Fix.Zero)).Code);
        Assert.Equal(4, _world.Log.Count(l => l.Command.Kind == "set_tax_rate"));
        Assert.Equal(Fix.Ratio(45, 1_000), TestPack.Modern.Settings.Tax.LocalIncome);
    }

    [Fact]
    public void Every_kind_of_player_stays_out_of_dead_ends()
    {
        foreach (PlayStyle style in Enum.GetValues<PlayStyle>())
        foreach (string start in new[] { "fresh_start", "graduate", "trade_school" })
        {
            GameWorld world = TestPack.NewQuietWorld(11, new RunRules { Start = start });
            var player = new LifePlayer(world, style);
            for (int i = 0; i < 365 * 24 * 10; i++)
            {
                world.Tick();
                player.Act();
                world.TakeEvents();
            }
            Assert.Equal(Money.Zero, world.LedgerSum());
            Assert.True(world.PlayerPerson.Job.Length > 0 || world.PlayerPerson.Applications.Count > 0 || world.Today.Weekday != 2, style + " " + start);
            Assert.True(world.Submit(world.Player, 1_000_000, new WorkShift("delivery")).Code is CommandCode.Accepted or CommandCode.NotEnoughTime);
        }
    }
}
