using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>The grand streets with luxury homes and landmark buildings.</summary>
public class GrandTests
{
    private static readonly WorldSettings Settings = TestPack.Modern.Settings.WithoutMarket();
    private static readonly MapSettings Map = Settings.Map!;
    private static long _number;

    private static GameWorld World(long cash = 5_000_000_000, ulong seed = 1) =>
        new(seed, Settings, new RunRules { StartingCash = Money.FromUnits(cash), Surprises = false });

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, Interlocked.Increment(ref _number), command);

    private static IEnumerable<Lot> Grand(LotMaker lots) => Enumerable.Range(0, Map.HomeNeighborhoods).SelectMany(n => lots.In(n)).Where(lot => lot.IsGrand);

    private static Holding First(GameWorld world, string kind) =>
        Grand(world.Estate.Lots).Select(world.Estate.Of).First(lot => lot.Building == Map.FindBuilding(kind) && lot.Owner == null && world.Estate.AuctionOf(lot.Lot) == null && world.Estate.LeasebackOf(lot.Lot) == null);

    private static Holding Buy(GameWorld world, Holding lot, bool live = false)
    {
        CommandResult result = Do(world, new BuyLot(lot.Lot, world.Estate.ListingOf(lot).Asking, Money.Zero, 0, live));
        Assert.True(result.Code == CommandCode.Accepted, result.Message);
        return world.Estate.Find(lot.Lot)!;
    }

    /// <summary>Version 0.23.0 added cities behind the 24 there were.</summary>
    private const int NeighborhoodsBefore23 = 192;

    /// <summary>Saves hold only the lots that changed, so all others must come out of the seed exactly as in version 0.16.0. These two numbers come from that version and never change.</summary>
    [Theory]
    [InlineData(1, 14634473562216949330UL)]
    [InlineData(77, 15003000865221705454UL)]
    public void Every_lot_from_before_the_grand_streets_is_still_the_same(ulong seed, ulong expected)
    {
        ulong sum = 14695981039346656037;
        void Add(long value) { for (int i = 0; i < 8; i++) sum = unchecked((sum ^ (byte)(value >> (8 * i))) * 1099511628211); }
        void Text(string text) { foreach (char letter in text) Add(letter); }
        var lots = new LotMaker(Map, seed, 2027);
        for (int n = 0; n < NeighborhoodsBefore23; n++)
        {
            foreach (Lot lot in lots.In(n).Where(lot => !lot.IsGrand && !lot.IsShore))
            {
                foreach (long value in new[] { lot.Number, lot.Size, lot.Building, lot.Area, lot.Grows, lot.GrowsAt.Raw, lot.Quality.Raw, lot.Condition.Raw, lot.YearBuilt }) Add(value);
                Text(lot.Address);
                Text(lot.Owner);
            }
        }
        Assert.Equal(expected, sum);
    }

    [Fact]
    public void A_ranch_has_forty_acres_or_more_and_every_other_lot_a_part_of_its_block()
    {
        Estate estate = World().Estate;
        int ranch = Map.FindBuilding("ranch"), house = Map.FindBuilding("ranch_house");
        var acres = new List<long>();
        for (int n = 0; n < Map.HomeNeighborhoods; n++)
        {
            foreach (Lot lot in estate.Lots.In(n))
            {
                long size = estate.SquareFeetOf(lot);
                if (!lot.IsGrand || !Map.Characters[Map.Neighborhoods[n].Character].IsCountry) Assert.Equal(lot.Size * Estate.GroundPerQuarter, size);
                else if (lot.Building == ranch) acres.Add(size / Estate.SquareFeetInAcre);
                else if (lot.Building == house) Assert.InRange(size, 2 * Estate.SquareFeetInAcre, 25 * Estate.SquareFeetInAcre);
            }
        }
        Assert.True(acres.Count > 50 && acres.Min() >= 40 && acres.Max() is > 300 and <= 400);
    }

    [Fact]
    public void Luxury_and_ranches_stand_only_behind_the_other_streets_and_only_where_they_belong()
    {
        for (ulong seed = 1; seed < 6; seed++)
        {
            var lots = new LotMaker(Map, seed, 2027);
            var kinds = new HashSet<int>();
            for (int n = 0; n < Map.HomeNeighborhoods; n++)
            {
                Neighborhood place = Map.Neighborhoods[n];
                Character character = Map.Characters[place.Character];
                List<int> grand = character.Grand;
                Assert.Equal(grand.Count > 0 ? LotMaker.Side * 4 : 0, lots.In(n).Where(lot => lot.IsGrand).Sum(lot => lot.Size));
                Assert.Equal(lots.In(n).Count, lots.In(n).Select(lot => lot.Address).Distinct().Count());
                foreach (Lot lot in lots.In(n))
                {
                    Assert.True(lot.Number / LotMaker.NumbersPerPlace == n);
                    if (lot.IsShore) continue; // ShoreTests looks at those.
                    if (!lot.IsGrand)
                    {
                        Assert.True(lot.Building < 0 || !Map.Buildings[lot.Building].IsGrand && !Map.Buildings[lot.Building].IsCountry);
                        continue;
                    }
                    Assert.True(lot.Planned >= 0 && (grand[lot.Planned] > 0 || Enumerable.Range(0, Map.Buildings.Count).Any(kind => grand[kind] > 0 && Map.Buildings[kind].Plain == lot.Planned)));
                    Assert.True(!character.IsCountry || Map.Buildings[lot.Planned].IsCountry);
                    Assert.True(Map.Cities[place.City].Size >= Map.Buildings[lot.Planned].LeastCity);
                    kinds.Add(lot.Building);
                }
            }
            Assert.Equal(16, kinds.Count);
        }
    }

    [Fact]
    public void A_grand_lot_keeps_its_purpose_and_others_never_become_grand()
    {
        GameWorld world = World();
        Estate estate = world.Estate;
        for (int n = 0; n < Map.HomeNeighborhoods; n++)
        {
            foreach (Lot lot in estate.Lots.In(n).Where(lot => !lot.IsShore))
            {
                for (int kind = 0; kind < Map.Buildings.Count; kind++)
                {
                    if (!estate.MayBuild(lot, kind)) continue;
                    Assert.True(lot.IsGrand ? Map.Buildings[kind].IsGrand || Map.Buildings[kind].IsCountry || kind == lot.Planned : !Map.Buildings[kind].IsGrand && !Map.Buildings[kind].IsCountry);
                    if (lot.IsGrand) Assert.Equal(Map.Buildings[lot.Planned].Use, Map.Buildings[kind].Use);
                }
                if (lot.IsGrand) Assert.True(estate.MayBuild(lot, lot.Planned) && estate.LandValue(lot) > Money.Zero);
            }
        }
    }

    [Fact]
    public void Luxury_costs_more_to_buy_and_to_keep()
    {
        GameWorld world = World();
        Estate estate = world.Estate;
        Holding mansion = First(world, "mansion");
        int place = LotMaker.PlaceOf(mansion.Lot);
        Holding house = estate.Lots.In(place).Select(estate.Of).First(lot => lot.Building == Map.FindBuilding("house"));
        house.Quality = mansion.Quality = house.Condition = mansion.Condition = Fix.One;
        Fix feet = Fix.Ratio(mansion.Area, house.Area);
        Fix market = estate.Market.Of(place, 0).Price * Fix.FromInt(mansion.Area) * Fix.Ratio(19, 10);
        Assert.True(estate.ValueOf(mansion) >= Money.FromUnits(market.Raw / Fix.Scale));
        Assert.True(estate.ValueOf(mansion) > estate.ValueOf(house) * Fix.FromInt(5));
        Assert.InRange(estate.MonthlyKeep(mansion).Cents, (estate.MonthlyKeep(house) * feet * Fix.Ratio(3, 2)).Cents, (estate.MonthlyKeep(house) * feet * Fix.FromInt(3)).Cents);
        Assert.True(estate.MonthlyTax(mansion) > estate.MonthlyTax(house) * Fix.FromInt(5));
    }

    [Fact]
    public void A_luxury_home_gives_more_comfort_than_any_other_while_it_is_kept_well()
    {
        GameWorld world = World();
        Holding lot = Buy(world, First(world, "estate"), true);
        lot.Condition = Fix.One;
        Assert.Equal(Fix.FromInt(60), world.ComfortOf(lot));
        Fix best = Enumerable.Range(0, Map.HomeNeighborhoods).SelectMany(n => world.Estate.Lots.In(n)).Where(item => !item.IsGrand && !item.IsShore && item.Building >= 0 && Map.Buildings[item.Building].Use == 0).Max(item => world.ComfortOf(world.Estate.Of(item)));
        Assert.InRange(best.Raw, Fix.FromInt(30).Raw, Fix.FromInt(40).Raw);
        Assert.True(world.PlayerPerson.HomeComfort > best);
        lot.Condition = Fix.Ratio(1, 2);
        Assert.Equal(Fix.FromInt(50), world.ComfortOf(lot));
    }

    [Fact]
    public void Somebody_can_build_on_a_grand_street()
    {
        GameWorld world = World();
        Lot ground = Grand(world.Estate.Lots).First(lot => lot.Building < 0 && world.Estate.Of(lot).Building < 0 && Map.Buildings[lot.Grows].Id == "villa" && world.Estate.AuctionOf(lot.Number) == null);
        Buy(world, world.Estate.Of(ground));
        Assert.NotEqual(CommandCode.Accepted, Do(world, new OrderBuilding(ground.Number, Map.FindBuilding("skyscraper"))).Code);
        Assert.NotEqual(CommandCode.Accepted, Do(world, new OrderBuilding(ground.Number, Map.FindBuilding("house"))).Code);
        CommandResult result = Do(world, new OrderBuilding(ground.Number, Map.FindBuilding("villa")));
        Assert.True(result.Code == CommandCode.Accepted, result.Message);
    }

    [Fact]
    public void The_page_lists_only_what_can_be_bought_with_the_cheapest_first()
    {
        GameWorld world = World();
        IReadOnlyList<LotQuote> all = EstateReader.Grand(world);
        Assert.InRange(all.Count, 100, 500);
        Assert.All(all, lot => Assert.True((lot.IsGrand || lot.IsRange) && !lot.Mine && (lot.ForSale || lot.HasAuction || lot.Leaseback.Length > 0)));
        List<Money> prices = all.Select(lot => lot.HasAuction ? lot.AuctionStart : lot.Asking).ToList();
        Assert.Equal(prices.OrderBy(price => price), prices);
        LotQuote first = all.First(lot => !lot.HasAuction && lot.Building.Length > 0);
        Buy(world, world.Estate.Find(first.Number)!);
        Assert.DoesNotContain(EstateReader.Grand(world), lot => lot.Number == first.Number);
    }
}
