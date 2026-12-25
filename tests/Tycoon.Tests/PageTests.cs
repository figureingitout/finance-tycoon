using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public sealed class PageTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
    private readonly GameSession _session;
    private readonly GamePages _pages;
    private long _now = 1_000_000;
    private ulong _seed;

    public PageTests()
    {
        _session = NewSession();
        _pages = new GamePages(_session, () => ++_seed);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private GameSession NewSession() => new(TestPack.Modern, new SaveStore(Path.Combine(_folder, "saves")), "phone", () => _now, Path.Combine(_folder, "shared"));

    private async Task<string> Tap(PageTab tab, string key, string label)
    {
        Page page = await _pages.BuildAsync(tab);
        return await page.Items.Single(i => i.Key == key).Buttons.Single(b => b.Label == label).Run();
    }

    [Fact]
    public async Task A_run_can_be_named_started_left_opened_copied_and_deleted()
    {
        Page start = await _pages.BuildAsync(PageTab.Life);
        start.Items.Single(i => i.Typed != null).Typed!("  Ana/Lu: ");
        Assert.Equal("", await Tap(PageTab.Life, "start graduate", "Start"));
        Assert.Equal("Ana/Lu:", (await _session.Game!.GetPlayerAsync()).Name);
        Assert.StartsWith("You applied", await Tap(PageTab.Work, "job fast_food_worker", "Apply"));
        Assert.Equal("Saved a copy named AnaLu 2027-01-01.tycoonsave.", await Tap(PageTab.More, "run", "Save a copy"));
        ulong hash = _session.Game.World.StateHash();
        await Tap(PageTab.More, "run", "All runs");
        Assert.Null(_session.Game);

        Assert.Equal("Added Ana/Lu:'s run.", await Tap(PageTab.Life, "copy AnaLu 2027-01-01.tycoonsave", "Add"));
        Assert.Equal("", await Tap(PageTab.Work, "slot 2", "Open"));
        Assert.Equal(hash, _session.Game!.World.StateHash());
        _session.Close();

        await Tap(PageTab.Life, "slot 1", "Delete");
        Assert.Equal("Nothing was deleted.", await Tap(PageTab.Life, "slot 1", "Keep"));
        await Tap(PageTab.Life, "slot 1", "Delete");
        Assert.Equal("The run was deleted.", await Tap(PageTab.Life, "slot 1", "Delete for good"));
        Assert.DoesNotContain((await _pages.BuildAsync(PageTab.Life)).Items, i => i.Key == "slot 1");
        Assert.Contains((await _pages.BuildAsync(PageTab.Life)).Items, i => i.Key == "slot 2");
    }

    /// <summary>Taps every button on every page again and again over several years.</summary>
    [Fact]
    public async Task Every_button_works_or_says_why_not()
    {
        Rng choices = Rng.ForStream(3, "taps");
        foreach (string start in new[] { "fresh_start", "graduate", "trade_school" })
        {
            await Tap(PageTab.Life, "start " + start, "Start");
            var tapped = new SortedSet<string>();
            for (int round = 0; round < 60; round++)
            {
                foreach (PageTab tab in Enum.GetValues<PageTab>())
                {
                    Page page = await _pages.BuildAsync(tab);
                    Assert.Empty(page.Items.GroupBy(i => i.Key).Where(g => g.Count() > 1).Select(g => tab + " " + g.Key));
                    foreach (PageItem item in page.Items.Where(i => i.Key != "run"))
                    foreach (PageButton button in item.Buttons)
                    {
                        Assert.True(button.Label.Length > 0 && button.Spoken.Length >= button.Label.Length - 3, button.Label);
                        if (choices.NextBelow(6) != 0 || (button.Label == "Quit" && round % 10 != 0)) continue;
                        string message = await button.Run();
                        if (item.Key != "catch-up") Assert.EndsWith(".", message);
                        tapped.Add(item.Key.Split(' ')[0] + " " + button.Label);
                    }
                }
                TestPack.Run(_session.Game!.World, 45);
            }
            Assert.True(tapped.Count >= 20, string.Join(", ", tapped));
            Assert.Equal(Money.Zero, _session.Game!.World.LedgerSum());
            _session.Close();
        }
    }

    [Fact]
    public async Task Leaving_and_returning_follows_the_time_away_setting()
    {
        await Tap(PageTab.Life, "start fresh_start", "Start");
        _session.Save();
        _now += LocalGameService.MillisecondsPerDay * 2;
        _session.ComeBack();
        Assert.Null(_session.Away);

        await Tap(PageTab.More, "catch-up", "Turn on");
        _now += LocalGameService.MillisecondsPerDay * 2;
        _session.ComeBack();
        Assert.Equal(2, _session.Away!.Days);
        Assert.Contains((await _pages.BuildAsync(PageTab.News)).Items, i => i.Title == "While you were away: 2 days");
        await Tap(PageTab.News, "away", "OK");
        Assert.Null(_session.Away);

        // Opening the save again, as after a crash, must not run the same two days twice.
        GameSession reopened = NewSession();
        Assert.Equal("", reopened.Open(1));
        Assert.Null(reopened.Away);
        Assert.Equal(GameDate.Of(2027, 1, 3), reopened.Game!.World.Today);
    }

    [Fact]
    public async Task Problems_become_sentences()
    {
        Assert.Equal("This slot is empty.", _session.Open(4));
        Directory.CreateDirectory(Path.Combine(_folder, "shared"));
        File.WriteAllText(Path.Combine(_folder, "shared", "bad.tycoonsave"), "hello");
        Assert.Contains("not a save from this game", await Tap(PageTab.Life, "copy bad.tycoonsave", "Add"));
        for (int i = 0; i < SaveStore.Slots; i++)
        {
            Assert.Equal("", await Tap(PageTab.Life, "start fresh_start", "Start"));
            _session.Close();
        }
        Assert.Contains("slots are in use", await Tap(PageTab.Life, "start fresh_start", "Start"));
        Assert.Null(_session.Game);

        File.WriteAllText(Path.Combine(_folder, "saves", "slot-1.save"), "x");
        File.Delete(Path.Combine(_folder, "saves", "slot-1.backup"));
        Assert.Equal("Slot 1 is damaged", (await _pages.BuildAsync(PageTab.Life)).Items.Single(i => i.Key == "slot 1").Title);
    }

    [Fact]
    public void A_full_disk_is_reported_and_play_goes_on()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "saves"), "a file where the folder should be");
        Assert.Equal("", _session.Start(1, new RunRules()));
        Assert.StartsWith("Saving failed", _session.SaveProblem);
        _session.Game!.Speed = GameSpeed.Fast;
        for (int i = 0; i < 40; i++) _session.Update(1_000);
        Assert.True(_session.Game.World.CurrentTick > 24);
        Assert.StartsWith("Saving failed", _session.SaveProblem);
    }
}
