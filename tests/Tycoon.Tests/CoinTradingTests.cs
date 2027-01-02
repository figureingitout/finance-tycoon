using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Coins on the exchange: day and night, on weekends, with large orders, stops and dead coins.</summary>
public class CoinTradingTests
{
    private static GameWorld World(ulong seed = 3, long cash = 50_000_000)
    {
        var world = TestPack.NewWorld(seed, new RunRules { StartingCash = Money.FromUnits(cash), Surprises = false });
        Ok(world, new OpenBrokerage(Money.FromUnits(cash / 2)));
        return world;
    }

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);

    private static void Ok(GameWorld world, Command command)
    {
        CommandResult result = Do(world, command);
        Assert.True(result.Accepted, result.Message);
    }

    private static Coin First(GameWorld world) => world.Coins.Coins[0];
    private static long Held(GameWorld world, Coin coin) => world.Broker.SharesOf(world.PlayerBroker!, coin.Listing);
    private static long Last(GameWorld world, Coin coin) => world.Exchange.Listings[coin.Listing].Last;
    private static void Pass(GameWorld world, int hours) { for (int i = 0; i < hours; i++) world.Tick(); }
    private static void ToSaturday(GameWorld world) { while (!world.Today.IsWeekend) world.Tick(); }

    [Fact]
    public void Coins_trade_every_half_hour_of_a_weekend()
    {
        GameWorld world = World();
        ToSaturday(world);
        GameDate saturday = world.Today;
        Pass(world, 48);
        foreach (Coin coin in world.Coins.Coins.Where(coin => coin.State == CoinState.Trading))
        {
            Listing book = world.Exchange.Listings[coin.Listing];
            Assert.Equal(48, book.Candles.Hourly.Count(candle => candle.Date.IsWeekend && candle.Date >= saturday));
            Assert.Equal(96, book.Candles.Halves.Count(candle => candle.Date.IsWeekend && candle.Date >= saturday));
            Assert.Contains(book.Candles.Daily, candle => candle.Date == saturday);
            Assert.True(book.VolumeToday >= 0);
        }
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    [Fact]
    public void Charts_begin_with_a_past_and_stay_in_order()
    {
        GameWorld world = World();
        Pass(world, 100);
        foreach (Coin coin in world.Coins.Coins)
        {
            CandleSeries candles = world.Exchange.Listings[coin.Listing].Candles;
            foreach (IReadOnlyList<Candle> strip in new[] { candles.Fine, candles.Hourly, candles.Halves, candles.Daily, candles.Weekly })
            {
                for (int i = 1; i < strip.Count; i++) Assert.True((strip[i].Date, strip[i].Hour).CompareTo((strip[i - 1].Date, strip[i - 1].Hour)) > 0);
                Assert.All(strip, candle => Assert.True(candle.Low <= Math.Min(candle.Open, candle.Close) && candle.High >= Math.Max(candle.Open, candle.Close)));
            }
            Assert.InRange(candles.For(ChartRange.TenDays).Count, 100, CandleSeries.DaysAroundTheClock * CandleSeries.HalvesPerDay);
        }
        Assert.Equal(CandleSeries.DailyKept, world.Exchange.Listings[First(world).Listing].Candles.Daily.Count);
    }

    [Fact]
    public void All_units_have_an_owner_and_no_money_appears()
    {
        GameWorld world = World();
        Ok(world, new PlaceOrder("bytenugget", TradeSide.Buy, TradeType.Market, 2_000_000, 0, false));
        for (int day = 0; day < 400; day++)
        {
            Pass(world, 24);
            Assert.Equal(Money.Zero, world.LedgerSum());
        }
        foreach (Coin coin in world.Coins.Coins)
        {
            Listing book = world.Exchange.Listings[coin.Listing];
            Assert.Equal(book.Shares, world.Exchange.CountShares(coin.Listing));
            Assert.Equal(coin.State == CoinState.Dead, book.Shares == 0);
            if (coin.State == CoinState.Trading) Assert.InRange(Last(world, coin) / (double)world.Coins.PriceOf(coin), 0.9, 1.1);
        }
    }

    [Fact]
    public void A_day_brings_about_a_normal_day_of_trading()
    {
        GameWorld world = World();
        Pass(world, 24 * 30);
        foreach (Coin coin in world.Coins.Coins.Where(coin => !coin.IsSmall))
        {
            Listing book = world.Exchange.Listings[coin.Listing];
            double daily = book.Candles.Daily.TakeLast(22).Take(21).Average(candle => (double)candle.Volume);
            Assert.InRange(daily / book.NormalVolume, 0.6, 1.8);
        }
    }

    [Fact]
    public void A_large_order_moves_the_price_and_selling_again_loses_money()
    {
        GameWorld world = World(cash: 4_000_000_000);
        Coin coin = world.Coins.Find("whispernickel")!;
        long before = Last(world, coin);
        Money cash = world.Broker.Cash(world.PlayerBroker!);
        long units = Exchange.Affordable(Money.FromUnits(300_000_000), before);
        Ok(world, new PlaceOrder("whispernickel", TradeSide.Buy, TradeType.Market, units, 0, false));
        Assert.True(Last(world, coin) > before * 102 / 100, "The price moved from " + before + " to " + Last(world, coin));
        Assert.True(Held(world, coin) > 0);
        Ok(world, new PlaceOrder("whispernickel", TradeSide.Sell, TradeType.Market, Held(world, coin), 0, false));
        Assert.True(world.Broker.Cash(world.PlayerBroker!) < cash);
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    [Fact]
    public void A_stop_wakes_on_a_sunday_night_and_the_gain_is_taxed()
    {
        GameWorld world = World();
        Coin coin = world.Coins.Find("wobblegoose")!;
        Ok(world, new PlaceOrder("wobblegoose", TradeSide.Buy, TradeType.Market, 10_000, 0, false));
        ToSaturday(world);
        long last = Last(world, coin);
        Ok(world, new PlaceOrder("wobblegoose", TradeSide.Sell, TradeType.Exit, 10_000, 0, true, 0, last * 995 / 1000, last * 1005 / 1000));
        for (int hours = 0; Held(world, coin) > 0; hours++)
        {
            Assert.True(world.Today.IsWeekend, "Nothing woke the order all weekend.");
            world.Tick();
        }
        TradeRecord sale = world.PlayerBroker!.History.Last();
        Assert.True(sale.Date.IsWeekend);
        Assert.Equal(sale.Gain, world.Taxes.FileOf(world.Player).Year.ShortGains);
    }

    [Fact]
    public void Orders_for_today_end_at_midnight()
    {
        GameWorld world = World();
        long low = Last(world, First(world)) / 2;
        Ok(world, new PlaceOrder("bytenugget", TradeSide.Buy, TradeType.Limit, 100, low, false));
        Ok(world, new PlaceOrder("bytenugget", TradeSide.Buy, TradeType.Limit, 100, low + 1, true));
        while (world.Hour != 23) world.Tick();
        Assert.Equal(2, world.PlayerBroker!.Orders.Count);
        world.Tick();
        Assert.Equal(low + 1, Assert.Single(world.PlayerBroker!.Orders).Limit);
    }

    [Fact]
    public void Watching_a_coin_trades_it_minute_by_minute_even_at_night()
    {
        GameWorld world = World();
        ToSaturday(world);
        Pass(world, 3);
        Coin coin = First(world);
        world.PassMinutes(17);
        Ok(world, new WatchMarket(coin.Listing));
        var prices = new HashSet<long>();
        for (int minute = 0; minute < 180; minute++)
        {
            world.PassMinutes(1);
            prices.Add(Last(world, coin));
        }
        Assert.True(prices.Count > 60, prices.Count + " different prices");
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    [Fact]
    public void A_loaded_game_goes_on_exactly_as_the_saved_one()
    {
        GameWorld world = World();
        Ok(world, new PlaceOrder("vaporloom", TradeSide.Buy, TradeType.Market, 500, 0, false));
        Pass(world, 24 * 40 + 5);
        Ok(world, new WatchMarket(First(world).Listing));
        world.PassMinutes(37);
        GameWorld copy = SaveFile.Create(new SaveHeader { EraId = TestPack.Modern.Id }, world, new RunRecord(), false).Restore(TestPack.Modern);
        Assert.Equal(world.StateHash(), copy.StateHash());
        for (int i = 0; i < 24 * 20; i++)
        {
            world.PassMinutes(60);
            copy.PassMinutes(60);
        }
        Assert.Equal(world.StateHash(), copy.StateHash());
    }

    [Fact]
    public void Units_split_and_join_without_changing_what_anyone_has()
    {
        GameWorld world = World(seed: 5, cash: 400_000_000);
        foreach (string id in new[] { "zipplebolt", "wobblegoose", "wirewiggle", "plugwhistle" }) Ok(world, new PlaceOrder(id, TradeSide.Buy, TradeType.Market, 40_000, 0, false));
        Dictionary<string, int> powers = world.Coins.Coins.Where(coin => !coin.IsSmall).ToDictionary(coin => coin.Settings.Id, coin => coin.UnitPower);
        int changes = 0;
        for (int day = 0; day < 365 * 6; day++)
        {
            var before = powers.Keys.ToDictionary(id => id, id => (Power: world.Coins.Find(id)!.UnitPower, Held: Held(world, world.Coins.Find(id)!)));
            while (world.Hour != 11) world.Tick();
            world.Tick();
            foreach (string id in powers.Keys)
            {
                Coin coin = world.Coins.Find(id)!;
                int moved = coin.UnitPower - before[id].Power;
                if (moved == 0) continue;
                changes++;
                Assert.Equal(moved < 0 ? before[id].Held * 10 : before[id].Held / 10, Held(world, coin));
                Assert.Equal(Held(world, coin), world.PlayerBroker!.Lots.Where(lot => lot.Listing == coin.Listing).Sum(lot => lot.Shares));
                Assert.InRange(Last(world, coin), CoinEngine.CheapUnit / 2, CoinEngine.DearUnit * 2);
            }
        }
        Assert.True(changes > 0, "No unit changed in six years.");
        Assert.Equal(Money.Zero, world.LedgerSum());
    }
}
