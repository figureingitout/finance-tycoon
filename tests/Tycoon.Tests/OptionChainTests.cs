using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Which options are on offer.</summary>
public class OptionChainTests
{
    [Fact]
    public void Last_days_are_workdays_in_order_and_never_over()
    {
        for (GameDate today = GameDate.Of(2027, 1, 1); today < GameDate.Of(2031, 1, 1); today = today.AddDays(1))
        {
            foreach (bool everyDay in new[] { true, false })
            {
                List<GameDate> days = OptionChain.LastDays(today, everyDay);
                Assert.Equal(days.OrderBy(day => day.DayNumber), days);
                Assert.Equal(days.Count, days.Distinct().Count());
                Assert.All(days, day => Assert.True(day >= today && !day.IsWeekend));
                if (!everyDay) Assert.All(days, day => Assert.Equal(5, day.Weekday));
                Assert.InRange(days[0].DayNumber - today.DayNumber, 0, everyDay ? 2 : 6);
                Assert.InRange(days[^1].DayNumber - today.DayNumber, 370, 760);
                Assert.InRange(days.Count, 9, 17);
            }
        }
        Assert.Equal(GameDate.Of(2027, 1, 15), OptionChain.ThirdFriday(2027, 1));
        Assert.Equal(GameDate.Of(2028, 9, 15), OptionChain.ThirdFriday(2028, 9));
    }

    [Theory]
    [InlineData(5, 0.5)]
    [InlineData(30, 0.5)]
    [InlineData(48, 1)]
    [InlineData(100, 2.5)]
    [InlineData(250, 5)]
    [InlineData(800, 10)]
    [InlineData(690_000, 10_000)]
    public void Strikes_come_in_round_steps(double price, double step) => Assert.Equal((long)(step * 10_000), OptionChain.StepAt((long)(price * 10_000)));

    [Fact]
    public void Every_price_has_strikes_on_both_sides()
    {
        GameDate today = GameDate.Of(2027, 3, 3);
        for (double price = 5; price < 9_000_000; price *= 1.013)
        {
            long now = (long)(price * 10_000);
            foreach (GameDate last in OptionChain.LastDays(today, false))
            {
                List<long> strikes = OptionChain.Strikes(now, today, last);
                Assert.InRange(strikes.Count(strike => strike < now), now < 80_000 ? 3 : 5, 60);
                Assert.InRange(strikes.Count(strike => strike > now), 5, 60);
                Assert.True(strikes.Min(strike => Math.Abs(strike - now)) <= now / 18);
                Assert.Equal(strikes.OrderBy(strike => strike).Distinct(), strikes);
                Assert.All(strikes, strike => Assert.True(strike % 5_000 == 0));
                foreach (long strike in strikes)
                {
                    Assert.True(OptionChain.IsOffered(new OptionSeries(3, true, strike, last), now, today, false));
                    Assert.False(OptionChain.IsOffered(new OptionSeries(3, true, strike + 1, last), now, today, false));
                }
                Assert.False(OptionChain.IsOffered(new OptionSeries(3, true, strikes[0], last.AddDays(1)), now, today, false));
            }
        }
    }
}
