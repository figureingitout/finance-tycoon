using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Short stretches in which everybody trades at once.</summary>
public class BurstTests
{
    private static readonly GameDate Monday = GameDate.Of(2027, 3, 1);

    [Fact]
    public void Bursts_come_only_between_the_bells_and_end_within_three_quarters_of_an_hour()
    {
        int bursts = 0, quarters = 0, longest = 0, up = 0;
        for (int place = 0; place < 200; place++)
        {
            for (int day = 0; day < 5; day++)
            {
                GameDate date = Monday.AddDays(day);
                foreach (int minute in new[] { 0, 5 * 60, 9 * 60 + 29, 16 * 60, 23 * 60 + 59 }) Assert.Equal(Fix.One, Bursts.At(7, place, date, minute));
                int length = 0;
                for (int minute = 570; minute < 960; minute++)
                {
                    Fix now = Bursts.At(7, place, date, minute, out int side);
                    Assert.Equal(now, Bursts.At(7, place, date, minute));
                    if (minute % 15 != 0)
                    {
                        Assert.Equal(now, Bursts.At(7, place, date, minute - 1));
                        continue;
                    }
                    quarters++;
                    if (side == 0)
                    {
                        Assert.Equal(Fix.Ratio(85, 100), now);
                        length = 0;
                        continue;
                    }
                    Assert.True(now >= Fix.FromInt(3) && now <= Fix.FromInt(8));
                    if (++length == 1) bursts++;
                    if (side > 0) up++;
                    longest = System.Math.Max(longest, length);
                }
            }
            Assert.Equal(Fix.One, Bursts.At(7, place, Monday.AddDays(5), 700));
        }
        Assert.InRange(bursts / 1_000.0, 0.9, 1.5); // About one a day in each share.
        Assert.InRange(longest, 3, 9); // One can follow right after another.
        Assert.NotEqual(0, up);
        Assert.NotEqual(Bursts.At(7, 1, Monday, 700), Enumerable.Range(0, 50).Select(seed => Bursts.At((ulong)seed, 1, Monday, 700)).Max());
    }

    /// <summary>Whether an hour goes by at once or minute by minute must not matter, also when a pause begins in the middle of it.</summary>
    [Fact]
    public void Hours_at_once_and_minute_by_minute_give_the_same_world()
    {
        GameWorld atOnce = TestPack.NewWorld(6), slowly = TestPack.NewWorld(6);
        int paused = -1;
        for (int hour = 0; paused < 0 || hour < paused + GameClock.TicksPerDay; hour++)
        {
            Assert.True(hour < 150 * GameClock.TicksPerDay, "No share was paused in 150 days.");
            atOnce.Tick();
            slowly.PassMinutes(60);
            if (paused < 0 && atOnce.TakeEvents().Any(news => NewsText.Headline(news, atOnce)?.Contains("is paused for an hour") == true)) paused = hour;
        }
        Assert.Equal(atOnce.StateHash(), slowly.StateHash());
    }
}
