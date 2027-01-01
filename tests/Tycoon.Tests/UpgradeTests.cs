using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;
using Xunit.Abstractions;

namespace Tycoon.Tests;

public class UpgradeTests(ITestOutputHelper output)
{
    private static readonly WorldSettings Settings = TestPack.Modern.Settings.WithoutMarket();
    private static long _number;

    /// <summary>Every third neighborhood at home, or all of those in other countries.</summary>
    private static IEnumerable<int> PlacesOf(Estate estate, bool abroad) =>
        Enumerable.Range(0, estate.Map.Neighborhoods.Count).Where(n => (abroad || n % 3 == 0) && n >= estate.Map.FirstAbroad == abroad);

    private static GameWorld World(long cash = 20_000_000, ulong seed = 1) => new(seed, Settings, new RunRules { StartingCash = Money.FromUnits(cash), Surprises = false });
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

    /// <summary>Buys the first building of a kind with a plain finish.</summary>
    private static Holding Buy(GameWorld world, string id, int region = -1)
    {
        Estate estate = world.Estate;
        int kind = estate.Map.FindBuilding(id);
        Holding lot = Enumerable.Range(0, estate.Map.Neighborhoods.Count).SelectMany(n => estate.Lots.In(n)).Select(estate.Of)
            .First(item => item.Building == kind && item.Owner == null && Estate.FinishOf(item) <= 1 && estate.AuctionOf(item.Lot) == null && estate.LeasebackOf(item.Lot) == null && (region < 0 || world.RegionOf(item.Lot) == region) &&
                estate.ListingOf(item).Asking < Cash(world) * Fix.Ratio(1, 2) && estate.ValueOf(item) > estate.LandValue(estate.GroundOf(item)));
        Must(world, new BuyLot(lot.Lot, estate.ListingOf(lot).Asking, Money.Zero, 0, false));
        return estate.Find(lot.Lot)!;
    }

    private static Job Ask(GameWorld world, Holding lot, JobWork work, int goal)
    {
        Must(world, new UpgradeLot(lot.Lot, work, goal));
        Days(world, FirmEngine.BiddingDays + 1);
        Job job = world.JobOn(lot.Lot)!;
        Assert.Equal(JobState.Choosing, job.State);
        return job;
    }

    private static int Finish(GameWorld world, Holding lot)
    {
        int days = 0;
        for (; world.JobOn(lot.Lot) != null && days < 1_500; days++) Days(world, 1);
        Assert.Null(world.JobOn(lot.Lot));
        return days;
    }

