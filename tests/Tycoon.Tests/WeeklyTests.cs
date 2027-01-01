using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Small goals for a week of the player's own calendar: which three are offered, how one is reached, and what a new week changes.</summary>
public sealed class WeeklyTests
{
    private const long Day = 86_400_000;

    // Monday, January 4, 2027.
    private const long Monday = 20_822 * Day;
    private long _now = Monday + Day / 2;

    private LocalGameService Game(long cash = 60_000, ulong seed = 1)
    {
        var game = new LocalGameService(seed, TestPack.Modern, new RunRules { StartingCash = Money.FromUnits(cash), Surprises = false });
        game.UseClock(() => _now);
        game.Step();
        return game;
    }

    private static async Task<WeeklyView> Pick(LocalGameService game, string id)
    {
        for (int i = 0; i < 400; i++)
        {
            WeeklyView week = await game.GetWeeklyAsync();
            if (week.Offers.Exists(offer => offer.Id == id))
            {
                Assert.True(await game.PickWeeklyAsync(id));
                return await game.GetWeeklyAsync();
            }
            await game.OtherWeeklyAsync();
        }
        throw new InvalidOperationException(id + " is never offered.");
    }

    private static async Task<int> Until(LocalGameService game, Predicate<WeeklyView> isTrue)
    {
        int hours = 0;
        while (!isTrue(await game.GetWeeklyAsync()) && hours < 100)
        {
            game.Step();
            hours++;
        }
        return hours;
    }

    [Fact]
    public async Task Three_different_goals_wait_and_one_can_be_picked()
    {
        LocalGameService game = Game();
        WeeklyView week = await game.GetWeeklyAsync();
        Assert.Equal(3, week.Offers.Select(offer => offer.Id).Distinct().Count());
        Assert.Equal((null, false, 7), (week.Picked, week.Skipped, week.DaysLeft));
        Assert.All(week.Offers, offer => Assert.True(offer.Title.Length is > 5 and < 70 && offer.Text.Length > 5 && offer.Place.Length > 0 && !offer.Title.Contains('{'), offer.Id + ": " + offer.Title));
        Assert.False(await game.PickWeeklyAsync("nothing"));
        Assert.True(await game.PickWeeklyAsync(week.Offers[1].Id));
        Assert.False(await game.PickWeeklyAsync(week.Offers[0].Id));
        WeeklyView after = await game.GetWeeklyAsync();
        Assert.Equal(week.Offers[1].Title, after.Picked!.Title);
        Assert.Empty(after.Offers);
    }

    [Fact]
    public async Task A_picked_goal_stays_when_a_new_week_begins()
    {
        LocalGameService game = Game();
        WeeklyView week = await Pick(game, "grow");
        _now += 8 * Day;
        game.Step();
        WeeklyView later = await game.GetWeeklyAsync();
        Assert.Equal(week.Picked!.Title, later.Picked!.Title);
        Assert.Equal(6, later.DaysLeft);
    }

