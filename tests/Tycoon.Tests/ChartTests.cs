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
using Tycoon.Sim.World;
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
    public void Half_hours_count_between_the_bells_only()
    {
        var series = new CandleSeries();
        series.Add(Monday, 7, 5, 100, 5);
        Assert.Equal((0, 100L), (series.Halves.Single().Hour, series.Halves.Single().Close));
        series.Add(Monday, 9, 30, 110, 5);
        series.Add(Monday, 9, 59, 130, 5);
        series.Add(Monday, 10, 5, 90, 5);
        series.Add(Monday, 15, 59, 95, 5);

        // The night goes when the bell rings. Within a day each half hour begins where the last one ended.
        Assert.Equal(new[] { 19, 20, 31 }, series.Halves.Select(candle => candle.Hour));
        Assert.Equal((110L, 130L, 110L, 130L, 10L), Shape(series.Halves[0]));
        Assert.Equal((130L, 130L, 90L, 90L, 5L), Shape(series.Halves[1]));

        // After the closing bell one more candle shows what happens until the next morning, also over a weekend.
        GameDate friday = Monday.AddDays(4);
        series.Add(friday, 15, 0, 100, 5);
        series.Add(friday, 17, 0, 140, 5);
        series.Add(friday.AddDays(1), 13, 0, 150, 5);
        Assert.Equal((Monday.AddDays(7), 0), (series.Halves[^1].Date, series.Halves[^1].Hour));
        Assert.Equal((140L, 150L, 140L, 150L, 10L), Shape(series.Halves[^1]));
        series.Add(Monday.AddDays(7), 9, 30, 160, 5);
        Assert.Equal((160L, 160L, 160L, 160L, 5L), Shape(series.Halves[^1]));
        Assert.Equal(5, series.For(ChartRange.TenDays).Count);
    }

    [Fact]
    public void The_chart_of_ten_days_is_full_from_the_first_day_and_stays_so()
    {
        GameWorld world = TestPack.NewWorld(5, new RunRules { Surprises = false });
        for (int day = 0; day < 30; day++)
        {
            foreach (Listing listing in world.Exchange.Listings.Where(item => !item.IsHalted && item.Shares > 0).Take(40))
            {
                IReadOnlyList<Candle> candles = listing.Candles.For(ChartRange.TenDays);
                Assert.Equal(CandleSeries.DaysOfHalves, candles.Where(candle => candle.Hour > 0).Select(candle => candle.Date).Distinct().Count());
                Assert.True(candles.Count <= CandleSeries.DaysOfHalves * CandleSeries.HalvesInSession + 1);
                for (int i = 1; i < candles.Count; i++)
                    if (candles[i].Date == candles[i - 1].Date && candles[i - 1].Hour > 0) Assert.Equal(candles[i - 1].Close, candles[i].Open);
            }
            for (int hour = 0; hour < GameClock.TicksPerDay; hour++) world.Tick();
        }
        IReadOnlyList<Candle> index = world.Index.Candles.For(ChartRange.TenDays);
        Assert.InRange(index.Count, 10 * CandleSeries.HalvesInSession, 10 * CandleSeries.HalvesInSession + 1);
    }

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

        string words = ChartScreens.Price("Test", series, ChartRange.All, ChartTools.Default, 390, 560, 13).Summary;
        Assert.Contains(", all time.", words);
        Assert.EndsWith(" 2089", words.Split(" to ")[1].Split('.')[0]);
        Assert.Contains(", all time.", ChartScreens.Everyday("Test", series, ChartRange.All, 390, 300, 13).Summary);
        Assert.Contains("No data yet", ChartScreens.Price("Test", new CandleSeries(), ChartRange.All, ChartTools.Default, 390, 560, 13).Summary);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_players_average_price_is_a_line_on_the_chart_or_words_at_its_edge(bool simple)
    {
        CandleSeries series = SampleMarket.Create(2, GameDate.Of(2027, 1, 1), 365);
        long last = series.Weekly[^1].Close;
        PositionView Own(long price, long now) => new PositionView { Shares = 100, Cost = Exchange.Cost(price, 100), Quote = new QuoteView { Price = now } };
        Drawing Draw(PositionView? own) => simple ? ChartScreens.Everyday("Test", series, ChartRange.Year, 390, 300, 13, own) : ChartScreens.Price("Test", series, ChartRange.Year, ChartTools.Default, 390, 560, 13, false, own);
        Drawing plain = Draw(null), on = Draw(Own(last, last + 100)), far = Draw(Own(last * 9, last));
        Assert.DoesNotContain("average is", plain.Summary);
        Assert.Contains("Your average is " + Words.Price(last), on.Summary);
        Assert.Contains(on.Labels, label => label.Text == "Your average" && label.Ink == Ink.Up);
        Assert.DoesNotContain(on.Labels, label => label.Y < 0 || label.Y > on.Height);

        // Two prices that are close together never cover each other.
        LabelShape[] tags = on.Labels.Where(label => label.X > 340 && label.Align == TextAlign.Center).ToArray();
        Assert.Equal(2, tags.Length);
        Assert.True(Math.Abs(tags[0].Y - tags[1].Y) >= 13 * 1.5f);

        // One far away does not squeeze the candles.
        Assert.Contains(far.Labels, label => label.Text.StartsWith("\u25B2 Your average $", StringComparison.Ordinal) && label.Ink == Ink.Down);
        Assert.Equal(plain.Boxes.Count, far.Boxes.Count);
        Assert.Equal(plain.Boxes[^1].Y, far.Boxes[^1].Y);
    }

    [Fact]
    public void Averages_match_hand_worked_numbers()
    {
        double[] values = { 1, 2, 3, 4, 8 };
        Assert.Equal(new double?[] { null, null, 2, 3, 5 }, Indicators.Sma(values, 3));
        Assert.Equal(new double?[] { null, null, 2, 3, 5.5 }, Indicators.Ema(values, 3));
    }

    [Fact]
    public void Bands_match_hand_worked_numbers()
    {
        // 2, 4, 6: the average is 4 and the prices are 2, 0 and 2 away from it.
        (double?[] lower, double?[] upper) = Indicators.Bands(new double[] { 2, 4, 6, 6, 6 }, 3, 2);
        Assert.Equal((null, null), (lower[1], upper[1]));
        Assert.Equal(4 - 2 * Math.Sqrt(8 / 3.0), lower[2]!.Value, 9);
        Assert.Equal(4 + 2 * Math.Sqrt(8 / 3.0), upper[2]!.Value, 9);
        Assert.Equal((6.0, 6.0), (lower[4], upper[4]));
    }

    [Fact]
    public void Vwap_weighs_prices_by_volume_and_starts_again_each_day()
    {
        ChartCandle Hour(double price, double volume, bool starts) => new("h", price, price, price, price, volume, isWithinDay: true, startsDay: starts);
        ChartCandle[] hours = { Hour(10, 0, true), Hour(10, 1, false), Hour(20, 3, false), Hour(50, 2, true), Hour(80, 1, false) };
        Assert.Equal(new double?[] { null, 10, 17.5, 50, 60 }, Indicators.Vwap(hours, 0));

        // On a chart of days it starts at the left edge.
        ChartCandle[] days = { new("d", 99, 99, 99, 99, 9), new("d", 9, 12, 6, 9, 1), new("d", 3, 3, 3, 3, 1) };
        Assert.Equal(new double?[] { 99, 9, 6 }, Indicators.Vwap(days, 1));
    }

    [Fact]
    public void The_channel_is_the_line_of_least_squares()
    {
        // The line through 1, 2, 6 is 0.5 + 2.5 x, and the prices are 0.5, 1 and 0.5 away from it.
        PriceChannel channel = Indicators.Channel(new double[] { 77, 1, 2, 6 }, 3, 2)!;
        Assert.Equal((1, 0.5, 2.5), (channel.First, Math.Round(channel.Start, 9), Math.Round(channel.Slope, 9)));
        Assert.Equal(2 * Math.Sqrt(0.5), channel.Half, 9);
        Assert.Equal(5.5, channel.At(3), 9);
        Assert.Null(Indicators.Channel(new double[] { 1, 2 }, 90, 2));
    }

    [Fact]
    public void Signs_mark_crossings_and_the_start_of_each_visit_to_a_band()
    {
        double[] prices = Enumerable.Range(0, 60).Select(i => 100.0 - i + (i % 2)).Concat(Enumerable.Range(0, 60).Select(i => 41.0 + 2 * i + (i % 2))).ToArray();
        ChartCandle[] candles = prices.Select((p, i) => new ChartCandle("d" + i, p, p, p, p, 1)).ToArray();
        var study = new ChartStudy(candles, 55, ChartTools.Default);
        ChartSign cross = Assert.Single(study.Signs, sign => sign.Kind <= SignKind.CrossDown);
        Assert.Equal(SignKind.CrossUp, cross.Kind);
        Assert.True(study.Average(ChartTool.FirstAverage)[cross.Index] > study.Average(ChartTool.SecondAverage)[cross.Index]);
        Assert.False(study.Average(ChartTool.FirstAverage)[cross.Index - 1] > study.Average(ChartTool.SecondAverage)[cross.Index - 1]);
        Assert.InRange(study.Signs.Count(sign => sign.Kind == SignKind.UpperBand), 1, 5);
        Assert.StartsWith("SMA 10 rose above SMA 50 on d" + cross.Index + ".", ToolWords.Latest(study));

        // The longer average may come first in the list.
        ChartTools swapped = ChartTools.Default.With(ChartTool.FirstAverage, new ToolSetting(true, 50, 0)).With(ChartTool.SecondAverage, new ToolSetting(true, 10, 0));
        Assert.Contains(new ChartSign(cross.Index, SignKind.CrossUp), new ChartStudy(candles, 55, swapped).Signs);
        Assert.Empty(new ChartStudy(candles, 55, ChartTools.Default.With(ChartTool.Signs, default)).Signs);
    }

    [Fact]
    public void The_choice_of_tools_is_kept_and_nonsense_is_ignored()
    {
        ChartTools mine = ChartTools.Default.With(ChartTool.FirstAverage, new ToolSetting(true, 21, 1)).With(ChartTool.Vwap, new ToolSetting(true, 7, 7)).With(ChartTool.Bands, new ToolSetting(false, 900, 0));
        Assert.Equal((true, 21, 1), Shape(mine[ChartTool.FirstAverage]));
        Assert.Equal((true, 0, 0), Shape(mine[ChartTool.Vwap]));
        Assert.Equal((false, ChartTools.LongestAverage, ChartTools.Narrowest), Shape(mine[ChartTool.Bands]));
        Assert.Equal("EMA 21", mine.ShortName(ChartTool.FirstAverage));
        Assert.Equal(mine.Write(), ChartTools.Read(mine.Write()).Write());
        var settings = new DeviceSettings { Tools = mine };
        Assert.True(settings.Changed);
        Assert.Equal(mine.Write(), DeviceSettings.Read(settings.Write()).Tools.Write());
        foreach (string text in new[] { "", ";;;", "1,x,0", "1,-5,0", "1,99999999999,0", "2" }) Assert.Equal(ChartTools.Default.Write(), ChartTools.Read(text).Write());
        (bool, int, int) Shape(ToolSetting setting) => (setting.On, setting.Length, setting.Extra);
    }

    [Fact]
    public void Every_tool_can_be_drawn_and_says_something_on_every_chart()
    {
        ChartTools all = ChartTools.Default, none = ChartTools.Default;
        for (int i = 0; i < ChartTools.Count; i++)
        {
            all = all.With((ChartTool)i, all[(ChartTool)i].Turned(true));
            none = none.With((ChartTool)i, none[(ChartTool)i].Turned(false));
        }
        foreach (int days in new[] { 0, 3, 40, 2000 })
        {
            CandleSeries series = days == 0 ? new CandleSeries() : SampleMarket.Create(4, GameDate.Of(2090, 1, 1), days);
            foreach (ChartRange range in Enum.GetValues<ChartRange>())
            {
                ChartStudy study = ChartScreens.Study(series, range, all);
                for (int i = 0; i < ChartTools.Count; i++)
                {
                    string says = ToolWords.Says(study, (ChartTool)i, range);
                    Assert.EndsWith(".", says);
                    Assert.DoesNotContain("NaN", says);
                }
                foreach ((float width, float height) in new[] { (390f, 560f), (840f, 360f) })
                {
                    Drawing full = ChartScreens.Price("Test", series, range, all, width, height, 14);
                    Assert.All(full.Lines, l => Assert.True(l.Y1 >= 0 && l.Y2 >= 0 && l.Y1 <= height && l.Y2 <= height && l.X1 >= 0 && l.X2 <= width));
                    Assert.All(full.Boxes, b => Assert.True(b.X >= 0 && b.Y >= 0 && b.X + b.Width <= width + 0.01 && b.Y + b.Height <= height + 0.01));
                    if (days < 2000 || (range != ChartRange.Quarter && range != ChartRange.Year)) continue;
                    foreach (Ink ink in new[] { Ink.FastAverage, Ink.SlowAverage, Ink.Teal, Ink.Gold, Ink.Level }) Assert.Contains(full.Lines, l => l.Ink == ink);
                    Drawing plain = ChartScreens.Price("Test", series, range, none, width, height, 14);
                    Assert.All(plain.Lines, l => Assert.Contains(l.Ink, new[] { Ink.Grid, Ink.UpCandle, Ink.DownCandle }));
                }
            }
        }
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
        Drawing chart = ChartBuilder.Candles("Test", "past day", new ChartStudy(candles, Math.Max(0, count - 60), ChartTools.Default), width, height, textSize);
        Assert.NotEmpty(chart.Summary);
        Assert.All(chart.Boxes, b => Assert.True(b.X >= 0 && b.Y >= 0 && b.X + b.Width <= width + 0.01 && b.Y + b.Height <= height + 0.01 && b.Height >= 0));
        Assert.All(chart.Lines, l => Assert.True(Inside(l.X1, l.Y1) && Inside(l.X2, l.Y2)));
        Assert.All(chart.Labels, l => Assert.True(Inside(l.X, l.Y)));
        bool Inside(float x, float y) => x >= 0 && x <= width && y >= 0 && y <= height;
    }

    [Theory]
    [InlineData(true, ChartRange.Day)]
    [InlineData(true, ChartRange.TenDays)]
    [InlineData(true, ChartRange.All)]
    [InlineData(false, ChartRange.Week)]
    [InlineData(false, ChartRange.TenDays)]
    [InlineData(false, ChartRange.Year)]
    public void A_price_chart_slides_until_its_newest_candle_is_in_the_middle(bool simple, ChartRange range)
    {
        CandleSeries series = SampleMarket.Create(2, GameDate.Of(2040, 1, 1), 1_200);
        Drawing Draw(float slid, float width = 390, float text = 13) => simple ? ChartScreens.Everyday("Test", series, range, width, 300, text, null, slid) : ChartScreens.Price("Test", series, range, ChartTools.Default, width, 560, text, false, null, slid);
        Drawing still = Draw(0), slid = Draw(0.5f), far = Draw(9);
        int all = still.Moments!.Count;
        float right = still.Moments.First + still.Moments.Step * (all - 0.5f), left = right - still.Slides!.Width;
        Assert.Equal(series.For(range).Count, all);
        Assert.Equal(0, still.Slides.Now);

        // The newest candle is still there, half a candle before the middle, and it is where the newest time stands.
        Assert.Equal(0.5f, slid.Slides!.Now);
        Assert.Equal(0.5f, far.Slides!.Now);
        float newest = slid.Moments!.First + slid.Moments.Step * (slid.Moments.Count - 1);
        Assert.InRange(newest - (left + slid.Slides.Width / 2), -slid.Moments.Step, 0);
        Assert.Equal(At(still, all - 1).Lines[0].Text, At(slid, slid.Moments.Count - 1).Lines[0].Text);
        Assert.InRange(slid.Moments.Count, all / 2, all / 2 + 1);
        Assert.DoesNotContain(slid.Boxes, box => (box.Ink == Ink.UpCandle || box.Ink == Ink.DownCandle) && box.X > newest + slid.Moments.Step);
        Assert.Contains(slid.Boxes, box => box.Ink == Ink.MainButton);

        // Back in time it stops at the first candle there is, and the newest price does not stand where it does not belong.
        Drawing back = Draw(-99);
        Assert.Equal(back.Slides!.Least, back.Slides.Now);
        if (range == ChartRange.All) Assert.Equal(0, back.Slides.Least);
        else Assert.True(back.Slides.Least < 0);
        Assert.InRange(back.Moments!.Count, all - 1, all + 1);
        foreach (float by in new[] { -99f, -0.37f, -0.004f, 0.003f, 0.11f, 0.26f, 0.43f, 0.5f })
        foreach ((float width, float text) in new[] { (390f, 13f), (320f, 19f), (900f, 13f) })
        {
            Drawing chart = Draw(by, width, text);
            float edge = chart.Slides!.Width + (simple ? 0 : text) + 0.01f, start = simple ? 0 : text;
            Assert.All(chart.Boxes.Where(box => box.Ink is Ink.BandFill), box => Assert.True(box.X >= start - 0.01f && box.X + box.Width <= edge && box.Width >= 0));
            Assert.All(chart.Lines, line => Assert.True(line.X1 >= start - 0.01f && line.X2 <= edge));
            Assert.All(chart.Boxes, box => Assert.InRange(box.Y, 0, chart.Height));
            Assert.All(chart.Labels, label => Assert.InRange(label.Y, 0, chart.Height));
            for (int i = 0; i < chart.Moments!.Count; i += 7) Assert.InRange(chart.Moments.First + chart.Moments.Step * i, start, edge);
            LabelShape[] times = chart.Labels.Where(label => label.Y > chart.Height - text * 1.1f).ToArray();
            Assert.InRange(times.Length, 1, 3);
        }
    }

    [Fact]
    public void Room_beside_the_newest_price_stays_but_going_back_in_time_is_for_one_chart()
    {
        var slide = new ChartSlide();
        slide.For("a Day").By = 0.5f;
        Assert.Equal(0.5f, slide.For("b Day").By);
        slide.By = -2;
        Assert.Equal(-2, slide.For("b Day").By);
        Assert.Equal(0, slide.For("b Year").By);
    }

    private static Reading At(Drawing chart, int i) => chart.Moments!.At(i);

    [Fact]
    public void An_average_from_before_a_crash_does_not_press_the_candles_flat()
    {
        List<ChartCandle> candles = Enumerable.Range(0, 80).Select(i => i < 40 ? new ChartCandle("x", 400, 405, 395, 400, 10) : new ChartCandle("x", 45, 50, 40, 45, 10)).ToList();
        Drawing simple = ChartBuilder.Simple("A", "past year", candles, 40, 390, 300, 12);
        Drawing full = ChartBuilder.Candles("A", "past year", new ChartStudy(candles, 40, ChartTools.Default), 390, 500, 12);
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
        Drawing chart = ChartBuilder.Candles("Flat", "past day", new ChartStudy(flat, 0, ChartTools.Default), 390, 560, 13);
        Assert.All(chart.Lines, l => Assert.False(float.IsNaN(l.Y1) || float.IsNaN(l.Y2)));
        Assert.Contains("unchanged", chart.Summary);
    }

    [Fact]
    public void Direction_is_shown_by_color_sign_and_words()
    {
        ChartCandle[] candles = { new("a", 10, 12, 9, 11, 1), new("b", 11, 12, 8, 9, 1) };
        Drawing chart = ChartBuilder.Candles("Test", "past day", new ChartStudy(candles, 0, ChartTools.Default), 390, 560, 13);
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
