using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public sealed class LessonTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
    private readonly GameSession _session;
    private readonly DeviceSettings _settings = new();
    private readonly AppScreens _app;

    public LessonTests()
    {
        _session = new GameSession(TestPack.Modern, new SaveStore(Path.Combine(_folder, "saves")), "phone", () => 1_000_000, Path.Combine(_folder, "shared"));
        _app = new AppScreens(_session, _settings, PageTests.Guide, new AppTools());
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    public static TheoryData<string> Lessons()
    {
        var all = new TheoryData<string>();
        foreach (GuideLesson lesson in PageTests.Guide.Lessons) all.Add(lesson.Id);
        return all;
    }

    private GameWorld World => _session.Game!.World;

    private async Task StartRun(long cash = 0)
    {
        _session.Start(7, RunRules.WealthTarget(Money.FromUnits(1_000_000_000)));
        if (cash > 0) World.Submit(World.CentralBank, 1, new TransferMoney(World.MoneyIssuer, World.PlayerCash, Money.FromUnits(cash)));
        await _app.BuildAsync();
    }

    private void RunHours(int hours)
    {
        for (int i = 0; i < hours * GameClock.TicksPerDay / 24; i++) World.Tick();
    }

    private async Task<string> StartLesson(string id)
    {
        _app.Show("lessons");
        AppFrame frame = await _app.BuildAsync();
        return await frame.Page.Items.Single(item => item.Key == "lesson " + id).Buttons.Single().Run();
    }

    /// <summary>Gives the player what every lesson needs, the way somebody would get it.</summary>
    private async Task Equip()
    {
        await _session.Game!.SubmitAsync(new OpenBrokerage(Money.FromUnits(20_000)));
        RunHours(24);
        while (!World.IsStockMarketOpen) World.Tick();
        CommandResult bought = await _session.Game.SubmitAsync(new PlaceOrder("peach", TradeSide.Buy, TradeType.Market, 3, 0, false));
        Assert.True(bought.Accepted, bought.Message);
        CommandResult founded = await _session.Game.SubmitAsync(new FoundFirm("coffee_shop", World.Goods.Settings.Regions[0].Id, "Own Cup", Money.FromUnits(600_000), 20));
        Assert.True(founded.Accepted, founded.Message);
        RunHours(24 * 200);
    }

    /// <summary>Does exactly what the lesson says, tapping only what it points at.</summary>
    private async Task<int> Obey(string id)
    {
        GuideLesson lesson = PageTests.Guide.Lesson(id)!;
        string trace = "";
        for (int turn = 1; turn < 60; turn++)
        {
            AppFrame frame = await _app.BuildAsync();
            trace += "\n" + (frame.Sheet ?? frame.Page).Screen + ": " + frame.Lesson?.Title + ", " + frame.Lesson?.Points;
            LessonBar? bar = frame.Lesson;
            if (bar == null)
            {
                Assert.True(_settings.IsLessonDone(id), id + " stopped in the middle, on " + (frame.Sheet ?? frame.Page).Screen);
                return turn;
            }
            Page front = frame.Sheet ?? frame.Page;
            Check(frame);
            GuideLessonStep step = lesson.Steps[int.Parse(bar.Step.Split(' ')[1])];
            string at = id + " step " + bar.Step.Split(' ')[1] + " on " + front.Screen;
            PageButton? go = bar.Buttons.Find(button => button.Style == ButtonStyle.Main);
            if (step.At == front.Screen && step.Points.Length > 0 && !(step.At is "stories" || (id == "how_banks_work" && step.Points == "size "))) Assert.True(bar.Points.Length > 0, at + " points at nothing");
            if (go != null)
            {
                await go.Run();
                continue;
            }
            Assert.Contains(bar.Buttons, button => button.Label == "Skip step");
            if (step.Runs)
            {
                if (step.Until == "is:has_job" && turn % 4 == 0) await front.Items.OfType<RowItem>().First(row => row.Key.StartsWith("job ", StringComparison.Ordinal) && row.Tap != null).Tap!.Run();
                RunHours(24);
                continue;
            }
            if (step.Until == "did:PlaceOrder")
            {
                ((FieldItem)front.Items.Single(item => item.Key == bar.Points)).Typed("1");
                frame = await _app.BuildAsync();
                PageButton confirm = frame.Sheet!.Footer.Last();
                Assert.StartsWith(id == "first_sale" ? "Sell" : "Buy", confirm.Label);
                await confirm.Run();
                Page asked = (await _app.BuildAsync()).Sheet ?? new Page();
                if (asked.Screen == "warning") await asked.Footer[1].Run();
                continue;
            }
            string wanted = step.Until[(step.Until.IndexOf(':') + 1)..];
            PageButton tap = bar.Points == "@footer" ? front.Footer.First(button => button.Label.StartsWith(step.Text.Contains("Sell") ? "Sell" : "Buy", StringComparison.Ordinal))
                : front.Items.Single(item => item.Key == bar.Points).Buttons.First(button => step.Until.StartsWith("chosen:", StringComparison.Ordinal) ? button.Label == wanted : button.Label != "What it means");
            await tap.Run();
        }
        throw new InvalidOperationException(id + " never ends" + trace);
    }

    /// <summary>The strip and the line around what it points at are drawn, at the smallest width and the largest text too.</summary>
    private static void Check(AppFrame frame)
    {
        foreach ((float width, float scale) in new[] { (440f, 1f), (375f, 1.35f) })
        {
            View view = new PageLayout(new LayoutOptions { Width = width, Height = 812, TextScale = scale }).Screen(frame);
            View strip = Assert.Single(view.All(), part => part.Key == "lesson");
            Assert.Contains(strip.All(), part => part.Words == frame.Lesson!.Text);
            Assert.All(strip.All().Where(part => part.Tap != null), part => Assert.True((part.Height < 0 ? part.MinHeight : part.Height) >= 44));
            int lines = view.All().Count(part => part.LineAround && part.LineWidth == 2);
            Assert.Equal(frame.Lesson!.Points.Length == 0 ? 0 : 1, lines);
        }
    }

    [Theory]
    [MemberData(nameof(Lessons))]
    public async Task Every_lesson_can_be_finished_by_doing_what_it_says(string id)
    {
        await StartRun(2_000_000);
        if (PageTests.Guide.Lesson(id)!.Needs.Length > 0 || id is "read_news" or "first_job") await Equip();
        Assert.Equal("", await StartLesson(id));
        await Obey(id);

        // And again, now that everything in it was done before.
        Assert.Equal("", await StartLesson(id));
        await Obey(id);
    }

    [Theory]
    [MemberData(nameof(Lessons))]
    public async Task Every_step_can_be_skipped_and_a_wrong_turn_leads_back(string id)
    {
        await StartRun(2_000_000);
        if (PageTests.Guide.Lesson(id)!.Needs.Length > 0) await Equip();
        Assert.Equal("", await StartLesson(id));
        for (int turn = 0; turn < 60; turn++)
        {
            AppFrame frame = await _app.BuildAsync();
            if (frame.Lesson == null) break;
            if (turn % 3 == 1)
            {
                // Somewhere else, the strip only offers the way back.
                _app.Show("taxes");
                frame = await _app.BuildAsync();
                if (frame.Lesson!.Buttons.Find(button => button.Label == "Take me there") is PageButton back)
                {
                    Assert.False(_session.Game!.IsSlow);
                    await back.Run();
                    frame = await _app.BuildAsync();
                    Assert.NotNull(frame.Lesson);
                    Assert.DoesNotContain(frame.Lesson!.Buttons, button => button.Label == "Take me there");
                }
            }
            PageButton next = frame.Lesson!.Buttons.Find(button => button.Label is "Next" or "Done") ?? frame.Lesson.Buttons.Single(button => button.Label == "Skip step");
            await next.Run();
        }
        Assert.True(_settings.IsLessonDone(id));
    }

    [Fact]
    public async Task A_lesson_begins_on_the_page_where_it_is_offered()
    {
        await StartRun(2_000_000);
        await Equip();
        const string Place = "options:whole_market_fund";
        _app.Show(Place);
        var offer = (CardItem)(await _app.BuildAsync()).Page.Items.Single(item => item.Key == "lesson try_options");
        await offer.Actions.Single(button => button.Label == "Start").Run();
        AppFrame frame = await _app.BuildAsync();
        Assert.Equal(Place, frame.Page.Subject);
        Assert.StartsWith("Start with what you expect", frame.Lesson!.Text);
        _app.Show("taxes");
        await (await _app.BuildAsync()).Lesson!.Buttons.Single(button => button.Label == "Take me there").Run();
        Assert.Equal(Place, (await _app.BuildAsync()).Page.Subject);
    }

    [Fact]
    public async Task A_lesson_is_offered_where_it_helps_and_can_be_refused()
    {
        await StartRun();
        _app.Show("portfolio");
        Page page = (await _app.BuildAsync()).Page;
        CardItem offer = Assert.IsType<CardItem>(page.Items.First());
        Assert.Equal("lesson look_around", offer.Key);
        Assert.DoesNotContain(page.Items, item => item.Key == "step" || item.Key.StartsWith("tip ", StringComparison.Ordinal));

        await offer.Actions.Single(button => button.Label == "Not now").Run();
        page = (await _app.BuildAsync()).Page;
        Assert.DoesNotContain(page.Items, item => item.Key == "lesson look_around");
        CardItem step = Assert.IsType<CardItem>(page.Items.Single(item => item.Key == "step"));
        await step.Actions.Single(button => button.Label == "Start the lesson").Run();
        AppFrame frame = await _app.BuildAsync();
        Assert.Equal("work", frame.Page.Screen);
        Assert.StartsWith("Get a job, 1 of 5", frame.Lesson!.Title);
        await frame.Lesson.Close.Run();
        Assert.Null((await _app.BuildAsync()).Lesson);
        Assert.DoesNotContain((await _app.BuildAsync()).Page.Items, item => item.Key == "lesson first_job");

        _app.Show("property");
        CardItem building = Assert.IsType<CardItem>((await _app.BuildAsync()).Page.Items.Single(item => item.Key == "lesson first_building"));
        await building.Actions.Single(button => button.Label == "No lessons").Run();
        foreach (string place in new[] { "property", "banks", "credit" })
        {
            _app.Show(place);
            Assert.DoesNotContain((await _app.BuildAsync()).Page.Items, item => item.Key.StartsWith("lesson ", StringComparison.Ordinal));
        }

        DeviceSettings kept = DeviceSettings.Read(_settings.Write());
        Assert.False(kept.Lessons);
        Assert.True(kept.IsLessonPutOff("look_around"));
        kept.ResetHelp();
        Assert.True(kept.Lessons);
        Assert.False(kept.IsLessonPutOff("look_around"));
    }

    [Fact]
    public async Task Movement_and_taps_can_be_turned_off()
    {
        await StartRun();
        _app.Show("settings");
        foreach (string key in new[] { "movement", "taps" }) await ((ToggleItem)(await _app.BuildAsync()).Page.Items.Single(item => item.Key == key)).Tap.Run();
        DeviceSettings kept = DeviceSettings.Read(_settings.Write());
        Assert.False(kept.Movement);
        Assert.False(kept.Taps);
        Assert.True(DeviceSettings.Read("").Movement && DeviceSettings.Read("").Taps);
    }

    [Fact]
    public async Task The_futures_lesson_waits_until_futures_are_chosen()
    {
        await StartRun();
        _app.Show("market");
        Page page = (await _app.BuildAsync()).Page;
        Assert.DoesNotContain(page.Items, item => item.Key == "lesson try_futures");
        await ((ChipsItem)page.Items.Single(item => item.Key == "kinds")).Choices.Single(chip => chip.Label == "Futures").Run();
        Assert.Contains((await _app.BuildAsync()).Page.Items, item => item.Key == "lesson try_futures");
    }

    [Fact]
    public async Task Time_runs_slowly_while_a_lesson_is_read()
    {
        await StartRun(50_000);
        Assert.Equal("You need a brokerage account first. You can open one on the Portfolio tab.", await StartLesson("first_share"));
        Assert.Null((await _app.BuildAsync()).Lesson);
        Assert.Equal("", await StartLesson("first_job"));
        AppFrame frame = await _app.BuildAsync();
        Assert.True(_session.Game!.IsSlow);
        await frame.Lesson!.Buttons.Single().Run();
        frame = await _app.BuildAsync();
        await frame.Page.Items.OfType<RowItem>().First(row => row.Key.StartsWith("job ", StringComparison.Ordinal)).Tap!.Run();
        frame = await _app.BuildAsync();
        Assert.StartsWith("Get a job, 3 of 5", frame.Lesson!.Title);
        Assert.False(_session.Game.IsSlow);

        // Another run starts without it.
        _session.Close();
        await StartRun();
        Assert.Null((await _app.BuildAsync()).Lesson);
    }

    [Fact]
    public void Lessons_name_real_actions_and_short_texts()
    {
        Type[] commands = typeof(GameWorld).Assembly.GetTypes().Where(type => typeof(Command).IsAssignableFrom(type)).ToArray();
        foreach (GuideLesson lesson in PageTests.Guide.Lessons)
        {
            Assert.NotEmpty(lesson.Offer);
            foreach (GuideLessonStep step in lesson.Steps.Where(step => step.Until.StartsWith("did:", StringComparison.Ordinal)))
                Assert.Contains(commands, type => type.Name == step.Until[4..]);
            Assert.InRange(lesson.Steps.Sum(step => step.Text.Split(' ').Length), 30, 220);
        }
    }

    [Theory]
    [InlineData("\"until\": \"open:nowhere\"", "until")]
    [InlineData("\"until\": \"fly:portfolio\"", "until")]
    [InlineData("\"skip\": \"is_tall\"", "skip")]
    [InlineData("\"points\": \"@moon\"", "points")]
    public void A_broken_lesson_is_refused(string part, string field)
    {
        string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "guide", "lessons.json"));
        const string start = "{ \"at\": \"portfolio\", \"points\": \"worth\",";
        Assert.Contains(start, text);
        string broken = part.StartsWith("\"points\"", StringComparison.Ordinal) ? text.Replace(start, "{ \"at\": \"portfolio\", " + part + ",") : text.Replace(start, start + " " + part + ",");
        Assert.Contains(GuideBook.Validate(new Changed(broken)), problem => problem.ToString().Contains(field));
    }

    private sealed class Changed : IPackFiles
    {
        private readonly FolderPackFiles _files = new(Path.Combine(AppContext.BaseDirectory, "content", "guide"));
        private readonly string _lessons;
        public Changed(string lessons) { _lessons = lessons; }
        public string? Read(string name) => name == "lessons.json" ? _lessons : _files.Read(name);
    }
}
