using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public class WorksTests
{
    private static readonly WorldSettings Settings = TestPack.Modern.Settings.WithoutMarket();
    private static long _number;

    private static GameWorld World(long cash = 8_000_000, ulong seed = 1) =>
        new(seed, Settings, new RunRules { StartingCash = Money.FromUnits(cash), Surprises = false });

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, Interlocked.Increment(ref _number), command);

    private static void Must(GameWorld world, Command command)
    {
        CommandResult result = Do(world, command);
        Assert.True(result.Accepted, result.Message);
    }

    private static List<string> Days(GameWorld world, int days)
    {
        var heard = new List<string>();
        for (int i = 0; i < days * 24; i++)
        {
            world.Tick();
            heard.AddRange(world.TakeEvents().Where(item => item.Kind == GameEventKind.Personal).Select(item => item.Message));
        }
        Assert.Equal(Money.Zero, world.LedgerSum());
        return heard;
    }

    private static Money Cash(GameWorld world) => world.GetAccount(world.PlayerCash).Balance;

    /// <summary>Buys the first empty lot in a region where a kind of building may stand.</summary>
    private static Holding Land(GameWorld world, string plan, int region = -1)
    {
        Estate estate = world.Estate;
        int kind = estate.Map.FindBuilding(plan);
        for (int n = 0; n < estate.Map.Neighborhoods.Count; n++)
        {
            foreach (Lot ground in estate.Lots.In(n))
            {
                Holding lot = estate.Of(ground);
                if (lot.Building >= 0 || lot.Owner != null || !estate.MayBuild(ground, kind) || estate.AuctionOf(lot.Lot) != null || world.JobOn(lot.Lot) != null || (region >= 0 && world.RegionOf(lot.Lot) != region)) continue;
                Money price = estate.ListingOf(lot).Asking;
                BuildingKind house = estate.Map.Buildings[kind];
                double worth = estate.Market.Of(n, house.Use).Price.Raw / 1e7 * house.Area;
                if (price > Cash(world) * Fix.Ratio(1, 4) || worth < price.Cents * 1.5) continue;
                Must(world, new BuyLot(lot.Lot, price, Money.Zero, 0, false));
                return estate.Find(lot.Lot)!;
            }
        }
        throw new System.InvalidOperationException("There is no such land.");
    }

    private static Job Order(GameWorld world, Holding lot, string plan)
    {
        Must(world, new OrderBuilding(lot.Lot, world.Estate.Map.FindBuilding(plan)));
        Days(world, FirmEngine.BiddingDays + 1);
        Job job = world.JobOn(lot.Lot)!;
        Assert.Equal(JobState.Choosing, job.State);
        Assert.InRange(job.Bids.Count, 2, 5);
        return job;
    }

    private static Firm Found(GameWorld world, long money, int region = 0, string kind = "home_builder")
    {
        Must(world, new FoundFirm(kind, world.Goods.Settings.Regions[region].Id, "Own Hands", Money.FromUnits(money), 30));
        return world.Firms.Firms.Single(firm => firm.Owner == world.Player);
    }

    [Fact]
    public void A_house_goes_up_in_stages_and_is_paid_after_each()
    {
        GameWorld world = World();
        Holding lot = Land(world, "house");
        Money land = world.Estate.ValueOf(lot);
        Job job = Order(world, lot, "house");
        Must(world, new ChooseBuilder(lot.Lot, 0));
        Money price = job.Price, before = Cash(world), usual = world.BuildPrice(lot, job.Building);
        Assert.InRange((double)price.Cents / usual.Cents, 0.8, 1.3);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new ChooseBuilder(lot.Lot, -1)).Code);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new OrderBuilding(lot.Lot, job.Building)).Code);

        var paid = new List<Money>();
        int days = 0;
        for (; world.JobOn(lot.Lot) != null && days < 900; days++)
        {
            Money was = job.Paid;
            Days(world, 1);
            if (job.Paid > was) paid.Add(job.Paid - was);
            if (job.Stage == 2 && lot.Building < 0) Assert.True(world.Estate.ValueOf(lot) > land);
        }
        Assert.Equal(world.Firms.Settings.Stages.Count, paid.Count);
        Assert.InRange((double)job.Paid.Cents / price.Cents, 0.9, 1.0001);
        Assert.InRange(days, 50, 240);
        Assert.Equal("house", world.Estate.KindOf(lot)!.Id);
        Assert.Equal(world.Today.Year, lot.YearBuilt);
        Assert.Equal(Money.Zero, lot.Works);
        Assert.True(Cash(world) < before - job.Paid * Fix.Ratio(95, 100));
        Assert.True(world.Estate.ValueOf(lot) > land);
        Must(world, new SetLetting(lot.Lot, true, Fix.One, Care.Full, true));
    }

    [Fact]
    public void An_own_company_builds_with_bought_materials_and_gets_the_money()
    {
        GameWorld world = World();
        Firm firm = Found(world, 3_000_000);
        Must(world, new SetJobMargin(firm.Number, -Fix.One));
        Days(world, 60);
        Holding lot = Land(world, "house", firm.Region);
        Must(world, new OrderBuilding(lot.Lot, world.Estate.Map.FindBuilding("house")));
        Job job = world.JobOn(lot.Lot)!;
        Money price = world.Firms.UsualPrice(job);
        Must(world, new BidForJob(firm.Number, job.Number, price));
        Days(world, FirmEngine.BiddingDays + 1);
        int mine = job.Bids.FindIndex(bid => bid.Firm == firm.Number);
        Assert.Equal(price, job.Bids[mine].Price);
        Must(world, new ChooseBuilder(lot.Lot, mine));
        Assert.Equal(firm.Number, job.Firm);

        int frame = world.Firms.Settings.Stages.FindIndex(stage => stage.Name == "Frame"), lumber = world.Goods.Settings.Find("framing_lumber");
        Money sales = firm.Reports.Aggregate(firm.Current.Sales, (sum, quarter) => sum + quarter.Sales), goods = firm.Reports.Aggregate(firm.Current.Goods, (sum, quarter) => sum + quarter.Goods);
        for (int i = 0; i < 700 && world.JobOn(lot.Lot) != null; i++) Days(world, 1);
        Assert.Equal("house", world.Estate.KindOf(lot)!.Id);
        Assert.True(firm.Reports.Aggregate(firm.Current.Sales, (sum, quarter) => sum + quarter.Sales) - sales > job.Paid);
        Assert.True(firm.Reports.Aggregate(firm.Current.Goods, (sum, quarter) => sum + quarter.Goods) > goods);
        Assert.Contains(lumber, world.Firms.Settings.Stages[frame].Uses);
        Assert.DoesNotContain(lumber, world.Firms.Settings.Stages[0].Uses);
    }

    [Fact]
    public void A_builder_wins_jobs_of_other_clients_and_the_building_stands_on_the_map()
    {
        GameWorld world = World(seed: 2);
        Firm firm = Found(world, 3_000_000);
        var done = new List<int>();
        for (int i = 0; i < 1_100 && done.Count < 1; i++)
        {
            List<Job> before = world.Firms.Jobs.Where(job => job.Firm == firm.Number).ToList();
            List<string> heard = Days(world, 1);
            if (heard.Any(text => text.Contains("finished a job"))) done.AddRange(before.Where(job => world.Firms.FindJob(job.Number) == null).Select(job => job.Lot));
        }
        Assert.NotEmpty(done);
        Assert.All(done, lot => Assert.True(world.Estate.Find(lot)!.Building >= 0 && world.Estate.Find(lot)!.YearBuilt >= 2027));
        Assert.All(world.Firms.Jobs, job => Assert.Equal(firm.Region, job.Region));
    }

    [Fact]
    public void A_builder_who_is_not_paid_leaves()
    {
        GameWorld world = World();
        Holding lot = Land(world, "house");
        Order(world, lot, "house");
        Must(world, new ChooseBuilder(lot.Lot, 0));
        for (int i = 0; i < 400 && world.JobOn(lot.Lot)!.Stage < 1; i++) Days(world, 1);
        Money works = lot.Works;
        Assert.True(works > Money.Zero);
        Must(world, new TransferMoney(world.PlayerCash, world.OutsideAccount, Cash(world) - Money.FromUnits(20_000)));
        var heard = new List<string>();
        for (int i = 0; i < 400 && world.JobOn(lot.Lot) != null; i++) heard.AddRange(Days(world, 1));
        Assert.Contains(heard, text => text.Contains("The work stands still"));
        Assert.Contains(heard, text => text.Contains("left the House"));
        Assert.Equal(-1, lot.Building);
        Assert.Equal(works * Fix.Ratio(1, 2), lot.Works);
    }

    [Fact]
    public void Only_an_empty_building_is_torn_down_and_only_for_what_the_city_allows()
    {
        GameWorld world = World(60_000_000);
        Estate estate = world.Estate;
        Lot ground = Enumerable.Range(0, estate.Map.Neighborhoods.Count).SelectMany(n => estate.Lots.In(n)).First(lot => lot.Building == estate.Map.FindBuilding("walkup") && estate.MayBuild(lot, estate.Map.FindBuilding("apartments")) && estate.AuctionOf(lot.Number) == null);
        Must(world, new BuyLot(ground.Number, estate.ListingOf(estate.Of(ground)).Asking, Money.Zero, 0, false));
        Holding lot = estate.Find(ground.Number)!;
        int bad = Enumerable.Range(0, estate.Map.Buildings.Count).First(kind => !estate.MayBuild(ground, kind));
        Assert.Equal(CommandCode.NotAvailable, Do(world, new OrderBuilding(lot.Lot, bad)).Code);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new OrderBuilding(lot.Lot, 999)).Code);
        Assert.Contains("tenants", Do(world, new OrderBuilding(lot.Lot, estate.Map.FindBuilding("apartments"))).Message);
        Must(world, new SetLetting(lot.Lot, false, Fix.One, Care.Full, true));
        for (int i = 0; i < 6_000 && lot.Let > 0; i++) Days(world, 1);
        Order(world, lot, "apartments");
        Money before = Cash(world), clearing = world.TearDownCost(lot);
        Assert.True(clearing > Money.Zero);
        Must(world, new ChooseBuilder(lot.Lot, 1));
        Assert.Equal(before - clearing, Cash(world));
        Assert.Equal(CommandCode.NotAvailable, Do(world, new SetLetting(lot.Lot, true, Fix.One, Care.Full, true)).Code);
        for (int i = 0; i < 1_500 && world.JobOn(lot.Lot) != null; i++) Days(world, 1);
        Assert.Equal("apartments", estate.KindOf(lot)!.Id);
        Assert.True(lot.Letting);
    }

    [Fact]
    public void Selling_or_closing_ends_jobs_without_a_trace()
    {
        GameWorld world = World();
        Firm firm = Found(world, 3_000_000);
        for (int i = 0; i < 600 && !world.Firms.Jobs.Any(job => job.Firm == firm.Number && job.State == JobState.Building); i++) Days(world, 1);
        Holding lot = Land(world, "house");
        Order(world, lot, "house");
        Must(world, new ChooseBuilder(lot.Lot, 0));
        Must(world, new CloseSale(lot.Lot, QuickSale.Now));
        Assert.Null(world.JobOn(lot.Lot));
        Must(world, new CloseFirm(firm.Number));
        Assert.DoesNotContain(world.Firms.Jobs, job => job.Firm == firm.Number);
        Days(world, 400);
    }

    [Fact]
    public void Building_works_survive_a_save()
    {
        GameWorld world = World();
        Firm firm = Found(world, 3_000_000);
        Holding lot = Land(world, "house", firm.Region);
        Order(world, lot, "house");
        Must(world, new ChooseBuilder(lot.Lot, 0));
        Days(world, 120);
        var root = new Newtonsoft.Json.Linq.JObject();
        world.Sync(new JsonStateWriter(root));
        GameWorld loaded = GameWorld.Load(world.Seed, Settings, world.Rules, new JsonStateReader(root), world.Log);
        Assert.Equal(world.StateHash(), loaded.StateHash());
        Days(world, 200);
        Days(loaded, 200);
        Assert.Equal(world.StateHash(), loaded.StateHash());
    }
}
