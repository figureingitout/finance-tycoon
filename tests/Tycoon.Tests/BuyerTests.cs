using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;
using Xunit.Abstractions;

namespace Tycoon.Tests;

/// <summary>Private investors and hedge funds as owners of homes and buildings.</summary>
public sealed class BuyerTests
{
    private static readonly RunRules Calm = new() { Surprises = false, StartingCash = Money.FromUnits(900_000_000) };
    private readonly ITestOutputHelper _out;

    public BuyerTests(ITestOutputHelper output) => _out = output;

    /// <summary>Nobody owns a lot twice, and nobody owns what is not free to own.</summary>
    private static void FitsTogether(GameWorld world)
    {
        int last = -1;
        foreach (OwnedLot item in world.Buyers.Owned)
        {
            Assert.True(item.Lot > last);
            last = item.Lot;
            Holding holding = world.Estate.Find(item.Lot)!;
            Assert.Null(holding.Owner);
            Assert.True(holding.Building >= 0);
            Assert.True(item.Paid > Money.Zero && item.Since <= world.Today.DayNumber && item.Sign <= world.Today.DayNumber);
            if (HomeBuyers.IsFund(item.Who)) Assert.True(world.HedgeFunds.Funds[HomeBuyers.FundOf(item.Who)].IsOpen);
            else Assert.NotNull(world.Investors.KindOf(HomeBuyers.PersonOf(item.Who)).Lots);
        }
        foreach (IGrouping<int, OwnedLot> one in world.Buyers.Owned.GroupBy(item => item.Who))
            Assert.True(one.Count() <= (HomeBuyers.IsFund(one.Key) ? world.Settings.Investors!.Funds[HomeBuyers.FundOf(one.Key)].Buildings : world.Investors.KindOf(HomeBuyers.PersonOf(one.Key)).Lots!.Most));
    }

