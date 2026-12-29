using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;
using Xunit;

namespace Tycoon.Tests;

public class ChartTests
{
    private static readonly GameDate Monday = GameDate.Of(2027, 1, 4);

    [Fact]
    public void Trades_become_hourly_daily_and_weekly_candles()
    {
        var series = new CandleSeries();
        series.Add(Monday, 9, 30, 100, 5);
        series.Add(Monday, 9, 30, 130, 5);
        series.Add(Monday, 9, 30, 90, 5);
        series.Add(Monday, 10, 30, 110, 5);
        series.Add(Monday.AddDays(1), 9, 30, 120, 5);
        series.Add(Monday.AddDays(7), 9, 30, 140, 5);

        Assert.Equal(4, series.Hourly.Count);
        Assert.Equal((100L, 130L, 90L, 90L, 15L), Shape(series.Hourly[0]));
        Assert.Equal((100L, 130L, 90L, 110L, 20L), Shape(series.Daily[0]));
        Assert.Equal((100L, 130L, 90L, 120L, 25L), Shape(series.Weekly[0]));
        Assert.Equal(2, series.Weekly.Count);
        Assert.Throws<ArgumentException>(() => series.Add(Monday, 9, 30, 100, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => series.Add(Monday.AddDays(8), 9, 30, 0, 1));
    }

    private static (long, long, long, long, long) Shape(Candle c) => (c.Open, c.High, c.Low, c.Close, c.Volume);

    [Fact]
    public void Old_candles_are_dropped_so_long_games_stay_small()
    {
        CandleSeries series = SampleMarket.Create(1, GameDate.Of(2090, 1, 1), 365 * 60);
        Assert.Equal((288, 168, 504, 2600), (series.Fine.Count, series.Hourly.Count, series.Daily.Count, series.Weekly.Count));
        Assert.Equal(7, series.For(ChartRange.Day).Count);
        Assert.Equal(35, series.For(ChartRange.Week).Count);
        Assert.InRange(series.For(ChartRange.Month).Count, 21, 23);
        Assert.InRange(series.For(ChartRange.Year).Count, 52, 53);
        Assert.InRange(series.For(ChartRange.All).Count, 99, 101);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(365)]
    [InlineData(365 * 2)]
    [InlineData(365 * 5)]
    [InlineData(365 * 12)]
    [InlineData(365 * 35)]
    [InlineData(365 * 60)]
    public void All_time_covers_every_kept_week_and_still_fits_on_a_phone(int days)
    {
        CandleSeries series = SampleMarket.Create(2, GameDate.Of(2090, 1, 1), days);
        IReadOnlyList<Candle> weeks = series.Weekly, all = series.For(ChartRange.All);
        Assert.InRange(all.Count, Math.Min(weeks.Count, 40), 132);
        Assert.Equal((weeks[0].Date, weeks[0].Open, weeks[^1].Close), (all[0].Date, all[0].Open, all[^1].Close));
        Assert.Equal((weeks.Max(c => c.High), weeks.Min(c => c.Low), weeks.Sum(c => c.Volume)), (all.Max(c => c.High), all.Min(c => c.Low), all.Sum(c => c.Volume)));
        for (int i = 1; i < all.Count; i++) Assert.True(all[i].Date.DayNumber > all[i - 1].Date.DayNumber);
        Assert.Equal(weeks, series.Weekly);

        string words = ChartScreens.Price("Test", series, ChartRange.All, 390, 560, 13).Summary;
        Assert.Contains(", all time.", words);
        Assert.EndsWith(" 2089", words.Split(" to ")[1].Split('.')[0]);
        Assert.Contains(", all time.", ChartScreens.Everyday("Test", series, ChartRange.All, 390, 300, 13).Summary);
        Assert.Contains("No data yet", ChartScreens.Price("Test", new CandleSeries(), ChartRange.All, 390, 560, 13).Summary);
    }

    [Fact]
    public void Averages_match_hand_worked_numbers()
    {
        double[] values = { 1, 2, 3, 4, 8 };
        Assert.Equal(new double?[] { null, null, 2, 3, 5 }, Indicators.Sma(values, 3));
        Assert.Equal(new double?[] { null, null, 2, 3, 5.5 }, Indicators.Ema(values, 3));
    }

    [Fact]
    public void Rsi_matches_hand_worked_numbers()
    {
        // Changes +2, -1, then +3 with a period of 2: gains average 1 then 2, losses 0.5 then 0.25.
        double?[] rsi = Indicators.Rsi(new double[] { 10, 12, 11, 14 }, 2);
        Assert.Equal(100 * 1 / 1.5, rsi[2]!.Value, 9);
        Assert.Equal(100 * 2 / 2.25, rsi[3]!.Value, 9);
        Assert.Equal(50, Indicators.Rsi(new double[] { 5, 5, 5, 5 }, 2)[3]);
        Assert.Equal(100, Indicators.Rsi(new double[] { 1, 2, 3, 4 }, 2)[3]);
    }

    [Fact]
    public void Support_and_resistance_are_the_nearest_turning_points()
    {
        double[] middle = { 10, 8, 10, 12, 10, 9, 10, 14, 11, 10.5, 11 };
        (double? support, double? resistance) = Indicators.Levels(middle.Select(m => m + 0.5).ToArray(), middle.Select(m => m - 0.5).ToArray(), 11, 1);
        Assert.Equal(10, support);
        Assert.Equal(12.5, resistance);
        Assert.Equal((null, null), Indicators.Levels(new double[] { 1, 2 }, new double[] { 1, 2 }, 2, 3));
    }

    public static TheoryData<int, float, float, float> Sizes()
    {
        var data = new TheoryData<int, float, float, float>();
        foreach (int candles in new[] { 0, 1, 2, 5, 40, 500 })
        {
            data.Add(candles, 390, 560, 13);
            data.Add(candles, 320, 420, 22);
            data.Add(candles, 1366, 1024, 16);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void Every_shape_stays_on_the_screen(int count, float width, float height, float textSize)
    {
        Rng rng = Rng.ForStream(1, "chart-test");
        var candles = new List<ChartCandle>();
        for (int i = 0; i < count; i++)
        {
            double open = 50 + rng.NextBelow(100), close = 50 + rng.NextBelow(100);
            candles.Add(new ChartCandle("Day " + i, open, Math.Max(open, close) + 5, Math.Min(open, close) - 5, close, rng.NextBelow(3)));
        }
        Drawing chart = ChartBuilder.Candles("Test", "past day", candles, 60, width, height, textSize);
        Assert.NotEmpty(chart.Summary);
        Assert.All(chart.Boxes, b => Assert.True(b.X >= 0 && b.Y >= 0 && b.X + b.Width <= width + 0.01 && b.Y + b.Height <= height + 0.01 && b.Height >= 0));
        Assert.All(chart.Lines, l => Assert.True(Inside(l.X1, l.Y1) && Inside(l.X2, l.Y2)));
        Assert.All(chart.Labels, l => Assert.True(Inside(l.X, l.Y)));
        bool Inside(float x, float y) => x >= 0 && x <= width && y >= 0 && y <= height;
    }

    [Fact]
    public void An_average_from_before_a_crash_does_not_press_the_candles_flat()
    {
        List<ChartCandle> candles = Enumerable.Range(0, 80).Select(i => i < 40 ? new ChartCandle("x", 400, 405, 395, 400, 10) : new ChartCandle("x", 45, 50, 40, 45, 10)).ToList();
        Drawing simple = ChartBuilder.Simple("A", "past year", candles, 40, 390, 300, 12);
        Drawing full = ChartBuilder.Candles("A", "past year", candles, 40, 390, 500, 12);
        foreach (Drawing drawing in new[] { simple, full })
        {
            Assert.DoesNotContain(drawing.Labels, l => l.Text.Contains("$100") || l.Text.Contains("$200"));
            Assert.Contains(drawing.Lines, l => l.Ink == Ink.FastAverage);
        }
    }

    [Fact]
    public void A_flat_market_still_draws()
    {
        ChartCandle[] flat = Enumerable.Range(0, 30).Select(i => new ChartCandle("d" + i, 5, 5, 5, 5, 0)).ToArray();
        Drawing chart = ChartBuilder.Candles("Flat", "past day", flat, 30, 390, 560, 13);
        Assert.All(chart.Lines, l => Assert.False(float.IsNaN(l.Y1) || float.IsNaN(l.Y2)));
        Assert.Contains("unchanged", chart.Summary);
    }

    [Fact]
    public void Direction_is_shown_by_color_sign_and_words()
    {
        ChartCandle[] candles = { new("a", 10, 12, 9, 11, 1), new("b", 11, 12, 8, 9, 1) };
        Drawing chart = ChartBuilder.Candles("Test", "past day", candles, 2, 390, 560, 13);
        Assert.Single(chart.Boxes, b => b.Ink == Ink.UpCandle);
        Assert.Single(chart.Boxes, b => b.Ink == Ink.DownCandle);
        Assert.Contains(chart.Labels, l => l.Text == "\u25BC -1.00 (10.0%) past day");
        Assert.Contains("down 10.0%, past day", chart.Summary);
    }

    private static async Task<Drawing> EconomyAsync(LocalGameService game) => ChartScreens.Economy((await game.GetClockAsync()).Date, await game.GetPublishedAsync(MacroNewsKind.RateDecision),
        await game.GetPublishedAsync(MacroNewsKind.Inflation), await game.GetPublishedAsync(MacroNewsKind.Jobs), 390, 360, 13);

    [Fact]
    public async Task The_economy_chart_describes_itself_in_words()
    {
        var game = new LocalGameService(1, TestPack.Modern);
        Assert.StartsWith("Economy, Jan 2027 to Jan 2027.", (await EconomyAsync(game)).Summary);
        for (int i = 0; i < 8; i++) game.SkipToNextQuarter();
        string summary = (await EconomyAsync(game)).Summary;
        Assert.StartsWith("Economy, Jan 2027 to Jan 2029. Base rate 4.1% to ", summary);
        Assert.Contains("Unemployment 4.0% to", summary);
    }
}
