using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Routes, loads, storage, and the businesses that carry and keep goods.</summary>
public class FreightTests
{
    private LocalGameService _game = New(9);
    private static LocalGameService New(ulong seed) => new(seed, TestPack.Modern, new RunRules { Surprises = false, StartingCash = Money.FromUnits(5_000_000) });
    private GameWorld World => _game.World;
    private GoodsEngine Goods => World.Goods;
    private Money Cash => World.GetAccount(World.PlayerCash).Balance;
    private Money ShortGains => World.Taxes.FileOf(World.Player).Year.ShortGains;

    private CommandResult Do(Command command) => _game.SubmitAsync(command).AsTask().Result;

    private void Ok(Command command)
    {
        CommandResult result = Do(command);
        Assert.True(result.Accepted, result.Message);
    }

    private void No(Command command, string says)
    {
        Money before = Cash;
        CommandResult result = Do(command);
        Assert.False(result.Accepted, result.Message);
        Assert.Contains(says, result.Message);
        Assert.Equal(before, Cash);
    }

    private void Run(int days)
    {
        for (int i = 0; i < days * 24; i++) _game.Step();
        Assert.Equal(Money.Zero, World.LedgerSum());
        Assert.All(Goods.Goods, good => Assert.Equal(0, good.Missing));
    }

    private long Kept(string good, int region) => World.Storage.RoomOf(World.Player, region)?.Goods.Find(item => item.Good == Goods.Settings.Find(good))?.Amount ?? 0;
    private List<string> Told => _game.Record.News(NewsGroup.You).Select(item => item.Text).ToList();

    [Fact]
    public void A_load_costs_what_was_shown_and_arrives_on_the_day_shown()
    {
        Run(3);
        Ok(new BuyGoods("copper_wire", "north", 20_000));
        KeepView shown = FreightReader.Keep(World, "copper_wire", "north", 15_000)!;
        SendOffer offer = shown.Sends.Single(item => item.ToId == "west" && item.WayId == "rail");
        Money before = Cash;
        Ok(new SendGoods("copper_wire", "north", "west", "rail", 15_000));
        Assert.Equal(before - offer.Cost, Cash);
        Assert.Equal(5_000, Kept("copper_wire", 0));
        Assert.Contains(ComingUpReader.Read(World), item => item.Text == "Copper wire arrives in the West" && item.Date == offer.Arrives);
        LoadView load = Assert.Single(FreightReader.All(World).Loads);
        Assert.Equal(("15 tons", "Midwest", "West", 0), (load.Amount, load.From, load.To, load.Late));
        int west = Goods.Settings.FindRegion("west");
        while (World.Today < offer.Arrives)
        {
            Assert.Equal(0, Kept("copper_wire", west));
            Run(1);
        }
        Run(1);
        Assert.Equal(15_000, Kept("copper_wire", west));
        Assert.Contains(Told, text => text.StartsWith("Your copper wire arrived in the West"));
    }

    [Fact]
    public void Buying_and_selling_costs_the_fee_twice_and_a_loss_lowers_the_tax()
    {
        KeepView shown = FreightReader.Keep(World, "aluminum", "east", 10_000)!;
        Money before = Cash, worth = World.NetWorthOf(World.PlayerPerson);
        Ok(new BuyGoods("aluminum", "east", 10_000));
        Assert.Equal(before - shown.Cost, Cash);
        Assert.True(World.NetWorthOf(World.PlayerPerson) < worth);
        Assert.True(World.NetWorthOf(World.PlayerPerson) > Cash);
        Money sale = FreightReader.Keep(World, "aluminum", "east", 10_000)!.Sale;
        Ok(new SellGoods("aluminum", "east", 10_000));
        Assert.Equal(before - shown.Cost + sale, Cash);
        Assert.Equal(sale - shown.Cost, ShortGains);
        Assert.InRange((double)((shown.Cost - sale).Cents / (decimal)shown.Cost.Cents), 0.045, 0.08);
        Assert.Empty(World.Storage.Rooms);
    }