    [Fact]
    public void A_renovation_keeps_the_tenants_and_brings_a_nicer_building()
    {
        GameWorld world = World();
        Holding lot = Buy(world, "walkup");
        Assert.True(lot.Let > 3);
        Money value = world.Estate.ValueOf(lot), rent = world.Estate.FullRent(lot), usual = world.RenovationPrice(lot, 3), before = Cash(world);
        int area = lot.Area, let = lot.Let;
        Job job = Ask(world, lot, JobWork.Renovation, 3);
        Must(world, new ChooseBuilder(lot.Lot, 0));
        Assert.InRange((double)job.Price.Cents / usual.Cents, 0.8, 1.3);
        Assert.True(lot.Renovating);
        Assert.Contains("already a renovation", Do(world, new UpgradeLot(lot.Lot, JobWork.Renovation, 4)).Message);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new RepairLot(lot.Lot)).Code);
        Must(world, new SetLetting(lot.Lot, true, Fix.One, Care.Full, true));

        Days(world, 15);
        Assert.InRange(world.Firms.DoneOf(job).ToDecimal(), 0.01m, 0.99m);
        Assert.InRange(lot.Let, 1, let);
        Assert.InRange(Finish(world, lot), 7, 100);
        Assert.False(lot.Renovating);
        Assert.Equal(3, Estate.FinishOf(lot));
        Assert.Equal(area, lot.Area);
        Assert.Equal(Money.Zero, lot.Works);
        Assert.True(lot.Condition >= Fix.Ratio(97, 100));
        Assert.Equal("walkup", world.Estate.KindOf(lot)!.Id);
        Assert.True(world.Estate.FullRent(lot) > rent * Fix.Ratio(110, 100));
        Assert.True(world.Estate.ValueOf(lot) > value);
        Assert.InRange((double)job.Paid.Cents / job.Price.Cents, 0.9, 1.0001);
        Assert.True(Cash(world) < before - job.Paid * Fix.Ratio(1, 2));
        Assert.Contains("already that nice", Do(world, new UpgradeLot(lot.Lot, JobWork.Renovation, 3)).Message);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new UpgradeLot(lot.Lot, JobWork.Renovation, 9)).Code);
    }

    [Fact]
    public void Floors_go_on_top_while_tenants_stay_and_need_the_right_from_the_city()
    {
        GameWorld world = World();
        Estate estate = world.Estate;
        Holding lot = Buy(world, "walkup");
        Assert.Equal(2, estate.FloorsLeft(lot));
        Assert.True(lot.Let > 3);
        Assert.Contains("does not allow", Do(world, new UpgradeLot(lot.Lot, JobWork.Floors, 3)).Message);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new UpgradeLot(lot.Lot, JobWork.Floors, 0)).Code);

        int area = lot.Area, units = estate.UnitsOf(lot);
        Job job = Ask(world, lot, JobWork.Floors, 2);
        Money before = Cash(world), fee = world.FloorFee(lot, 2);
        Assert.True(fee > Money.Zero);
        Must(world, new ChooseBuilder(lot.Lot, 1));
        Assert.Equal(before - fee, Cash(world));
        Must(world, new SetLetting(lot.Lot, true, Fix.One, Care.Full, true));
        for (int i = 0; i < 400 && job.State != JobState.Building; i++)
        {
            Assert.False(estate.GetsTaller(lot.Lot));
            Days(world, 1);
        }

        // Until it is done tenants pay a quarter less and nobody new moves in.
        Assert.True(estate.GetsTaller(lot.Lot) && lot.Let > 0);
        double Full() => (lot.LetRent * Fix.Ratio(1, 12)).ToDecimal() is decimal foot ? (double)foot * lot.Area * lot.Let / estate.UnitsOf(lot) : 0;
        Assert.InRange((double)estate.RentNow(lot).Cents / 100 / Full(), 0.749, 0.751);
        int let = lot.Let;
        for (int i = 0; i < 1_500 && world.JobOn(lot.Lot) != null; i++)
        {
            Days(world, 1);
            if (world.JobOn(lot.Lot) == null) break;
            Assert.InRange(lot.Let, 0, let);
            let = lot.Let;
        }
        Assert.False(estate.GetsTaller(lot.Lot));
        if (lot.Let > 0) Assert.InRange((double)estate.RentNow(lot).Cents / 100 / Full(), 0.999, 1.001);
        Assert.Equal(area * 6 / 4, lot.Area);
        Assert.Equal(units * 6 / 4, estate.UnitsOf(lot));
        Assert.Equal(0, estate.FloorsLeft(lot));
        Assert.True(lot.Letting);
        Assert.True(job.Paid > Money.Zero);
        Assert.Contains("does not allow", Do(world, new UpgradeLot(lot.Lot, JobWork.Floors, 1)).Message);
        for (int i = 0; i < 1_500 && lot.Let <= units; i++) Days(world, 1);
        Assert.InRange(lot.Let, units + 1, units * 6 / 4);
        Assert.True(estate.RentNow(lot) <= estate.FullRent(lot) * Fix.Ratio(110, 100));
    }

    [Fact]
    public void New_floors_do_not_change_what_a_tenant_pays_or_who_lives_there()
    {
        GameWorld world = World();
        Estate estate = world.Estate;
        foreach (string id in new[] { "walkup", "shop" })
        {
            Holding lot = Buy(world, id);
            Must(world, new SetLetting(lot.Lot, true, Fix.One, Care.Full, true));
            for (int i = 0; i < 1_500 && lot.Let == 0; i++) Days(world, 1);
            int let = lot.Let;
            Money rent = estate.RentNow(lot);
            estate.RaiseHigher(lot, 1);
            Assert.Equal(let, lot.Let);
            Assert.InRange((double)estate.RentNow(lot).Cents / rent.Cents, 0.999, 1.001);
            Assert.True(lot.Letting);
        }

        // The owner of a block of flats can stay in one of them.
        Holding flats = Buy(world, "walkup");
        Must(world, new SetLetting(flats.Lot, false, Fix.One, Care.Full, true));
        for (int i = 0; i < 1_500 && flats.Let >= estate.UnitsOf(flats); i++) Days(world, 1);
        Must(world, new MoveInto(flats.Lot));
        Ask(world, flats, JobWork.Floors, 1);
        Must(world, new ChooseBuilder(flats.Lot, 0));
        Finish(world, flats);
        Assert.True(flats.IsHome);
        Assert.Equal(1, flats.ExtraFloors);
        Assert.False(flats.Letting);
    }

    [Fact]
    public void Halls_and_empty_land_cannot_grow()
    {
        GameWorld world = World(60_000_000);
        Holding hall = Buy(world, "warehouse");
        Assert.Equal(0, world.Estate.FloorsLeft(hall));
        Assert.Contains("does not allow", Do(world, new UpgradeLot(hall.Lot, JobWork.Floors, 1)).Message);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new UpgradeLot(hall.Lot, JobWork.New, 1)).Code);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new UpgradeLot(hall.Lot, (JobWork)7, 1)).Code);
        Holding land = Enumerable.Range(0, 60).SelectMany(n => world.Estate.Lots.In(n)).Select(world.Estate.Of).First(item => item.Building < 0 && item.Owner == null && world.Estate.AuctionOf(item.Lot) == null && world.Estate.ListingOf(item).Asking < Money.FromUnits(2_000_000));
        Must(world, new BuyLot(land.Lot, world.Estate.ListingOf(land).Asking, Money.Zero, 0, false));
        Assert.Contains("no building", Do(world, new UpgradeLot(land.Lot, JobWork.Renovation, 2)).Message);
    }

    [Fact]
    public void A_builder_who_is_not_paid_leaves_the_building_as_it_was()
    {
        GameWorld world = World();
        Holding lot = Buy(world, "house");
        Fix quality = lot.Quality;
        Ask(world, lot, JobWork.Renovation, 4);
        Must(world, new ChooseBuilder(lot.Lot, 0));
        Must(world, new TransferMoney(world.PlayerCash, world.OutsideAccount, Cash(world) - Money.FromUnits(9_000)));
        var heard = new List<string>();
        for (int i = 0; i < 700 && world.JobOn(lot.Lot) != null; i++) heard.AddRange(Days(world, 1));
        Assert.Contains(heard, text => text.Contains("Nothing changed in the building"));
        Assert.Equal(quality, lot.Quality);
        Assert.False(lot.Renovating);
    }

    [Fact]
    public void An_own_company_renovates_and_gets_the_money()
    {
        GameWorld world = World();
        Must(world, new FoundFirm("home_builder", world.Goods.Settings.Regions[0].Id, "Own Hands", Money.FromUnits(3_000_000), 30));
        Firm firm = world.Firms.Firms.Single(item => item.Owner == world.Player);
        Must(world, new SetJobMargin(firm.Number, -Fix.One));
        Days(world, 60);
        Holding lot = Buy(world, "townhouse", firm.Region);
        Must(world, new UpgradeLot(lot.Lot, JobWork.Renovation, 3));
        Job job = world.JobOn(lot.Lot)!;
        Must(world, new BidForJob(firm.Number, job.Number, world.Firms.UsualPrice(job)));
        Days(world, FirmEngine.BiddingDays + 1);
        Must(world, new ChooseBuilder(lot.Lot, job.Bids.FindIndex(bid => bid.Firm == firm.Number)));
        Money sales = firm.Reports.Aggregate(firm.Current.Sales, (sum, quarter) => sum + quarter.Sales);
        Assert.Equal(Money.Zero, world.Firms.RushPrice(job, JobPace.DayAndNight));
        Money price = job.Price;
        Must(world, new RushJob(lot.Lot, job.Number, JobPace.DayAndNight));
        Assert.Equal(price, job.Price);
        Finish(world, lot);
        Assert.Equal(3, Estate.FinishOf(lot));
        Assert.True(firm.Reports.Aggregate(firm.Current.Sales, (sum, quarter) => sum + quarter.Sales) - sales > job.Paid);
    }

    [Fact]
    public void Selling_or_tearing_down_leaves_nothing_of_an_upgrade_behind()
    {
        GameWorld world = World();
        Holding lot = Buy(world, "house");
        Ask(world, lot, JobWork.Floors, 1);
        Must(world, new ChooseBuilder(lot.Lot, 0));
        Finish(world, lot);
        Assert.Equal(1, lot.ExtraFloors);
        Assert.Equal(1, world.Estate.UnitsOf(lot));
        Add(world, lot, "pool");
        Must(world, new OrderBuilding(lot.Lot, world.Estate.Map.FindBuilding("house")));
        Days(world, FirmEngine.BiddingDays + 1);
        Must(world, new ChooseBuilder(lot.Lot, 0));
        Finish(world, lot);
        Assert.Equal(0, lot.ExtraFloors + lot.Extras);

        Holding other = Buy(world, "walkup");
        Ask(world, other, JobWork.Renovation, 4);
        Must(world, new ChooseBuilder(other.Lot, 0));
        Must(world, new CloseSale(other.Lot, QuickSale.Now));
        Assert.Null(world.JobOn(other.Lot));
        Assert.False(other.Renovating);
        Days(world, 40);
    }

    [Fact]
    public void Several_upgrades_go_on_at_the_same_time()
    {
        GameWorld world = World();
        Estate estate = world.Estate;
        Holding lot = Buy(world, "house");
        Must(world, new MoveInto(lot.Lot));
        int area = lot.Area, pool = Extra(world, "pool"), wing = Extra(world, "side_wing");
        Fix comfort = world.PlayerPerson.HomeComfort;
        Must(world, new UpgradeLot(lot.Lot, JobWork.Addition, pool));
        Must(world, new UpgradeLot(lot.Lot, JobWork.Addition, wing));
        Must(world, new UpgradeLot(lot.Lot, JobWork.Floors, 1));
        Must(world, new UpgradeLot(lot.Lot, JobWork.Renovation, 4));
        Assert.Contains("already on its way", Do(world, new UpgradeLot(lot.Lot, JobWork.Addition, pool)).Message);
        Assert.Contains("already a renovation", Do(world, new UpgradeLot(lot.Lot, JobWork.Renovation, 3)).Message);
        Assert.Contains("already plans for more floors", Do(world, new UpgradeLot(lot.Lot, JobWork.Floors, 1)).Message);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new OrderBuilding(lot.Lot, lot.Building)).Code);
        Assert.Equal(4, world.JobsOn(lot.Lot).Count);

        LotView view = EstateReader.One(world, lot.Lot)!;
        Assert.Equal(4, view.Jobs.Count);
        Assert.True(view.Upgrades.Single(item => item.Goal == pool && item.Name.Length > 0).Planned);
        Assert.All(view.Upgrades.Where(item => item.Work == JobWork.Renovation), item => Assert.True(item.Blocked));
        Assert.Contains(view.Upgrades, item => !item.Blocked);

        Days(world, FirmEngine.BiddingDays + 1);
        foreach (Job job in world.JobsOn(lot.Lot)) Must(world, new ChooseBuilder(lot.Lot, 0, job.Number));
        Assert.Equal(CommandCode.NotAvailable, Do(world, new ChooseBuilder(lot.Lot, 0, 9_999)).Code);
        for (int i = 0; i < 100 && world.JobsOn(lot.Lot).Any(job => job.State != JobState.Building); i++) Days(world, 1);
        Assert.InRange((comfort - world.PlayerPerson.HomeComfort).ToDecimal(), 6, 11);
        for (int i = 0; i < 1_500 && world.JobOn(lot.Lot) != null; i++)
        {
            foreach (Job job in world.JobsOn(lot.Lot)) if (job.State == JobState.Choosing) Must(world, new ChooseBuilder(lot.Lot, 0, job.Number));
            Days(world, 1);
        }
        Assert.True(Estate.HasExtra(lot, pool) && Estate.HasExtra(lot, wing));
        Assert.Equal(1, lot.ExtraFloors);
        Assert.Equal(4, Estate.FinishOf(lot));
        Assert.False(lot.Renovating);
        Assert.Equal(Money.Zero, lot.Works);

        // Each brings the space that was ordered: half of the house on top and 30% beside it, and not 30% of the taller house.
        Assert.InRange(lot.Area, area * 179 / 100, area * 181 / 100);
    }

    [Fact]
    public void Calling_off_or_losing_one_job_leaves_the_others_alone()
    {
        GameWorld world = World();
        Holding lot = Buy(world, "house");
        int pool = Extra(world, "pool"), solar = Extra(world, "solar");
        Must(world, new UpgradeLot(lot.Lot, JobWork.Addition, pool));
        Must(world, new UpgradeLot(lot.Lot, JobWork.Fitting, solar));
        Job first = world.JobsOn(lot.Lot)[0], second = world.JobsOn(lot.Lot)[1];
        Must(world, new ChooseBuilder(lot.Lot, -1, first.Number));
        Assert.Equal(new[] { second }, world.JobsOn(lot.Lot));
        Days(world, FirmEngine.BiddingDays + 1);
        Must(world, new ChooseBuilder(lot.Lot, 0));
        Must(world, new UpgradeLot(lot.Lot, JobWork.Addition, pool));
        Must(world, new CloseSale(lot.Lot, QuickSale.Now));
        Assert.Empty(world.JobsOn(lot.Lot));
    }

    [Theory]
    [InlineData(JobPace.Overtime, 1.2, 1.5)]
    [InlineData(JobPace.DayAndNight, 1.6, 3.0)]
    public void More_money_gets_the_work_done_faster(JobPace pace, double cost, double speed)
    {
        (int Days, Job Job) Run(JobPace wanted)
        {
            GameWorld world = World();
            Holding lot = Buy(world, "house");
            Job job = Ask(world, lot, JobWork.Addition, Extra(world, "side_wing"));
            Assert.Contains("Choose a builder", Do(world, new RushJob(lot.Lot, job.Number, JobPace.Overtime)).Message);
            Must(world, new ChooseBuilder(lot.Lot, 0));
            Money price = job.Price;
            long due = job.Due.DayNumber - world.Today.DayNumber;
            if (wanted != JobPace.Usual)
            {
                RushView offer = EstateReader.One(world, lot.Lot)!.Jobs.Single().Faster.Single(item => item.Pace == wanted);
                Must(world, new RushJob(lot.Lot, job.Number, wanted));
                Assert.Equal(offer.Due, job.Due);
                Assert.Equal(price + offer.Extra, job.Price);
                Assert.InRange(job.Price.Cents / (double)price.Cents, cost - 0.001, cost + 0.001);
                Assert.InRange((job.Due.DayNumber - world.Today.DayNumber) / (double)due, 1 / speed, 1 / speed + 0.03);
                Assert.Contains("already works that fast", Do(world, new RushJob(lot.Lot, job.Number, wanted)).Message);
                Assert.Equal(CommandCode.NotAvailable, Do(world, new RushJob(lot.Lot, job.Number, (JobPace)7)).Code);
            }
            int days = Finish(world, lot);
            Assert.InRange(job.Paid.Cents / (double)job.Price.Cents, 0.95, 1.0001);
            return (days, job);
        }
        int usual = Run(JobPace.Usual).Days, fast = Run(pace).Days;
        Assert.InRange(usual / (double)fast, speed * 0.8, speed * 1.15);
    }

    [Fact]
    public void Going_faster_in_two_steps_costs_as_much_as_in_one()
    {
        GameWorld world = World();
        Holding lot = Buy(world, "house");
        Job job = Ask(world, lot, JobWork.Addition, Extra(world, "side_wing"));
        Must(world, new ChooseBuilder(lot.Lot, 0));
        Money price = job.Price;
        Must(world, new RushJob(lot.Lot, job.Number, JobPace.Overtime));
        Must(world, new RushJob(lot.Lot, job.Number, JobPace.DayAndNight));
        Assert.InRange(job.Price.Cents / (double)price.Cents, 1.599, 1.601);
        Assert.Empty(EstateReader.One(world, lot.Lot)!.Jobs.Single().Faster);
    }

    private static int Extra(GameWorld world, string id) => world.Estate.Map.Extras.FindIndex(extra => extra.Id == id);

    private static JobWork WorkFor(GameWorld world, int extra) => world.Estate.Map.Extras[extra].Outside ? JobWork.Addition : JobWork.Fitting;

    private static void Add(GameWorld world, Holding lot, string id)
    {
        Ask(world, lot, WorkFor(world, Extra(world, id)), Extra(world, id));
        Must(world, new ChooseBuilder(lot.Lot, 0));
        Finish(world, lot);
    }

    [Fact]
    public void A_family_stays_at_home_while_the_house_grows()
    {
        GameWorld world = World();
        Estate estate = world.Estate;
        Holding lot = Buy(world, "house");
        Must(world, new MoveInto(lot.Lot));
        int area = lot.Area, wing = Extra(world, "side_wing");
        Fix comfort = world.PlayerPerson.HomeComfort;
        Money value = estate.ValueOf(lot);
        Job job = Ask(world, lot, JobWork.Addition, wing);
        Money before = Cash(world), fee = world.ExtraFee(lot, wing);
        Must(world, new ChooseBuilder(lot.Lot, 0));
        Assert.Equal(before - fee, Cash(world));
        for (int i = 0; i < 400 && job.State != JobState.Building; i++) Days(world, 1);
        Assert.True(world.PlayerPerson.HomeComfort <= comfort - Fix.FromInt(5));
        Finish(world, lot);
        Assert.True(lot.IsHome);
        Assert.InRange(lot.Area, area * 129 / 100, area * 131 / 100);
        Assert.True(world.PlayerPerson.HomeComfort >= comfort + Fix.FromInt(3));
        Assert.True(estate.ValueOf(lot) > value);
        Assert.Contains("already has", Do(world, new UpgradeLot(lot.Lot, JobWork.Addition, wing)).Message);

        comfort = world.PlayerPerson.HomeComfort;
        area = lot.Area;
        Ask(world, lot, JobWork.Floors, 1);
        Must(world, new ChooseBuilder(lot.Lot, 0));
        Finish(world, lot);
        Assert.True(lot.IsHome);
        Assert.Equal(area * 3 / 2, lot.Area);
        Assert.True(world.PlayerPerson.HomeComfort > comfort);
    }

    /// <summary>The page says what the work adds to the value. On the day it is done the value must rise by that share.</summary>
    [Fact]
    public void The_value_rises_by_what_the_page_promised()
    {
        GameWorld world = World(60_000_000);
        Estate estate = world.Estate;
        Holding lot = Buy(world, "house");
        foreach ((JobWork work, int goal) in new[] { "side_wing", "basement", "pool" }.Select(id => (WorkFor(world, Extra(world, id)), Extra(world, id))).Append((JobWork.Floors, 1)).Append((JobWork.Renovation, 4)))
        {
            UpgradeView promised = EstateReader.One(world, lot.Lot)!.Upgrades.Single(item => item.Work == work && item.Goal == goal);
            double share = promised.Gain.Cents / (double)estate.ValueOf(lot).Cents;
            Ask(world, lot, work, goal);
            Money before = Money.Zero;
            while (world.JobOn(lot.Lot) is { } job)
            {
                // A builder can go bankrupt halfway. Then another one finishes the work.
                if (job.State == JobState.Choosing) Must(world, new ChooseBuilder(lot.Lot, 0));
                before = estate.ValueOf(lot);
                Days(world, 1);
            }
            double rise = estate.ValueOf(lot).Cents / (double)before.Cents - 1;
            Assert.True(rise > share * 0.8 && rise < share * 1.25, $"{work} {goal}: promised {share:P2}, got {rise:P2}");
        }
    }

    /// <summary>In the middle of a big city an old house may be worth less than its ground. What was added must count there too.</summary>
    [Fact]
    public void Buyers_pay_for_what_was_added_even_on_dear_ground()
    {
        GameWorld world = World();
        Estate estate = world.Estate;
        int house = estate.Map.FindBuilding("house"), seen = 0;
        foreach (Holding lot in Enumerable.Range(0, estate.Map.Neighborhoods.Count).SelectMany(n => estate.Lots.In(n)).Select(estate.Of).Where(item => item.Building == house).Select(Estate.Plain))
        {
            Holding nicer = Estate.Plain(lot), wider = Estate.Plain(lot), taller = Estate.Plain(lot), both = Estate.Plain(lot);
            Money value = estate.ValueOf(lot);
            nicer.Quality += Fix.Ratio(1, 100);
            if (estate.ValueOf(nicer) > value) continue;
            seen++;
            estate.Attach(wider, Extra(world, "pool"));
            estate.RaiseHigher(taller, 1);
            estate.Attach(both, Extra(world, "pool"));
            estate.RaiseHigher(both, 1);
            Assert.True(estate.ValueOf(wider) > value);
            Assert.True(estate.ValueOf(taller) > estate.ValueOf(wider));
            Assert.True(estate.ValueOf(both) > estate.ValueOf(taller));
        }
        Assert.True(seen > 10);
    }

    [Fact]
    public void Things_are_added_only_where_they_fit()
    {
        GameWorld world = World();
        Holding flats = Buy(world, "walkup"), hall = Buy(world, "warehouse");
        Assert.Contains("does not fit", Do(world, new UpgradeLot(flats.Lot, JobWork.Addition, Extra(world, "pool"))).Message);
        Assert.Contains("does not fit", Do(world, new UpgradeLot(flats.Lot, JobWork.Addition, Extra(world, "solar"))).Message);
        Assert.Contains("does not fit", Do(world, new UpgradeLot(flats.Lot, JobWork.Fitting, 99)).Message);
        Assert.Contains("does not fit", Do(world, new UpgradeLot(flats.Lot, JobWork.Fitting, -1)).Message);
        Money keep = world.Estate.MonthlyKeep(hall);
        Add(world, hall, "solar");
        Assert.True(world.Estate.MonthlyKeep(hall) < keep * Fix.Ratio(95, 100));
    }

    [Fact]
    public void Tenants_stay_while_something_is_added_and_pay_for_it_later()
    {
        GameWorld world = World();
        Estate estate = world.Estate;
        Holding lot = Buy(world, "house");
        Must(world, new SetLetting(lot.Lot, true, Fix.One, Care.Full, true));
        for (int i = 0; i < 3_000 && lot.Let == 0; i++) Days(world, 1);
        Assert.Equal(1, lot.Let);
        Holding then = Estate.Plain(lot);
        then.Let = 1;
        then.LetRent = lot.LetRent;
        estate.Attach(then, Extra(world, "guest_house"));
        Assert.True((estate.RentNow(then) - estate.RentNow(lot)).Cents < 100);
        Assert.True(estate.FullRent(then) > estate.FullRent(lot) * Fix.Ratio(115, 100));
        Ask(world, lot, JobWork.Addition, Extra(world, "garage"));
        Must(world, new ChooseBuilder(lot.Lot, 0));
        Must(world, new SetLetting(lot.Lot, true, Fix.One, Care.Full, true));
        Finish(world, lot);
        Assert.True(Estate.HasExtra(lot, Extra(world, "garage")));
        Must(world, new CloseSale(lot.Lot, QuickSale.Now));
        Assert.True(Estate.HasExtra(estate.Find(lot.Lot)!, Extra(world, "garage")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Everything_that_can_be_added_pays_in_some_places_only(bool abroad)
    {
        GameWorld world = World();
        Estate estate = world.Estate;
        for (int extra = 0; extra < estate.Map.Extras.Count; extra++)
        {
            var parts = new List<double>();
            foreach (int n in PlacesOf(estate, abroad))
            {
                foreach (Lot ground in estate.Lots.In(n))
                {
                    Holding lot = Estate.Plain(estate.Of(ground));
                    if (!estate.CanAdd(lot, extra)) continue;
                    Holding then = Estate.Plain(lot);
                    estate.Attach(then, extra);
                    parts.Add((double)(estate.ValueOf(then) - estate.ValueOf(lot)).Cents / (world.ExtraPrice(lot, extra) + world.ExtraFee(lot, extra)).Cents);
                }
            }
            parts.Sort();
            string name = estate.Map.Extras[extra].Name + " " + string.Join(" ", new[] { 5, 25, 50, 75, 95 }.Select(p => parts[parts.Count * p / 100].ToString("0.00")));
            output.WriteLine(name);

            // The cities abroad are all large and dear, so more of it pays there, but no better than at home.
            Assert.True((abroad || parts[parts.Count * 5 / 100] < 0.95) && parts[parts.Count * 95 / 100] is > 1.0 and < 1.5, name);
        }
    }

    [Fact]
    public void Upgrades_survive_a_save()
    {
        GameWorld world = World();
        Holding house = Buy(world, "house"), flats = Buy(world, "walkup"), shop = Buy(world, "shop");
        Add(world, shop, "solar");
        Ask(world, house, JobWork.Floors, 1);
        Must(world, new ChooseBuilder(house.Lot, 0));
        Finish(world, house);
        Ask(world, house, JobWork.Addition, Extra(world, "side_wing"));
        Must(world, new ChooseBuilder(house.Lot, 0));
        Ask(world, flats, JobWork.Renovation, 4);
        Must(world, new ChooseBuilder(flats.Lot, 0));
        Days(world, 60);
        var root = new Newtonsoft.Json.Linq.JObject();
        world.Sync(new JsonStateWriter(root));
        GameWorld loaded = GameWorld.Load(world.Seed, Settings, world.Rules, new JsonStateReader(root), world.Log);
        Assert.Equal(world.StateHash(), loaded.StateHash());
        Days(world, 300);
        Days(loaded, 300);
        Assert.Equal(world.StateHash(), loaded.StateHash());
        Assert.Equal(1, loaded.Estate.Find(house.Lot)!.ExtraFloors);
        Assert.True(Estate.HasExtra(loaded.Estate.Find(shop.Lot)!, Extra(world, "solar")));
    }

    /// <summary>Upgrades must pay in some places and not in others. Nowhere may they be free money.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_an_upgrade_is_worth_depends_on_the_place(bool abroad)
    {
        GameWorld world = World();
        Estate estate = world.Estate;
        var nicer = new List<double>();
        var taller = new List<double>();
        foreach (int n in PlacesOf(estate, abroad))
        {
            foreach (Lot ground in estate.Lots.In(n))
            {
                if (ground.Building < 0) continue;
                Holding lot = estate.Of(ground);
                Holding Plain() => new() { Lot = lot.Lot, Building = lot.Building, Area = lot.Area, Quality = lot.Quality, Condition = lot.Condition };
                double value = estate.ValueOf(Plain()).Cents;
                for (int finish = Estate.FinishOf(lot) + 1; finish < Estate.Finishes; finish++)
                {
                    Holding then = Plain();
                    estate.Improve(then, finish, Fix.One, Fix.One);
                    nicer.Add((estate.ValueOf(then).Cents - value - world.RenovationPrice(lot, finish).Cents) / value);
                }
                int most = estate.FloorsLeft(lot);
                if (most == 0) continue;
                Holding high = Plain();
                estate.RaiseHigher(high, most);
                taller.Add((estate.ValueOf(high).Cents - value - (world.FloorPrice(lot, most) + world.FloorFee(lot, most)).Cents) / value);
            }
        }
        foreach (List<double> all in new[] { nicer, taller })
        {
            all.Sort();
            output.WriteLine($"{(double)all.Count(x => x > 0) / all.Count:0.000} {all[all.Count * 95 / 100]:0.000}");
            Assert.InRange((double)all.Count(x => x > 0) / all.Count, 0.35, abroad ? 0.90 : 0.80);
            Assert.InRange(all[all.Count * 95 / 100], 0.03, abroad ? 0.20 : 0.18);
        }
    }

    [Fact]
    public void What_was_built_shows_in_the_picture()
    {
        foreach (BuildingKind kind in Settings.Map!.Buildings.Where(kind => Settings.Map!.Uses[kind.Use].Id != "industry"))
        {
            for (int number = 0; number < 4; number++)
            {
                string plain = CitySprites.Pick(kind.Id, number), tall = CitySprites.Pick(kind.Id, number, true);
                Assert.Equal(plain.Replace(kind.Id, kind.Id + "_tall"), tall);
                Assert.True(CitySprites.Of(tall).Y > CitySprites.Of(plain).Y, tall);
            }
        }
        Assert.Equal(CitySprites.Pick("warehouse", 1), CitySprites.Pick("warehouse", 1, true));

        // A side wing and a pool show too, alone and together with another story.
        foreach (string id in new[] { "side_wing", "pool" })
        {
            foreach (int kind in Settings.Map!.Extras.Single(extra => extra.Id == id).Kinds)
            {
                string name = Settings.Map!.Buildings[kind].Id;
                bool pool = Settings.Map!.Extras.Single(extra => extra.Id == "pool").Suits(kind);
                Assert.Equal(name + (id == "pool" ? "_pool-0" : "_wide-0"), CitySprites.Pick(name, 0, false, id == "side_wing", id == "pool"));
                Assert.Equal(name + "_tall_wide" + (pool ? "_pool" : "") + "-0", CitySprites.Pick(name, 0, true, true, pool));
            }
        }
    }
}
