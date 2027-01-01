using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Content;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>A finger on a chart reads the date and the value.</summary>
public class ReadingTests
{
    private const float Text = 13;

    private static Reading At(Drawing chart, int index) => chart.Moments!.At(index);
    private static string Dollars(double price) => "$" + price.ToString("N2", CultureInfo.InvariantCulture);

    [Theory]
    [InlineData(ChartRange.Day)]
    [InlineData(ChartRange.Week)]
    [InlineData(ChartRange.TenDays)]
    [InlineData(ChartRange.Month)]
    [InlineData(ChartRange.Quarter)]
    [InlineData(ChartRange.Year)]
    [InlineData(ChartRange.All)]
    public void Every_point_of_a_share_chart_says_the_price_at_the_end_of_that_time(ChartRange range)
    {
        CandleSeries series = SampleMarket.Create(3, GameDate.Of(2040, 1, 1), 365 * 12);
        IReadOnlyList<Candle> candles = series.For(range);
        foreach (Drawing chart in new[] { ChartScreens.Price("Test", series, range, ChartTools.Default, 390, 560, Text), ChartScreens.Everyday("Test", series, range, 390, 260, Text) })
        {
            Assert.Equal(candles.Count, chart.Moments!.Count);
            for (int i = 0; i < candles.Count; i++)
            {
                Reading reading = At(chart, i);
                Assert.Equal(Dollars(candles[i].Close / 10000.0), reading.Lines.Single().Text);
                GameDate last = candles[i].Date;
                if (range >= ChartRange.Year)
                {
                    // The last day of trading in that stretch, which has the same price as the end of it.
                    last = GameDate.FromDayNumber(series.Daily.Where(day => i + 1 == candles.Count || day.Date < candles[i + 1].Date).Select(day => day.Date.DayNumber).DefaultIfEmpty(-1).Max());
                    if (last < series.Daily[0].Date) continue;
                    Assert.Equal(candles[i].Close, series.Daily.Single(day => day.Date == last).Close);
                }
                Assert.StartsWith(last.Words, reading.When);
                if (range <= ChartRange.TenDays) Assert.Matches("^" + last.Words + (range != ChartRange.Week ? ", [0-9]+:[0-5][05] [AP]M$" : ", [0-9]+ [AP]M$"), reading.When);
            }
            double start = candles[0].Open, end = candles[^1].Close;
            Assert.StartsWith((end > start ? "\u25B2 " : "\u25BC ") + (Math.Abs(end / start - 1) * 100).ToString("N1", CultureInfo.InvariantCulture) + "% since " + candles[0].Date.Words, At(chart, candles.Count - 1).Change);
        }
    }

    [Theory]
    [InlineData(390, 260, 13)]
    [InlineData(320, 260, 19)]
    [InlineData(956, 260, 13)]
    [InlineData(404, 300, 13)]
    public void What_a_finger_reads_stays_on_the_screen(float width, float height, float text)
    {
        CandleSeries series = SampleMarket.Create(4, GameDate.Of(2040, 1, 1), 900);
        var days = Enumerable.Range(0, 200).Select(i => new WorthPoint(GameDate.Of(2030, 1, 1).AddDays(i), Money.FromUnits(-30_000 + i * 9_123_456_789L))).ToList();
        ReadableLine worth = ChartScreens.Worth(days, Money.FromUnits(2_000_000_000_000));
        Drawing[] charts =
        {
            ChartScreens.Price("Test", series, ChartRange.Year, ChartTools.Default, width, height, text), ChartScreens.Everyday("Test", series, ChartRange.Day, width, height, text), ChartBuilder.Spark("Line", worth, width, 64, text),
            ChartBuilder.Dollars("Net worth", worth.When, worth, width, height, text),
        };
        foreach (Drawing chart in charts)
        foreach (float room in new[] { 200f, 20f, 0f, -40f })
        foreach (float finger in new[] { -50f, 0f, width * 0.3f, width / 2, width, width + 80 })
        {
            Drawing over = ChartReader.Read(chart, finger, room)!;
            Assert.All(over.Boxes, box => Assert.True(box.X >= -7 && box.X + box.Width <= width + 7 && box.Width > 0 && box.Height > 0));
            Assert.All(over.Labels, label => Assert.InRange(label.X, 0, width));
            Assert.All(over.Labels, label => Assert.InRange(label.Y, chart.Moments!.Header == null ? -room : 0, height));

            // The plate is as wide as its longest words at least.
            BoxShape line = over.Boxes[0];
            float middle = line.X + line.Width / 2;
            Assert.InRange(Math.Abs(middle - Math.Clamp(finger, chart.Moments!.First, chart.Moments.First + chart.Moments.Step * (chart.Moments.Count - 1))), 0, chart.Moments.Step / 2 + 0.01f);
        }
    }