    [Fact]
    public void What_cannot_be_done_is_refused_and_costs_nothing()
    {
        No(new BuyGoods("electricity", "north", 1_000), "cannot be kept");
        No(new BuyGoods("concrete", "north", 1_000), "cannot be kept");
        No(new BuyGoods("unicorns", "north", 1_000), "lists");
        No(new BuyGoods("bricks", "moon", 1_000), "lists");
        No(new BuyGoods("bricks", "north", 0), "above zero");
        No(new BuyGoods("bricks", "north", -5), "above zero");
        No(new BuyGoods("bricks", "north", long.MaxValue), "at most");
        No(new SellGoods("bricks", "north", 1_000), "do not have");
        Ok(new BuyGoods("bricks", "north", 1_000));
        No(new SellGoods("bricks", "north", 1_001), "do not have");
        No(new SellGoods("bricks", "south", 1_000), "do not have");
        No(new SendGoods("bricks", "north", "north", "road", 1_000), "no such route");
        No(new SendGoods("bricks", "north", "west", "sea", 1_000), "no such route");
        No(new SendGoods("bricks", "north", "west", "balloon", 1_000), "no such route");
        No(new SendGoods("bricks", "north", "moon", "road", 1_000), "no such route");
        No(new SendGoods("bricks", "north", "west", "road", 2_000), "do not have");
        Do(new TransferMoney(World.PlayerCash, World.MoneyIssuer, Cash));
        if (Cash > Money.Zero) return;
        No(new BuyGoods("bricks", "north", 1_000), "more");
    }

    [Fact]
    public void People_never_get_more_than_a_quarter_of_a_route_in_a_day()
    {
        Route road = Goods.FindRoute(0, 0, 1)!;
        int stone = Goods.Settings.Find("crushed_stone");
        long quarter = Goods.LeftToSend(road), amount = WideMath.MulDiv(quarter, Fix.Scale, Goods.Settings.Goods[stone].Weight.Raw);
        Assert.True(Goods.Fits(road, stone, amount));
        Assert.False(Goods.Fits(road, stone, amount + 1_000));
        Ok(new BuyGoods("crushed_stone", "north", 40_000));
        Ok(new SendGoods("crushed_stone", "north", "east", "road", 40_000));
        Assert.Equal(quarter - Goods.Kilograms(stone, 40_000), Goods.LeftToSend(road));
        Run(1);
        Assert.True(Goods.LeftToSend(road) > quarter * 9 / 10);
    }

    [Fact]
    public void Trouble_on_a_route_makes_loads_late_and_reaches_the_news()
    {
        Ok(new BuyGoods("motors", "north", 5_000));
        Ok(new SendGoods("motors", "north", "south", "rail", 5_000));
        Shipment load = Goods.Sent[0];
        Route rail = Goods.Routes[load.Route];
        GameDate due = load.Arrives;
        while (rail.Blocked == Fix.Zero && World.Today < due.AddDays(-1)) // A chance block would do as well.
        {
            var news = new List<GoodsNews>();
            Goods.Block(rail, Fix.Ratio(7, 10), 10, World.Today, news);
            Assert.Equal((GoodsNewsKind.RouteTrouble, rail.Index), (news[0].Kind, news[0].Region));
        }
        Assert.Equal(due.AddDays(10), load.Arrives);
        Assert.Equal(10, load.Late);
        RouteView view = FreightReader.One(World, "rail-north-south")!;
        Assert.Equal(6 + 10, view.Days);
        Assert.NotEmpty(view.Trouble);
        Run((int)(due.DayNumber - World.Today.DayNumber) + 1);
        Assert.Single(Goods.Sent);
        Run(10);
        Assert.Empty(Goods.Sent);
        Assert.Equal(5_000, Kept("motors", 2));
        Run(10);
        Assert.Equal(6, FreightReader.One(World, "rail-north-south")!.NormalDays);
    }

