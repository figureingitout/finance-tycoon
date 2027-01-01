using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Tycoon.Charts;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>The beaches and the lots along them.</summary>
public class ShoreTests
{
    private static readonly WorldSettings Settings = TestPack.Modern.Settings.WithoutMarket();
    private static readonly MapSettings Map = Settings.Map!;
    private static long _number;

    private static GameWorld World(long cash = 5_000_000_000, ulong seed = 1) =>
        new(seed, Settings, new RunRules { StartingCash = Money.FromUnits(cash), Surprises = false });

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, Interlocked.Increment(ref _number), command);

    private static IEnumerable<Lot> Shore(LotMaker lots) => Enumerable.Range(0, Map.Neighborhoods.Count).SelectMany(n => lots.In(n)).Where(lot => lot.IsShore);

    private static bool IsFree(GameWorld world, Lot lot) =>
        world.Estate.Of(lot).Owner == null && world.Estate.AuctionOf(lot.Number) == null && world.Estate.LeasebackOf(lot.Number) == null && !world.IsWorkedOn(lot.Number);

    private static Holding Buy(GameWorld world, Lot lot, bool live = false)
    {
        CommandResult result = Do(world, new BuyLot(lot.Number, world.Estate.ListingOf(world.Estate.Of(lot)).Asking, Money.Zero, 0, live));
        Assert.True(result.Code == CommandCode.Accepted, result.Message);
        return world.Estate.Find(lot.Number)!;
    }

    [Fact]
    public void Only_neighborhoods_at_the_open_sea_have_a_beach()
    {
        string[] coast = { "New York", "Miami", "Los Angeles", "Honolulu", "San Diego", "San Francisco", "Virginia Beach", "Charleston", "Portland", "The Hamptons" };
        List<Neighborhood> beaches = Map.Neighborhoods.Where(place => place.Shore >= 0).ToList();
        Assert.Equal(11, beaches.Count);
        Assert.Equal(coast.Length, beaches.Select(place => place.City).Distinct().Count());
        Assert.All(beaches, place => Assert.Contains(coast, name => Map.Cities[place.City].Name.Contains(name.Replace("The ", ""))));
        for (int n = 0; n < Map.Neighborhoods.Count; n++) Assert.Equal(Map.Neighborhoods[n].Shore >= 0, new LotMaker(Map, 1, 2027).In(n).Any(lot => lot.IsShore));
    }

    [Fact]
    public void The_row_along_the_beach_is_full_and_has_its_own_addresses()
    {
        for (ulong seed = 1; seed < 6; seed++)
        {
            var lots = new LotMaker(Map, seed, 2027);
            var kinds = new HashSet<int>();
            for (int n = 0; n < Map.Neighborhoods.Count; n++)
            {
                if (Map.Neighborhoods[n].Shore < 0) continue;
                List<int> mix = Map.Shores[Map.Neighborhoods[n].Shore].Mix;
                List<Lot> row = lots.In(n).Where(lot => lot.IsShore).ToList();
                Assert.Equal(LotMaker.Side * 4, row.Sum(lot => lot.Size));
                Assert.Equal(LotMaker.Side, row.Select(lot => lot.Block).Distinct().Count());
                Assert.Equal(lots.In(n).Count, lots.In(n).Select(lot => lot.Address).Distinct().Count());
                Assert.Equal(lots.In(n).Count, lots.In(n).Select(lot => lot.Number).Distinct().Count());
                foreach (Lot lot in row)
                {
                    Assert.True(lot.Number / LotMaker.NumbersPerPlace == n && lots.Find(lot.Number)!.Address == lot.Address);
                    Assert.True(lot.Planned >= 0 && mix[lot.Planned] > 0 && !Map.Buildings[lot.Planned].IsCountry, lot.Address);
                    Assert.True(Map.Cities[Map.Neighborhoods[n].City].Size >= Map.Buildings[lot.Planned].LeastCity);
                    Assert.True(lot.Condition >= Fix.Ratio(55, 100));
                    kinds.Add(lot.Building);
                }
                Assert.Contains(row, lot => lot.IsOceanfront);
            }
            Assert.True(kinds.Contains(Map.FindBuilding("beach_cottage")) && kinds.Contains(Map.FindBuilding("beach_shop")) && kinds.Contains(-1) && kinds.Count >= 9);

            // Nowhere else.
            Assert.DoesNotContain(Enumerable.Range(0, Map.Neighborhoods.Count).SelectMany(n => lots.In(n)), lot => !lot.IsShore && lot.Planned >= 0 && Map.Buildings[lot.Planned].IsBeach);
        }
    }

    [Fact]
    public void The_same_building_is_worth_more_at_the_sea_and_costs_more_to_insure()
    {
        Estate estate = World().Estate;
        foreach (bool onSand in new[] { true, false })
        {
            SeaView sea = onSand ? Map.Oceanfront : Map.NearOcean;
            Lot there = Shore(estate.Lots).First(lot => lot.IsOceanfront == onSand && lot.Building == Map.FindBuilding("beach_cottage"));
            Lot inland = estate.Lots.In(there.Neighborhood).First(lot => !lot.IsShore && !lot.IsGrand && lot.Building >= 0);
            Holding cottage = estate.Of(there), same = estate.Of(inland);
            (same.Building, same.Area, same.Quality, same.Condition, same.Style) = (cottage.Building, cottage.Area, cottage.Quality, cottage.Condition, cottage.Style);
            double Part(Money a, Money b) => (double)a.Cents / b.Cents;
            Assert.Equal((double)sea.Price.ToDecimal(), Part(estate.RoughValueOf(cottage), estate.RoughValueOf(same)), 2); // without the land, which may be worth more inland than a cottage on it
            Assert.Equal((double)sea.Rent.ToDecimal(), Part(estate.FullRent(cottage), estate.FullRent(same)), 2);
            Assert.Equal(estate.InsuranceOn(inland.Number) * sea.Insurance, estate.InsuranceOn(there.Number));
            Assert.True(estate.MonthlyKeep(cottage) < estate.FullRent(cottage));
        }
        Assert.True(Map.Oceanfront.Price > Map.NearOcean.Price && Map.NearOcean.Price > Fix.One);
    }

    [Fact]
    public void Land_on_the_sand_costs_more_than_land_one_lot_back_with_the_same_plan()
    {
        Estate estate = World().Estate;
        int pairs = 0;
        foreach (IGrouping<(int, int), Lot> same in Shore(estate.Lots).GroupBy(lot => (lot.Neighborhood, lot.Planned)))
        {
            Assert.All(same, lot => Assert.True(estate.LandValue(lot) > Money.Zero, lot.Address));
            foreach (Lot front in same.Where(lot => lot.IsOceanfront))
            {
                foreach (Lot back in same.Where(lot => !lot.IsOceanfront && lot.Size == front.Size))
                {
                    Assert.True(estate.LandValue(front) * Fix.Ratio(7, 10) >= estate.LandValue(back), front.Address);
                    pairs++;
                }
            }
        }
        Assert.True(pairs > 50);
    }

    [Fact]
    public void A_lot_at_the_beach_keeps_its_plan_and_beach_houses_stay_there()
    {
        Estate estate = World().Estate;
        for (int n = 0; n < Map.Neighborhoods.Count; n++)
        {
            foreach (Lot lot in estate.Lots.In(n))
            {
                for (int kind = 0; kind < Map.Buildings.Count; kind++)
                {
                    if (!estate.MayBuild(lot, kind)) continue;
                    if (!lot.IsShore) Assert.False(Map.Buildings[kind].IsBeach);
                    else Assert.True(Map.Shores[Map.Neighborhoods[n].Shore].Mix[kind] > 0 && Map.Buildings[kind].Use == Map.Buildings[lot.Planned].Use);
                }
                if (lot.IsShore) Assert.True(estate.MayBuild(lot, lot.Planned), lot.Address);
            }
        }
    }

    [Fact]
    public void Somebody_can_buy_land_at_the_beach_and_build_a_cottage()
    {
        GameWorld world = World();
        Lot ground = Shore(world.Estate.Lots).First(lot => lot.Building < 0 && lot.Planned == Map.FindBuilding("beach_cottage") && IsFree(world, lot));
        Buy(world, ground);
        Assert.NotEqual(CommandCode.Accepted, Do(world, new OrderBuilding(ground.Number, Map.FindBuilding("skyscraper"))).Code);
        CommandResult result = Do(world, new OrderBuilding(ground.Number, Map.FindBuilding("beach_cottage")));
        Assert.True(result.Code == CommandCode.Accepted, result.Message);
    }

    [Fact]
    public void Living_at_the_sea_is_more_comfortable()
    {
        GameWorld world = World();
        Lot cottage = Shore(world.Estate.Lots).First(lot => lot.IsOceanfront && lot.Building == Map.FindBuilding("beach_cottage") && IsFree(world, lot));
        Holding home = Buy(world, cottage, true);
        home.Condition = Fix.One;
        Fix there = world.ComfortOf(home);
        Lot inland = world.Estate.Lots.In(cottage.Neighborhood).First(lot => !lot.IsShore && !lot.IsGrand && lot.Building >= 0);
        Holding same = world.Estate.Of(inland);
        (same.Building, same.Area, same.Quality, same.Condition) = (home.Building, home.Area, home.Quality, home.Condition);
        Assert.Equal(Fix.FromInt(Map.Oceanfront.Comfort), there - world.ComfortOf(same));
    }

    [Fact]
    public void The_page_lists_only_what_can_be_bought_with_the_cheapest_first()
    {
        GameWorld world = World();
        IReadOnlyList<LotQuote> all = EstateReader.Shore(world);
        Assert.InRange(all.Count, 8, 150);
        Assert.All(all, lot => Assert.True(lot.IsShore && !lot.IsGrand && !lot.Mine && (lot.ForSale || lot.HasAuction || lot.Leaseback.Length > 0)));
        List<Money> prices = all.Select(lot => lot.HasAuction ? lot.AuctionStart : lot.Asking).ToList();
        Assert.Equal(prices.OrderBy(price => price), prices);
        LotQuote first = all.First(lot => lot.ForSale);
        LotView view = EstateReader.One(world, first.Number)!;
        Assert.True(view.SeaPrice > Fix.Zero && view.SeaRent > Fix.Zero && (view.Insurance > view.InlandInsurance || first.Building.Length == 0));
        Buy(world, world.Estate.Lots.Find(first.Number)!);
        Assert.DoesNotContain(EstateReader.Shore(world), lot => lot.Number == first.Number);
    }

    private static MapScene Scene(TownView town, int turn, Sky sky) => CityMap.Town(town, sky, MapLayer.Price, -1, turn, false, lot => PageButton.Do("Look", lot.Number.ToString(), () => ""), out _, out _);

    [Fact]
    public void The_sea_lies_before_the_first_row_from_every_side()
    {
        GameWorld world = World();
        for (int n = 0; n < Map.Neighborhoods.Count; n++)
        {
            if (Map.Neighborhoods[n].Shore < 0) continue;
            TownView town = EstateReader.Town(world, n)!;
            Assert.True(town.Quote.HasBeach && town.Quote.Beach.Length > 0);
            for (int turn = 0; turn < 4; turn++)
            {
                MapScene scene = Scene(town, turn, Sky.Plain);
                string folder = turn == 0 ? "city/beach-" : "city" + turn + "/beach-";
                List<MapSprite> sea = scene.Sprites.Where(sprite => sprite.Name.StartsWith(folder)).ToList();
                Assert.Equal(LotMaker.Side, sea.Count);
                Assert.Single(sea, sprite => sprite.Name.EndsWith("-3")); // the pier
                Assert.Equal(LotMaker.Side, sea.Select(sprite => sprite.Place.Block).Distinct().Count());
                Assert.All(scene.Sprites, sprite => Assert.True(sprite.X > -40 && sprite.X + sprite.Width < scene.Width + 40 && sprite.Y + sprite.Height < scene.Height + 40, sprite.Name));

                // The water is on the side that the map was turned to, and no building stands in it.
                bool isAcross = turn % 2 == 0;
                float from = sea.Min(s => isAcross ? s.Place.Y : s.Place.X), to = sea.Max(s => isAcross ? s.Place.Y + s.Place.Deep : s.Place.X + s.Place.Wide);
                foreach (MapSprite sprite in scene.Sprites.Where(sprite => sprite.Place.Kind == SpriteKind.Lot))
                {
                    float low = isAcross ? sprite.Place.Y : sprite.Place.X, high = low + (isAcross ? sprite.Place.Deep : sprite.Place.Wide);
                    Assert.True(turn == 0 || turn == 3 ? low >= to : high <= from, sprite.Name);
                }
                Assert.Equal(Map.Cities[town.Quote.City].North < 3500, scene.Sprites.Any(sprite => sprite.Name.StartsWith("city/palm-")));
            }
            Assert.Contains(Scene(town, 0, new Sky { Winter = 1 }).Sprites, sprite => sprite.Name.StartsWith("city/beach_calm-"));
            Assert.NotEqual(Scene(town, 0, Sky.Plain).Key, Scene(town, 0, new Sky { Winter = 1 }).Key);
        }
    }

    [Fact]
    public void A_city_at_the_coast_shows_its_beach()
    {
        GameWorld world = World();
        for (int c = 0; c < Map.Cities.Count; c++)
        {
            CityView city = EstateReader.City(world, c)!;
            int beaches = city.Towns.Count(town => town.HasBeach);
            MapScene scene = CityMap.City(city, Sky.Plain, town => PageButton.Do("Look", town.Name, () => ""));
            Assert.Equal(beaches == 0 ? 0 : beaches * 3 - 1, scene.Sprites.Count(sprite => sprite.Name.StartsWith("city/beach-")));
            Assert.All(scene.Sprites, sprite => Assert.True(sprite.X > -30 && sprite.X + sprite.Width < scene.Width + 30 && sprite.Y + sprite.Height < scene.Height + 30, city.Quote.Name + " " + sprite.Name));
            Assert.Equal(city.Towns.Count + (city.Outside == null ? 0 : 1), scene.Pins.Count);
        }
    }
}
