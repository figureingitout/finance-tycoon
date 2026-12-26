using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Tycoon.AdminTools;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public class ServiceTests
{
    [Fact]
    public async Task Normal_speed_is_fifteen_seconds_per_day_and_fast_is_three()
    {
        var game = new LocalGameService(1, TestPack.Modern);
        Assert.Equal(0, game.Update(1_000));
        game.Speed = GameSpeed.Normal;
        for (int i = 0; i < 150; i++) game.Update(100);
        Assert.Equal(24, (await game.GetClockAsync()).Tick);
        game.Speed = GameSpeed.Fast;
        for (int i = 0; i < 30; i++) game.Update(100);
        Assert.Equal(48, (await game.GetClockAsync()).Tick);
        Assert.Equal(8, game.Update(int.MaxValue));
        Assert.Equal(0, game.Update(-5));
    }

    [Fact]
    public void Frame_rate_and_skipping_never_change_the_result()
    {
        var smooth = new LocalGameService(6, TestPack.Modern) { Speed = GameSpeed.Fast };
        var jumpy = new LocalGameService(6, TestPack.Modern) { Speed = GameSpeed.Normal };
        var skipped = new LocalGameService(6, TestPack.Modern);
        for (int i = 0; i < 4; i++) skipped.SkipToNextQuarter();
        long end = skipped.World.CurrentTick;
        while (smooth.World.CurrentTick < end) smooth.Update(7);
        while (jumpy.World.CurrentTick < end) jumpy.Update(410);
        Assert.Equal("2028-01-01", skipped.World.Today.ToString());
        Assert.Equal(skipped.World.StateHash(), smooth.World.StateHash());
        Assert.Equal(skipped.World.StateHash(), jumpy.World.StateHash());
    }

    [Fact]
    public async Task Screens_see_published_figures_and_act_only_as_the_player()
    {
        var game = new LocalGameService(1, TestPack.Modern);
        game.SkipToNextQuarter();
        MacroView view = await game.GetMacroAsync();
        IReadOnlyList<PublishedFigure> inflation = await game.GetPublishedAsync(MacroNewsKind.Inflation);
        Assert.Equal(4, inflation.Count);
        Assert.Equal(inflation[^1].Value, view.Inflation);
        Assert.Equal(CommandCode.NotAllowed, (await game.SubmitAsync(new SetBaseRate(Fix.Zero))).Code);
        PlayerView player = await game.GetPlayerAsync();
        Assert.Equal(game.World.GetAccount(game.World.PlayerCash).Balance, player.Cash);
        Assert.Equal(Money.FromUnits(400), (await new LocalGameService(1, TestPack.Modern).GetPlayerAsync()).Cash);
    }

    [Fact]
    public async Task Every_subscriber_gets_every_event_and_can_leave()
    {
        var game = new LocalGameService(1, TestPack.Modern);
        using var stop = new CancellationTokenSource();
        IAsyncEnumerable<GameEvent> first = game.SubscribeAsync(stop.Token), second = game.SubscribeAsync(stop.Token);
        game.SkipToNextQuarter();
        GameWorld same = TestPack.NewWorld();
        TestPack.Run(same, 90);
        GameEvent[] events = same.TakeEvents().ToArray();
        int expected = events.Length;
        // Three jobs reports, three inflation reports, one growth report and two rate decisions, besides personal news.
        Assert.Equal(9, events.Count(e => e.Kind == GameEventKind.MacroNews));

        async Task<int> CountAsync(IAsyncEnumerable<GameEvent> stream, int enough)
        {
            int count = 0;
            await foreach (GameEvent _ in stream)
            {
                if (++count == enough) break;
            }
            return count;
        }

        Assert.Equal(expected, await CountAsync(first, expected));
        await using IAsyncEnumerator<GameEvent> reader = second.GetAsyncEnumerator();
        for (int i = 0; i < expected; i++) Assert.True(await reader.MoveNextAsync());
        ValueTask<bool> waiting = reader.MoveNextAsync();
        Assert.False(waiting.IsCompleted);
        await game.SubmitAsync(new SetBaseRate(Fix.Zero));
        Assert.True(await waiting);
        Assert.Equal(GameEventKind.CommandRejected, reader.Current.Kind);
        waiting = reader.MoveNextAsync();
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await waiting);
    }

    [Fact]
    public async Task Admin_tools_act_through_logged_commands()
    {
        var game = new LocalGameService(1, TestPack.Modern);
        var admin = new AdminConsole(game);
        Assert.True(admin.SetBaseRate(Fix.BasisPoints(900)).Accepted);
        Assert.True(admin.TriggerShock(MacroShockKind.Demand, Fix.Ratio(-5, 100)).Accepted);
        Assert.Equal(Fix.BasisPoints(900), (await game.GetMacroAsync()).BaseRate);
        Assert.Equal(new[] { "set_base_rate", "trigger_macro_shock" }, game.World.Log.Select(l => ((OwnerAction)l.Command).Action!.Kind));
        Assert.True(Replay.Record(game.World).Run(TestPack.Modern.Settings).Matched);
    }

    [Fact]
    public void A_saved_replay_gives_the_same_game()
    {
        GameWorld world = ScriptedRun.Play(21, TestPack.Modern.Settings, 6);
        Assert.True(world.Log.Select(l => l.Command.Kind).Distinct().Count() >= 22, "The script should use nearly every kind of action.");
        Assert.Contains(world.Log, l => l.Code != CommandCode.Accepted);
        ReplayOutcome outcome = Replay.FromJson(Replay.Record(world).ToJson()).Run(TestPack.Modern.Settings);
        Assert.True(outcome.Matched, outcome.Message);
    }

    /// <summary>The file was made on Linux. Passing on Windows and on Apple chips proves they all agree.</summary>
    [Fact]
    public void The_committed_replay_matches_on_this_device()
    {
        Replay replay = Replay.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "golden", "modern-5-years.json")));
        ReplayOutcome outcome = replay.Run(TestPack.Modern.Settings);
        Assert.True(outcome.Matched, outcome.Message);
    }

    [Fact]
    public void Changing_any_digit_of_a_replay_is_noticed()
    {
        string json = Replay.Record(ScriptedRun.Play(3, TestPack.Modern.Settings.OnlyPeople(), 1)).ToJson();
        int[] places = Enumerable.Range(0, json.Length).Where(i => char.IsAsciiHexDigit(json[i]) && !char.IsAsciiLetter(json[i])).ToArray();
        Assert.True(places.Length > 100);
        var missed = new List<string>();
        Parallel.ForEach(places, place =>
        {
            var edited = new StringBuilder(json);
            edited[place] = json[place] == '1' ? '2' : '1';
            bool matched;
            try { matched = Replay.FromJson(edited.ToString()).Run(TestPack.Modern.Settings.OnlyPeople()).Matched; }
            catch (InvalidDataException) { matched = false; }
            if (matched) lock (missed) missed.Add(json.Substring(Math.Max(0, place - 20), 25));
        });
        Assert.Empty(missed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{\"format\": 1}")]
    [InlineData("{\"format\": 9}")]
    [InlineData("{\"format\": 1, \"commands\": 5}")]
    [InlineData("{\"format\": 1, \"commands\": [5]}")]
    [InlineData("{\"format\": 99999999999999999999, \"commands\": []}")]
    public void A_damaged_replay_file_gives_a_clear_error(string json) => Assert.Throws<InvalidDataException>(() => Replay.FromJson(json));

    [Fact]
    public void News_reads_as_short_headlines()
    {
        var world = TestPack.NewWorld();
        TestPack.Run(world, 60);
        GameEvent[] events = world.TakeEvents().ToArray();
        string[] headlines = events.Where(e => e.Kind != GameEventKind.Personal).Select(e => NewsText.Headline(e, world)).OfType<string>().ToArray();
        Assert.All(events.Where(e => e.Kind == GameEventKind.Personal), e => Assert.Equal(e.Notice.Kind == NoticeKind.Quiet ? null : e.Message, NewsText.Headline(e, world)));
        Assert.StartsWith("Unemployment ", NewsText.Headline(events.First(e => e.Kind == GameEventKind.MacroNews), world));
        Assert.Contains(headlines, h => h.StartsWith("Central Bank ", StringComparison.Ordinal));
        Assert.All(headlines, h => Assert.InRange(h.Length, 12, 100));
    }
}