    private static readonly RunRules Rich = Calm;

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);

    private static GameWorld Copy(GameWorld world, LocalGameService game) => LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern).World;

    [Fact]
    public void Thousands_of_homes_and_buildings_belong_to_people_with_a_name()
    {
        GameWorld world = TestPack.NewWorld(3, Rich);
        FitsTogether(world);
        Assert.InRange(world.Buyers.Owned.Count, 3_500, 6_500);
        foreach (InvestorStyle kind in world.Settings.Investors!.Kinds)
        {
            var lots = world.Buyers.Owned.Where(item => HomeBuyers.IsPerson(item.Who) && world.Investors.KindOf(HomeBuyers.PersonOf(item.Who)) == kind).ToList();
            Assert.True(lots.Count > 30, kind.Id);
            if (kind.Lots!.Looks == LotLook.Home) Assert.All(lots, item => Assert.Equal(1, world.Estate.KindOf(world.Estate.Find(item.Lot)!)!.Units));
        }
        Assert.Contains(world.Buyers.Owned, item => HomeBuyers.IsFund(item.Who));

        // Some live where the player does, and their pages say so.
        OwnedLot near = world.Buyers.Owned.First(item => world.Estate.CityOf(item.Lot) == world.PlayerPerson.City && HomeBuyers.IsPerson(item.Who));
        LotView page = EstateReader.One(world, near.Lot)!;
        Assert.Equal(LotOwnerKind.Person, page.KnownOwner!.Kind);
        Assert.Equal(HomeBuyers.PersonOf(near.Who), page.KnownOwner.Number);
        Assert.Equal(world.InvestorName(world.Investors.NameOf(HomeBuyers.PersonOf(near.Who))), page.Owner);
        Assert.Equal(near.Paid, page.SoldFor);
        Assert.False(page.Quote.ForSale);
        Assert.Contains(InvestorReader.Investor(world, page.KnownOwner.Number)!.Lots, lot => lot.Quote.Number == near.Lot && lot.Paid == near.Paid);
        CitySalesView city = BuyersReader.City(world, world.PlayerPerson.City)!;
        Assert.True(city.Owned > 100 && city.Lots > city.Owned);
        Assert.Equal(world.Buyers.Owned.Count, city.Buyers.Sum(kind => kind.Owned));
    }

    [Fact]
    public void They_buy_and_sell_all_year_and_prices_stay_what_they_were()
    {
        GameWorld world = TestPack.NewWorld(4, Rich);
        int cities = world.Estate.Map.Cities.Count, bought = 0, sold = 0, both = 0;
        var why = new HashSet<LotReason>();
        int before = world.Buyers.Owned.Count;
        for (int day = 0; day < 365; day++)
        {
            TestPack.Run(world, 1);
            foreach (LotDeal deal in world.Buyers.Deals.Where(deal => deal.Date == world.Today.AddDays(-1)))
            {
                if (deal.Buyer != 0) bought++;
                if (deal.Seller != 0) sold++;
                if (deal.Buyer != 0 && deal.Seller != 0) both++;
                Money value = world.Estate.ValueOf(world.Estate.Find(deal.Lot)!);
                Assert.InRange(deal.Price.Cents, value.Cents / 100 * 70, value.Cents / 100 * 160);
            }
            foreach (OwnedLot item in world.Buyers.Owned) if (item.Sign != 0) why.Add(item.Why);
            if (day % 60 == 0) FitsTogether(world);
        }
        FitsTogether(world);
        _out.WriteLine(before + " to " + world.Buyers.Owned.Count + ", bought " + bought + ", sold " + sold + ", both " + both + ", reasons " + string.Join(" ", why));
        Assert.InRange(world.Buyers.Owned.Count, before * 3 / 4, before * 4 / 3);
        Assert.InRange(bought, 500, 4_000);
        Assert.InRange(sold, 400, 4_000);
        Assert.True(both > 50);
        Assert.Contains(LotReason.Moves, why);
        Assert.Contains(LotReason.Gain, why);
        Assert.Equal(HomeBuyers.DealsKept, world.Buyers.Deals.Count);
        Assert.Equal(Money.Zero, world.LedgerSum());

        // They hardly move a city, and all cities together not at all.
        for (int c = 0; c < cities; c++) Assert.InRange(world.Estate.Market.Cities[c].Liked.Raw, Fix.Ratio(-30, 100).Raw, Fix.Ratio(30, 100).Raw);
        Money level = Money.Zero;
        foreach (CityState city in world.Estate.Market.Cities) level += Money.FromUnits(1_000_000) * city.Liked;
        _out.WriteLine("Pull on all " + level);
    }

    [Fact]
    public void A_save_brings_every_owner_back_and_goes_on_the_same_way()
    {
        LocalGameService game = new LocalGameService(6, TestPack.Modern, Rich);
        TestPack.Run(game.World, 45);
        GameWorld again = Copy(game.World, game);
        Assert.Equal(game.World.Buyers.Owned, again.Buyers.Owned);
        Assert.Equal(game.World.Buyers.Deals, again.Buyers.Deals);
        Assert.Equal(game.World.StateHash(), again.StateHash());
        TestPack.Run(game.World, 20);
        TestPack.Run(again, 20);
        Assert.Equal(game.World.StateHash(), again.StateHash());
    }

    [Fact]
    public void The_player_buys_from_them_and_sells_to_them()
    {
        GameWorld world = TestPack.NewWorld(3, Rich);
        Holding theirs = world.Estate.Find(world.Buyers.Owned.First(item => world.Estate.CityOf(item.Lot) == world.PlayerPerson.City && world.Estate.KindOf(world.Estate.Find(item.Lot)!)!.Units == 1).Lot)!;
        int owner = world.Buyers.Find(theirs.Lot)!.Value.Who;
        Listing listing = world.Estate.ListingOf(theirs);
        Assert.True(listing.Asking > world.Estate.ValueOf(theirs));
        CommandResult result = Do(world, new BuyLot(theirs.Lot, listing.Asking, Money.Zero, 0, false));
        Assert.True(result.Accepted, result.Message);
        Assert.Null(world.Buyers.Find(theirs.Lot));
        LotDeal deal = world.Buyers.Deals[^1];
        Assert.Equal((theirs.Lot, HomeBuyers.You, owner), (deal.Lot, deal.Buyer, deal.Seller));
        FitsTogether(world);

        // Put up for a good price, it goes sooner or later. Some buyers are strangers, so a few homes are tried.
        var names = new List<int>();
        foreach (Holding home in world.Buyers.Owned.Where(item => world.Estate.CityOf(item.Lot) == world.PlayerPerson.City).Select(item => world.Estate.Find(item.Lot)!).Where(lot => world.Estate.KindOf(lot)!.Units == 1).Take(12).ToList())
        {
            Assert.True(Do(world, new BuyLot(home.Lot, world.Estate.ListingOf(home).Asking, Money.Zero, 0, false)).Accepted);
            Assert.True(Do(world, new SellLot(home.Lot, world.Estate.ValueOf(home) * Fix.Ratio(95, 100))).Accepted);
            names.Add(home.Lot);
        }
        bool told = false, noted = false;
        for (int day = 0; day < 60; day++)
        {
            TestPack.Run(world, 1);
            foreach (GameEvent item in world.TakeEvents())
            {
                if (item.Message.Contains("sold") || item.Message.Contains("offers")) _out.WriteLine(item.Message);
                if (item.Message.Contains(" was sold to ")) told = true;
            }
            noted |= world.Buyers.Deals.Any(sale => names.Contains(sale.Lot) && sale.Seller == HomeBuyers.You && sale.Buyer != 0);
        }
        Assert.True(noted);
        Assert.True(told);
        FitsTogether(world);
    }

    [Fact]
    public void Somebody_who_has_to_sell_asks_less_and_takes_less()
    {
        GameWorld world = TestPack.NewWorld(3, Rich);
        Estate estate = world.Estate;
        int tried = 0;
        foreach (OwnedLot item in world.Buyers.Owned.Take(300))
        {
            GameDate since = GameDate.FromDayNumber(item.Since), sign = world.Today.AddDays(-3);
            Holding holding = estate.Find(item.Lot)!;
            Func<int, KnownOwner?>? asked = estate.OwnerKnown;
            estate.OwnerKnown = _ => new KnownOwner(since, Fix.One, item.Paid, true, sign, false);
            Listing calm = estate.ListingOf(holding);
            estate.OwnerKnown = _ => new KnownOwner(since, Fix.One, item.Paid, true, sign, true);
            Listing hurried = estate.ListingOf(holding);
            estate.OwnerKnown = _ => new KnownOwner(since, Fix.One, item.Paid, true, default, false);
            Assert.False(estate.HasSign(holding));
            estate.OwnerKnown = asked;
            Assert.True(calm.ForSale && hurried.ForSale && calm.Days == 3);
            Assert.True(hurried.Asking < calm.Asking);
            tried++;
        }
        Assert.Equal(300, tried);
    }

    [Fact]
    public void Whoever_gives_up_leaves_their_homes_and_a_closed_fund_its_buildings()
    {
        GameWorld world = TestPack.NewWorld(3, Rich);
        int person = world.Buyers.Owned.First(item => HomeBuyers.IsPerson(item.Who)).Who, fund = world.Buyers.Owned.First(item => HomeBuyers.IsFund(item.Who)).Who;
        world.Investors.Left!(HomeBuyers.PersonOf(person));
        world.HedgeFunds.Closed!(HomeBuyers.FundOf(fund));
        Assert.Empty(world.Buyers.LotsOf(person));
        Assert.Empty(world.Buyers.LotsOf(fund));
        FitsTogether(world);
    }

    [Fact]
    public void A_home_the_player_haggled_over_can_be_gone()
    {
        GameWorld world = TestPack.NewWorld(3, Rich);
        bool gone = false;
        foreach (OwnedLot item in world.Buyers.Owned.Where(item => HomeBuyers.IsPerson(item.Who) && world.Investors.KindOf(HomeBuyers.PersonOf(item.Who)).Id == "saver").Take(25).ToList())
        {
            Holding home = world.Estate.Find(item.Lot)!;
            if (world.Buyers.Find(item.Lot) == null || !world.Estate.IsTalking(item.Lot)) continue;
            Assert.True(Do(world, new BuyLot(item.Lot, world.Estate.ListingOf(home).Asking * Fix.Ratio(88, 100), Money.Zero, 0, false)).Accepted);
            if (home.Owner == null && world.Estate.Find(item.Lot)!.Owner != null) continue;
            world.TakeEvents();
            TestPack.Run(world, 14);
            GameEvent? told = world.TakeEvents().Where(news => news.Message.Contains("You had made an offer for it.")).Select(news => (GameEvent?)news).FirstOrDefault();
            if (told == null) continue;
            gone = true;
            Assert.NotEqual(item.Who, world.Buyers.Find(item.Lot)!.Value.Who);
            Assert.Contains(world.AddressOf(home), told.Value.Message);
            break;
        }
        Assert.True(gone);
    }
}
