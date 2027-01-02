using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Tycoon.Content;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Challenge runs: how they begin, what they leave out, how they are won and lost, and what the screens say.</summary>
public sealed class ChallengeTests : IDisposable
{
    private const string Debt = "million_debt", Bakery = "failing_company", Property = "property_only";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
    private readonly DeviceSettings _settings = new();
    private readonly GameSession _session;
    private readonly AppScreens _app;
    private int _number;

    public ChallengeTests()
    {
        _session = new GameSession(TestPack.Modern, new SaveStore(Path.Combine(_folder, "saves")), "phone", () => 1_000_000, Path.Combine(_folder, "shared"));
        _app = new AppScreens(_session, _settings, PageTests.Guide, new AppTools { NewSeed = () => 7 });
        _settings.Lessons = _settings.Tips = false;
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private static RunRules For(string id, bool aging = false)
    {
        RunRules rules = RunRules.ForChallenge(id);
        rules.Aging = aging;
        return rules;
    }

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);

    private void Give(GameWorld world, long dollars) =>
        Assert.True(world.Submit(world.CentralBank, ++_number, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(dollars))).Accepted);

    // ---- A million in debt ----------------------------------------------------------------------------------

    [Fact]
    public void The_debt_is_there_from_the_first_day_and_takes_a_part_of_the_pay()
    {
        GameWorld world = TestPack.NewQuietWorld(3, For(Debt));
        CreditAccount debt = world.ChallengeDebt!;
        Assert.Equal((CreditKind.OldDebt, Money.FromUnits(1_000_000), Fix.Ratio(1, 100)), (debt.Kind, debt.Balance, debt.Rate));
        Assert.Equal(Money.FromUnits(2_000), world.GetAccount(world.PlayerCash).Balance);
        Assert.True(world.NetWorthOf(world.PlayerPerson) < Money.FromUnits(-990_000));
        TestPack.Run(world, 40);
        Assert.Equal(Money.FromUnits(100), debt.Payment);

        world.PlayerPerson.Job = "analyst";
        world.PlayerPerson.YearlyPay = Money.FromUnits(120_000);
        world.PlayerPerson.JobStarted = world.PlayerPerson.PaidThrough = world.Today;
        TestPack.Run(world, 70);
Assert.Equal(Money.FromCents(world.Life.YearlyIncome(world.PlayerPerson).Cents / 12) * Fix.Ratio(1, 10), debt.Payment);
        Assert.InRange(debt.Payment.Cents, 95_000, 110_000);
        Assert.True(world.IsInChallenge);
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    /// <summary>A debt that is paid with another debt is not gone.</summary>
    [Fact]
    public void Paying_it_off_wins_once_nothing_more_is_owed_than_owned()
    {
        GameWorld world = TestPack.NewQuietWorld(3, For(Debt));
        Give(world, 999_000);
        Assert.True(Do(world, new PayDebt(world.Goal.Debt, Money.FromUnits(1_000_000))).Accepted);
        TestPack.Run(world, 2);
        Assert.True(world.ChallengeDebt == null && world.NetWorthOf(world.PlayerPerson) < Money.Zero && world.IsInChallenge);

        Give(world, 60_000);
        TestPack.Run(world, 2);
        Assert.Equal((true, Medal.Gold, ChallengeLoss.None), (world.Goal.IsDone, world.Goal.Medal, world.Goal.Loss));
        GameDate day = world.Goal.DoneOn;
        TestPack.Run(world, 5);
        Assert.Equal(day, world.Goal.DoneOn);
    }

    [Fact]
    public void Bankruptcy_loses_it_and_the_run_goes_on()
    {
        GameWorld world = TestPack.NewQuietWorld(3, For(Debt));
        Assert.True(Do(world, new FileBankruptcy()).Accepted);
        world.TakeEvents();
        TestPack.Run(world, 2);
        Assert.Equal((ChallengeLoss.Bankrupt, Medal.None, false), (world.Goal.Loss, world.Goal.Medal, world.IsInChallenge));
        Assert.Equal(Fix.Zero, world.ChallengeProgress);
        Assert.Contains(world.TakeEvents(), item => item.Kind == GameEventKind.Personal && item.Notice.Text.Contains("The challenge is lost, because you went bankrupt"));
        TestPack.Run(world, 40);
        Assert.Equal(ChallengeLoss.Bankrupt, world.Goal.Loss);
    }

    [Theory]
    [InlineData(-1, Medal.Gold)]
    [InlineData(1, Medal.Silver)]
    [InlineData(9_999, Medal.Bronze)]
    public void The_medal_depends_on_the_day(int late, Medal expected)
    {
        GameWorld world = TestPack.NewQuietWorld(3, For(Debt));
        TestPack.Run(world, 20);

        // The numbers of the run itself count, not those of the era pack.
        world.Rules.GoldDays = late == 9_999 ? 2 : 20 - late;
        world.Rules.SilverDays = late == 9_999 ? 3 : 30;
        Give(world, 1_200_000);
        Assert.True(Do(world, new PayDebt(world.Goal.Debt, Money.FromUnits(1_001_000))).Accepted);
        TestPack.Run(world, 1);
        Assert.Equal(expected, world.Goal.Medal);
    }

    [Fact]
    public void It_has_to_be_won_in_one_lifetime()
    {
        GameWorld world = TestPack.NewQuietWorld(3, For(Debt, true));
        world.FamilyOf(world.Player).Generation = 2;
        TestPack.Run(world, 2);
        Assert.Equal(ChallengeLoss.Died, world.Goal.Loss);
    }

    // ---- The failing bakery ---------------------------------------------------------------------------------

    [Fact]
    public void The_bakery_loses_money_and_closes_if_nobody_does_anything()
    {
        GameWorld world = TestPack.NewBusinessWorld(3, For(Bakery));
        Firm firm = world.ChallengeFirm!;
        Assert.Equal(("bakery", 6, world.Player), (firm.Kind.Id, firm.Sites, firm.Owner));
        Assert.True(firm.Debt > Money.FromUnits(300_000) && firm.Debt == world.Rules.Target && firm.Reports[^1].OwnProfit < Money.Zero);
        Assert.Equal(0, GameWorld.GoodQuartersOf(firm));
        Assert.Equal(Money.Zero, world.LedgerSum());
        for (int day = 0; day < 365 * 6 && world.IsInChallenge; day++) TestPack.Run(world, 1);
        Assert.Equal((ChallengeLoss.BusinessGone, Medal.None), (world.Goal.Loss, world.Goal.Medal));
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    [Fact]
    public void Four_good_quarters_and_no_loan_win_it()
    {
        GameWorld world = TestPack.NewBusinessWorld(3, For(Bakery));
        Firm firm = world.ChallengeFirm!;

        // Quarters from before the player had it do not count.
        foreach (FirmReport old in firm.Reports) old.Sales = Money.FromUnits(50_000_000);
        Assert.Equal(0, GameWorld.GoodQuartersOf(firm));
        firm.Reports.Clear();
        GameDate day = world.Today;
        for (int i = 0; i < 3; i++) firm.Reports.Add(new FirmReport { Year = day.Year + i / 4, Quarter = i % 4 + 1, Sales = Money.FromUnits(1_000) });
        Assert.Equal(3, GameWorld.GoodQuartersOf(firm));
        Give(world, 2_000_000);
        Assert.True(Do(world, new MoveFirmMoney(firm.Number, Money.FromUnits(1_500_000), true)).Accepted);
        TestPack.Run(world, 2);
        Assert.True(world.IsInChallenge && world.ChallengeProgress > Fix.Ratio(3, 10) && world.ChallengeProgress < Fix.One);
        firm.Reports.Add(new FirmReport { Year = day.Year, Quarter = 4, Sales = Money.FromUnits(1_000) });
        TestPack.Run(world, 1);
        Assert.True(world.IsInChallenge, "The loan is still there.");
        Assert.True(Do(world, new RepayFirmLoan(firm.Number, firm.Debt)).Accepted);
        TestPack.Run(world, 2);
        Assert.Equal((true, Medal.Gold), (world.Goal.IsDone, world.Goal.Medal));
        Assert.Equal(Fix.One, world.ChallengeProgress);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Selling_or_closing_it_loses(bool close)
    {
        GameWorld world = TestPack.NewBusinessWorld(3, For(Bakery));
        CommandResult result = Do(world, close ? new CloseFirm(world.Goal.Firm) : new SellFirm(world.Goal.Firm));
        if (!result.Accepted) result = Do(world, new CloseFirm(world.Goal.Firm));
        Assert.True(result.Accepted, result.Message);
        TestPack.Run(world, 2);
        Assert.Equal(ChallengeLoss.BusinessGone, world.Goal.Loss);
    }

    // ---- Nothing but property -------------------------------------------------------------------------------

    private static readonly Command[] Closed =
    {
        new OpenBrokerage(Money.FromUnits(1_000)), new SetRetirementShare(Fix.Ratio(5, 100)), new StartFund("Riley Capital", Money.FromUnits(1_000)),
    };

    [Fact]
    public void Only_what_is_on_the_list_is_open_until_it_is_over()
    {
        GameWorld world = TestPack.NewWorld(3, For(Property));
        string no = world.Challenge!.NotAllowed;
        foreach (Command command in Closed)
        {
            CommandResult refused = Do(world, command);
            Assert.Equal((CommandCode.NotAllowed, no), (refused.Code, refused.Message));
        }
        Assert.True(Do(world, new ApplyForJob("fast_food_worker")).Accepted);

        // The others in the world are not in a challenge.
        Give(world, 10);
        world.Goal.IsDone = true;
        CommandResult opened = Do(world, Closed[0]);
        Assert.True(opened.Accepted, opened.Message);
    }

    [Fact]
    public void Property_after_every_debt_wins_it_and_cash_does_not()
    {
        GameWorld world = TestPack.NewWorld(3, For(Property));
        Give(world, 9_000_000);
        TestPack.Run(world, 2);
        Assert.True(world.IsInChallenge && world.PropertyAfterDebts < Money.Zero && world.ChallengeProgress == Fix.Zero);
        for (int place = 0; place < world.Estate.Map.HomeNeighborhoods && world.PropertyAfterDebts < world.Rules.Target; place++)
        {
            foreach (Lot ground in world.Estate.Lots.In(place))
            {
                Holding lot = world.Estate.Of(ground);
                if (lot.Owner != null || lot.Building < 0 || world.Estate.AuctionOf(lot.Lot) != null || !world.Estate.ListingOf(lot).ForSale) continue;
                Money asking = world.Estate.ListingOf(lot).Asking;
                if (asking > Money.FromUnits(900_000) || world.PropertyAfterDebts >= world.Rules.Target) continue;
                CommandResult result = Do(world, new BuyLot(lot.Lot, asking, Money.Zero, 0, false));
                Assert.True(result.Accepted, result.Message);
            }
        }
        Assert.True(world.PropertyAfterDebts >= world.Rules.Target, world.PropertyAfterDebts + " of property");
        TestPack.Run(world, 1);
        Assert.Equal((true, Medal.Gold), (world.Goal.IsDone, world.Goal.Medal));
        CommandResult opened = Do(world, Closed[0]);
        Assert.True(opened.Accepted, "Everything opens once it is won. " + opened.Message);
    }

    [Fact]
    public void Bankruptcy_loses_this_one_too()
    {
        GameWorld world = TestPack.NewWorld(3, For(Property));
        world.Life.AddBusinessDebt(world.PlayerPerson, Money.FromUnits(900_000), Fix.Ratio(5, 100), world.Today);
        Assert.True(Do(world, new FileBankruptcy()).Accepted);
        TestPack.Run(world, 1);
        Assert.Equal(ChallengeLoss.Bankrupt, world.Goal.Loss);
    }

    /// <summary>A new kind of command must be put in an area, or the property challenge would close it without a reason.</summary>
    [Fact]
    public void Every_command_belongs_to_a_part_of_the_game()
    {
        string[] outside = { nameof(TransferMoney), nameof(OwnerAction), nameof(SetBaseRate), nameof(SetRatePolicy), nameof(TriggerMacroShock), nameof(SetTaxRate) };
        List<Type> kinds = typeof(Command).Assembly.GetTypes().Concat(typeof(GameWorld).Assembly.GetTypes()).Distinct().Where(type => type.IsSubclassOf(typeof(Command)) && !type.IsAbstract).ToList();
        Assert.True(kinds.Count > 100);
        string lost = string.Join(" ", kinds.Where(type => !type.IsSubclassOf(typeof(OwnerCommand)) && GameWorld.AreaOf((Command)RuntimeHelpers.GetUninitializedObject(type)) == PlayArea.Other).Select(type => type.Name).Except(outside));
        Assert.Equal("", lost);
    }

    [Fact]
    public async Task Weekly_goals_never_ask_for_something_that_is_closed()
    {
        var game = new LocalGameService(3, TestPack.Modern, For(Property));
        game.UseClock(() => 20_822L * 86_400_000);
        game.Step();
        for (int i = 0; i < 60; i++)
        {
            WeeklyView week = await game.GetWeeklyAsync();
            Assert.Equal(3, week.Offers.Count);
            Assert.DoesNotContain(week.Offers, offer => offer.Area == GoalArea.Trading || offer.Area == GoalArea.Business || offer.Area == GoalArea.Banking);
            await game.OtherWeeklyAsync();
        }
    }

    // ---- Rules, saves and records ---------------------------------------------------------------------------

    [Fact]
    public void A_challenge_needs_a_name_from_the_pack_and_no_background()
    {
        Assert.Null(For(Debt).Problem());
        Assert.NotNull(For("").Problem());
        Assert.NotNull(new RunRules { Challenge = Debt }.Problem());
        RunRules both = For(Debt);
        both.Start = "graduate";
        Assert.NotNull(both.Problem());
        Assert.Throws<ArgumentException>(() => TestPack.NewQuietWorld(1, For("walk_on_water")));
    }

    [Theory]
    [InlineData(Debt)]
    [InlineData(Bakery)]
    [InlineData(Property)]
    public void A_challenge_goes_on_after_it_was_saved(string id)
    {
        var game = new LocalGameService(3, TestPack.Modern, For(id));
        for (int hour = 0; hour < 24 * 40; hour++) game.Step();
        LocalGameService again = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern);
        Assert.Equal(game.World.StateHash(), again.World.StateHash());
        Assert.Equal((id, game.World.Rules.GoldDays, game.World.Rules.Target, game.World.Goal.Debt, game.World.Goal.Firm),
            (again.World.Challenge!.Id, again.World.Rules.GoldDays, again.World.Rules.Target, again.World.Goal.Debt, again.World.Goal.Firm));
        Assert.Equal(id == Debt, again.World.ChallengeDebt != null);
        Assert.Equal(id == Bakery, again.World.ChallengeFirm != null);
        for (int hour = 0; hour < 24 * 20; hour++)
        {
            game.Step();
            again.Step();
        }
        Assert.Equal(game.World.StateHash(), again.World.StateHash());
    }

    [Fact]
    public void Saves_from_before_challenges_have_none()
    {
        byte[] old = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "golden", "saves", "format-37.tycoonsave"));
        GameWorld world = LocalGameService.Open(SaveFile.FromBytes(old), TestPack.Modern).World;
        Assert.True(world.Challenge == null && !world.IsInChallenge && world.Rules.Challenge.Length == 0 && world.Goal.Medal == Medal.None);
    }

    [Fact]
    public void Only_won_challenges_are_among_the_best_runs_and_the_fastest_is_first()
    {
        var book = new RecordBook(Path.Combine(_folder, "records.json"), new SaveDisk());
        RunResult Run(string id, Medal medal, int days, string challenge = Debt) =>
            new() { RunId = id, Seed = (ulong)days, Mode = GameMode.Challenge, Challenge = challenge, ChallengeName = "The " + challenge, IsDone = true, Medal = medal, DaysToGoal = days, BestWorth = Money.FromUnits(5) };
        book.Note(Run("slow", Medal.Bronze, 5_000));
        book.Note(Run("fast", Medal.Silver, 3_000));
        book.Note(Run("lost", Medal.None, 10));
        book.Note(Run("other", Medal.Gold, 900, Bakery));
        book.Save();
        book = new RecordBook(Path.Combine(_folder, "records.json"), new SaveDisk());
        Assert.Equal(new[] { "The " + Debt, "The " + Bakery }.Order(), book.Groups(GameMode.Challenge).Order());
        Assert.Equal(new[] { "fast", "slow" }, book.Best(GameMode.Challenge, RecordKind.Result, "The " + Debt, 10).Select(run => run.RunId));
        Assert.Equal((Medal.Silver, Medal.Gold, Medal.None), (book.BestMedal(Debt), book.BestMedal(Bakery), book.BestMedal(Property)));
    }

    [Theory]
    [InlineData("\"start\": \"graduate\"", "\"start\": \"astronaut\"", "start")]
    [InlineData("\"kind\": \"bakery\"", "\"kind\": \"moon_base\"", "kind")]
    [InlineData("\"goal\": \"clear_debt\"", "\"goal\": \"be_nice\"", "goal")]
    [InlineData("\"allowed\": [\"life\"", "\"allowed\": [\"magic\"", "allowed")]
    [InlineData("\"silver_days\": 3285", "\"silver_days\": 5", "silver_days")]
    public void The_pack_is_checked(string old, string with, string field)
    {
        PackException error = Assert.Throws<PackException>(() => EraPack.Load(new TestPack().Replace("challenges.json", old, with)));
        Assert.Contains(error.Problems, problem => problem.ToString().Contains("challenges.json") && problem.ToString().Contains(field));
    }

    // ---- Screens --------------------------------------------------------------------------------------------

    private async Task<Page> Front()
    {
        AppFrame frame = await _app.BuildAsync();
        return frame.Sheet ?? frame.Page;
    }

    private async Task<string> Tap(string label, string? key = null)
    {
        Page page = await Front();
        return await (key == null ? page.AllButtons() : page.Items.Single(item => item.Key == key).Buttons).First(button => button.Label == label).Run();
    }

    private async Task<GameWorld> Begin(string id)
    {
        await Tap("Open", "challenges");
        await Tap("Pick", "challenge " + id);
        await Tap("Take this one");
        Assert.Equal("", await Tap("Start playing"));
        await Front();
        return _session.Game!.World;
    }

    private async Task<Page> Show(string place)
    {
        _app.Show(place);
        return await Front();
    }

    private static string Text(Page page) => string.Join("\n", page.Items.Select(item => item.Words));

    [Theory]
    [InlineData(Debt, "$1,000,000 of debt left")]
    [InlineData(Bakery, "0 of 4 good quarters in a row")]
    [InlineData(Property, "of property after debts")]
    public async Task A_challenge_is_picked_played_and_followed(string id, string where)
    {
        GameWorld world = await Begin(id);
        Assert.Equal((GameMode.Challenge, id, ""), (world.Rules.Mode, world.Rules.Challenge, world.Rules.Start));
        Assert.Contains(where, Text(await Show("portfolio")));
        Page goal = await Show("goal");
        Assert.Equal("Your challenge", goal.Title);
        Assert.Contains(where, Text(goal));
        Assert.Contains("Gold until ", Text(goal));
        foreach (string rule in world.Challenge!.Rules) Assert.Contains(rule, Text(goal));
        foreach (PageItem item in goal.Items) foreach (PageButton button in item.Buttons.ToList()) Assert.NotNull(button.Spoken);
        await goal.Items.Single(item => item.Key == "goal").Buttons.Single().Run();
        Assert.NotEqual("goal", (await Front()).Screen);
        Assert.Contains(world.Challenge.Name, Text(await Show("profile")));
    }

    [Fact]
    public async Task Closed_pages_say_so_and_nothing_leads_there()
    {
        GameWorld world = await Begin(Property);
        foreach (string place in new[] { "market", "companies", "banks", "things", "casinos", "trusts", "assetmanager" }) Assert.Contains("Closed in this challenge", Text(await Show(place)));
        foreach (string place in new[] { "property", "work", "credit", "family" }) Assert.DoesNotContain("Closed in this challenge", Text(await Show(place)));
        string[] steps = PageTests.Guide.Steps.Select(step => step.Title).ToArray();
        var seen = new List<string>();
        for (int i = 0; i < steps.Length; i++)
        {
            Page page = await Show("portfolio");
            Assert.DoesNotContain(page.Items, item => item.Key == "brokerage");
            if (page.Items.Find(item => item.Key == "step") is not CardItem card) break;
            seen.Add(card.Title);
            await Tap("Skip", "step");
        }
        Assert.Contains("Get your first paycheck coming", seen);
        Assert.Empty(seen.Except(new[] { "Get your first paycheck coming", "Keep a cushion", "Look at your credit score" }));
        world.Goal.IsDone = true;
        await _session.Game!.SeeResultAsync();
        Assert.DoesNotContain("Closed in this challenge", Text(await Show("market")));
    }

    [Fact]
    public async Task The_game_warns_before_something_that_loses()
    {
        GameWorld world = await Begin(Bakery);
        foreach (string place in new[] { "firmsell:", "firmowner:", "gopublic:" }) Assert.Contains("This would lose the challenge", Text(await Show(place + world.Goal.Firm)));
        Assert.Contains("This would lose the challenge", Text(await Show("bankruptcy")));
        Assert.DoesNotContain("This would lose the challenge", Text(await Show("firm:" + world.Goal.Firm)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_end_is_shown_and_kept(bool won)
    {
        GameWorld world = await Begin(Debt);
        Give(world, 1_200_000);
        Assert.True(Do(world, won ? new PayDebt(world.Goal.Debt, Money.FromUnits(1_001_000)) : new PayDebt(world.Goal.Debt, Money.FromUnits(10))).Accepted);
        if (!won) world.PlayerPerson.Credit.Filing = true;
        for (int hour = 0; hour < 30; hour++) _session.Game!.Step();
        Page result = await Front();
        Assert.Equal(("result", won ? "You won the challenge" : "The challenge is lost"), (result.Screen, result.Title));
        Assert.Contains(won ? "A million in debt: gold" : "You went bankrupt.", Text(result));
        await Tap("Best runs");
        await Tap("Challenges");
        Assert.Equal(won, Text(await Front()).Contains("Gold, with "));
        Assert.Contains(won ? "You won the challenge" : "The challenge is lost", Text(await Show("profile")));
        string report = RunReport.Make(world, new RunMarks(), new WeeklyGoals(), 1);
        Assert.Contains(won ? "won, Gold" : "lost, Bankrupt", report);
        Assert.Contains("million_debt", report);
        _session.Close();
        await Tap("Change", "rules");
        Assert.Equal(won ? "Gold" : "", ((RowItem)(await Front()).Items.Single(item => item.Key == "challenge " + Debt)).Note);
    }
}
