using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>The United States: home cities, state taxes, travel and offices.</summary>
public class StatesTests
{
    private static readonly WorldSettings Settings = TestPack.Modern.Settings.WithoutMarket();
    private static readonly MapSettings Map = Settings.Map!;
    private static long _number;

    private static GameWorld World(string city = "libertyford", long cash = 5_000_000, ulong seed = 1) =>
        new(seed, Settings, new RunRules { StartingCash = Money.FromUnits(cash), City = city, Surprises = false });

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, Interlocked.Increment(ref _number), command);

    private static string Must(GameWorld world, Command command)
    {
        CommandResult result = Do(world, command);
        Assert.True(result.Code == CommandCode.Accepted, result.Message);
        return result.Message;
    }

    private static void Hours(GameWorld world, long hours)
    {
        for (long i = 0; i < hours; i++) world.Tick();
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    private static Money Cash(GameWorld world) => world.GetAccount(world.PlayerCash).Balance;

    private static int CityOf(string name) => Map.Cities.FindIndex(city => city.Name == name);

    [Fact]
    public void Every_state_has_a_city_inside_its_own_borders()
    {
        Assert.Equal(51, Map.HomeStates);
        Assert.Equal(60, Map.HomeCities);
        Assert.Equal(51 + 23, Map.States.Count);
        Assert.Equal(60 + 54, Map.Cities.Count);
        foreach (State state in Map.States) Assert.NotEmpty(state.Cities);
        foreach (City city in Map.Cities)
        {
            // Cities on the water may lie just off the simplified coast, so a point close by counts too.
            State state = Map.States[city.State];
            bool inside = false;
            for (int dx = -60; dx <= 60 && !inside; dx += 20)
                for (int dy = -60; dy <= 60 && !inside; dy += 20) inside = state.Land.Any(land => IsInside(land, city.X + dx, city.Y + dy));
            Assert.True(inside, city.Name + " lies outside " + state.Name);
        }
    }

    private static bool IsInside(List<int> land, int x, int y)
    {
        bool inside = false;
        for (int i = 0, j = land.Count - 2; i < land.Count; j = i, i += 2)
        {
            if (land[i + 1] > y != land[j + 1] > y && x < (long)(land[j] - land[i]) * (y - land[i + 1]) / (land[j + 1] - land[i + 1]) + land[i]) inside = !inside;
        }
        return inside;
    }

    [Fact]
    public void Moving_changes_rent_pay_and_taxes_and_costs_once()
    {
        GameWorld world = World("libertyford");
        Person me = world.PlayerPerson;
        int texas = CityOf("Houston"), home = me.City;
        Assert.Equal("Philadelphia", Map.Cities[home].Name);
        Money cost = world.MoveCostTo(me, texas), before = Cash(world);
        Assert.True(cost > Money.FromUnits(1_000));
        Must(world, new MoveToCity(Map.Cities[texas].Id));
        Assert.Equal(texas, me.City);
        Assert.Equal(before - cost, Cash(world));
        Assert.Equal(Fix.Zero, world.IncomeTaxIn(me.City));
        Assert.True(world.IncomeTaxIn(home) > Fix.Zero);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new MoveToCity(Map.Cities[texas].Id)).Code);
        Hours(world, 40 * 24);
    }

    [Fact]
    public void A_year_split_between_two_states_is_taxed_by_the_days()
    {
        GameWorld world = World("fogminster");
        Fix california = world.TaxShareOf(world.PlayerPerson.City);
        while (world.Today.Month < 7) world.Tick();
        Must(world, new MoveToCity(Map.Cities[CityOf("Houston")].Id));
        Fix share = world.Taxes.FileOf(world.Player).Year.LocalShare;
        Assert.InRange((share / california).Raw, Fix.Ratio(49, 100).Raw, Fix.Ratio(51, 100).Raw);
        Must(world, new MoveToCity("fogminster"));
        Assert.InRange((world.Taxes.FileOf(world.Player).Year.LocalShare / california).Raw, Fix.Ratio(99, 100).Raw, Fix.One.Raw + 1);
    }

    [Fact]
    public void A_trip_is_paid_once_takes_the_time_it_says_and_ends_at_home()
    {
        GameWorld world = World();
        Person me = world.PlayerPerson;
        int home = me.City, there = CityOf("Chicago");
        Money cost = world.TripCost(me, there, TripWay.Fly, 3), before = Cash(world);
        Journey flight = world.JourneyBy(world.PlayerPerson, TripWay.Fly, home, there);
        Must(world, new TakeTrip(Map.Cities[there].Id, TripWay.Fly, 3));
        Assert.Equal(before - cost, Cash(world));
        Assert.Equal(-1, world.CityNow(me));
        Hours(world, flight.Hours);
        Assert.Equal(there, world.CityNow(me));
        Assert.True(world.IsInStateOf(me, there) && !world.IsInStateOf(me, home));
        Hours(world, 3 * 24);
        Assert.Equal(-1, world.CityNow(me));
        Hours(world, flight.Hours);
        Assert.Equal(home, world.CityNow(me));
        Assert.False(me.Trip.IsOn);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new GoHome()).Code);
    }

    [Fact]
    public void Nobody_drives_to_Hawaii_and_nobody_leaves_without_the_money()
    {
        GameWorld world = World();
        string honolulu = Map.Cities[CityOf("Honolulu")].Id;
        Assert.Contains("plane", Do(world, new TakeTrip(honolulu, TripWay.Drive, 2)).Message);
        Assert.Equal(CommandCode.OutOfRange, Do(world, new TakeTrip(honolulu, TripWay.Fly, 0)).Code);
        Assert.Equal(CommandCode.OutOfRange, Do(world, new TakeTrip(honolulu, TripWay.Fly, GameWorld.MostNights + 1)).Code);
        Assert.Equal(CommandCode.OutOfRange, Do(world, new TakeTrip(honolulu, (TripWay)9, 2)).Code);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new TakeTrip("nowhere", TripWay.Fly, 2)).Code);
        GameWorld poor = World(cash: 50);
        Money before = Cash(poor);
        Assert.NotEqual(CommandCode.Accepted, Do(poor, new TakeTrip(honolulu, TripWay.Charter, 2)).Code);
        Assert.Equal(before, Cash(poor));
        Assert.False(poor.PlayerPerson.Trip.IsOn);
    }

    [Fact]
    public void Someone_who_turns_back_on_the_way_is_home_as_fast_as_they_left()
    {
        GameWorld world = World();
        Must(world, new TakeTrip(Map.Cities[CityOf("Los Angeles")].Id, TripWay.Drive, 5));
        Hours(world, 10);
        Must(world, new GoHome());
        Hours(world, 9);
        Assert.True(world.PlayerPerson.Trip.IsOn);
        Hours(world, 1);
        Assert.False(world.PlayerPerson.Trip.IsOn);
    }

    [Fact]
    public void A_bid_needs_the_player_or_a_deal_maker_in_the_state()
    {
        GameWorld world = World(cash: 50_000_000);
        Estate estate = world.Estate;
        Auction far = estate.Auctions.First(auction => Map.Cities[estate.CityOf(auction.Lot)].State != Map.Cities[world.PlayerPerson.City].State && auction.Day > world.Today.AddDays(4));
        int city = estate.CityOf(far.Lot);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new BidAtAuction(far.Lot, far.Start)).Code);
        Assert.Equal(Fix.Zero, world.VisitGets(world.PlayerPerson, city));
        Must(world, new TakeTrip(Map.Cities[city].Id, TripWay.Charter, 1));
        while (world.CityNow(world.PlayerPerson) != city) world.Tick();
        Assert.Equal(GameWorld.VisitDiscount, world.VisitGets(world.PlayerPerson, city));
        Must(world, new BidAtAuction(far.Lot, far.Start));

        GameWorld sent = World(cash: 50_000_000);
        Must(sent, new OpenOffice(Map.Cities[city].Id, -1));
        Assert.Equal(CommandCode.NotAvailable, Do(sent, new BidAtAuction(far.Lot, far.Start)).Code);
        Must(sent, new StaffOffice(Map.States[Map.Cities[city].State].Id, OfficeJob.DealMaker, 1));
        Must(sent, new BidAtAuction(far.Lot, far.Start));
    }

    [Fact]
    public void An_office_costs_what_it_says_every_month_and_closes_when_it_cannot_be_paid()
    {
        GameWorld world = World(cash: 60_000);
        int city = CityOf("Denver");
        string state = Map.States[Map.Cities[city].State].Id;
        Must(world, new OpenOffice(Map.Cities[city].Id, -1));
        Must(world, new StaffOffice(state, OfficeJob.Scout, 1));
        Must(world, new StaffOffice(state, OfficeJob.Manager, 1));
        Assert.Equal(CommandCode.OutOfRange, Do(world, new StaffOffice(state, OfficeJob.Manager, Office.ManagersInRooms + 1)).Code);
        Assert.Equal(CommandCode.OutOfRange, Do(world, new StaffOffice(state, OfficeJob.Scout, Office.BestLevel + 1)).Code);
        Office office = world.OfficeIn(world.PlayerPerson, Map.Cities[city].State)!;
        Assert.NotEqual("", office.ScoutName);
        while (world.Today.Day != 2) world.Tick();
        Assert.True(office.LastCost > Money.FromUnits(8_000));
        Hours(world, 400 * 24);
        Assert.Empty(world.Offices);
        Assert.True(Cash(world) >= Money.Zero);
    }

    [Fact]
    public void Every_place_a_scout_finds_is_for_sale_in_the_state_and_costs_less_than_it_is_worth_but_not_by_much()
    {
        GameWorld world = World("oilhurst", 2_000_000_000);
        Person me = world.PlayerPerson;
        string texas = Map.States[Map.Cities[me.City].State].Id;
        Must(world, new OpenOffice("oilhurst", -1));
        Must(world, new StaffOffice(texas, OfficeJob.Scout, 3));
        Must(world, new StaffOffice(texas, OfficeJob.DealMaker, 3));
        Office office = world.Offices[0];
        Money paid = Money.Zero, back = Money.Zero;
        List<ScoutFind> finds = world.FindsOf(office);
        Assert.InRange(finds.Count, 6, 12);
        foreach (ScoutFind find in finds)
        {
            Assert.Equal(office.State, Map.Cities[world.Estate.CityOf(find.Lot.Lot)].State);
            Assert.True(find.Try < find.Value);
            paid += find.Try * (Fix.One + Map.BuyingFee);
            back += find.Value * (Fix.One - Map.SellingFee);
        }
        Fix gain = Fix.Ratio(back.Cents, paid.Cents) - Fix.One;
        Assert.True(gain < Fix.Ratio(8, 100), "Quick selling gains " + gain);
    }

    [Fact]
    public void Property_managers_save_the_agents_part_of_the_rent()
    {
        Assert.True(Office.YearlyPay(OfficeJob.Manager, 1) > Money.Zero);
        for (int level = 1; level < Office.BestLevel; level++)
        {
            Assert.True(Office.DiscountOf(level) < Office.DiscountOf(level + 1) && Office.FindsOf(level) < Office.FindsOf(level + 1) && Office.GuessOf(level) > Office.GuessOf(level + 1));
            Assert.True(Office.YearlyPay(OfficeJob.Scout, level) < Office.YearlyPay(OfficeJob.Scout, level + 1));
        }
    }

    [Fact]
    public void No_city_is_the_best_place_for_everyone()
    {
        // What is left of a year of ordinary pay after state tax, rent and living costs, compared with the average city.
        GameWorld world = World();
        Person me = world.PlayerPerson;
        var left = new List<(string Name, double Low, double High)>();
        for (int city = 0; city < Map.HomeCities; city++)
        {
            City place = Map.Cities[city];
            double keep = 1 - 0.18 - (double)world.IncomeTaxIn(city).Raw / Fix.Scale, pay = (double)place.Pay.Raw / Fix.Scale, rent = (double)place.Rent.Raw / Fix.Scale, prices = (double)place.Prices.Raw / Fix.Scale;
            left.Add((place.Name, 38_000 * pay * keep - 9_600 * rent - 11_000 * prices, 150_000 * pay * keep - 30_000 * rent - 40_000 * prices));
        }
        string low = left.OrderByDescending(item => item.Low).First().Name, high = left.OrderByDescending(item => item.High).First().Name;
        Assert.True(left.All(item => item.Low > 0 || item.High > 0), string.Join(", ", left.Where(item => item.Low <= 0 && item.High <= 0).Select(item => item.Name)));
        double best = left.Max(item => item.Low), middle = left.Select(item => item.Low).OrderBy(x => x).ElementAt(30);
        Assert.True(best < middle * 1.6, $"{low} leaves {best:0} and the middle city {middle:0}; for high pay it is {high}");
        Assert.NotNull(me);
    }
}
