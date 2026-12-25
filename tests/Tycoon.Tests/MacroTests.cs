using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public class MacroTests
{
    private static Fix Average(Func<GameWorld, Fix> measure, Action<GameWorld>? change, int days)
    {
        long total = 0;
        for (ulong seed = 1; seed <= 40; seed++)
        {
            GameWorld world = TestPack.NewQuietWorld(seed);
            change?.Invoke(world);
            TestPack.Run(world, days);
            total += measure(world).Raw;
        }
        return Fix.FromRaw(total / 40);
    }

    private static Action<GameWorld> Submit(Command command) => w => Assert.True(w.Submit(w.CentralBank, 1, command).Accepted);

    [Fact]
    public void High_rates_cool_jobs_and_prices()
    {
        Action<GameWorld> tighten = Submit(new SetBaseRate(Fix.BasisPoints(1_000)));
        Assert.True(Average(w => w.Macro.Unemployment, tighten, 540) > Average(w => w.Macro.Unemployment, null, 540) + Fix.BasisPoints(50));
        Assert.True(Average(w => w.Macro.Inflation, tighten, 540) < Average(w => w.Macro.Inflation, null, 540) - Fix.BasisPoints(25));
    }

    [Fact]
    public void A_spending_slump_raises_unemployment_and_the_bank_cuts_rates()
    {
        Action<GameWorld> slump = Submit(new TriggerMacroShock(MacroShockKind.Demand, Fix.Ratio(-6, 100)));
        Assert.True(Average(w => w.Macro.Unemployment, slump, 360) > Average(w => w.Macro.Unemployment, null, 360) + Fix.BasisPoints(100));
        Assert.True(Average(w => w.Macro.BaseRate, slump, 360) < Average(w => w.Macro.BaseRate, null, 360) - Fix.BasisPoints(75));
        Assert.True(Average(w => w.Macro.CreditSpread, slump, 360) > Average(w => w.Macro.CreditSpread, null, 360));
    }

    [Fact]
    public void A_cost_shock_raises_inflation_and_the_bank_raises_rates()
    {
        Action<GameWorld> shock = Submit(new TriggerMacroShock(MacroShockKind.Supply, Fix.Ratio(4, 100)));
        Assert.True(Average(w => w.Macro.Inflation, shock, 180) > Average(w => w.Macro.Inflation, null, 180) + Fix.BasisPoints(150));
        Assert.True(Average(w => w.Macro.BaseRate, shock, 270) > Average(w => w.Macro.BaseRate, null, 270) + Fix.BasisPoints(100));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2_500)]
    public void Decades_of_extreme_rates_never_break_the_math(int basisPoints)
    {
        Parallel.For(1, 9, seed =>
        {
            GameWorld world = TestPack.NewQuietWorld((ulong)seed);
            world.Submit(world.CentralBank, 1, new SetBaseRate(Fix.BasisPoints(basisPoints)));
            TestPack.Run(world, 365 * 60);
            Assert.All(world.Macro.History, month =>
            {
                Assert.InRange(month.Inflation.ToDecimal(), -0.10m, 0.50m);
                Assert.InRange(month.Unemployment.ToDecimal(), 0.01m, 0.35m);
                Assert.True(month.AnnualGdp > Money.Zero);
            });
        });
    }

    [Fact]
    public void Repeated_maximum_shocks_never_break_the_math()
    {
        GameWorld world = TestPack.NewQuietWorld();
        for (int i = 0; i < 400; i++)
        {
            Fix size = Fix.Ratio(i % 40 < 20 ? 20 : -20, 100);
            world.Submit(world.CentralBank, i + 1, new TriggerMacroShock(i % 2 == 0 ? MacroShockKind.Demand : MacroShockKind.Supply, size));
            TestPack.Run(world, 30);
        }
        Assert.Equal(CommandCode.OutOfRange, world.Submit(world.CentralBank, 1_000,
            new TriggerMacroShock(MacroShockKind.Demand, Fix.FromRaw(long.MinValue))).Code);
    }

    [Fact]
    public void News_comes_out_on_the_calendar_at_the_right_hour()
    {
        GameWorld world = TestPack.NewQuietWorld();
        TestPack.Run(world, 365);
        List<GameEvent> news = world.TakeEvents().Where(e => e.Kind == GameEventKind.MacroNews).ToList();
        string[] DatesOf(MacroNewsKind kind) => news.Where(e => e.News.Kind == kind).Select(e => e.Date.ToString()).ToArray();

        Assert.Equal(12, DatesOf(MacroNewsKind.Inflation).Length);
        Assert.Equal(12, DatesOf(MacroNewsKind.Jobs).Length);
        Assert.Equal(new[] { "2027-01-26", "2027-04-26", "2027-07-26", "2027-10-26" }, DatesOf(MacroNewsKind.Gdp));
        Assert.Equal(new[] { "2027-01-20", "2027-03-17", "2027-05-19", "2027-06-16", "2027-07-21", "2027-09-15", "2027-10-20", "2027-12-15" },
            DatesOf(MacroNewsKind.RateDecision));
        Assert.Equal("2027-01-01", DatesOf(MacroNewsKind.Jobs)[0]);
        Assert.All(news, e => Assert.Equal(e.News.Kind == MacroNewsKind.RateDecision ? 14 : 8, e.Tick % 24));
        Assert.All(news, e => Assert.False(e.Date.IsWeekend));
    }

    [Fact]
    public void Public_numbers_only_change_when_news_comes_out()
    {
        GameWorld world = TestPack.NewQuietWorld(4);
        MacroEngine macro = world.Macro;
        (Fix, Fix, Fix) Seen() => (macro.BaseRate, macro.Yield2Year, macro.Yield10Year);
        (Fix, Fix, Fix) before = Seen();
        for (int i = 0; i < 24 * 365 * 5; i++)
        {
            world.Tick();
            bool news = world.TakeEvents().Any(e => e.Kind == GameEventKind.MacroNews);
            if (!news) Assert.Equal(before, Seen());
            before = Seen();
        }
    }

    [Fact]
    public void Recessions_are_announced_in_begin_and_end_pairs()
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            GameWorld world = TestPack.NewQuietWorld(seed);
            TestPack.Run(world, 365 * 30);
            MacroNewsKind[] kinds = world.TakeEvents().Where(e => e.Kind == GameEventKind.MacroNews).Select(e => e.News.Kind)
                .Where(k => k is MacroNewsKind.RecessionBegan or MacroNewsKind.RecessionEnded).ToArray();
            for (int i = 0; i < kinds.Length; i++)
                Assert.Equal(i % 2 == 0 ? MacroNewsKind.RecessionBegan : MacroNewsKind.RecessionEnded, kinds[i]);
        }
    }

    [Fact]
    public void Forecasts_are_usually_close_but_sometimes_wrong()
    {
        GameWorld world = TestPack.NewQuietWorld(2);
        TestPack.Run(world, 365 * 20);
        Fix[] surprises = world.TakeEvents().Where(e => e.Kind == GameEventKind.MacroNews && e.News.Kind == MacroNewsKind.Inflation)
            .Select(e => e.News.Surprise).ToArray();
        Assert.Contains(surprises, s => s != Fix.Zero);
        Assert.Contains(surprises, s => s == Fix.Zero);
        Assert.InRange(surprises.Average(s => Math.Abs((double)s.ToDecimal())), 0.0005, 0.003);
    }
}
