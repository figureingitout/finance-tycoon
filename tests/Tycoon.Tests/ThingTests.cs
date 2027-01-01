using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Boats, cars, aircraft, watches, jewelry and art.</summary>
public sealed class ThingTests
{
    private GameWorld _world = TestPack.NewQuietWorld(3, new RunRules { Aging = true, Surprises = false, PlayerName = "Ada Quill", StartingCash = Money.FromUnits(2_000_000_000) });
    private int _asOwner;

    private static ThingsSettings Pack => TestPack.Modern.Settings.Things!;
    private Person Me => _world.PlayerPerson;
    private Family Mine => _world.FamilyOf(_world.Player);
    private Money Cash => _world.GetAccount(_world.PlayerCash).Balance;

    private CommandResult Do(Command command) => _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command);

    private string Ok(Command command)
    {
        CommandResult result = Do(command);
        Assert.True(result.Accepted, command.Kind + ": " + result.Message);
        Assert.Equal(Money.Zero, _world.LedgerSum());
        return result.Message;
    }

    private string No(Command command)
    {
        Money cash = Cash;
        CommandResult result = Do(command);
        Assert.False(result.Accepted, command.Kind);
        Assert.EndsWith(".", result.Message);
        Assert.Equal(cash, Cash);
        return result.Message;
    }

    /// <summary>Gives money until even the dearest thing can be bought.</summary>
    private void GetVeryRich()
    {
        for (int day = 0; day < 40 && Cash < Pack.Kinds.Max(kind => _world.PriceOf(kind)) * Fix.Ratio(3, 2); day++)
        {
            Assert.True(_world.Submit(_world.GameOwner, _world.Actors.LastNumber(_world.GameOwner) + 1, new OwnerAction(OwnerReason.Test, new GiveMoney(_world.Player, GameWorld.MostByHand))).Accepted);
            TestPack.Run(_world, 1);
        }
        Assert.True(Cash > Pack.Kinds.Max(kind => _world.PriceOf(kind)));
    }

    private Thing Bought(string id)
    {
        Ok(new BuyThing(id));
        return _world.Things[^1];
    }

    private void GetMarried()
    {
        while (Mine.Partner == null)
        {
            if (Mine.Candidates.Count > 0) Ok(new AskOut(Mine.Candidates[0].Number));
            else TestPack.Run(_world, 31);
        }
        Ok(new SetFamilyHours(Mine.Partner!.Hours));
        for (int week = 0; week < 80 && _world.WhyNotMarry(Mine).Length > 0; week++)
        {
            Do(new GoOut("walk"));
            TestPack.Run(_world, 7);
        }
        Ok(new Marry("town_hall"));
    }

    [Fact]
    public void Every_thing_has_its_picture_and_something_it_is_good_for()
    {
        Assert.Equal(82, Pack.Kinds.Count);
        foreach (ThingGroup group in Enum.GetValues<ThingGroup>()) Assert.True(Pack.Kinds.Count(kind => kind.Group == group) >= 3, group.ToString());
        foreach (ThingKind kind in Pack.Kinds)
        {
            Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "art", "photo", "thing-" + kind.Id + ".jpg")), kind.Id);
            Assert.True(kind.Comfort > 0 && kind.Keep > Fix.Zero && kind.SellingFee > Fix.Zero, kind.Id);
            Assert.Equal(kind.Group == ThingGroup.Aircraft, kind.Miles > 0);
            Assert.Equal(kind.Group == ThingGroup.Watch || kind.Group == ThingGroup.Jewel, kind.Present > 0);
            if (kind.Rest > 0) Assert.True(kind.Group == ThingGroup.Boat || kind.Group == ThingGroup.Place, kind.Id);
        }
    }

    [Fact]
    public void Everything_can_be_bought_and_sold_and_nobody_gets_rich_by_doing_it_at_once()
    {
        GetVeryRich();
        foreach (ThingKind kind in Pack.Kinds)
        {
            Money before = Cash, worth = _world.NetWorthOf(Me), price = _world.PriceOf(kind);
            Thing thing = Bought(kind.Id);
            Assert.Equal(before - price, Cash);
            Assert.Equal(worth - (price - _world.ValueOf(thing)), _world.NetWorthOf(Me));
            if (kind.OnlyOne) Assert.Contains("only one", No(new BuyThing(kind.Id)));
            Money gets = _world.SalePriceOf(thing);
            Assert.True(gets < price, kind.Id);
            Ok(new SellThing(thing.Number));
            Assert.Equal(before - price + gets, Cash);
            No(new SellThing(thing.Number));
        }
        Assert.Empty(_world.Things);
        No(new BuyThing("moon"));
    }

    [Fact]
    public void Every_group_has_one_dealer_with_a_picture_and_a_business_to_own()
    {
        foreach (ThingGroup group in Enum.GetValues<ThingGroup>()) Assert.Single(Pack.Dealers, dealer => dealer.Groups.Contains(group));
        foreach (DealerKind dealer in Pack.Dealers)
        {
            Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "art", "photo", "dealer-" + dealer.Id + ".jpg")), dealer.Id);
            if (dealer.Business.Length > 0) Assert.NotNull(TestPack.Modern.Settings.Firms!.Find(dealer.Business));
        }
        Assert.Equal("privateoffice", Assert.Single(Pack.Dealers, dealer => dealer.Business.Length == 0).Id);
        Assert.Equal(Pack.Dealers.Count, Pack.Dealers.Select(dealer => dealer.Business).Distinct().Count());
    }

    [Fact]
    public async Task Whoever_owns_a_dealer_pays_less_there_but_cannot_earn_by_it()
    {
        var game = new LocalGameService(3, TestPack.Modern, new RunRules { Surprises = false, StartingCash = Money.FromUnits(4_000_000_000) });
        _world = game.World;
        ThingKind boat = Pack.Find("superyacht")!, car = Pack.Find("sports")!;
        Assert.Equal(_world.PriceOf(boat), _world.PriceFor(Me, boat));
        List<DealerKind> owned = Pack.Dealers.FindAll(dealer => dealer.Business.Length > 0);
        foreach (DealerKind dealer in owned)
        {
            Tycoon.Sim.Firms.FirmKind kind = _world.Firms.Settings.Find(dealer.Business)!;
            Ok(new FoundFirm(kind.Id, _world.Goods.Settings.Regions[0].Id, "Own " + dealer.Id, kind.SiteCost * Fix.FromInt(3), 0));
            Assert.Null(_world.OwnDealer(Me, kind.Id));
        }

        // It counts from the day the first place opens.
        for (int day = 0; day < 400 && owned.Any(dealer => _world.OwnDealer(Me, dealer.Business) == null); day++) TestPack.Run(_world, 1);
        GetVeryRich();
        int cheaper = 0;
        foreach (ThingKind kind in Pack.Kinds)
        {
            Money price = _world.PriceOf(kind), mine = _world.PriceFor(Me, kind), before = Cash;
            Assert.InRange(mine.Cents, price.Cents * 0.899, price.Cents);
            if (kind.OnlyOne) Assert.Equal(price, mine);
            if (mine < price) cheaper++;
            Thing thing = Bought(kind.Id);
            Assert.Equal(before - mine, Cash);
            Assert.Equal(mine, thing.Paid);
            Assert.True(_world.SalePriceOf(thing) < mine, kind.Id);
            Ok(new SellThing(thing.Number));
        }
        Assert.True(cheaper > 20, cheaper + " cheaper");

        ThingsView view = await game.GetThingsAsync();
        Assert.All(view.Dealers, dealer => Assert.Equal(dealer.Business.Length > 0 ? "Own " + dealer.Id : "", dealer.OwnName));
        Assert.True(_world.PriceFor(Me, Pack.Find("island")!) == _world.PriceOf(Pack.Find("island")!));
        Assert.True(view.Find(car.Id)!.OwnPrice < view.Find(car.Id)!.Price);
        Ok(new CloseFirm(view.Dealers.Find(dealer => dealer.Id == "boatdealer")!.OwnFirm));
        Assert.Equal(_world.PriceOf(boat), _world.PriceFor(Me, boat));
        Assert.True(_world.PriceFor(Me, car) < _world.PriceOf(car));
    }

    [Fact]
    public void Nobody_buys_a_yacht_with_the_money_for_a_car()
    {
        var poor = TestPack.NewQuietWorld(3, new RunRules { StartingCash = Money.FromUnits(10_000), Surprises = false });
        CommandResult result = poor.Submit(poor.Player, 1, new BuyThing("megayacht"));
        Assert.False(result.Accepted);
        Assert.Empty(poor.Things);
        Assert.Equal(Money.FromUnits(10_000), poor.GetAccount(poor.PlayerCash).Balance);
    }

    [Fact]
    public void Boats_lose_value_and_cost_money_every_month_and_only_gains_are_taxed()
    {
        Thing boat = Bought("motoryacht");
        ThingKind kind = _world.KindOf(boat);
        Fix left = boat.Left;
        Money year = _world.KeepingCosts(kind) * Fix.FromInt(12);
        Assert.InRange(year.Cents / (double)_world.PriceOf(kind).Cents, 0.095, 0.105);
        Tycoon.Sim.Tax.TaxYear file = _world.Taxes.FileOf(_world.Player).Year;
        Money gains = file.ShortGains + file.LongGains;
        TestPack.Run(_world, 31 * 6);
        Assert.True(boat.Left < left - left * kind.LosesAYear * Fix.Ratio(4, 12));
        Ok(new SellThing(boat.Number));
        file = _world.Taxes.FileOf(_world.Player).Year;
        Assert.Equal(gains, file.ShortGains + file.LongGains);
    }

    [Fact]
    public void Prices_that_collectors_pay_go_up_and_down_but_never_away()
    {
        double sum = 0;
        int fell = 0, rose = 0;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            GameWorld world = TestPack.NewQuietWorld(seed);
            Money[] before = Pack.Kinds.Select(world.PriceOf).ToArray();
            TestPack.Run(world, 365 * 3);
            for (int i = 0; i < Pack.Kinds.Count; i++)
            {
                if (!Pack.Kinds[i].IsCollected) continue;
                double change = world.PriceOf(Pack.Kinds[i]).Cents / (double)before[i].Cents;
                Assert.InRange(change, 0.25, 4);
                if (change < 1) fell++; else rose++;
                sum += Math.Log(change) / 3;
            }
        }
        Assert.True(fell > 10 && rose > 10, fell + " fell, " + rose + " rose");
        Assert.InRange(sum / (fell + rose), 0.0, 0.09);
    }

    [Fact]
    public void A_week_on_the_yacht_and_a_party_help_but_not_every_day()
    {
        Thing car = Bought("sports"), yacht = Bought("superyacht");
        No(new RestOnBoard(car.Number));
        No(new ThrowParty(car.Number));
        TestPack.Run(_world, 30);
        Me.Energy = Fix.FromInt(40);
        Assert.Contains("rested", Ok(new RestOnBoard(yacht.Number)));
        Assert.True(Me.Energy > Fix.FromInt(45));
        Assert.Contains("week off", No(new RestOnBoard(yacht.Number)));
        Fix fame = Me.Reputation;
        Money before = Cash, cost = _world.PartyCost(_world.KindOf(yacht));
        Ok(new ThrowParty(yacht.Number));
        Assert.Equal(before - cost, Cash);
        Assert.True(Me.Reputation > fame);
        No(new ThrowParty(yacht.Number));
        TestPack.Run(_world, GameWorld.DaysBetweenParties);
        Ok(new RestOnBoard(yacht.Number));
        Ok(new ThrowParty(yacht.Number));
    }

    [Fact]
    public void A_week_and_a_party_at_the_house_on_the_Moon()
    {
        GetVeryRich();
        Thing house = Bought("moonhouse"), bottle = Bought("smallbatch");
        No(new RestOnBoard(bottle.Number));
        Assert.StartsWith("A week at Earthrise House", Ok(new RestOnBoard(house.Number)));
        Assert.StartsWith("Your party at Earthrise House", Ok(new ThrowParty(house.Number)));
        Assert.True(_world.ThingComfort(Me) == Fix.FromInt(_world.KindOf(house).Comfort + _world.KindOf(bottle).Comfort));
    }

    [Fact]
    public void An_own_jet_flies_there_in_an_hour_and_a_helicopter_only_to_cities_close_by()
    {
        _world = new GameWorld(3, TestPack.Modern.Settings.OnlyStories(), new RunRules { StartingCash = Money.FromUnits(2_000_000_000), Surprises = false });
        PlaceMap map = new(_world);
        int home = Me.City, far = map.Farthest(home, 7_000), near = map.Nearest(home);
        Assert.False(_world.JourneyBy(Me, TripWay.Own, home, far).IsPossible);
        Assert.Contains("flies that far", No(new TakeTrip(map.IdOf(far), TripWay.Own, 1)));
        Bought("helicopter");
        Assert.True(_world.JourneyBy(Me, TripWay.Own, home, near).IsPossible);
        Assert.False(_world.JourneyBy(Me, TripWay.Own, home, far).IsPossible);
        Bought("longjet");
        Journey flight = _world.JourneyBy(Me, TripWay.Own, home, far);
        Assert.True(flight.IsPossible && flight.Hours == 1);
        Ok(new TakeTrip(map.IdOf(far), TripWay.Own, 1));
        _world.Tick();
        Assert.Equal(far, _world.CityNow(Me));
    }

    /// <summary>What the tests need to know about the map.</summary>
    private sealed class PlaceMap
    {
        private readonly Tycoon.Sim.Property.MapSettings _map;
        public PlaceMap(GameWorld world) { _map = world.Estate.Map; }
        public string IdOf(int city) => _map.Cities[city].Id;
        public int Nearest(int from) => Enumerable.Range(0, _map.Cities.Count).Where(city => city != from).MinBy(city => _map.MilesBetween(from, city));
        public int Farthest(int from, int within) => Enumerable.Range(0, _map.Cities.Count).Where(city => _map.MilesBetween(from, city) <= within).MaxBy(city => _map.MilesBetween(from, city));
    }

    [Fact]
    public void A_ring_is_for_the_person_you_are_married_to_and_selling_it_hurts()
    {
        Thing ring = Bought("diamondring");
        Assert.Contains("married", No(new GiveThing(ring.Number)));
        GetMarried();
        TestPack.Run(_world, 60);
        Mine.Partner!.Closeness = Fix.FromInt(50);
        Assert.Contains("loves it", Ok(new GiveThing(ring.Number)));
        Fix close = Mine.Partner.Closeness;
        Assert.True(close > Fix.FromInt(50));
        No(new GiveThing(ring.Number));
        Assert.Contains("hurt", Ok(new SellThing(ring.Number)));
        Assert.True(Mine.Partner.Closeness < Fix.FromInt(50));
    }

    [Fact]
    public void Heirs_get_the_yacht_at_its_worth_that_day()
    {
        GetMarried();
        Ok(new PlanChild(true, "Bo", "Bea"));
        TestPack.Run(_world, TestPack.Modern.Settings.Family!.AdoptionDays + 1);
        for (int i = 0; i < 2; i++) Assert.True(_world.Submit(_world.GameOwner, ++_asOwner, new OwnerAction(OwnerReason.Test, new AgeFamily(_world.Player, 15))).Accepted);
        Thing yacht = Bought("motoryacht"), painting = Bought("oldmaster");
        while (Me.AgeOn(_world.Today) < 90) Assert.True(_world.Submit(_world.GameOwner, ++_asOwner, new OwnerAction(OwnerReason.Test, new AgeFamily(_world.Player, Math.Min(20, 90 - Me.AgeOn(_world.Today))))).Accepted);
        for (int month = 0; month < 300 && !Mine.IsWaiting && !Mine.IsOver; month++) for (int hour = 0; hour < 31 * 24 && !Mine.IsWaiting && !Mine.IsOver; hour++) _world.Tick();
        Assert.True(Mine.IsWaiting);
        Ok(new ContinueAs(Mine.Children().First().Number));
        Assert.Equal(2, _world.Things.Count);
        Assert.All(_world.Things, thing => Assert.True(thing.Owner == _world.Player && thing.GivenTo.Length == 0));
        Assert.True(painting.Paid >= _world.ValueOf(painting));
        Ok(new SellThing(yacht.Number));
    }

    [Fact]
    public async Task A_saved_run_goes_on_exactly_the_same_and_the_pages_show_what_is_there()
    {
        LocalGameService game = LocalGameService.Open(SaveFile.FromBytes(Start().Save("phone", 1).ToBytes()), TestPack.Modern);
        Assert.True((await game.SubmitAsync(new BuyThing("sailing"))).Accepted);
        Assert.True((await game.SubmitAsync(new BuyThing("landscape"))).Accepted);
        game.Pass(24 * 40);
        var again = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern);
        Assert.Equal(game.World.StateHash(), again.World.StateHash());
        game.Pass(24 * 35);
        again.Pass(24 * 35);
        Assert.Equal(game.World.StateHash(), again.World.StateHash());
        ThingsView view = await again.GetThingsAsync();
        Assert.Equal(new[] { "landscape", "sailing" }, view.Mine.Select(own => own.Offer.Id));
        Assert.Equal(again.World.ThingsWorth(again.World.PlayerPerson), view.Worth);
        Assert.Equal(82, view.Offers.Count);
        Assert.Contains("worth", ThingScreens.Summary(view));
    }

    private static LocalGameService Start() => new(5, TestPack.Modern, new RunRules { StartingCash = Money.FromUnits(50_000_000), Surprises = false });
}