    [Fact]
    public void Blocked_routes_open_again_and_their_headlines_lead_to_them()
    {
        var late = 0;
        for (int day = 0; day < 700; day++)
        {
            Run(1);
            late += Goods.Routes.Count(route => route.Blocked > Fix.Zero);
            Assert.All(Goods.Routes, route => Assert.True(route.Blocked == Fix.Zero || route.BlockedUntil > World.Today.AddDays(-2)));
        }
        Assert.InRange(late, 1, 700 * 16 / 10);
        List<NewsItem> news = _game.Record.News(NewsGroup.Economy).Where(item => item.Topic == NoticeTopic.Freight).ToList();
        Assert.NotEmpty(news);
        Assert.All(news, item => Assert.NotNull(FreightReader.One(World, item.Company)));
        Assert.All(news, item => Assert.EndsWith("Loads arrive late", item.Text));
        Assert.Null(FreightReader.One(World, "air-north-moon"));
        ulong before = World.StateHash();
        FreightReader.All(World);
        FreightReader.Keep(World, "paint", "north", long.MaxValue / 2);
        Assert.Equal(before, World.StateHash());
    }

    [Fact]
    public void Storage_is_paid_on_the_first_and_some_goods_shrink()
    {
        Run(3);
        Ok(new BuyGoods("cement", "north", 100_000));
        Ok(new BuyGoods("bricks", "north", 100_000));
        Money perDay = World.Storage.RentPerDay(0, World.Storage.Kilograms(World.Storage.Rooms[0]));
        Assert.True(perDay > Money.Zero);
        do Run(1); while (World.Today.Day != 1);
        Assert.True(World.Storage.Rooms[0].Rent > Money.Zero);
        ComingUpView bill = ComingUpReader.Read(World).Find(item => item.Text == "Storage")!;
        Assert.Equal(1, bill.Date.Day);
        Run(1);
        Assert.InRange(Kept("cement", 0), 98_000, 98_999);
        Assert.InRange(Kept("bricks", 0), 99_900, 99_999);
        Assert.InRange(World.Storage.Rooms[0].Rent.Cents, 1, perDay.Cents * 2);
    }

    [Fact]
    public void Someone_who_cannot_pay_loses_the_goods_and_owes_the_rest()
    {
        ActorId owner = World.Player;
        Ok(new BuyGoods("crushed_stone", "north", 50_000));
        StorageRoom room = World.Storage.Rooms[0];
        SpendAll();
        room.Rent = Money.FromUnits(100);
        while (World.Today.Day != 1) { Run(1); SpendAll(); }
        room.Rent = Money.FromUnits(1_000_000);
        Run(1);
        Assert.Equal(0, Kept("crushed_stone", 0));
        Assert.Contains(Told, text => text.StartsWith("You could not pay for storage in the Midwest"));
        Assert.Contains(Told, text => text.StartsWith("You still owe"));
        Assert.True(World.PlayerPerson.Credit.Accounts.Sum(account => account.Balance.Cents) > 50_000_000);
        Assert.Equal(owner, World.Player);

        void SpendAll()
        {
            if (Cash > Money.FromUnits(1)) World.Submit(owner, World.Actors.LastNumber(owner) + 1, new MoveBrokerageCash(Cash, true));
            if (Cash > Money.FromUnits(1)) World.Submit(owner, World.Actors.LastNumber(owner) + 1, new OpenBrokerage(Cash));
        }
    }

