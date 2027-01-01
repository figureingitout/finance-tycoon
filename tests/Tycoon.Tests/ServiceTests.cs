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
    public async Task During_one_look_the_large_views_are_worked_out_once_and_an_action_ends_it()
    {
        var game = new LocalGameService(1, TestPack.Modern, new RunRules { StartingCash = Money.FromUnits(50_000) });
        Assert.NotSame(await game.GetLifeAsync(), await game.GetLifeAsync());
        game.BeginLook();
        LifeView life = await game.GetLifeAsync();
        MarketView market = await game.GetMarketAsync();
        Assert.Same(life, await game.GetLifeAsync());
        Assert.Same(market, await game.GetMarketAsync());
        Assert.Same(await game.GetPortfolioAsync(), await game.GetPortfolioAsync());
        Assert.False(life.HasBrokerage);
        Assert.True((await game.SubmitAsync(new OpenBrokerage(Money.FromUnits(20_000)))).Accepted);
        Assert.True((await game.GetLifeAsync()).HasBrokerage);
        game.BeginLook();
        life = await game.GetLifeAsync();
        game.Update(1_000);
        Assert.NotSame(life, await game.GetLifeAsync());
        game.BeginLook();
        life = await game.GetLifeAsync();
        game.EndLook();
        Assert.NotSame(life, await game.GetLifeAsync());
    }

    [Fact]
    public async Task A_day_takes_a_minute_and_a_busy_hour_takes_a_minute_while_looking_at_a_share()
    {
        var game = new LocalGameService(1, TestPack.Modern);
        for (int i = 0; i < 600; i++) game.Update(100);
        ClockView clock = await game.GetClockAsync();
        Assert.Equal((24, 0, false), (clock.Tick, clock.Minute, clock.IsSlow));
        Assert.Equal(0, game.Update(int.MaxValue)); // A long pause is one second at most.
        Assert.Equal(24, (await game.GetClockAsync()).Minute);
        Assert.Equal(0, game.Update(-5));

        // It is Saturday. Nothing trades, so the weekend and the night pass quickly until just before the opening bell.
        game.Watch("", "peach");
        clock = await game.GetClockAsync();
        Assert.Equal((false, true, true), (clock.IsSlow, clock.IsHurrying, clock.Date.IsWeekend));
        for (int i = 0; i < 400; i++) game.Update(100);
        clock = await game.GetClockAsync();
        Assert.Equal((72, false, true), (clock.Tick, clock.IsSlow, clock.IsHurrying));
        while (!game.IsSlow) game.Update(1_000);
        clock = await game.GetClockAsync();
        Assert.Equal((81, false), (clock.Tick, clock.IsHurrying));
        Assert.InRange(clock.Minute, 25, 26);
        int minute = clock.Minute;
        for (int i = 0; i < 600; i++) game.Update(100);
        clock = await game.GetClockAsync();
        Assert.Equal((82, minute, true), (clock.Tick, clock.Minute, clock.IsSlow));

        // After the closing bell it hurries on, but not on other pages.
        while (game.IsSlow) game.Update(1_000);
        clock = await game.GetClockAsync();
        Assert.Equal((88, true), (clock.Tick, clock.IsHurrying));
        game.Watch("no_such_thing", "");
        Assert.False(game.IsSlow || game.IsHurrying);
        game.ReadsSlowly = true;
        clock = await game.GetClockAsync();
        for (int i = 0; i < 36; i++) game.Update(1_000);
        Assert.Equal(clock.Tick * 60 + clock.Minute + 36, (await game.GetClockAsync()).Tick * 60 + (await game.GetClockAsync()).Minute);
    }

    [Fact]
    public void Frame_rate_and_skipping_never_change_the_result()
    {
        var smooth = new LocalGameService(6, TestPack.Modern);
        var jumpy = new LocalGameService(6, TestPack.Modern);
        var skipped = new LocalGameService(6, TestPack.Modern);
        skipped.SkipToNextQuarter();
        long end = skipped.World.CurrentTick;
        while (smooth.World.CurrentTick < end) smooth.Update(7);
        while (jumpy.World.CurrentTick < end) jumpy.Update(250);
        Assert.Equal("2027-04-01", skipped.World.Today.ToString());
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
        Assert.All(headlines, h => Assert.True(h.Length is >= 12 and <= 100, h));
    }
}
