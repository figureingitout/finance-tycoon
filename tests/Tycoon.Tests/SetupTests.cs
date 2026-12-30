using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>What people who read charts look for, and what they do about it.</summary>
public class SetupTests
{
    [Fact]
    public void Chart_traders_see_what_the_chart_shows()
    {
        // The game looks with whole numbers. The chart's own lines must say the same on every day.
        var found = new Dictionary<SetupKind, int>();
        int looked = 0, differ = 0;
        for (int run = 0; run < 40; run++)
        {
            var random = new Random(run);
            List<Candle> days = Walk(random, 400, run % 2 == 0 ? 0.0006 : -0.0006, run % 5 == 0 ? 90_000_000 : 1_200_000);
            double[] closes = days.Select(day => (double)day.Close).ToArray();
            double?[] quick = Indicators.Sma(closes, ChartSetup.ShortDays), slow = Indicators.Sma(closes, ChartSetup.LongDays);
            (double?[] lower, double?[] upper) = Indicators.Bands(closes, ChartSetup.BandDays, 2);
            for (int day = ChartSetup.TrendDays; day < days.Count; day++)
            {
                ChartSetup seen = ChartSetup.Find(days, day);
                PriceChannel channel = Indicators.Channel(closes.Take(day + 1).ToArray(), ChartSetup.TrendDays, 2)!;
                (SetupKind kind, int side) = Expected(days, day, Math.Sign(channel.Slope), quick, slow, lower, upper);
                looked++;
                if (seen.Kind != kind || (kind != SetupKind.None && seen.Side != side)) differ++;
                found[seen.Kind] = found.GetValueOrDefault(seen.Kind) + 1;
            }
        }
        Assert.True(differ <= looked / 1000, $"{differ} of {looked} days differ"); // Only a price right on a line may be rounded to its other side.
        foreach (SetupKind kind in new[] { SetupKind.BackFromBand, SetupKind.CrossWithTrend, SetupKind.StretchAndSnap }) Assert.True(found.GetValueOrDefault(kind) > 5, kind + " " + found.GetValueOrDefault(kind));
    }

    private static (SetupKind Kind, int Side) Expected(List<Candle> days, int day, int trend, double?[] quick, double?[] slow, double?[] lower, double?[] upper)
    {
        int cross = quick[day] > slow[day] && quick[day - 1] <= slow[day - 1] ? 1 : quick[day] < slow[day] && quick[day - 1] >= slow[day - 1] ? -1 : 0;
        if (cross == 0)
        {
            int before = days[day - 1].Close <= lower[day - 1] ? 1 : days[day - 1].Close >= upper[day - 1] ? -1 : 0, now = days[day].Close <= lower[day] ? 1 : days[day].Close >= upper[day] ? -1 : 0;
            return before != 0 && now != before && before == trend ? (SetupKind.BackFromBand, before) : (SetupKind.None, 0);
        }
        if (cross != trend) return (SetupKind.None, 0);
        bool stretched = Enumerable.Range(day - ChartSetup.BandWithin + 1, ChartSetup.BandWithin).Any(i => cross > 0 ? days[i].Low <= lower[i] : days[i].High >= upper[i]);
        return (stretched ? SetupKind.StretchAndSnap : SetupKind.CrossWithTrend, cross);
    }

    private static List<Candle> Walk(Random random, int count, double drift, double price)
    {
        var days = new List<Candle>();
        var date = GameDate.Of(2030, 1, 1);
        for (int i = 0; i < count; i++)
        {
            double open = price;
            price *= Math.Exp(drift + (random.NextDouble() + random.NextDouble() - 1) * 0.04);
            double high = Math.Max(open, price) * (1 + random.NextDouble() * 0.008), low = Math.Min(open, price) * (1 - random.NextDouble() * 0.008);
            days.Add(new Candle(date, 0, (long)open, (long)high, (long)low, (long)price, 1000));
            date = date.AddDays(1);
        }
        return days;
    }

    [Fact]
    public void Too_little_of_a_chart_says_nothing()
    {
        List<Candle> days = Walk(new Random(1), ChartSetup.TrendDays, 0.001, 1_000_000);
        for (int day = -1; day < ChartSetup.TrendDays - 1; day++) Assert.Equal(SetupKind.None, ChartSetup.Find(days, day).Kind);
        Assert.Equal(SetupKind.None, ChartSetup.Find(days, ChartSetup.TrendDays).Kind);
        Assert.Equal(SetupKind.None, ChartSetup.Find(Enumerable.Repeat(new Candle(GameDate.Of(2030, 1, 1), 0, 500, 500, 500, 500, 0), 200).ToList(), 150).Kind); // A price that never moved.
    }

    [Fact]
    public void Chart_traders_follow_what_they_saw_and_the_market_page_says_so()
    {
        GameWorld world = TestPack.NewWorld(5, new RunRules { Surprises = false });
        int signs = 0, shown = 0, days = 0;
        while (signs < 6 && days++ < 400)
        {
            do world.Tick();
            while (world.Hour != GameClock.MarketCloseHour + 1 || world.Today.IsWeekend);
            foreach (Company company in world.Companies.Companies)
            {
                ChartSetup setup = world.SetupOn(company.Listing, world.Today);
                QuoteView quote = MarketReader.Quote(world, company.Listing);
                if (setup.Kind == SetupKind.None) continue;
                signs++;
                if (quote.Setup == setup.Kind && quote.SetupSide == setup.Side && quote.SetupDay == world.Today) shown++;
            }
        }
        Assert.True(signs >= 6, signs + " signs in " + days + " days");
        Assert.Equal(signs, shown);
    }

    /// <summary>A penny stock whose company fails can lose nearly everything within the days that count.</summary>
    [Theory]
    [InlineData(50_000, 1)]
    [InlineData(100_000_000_000, 1)]
    [InlineData(1, 100_000_000_000)]
    public void A_price_that_collapses_or_explodes_is_still_read(long before, long after)
    {
        var days = new List<Candle>();
        for (int day = 0; day < 260; day++)
        {
            long price = day < 240 ? before + day % 3 * Math.Max(1, before / 100) : after;
            days.Add(new Candle(GameDate.Of(2030, 1, 1).AddDays(day), 0, price, Math.Max(price, day == 240 ? before : price), Math.Min(price, day == 240 ? before : price), price, 1000));
        }
        for (int day = 200; day < days.Count; day++) ChartSetup.Find(days, day);
    }
}