    [Fact]
    public void A_business_gets_materials_from_elsewhere_and_its_books_agree()
    {
        Firm firm = Buy(item => !item.IsAbroad && item.Kind.Inputs.Exists(input => Goods.Settings.Goods[input.Good].Moves == GoodMoves.Loads) && item.Asking > Money.FromUnits(1_500_000));
        Ok(new MoveFirmMoney(firm.Number, Money.FromUnits(500_000), true));
        string good = Goods.Settings.Goods[firm.Kind.Inputs.First(input => Goods.Settings.Goods[input.Good].Moves == GoodMoves.Loads).Good].Id;
        FirmOrderView order = FreightReader.Order(World, firm.Number, good, 10)!;
        OrderOffer offer = order.Offers.First(item => item.Fits);
        Money cash = World.Firms.CashOf(firm), worth = World.Firms.ValueOf(firm);
        Ok(new OrderMaterials(firm.Number, good, offer.FromId, offer.WayId, 10));
        Assert.Equal(cash - offer.Cost, World.Firms.CashOf(firm));
        Assert.Equal(offer.Cost, firm.OnTheWay);
        Assert.InRange((double)(World.Firms.ValueOf(firm).Cents / (decimal)worth.Cents), 0.97, 1.03);
        FirmView view = FirmReader.One(World, firm.Number)!;
        Assert.Equal(10, view.Materials.Single(item => item.Good == good).DaysComing);
        Assert.Equal(offer.Arrives, Assert.Single(view.Loads).Arrives);
        Run(offer.Days + 1);
        Assert.Equal(Money.Zero, firm.OnTheWay);
        Assert.Contains(Told, text => text.StartsWith(firm.Name + " received its "));
        Run(100);
        for (int i = 1; i < firm.Reports.Count; i++)
        {
            Assert.Equal(firm.Reports[i].Cash, firm.Reports[i - 1].Cash + firm.Reports[i].CashChange);
            Assert.Equal(firm.Reports[i].Equity, firm.Reports[i - 1].Equity + firm.Reports[i].Profit + firm.Reports[i].PaidIn - firm.Reports[i].PaidOut);
        }
        No(new OrderMaterials(firm.Number, "unicorns", offer.FromId, offer.WayId, 10), "Choose");
        No(new OrderMaterials(firm.Number, good, Goods.Settings.Regions[firm.Region].Id, offer.WayId, 10), "no such route");
        No(new OrderMaterials(firm.Number, good, offer.FromId, offer.WayId, 0), "Choose");
    }

    [Fact]
    public void A_region_that_is_cut_off_pays_more_for_what_it_does_not_make()
    {
        GameWorld calm = TestPack.NewBusinessWorld(6), cut = TestPack.NewBusinessWorld(6);
        TestPack.Run(calm, 20);
        TestPack.Run(cut, 20);
        foreach (Route route in cut.Goods.Routes)
        {
            if (route.Settings.From == 3 || route.Settings.To == 3) cut.Goods.Block(route, Fix.One, 40, cut.Today, null);
        }
        TestPack.Run(calm, 45);
        TestPack.Run(cut, 45);
        double sum = 0;
        int count = 0;
        for (int i = 0; i < cut.Goods.Goods.Count; i++)
        {
            GoodSettings good = cut.Goods.Settings.Goods[i];
            if (good.Moves != GoodMoves.Loads || good.MadeIn[3] > Fix.Ratio(10, 100)) continue;
            sum += (double)cut.Goods.PriceOf(i, 3).Cents / calm.Goods.PriceOf(i, 3).Cents;
            count++;
        }
        Assert.True(count >= 3);
        Assert.True(sum / count > 1.02, "Prices are " + sum / count + " of normal.");
        Assert.All(cut.Goods.Goods, good => Assert.Equal(0, good.Missing));
    }

    [Fact]
    public void Carriers_bring_more_than_a_day_needs_where_it_pays_far_more()
    {
        Run(3);
        int coffee = Goods.Settings.Find("coffee"), north = Goods.Settings.FindRegion("north");
        GoodsMarket market = Goods.Goods[coffee].Markets[north];
        market.Log += Fix.Ratio(5, 10);
        Fix high = market.Log;
        long before = market.Stock + market.OnTheWay;
        Run(1);
        Assert.InRange(market.MovedIn, market.Used + 1, market.Used * 3);
        Assert.True(market.Stock + market.OnTheWay > before);
        Run(60);
        Assert.True(market.Log < high - Fix.Ratio(2, 10));
    }

