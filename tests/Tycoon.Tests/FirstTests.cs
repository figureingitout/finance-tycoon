using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>What a new player meets in the first minutes, and pages in the largest text.</summary>
public sealed class FirstTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
    private readonly DeviceSettings _settings = new();
    private readonly GameSession _session;
    private readonly AppScreens _app;

    public FirstTests()
    {
        _session = new GameSession(TestPack.Modern, new SaveStore(Path.Combine(_folder, "saves")), "phone", () => 1_000_000, Path.Combine(_folder, "shared"));
        _app = new AppScreens(_session, _settings, PageTests.Guide, new AppTools { NewSeed = () => 7 });
        _settings.Lessons = _settings.Tips = false;
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private GameWorld World => _session.Game!.World;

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

    private async Task Start()
    {
        Assert.Equal("", await Tap("Start playing"));
        await Front();
    }

    [Fact]
    public async Task A_new_player_starts_with_one_tap()
    {
        Page page = await Front();
        Assert.Single(page.AllButtons(), button => button.Style == ButtonStyle.Main);
        Assert.Equal("", await Tap("Start playing"));
        Assert.Equal((GameMode.WealthTarget, "Player"), (World.Rules.Mode, World.Rules.PlayerName));
    }

    [Fact]
    public async Task The_first_page_says_what_was_picked()
    {
        async Task<RowItem> Row(string key) => (RowItem)(await Front()).Items.Single(item => item.Key == key);
        string before = (await Row("beginning")).Title;
        await Tap("Change", "beginning");
        Assert.Contains((await Front()).Items.OfType<RowItem>(), row => row.Chosen && row.Title == before);
        await Tap("Pick", "start graduate");
        Assert.NotEqual(before, (await Row("beginning")).Title);

        await Tap("Change", "rules");
        await Tap("Years");
        await Tap("30 years");
        await Tap("Grow old");
        await (await Front()).Help!.Run();
        RowItem rules = await Row("rules");
        Assert.Equal(("Get rich in 30 years", "Nobody grows old."), (rules.Title, rules.Detail));
        await Start();
        Assert.Equal((GameMode.TimeBased, 30, false, "graduate"), (World.Rules.Mode, World.Rules.Years, World.Rules.Aging, World.Rules.Start));
    }

    [Fact]
    public async Task The_first_bills_come_on_the_day_they_are_announced_for()
    {
        await Start();
        GameDate began = World.Today;
        ComingUpView rent = (await _session.Game!.GetComingUpAsync()).First(item => item.IsPayment && item.Amount > Money.Zero);
        Assert.True(rent.Date > began, "A bill on the first day is never charged, so it should not be announced: " + rent.Text);
        while (World.Today < rent.Date) TestPack.Run(World, 1);
        // The day after, the next one is a month away.
        TestPack.Run(World, 1);
        Assert.DoesNotContain(await _session.Game.GetComingUpAsync(), item => item.Text == rent.Text && item.Date == rent.Date);
    }

    [Fact]
    public async Task Jobs_within_reach_come_first()
    {
        await Start();
        _app.Show("work");
        Page page = await Front();
        IReadOnlyList<JobView> jobs = await _session.Game!.GetJobsAsync();
        List<JobView> Shown(Page on) => on.Items.Where(item => item.Key.StartsWith("job ", StringComparison.Ordinal)).Select(item => jobs.First(job => "job " + job.Id == item.Key)).ToList();
        int later = page.Items.FindIndex(item => item.Key == "later"), side = page.Items.FindIndex(item => item.Key == "shift");
        Assert.True(later > side && side > 0);
        Assert.All(page.Items.Take(side).Where(item => item.Key.StartsWith("job ", StringComparison.Ordinal)), item => Assert.True(jobs.First(job => "job " + job.Id == item.Key).Chance >= Fix.Ratio(20, 100)));
        Assert.Contains(page.Items.Take(side), item => item.Key.StartsWith("job ", StringComparison.Ordinal));
        Assert.True(Shown(page).Count < jobs.Count);

        await (await Front()).Items.Single(item => item.Key == "more-jobs").Buttons.Single().Run();
        Page all = await Front();
        Assert.Equal(jobs.Count, Shown(all).Count);
        Assert.DoesNotContain(all.Items, item => item.Key == "more-jobs");
        List<Fix> chances = Shown(all).Select(job => job.Chance).Where(chance => chance < Fix.Ratio(20, 100)).ToList();
        Assert.Equal(chances.OrderByDescending(chance => chance), chances);
    }

    [Fact]
    public async Task Special_lists_of_shares_wait_behind_one_button()
    {
        await Start();
        _app.Show("market");
        async Task<List<string>> Orders() => ((ChipsItem)(await Front()).Items.Single(item => item.Key == "order")).Choices.ConvertAll(chip => chip.Label);
        List<string> few = await Orders();
        Assert.Equal("More", few[^1]);
        Assert.DoesNotContain("Chart signs", few);
        await Tap("More", "order");
        List<string> all = await Orders();
        Assert.Contains("Chart signs", all);
        Assert.DoesNotContain("More", all);
        Assert.Equal(few.Count - 1 + 5, all.Count);
    }

    [Fact]
    public async Task Loans_say_what_they_cost_a_year()
    {
        await Start();
        _app.Show("credit");
        CreditView credit = await _session.Game!.GetCreditAsync();
        var terms = (FiguresItem)(await Front()).Items.Single(item => item.Key == "terms");
        Assert.Equal(new[] { World.Macro.BaseRate + credit.LoanSpread, World.Macro.BaseRate + credit.BrokerSpread }.Select(rate => Words.Percent(rate) + " a year"), terms.Figures.Select(figure => figure.Value));
    }

    // ---- The largest text -----------------------------------------------------------------------------------

    private static readonly LayoutOptions Largest = new() { Width = 375, Height = 812, TextScale = 2.2f, Bold = true, Safe = new Edges(50, 0, 34, 0) };

    private static View Shown(Page page, ClockBar? clock = null, MoneyTag? money = null) =>
        new PageLayout(Largest).Screen(new AppFrame { Page = page, Clock = clock, Money = money }, null);

    [Theory]
    [InlineData("Birmingham")]
    [InlineData("Indianapolis Neighborhoods")]
    public void No_word_of_a_title_is_broken(string title)
    {
        PageButton none = PageButton.Do("Map", "Map", () => "");
        var page = new Page { Screen = "town", Subject = "town", Title = title, Subtitle = "in " + title, Back = none, Help = none, Option = none };
        foreach (View words in Shown(page).All().Where(view => view.Words.EndsWith(title, StringComparison.Ordinal)))
            Assert.True(title.Split(' ').Max(word => word.Length) * words.Size * 0.62f <= 375 - 2 * 18 - 3 * PageLayout.Touch + 1, words.Words + " at " + words.Size);
    }

    [Fact]
    public void A_large_sum_and_the_date_have_room_beside_each_other()
    {
        var clock = new ClockBar { Date = "Wed, Sep 28, 2033", Time = "11:00 AM", Note = "Market is open", Countdown = "Q3 ends in 2 days" };
        var money = new MoneyTag { Amount = "$1,234,567,890", Value = Money.FromCents(123_456_789_000), Tap = PageButton.Do("Money", "Money", () => "") };
        List<View> all = Shown(new Page { Screen = "market", Subject = "market", Title = "Market" }, clock, money).All().ToList();
        View sum = all.Single(view => view.Words == money.Amount), date = all.Single(view => view.Words.EndsWith(clock.Date, StringComparison.Ordinal));
        Assert.True(sum.Words.Length * sum.Size * 0.62f + date.Words.Length * date.Size * 0.62f <= 375 - 36 || sum.Size <= PageLayout.SmallestText, sum.Size + " and " + date.Size);
    }

    [Fact]
    public void Long_choices_take_two_lines_in_the_largest_text()
    {
        var page = new Page { Screen = "goal", Subject = "goal", Title = "Goal" };
        var chips = page.Add("choices", new ChipsItem());
        foreach (string label in new[] { "A", "Richest person in the world" }) chips.Choices.Add(PageButton.Do(label, label, () => ""));
        List<View> all = Shown(page).All().ToList();
        Assert.True(all.Single(view => view.Words == "A").OneLine);
        Assert.False(all.Single(view => view.Words == "Richest person in the world").OneLine);
    }
}
