using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Nice places next to run-down ones, and ranches.</summary>
public class MixTests
{
    private static readonly WorldSettings Settings = TestPack.Modern.Settings.WithoutMarket();
    private static readonly MapSettings Map = Settings.Map!;
    private static long _number;

    private static GameWorld World(ulong seed = 1) => new(seed, Settings, new RunRules { StartingCash = Money.FromUnits(500_000_000), Surprises = false });

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, Interlocked.Increment(ref _number), command);

    private static IEnumerable<TownView> Towns(GameWorld world) => Enumerable.Range(0, Map.Neighborhoods.Count).Select(n => EstateReader.Town(world, n)!);

    private static Fix Level(TownView town) => Map.LevelOf(Map.Neighborhoods[town.Quote.Index], 0);

    private static double Part<T>(IEnumerable<T> all, System.Func<T, bool> which) => (double)all.Count(which) / all.Count();

    private static List<LotQuote> Built(IEnumerable<TownView> towns) => towns.SelectMany(town => town.Lots).Where(lot => lot.Building.Length > 0).ToList();

    [Fact]
    public void Every_neighborhood_mixes_good_and_worn_buildings_and_cheap_ones_have_more_of_them()
    {
        List<TownView> towns = Towns(World()).ToList();
        double cheap = Part(Built(towns.Where(town => Level(town) < Fix.Ratio(8, 10))), lot => lot.Worn), usual = Part(Built(towns.Where(town => Level(town) >= Fix.Ratio(8, 10) && Level(town) < Fix.Ratio(16, 10))), lot => lot.Worn),
            dear = Part(Built(towns.Where(town => Level(town) >= Fix.FromInt(2))), lot => lot.Worn);
        Assert.InRange(cheap, 0.33, 0.55);
        Assert.InRange(usual, 0.18, cheap - 0.05);
        Assert.InRange(dear, 0.02, usual - 0.05);
        Assert.All(towns, town => Assert.InRange(Part(town.Lots, lot => lot.Building.Length > 0 && !lot.Worn), 0.25, 1));
        Assert.InRange(Part(towns, town => town.Quote.IsPoor), 0.15, 0.40);
    }

    [Fact]
    public void Fancy_streets_are_for_places_where_homes_are_dear()
    {
        for (ulong seed = 1; seed < 4; seed++)
        {
            var lots = new LotMaker(Map, seed, 2027);
            double Fancy(System.Func<Fix, bool> where) => Part(Enumerable.Range(0, Map.Neighborhoods.Count).Where(n => !Map.Characters[Map.Neighborhoods[n].Character].IsCountry && where(Map.LevelOf(Map.Neighborhoods[n], 0))).SelectMany(n => lots.In(n)).Where(lot => lot.IsGrand && Map.Buildings.Exists(kind => kind.IsGrand && kind.Size == lot.Size)), lot => Map.Buildings[lot.Planned].IsGrand);
            Assert.InRange(Fancy(level => level < Fix.Ratio(8, 10)), 0.20, 0.50);
            Assert.Equal(1, Fancy(level => level >= Fix.Ratio(21, 10)));
        }
    }

    [Fact]
    public void A_worn_building_looks_good_again_after_repairs()
    {
        GameWorld world = World();
        LotQuote worn = Towns(world).SelectMany(town => town.Lots).First(lot => lot.Worn && lot.Building == "house" && lot.ForSale && !lot.HasAuction);
        Assert.StartsWith("house_worn-", CityMap.PictureOf(worn));
        Assert.Equal(CommandCode.Accepted, Do(world, new BuyLot(worn.Number, worn.Asking, Money.Zero, 0, false)).Code);
        CommandResult result = Do(world, new RepairLot(worn.Number));
        Assert.True(result.Code == CommandCode.Accepted, result.Message);
        for (int tick = 0; tick < 400 * GameClock.TicksPerDay && world.Estate.Find(worn.Number)!.Repairing; tick++) world.Tick();
        LotQuote now = EstateReader.Town(world, LotMaker.PlaceOf(worn.Number))!.Lots.First(lot => lot.Number == worn.Number);
        Assert.False(now.Worn);
        Assert.StartsWith("house-", CityMap.PictureOf(now));
    }

    [Fact]
    public void Ranches_can_be_found_bought_lived_in_and_built()
    {
        GameWorld world = World(2);
        List<LotQuote> all = EstateReader.Grand(world).Where(lot => lot.IsCountry).ToList();
        foreach (string kind in new[] { "ranch", "ranch_house" })
        {
            LotQuote lot = all.First(item => item.Building == kind && item.ForSale && !item.HasAuction);
            Assert.InRange(lot.Asking.Cents / 100, 150_000, 8_000_000);
            CommandResult bought = Do(world, new BuyLot(lot.Number, lot.Asking, Money.Zero, 0, kind == "ranch"));
            Assert.True(bought.Code == CommandCode.Accepted, bought.Message);
            Assert.InRange(world.ComfortOf(world.Estate.Find(lot.Number)!).Raw, Fix.FromInt(10).Raw, Fix.FromInt(40).Raw);
        }
        LotQuote land = all.First(item => item.Building.Length == 0 && item.ForSale && !item.HasAuction);
        Assert.Equal(CommandCode.Accepted, Do(world, new BuyLot(land.Number, land.Asking, Money.Zero, 0, false)).Code);
        CommandResult built = Do(world, new OrderBuilding(land.Number, Map.FindBuilding(land.Size == 4 ? "ranch" : "ranch_house")));
        Assert.True(built.Code == CommandCode.Accepted, built.Message);
    }

    [Fact]
    public void Every_building_has_a_good_and_a_worn_picture_of_the_same_size()
    {
        foreach (string kind in Map.Buildings.Select(kind => kind.Id).Concat(new[] { "street", "park" }))
        {
            for (int number = 0; number < 12; number++)
            {
                string good = CitySprites.Pick(kind, number), worn = CitySprites.Pick(kind, number, worn: true);
                Assert.Equal(good.Replace("-", "_worn-"), worn);
                CitySprite a = CitySprites.Of(good), b = CitySprites.Of(worn);
                Assert.Equal((a.Width, a.Height, a.X, a.Y), (b.Width, b.Height, b.X, b.Y));
            }
        }
        Assert.DoesNotContain("worn", CitySprites.Pick("house", 1, true, worn: true));
    }
}
