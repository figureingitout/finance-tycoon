using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>The rich list, goals, achievements and the tables of best runs.</summary>
public sealed class GoalTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
    private int _number;
    private long _now = 1_000_000;

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private static LocalGameService New(RunRules rules, ulong seed = 5) => new(seed, TestPack.Modern, rules);
    private GameSession NewSession() => new(TestPack.Modern, new SaveStore(Path.Combine(_folder, "saves")), "phone", () => _now, Path.Combine(_folder, "shared"));

    private void Give(GameWorld world, long dollars)
    {
        CommandResult result = dollars > 0 ? world.Submit(world.CentralBank, ++_number, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(dollars)))
            : world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, new TransferMoney(world.PlayerCash, world.MoneyIssuer, Money.FromUnits(-dollars)));
        Assert.True(result.Accepted, result.Message);
    }

    private static void Days(LocalGameService game, int days)
    {
        for (int i = 0; i < days * GameClock.TicksPerDay; i++) game.Step();
    }

    // ---- The rich list --------------------------------------------------------------------------------------

    [Fact]
    public void Fortunes_are_real_shares_at_real_prices()
    {
        GameWorld world = TestPack.NewWorld(7);
        TestPack.Run(world, 45);
        List<RichPlace> list = world.RichList();
        Assert.Equal(50, list.Count);
        Assert.Equal(50, list.Select(p => p.Person.Name).Distinct().Count());
        Assert.InRange(list.Select(p => p.Person.LastName).Distinct().Count(), 20, 30);
        foreach (RichPlace item in list)
        {
            Money shares = Money.Zero;
            foreach (FamilyStake stake in item.Person.Stakes) shares += Exchange.Cost(world.Exchange.Listings[stake.Listing].Last, stake.Shares);
            Assert.Equal(item.Worth, shares + item.Person.Other);
        }
        foreach (Company company in world.Companies.Companies)
            Assert.True(list.Sum(p => p.Person.Stakes.Where(s => s.Listing == company.Listing).Sum(s => s.Shares)) <= company.Shares, company.Settings.Id);
        Assert.Contains(list, p => p.Person.Stakes.Count > 0);
    }

    /// <summary>A cheap company can buy back most of its own shares over the years. The family has to sell some of its shares too.</summary>
    [Fact]
    public void A_family_never_keeps_more_of_a_company_than_there_is()
    {
        GameWorld world = TestPack.NewWorld(7);
        RichPerson owner = world.RichList().First(place => place.Person.Stakes.Count > 0).Person;
        int listing = owner.Stakes[0].Listing;
        owner.Stakes[0].Shares = world.Companies.At(listing)!.Shares * 5;
        Money other = owner.Other;
        TestPack.Run(world, 1);
        long family = world.RichList().Sum(place => place.Person.Stakes.Where(s => s.Listing == listing).Sum(s => s.Shares));
        Assert.InRange(family, 1, world.Companies.At(listing)!.Shares * 3 / 4 + 1);
        Assert.True(owner.Other > other);
    }

    [Fact]
    public void The_richest_people_never_react_to_the_player()
    {
        GameWorld poor = TestPack.NewWorld(9), rich = TestPack.NewWorld(9);
        Give(rich, 5_000_000_000_000);
        TestPack.Run(poor, 65);
        TestPack.Run(rich, 65);
        Assert.Equal(poor.RichList().Select(p => (p.Person.Name, p.Worth)), rich.RichList().Select(p => (p.Person.Name, p.Worth)));
        Assert.Equal(1, rich.PlaceOf(rich.NetWorthOf(rich.PlayerPerson)));
    }

    [Fact]
    public void More_money_is_never_a_worse_place_and_the_list_is_exact()
    {
        GameWorld world = TestPack.NewWorld(11);
        long before = long.MaxValue;
        foreach (long dollars in new[] { -1_000_000L, -10, 0, 1, 500, 999, 1_000, 20_000, 1_000_000, 70_000_000, 999_999_999, 3_000_000_000, 11_000_000_000, 40_000_000_000, 400_000_000_000, 90_000_000_000_000 })
        {
            long place = world.PlaceOf(Money.FromUnits(dollars));
            Assert.InRange(place, 1, before);
            before = place;
        }
        Assert.Equal(1, before);
        List<RichPlace> list = world.RichList();
        for (int i = 0; i < list.Count; i++) Assert.Equal(i + 1, world.PlaceOf(list[i].Worth));
    }

    [Fact]
    public async Task The_player_joins_the_list_and_each_person_adds_up()
    {
        LocalGameService game = New(new RunRules());
        RichListView far = await game.GetRichListAsync();
        Assert.Equal(50, far.Rows.Count);
        Assert.DoesNotContain(far.Rows, row => row.Number == 0);
        Assert.Equal(far.Rows[^1].Name, far.Ahead!.Name);
        Assert.True(far.MyPlace > 1_000_000);

        Give(game.World, far.Rows[9].Worth.Cents / 100 + 1_000);
        RichListView near = await game.GetRichListAsync();
        Assert.Equal(10, near.MyPlace);
        Assert.Equal(0, near.Rows[9].Number);
        Assert.Equal(near.Rows[8].Name, near.Ahead!.Name);
        Assert.Equal(Enumerable.Range(1, 50), near.Rows.Select(row => row.Place));
        Assert.Null(await game.GetRichPersonAsync(987_654));
        foreach (RichRow row in near.Rows.Where(row => row.Number > 0))
        {
            RichPersonView person = (await game.GetRichPersonAsync(row.Number))!;
            Assert.Equal(row.Worth.Cents, person.Stakes.Sum(stake => stake.Worth.Cents) + person.Other.Cents);
            Assert.All(person.Family, other => Assert.EndsWith(row.Name.Split(' ')[^1], other.Name));
        }
        Days(game, 1);
        Assert.Contains(await game.GetNewsAsync(NewsGroup.You), item => item.Topic == NoticeTopic.Rich && item.Text.Contains("on the rich list"));
    }

    // ---- Goals ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_run_of_years_ends_on_the_day_it_says_and_the_result_stays()
    {
        LocalGameService game = New(RunRules.TimeBased(1));
        Assert.Equal(GameDate.Of(2028, 1, 1), (await game.GetGoalAsync()).Ends);
        Days(game, 330);
        Assert.Contains(await game.GetComingUpAsync(), item => item.Topic == NoticeTopic.Goal && item.Text == "Your year ends" && item.Date == GameDate.Of(2028, 1, 1));
        Assert.False(game.World.Goal.IsDone);
        Days(game, 35);
        GoalView goal = await game.GetGoalAsync();
        Assert.True(goal.IsDone && !goal.ResultSeen);
        Assert.Equal(GameDate.Of(2028, 1, 1), goal.DoneOn);
        Assert.Equal(Fix.One, goal.Progress);
        Assert.True(goal.DonePlace > 50);
        Give(game.World, 9_000_000);
        Days(game, 40);
        Assert.Equal((goal.DoneOn, goal.DoneWorth, goal.DonePlace), ((await game.GetGoalAsync()).DoneOn, (await game.GetGoalAsync()).DoneWorth, (await game.GetGoalAsync()).DonePlace));
        Assert.Single(await game.GetNewsAsync(NewsGroup.You), item => item.Topic == NoticeTopic.Goal);
    }

    [Fact]
    public void A_world_without_a_rich_list_still_has_goals()
    {
        GameWorld world = TestPack.NewQuietWorld(3, RunRules.TimeBased(1));
        TestPack.Run(world, 365);
        Assert.True(world.Goal.IsDone);
        Assert.Equal(0, world.Goal.Place);
    }

    [Fact]
    public async Task A_goal_that_must_be_held_starts_over_after_a_fall()
    {
        LocalGameService game = New(RunRules.WealthTarget(Money.FromUnits(1_000_000), 30));
        GameWorld world = game.World;
        Days(game, 3);
        Assert.Equal(0, world.Goal.HeldDays);
        Give(world, 1_500_000);
        Days(game, 20);
        Assert.Equal(20, world.Goal.HeldDays);
        Assert.Contains(await game.GetComingUpAsync(), item => item.Topic == NoticeTopic.Goal);
        Give(world, -1_000_000);
        Days(game, 1);
        Assert.Equal(0, world.Goal.HeldDays);
        Give(world, 1_000_000);
        GameDate again = world.Today.AddDays(1);
        Days(game, 30);
        Assert.False(world.Goal.IsDone);
        Assert.Equal(again.AddDays(30), (await game.GetComingUpAsync()).Single(item => item.Topic == NoticeTopic.Goal).Date);
        Days(game, 1);
        Assert.True(world.Goal.IsDone);
        Assert.Equal(again.AddDays(30), world.Goal.DoneOn);
        Days(game, 1);
        Assert.Contains(await game.GetAchievementsAsync(), item => item.Id == "goal" && item.IsEarned);
    }

    [Fact]
    public async Task The_richest_person_goal_needs_first_place()
    {
        LocalGameService game = New(RunRules.WealthTarget(Money.Zero));
        Money first = game.World.RichList()[0].Worth;
        Give(game.World, first.Cents / 200);
        Days(game, 2);
        GoalView half = await game.GetGoalAsync();
        Assert.False(half.IsDone);
        Assert.InRange(half.Progress.ToDecimal(), 0.4m, 0.6m);
        Give(game.World, first.Cents / 100);
        Days(game, 1);
        Assert.True(game.World.Goal.IsDone);
        Assert.Equal(1, game.World.Goal.Place);
        Assert.Contains(await game.GetNewsAsync(NewsGroup.You), item => item.Text == "You are the richest person in the world.");
    }

    [Theory]
    [InlineData(Difficulty.Easy)]
    [InlineData(Difficulty.Hard)]
    public async Task Difficulty_changes_everyday_life_but_never_the_market(Difficulty level)
    {
        LocalGameService normal = New(new RunRules()), other = New(new RunRules { Difficulty = level });
        Money usual = (await normal.GetLifeAsync()).MonthlySpending, now = (await other.GetLifeAsync()).MonthlySpending;
        Assert.True(level == Difficulty.Easy ? now < usual : now > usual);
        Fix chance = (await normal.GetJobsAsync()).Max(job => job.Chance), changed = (await other.GetJobsAsync()).Max(job => job.Chance);
        Assert.True(level == Difficulty.Easy ? changed >= chance : changed <= chance);
        Days(normal, 40);
        Days(other, 40);
        Assert.Equal(normal.World.Exchange.Listings.Select(l => l.Last), other.World.Exchange.Listings.Select(l => l.Last));
    }

    // ---- Achievements and titles ----------------------------------------------------------------------------

    [Fact]
    public void Achievements_and_titles_are_well_formed()
    {
        Assert.Equal(Honors.All.Count, Honors.All.Select(item => item.Id).Distinct().Count());
        Assert.Equal(Honors.All.Count, Honors.All.Select(item => item.Title).Distinct().Count());
        Assert.All(Honors.All, item => Assert.EndsWith(".", item.Text));
        Assert.Equal("In debt", Honors.TitleOf(Money.FromUnits(-1)));
        Assert.Equal("Newcomer", Honors.TitleOf(Money.Zero));
        Assert.Equal("Millionaire", Honors.TitleOf(Money.FromUnits(1_000_000)));
        Assert.Equal("Trillionaire", Honors.TitleOf(Money.FromUnits(80_000_000_000_000)));
        Assert.Null(Honors.TitleAfter(Money.FromUnits(1_000_000_000_000)));
        for (int i = 1; i < Honors.Titles.Count; i++) Assert.True(Honors.Titles[i].From > Honors.Titles[i - 1].From);
    }

    [Fact]
    public async Task Achievements_come_once_with_one_message_a_day_and_survive_saving()
    {
        LocalGameService game = New(new RunRules());
        Give(game.World, 200_000);
        Assert.True((await game.SubmitAsync(new OpenBrokerage(Money.FromUnits(100_000)))).Accepted);
        while (!game.World.IsStockMarketOpen) game.Step();
        for (int i = 0; i < 5; i++) Assert.True((await game.SubmitAsync(new PlaceOrder(game.World.IdOf(i), TradeSide.Buy, TradeType.Market, 5, 0, false))).Accepted);
        Days(game, 2);
        string[] earned = (await game.GetAchievementsAsync()).Where(item => item.IsEarned).Select(item => item.Id).ToArray();
        Assert.Superset(new HashSet<string> { "first_share", "five_shares", "worth_100k", "cushion" }, earned.ToHashSet());
        Assert.DoesNotContain("worth_1m", earned);
        List<NewsItem> news = (await game.GetNewsAsync(NewsGroup.You)).Where(item => item.Topic == NoticeTopic.Achievement).ToList();
        Assert.Equal(news.Count, news.Select(item => item.Date).Distinct().Count());

        LocalGameService loaded = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern);
        Assert.Equal(earned, (await loaded.GetAchievementsAsync()).Where(item => item.IsEarned).Select(item => item.Id));
        Days(loaded, 3);
        Assert.Equal(news.Count, (await loaded.GetNewsAsync(NewsGroup.You)).Count(item => item.Topic == NoticeTopic.Achievement));
    }

    [Fact]
    public async Task Cash_given_at_the_start_earns_nothing()
    {
        LocalGameService game = New(new RunRules { StartingCash = Money.FromUnits(900_000_000_000) });
        Days(game, 2);
        Assert.Empty((await game.GetAchievementsAsync()).Where(item => item.IsEarned).Select(item => item.Id));
    }

    [Fact]
    public async Task A_loss_that_is_made_good_counts()
    {
        LocalGameService game = New(new RunRules());
        Give(game.World, 50_000);
        Days(game, 1);
        Give(game.World, -30_000);
        Days(game, 1);
        Assert.DoesNotContain(await game.GetAchievementsAsync(), item => item.Id == "recovered" && item.IsEarned);
        Give(game.World, 40_000);
        Days(game, 1);
        Assert.Contains(await game.GetAchievementsAsync(), item => item.Id == "recovered" && item.IsEarned);
    }

    [Fact]
    public async Task The_best_investing_year_ignores_money_moved_in()
    {
        LocalGameService game = New(new RunRules { Surprises = false });
        Give(game.World, 3_000_000);
        Assert.True((await game.SubmitAsync(new OpenBrokerage(Money.FromUnits(10_000)))).Accepted);
        Days(game, 200);
        Assert.True((await game.SubmitAsync(new MoveBrokerageCash(Money.FromUnits(2_000_000), true))).Accepted);
        Days(game, 200);
        Assert.Equal(Fix.Zero, (await game.GetGoalAsync()).BestYear);
    }

    // ---- Best runs ------------------------------------------------------------------------------------------

    private RunResult Done(string run, long worth, int years = 10, ulong seed = 1, bool fair = true) => new()
    {
        RunId = run, Player = "P" + run, Mode = GameMode.TimeBased, Years = years, StartingCash = Money.FromCents(-1), Difficulty = Difficulty.Normal, Surprises = true, Seed = seed, SavedAt = ++_now,
        IsDone = true, DoneWorth = Money.FromUnits(worth), DonePlace = 5, BestWorth = Money.FromUnits(worth), IsFair = fair,
    };

    [Fact]
    public void Best_runs_are_ranked_within_their_kind_and_survive_a_restart()
    {
        var disk = new SaveDisk();
        string path = Path.Combine(_folder, "records.json");
        var book = new RecordBook(path, disk);
        book.Note(Done("a", 100, seed: 1));
        book.Note(Done("b", 300, seed: 2));
        book.Note(Done("c", 900, 30, 3));
        book.Note(Done("copy", 300, seed: 2));
        book.Note(Done("owner", 999, seed: 4, fair: false));
        book.Note(new RunResult { RunId = "open", Mode = GameMode.TimeBased, Years = 10, BestWorth = Money.FromUnits(5_000), BestYear = Fix.Ratio(1, 2) });
        book.Save();
        foreach (RecordBook read in new[] { book, new RecordBook(path, disk) })
        {
            Assert.Equal(new[] { "10 years", "30 years" }, read.Groups(GameMode.TimeBased));
            Assert.Equal(new[] { "b", "a" }, read.Best(GameMode.TimeBased, RecordKind.Result, "10 years", 10).Select(run => run.RunId));
            Assert.Equal(new[] { "open" }, read.Best(GameMode.TimeBased, RecordKind.BestYear, "", 10).Select(run => run.RunId));
            Assert.Empty(read.Best(GameMode.Sandbox, RecordKind.Result, "", 10));
            Assert.Equal(2, read.PlaceOf("a", GameMode.TimeBased, "10 years"));
        }

        // Used by the owner afterward, so it is no longer fair.
        book.Note(Done("b", 300, seed: 2, fair: false));
        Assert.DoesNotContain(book.Best(GameMode.TimeBased, RecordKind.Result, "10 years", 10), run => run.RunId == "b");

        File.WriteAllText(path, "{ damaged");
        Assert.Empty(new RecordBook(path, disk).Groups(GameMode.TimeBased));
    }

    [Fact]
    public void Money_goals_are_ranked_by_days()
    {
        var book = new RecordBook(Path.Combine(_folder, "records.json"), new SaveDisk());
        foreach ((string run, long days) in new[] { ("slow", 900L), ("fast", 200L) })
            book.Note(new RunResult { RunId = run, Seed = (ulong)days, Mode = GameMode.WealthTarget, Target = Money.FromUnits(1_000_000), IsDone = true, DaysToGoal = days });
        book.Note(new RunResult { RunId = "first", Seed = 9, Mode = GameMode.WealthTarget, HoldDays = 90, IsDone = true, DaysToGoal = 5_000 });
        Assert.Equal(new[] { "$1 million", "Richest in the world, held for 90 days" }, book.Groups(GameMode.WealthTarget));
        Assert.Equal(new[] { "fast", "slow" }, book.Best(GameMode.WealthTarget, RecordKind.Result, "$1 million", 10).Select(run => run.RunId));
    }

    [Fact]
    public void Three_hundred_runs_are_kept_and_finished_ones_stay_longest()
    {
        var book = new RecordBook(Path.Combine(_folder, "records.json"), new SaveDisk());
        book.Note(Done("done", 1));
        for (int i = 0; i < 400; i++) book.Note(new RunResult { RunId = "r" + i, Seed = (ulong)i, Mode = GameMode.Sandbox, BestWorth = Money.FromUnits(i + 10) });
        Assert.Equal(new[] { "done" }, book.Best(GameMode.TimeBased, RecordKind.Result, "10 years", 10).Select(run => run.RunId));
        List<RunResult> left = book.Best(GameMode.Sandbox, RecordKind.Result, "", 1_000);
        Assert.Equal(299, left.Count);
        Assert.Equal("r399", left[0].RunId);
    }

    [Fact]
    public void Deleting_a_run_keeps_its_record()
    {
        GameSession session = NewSession();
        Assert.Equal("", session.Start(1, RunRules.TimeBased(1)));
        Days(session.Game!, 366);
        string run = session.RunId;
        session.Close();
        session.Delete(1);
        Assert.Equal(new[] { run }, NewSession().Records().Best(GameMode.TimeBased, RecordKind.Result, "1 year", 10).Select(item => item.RunId));
    }

    // ---- Screens --------------------------------------------------------------------------------------------

    private AppScreens NewApp(GameSession session) => new(session, new DeviceSettings(), PageTests.Guide, new AppTools { NewSeed = () => 4 });

    private static async Task<Page> Front(AppScreens app)
    {
        AppFrame frame = await app.BuildAsync();
        return frame.Sheet ?? frame.Page;
    }

    private static async Task<string> Tap(AppScreens app, string label)
    {
        string message = await (await Front(app)).AllButtons().First(button => button.Label == label).Run();
        await Front(app);
        return message;
    }

    [Fact]
    public async Task A_new_run_follows_the_choices_on_the_first_page()
    {
        async Task<RunRules> Choose(Func<AppScreens, Task> choose)
        {
            GameSession session = NewSession();
            AppScreens app = NewApp(session);
            await (await Front(app)).Items.Single(item => item.Key == "rules").Buttons.Single().Run();
            await choose(app);
            await (await Front(app)).Help!.Run();
            Assert.Equal("", await Tap(app, "Start playing"));
            RunRules rules = session.Game!.World.Rules;
            int slot = session.Slot;
            session.Close();
            session.Delete(slot);
            return rules;
        }

        RunRules usual = await Choose(_ => Task.CompletedTask);
        Assert.Equal((GameMode.WealthTarget, Money.FromUnits(1_000_000), 0), (usual.Mode, usual.Target, usual.HoldDays));
        RunRules first = await Choose(async app => await Tap(app, "Richest in the world"));
        Assert.Equal((Money.Zero, 90), (first.Target, first.HoldDays));
        RunRules years = await Choose(async app => { await Tap(app, "Years"); await Tap(app, "30 years"); await Tap(app, "One year more"); });
        Assert.Equal((GameMode.TimeBased, 31), (years.Mode, years.Years));
        RunRules typed = await Choose(async app =>
        {
            await Tap(app, "Another amount");
            var field = (FieldItem)(await Front(app)).Items.Single(item => item.Key == "target-field");
            field.Typed("nothing");
            await (await Front(app)).Help!.Run();
            Assert.StartsWith("Enter a goal", await Tap(app, "Start playing"));
            await (await Front(app)).Items.Single(item => item.Key == "rules").Buttons.Single().Run();
            field = (FieldItem)(await Front(app)).Items.Single(item => item.Key == "target-field");
            field.Typed("$2,500,000");
        });
        Assert.Equal(Money.FromUnits(2_500_000), typed.Target);
        RunRules sandbox = await Choose(async app =>
        {
            await Tap(app, "Sandbox");
            ((FieldItem)(await Front(app)).Items.Single(item => item.Key == "cash")).Typed("0");
            await Tap(app, "Surprises");
            await Tap(app, "Hard");
        });
        Assert.Equal((GameMode.Sandbox, Money.Zero, false, Difficulty.Hard), (sandbox.Mode, sandbox.StartingCash, sandbox.Surprises, sandbox.Difficulty));
    }

    [Fact]
    public async Task The_end_is_shown_once_and_time_waits_for_it()
    {
        GameSession session = NewSession();
        AppScreens app = NewApp(session);
        Assert.Equal("", session.Start(4, RunRules.TimeBased(1)));
        await Front(app);
        Give(session.Game!.World, 90_000);
        for (int i = 0; i < 4; i++) session.Away = session.Game!.SkipToNextQuarter();
        Assert.True(session.Game!.World.Goal.IsDone);
        Assert.Equal("away", (await Front(app)).Screen);
        await Tap(app, "Done");
        Page result = await Front(app);
        Assert.Equal("result", result.Screen);
        Assert.True(app.HoldsTime);
        await Tap(app, "Keep playing");
        Assert.NotEqual("result", (await Front(app)).Screen);
        Assert.False(app.HoldsTime);
        session.Close();
        Assert.Equal("", session.Open(1));
        Assert.NotEqual("result", (await Front(app)).Screen);
        app.Show("goal");
        await Tap(app, "See the result");
        Assert.Equal("result", (await Front(app)).Screen);
        await Tap(app, "Best runs");
        Page best = await Front(app);
        Assert.Equal("records", best.Screen);
        Assert.Contains("This run", best.Items.Single(item => item.Key == "run 1 year 0").Words);
    }
}
