using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Tycoon.Service;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Xunit;

namespace Tycoon.Tests;

/// <summary>What coins are worth, day and night, and what becomes of the small ones.</summary>
public class CoinTests
{
    private static CoinsSettings Settings => TestPack.Modern.Settings.Coins!;
    private readonly List<CoinNews> _news = new();

    private static CoinEngine New(ulong seed)
    {
        var engine = new CoinEngine(Settings, Rng.ForStream(seed, "coins"));
        engine.Begin(GameDate.Of(2027, 1, 1));
        return engine;
    }

    private void Run(CoinEngine engine, int from, int days)
    {
        for (int day = from; day < from + days; day++)
        {
            GameDate today = GameDate.Of(2027, 1, 1).AddDays(day);
            engine.StepDay(today, _news);
            for (int hour = 0; hour < 24; hour++) engine.Step(today, hour, 60, day * 24 + hour, 0, _news);
            foreach (Coin coin in engine.Coins)
            {
                int by = engine.WantsUnits(coin);
                if (by != 0) engine.ChangeUnits(coin, by);
            }
        }
    }

    private static double OneCoin(CoinEngine engine, Coin coin) => engine.PriceOf(coin) * Math.Pow(10, -coin.UnitPower - 4);

    [Fact]
    public void A_loaded_engine_goes_on_exactly_as_before()
    {
        CoinEngine one = New(5);
        Run(one, 0, 900);
        Assert.Contains(one.Coins, coin => coin.IsSmall);
        var root = new JObject();
        one.Sync(new JsonStateWriter(root));
        var two = new CoinEngine(Settings, Rng.ForStream(1, "coins"));
        two.Sync(new JsonStateReader(JObject.Parse(root.ToString())));
        Run(one, 900, 300);
        Run(two, 900, 300);
        Assert.Equal(one.Coins.Select(one.PriceOf), two.Coins.Select(two.PriceOf));
        Assert.Equal(one.Coins.Select(coin => coin.Settings.Id), two.Coins.Select(coin => coin.Settings.Id));
        Assert.Equal(one.Coins.Count, one.Coins.Select(coin => coin.Settings.Id).Distinct().Count());
        Assert.Equal(one.Coins.Select(coin => (coin.State, coin.Units, coin.Kept, coin.DownUntil)), two.Coins.Select(coin => (coin.State, coin.Units, coin.Kept, coin.DownUntil)));
    }

    [Fact]
    public void Coins_swing_far_day_and_night_and_nobody_earns_for_certain()
    {
        var days = new List<double>();
        var weekends = new List<double>();
        var years = new List<double>();
        for (ulong seed = 1; seed <= 40; seed++)
        {
            CoinEngine engine = New(seed);
            Coin largest = engine.Coins[0];
            double start = OneCoin(engine, largest), before = start;
            for (int day = 0; day < 365 * 3; day++)
            {
                Run(engine, day, 1);
                double now = OneCoin(engine, largest);
                (GameDate.Of(2027, 1, 1).AddDays(day).IsWeekend ? weekends : days).Add(Math.Pow(Math.Log(now / before), 2));
                before = now;
                if (day % 365 != 364) continue;
                years.Add(now / start - 1);
                start = now;
            }
        }
        Assert.InRange(Math.Sqrt(days.Average()), 0.025, 0.042);
        Assert.InRange(Math.Sqrt(weekends.Average()), 0.018, 0.040);
        Assert.InRange(years.Average(), -0.05, 0.40);
        Assert.InRange(years.Count(year => year < 0) / (double)years.Count, 0.35, 0.65);
        Assert.Contains(years, year => year > 1);
        Assert.Contains(years, year => year < -0.5);
    }

    [Fact]
    public void Minutes_and_hours_swing_a_coin_equally_far()
    {
        double Swing(int minutes)
        {
            double sum = 0;
            int count = 0;
            for (ulong seed = 1; seed <= 30; seed++)
            {
                CoinEngine engine = New(seed);
                double start = Math.Log(OneCoin(engine, engine.Coins[3]));
                for (int at = 0; at < 24 * 60 * 5; at += minutes) engine.Step(GameDate.Of(2027, 1, 4).AddDays(at / 1440), at / 60 % 24, minutes, at / 60, 0, _news);
                sum += Math.Pow(Math.Log(OneCoin(engine, engine.Coins[3])) - start, 2);
                count++;
            }
            return Math.Sqrt(sum / count);
        }
        Assert.InRange(Swing(5) / Swing(60), 0.6, 1.6);
    }

    [Fact]
    public void Small_coins_come_and_most_of_them_go()
    {
        int made = 0, dead = 0, emptied = 0, there = 0;
        for (ulong seed = 1; seed <= 8; seed++)
        {
            CoinEngine engine = New(seed);
            there += engine.Coins.Count(coin => coin.IsSmall);
            Run(engine, 0, 365 * 8);
            List<Coin> small = engine.Coins.Skip(Settings.Coins.Count).ToList();
            Assert.True(small.Count(coin => coin.IsSmall && coin.State == CoinState.Trading) <= Settings.MostSmall);
            Assert.All(small.Where(coin => coin.State == CoinState.Trading), coin => Assert.True(engine.WorthOf(coin) > Money.FromUnits(100_000)));
            Assert.All(small.Where(coin => coin.State == CoinState.Dead), coin => Assert.Equal(1, engine.PriceOf(coin)));
            made += small.Count;
            dead += small.Count(coin => coin.State == CoinState.Dead);
        }
        emptied = _news.Count(item => item.Kind == CoinNewsKind.Emptied);
        Assert.True(made > 100, made + " made");
        Assert.InRange(dead / (double)made, 0.6, 0.99);
        Assert.InRange(emptied, 5, made / 2);
        Assert.Contains(_news, item => item.Kind == CoinNewsKind.Down);
        Assert.Contains(_news, item => item.Kind == CoinNewsKind.Halved);
        Assert.Equal(_news.Count(item => item.Kind == CoinNewsKind.Born), made - there);
    }

    [Fact]
    public void Units_split_and_join_without_changing_what_a_coin_costs()
    {
        CoinEngine engine = New(2);
        Coin coin = engine.Coins[4];
        double price = OneCoin(engine, coin);
        Money worth = engine.WorthOf(coin);
        engine.ChangeUnits(coin, 10);
        Assert.Equal(price, OneCoin(engine, coin), 6);
        engine.ChangeUnits(coin, -10);
        engine.ChangeUnits(coin, -10);
        Assert.Equal(price, OneCoin(engine, coin), 6);
        Assert.InRange(engine.WorthOf(coin).Cents / (double)worth.Cents, 0.9999, 1.0001);
    }

    [Fact]
    public void Rate_news_reaches_every_coin()
    {
        CoinEngine engine = New(2);
        long[] before = engine.Coins.Select(engine.PriceOf).ToArray();
        engine.Hear(new[] { new MacroNews(MacroNewsKind.RateDecision, Fix.Ratio(5, 100), Fix.Ratio(4, 100), Fix.Ratio(4, 100)) });
        for (int i = 0; i < before.Length; i++) Assert.InRange(engine.PriceOf(engine.Coins[i]) / (double)before[i], 0.85, 0.95);
    }
}
