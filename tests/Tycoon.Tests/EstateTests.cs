using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public class EstateTests
{
    private static readonly WorldSettings Settings = TestPack.Modern.Settings.WithoutMarket();
    private static long _number;

    private static GameWorld World(long cash = 5_000_000, ulong seed = 1) =>
        new(seed, Settings, new RunRules { StartingCash = Money.FromUnits(cash), Surprises = false });

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, Interlocked.Increment(ref _number), command);

    private static void Days(GameWorld world, int days)
    {
        for (int i = 0; i < days * 24; i++) world.Tick();
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    private static Money Cash(GameWorld world) => world.GetAccount(world.PlayerCash).Balance;

    /// <summary>The cheapest lot of a kind that is for sale somewhere.</summary>
    private static Holding ForSale(GameWorld world, string kind)
    {
        Estate estate = world.Estate;
        int wanted = estate.Map.FindBuilding(kind);
        Holding? best = null;
        for (int n = 0; n < estate.Map.Neighborhoods.Count; n++)
        {
            foreach (Lot ground in estate.Lots.In(n))
            {
                Holding lot = estate.Of(ground);
                if (lot.Building != wanted || lot.Owner != null || !estate.ListingOf(lot).ForSale || estate.AuctionOf(lot.Lot) != null) continue;
                if (best == null || estate.ValueOf(lot) < estate.ValueOf(best)) best = lot;
            }
        }
        return best!;
    }

    [Fact]
    public void Signs_stay_up_for_three_months_prices_only_come_down_and_the_last_sale_never_changes()
    {
        GameWorld world = World();
        Estate estate = world.Estate;
        for (int hour = 0; hour < 5; hour++) world.Tick(); // The property market begins its day at 4 AM.
        var lots = new List<Holding>();
        for (int n = 0; n < 24; n++) foreach (Lot ground in estate.Lots.In(n)) lots.Add(estate.Of(ground));
        Dictionary<int, (int, Money)> sold = lots.ToDictionary(lot => lot.Lot, lot => estate.LastSaleOf(lot));
        Assert.All(lots, lot => Assert.Equal(lot.Building < 0, sold[lot.Lot].Item1 == 0));
        Assert.All(lots.Where(lot => lot.Building >= 0), lot => Assert.True(sold[lot.Lot].Item1 < 2027 && sold[lot.Lot].Item2 > Money.Zero));

        var before = new Dictionary<int, Listing>();
        int fresh = 0, cuts = 0, most = 0, seen = 0;
        for (int day = 0; day < 200; day++)
        {
            foreach (Holding lot in lots)
            {
                Listing now = estate.ListingOf(lot);
                if (estate.LeasebackOf(lot.Lot) != null || !now.ForSale)
                {
                    Assert.True(now.Days == 0 && now.Cut == Money.Zero);
                    before.Remove(lot.Lot);
                    continue;
                }
                seen++;
                most = System.Math.Max(most, now.Days);
                Assert.InRange(now.Days, 0, 91);
                Assert.True(now.Cut >= Money.Zero && now.Cut * Fix.FromInt(8) < now.Asking);
                if (now.Days == 0) fresh++;
                if (before.TryGetValue(lot.Lot, out Listing last))
                {
                    Assert.Equal(last.Days + 1, now.Days);
                    if (last.Cut == Money.Zero && now.Cut > Money.Zero) cuts++;
                }
                before[lot.Lot] = now;
            }
            Days(world, 1);
        }
        Assert.Equal(91, most);
        Assert.True(fresh > 40 && cuts > 15, fresh + " new, " + cuts + " cuts");
        Assert.InRange(seen / 200.0 / lots.Count, 0.03, 0.06);
        Assert.All(lots.Where(lot => lot.Since == default), lot => Assert.Equal(sold[lot.Lot], estate.LastSaleOf(lot)));
    }

    private static Holding Buy(GameWorld world, string kind, int borrowPercent = 0, bool live = false)
    {
        Holding lot = ForSale(world, kind);
        Money price = world.Estate.ListingOf(lot).Asking;
        CommandResult result = Do(world, new BuyLot(lot.Lot, price, price * Fix.Ratio(borrowPercent, 100), 30, live));
        Assert.True(result.Code == CommandCode.Accepted, result.Message);
        lot = world.Estate.Find(lot.Lot)!;
        Assert.Equal(world.Player, lot.Owner);
        return lot;
    }

    [Fact]
    public void The_same_seed_gives_the_same_80_000_lots_at_home_and_as_many_abroad()
    {
        MapSettings map = Settings.Map!;
        var first = new LotMaker(map, 7, 2027);
        var second = new LotMaker(map, 7, 2027);
        var other = new LotMaker(map, 8, 2027);
        int count = 0, home = 0, same = 0;
        for (int n = map.Neighborhoods.Count - 1; n >= 0; n--) second.In(n);
        for (int n = 0; n < map.Neighborhoods.Count; n++)
        {
            Assert.Equal(first.In(n).Select(lot => (lot.Number, lot.Building, lot.Area, lot.Address, lot.Owner)), second.In(n).Select(lot => (lot.Number, lot.Building, lot.Area, lot.Address, lot.Owner)));
            Assert.Equal(first.In(n).Count, first.In(n).Select(lot => lot.Address).Distinct().Count());
            Assert.All(first.In(n), lot => Assert.Same(lot, first.Find(lot.Number)));

            // No quarter of a block is used twice, and none is forgotten.
            Assert.All(first.In(n).GroupBy(lot => lot.Block), block => Assert.Equal(new[] { 0, 1, 2, 3 }, block.SelectMany(lot => Enumerable.Range(lot.Corner, lot.Size)).Order()));
            count += first.In(n).Count;
            if (n < map.HomeNeighborhoods) home += first.In(n).Count;
            same += first.In(n).Zip(other.In(n)).Count(pair => pair.First.Building == pair.Second.Building && pair.First.Address == pair.Second.Address);
        }
        Assert.InRange(home, 78_000, 84_000);
        Assert.InRange(count - home, 65_000, 84_000);
        Assert.True(same < count / 20);
        Assert.Null(first.Find(-1));
        Assert.Null(first.Find(int.MaxValue));
    }

    [Fact]
    public void Looking_at_a_lot_changes_nothing()
    {
        GameWorld world = World();
        ulong before = world.StateHash();
        ForSale(world, "house");
        Assert.Equal(before, world.StateHash());
        Assert.Empty(world.Estate.Holdings);
    }

    [Fact]
    public void A_house_is_bought_let_and_sold_and_money_adds_up()
    {
        GameWorld world = World();
        Holding lot = ForSale(world, "cottage");
        Money before = Cash(world), price = world.Estate.ListingOf(lot).Asking;
        Assert.Equal(CommandCode.Accepted, Do(world, new BuyLot(lot.Lot, price, Money.Zero, 0, false)).Code);
        lot = world.Estate.Find(lot.Lot)!;
        Assert.Equal(before - price - price * Settings.Map!.BuyingFee, Cash(world));
        Assert.Equal(0, lot.Let);
        Assert.Equal(CommandCode.Accepted, Do(world, new SetLetting(lot.Lot, true, Fix.One, Care.Full, true)).Code);
        Days(world, 100);
        Assert.Equal(1, lot.Let);
        Assert.True(lot.AllRent > Money.Zero && lot.LastRent > lot.LastCosts);

        // Rent is income for tax, without the payroll tax of a job.
        Assert.True(world.Taxes.FileOf(world.Player).Year.PassedProfit > Money.Zero || lot.LossKept > Money.Zero);
        Assert.Equal(CommandCode.Accepted, Do(world, new SellLot(lot.Lot, Estate.Rounded(world.Estate.ValueOf(lot) * Fix.Ratio(90, 100)))).Code);
        Days(world, 60);
        Assert.Null(lot.Owner);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new RepairLot(lot.Lot)).Code);
    }

    [Fact]
    public void An_owner_who_said_no_does_not_talk_for_a_month()
    {
        GameWorld world = World();
        Holding lot = ForSale(world, "house");
        Money asking = world.Estate.ListingOf(lot).Asking;
        CommandResult low = Do(world, new BuyLot(lot.Lot, asking * Fix.Ratio(50, 100), Money.Zero, 0, false));
        Assert.Contains("says no", low.Message);
        Assert.Contains("already gave an answer", Do(world, new BuyLot(lot.Lot, asking * Fix.Ratio(97, 100), Money.Zero, 0, false)).Message);
        Assert.Null(world.Estate.Find(lot.Lot)!.Owner);
        Do(world, new BuyLot(lot.Lot, asking, Money.Zero, 0, false));
        Assert.Equal(world.Player, world.Estate.Find(lot.Lot)!.Owner);
    }

    [Fact]
    public void A_fair_offer_gets_a_price_that_the_owner_keeps_to()
    {
        GameWorld world = World(500_000_000);
        for (int n = 0, countered = 0; countered < 3; n++)
        {
            foreach (Lot ground in world.Estate.Lots.In(n))
            {
                Holding lot = world.Estate.Of(ground);
                if (lot.Owner != null || world.Estate.AuctionOf(lot.Lot) != null) continue;
                Listing sign = world.Estate.ListingOf(lot);
                Do(world, new BuyLot(lot.Lot, sign.Asking * Fix.Ratio(86, 100), Money.Zero, 0, false));
                Money wants = world.Estate.PriceNow(sign);
                if (wants >= sign.Asking) continue;
                countered++;
                Do(world, new BuyLot(lot.Lot, wants - Money.FromUnits(1), Money.Zero, 0, false));
                Assert.Null(world.Estate.Find(lot.Lot)!.Owner);
                Do(world, new BuyLot(lot.Lot, wants, Money.Zero, 0, false));
                Assert.Equal(world.Player, world.Estate.Find(lot.Lot)!.Owner);
                break;
            }
        }
    }

    [Fact]
    public void A_person_can_live_in_their_own_home_and_pays_no_rent()
    {
        GameWorld world = World(1_000_000);
        Holding lot = Buy(world, "house", 0, true);
        Person me = world.PlayerPerson;
        Assert.True(lot.IsHome && me.HomeLot == lot.Lot);
        Assert.Equal(LifeEngine.OwnHomeId, world.Life.LivingChoice(me, 0).Id);
        Assert.Equal(Money.Zero, world.Life.MonthlyCost(me, world.Life.Settings.Living[0], world.Life.LivingChoice(me, 0)));
        Assert.True(world.Life.LivingChoice(me, 0).Comfort > Fix.FromInt(5));
        Days(world, 40);
        Assert.True(lot.DaysLived >= 39);
        Assert.Equal(CommandCode.NotAvailable, Do(world, new SetLetting(lot.Lot, true, Fix.One, Care.Full, true)).Code);
        Do(world, new CloseSale(lot.Lot, QuickSale.Now));
        Assert.False(me.OwnsHome);
        Assert.Equal("couch", world.Life.LivingChoice(me, 0).Id);
    }

    [Fact]
    public void Renting_again_leaves_the_own_home_empty()
    {
        GameWorld world = World(1_000_000);
        Holding lot = Buy(world, "house", 0, true);
        Assert.Equal(CommandCode.Accepted, Do(world, new ChooseLiving("housing", "room")).Code);
        Assert.False(world.PlayerPerson.OwnsHome || lot.IsHome);
        Assert.Equal(CommandCode.Accepted, Do(world, new SetLetting(lot.Lot, true, Fix.One, Care.Full, true)).Code);
    }

    [Fact]
    public void An_unpaid_mortgage_ends_in_an_auction_and_what_is_missing_stays_a_debt()
    {
        GameWorld world = World(3_000_000);
        Holding lot = Buy(world, "walkup", 40);
        Assert.NotEqual(0, lot.Loan);
        CreditAccount loan = world.PlayerPerson.Credit.Find(lot.Loan)!;
        Assert.Equal(CreditKind.Mortgage, loan.Kind);

        // All cash goes into land that brings nothing.
        Do(world, new SetLetting(lot.Lot, false, Fix.One, Care.Full, true));
        lot.Let = 0;
        world.Submit(world.Player, Interlocked.Increment(ref _number), new TransferMoney(world.PlayerCash, world.OutsideAccount, Cash(world)));
        Assert.Equal(Money.Zero, Cash(world));
        Days(world, 145);
        Auction auction = world.Estate.AuctionOf(lot.Lot)!;
        Assert.True(auction.Forced);
        Days(world, 60);
        Assert.Null(lot.Owner);
        Assert.Null(world.PlayerPerson.Credit.Find(loan.Number));
        Assert.DoesNotContain(world.PlayerPerson.Overdue, bill => bill.Account == loan.Number);
    }

    [Fact]
    public void Banks_lend_more_on_a_home_than_on_a_let_house_and_less_without_income()
    {
        GameWorld world = World(1_000_000);
        Holding lot = ForSale(world, "cottage");
        Money price = world.Estate.ListingOf(lot).Asking;
        CreditOffer home = world.MortgageFor(world.PlayerPerson, lot, price, 30, true), let = world.MortgageFor(world.PlayerPerson, lot, price, 30, false);
        Assert.True(home.Approved && let.Approved);
        Assert.True(home.Rate < let.Rate);
        GameWorld poor = World(1_000);
        Assert.False(poor.MortgageFor(poor.PlayerPerson, lot, price, 30, true).Approved);
    }

    [Fact]
    public void The_highest_bidder_pays_a_little_more_than_the_second()
    {
        GameWorld world = World(20_000_000_000);
        Estate estate = world.Estate;
        List<Auction> auctions = estate.Auctions.ToList();
        Assert.InRange(auctions.Count, 50, 180);
        Lot first = estate.Lots.Find(auctions.First(auction => !world.CanBidIn(world.PlayerPerson, estate.CityOf(auction.Lot))).Lot)!;
        Assert.Contains("open an office", Do(world, new BidAtAuction(first.Number, Money.FromUnits(500_000_000))).Message);
        foreach (int state in auctions.Select(auction => estate.Map.Cities[estate.CityOf(auction.Lot)].State).Distinct())
        {
            string city = estate.Map.Cities.First(item => item.State == state).Id;
            Assert.Equal(CommandCode.Accepted, Do(world, new OpenOffice(city, -1)).Code);
            Assert.Equal(CommandCode.Accepted, Do(world, new StaffOffice(estate.Map.States[state].Id, OfficeJob.DealMaker, 1)).Code);
        }
        foreach (Auction auction in auctions) Assert.Equal(CommandCode.Accepted, Do(world, new BidAtAuction(auction.Lot, estate.ValueOf(estate.Find(auction.Lot)!) * Fix.FromInt(2))).Code);
        var values = auctions.ToDictionary(auction => auction.Lot, auction => estate.ValueOf(estate.Find(auction.Lot)!));
        Days(world, 32);
        int won = 0;
        foreach (Auction auction in auctions)
        {
            Holding lot = estate.Find(auction.Lot)!;
            if (lot.Owner != world.Player) continue;
            won++;
            Assert.True(lot.Paid >= auction.Start && lot.Paid < values[auction.Lot] * Fix.Ratio(125, 100));
        }
        Assert.True(won > 5);
        Assert.Equal(CommandCode.OutOfRange, Do(world, new BidAtAuction(estate.Auctions.First(x => estate.Find(x.Lot)!.Owner == null).Lot, Money.FromUnits(1))).Code);
    }

    [Fact]
    public void A_dear_rent_leaves_units_empty_and_no_care_wears_a_building_down()
    {
        GameWorld world = World(50_000_000);
        Holding fair = Buy(world, "apartments"), dear = Buy(world, "apartments");
        Do(world, new SetLetting(dear.Lot, true, Fix.Ratio(125, 100), Care.None, true));
        Fix before = dear.Condition, kept = fair.Condition;
        Days(world, 3 * 365);
        Assert.True(dear.Let < fair.Let);
        Assert.True(dear.Condition < before - Fix.Ratio(15, 100));
        Assert.Equal(kept, fair.Condition);
        Money cost = world.Estate.RepairCost(dear);
        Assert.True(cost > Money.Zero);
        Assert.Equal(CommandCode.Accepted, Do(world, new RepairLot(dear.Lot)).Code);
        Days(world, Estate.RepairDays + 2);
        Assert.True(dear.Condition > Fix.Ratio(95, 100));
        Assert.Equal(CommandCode.NotAvailable, Do(world, new RepairLot(dear.Lot)).Code);
    }

    [Fact]
    public void Bankruptcy_sells_every_lot()
    {
        GameWorld world = World(3_000_000);
        Holding lot = Buy(world, "walkup", 40);
        Do(world, new TransferMoney(world.PlayerCash, world.OutsideAccount, Cash(world)));
        world.Life.AddBusinessDebt(world.PlayerPerson, Money.FromUnits(20_000_000), Fix.Ratio(9, 100), world.Today);
        Assert.Equal(CommandCode.Accepted, Do(world, new FileBankruptcy()).Code);
        Assert.Null(lot.Owner);
        Assert.Equal(Money.Zero, world.PlayerPerson.Credit.Owed());
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    [Fact]
    public void Owned_lots_survive_a_save()
    {
        GameWorld world = World(20_000_000);
        Buy(world, "house", 0, true);
        Buy(world, "apartments", 30);
        Do(world, new BidAtAuction(world.Estate.Auctions[^1].Lot, world.Estate.Auctions[^1].Start));
        Days(world, 40);
        var root = new Newtonsoft.Json.Linq.JObject();
        world.Sync(new JsonStateWriter(root));
        GameWorld loaded = GameWorld.Load(world.Seed, Settings, world.Rules, new JsonStateReader(root), world.Log);
        Assert.Equal(world.StateHash(), loaded.StateHash());
        Days(world, 40);
        Days(loaded, 40);
        Assert.Equal(world.StateHash(), loaded.StateHash());
    }
}
