using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;
using Tycoon.Sim.Tax;
using Tycoon.Sim.World;
using Xunit;
using Xunit.Abstractions;

namespace Tycoon.Tests;

/// <summary>Buildings, taxes, trips and offices in other countries.</summary>
public class AbroadTests(ITestOutputHelper output)
{
    private static readonly WorldSettings Settings = TestPack.Modern.Settings;
    private static readonly MapSettings Map = Settings.Map!;
    private static long _number;

    private static GameWorld World(long cash = 50_000_000, ulong seed = 1) =>
        new(seed, Settings, new RunRules { StartingCash = Money.FromUnits(cash), Surprises = false });

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, Interlocked.Increment(ref _number), command);

    private static string Must(GameWorld world, Command command)
    {
        CommandResult result = Do(world, command);
        Assert.True(result.Accepted, result.Message);
        return result.Message;
    }

    private static void Hours(GameWorld world, long hours)
    {
        for (long i = 0; i < hours; i++) world.Tick();
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    private static Money Cash(GameWorld world) => world.GetAccount(world.PlayerCash).Balance;
    private static int CityOf(string id) => Map.FindCity(id) is int city && city >= 0 ? city : throw new ArgumentException(id);
    private static double Of(Fix value) => (double)value.Raw / Fix.Scale;

    private static IEnumerable<Holding> LotsIn(GameWorld world, int city) =>
        Enumerable.Range(Map.Cities[city].First, MapSettings.PerCity).SelectMany(n => world.Estate.Lots.In(n)).Select(lot => world.Estate.Of(lot));

    private static Holding Buy(GameWorld world, string city, Func<Holding, bool> wanted, Money? borrow = null)
    {
        Holding lot = LotsIn(world, CityOf(city)).First(item => item.Owner == null && world.Estate.AuctionOf(item.Lot) == null && !world.IsWorkedOn(item.Lot) && world.Estate.ListingOf(item).Asking < Cash(world) * Fix.Ratio(1, 3) && wanted(item));
        Must(world, new BuyLot(lot.Lot, world.Estate.ListingOf(lot).Asking, borrow ?? Money.Zero, borrow == null ? 0 : 30, false));
        return world.Estate.Find(lot.Lot)!;
    }

    [Fact]
    public void Each_country_has_cities_money_and_outlines()
    {
        Assert.Equal(23, Map.Nations.Count);
        Assert.Equal(54, Map.Cities.Count - Map.HomeCities);
        Assert.Contains(Map.Nations, nation => Map.States[nation.State].Name == "China");
        foreach (Nation nation in Map.Nations)
        {
            Assert.Contains(Settings.Contracts!.Countries, country => country.Id == nation.Money);
            Assert.NotEmpty(nation.WorldLand);
            Assert.NotEmpty(Map.States[nation.State].Cities);
        }
        for (int city = 0; city < Map.Cities.Count; city++) Assert.Equal(city >= Map.HomeCities, Map.IsAbroad(city));
        Assert.Equal(Map.Neighborhoods.Count, Map.Neighborhoods.Select((place, index) => (place.City, place.Name)).Distinct().Count());
    }

    [Theory]
    [InlineData("berlin", "munich", 313)]
    [InlineData("london", "sydney", 10_560)]
    [InlineData("tokyo", "sao_paulo", 11_500)]
    [InlineData("toronto", "vancouver", 2_090)]
    public void Miles_go_around_the_globe(string from, string to, int miles)
    {
        Assert.InRange(Map.MilesBetween(CityOf(from), CityOf(to)), (int)(miles * 0.97), (int)(miles * 1.03));
        Assert.Equal(Map.MilesBetween(CityOf(from), CityOf(to)), Map.MilesBetween(CityOf(to), CityOf(from)));
    }

    [Fact]
    public void Every_neighborhood_has_real_street_names_and_no_address_twice()
    {
        GameWorld world = World();
        for (int n = Map.FirstAbroad; n < Map.Neighborhoods.Count; n++)
        {
            Nation nation = Map.NationOf(Map.Neighborhoods[n].City)!;
            List<string> addresses = world.Estate.Lots.In(n).Select(lot => lot.Address).ToList();
            Assert.Equal(addresses.Count, addresses.Distinct().Count());
            Assert.All(addresses, address => Assert.Contains(nation.Streets, street => nation.NumberAfter ? address.StartsWith(street + " ", StringComparison.Ordinal) : address.EndsWith(" " + street, StringComparison.Ordinal)));
        }
    }

    [Fact]
    public void A_building_is_worth_what_its_money_is_worth()
    {
        GameWorld world = World();
        int city = CityOf("munich"), town = Map.Cities[city].First;
        Country euro = world.MoneyOf(Map.NationOf(city)!)!;
        for (int days = 0; days < 200; days++)
        {
            Hours(world, 24);
            Economy economy = world.Estate.Market.EconomyOf(city);
            if (world.Hour >= 9) continue;
            Assert.True(world.Estate.Market.Of(town, 0).Price > Fix.Zero && economy.Rate > Fix.Zero);
        }
        Assert.NotEqual(Fix.One, world.Estate.Market.EconomyOf(city).Rate);
        Assert.InRange(Of(world.Estate.Market.EconomyOf(city).Rate) / Of(world.Contracts.Foreign.Level(euro.Index)), 0.95, 1.05);
        Assert.Equal(1.0, Of(world.Estate.Market.EconomyOf(CityOf("dubai")).Rate), 9);
    }

    [Fact]
    public void Rent_is_taxed_there_and_counts_at_home()
    {
        GameWorld world = World();
        Holding lot = Buy(world, "munich", item => item.Building >= 0 && world.Estate.FullRent(item) * Fix.FromInt(12) > world.Estate.ValueOf(item) * Fix.Ratio(6, 100));
        Must(world, new SetLetting(lot.Lot, true, Fix.One, Care.Full, true));
        TaxYear year = world.Taxes.FileOf(world.Player).Year;
        for (int days = 0; days < 330 && (year.AbroadProfitTax == Money.Zero || world.Today.Year == 2027 && world.Today.Month < 11); days++) Hours(world, 24);
        Assert.True(year.AbroadProfit > Money.Zero, "No profit was made.");
        Assert.InRange((year.AbroadProfit * Map.NationOf(CityOf("munich"))!.RentTax - year.AbroadProfitTax).Cents, -12, 12);
        Money credit = TaxMath.CreditFor(world.Taxes.Rules, year);
        Assert.True(credit > Money.Zero && credit <= year.AbroadProfitTax);
        Assert.True(year.AbroadProfit <= year.PassedProfit);
    }

    [Fact]
    public void Tax_paid_abroad_never_costs_or_saves_more_than_the_tax_at_home()
    {
        TaxRules rules = World().Taxes.Rules;
        TaxYear Year(long rent, long taken, long gain = 0, long gainTaken = 0) => new()
        {
            Wages = Money.FromUnits(90_000), PassedProfit = Money.FromUnits(rent), AbroadProfit = Money.FromUnits(rent), AbroadProfitTax = Money.FromUnits(taken),
            LongGains = Money.FromUnits(gain), AbroadLongGains = Money.FromUnits(gain), AbroadGainsTax = Money.FromUnits(gainTaken),
        };
        Money none = TaxMath.Work(rules, Year(0, 0)).Federal, full = TaxMath.Work(rules, Year(50_000, 0)).Federal;
        Assert.Equal(full - Money.FromUnits(5_000), TaxMath.Work(rules, Year(50_000, 5_000)).Federal);

        // A country that takes more than home would: nothing is owed on that income, and nothing comes back.
        Assert.Equal(none, TaxMath.Work(rules, Year(50_000, 45_000)).Federal);
        Assert.Equal(TaxMath.Work(rules, Year(50_000, 0)).Local, TaxMath.Work(rules, Year(50_000, 45_000)).Local);
        Assert.Equal(none, TaxMath.Work(rules, Year(0, 0, 100_000, 60_000)).Federal);
        Assert.True(TaxMath.Work(rules, Year(0, 0, 100_000, 5_000)).Federal > none);
    }

    [Fact]
    public void A_gain_is_taxed_there_when_the_building_is_sold()
    {
        GameWorld world = World();
        Holding lot = Buy(world, "london", item => item.Building >= 0);
        Money bought = Money.FromCents(lot.Paid.Cents / 3);
        lot.Paid = bought;
        Money before = Cash(world);
        Must(world, new CloseSale(lot.Lot, QuickSale.Now));
        TaxYear year = world.Taxes.FileOf(world.Player).Year;
        Assert.True(year.AbroadShortGains > Money.Zero);
        Assert.Equal(year.AbroadShortGains * Map.NationOf(CityOf("london"))!.GainTax, year.AbroadGainsTax);
        Assert.Equal(year.ShortGains, year.AbroadShortGains);
        Assert.True(Cash(world) > before);
        Hours(world, 24);
    }

    [Fact]
    public void Nobody_lives_or_works_abroad_yet()
    {
        GameWorld world = World();
        Holding home = Buy(world, "paris", item => world.Estate.KindOf(item)?.Id is "house" or "townhouse" or "condo_building" or "walk_up" || item.Building >= 0 && Map.Buildings[item.Building].Use == 0);
        Assert.False(Do(world, new MoveInto(home.Lot)).Accepted);
        Assert.False(Do(world, new MoveToCity("paris")).Accepted);
        Assert.False(Do(world, new UseLot(home.Lot, Estate.ForStorage)).Accepted);
        Holding other = LotsIn(world, CityOf("lyon")).First(item => item.Owner == null && item.Building >= 0 && Map.Buildings[item.Building].Use == 0 && world.Estate.ListingOf(item).ForSale);
        Assert.False(Do(world, new BuyLot(other.Lot, world.Estate.ListingOf(other).Asking, Money.Zero, 0, true)).Accepted);
        Assert.Throws<ArgumentException>(() => new GameWorld(1, Settings, new RunRules { City = "paris" }));
        Assert.True(world.PlayerPerson.City < Map.HomeCities);
    }

    [Fact]
    public void Banks_lend_less_abroad_and_want_more_for_it()
    {
        GameWorld world = World(400_000);
        Money price = Money.FromUnits(500_000);
        Holding Lot(string city) => LotsIn(world, CityOf(city)).First(item => item.Building >= 0 && Map.Buildings[item.Building].Use == 0);
        CreditOffer at = world.MortgageFor(world.PlayerPerson, Lot("austin"), price, 30, false), abroad = world.MortgageFor(world.PlayerPerson, Lot("berlin"), price, 30, false);
        output.WriteLine($"{at.Most} at {at.Rate}, abroad {abroad.Most} at {abroad.Rate}");
        Assert.True(abroad.Most <= at.Most && abroad.Rate > at.Rate);
    }

    [Fact]
    public void A_trip_there_goes_by_plane_and_lets_the_player_bid()
    {
        GameWorld world = World();
        int home = world.PlayerPerson.City, tokyo = CityOf("tokyo");
        Assert.False(world.JourneyBy(world.PlayerPerson, TripWay.Drive, home, tokyo).IsPossible);
        Assert.False(Do(world, new TakeTrip("tokyo", TripWay.Drive, 2)).Accepted);
        Journey flight = world.JourneyBy(world.PlayerPerson, TripWay.Fly, home, tokyo);
        Assert.InRange(flight.Hours, 14, 24);
        Assert.InRange(flight.Cost.Cents, 40_000, 300_000);
        Must(world, new TakeTrip("tokyo", TripWay.Fly, 3));
        Hours(world, flight.Hours + 1);
        Assert.Equal(tokyo, world.CityNow(world.PlayerPerson));
        Assert.True(world.IsInStateOf(world.PlayerPerson, CityOf("osaka")));
        Assert.False(world.IsInStateOf(world.PlayerPerson, CityOf("seoul")));
        Assert.Equal(GameWorld.VisitDiscount, world.VisitGets(world.PlayerPerson, CityOf("osaka")));
        Hours(world, 24 * 5);
        Assert.Equal(home, world.CityNow(world.PlayerPerson));
    }

    [Fact]
    public void An_office_there_costs_what_people_earn_there()
    {
        GameWorld world = World();
        Money at(string city) => world.OfficePay(OfficeJob.Manager, 1, CityOf(city));
        Assert.True(at("mumbai") < at("austin") && at("austin") < at("zurich"), $"{at("mumbai")}, {at("austin")}, {at("zurich")}");
        Must(world, new OpenOffice("warsaw", -1));
        string id = Map.StateOf(CityOf("warsaw")).Id;
        Must(world, new StaffOffice(id, OfficeJob.DealMaker, 3));
        Must(world, new StaffOffice(id, OfficeJob.Scout, 2));
        Office office = world.OfficeIn(world.PlayerPerson, Map.Cities[CityOf("krakow")].State)!;
        Nation poland = Map.NationOf(CityOf("warsaw"))!;
        Assert.Contains(poland.Owners, name => office.DealMakerName.EndsWith(" " + name, StringComparison.Ordinal));
        Assert.Contains(poland.FirstNames, name => office.DealMakerName.StartsWith(name + " ", StringComparison.Ordinal));
        Assert.Equal(Office.DiscountOf(3), world.VisitGets(world.PlayerPerson, CityOf("krakow")));
        Assert.All(world.FindsOf(office), find => Assert.Equal(office.State, Map.Cities[world.Estate.CityOf(find.Lot.Lot)].State));
        Hours(world, 24 * 40);
    }

    [Fact]
    public void Builders_there_put_up_a_building()
    {
        GameWorld world = World();
        int kind = Map.FindBuilding("house");
        Holding lot = Buy(world, "melbourne", item => item.Building < 0 && world.Estate.MayBuild(world.Estate.GroundOf(item), kind));
        Must(world, new OrderBuilding(lot.Lot, kind));
        Hours(world, 24 * (FirmEngine.BiddingDays + 1));
        Job job = world.JobOn(lot.Lot)!;
        Assert.Equal(-1, job.Region);
        Assert.InRange(job.Bids.Count, 2, 5);
        List<string> owners = Map.NationOf(CityOf("melbourne"))!.Owners;
        Assert.All(job.Bids, bid => Assert.Contains(owners, name => bid.Name.StartsWith(name + " ", StringComparison.Ordinal)));
        Must(world, new ChooseBuilder(lot.Lot, 0));
        for (int day = 0; day < 700 && world.JobOn(lot.Lot) != null; day++) Hours(world, 24);
        Assert.Equal(kind, lot.Building);
    }

    /// <summary>What a new building is worth less all costs, in parts of the costs, compared with the same at home.</summary>
    [Fact]
    public void Building_is_about_as_good_a_business_as_at_home()
    {
        GameWorld world = World();
        Estate estate = world.Estate;
        var gains = new Dictionary<int, List<double>>();
        for (int n = 0; n < Map.Neighborhoods.Count; n++)
        {
            int nation = Map.NationOf(Map.Neighborhoods[n].City)?.Index ?? -1;
            if (!gains.TryGetValue(nation, out List<double>? list)) gains[nation] = list = new List<double>();
            foreach (Holding lot in estate.Lots.In(n).Where(lot => lot.Building < 0 && !lot.IsGrand).Select(lot => estate.Of(lot)))
            {
                double best = -1;
                for (int kind = 0; kind < Map.Buildings.Count; kind++)
                {
                    if (!estate.MayBuild(estate.GroundOf(lot), kind)) continue;
                    BuildingKind plan = Map.Buildings[kind];
                    double worth = estate.ValueOf(new Holding { Lot = lot.Lot, Building = kind, Area = plan.Area, Quality = Fix.One, Condition = Fix.One }).Cents, cost = world.BuildPrice(lot, kind).Cents + (double)estate.ValueOf(lot).Cents;
                    best = Math.Max(best, worth / cost - 1);
                }
                if (best > -1) list.Add(best);
            }
        }
        double Middle(int nation, double share = 0.5) => gains[nation].Order().ElementAt((int)(gains[nation].Count * share));
        double home = Middle(-1), top = Middle(-1, 0.95);
        output.WriteLine($"home {home:0%} {top:0%} of {gains[-1].Count}");
        foreach (int nation in gains.Keys.Where(key => key >= 0)) output.WriteLine($"{Map.States[Map.Nations[nation].State].Name} {Middle(nation):0%} {Middle(nation, 0.95):0%} of {gains[nation].Count}");
        Assert.All(gains.Keys.Where(key => key >= 0), nation =>
        {
            string name = Map.States[Map.Nations[nation].State].Name;
            Assert.True(Middle(nation) < home + 0.15 && Middle(nation, 0.95) < top + 0.35, $"{name}: {Middle(nation):0%}, {Middle(nation, 0.95):0%}; home {home:0%}, {top:0%}");
        });
    }

    [Fact]
    public async Task A_saved_game_goes_on_the_same_way()
    {
        var game = new LocalGameService(3, TestPack.Modern, new RunRules { StartingCash = Money.FromUnits(50_000_000) });
        Buy(game.World, "singapore", item => item.Building >= 0);
        Buy(game.World, "istanbul", item => item.Building >= 0);
        Hours(game.World, 24 * 40);
        LocalGameService again = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern);
        Assert.Equal(game.World.StateHash(), again.World.StateHash());
        Hours(game.World, 24 * 40);
        Hours(again.World, 24 * 40);
        Assert.Equal(game.World.StateHash(), again.World.StateHash());
        Assert.Equal(2, (await again.GetEstateAsync()).Mine.Count);
    }

    /// <summary>Saves know lots by their numbers, so what was there before other countries keeps its place.</summary>
    [Fact]
    public void Cities_abroad_come_after_everything_at_home()
    {
        Assert.Equal((480, 60, 540), (Map.HomeNeighborhoods, Map.Ranges, Map.FirstAbroad));
        for (int n = 0; n < Map.Neighborhoods.Count; n++)
        {
            Assert.Equal(n >= Map.FirstAbroad, Map.IsAbroad(Map.Neighborhoods[n].City));
            Assert.Equal(n >= 480 && n < 540, Map.IsRange(n));
            if (Map.IsRange(n)) Assert.Equal(n - 480, Map.Neighborhoods[n].City);
        }
    }

    /// <summary>A game from before there were other countries keeps its homes, and what it held in made-up money is the real one now.</summary>
    [Theory]
    [InlineData(27)]
    [InlineData(36)]
    [InlineData(37)]
    public void An_old_game_opens_with_the_new_countries(int format)
    {
        string file = Path.Combine(AppContext.BaseDirectory, "golden", "saves", "format-" + format + ".tycoonsave");
        LocalGameService game = LocalGameService.Open(SaveFile.FromBytes(File.ReadAllBytes(file)), TestPack.Modern);
        GameWorld world = game.World;
        Assert.Empty(Map.Nations.Select(nation => nation.Money).Except(world.Contracts.Foreign.Countries.Select(country => country.Settings.Id)));
        Assert.All(world.Contracts.Contracts, contract => Assert.True(world.Exchange.Listings[contract.Listing].Last > 0));
        foreach (Nation nation in Map.Nations)
        {
            int city = Map.States[nation.State].Cities[0];
            Assert.True(world.Estate.Market.Of(Map.Cities[city].First, 0).Price > Fix.Zero);
            Assert.Equal(Of(world.Contracts.Foreign.Level(world.MoneyOf(nation)!.Index)), Of(world.Estate.Market.EconomyOf(city).Rate), 1);
        }
        if (format == 37)
        {
            // The casino that the player had stands where it stood.
            CasinoGround ground = Assert.Single(world.Grounds);
            Assert.True(ground.Neighborhood < Map.HomeNeighborhoods);
            Assert.Equal((world.Player, true), (world.Firms.Find(ground.Firm)!.Owner!.Value, world.Firms.Find(ground.Firm)!.Kind.IsCasino));
        }
        if (format >= 36) Assert.Contains(world.Estate.Holdings, lot => lot.Owner == world.Player && Map.IsRange(LotMaker.PlaceOf(lot.Lot)) && lot.Herds.Count > 0);
        Hours(world, 24 * 35);
        Assert.Equal(world.StateHash(), LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern).World.StateHash());
    }
}