    [Fact]
    public void Net_worth_is_read_in_dollars_from_the_first_day_to_today()
    {
        GameDate first = GameDate.Of(2030, 3, 1);
        var points = new List<WorthPoint> { new(first, Money.FromUnits(-500)), new(first.AddDays(1), Money.FromUnits(2_000)) };
        Drawing line = ChartBuilder.Spark("Line", ChartScreens.Worth(points, Money.FromUnits(1_500)), 300, 64, Text);
        Assert.Equal(("Mar 1, 2030", "-$500", ""), (At(line, 0).When, At(line, 0).Lines[0].Text, At(line, 0).Change));
        Assert.Equal(("Mar 2, 2030", "$2,000", "\u25B2 $2,500 since Mar 1, 2030"), (At(line, 1).When, At(line, 1).Lines[0].Text, At(line, 1).Change));
        Assert.Equal(("Today", "$1,500", "\u25B2 $2,000 since Mar 1, 2030"), (At(line, 2).When, At(line, 2).Lines[0].Text, At(line, 2).Change));
        Assert.Contains("Mar 2, 2030 \u00B7 $2,000", ChartReader.Read(line, 150, 100)!.Labels.Select(label => label.Text));
        Assert.Contains("Mar 1, 2030", ChartReader.Read(line, -20, 100)!.Summary);
        Assert.Contains("Today", ChartReader.Read(line, 999, 100)!.Summary);
        Assert.Null(ChartReader.Read(ChartScreens.Price("Test", new CandleSeries(), ChartRange.All, ChartTools.Default, 390, 560, Text), 10, 0));
    }

    [Fact]
    public async Task Goods_freight_and_homes_are_read_with_the_days_they_had_those_prices()
    {
        var game = new LocalGameService(1, TestPack.Modern);
        GameWorld world = game.World;
        Good good = world.Goods.Goods[3];
        string id = good.Settings.Id, route = (await game.GetFreightAsync()).Routes[0].Id;
        var prices = new Dictionary<string, string>();
        var rates = new Dictionary<string, double>();
        var homes = new Dictionary<string, double> { [world.Today.Words] = 100 };
        for (int day = 0; day < 400; day++)
        {
            while (world.Hour < 5) world.Tick();
            prices[world.Today.Words] = Dollars((double)(good.Days[^1] / (decimal)Good.HistoryScale * good.Settings.Price.Cents / 100));
            rates[world.Today.Words] = (await game.GetRouteAsync(route))!.Weeks[^1];

            // The price at midnight, because investors who buy and sell in the night move it a little before five.
            if (world.Today.Day == 1 && world.Today.Month % 3 == 1) homes[world.Today.Words] = world.Estate.Market.Cities[2].HomePrices[^1] / 100.0;
            if (day < 399) while (world.Hour >= 5) world.Tick();
        }
        GoodView view = (await game.GetGoodAsync(id))!;
        foreach (bool weekly in new[] { false, true })
        {
            IReadOnlyList<double> values = weekly ? view.Weeks : view.Days;
            Drawing chart = ChartScreens.Goods("Test", values, weekly, view.PricedOn, 390, 260, Text);
            for (int i = values.Count - 1, seen = 0; i > 0 && seen < 50; i--, seen++)
                Assert.Equal((prices[At(chart, i).When], i), (Dollars(values[i]), i));
        }
        RouteView freight = (await game.GetRouteAsync(route))!;
        Drawing lines = ChartScreens.Freight(freight.Weeks, freight.PricedOn, 390, 260, Text);
        for (int i = freight.Weeks.Count - 1, seen = 0; i > 0 && seen < 50; i--, seen++) Assert.InRange(rates[At(lines, i).When] - freight.Weeks[i], -0.02, 0.02);
        CityView city = (await game.GetCityAsync(2))!;
        Drawing quarters = ChartScreens.Homes(city.Prices, city.Rents, city.Started, city.Today, 390, 260, Text);
        Assert.True(city.Prices.Count >= 5);
        for (int i = 1; i < city.Prices.Count - 1; i++) Assert.InRange(homes[At(quarters, i).When] - city.Prices[i], -0.02, 0.02);
        Assert.Equal((world.Started.Words, world.Today.Words), (At(quarters, 0).When, At(quarters, city.Prices.Count - 1).When));
        Assert.Equal(2, At(quarters, 1).Lines.Count);
    }
}
