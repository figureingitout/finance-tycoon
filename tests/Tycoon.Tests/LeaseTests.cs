using System.Linq;
using System.Threading;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public class LeaseTests
{
    private static readonly WorldSettings Settings = TestPack.Modern.Settings;
    private static long _number;

    private static GameWorld World(bool market, long cash = 400_000_000, ulong seed = 1) =>
        new(seed, market ? Settings : Settings.WithoutMarket(), new RunRules { StartingCash = Money.FromUnits(cash), Surprises = false });

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, Interlocked.Increment(ref _number), command);

    private static void Must(GameWorld world, Command command)
    {
        CommandResult result = Do(world, command);
        Assert.True(result.Accepted, result.Message);
    }

    private static void Days(GameWorld world, int days)
    {
        for (int i = 0; i < days * 24; i++) world.Tick();
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    private static Holding Buy(GameWorld world, string kind, int region)
    {
        Estate estate = world.Estate;
        int wanted = estate.Map.FindBuilding(kind);
        Lot lot = Enumerable.Range(0, estate.Map.Neighborhoods.Count).SelectMany(n => estate.Lots.In(n)).First(x => x.Building == wanted && world.RegionOf(x.Number) == region && estate.AuctionOf(x.Number) == null);
        Must(world, new BuyLot(lot.Number, estate.ListingOf(estate.Of(lot)).Asking, Money.Zero, 0, false));
        return estate.Find(lot.Number)!;
    }

    [Fact]
    public void A_company_sells_its_building_and_rents_it_back()
    {
        GameWorld world = World(true);
        for (int i = 0; i < 400 && world.Estate.Leasebacks.Count == 0; i++) Days(world, 1);
        Leaseback deal = world.Estate.Leasebacks[0];
        Company company = world.Companies.At(deal.Tenant)!;
        Money property = company.Property, cash = world.GetAccount(company.Account).Balance, before = world.NetWorthOf(world.PlayerPerson);
        Assert.InRange((double)deal.Rent.Cents / deal.Price.Cents, 0.04, 0.16);
        Assert.False(Do(world, new BuyLot(deal.Lot, deal.Price * Fix.Ratio(90, 100), Money.Zero, 0, false)).Message.StartsWith("You bought"));
        Must(world, new BuyLot(deal.Lot, deal.Price, Money.Zero, 0, false));
        Holding lot = world.Estate.Find(deal.Lot)!;
        Assert.Equal(cash + deal.Price, world.GetAccount(company.Account).Balance);
        Assert.True(company.Property < property);
        Assert.Equal(deal.Rent, company.Leases);
        Assert.Equal(company.Listing, lot.Tenant);

        // A shaky company offers more rent, and then the lease is worth more than the building costs.
        Assert.InRange((double)world.NetWorthOf(world.PlayerPerson).Cents / before.Cents, 0.95, 1.12);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new SetLetting(lot.Lot, true, Fix.One, Care.Full, true)).Code);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new OrderBuilding(lot.Lot, lot.Building)).Code);

        Days(world, 70);
        Assert.Equal(deal.Rent.Cents / 12.0, lot.LastRent.Cents, 2.0);
        Assert.Equal(Money.Zero, lot.LastCosts);

        // The lease ends, and the building is an ordinary empty one.
        lot.LeaseUntil = world.Today.AddDays(3);
        Days(world, 40);
        Assert.Equal(-1, lot.Tenant);
        Assert.Equal(0, lot.Let);
        Assert.InRange(company.Leases.Cents, 0, deal.Rent.Cents / 20);
        Must(world, new SetLetting(lot.Lot, true, Fix.One, Care.Full, true));
    }

    [Fact]
    public void Leases_survive_a_save_and_end_when_the_company_fails()
    {
        GameWorld world = World(true);
        for (int i = 0; i < 400 && world.Estate.Leasebacks.Count == 0; i++) Days(world, 1);
        Leaseback deal = world.Estate.Leasebacks[0];
        Must(world, new BuyLot(deal.Lot, deal.Price, Money.Zero, 0, false));
        var root = new Newtonsoft.Json.Linq.JObject();
        world.Sync(new JsonStateWriter(root));
        GameWorld loaded = GameWorld.Load(world.Seed, Settings, world.Rules, new JsonStateReader(root), world.Log);
        Assert.Equal(world.StateHash(), loaded.StateHash());
        Days(loaded, 20);
        Days(world, 20);
        Assert.Equal(world.StateHash(), loaded.StateHash());

        loaded.Estate.MoveTenant(deal.Tenant, -1, "");
        Holding lot = loaded.Estate.Find(deal.Lot)!;
        Assert.Equal(-1, lot.Tenant);
        Assert.Equal(Money.Zero, loaded.Estate.RentNow(lot));
    }

    [Fact]
    public void A_business_in_its_owners_building_pays_the_rent_to_the_owner()
    {
        GameWorld world = World(false);
        Must(world, new FoundFirm("coffee_shop", world.Goods.Settings.Regions[0].Id, "Own Cup", Money.FromUnits(600_000), 20));
        Firm firm = world.Firms.Firms.Single(x => x.Owner == world.Player);
        Holding lot = Buy(world, "shop", 0), wrong = Buy(world, "warehouse", 0), far = Buy(world, "shop", 1);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new UseLot(wrong.Lot, firm.Number)).Code);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new UseLot(far.Lot, firm.Number)).Code);
        Must(world, new UseLot(lot.Lot, firm.Number));
        Days(world, 130);
        Assert.True(firm.Sites > 0);
        Assert.InRange(lot.LastRent.Cents, 1, world.Firms.MonthlyRent(firm).Cents + 100);
        Must(world, new CloseFirm(firm.Number));
        Days(world, 35);
        Assert.Equal(0, lot.UsedBy);
        Assert.Equal(Money.Zero, world.Estate.RentNow(lot));
    }

    [Fact]
    public void An_own_warehouse_stores_goods_without_a_fee()
    {
        GameWorld world = World(false);
        Holding hall = Buy(world, "warehouse", 0);
        string good = world.Goods.Settings.Goods.First(item => item.Moves == GoodMoves.Loads && item.Spoils == Fix.Zero).Id, region = world.Goods.Settings.Regions[0].Id;
        int index = world.Goods.Settings.Find(good);
        long most = world.Storage.MostToBuy(world.Player, index, 0) / 2;
        Must(world, new BuyGoods(good, region, most));
        StorageRoom room = world.Storage.RoomOf(world.Player, 0)!;
        Days(world, 3);
        Money rent = room.Rent;
        Assert.True(rent > Money.Zero);
        Must(world, new UseLot(hall.Lot, Estate.ForStorage));
        long fits = (long)hall.Area * Estate.KilogramsPerFoot, kept = world.Storage.Kilograms(room);
        Assert.Equal(System.Math.Max(0, kept - fits), world.Storage.RentedKilograms(room));
        Must(world, new UseLot(hall.Lot, 0));
        Assert.Equal(kept, world.Storage.RentedKilograms(room));
    }
}