    [Fact]
    public void In_a_bankruptcy_stores_and_loads_are_sold()
    {
        Ok(new BuyGoods("coffee", "west", 8_000));
        Ok(new SendGoods("coffee", "west", "east", "sea", 5_000));
        Ok(new BuyGoods("bricks", "north", 30_000));
        Ok(new SendGoods("bricks", "north", "east", "road", 30_000));
        Money worth = World.GoodsWorth(World.PlayerPerson), before = Cash;
        World.Storage.SellEverything(World.Player);
        Assert.Empty(World.Storage.Rooms);
        Assert.Empty(Goods.Sent);
        Assert.Equal(before + worth, Cash);
        Run(2);
    }

    [Fact]
    public void Your_own_trucks_carry_your_loads()
    {
        Firm? firm = null;

        // Not every world has one for sale at the start.
        for (ulong seed = 9; firm == null && seed < 60; seed++)
        {
            _game = New(seed);
            if (World.Firms.Firms.Any(item => item.IsForSale && item.Kind.Way == 0 && item.Asking < Cash)) firm = Buy(item => item.Kind.Way == 0);
        }
        Assert.NotNull(firm);
        string here = Goods.Settings.Regions[firm.Region].Id, there = Goods.Settings.Regions[(firm.Region + 1) % 4].Id;
        Ok(new BuyGoods("bricks", here, 30_000));
        Ok(new SendGoods("bricks", here, there, "road", 30_000));
        Assert.True(firm.Booked > 0);
        Assert.Equal(firm.Name, FreightReader.All(World).Loads[0].CarriedBy);
        FirmView view = FirmReader.One(World, firm.Number)!;
        Assert.Equal("Road freight", view.Carries);
        Assert.InRange((double)view.CarryRate.ToDecimal(), 0.7, 2.5);
    }

    [Fact]
    public void Loads_and_stores_survive_saving_and_play_on_alike()
    {
        Ok(new BuyGoods("coffee", "west", 8_000));
        Ok(new SendGoods("coffee", "west", "east", "sea", 5_000));
        Run(2);
        LocalGameService copy = LocalGameService.Open(SaveFile.FromBytes(_game.Save("phone", 1).ToBytes()), TestPack.Modern);
        Assert.Equal(World.StateHash(), copy.World.StateHash());
        Assert.Equal(Goods.Loads.Count, copy.World.Goods.Loads.Count);
        Run(40);
        for (int i = 0; i < 40 * 24; i++) copy.Step();
        Assert.Equal(World.StateHash(), copy.World.StateHash());
        Assert.InRange(Kept("coffee", 1), 4_800, 5_000);
    }

    private Firm Buy(Func<Firm, bool> wanted)
    {
        // Only a few businesses are for sale at a time.
        for (int tries = 0; tries < 30 && !World.Firms.Firms.Any(item => item.IsForSale && item.Asking < Cash && wanted(item)); tries++) Run(10);
        Firm firm = World.Firms.Firms.Where(item => item.IsForSale && item.Asking < Cash && wanted(item)).OrderBy(item => item.Asking).First();
        Ok(new BuyFirm(firm.Number, firm.Asking));
        return firm;
    }

    [Theory]
    [InlineData("freight.json", "\"fuel\": \"diesel\"", "\"fuel\": \"unicorns\"", "unicorns")]
    [InlineData("freight.json", "\"to\": \"west\", \"days\": 20", "\"to\": \"moon\", \"days\": 20", "moon")]
    [InlineData("freight.json", "\"to\": \"west\", \"days\": 20", "\"to\": \"east\", \"days\": 20", "another region")]
    [InlineData("freight.json", "\"carrier\": \"tidewell\"", "\"carrier\": \"nobody\"", "nobody")]
    [InlineData("freight.json", "\"keeper\": \"stowmere\"", "\"keeper\": \"nobody\"", "nobody")]
    [InlineData("freight.json", "\"busy\": 0.65", "\"busy\": 7", "busy")]
    [InlineData("businesses.json", "\"carries_by\": \"rail\"", "\"carries_by\": \"balloon\"", "balloon")]
    public void Mistakes_in_the_data_are_named(string file, string old, string with, string says)
    {
        var broken = Assert.ThrowsAny<Exception>(() => EraPack.Load(new TestPack().Replace(file, old, with)));
        Assert.Contains(says, broken.Message);
    }
}
