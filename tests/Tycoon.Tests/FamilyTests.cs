using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public class FamilyTests
{
    private GameWorld _world = TestPack.NewQuietWorld(3, new RunRules { Aging = true, Surprises = false, PlayerName = "Ada Quill" });
    private int _asOwner;

    private Person Me => _world.PlayerPerson;
    private Family Mine => _world.FamilyOf(_world.Player);
    private Money Cash => _world.GetAccount(_world.PlayerCash).Balance;
    private static FamilySettings Rules => TestPack.Modern.Settings.Family!;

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

    private void Give(long dollars) => Assert.True(_world.Submit(_world.CentralBank, _world.Actors.LastNumber(_world.CentralBank) + 1,
        new TransferMoney(_world.MoneyIssuer, _world.PlayerCash, Money.FromUnits(dollars))).Accepted);

    private void Age(int years)
    {
        for (; years > 0; years -= 20)
            Assert.True(_world.Submit(_world.GameOwner, ++_asOwner, new OwnerAction(OwnerReason.Test, new AgeFamily(_world.Player, Math.Min(20, years)))).Accepted);
    }

    private void Date()
    {
        for (int month = 0; Mine.Partner == null; month++)
        {
            Assert.True(month < 24, "Nobody said yes.");
            if (Mine.Candidates.Count > 0) Ok(new AskOut(Mine.Candidates[0].Number));
            else TestPack.Run(_world, 31);
        }
    }

    private void GetMarried(string wedding = "town_hall")
    {
        Date();
        Ok(new SetFamilyHours(Mine.Partner!.Hours));
        for (int week = 0; _world.WhyNotMarry(Mine).Length > 0; week++)
        {
            Assert.True(week < 80, _world.WhyNotMarry(Mine));
            Do(new GoOut("walk"));
            TestPack.Run(_world, 7);
        }
        Ok(new Marry(wedding));
    }

    [Theory]
    [InlineData(Gender.Man)]
    [InlineData(Gender.Woman)]
    public void Couples_are_a_man_and_a_woman_in_every_generation(Gender gender)
    {
        _world = TestPack.NewQuietWorld(3, new RunRules { Aging = true, Surprises = false, Gender = gender, PlayerName = "Ada Quill" });
        Gender other = FamilySettings.Other(gender);
        for (int month = 0; month < 12; month++)
        {
            Assert.Equal(3, Mine.Candidates.Count);
            Assert.All(Mine.Candidates, item => Assert.True(item.Gender == other && Rules.NamesOf(other).Contains(item.Name)));
            TestPack.Run(_world, 31);
        }
        Assert.Contains("known already", No(new SayGender(0, other)));
        _world.Submit(_world.CentralBank, _world.Actors.LastNumber(_world.CentralBank) + 1, new TransferMoney(_world.MoneyIssuer, _world.PlayerCash, Money.FromUnits(2_000_000)));
        GetMarried();
        Assert.Equal(other, Mine.Partner!.Gender);
        for (int i = 0; i < 6; i++)
        {
            Ok(new PlanChild(true, "Boy " + i, "Girl " + i));
            TestPack.Run(_world, Rules.AdoptionDays + 1);
        }
        Assert.All(Mine.Children(), child => Assert.StartsWith(child.Gender == Gender.Man ? "Boy" : "Girl", child.Name));
        Assert.Equal(2, Mine.Children().Select(child => child.Gender).Distinct().Count());
        Age(40);
        List<Relative> married = Mine.Relatives.Where(item => item.PartnerName.Length > 0).ToList();
        Assert.True(married.Count > 1);
        Assert.All(married, item => Assert.Equal(FamilySettings.Other(item.Gender), Rules.GenderOf(item.PartnerName)));
        Relative heir = Mine.Children().First(child => child.PartnerName.Length > 0);
        Gender mine = heir.Gender;
        string partner = heir.PartnerName;
        Die();
        Ok(new ContinueAs(heir.Number));
        Assert.Equal(mine, Mine.Gender);
        Assert.True(Mine.Partner!.Name == partner && Mine.Partner.Gender == FamilySettings.Other(mine));
    }

    private Relative HaveBaby(string name = "")
    {
        int before = Mine.Children().Count;
        Ok(new PlanChild(false, name));
        TestPack.Run(_world, Rules.BirthDays + 1);
        List<Relative> children = Mine.Children();
        Assert.Equal(before + 1, children.Count);
        return children[^1];
    }

    private void Die()
    {
        if (Me.AgeOn(_world.Today) < 90) Age(90 - Me.AgeOn(_world.Today));
        for (int month = 0; !Mine.IsWaiting && !Mine.IsOver; month++)
        {
            Assert.True(month < 12 * 25, "Still alive at " + Me.AgeOn(_world.Today) + ".");
            for (int hour = 0; hour < 31 * 24 && !Mine.IsWaiting && !Mine.IsOver; hour++) _world.Tick();
        }
    }

    private Family Older(int children)
    {
        Give(2_000_000);
        GetMarried();
        for (int i = 0; i < children; i++) HaveBaby();
        return Mine;
    }

    [Fact]
    public void Two_people_meet_grow_close_and_marry()
    {
        Give(100_000);
        Assert.Contains("not dating", No(new Marry("town_hall")));
        Assert.All(Mine.Candidates, item => Assert.True(item.AgeOn(_world.Today) >= 18));
        Date();
        Relative partner = Mine.Partner!;
        Assert.Contains("already with", No(new AskOut(1)));
        Assert.Contains("early", No(new Marry("town_hall")));
        Assert.Contains("married", No(new PlanChild(false, "")));
        Fix before = partner.Closeness;
        Money cash = Cash;
        Ok(new GoOut("dinner"));
        Assert.True(partner.Closeness > before && Cash < cash);
        Assert.Contains("this week", No(new GoOut("walk")));
        GetMarried();
        Assert.Equal(FamilyTie.Married, partner.Tie);
        Assert.Contains("married", No(new StopDating()));
        _world.TakeEvents();
        TestPack.Run(_world, 31);
        if (partner.YearlyPay > Money.Zero) Assert.Contains(_world.TakeEvents(), e => e.Kind == GameEventKind.Personal && e.Message.StartsWith(partner.Name + " put ", StringComparison.Ordinal));
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void Somebody_without_time_for_their_partner_ends_up_alone_but_a_marriage_lasts()
    {
        Date();
        Ok(new SetFamilyHours(0));
        TestPack.Run(_world, 900);
        Assert.Null(Mine.Partner);
        Assert.Equal(3, Mine.Candidates.Count);

        Give(100_000);
        GetMarried();
        Ok(new SetFamilyHours(0));
        TestPack.Run(_world, 900);
        Assert.Equal(FamilyTie.Married, Mine.Partner!.Tie);
        Assert.True(Mine.Partner.Closeness < Fix.FromInt(30));
    }

    [Fact]
    public void People_to_meet_are_always_grown_up_and_near_in_age()
    {
        for (ulong seed = 1; seed <= 12; seed++)
        {
            GameWorld world = TestPack.NewQuietWorld(seed);
            Family family = world.FamilyOf(world.Player);
            for (int month = 0; month < 12; month++)
            {
                Assert.Equal(3, family.Candidates.Select(item => item.Name).Distinct().Count());
                foreach (Relative item in family.Candidates)
                {
                    int age = item.AgeOn(world.Today), mine = world.PlayerPerson.AgeOn(world.Today);
                    Assert.True(age >= 18 && Math.Abs(age - mine) <= 11, age + " and " + mine);
                    Assert.InRange(world.ChanceOfYes(world.PlayerPerson, item).Raw, Fix.Ratio(25, 100).Raw, Fix.Ratio(90, 100).Raw);
                }
                TestPack.Run(world, 31);
            }
        }
    }

    [Fact]
    public void A_child_costs_money_goes_to_school_and_finds_work()
    {
        Give(3_000_000);
        GetMarried();
        Assert.Contains("letters", No(new PlanChild(false, new string('x', 40))));
        Relative child = HaveBaby("Wren");
        Assert.Equal("Wren", child.Name);
        Assert.Equal(_world.LivingCostOf(Me, child), Me.FamilyCosts);
        Assert.True(Me.FamilyCosts > Money.Zero);
        Ok(new RenameChild(child.Number, "Robin"));
        Ok(new ChooseSchool(child.Number, "private"));
        Assert.Equal(Money.Zero, _world.SchoolCostOf(child));
        Age(6);
        Assert.True(_world.SchoolCostOf(child) > Money.FromUnits(1_000));
        Money before = Cash;
        int today = _world.Today.Day;
        TestPack.Run(_world, 31);
        Assert.True(Cash < before + Money.FromUnits(10_000));
        Ok(new ChooseCollege(child.Number, "private"));
        Age(13);
        Assert.True(child.StudyMonths > 0, "At college at " + child.AgeOn(_world.Today));
        Age(5);
        Assert.Equal("degree", child.Credential);
        Assert.True(child.YearlyPay > Money.FromUnits(40_000));
        Assert.Equal(Money.Zero, _world.CostOf(Me, child));
        Assert.Contains("grown up", No(new RenameChild(child.Number, "Kit")));
        Assert.Contains("already decided", No(new ChooseCollege(child.Number, "state")));
    }

    [Fact]
    public void Anybody_grown_up_can_adopt_and_a_poor_parent_keeps_the_child()
    {
        Give(35_000);
        Ok(new PlanChild(true, ""));
        Assert.Contains("on the way", No(new PlanChild(true, "")));
        TestPack.Run(_world, Rules.AdoptionDays + 1);
        Relative child = Assert.Single(Mine.Children());
        Assert.True(child.Adopted && child.AgeOn(_world.Today) <= 9);
        Ok(new ChooseSchool(child.Number, "private"));
        TestPack.Run(_world, 730);
        Assert.Single(Mine.Children());
        Assert.True(_world.Life.PlannedHours(Me) <= LifeEngine.MostWeeklyHours);
        if (child.AgeOn(_world.Today) >= 6) Assert.Equal("public", child.School);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void Nobody_dies_before_65_and_the_chance_only_grows()
    {
        Assert.Equal(Fix.Zero, _world.YearlyChanceToDie(64));
        for (int age = 65; age < 110; age++) Assert.True(_world.YearlyChanceToDie(age + 1) >= _world.YearlyChanceToDie(age));
        Assert.Equal(Fix.One, _world.YearlyChanceToDie(110));
        GameWorld forever = TestPack.NewQuietWorld(1);
        Assert.True(forever.Submit(forever.GameOwner, 1, new OwnerAction(OwnerReason.Test, new AgeFamily(forever.Player, 20))).Accepted);
        for (int i = 2; i < 8; i++) forever.Submit(forever.GameOwner, i, new OwnerAction(OwnerReason.Test, new AgeFamily(forever.Player, 20)));
        TestPack.Run(forever, 800);
        Assert.True(forever.PlayerPerson.AgeOn(forever.Today) > 110 && !forever.PlayerPerson.IsGone);
    }

    [Fact]
    public void A_child_carries_on_with_what_is_left_and_with_their_own_life()
    {
        Older(2);
        Ok(new ApplyForJob("fast_food_worker"));
        TestPack.Run(_world, 3);
        Relative first = Mine.Children()[0], second = Mine.Children()[1], partner = Mine.Partner!;
        Ok(new ChooseHeir(first.Number));
        Give(30_000_000);
        Age(60);
        Die();
        Assert.True(Mine.IsWaiting);
        Assert.Contains("who carries on", No(new ApplyForJob("fast_food_worker")));
        EstateBill bill = Mine.Estate;
        Assert.True(bill.CourtCosts > Money.Zero);
        Assert.Equal((bill.Worth - bill.CourtCosts - bill.Exempt) > Money.Zero ? (bill.Worth - bill.CourtCosts - bill.Exempt) * Fix.Ratio(40, 100) : Money.Zero, bill.Tax);
        Assert.Equal(_world.NetWorthOf(Me), bill.Left);
        Ancestor gone = Assert.Single(Mine.Ancestors);
        Assert.Equal("Ada Quill", gone.Name);

        Money own = second.Savings;
        string job = second.Job;
        Ok(new ContinueAs(second.Number));
        Assert.Equal(second.Name + " Quill", _world.Actors.NameOf(_world.Player));
        Assert.Equal(2, Mine.Generation);
        Assert.Equal(second.Birthday, Me.Birthday);
        Assert.Equal(job, Me.Job);
        Assert.InRange((_world.NetWorthOf(Me) - bill.Left - own).Cents, 0, 300_000); // The last wages still arrive.
        Assert.Equal(FamilyTie.Sibling, first.Tie);
        Assert.True(partner.IsGone || partner.Tie == FamilyTie.Parent);
        Assert.Contains("nobody to take over", No(new ContinueAs(first.Number)));
        TestPack.Run(_world, 400);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void Time_that_runs_without_anybody_watching_follows_the_will()
    {
        Older(2);
        Relative second = Mine.Children()[1];
        Ok(new ChooseHeir(second.Number));
        Age(45);
        Die();
        _world.Tick();
        Assert.False(Mine.IsWaiting);
        Assert.Equal(second.Birthday, Me.Birthday);
    }

    [Fact]
    public void A_child_under_18_has_a_guardian_and_grows_up()
    {
        Give(60_000);
        Age(70 - Me.AgeOn(_world.Today));
        Ok(new PlanChild(true, "Sam"));
        for (int day = 0; day < 330 * 24 && Mine.Children().Count == 0; day++) _world.Tick();
        Give(2_000_000);
        while (!Mine.IsWaiting && Me.AgeOn(_world.Today) < 79 && Mine.Children()[0].AgeOn(_world.Today) < 14) TestPack.Run(_world, 1);
        if (!Mine.IsWaiting) for (int hour = 0; hour < 24 * 365 * 40 && !Mine.IsWaiting && !Me.IsMinor && Mine.Generation == 1; hour++) _world.Tick();
        if (Mine.IsWaiting) Ok(new ContinueAs(Mine.Children()[0].Number));
        if (!Me.IsMinor) return; // This parent lived to see them grown.
        Assert.Contains("when you are 18", No(new ApplyForJob("fast_food_worker")));
        Assert.Contains("when you are 18", No(new PlanChild(true, "")));
        Assert.Equal(Money.Zero, _world.Life.MonthlySpending(Me));
        Assert.Empty(Mine.Candidates);
        while (Me.AgeOn(_world.Today) < 18) TestPack.Run(_world, 10);
        TestPack.Run(_world, 2);
        Assert.False(Me.IsMinor);
        Assert.Equal(3, Mine.Candidates.Count);
        Ok(new ApplyForJob("fast_food_worker"));
    }

    [Fact]
    public void Without_children_the_run_ends_and_a_money_goal_is_not_won()
    {
        _world = TestPack.NewQuietWorld(5, new RunRules { Aging = true, Mode = GameMode.WealthTarget, Target = Money.FromUnits(1_000_000_000) });
        Die();
        Assert.True(Mine.IsOver && Me.IsGone && _world.Goal.IsDone && _world.Goal.EndedEarly);
        Assert.DoesNotContain(Honors.All, item => item.Id == "goal" && item.IsEarned(_world, new RunMarks()));
        Assert.Contains("over", No(new ApplyForJob("fast_food_worker")));
        RunResult result = GoalReader.Result(_world, new RunMarks(), "x", 1);
        Assert.False(result.Counts(RecordKind.Result));
        _world.TakeEvents();
        TestPack.Run(_world, 60);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void Marriage_and_a_living_trust_save_tax_and_court_costs()
    {
        Give(40_000_000);
        EstateBill alone = _world.EstateOf(Me);
        Assert.Equal(_world.Taxes.Rules.EstateExemption, alone.Exempt);
        Assert.Equal(_world.CourtCostsOf(alone.Worth), alone.CourtCosts);
        Assert.Equal((alone.Worth - alone.CourtCosts - alone.Exempt) * Fix.Ratio(40, 100), alone.Tax);
        Ok(new MakeLivingTrust());
        Assert.Equal(Money.Zero, _world.EstateOf(Me).CourtCosts);
        Assert.Contains("already", No(new MakeLivingTrust()));
        GetMarried();
        EstateBill married = _world.EstateOf(Me);
        Assert.Equal(_world.Taxes.Rules.EstateExemption * Fix.FromInt(2), married.Exempt);
        Assert.True(married.Tax < alone.Tax);

        // 4% of the first million, 1% up to 25 million and 0.5% above, in the prices of the first day.
        GameWorld fresh = TestPack.NewQuietWorld(1);
        Assert.Equal(Money.FromUnits(20_000), fresh.CourtCostsOf(Money.FromUnits(500_000)));
        Assert.Equal(Money.FromUnits(40_000 + 240_000 + 25_000), fresh.CourtCostsOf(Money.FromUnits(30_000_000)));
    }

    [Fact]
    public void What_a_trust_gets_is_gone_for_good_and_counts_against_the_limits()
    {
        Give(60_000_000);
        Assert.Contains("needs a child", No(new OpenTrust("Later", "cash", Money.FromUnits(1_000))));
        GetMarried();
        HaveBaby();
        Money allowance = _world.AllowanceLeft(Mine), exemption = _world.ExemptionLeft(Mine), before = _world.NetWorthOf(Me);
        Assert.Equal(_world.Taxes.Rules.GiftAllowance * Fix.FromInt(2), allowance);
        Ok(new OpenTrust("Later", "cash", allowance));
        Trust trust = Assert.Single(Mine.Trusts);
        Money fee = Rules.FamilyTrustCost * _world.Macro.PriceLevel;
        Assert.Equal(before - allowance - fee, _world.NetWorthOf(Me));
        Assert.Equal(allowance, _world.TrustWorth(trust));
        Assert.Equal(exemption, _world.ExemptionLeft(Mine));
        Assert.Equal(Money.Zero, _world.AllowanceLeft(Mine));

        Ok(new GiveToTrust(trust.Number, Money.FromUnits(1_000_000)));
        Assert.InRange((exemption - _world.ExemptionLeft(Mine) - Money.FromUnits(1_000_000)).Cents, -100, 100);
        Money rest = _world.ExemptionLeft(Mine), cash = Cash;
        Ok(new GiveToTrust(trust.Number, rest + Money.FromUnits(1_000_000)));
        Assert.InRange((cash - Cash - rest - Money.FromUnits(1_400_000)).Cents, -100, 100);
        Assert.True(_world.ExemptionLeft(Mine) < Money.FromUnits(1));
        Assert.Contains("no longer yours", No(new TakeFromTrust(trust.Number, Money.FromUnits(500))));
        Assert.Contains("in the bank", No(new GiveToTrust(trust.Number, Cash + Money.FromUnits(1))));
        Assert.False(Do(new TransferMoney(trust.Cash, _world.PlayerCash, Money.FromUnits(5))).Accepted);

        Ok(new SetTrust(trust.Number, "cash", true));
        Assert.Equal(Money.Zero, Me.FamilyCosts);
        Money held = _world.TrustWorth(trust);
        TestPack.Run(_world, 62);
        Assert.True(_world.TrustWorth(trust) < held);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void Nobody_can_give_away_what_lenders_are_owed()
    {
        Give(1_000_000);
        Ok(new PlanChild(true, ""));
        TestPack.Run(_world, Rules.AdoptionDays + 1);
        Me.Credit.Add(new CreditAccount { Kind = CreditKind.Loan, Name = "Loan", Opened = _world.Today, Balance = Money.FromUnits(400_000), Borrowed = Money.FromUnits(400_000), Rate = Fix.Ratio(8, 100), Payment = Money.FromUnits(5_000) });
        Assert.Contains("Lenders come first", No(new OpenTrust("Hidden", "cash", Money.FromUnits(700_000))));
        Ok(new OpenTrust("Fair", "cash", Money.FromUnits(50_000)));
    }

    [Fact]
    public void A_trustee_invests_pays_out_to_the_next_generation_and_keeps_its_plan()
    {
        _world = TestPack.NewWorld(6, new RunRules { Aging = true, Surprises = false });
        Give(10_000_000);
        Ok(new PlanChild(true, ""));
        TestPack.Run(_world, Rules.AdoptionDays + 1);
        Ok(new OpenTrust("Shares", "shares", Money.FromUnits(2_000_000)));
        Trust trust = Mine.Trusts[0];
        TestPack.Run(_world, 45);
        BrokerAccount account = _world.Broker.AccountOf(trust.Actor)!;
        Money worth = _world.TrustWorth(trust), held = _world.Broker.HeldValue(account);
        Assert.InRange((double)(held.Cents / (decimal)worth.Cents), 0.88, 0.98);
        Ok(new SetTrust(trust.Number, "mix", false));
        TestPack.Run(_world, 30);
        Assert.Equal(2, account.Lots.Where(lot => lot.Shares > 0).Select(lot => lot.Listing).Distinct().Count());

        Age(40);
        Die();
        Relative child = Mine.Children()[0];
        Ok(new ContinueAs(child.Number));
        Assert.Contains("your parents", No(new GiveToTrust(trust.Number, Money.FromUnits(500))));
        Money before = Cash, all = _world.TrustWorth(trust);
        Money wanted = all * Fix.Ratio(60, 100);
        Ok(new TakeFromTrust(trust.Number, wanted));
        TestPack.Run(_world, 30);
        Assert.Equal(Money.Zero, trust.Promised);
        Assert.Equal(wanted, trust.TakenOut);
        Assert.True(Cash > before + wanted * Fix.Ratio(90, 100));
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void Shares_count_as_bought_on_the_last_day_and_unsecured_debt_ends()
    {
        _world = TestPack.NewWorld(7, new RunRules { Aging = true, Surprises = false });
        Give(500_000);
        Ok(new PlanChild(true, ""));
        TestPack.Run(_world, Rules.AdoptionDays + 1);
        Ok(new OpenBrokerage(Money.FromUnits(300_000)));
        Ok(new PlaceOrder("whole_market_fund", TradeSide.Buy, TradeType.Market, 500, 0, false));
        TestPack.Run(_world, 200);
        Age(45);
        Die();
        Lot lot = _world.PlayerBroker!.Lots.Single(item => item.Shares > 0);
        Assert.Equal(_world.Broker.ValueOf(lot.Listing, lot.Shares), lot.Cost);

        Ok(new ContinueAs(Mine.Children()[0].Number));
        Me.Credit.Add(new CreditAccount { Kind = CreditKind.Loan, Name = "Loan", Opened = _world.Today, Balance = Money.FromUnits(90_000_000), Borrowed = Money.FromUnits(90_000_000), Rate = Fix.Ratio(1, 100), Payment = Money.FromUnits(1) });
        Give(100_000);
        Ok(new PlanChild(true, ""));
        TestPack.Run(_world, Rules.AdoptionDays + 1);
        Die();
        Assert.True(Mine.Estate.Cleared >= Money.FromUnits(80_000_000));
        Assert.Equal(Money.Zero, Mine.Estate.Tax);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void Tax_that_cash_cannot_carry_is_paid_off_over_ten_years()
    {
        _world = TestPack.NewWorld(8, new RunRules { Aging = true, Surprises = false });
        Give(80_000_000);
        Ok(new PlanChild(true, ""));
        TestPack.Run(_world, Rules.AdoptionDays + 1);
        Ok(new OpenBrokerage(Cash - Money.FromUnits(100_000)));
        Age(45);
        Ok(new PlaceOrder("whole_market_fund", TradeSide.Buy, TradeType.Market, 1_000, 0, false));
        Die();
        Assert.True(Mine.Estate.Later > Money.FromUnits(1_000_000));
        CreditAccount plan = Me.Credit.Accounts.Single(item => item.Kind == CreditKind.EstatePlan);
        Assert.Equal(Mine.Estate.Later, plan.Balance);
        Ok(new ContinueAs(Mine.Children()[0].Number));
        Ok(new MoveBrokerageCash(Money.FromUnits(30_000_000), false));
        TestPack.Run(_world, 65);
        Assert.True(plan.Balance < Mine.Estate.Later);
        Ok(new PayDebt(plan.Number, plan.Balance));
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void A_family_is_the_same_after_saving_also_in_the_middle_of_a_goodbye()
    {
        Older(1);
        Ok(new OpenTrust("Later", "cash", Money.FromUnits(100_000)));
        Ok(new PlanChild(false, "Lou"));
        GameWorld copy = Reopen(_world);
        TestPack.Run(_world, 400);
        TestPack.Run(copy, 400);
        Assert.Equal(_world.StateHash(), copy.StateHash());
        Age(60);
        Die();
        copy = Reopen(_world);
        Assert.True(copy.FamilyOf(copy.Player).IsWaiting);
        int number = Mine.Children()[1].Number;
        Ok(new ContinueAs(number));
        Assert.True(copy.Submit(copy.Player, copy.Actors.LastNumber(copy.Player) + 1, new ContinueAs(number)).Accepted);
        TestPack.Run(_world, 200);
        TestPack.Run(copy, 200);
        Assert.Equal(_world.StateHash(), copy.StateHash());
    }

    private static GameWorld Reopen(GameWorld world)
    {
        var record = new RunRecord();
        record.Watch(world);
        byte[] bytes = SaveFile.Create(new SaveHeader { RunId = "x", EraId = TestPack.Modern.Id }, world, record, false).ToBytes();
        GameWorld copy = SaveFile.FromBytes(bytes).Restore(TestPack.Modern.Settings.OnlyPeople());
        Assert.Equal(world.StateHash(), copy.StateHash());
        return copy;
    }

    [Fact]
    public async Task Time_stands_still_until_somebody_carries_on()
    {
        var game = new LocalGameService(9, TestPack.Modern, new RunRules { Aging = true, Surprises = false });
        _world = game.World;
        Give(3_000_000);
        Ok(new PlanChild(true, ""));
        TestPack.Run(_world, Rules.AdoptionDays + 1);
        Die();
        long tick = _world.CurrentTick;
        game.Speed = GameSpeed.Fast;
        Assert.Equal(0, game.Update(1_000));
        AwayReport report = game.SkipToNextQuarter();
        Assert.Equal(0, report.Days);
        Assert.Equal(tick, _world.CurrentTick);
        FamilyView view = await game.GetFamilyAsync();
        Assert.True(view.IsWaiting && view.Ancestors.Count == 1 && view.LastEstate.Worth > Money.Zero);
        Assert.True((await game.SubmitAsync(new ContinueAs(view.Children[0].Number))).Accepted);
        Assert.True(game.Update(1_000) > 0);
        while (game.Update(1_000) > 0 && _world.CurrentTick < tick + 72) { }
        Assert.Contains(await game.GetAchievementsAsync(), item => item.Id == "passed_on" && item.IsEarned);
    }

    [Theory]
    [InlineData("\"partner_shares\": 0.225", "\"partner_shares\": 2", "partner_shares")]
    [InlineData("{\"age\": 70, \"yearly\": 0.021}", "{\"age\": 70, \"yearly\": 0.001}", "chance_to_die")]
    [InlineData("\"fund\": \"whole_market_fund\", \"share\": 0.95", "\"fund\": \"no_such_fund\", \"share\": 0.95", "is not a fund")]
    [InlineData("\"college_credential\": \"degree\"", "\"college_credential\": \"wizard\"", "is not given by any course")]
    [InlineData("{\"id\": \"studio\", \"fits\": 2}", "{\"id\": \"castle\", \"fits\": 2}", "is not a home")]
    public void Wrong_family_files_are_refused(string old, string with, string said)
    {
        PackException error = Assert.Throws<PackException>(() => EraPack.Load(new TestPack().Replace("family.json", old, with)));
        Assert.Contains(said, error.Message);
    }
}
