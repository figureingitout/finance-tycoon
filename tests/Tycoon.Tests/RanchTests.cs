using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>The ranch country outside the cities, and the animals on it.</summary>
public class RanchTests
{
    private static readonly WorldSettings Settings = TestPack.Modern.Settings.WithoutMarket();
    private static readonly MapSettings Map = Settings.Map!;
    private static long _number;

    private static GameWorld World(long cash = 2_000_000_000, ulong seed = 1) => new(seed, Settings, new RunRules { StartingCash = Money.FromUnits(cash), Surprises = false });
    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, Interlocked.Increment(ref _number), command);
    private static void Ok(CommandResult result) => Assert.True(result.Code == CommandCode.Accepted, result.Message);
    private static void Days(GameWorld world, int days) { for (int i = 0; i < days * 24; i++) world.Tick(); }
    private static IEnumerable<Lot> Ranches(Estate estate) => Enumerable.Range(Map.HomeNeighborhoods, Map.HomeCities).SelectMany(n => estate.Lots.In(n));
    private static LivestockKind Kind(string id) => Map.Country!.Livestock[Map.Country.Find(id)];

    /// <summary>A ranch with room for a real herd. Owners who do not want to sell do so for more.</summary>
    private static Holding Buy(GameWorld world, int leastRoom = 50, Func<Lot, bool>? which = null)
    {
        Lot lot = Ranches(world.Estate).First(lot => world.Estate.RoomFor(lot) >= Fix.FromInt(leastRoom) && world.Estate.ListingOf(world.Estate.Of(lot)).ForSale && (which == null || which(lot)));
        Ok(Do(world, new BuyLot(lot.Number, world.Estate.ListingOf(world.Estate.Of(lot)).Asking, Money.Zero, 0, false)));
        return world.Estate.Find(lot.Number)!;
    }

    [Fact]
    public void Every_city_has_ten_ranches_that_fill_their_square()
    {
        Estate estate = World().Estate;
        for (int city = 0; city < Map.HomeCities; city++)
        {
            int n = Map.RangeOf(city);
            Assert.True(n >= Map.HomeNeighborhoods && n < Map.FirstAbroad && Map.Neighborhoods[n].City == city);
            IReadOnlyList<Lot> lots = estate.Lots.In(n);
            Assert.Equal(10, lots.Count);
            var taken = new HashSet<(int, int)>();
            foreach (Lot lot in lots)
            {
                Assert.InRange(lot.Acres, 30, 200_000);
                for (int y = 0; y < lot.Deep; y++) for (int x = 0; x < lot.Wide; x++) Assert.True(taken.Add((lot.Block / LotMaker.Fields + y, lot.Block % LotMaker.Fields + x)));
                Assert.Equal(lot.Number, estate.Lots.Find(lot.Number)!.Number);
                Assert.Equal(lot.Address, estate.Lots.Find(lot.Number)!.Address);
            }
            Assert.Equal(LotMaker.Fields * LotMaker.Fields, taken.Count);
        }
        Assert.Equal(Ranches(estate).Count(), Ranches(estate).Select(lot => lot.Number).Distinct().Count());
    }

    [Fact]
    public void Land_costs_what_it_does_in_its_state()
    {
        Estate estate = World().Estate;
        foreach (Lot lot in Ranches(estate))
        {
            StateLand land = Map.LandOf(Map.Neighborhoods[lot.Neighborhood].City);
            Assert.InRange((double)estate.AcrePrice(lot).Cents / land.Acre.Cents, 0.5, 3.2);
            Assert.True(estate.ValueOf(estate.Of(lot)) >= estate.AcrePrice(lot) * Fix.FromInt(lot.Acres) * Fix.Ratio(99, 100));
        }
        double middle = Ranches(estate).Select(lot => (double)estate.AcrePrice(lot).Cents / Map.LandOf(Map.Neighborhoods[lot.Neighborhood].City).Acre.Cents).Order().ElementAt(300);
        Assert.InRange(middle, 0.85, 1.5);
    }

    /// <summary>A ranch is for sale outside most cities, so that nobody has to wait for one.</summary>
    [Fact]
    public void About_two_ranches_of_a_city_are_for_sale()
    {
        GameWorld world = World();
        int signs = 0, cities = 0;
        for (int month = 0; month < 6; month++, Days(world, 30))
        {
            for (int city = 0; city < Map.HomeCities; city++)
            {
                int here = world.Estate.Lots.In(Map.RangeOf(city)).Count(lot => world.Estate.ListingOf(world.Estate.Of(lot)).ForSale);
                signs += here;
                if (here > 0) cities++;
            }
        }
        Assert.InRange(signs / 360.0, 1.7, 2.8);
        Assert.InRange(cities / 360.0, 0.75, 1);
    }

    [Fact]
    public void Animals_need_land_money_and_an_owner()
    {
        GameWorld world = World();
        Holding ranch = Buy(world);
        Assert.NotEqual(CommandCode.Accepted, Do(world, new BuyAnimals(ranch.Lot, "dragons", 1)).Code);
        Assert.NotEqual(CommandCode.Accepted, Do(world, new BuyAnimals(ranch.Lot, "cattle", 0)).Code);
        Assert.NotEqual(CommandCode.Accepted, Do(world, new BuyAnimals(ranch.Lot, "cattle", world.RoomLeft(ranch, Kind("cattle")) + 1)).Code);
        Assert.NotEqual(CommandCode.Accepted, Do(world, new SellAnimals(ranch.Lot, "cattle", 1)).Code);
        Lot other = Ranches(world.Estate).First(lot => world.Estate.Of(lot).Owner == null);
        Assert.NotEqual(CommandCode.Accepted, Do(world, new BuyAnimals(other.Number, "cattle", 1)).Code);

        // A lot in town has no grazing.
        Holding house = Enumerable.Range(0, Map.HomeNeighborhoods).SelectMany(n => world.Estate.Lots.In(n)).Select(world.Estate.Of).First(lot => lot.Building == Map.FindBuilding("house") && world.Estate.ListingOf(lot).ForSale);
        Ok(Do(world, new BuyLot(house.Lot, world.Estate.ListingOf(house).Asking, Money.Zero, 0, false)));
        Assert.NotEqual(CommandCode.Accepted, Do(world, new BuyAnimals(house.Lot, "goats", 1)).Code);

        Money before = world.GetAccount(world.PlayerCash).Balance, worth = world.NetWorthOf(world.PlayerPerson), cost = world.CostOfAnimals(Kind("cattle"), 40);
        Ok(Do(world, new BuyAnimals(ranch.Lot, "cattle", 40)));
        Assert.Equal(before - cost, world.GetAccount(world.PlayerCash).Balance);
        Assert.Equal(worth - cost + world.AnimalsWorth(ranch), world.NetWorthOf(world.PlayerPerson));
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    [Fact]
    public void Young_ones_are_born_in_spring_and_sold_in_fall()
    {
        GameWorld world = World();
        Holding ranch = Buy(world, 120);
        Ok(Do(world, new BuyAnimals(ranch.Lot, "cattle", 50)));
        Ok(Do(world, new BuyAnimals(ranch.Lot, "sheep", 100)));
        Ok(Do(world, new SetHerd(ranch.Lot, "sheep", true)));
        while (world.Today.Month != 4) Days(world, 1);
        Herd cattle = ranch.Herds.Single(herd => herd.Kind == "cattle"), sheep = ranch.Herds.Single(herd => herd.Kind == "sheep");
        Assert.InRange(cattle.Young, 28, 50);
        Assert.InRange(sheep.Young, 80, 145);
        int lambs = sheep.Young;
        Money spring = world.AnimalsWorth(ranch);
        Days(world, 120);
        Assert.Equal(lambs, sheep.Young);
        while (world.Today.Month != 10) Days(world, 1);
        Assert.True(cattle.Young == 0 && sheep.Young == 0 && cattle.Grown == 50);
        Assert.Equal(100 + (lambs + 1) / 2, sheep.Grown);
        Assert.True(ranch.HerdEarned > Money.Zero && ranch.HerdCosts > Money.Zero && spring > Money.Zero);
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    /// <summary>A herd that its land feeds earns something in most years, but it is a slow business, as in real life.</summary>
    [Fact]
    public void A_herd_earns_a_little_and_hay_eats_the_profit()
    {
        var parts = new List<double>();
        for (ulong seed = 1; seed <= 6; seed++)
        {
            GameWorld world = World(seed: seed);
            Holding ranch = Buy(world, 100);
            int fits = (int)(world.Estate.RoomFor(world.Estate.GroundOf(ranch)).Raw / Fix.Scale);
            Ok(Do(world, new BuyAnimals(ranch.Lot, "cattle", fits)));
            Assert.Equal(Money.Zero, world.MonthlyHay(ranch));
            Money land = world.Estate.ValueOf(ranch), herd = world.AnimalsWorth(ranch);
            Days(world, 3 * 365);
            parts.Add((double)(ranch.HerdEarned - ranch.HerdCosts).Cents / 3 / (land + herd).Cents);
            Money care = world.MonthlyCare(ranch);
            Ok(Do(world, new BuyAnimals(ranch.Lot, "cattle", 10)));
            Assert.True(world.MonthlyHay(ranch) > Money.Zero && world.MonthlyCare(ranch) > care);
        }
        Assert.InRange(parts.Average(), 0.005, 0.07);
        Assert.All(parts, part => Assert.InRange(part, -0.03, 0.12));
    }

    /// <summary>Nobody gets rich by buying before the births and selling right after, or by trading back and forth.</summary>
    [Fact]
    public void Quick_trades_with_animals_lose_money()
    {
        foreach (LivestockKind kind in Map.Country!.Livestock)
        {
            GameWorld world = World();
            Holding ranch = Buy(world, 60);
            int count = (int)((Fix.FromInt(50) / kind.Room).Raw / Fix.Scale);
            Money cash = world.GetAccount(world.PlayerCash).Balance;
            Money trade = world.SaleOfAnimals(kind, count) - world.CostOfAnimals(kind, count);
            Assert.True(trade < Money.Zero);
            while (!(world.Today.Month == 3 && world.Today.Day == 31)) Days(world, 1);
            Money spent = world.CostOfAnimals(kind, count);
            Ok(Do(world, new BuyAnimals(ranch.Lot, kind.Id, count)));
            Days(world, 1);
            Assert.Equal(4, world.Today.Month);
            Assert.True(world.AnimalsWorth(ranch) < spent, kind.Id + " bought for " + spent + " are worth " + world.AnimalsWorth(ranch) + " after the births");
            Money worth = world.AnimalsWorth(ranch), before = world.GetAccount(world.PlayerCash).Balance;
            Ok(Do(world, new SellAnimals(ranch.Lot, kind.Id, count)));
            Assert.Equal(before + worth, world.GetAccount(world.PlayerCash).Balance);
            Assert.Empty(ranch.Herds);
        }
    }

    [Fact]
    public void Animals_go_to_market_when_the_land_is_sold()
    {
        GameWorld world = World();
        Holding ranch = Buy(world);
        Ok(Do(world, new BuyAnimals(ranch.Lot, "bison", 20)));
        Money herd = world.AnimalsWorth(ranch), net = world.NetWorthOf(world.PlayerPerson);
        Assert.True(herd > Money.Zero && net > Money.Zero);
        Ok(Do(world, new SellLot(ranch.Lot, Estate.Rounded(world.Estate.ValueOf(ranch) * Fix.Ratio(85, 100)))));
        for (int i = 0; i < 400 && world.Estate.Find(ranch.Lot)?.Owner == world.Player; i++) Days(world, 1);
        Assert.NotEqual(world.Player, world.Estate.Of(world.Estate.Lots.Find(ranch.Lot)!).Owner);
        Assert.Empty(world.Estate.Of(world.Estate.Lots.Find(ranch.Lot)!).Herds);
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    [Fact]
    public void Herds_survive_a_save()
    {
        GameWorld world = World();
        Holding ranch = Buy(world);
        Ok(Do(world, new BuyAnimals(ranch.Lot, "cattle", 20)));
        Ok(Do(world, new BuyAnimals(ranch.Lot, "goats", 30)));
        Ok(Do(world, new SetHerd(ranch.Lot, "goats", true)));
        Days(world, 130);
        var root = new Newtonsoft.Json.Linq.JObject();
        world.Sync(new JsonStateWriter(root));
        GameWorld loaded = GameWorld.Load(world.Seed, Settings, world.Rules, new JsonStateReader(root), world.Log);
        Assert.Equal(world.StateHash(), loaded.StateHash());
        Assert.Equal(2, loaded.Estate.Find(ranch.Lot)!.Herds.Count);
        Days(world, 200);
        Days(loaded, 200);
        Assert.Equal(world.StateHash(), loaded.StateHash());
    }

    /// <summary>The map of the ranches, with the animals on it at any moment.</summary>
    [Fact]
    public void Animals_roam_within_their_own_fences()
    {
        GameWorld world = World();
        Holding ranch = Buy(world);
        Ok(Do(world, new BuyAnimals(ranch.Lot, "cattle", 30)));
        int n = world.Estate.GroundOf(ranch).Neighborhood;
        TownView town = EstateReader.Town(world, n)!;
        MapScene scene = RangeMap.Country(town, Sky.Plain, -1, -1, false, lot => PageButton.Do("Look", lot.Number.ToString(), () => ""));
        MapMovers movers = Assert.IsAssignableFrom<MapMovers>(scene.Movers);
        var first = new List<MapMover>();
        movers.At(0, first);
        Assert.NotEmpty(first);
        int moved = 0;
        for (int second = 1; second < 4_000; second += 37)
        {
            var now = new List<MapMover>();
            movers.At(second + 0.4, now);
            Assert.Equal(first.Count, now.Count);
            Assert.All(now, mover =>
            {
                Assert.InRange(mover.X, -mover.Width, scene.Width);
                Assert.InRange(mover.Y, -mover.Height, scene.Height);
                Assert.InRange(mover.Column, 0, movers.Columns - 1);
                Assert.InRange(mover.Row, 0, movers.Rows - 1);
                Assert.StartsWith("animals/", mover.Sheet, StringComparison.Ordinal);
            });

            // The same moment always looks the same, and nobody jumps.
            var again = new List<MapMover>();
            movers.At(second + 0.4, again);
            Assert.Equal(now, again);
            var next = new List<MapMover>();
            movers.At(second + 0.4 + 1 / 30.0, next);
            foreach (MapMover mover in now) if (next.Exists(item => item.Sheet == mover.Sheet && Math.Abs(item.X - mover.X) < 1.5f && Math.Abs(item.Y - mover.Y) < 1.5f)) moved++;
        }
        Assert.Equal(first.Count * 109, moved);
    }
}