    [Fact]
    public async Task Reaching_a_goal_is_news_counts_once_and_pays_nothing()
    {
        LocalGameService game = Game();
        await Pick(game, "grow");
        GameWorld world = game.World;
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(50_000)));
        Money before = world.GetAccount(world.PlayerCash).Balance;
        Assert.True(await Until(game, week => week.Picked == null) <= 25);
        Assert.True(world.GetAccount(world.PlayerCash).Balance <= before);
        WeeklyView week = await game.GetWeeklyAsync();
        Assert.True(week is { Picked: null, DoneThisWeek: 1, DoneEver: 1, Streak: 1, BestStreak: 1 } && week.Offers.Count == 3 && week.Latest.Count == 1);
        Assert.Single(await game.GetNewsAsync(NewsGroup.You), item => item.Topic == NoticeTopic.Weekly && item.Text.StartsWith("Weekly goal reached: Bring your net worth to", StringComparison.Ordinal));
        for (int hour = 0; hour < 48; hour++) game.Step();
        Assert.Equal(1, (await game.GetWeeklyAsync()).DoneEver);
    }

    [Fact]
    public async Task Weeks_in_a_row_are_counted_and_a_missed_one_starts_again()
    {
        LocalGameService game = Game();
        GameWorld world = game.World;
        long number = 1;
        async Task Reach()
        {
            await Pick(game, "grow");
            world.Submit(world.CentralBank, number++, new TransferMoney(world.MoneyIssuer, world.PlayerCash, world.NetWorthOf(world.PlayerPerson)));
            Assert.True(await Until(game, week => week.Picked == null) <= 25);
        }
        for (int i = 0; i < 3; i++)
        {
            await Reach();
            _now += 7 * Day;
            for (int hour = 0; hour < 24; hour++) game.Step();
        }
        Assert.Equal((3, 3, 0), ((await game.GetWeeklyAsync()).Streak, (await game.GetWeeklyAsync()).BestStreak, (await game.GetWeeklyAsync()).DoneThisWeek));
        _now += 7 * Day;
        for (int hour = 0; hour < 24; hour++) game.Step();
        Assert.Equal((0, 3), ((await game.GetWeeklyAsync()).Streak, (await game.GetWeeklyAsync()).BestStreak));
        await Reach();
        Assert.Equal((1, 3, 4), ((await game.GetWeeklyAsync()).Streak, (await game.GetWeeklyAsync()).BestStreak, (await game.GetWeeklyAsync()).DoneEver));
    }

    [Fact]
    public async Task None_this_week_is_fine_and_monday_brings_three_again()
    {
        LocalGameService game = Game();
        await game.SkipWeeklyAsync();
        for (int hour = 0; hour < 48; hour++) game.Step();
        WeeklyView week = await game.GetWeeklyAsync();
        Assert.True(week.Skipped && week.Offers.Count == 0);
        _now += 7 * Day;
        game.Step();
        week = await game.GetWeeklyAsync();
        Assert.True(!week.Skipped && week.Offers.Count == 3);
        await game.SkipWeeklyAsync();
        await game.OtherWeeklyAsync();
        Assert.Equal(3, (await game.GetWeeklyAsync()).Offers.Count);
    }

    /// <summary>A clock that is set back must neither break a week nor give anything twice.</summary>
    [Fact]
    public async Task Setting_the_clock_of_the_phone_back_changes_nothing()
    {
        LocalGameService game = Game();
        List<string> before = (await game.GetWeeklyAsync()).Offers.ConvertAll(offer => offer.Id);
        _now -= 400 * Day;
        for (int hour = 0; hour < 48; hour++) game.Step();
        Assert.Equal(before, (await game.GetWeeklyAsync()).Offers.ConvertAll(offer => offer.Id));
        Assert.InRange((await game.GetWeeklyAsync()).DaysLeft, 1, 7);
    }

    [Fact]
    public async Task Goals_come_from_what_the_player_does_with_another_way_beside_them()
    {
        LocalGameService game = Game(400_000);
        await game.SubmitAsync(new OpenBrokerage(Money.FromUnits(300_000)));
        for (int i = 0; i < 6; i++)
        {
            await game.SubmitAsync(new PlaceOrder("peach", TradeSide.Buy, TradeType.Market, 10, 0, false));
            for (int hour = 0; hour < 24; hour++) game.Step();
        }
        Assert.Equal(GoalArea.Trading, WeeklyGoals.AreasOf(game.World)[0]);
        int trading = 0, others = 0;
        for (int i = 0; i < 60; i++)
        {
            await game.OtherWeeklyAsync();
            List<GoalArea> areas = (await game.GetWeeklyAsync()).Offers.ConvertAll(offer => offer.Area);
            if (areas.Contains(GoalArea.Trading)) trading++;
            if (areas.Exists(area => area != GoalArea.Trading)) others++;
        }
        Assert.Equal((60, 60), (trading, others));
    }

    [Fact]
    public async Task Offers_change_and_do_not_repeat_at_once()
    {
        LocalGameService game = Game(3_000_000);
        var seen = new HashSet<string>();
        List<string> last = (await game.GetWeeklyAsync()).Offers.ConvertAll(offer => offer.Id);
        for (int i = 0; i < 40; i++)
        {
            await game.OtherWeeklyAsync();
            List<string> now = (await game.GetWeeklyAsync()).Offers.ConvertAll(offer => offer.Id);
            Assert.Equal(3, now.Count);
            Assert.True(now.Intersect(last).Count() <= 1, string.Join(" ", now));
            seen.UnionWith(now);
            last = now;
        }
        Assert.True(seen.Count >= 7, seen.Count + " different goals");
    }

    [Fact]
    public async Task A_picked_goal_is_kept_in_the_save()
    {
        LocalGameService game = Game();
        WeeklyView before = await Pick(game, "grow");
        var again = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern);
        again.UseClock(() => _now);
        again.Step();
        WeeklyView after = await again.GetWeeklyAsync();
        Assert.Equal((before.Picked!.Title, before.Picked.Id), (after.Picked!.Title, after.Picked.Id));
    }

    [Fact]
    public void Every_goal_has_an_id_of_its_own()
    {
        Assert.Equal(WeekGoals.All.Count, WeekGoals.All.Select(goal => goal.Id).Distinct().Count());
        Assert.True(WeekGoals.All.Count >= 30);
        Assert.Equal(7, WeekGoals.All.Select(goal => goal.Area).Distinct().Count());
    }
}
