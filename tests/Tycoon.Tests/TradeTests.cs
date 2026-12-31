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

/// <summary>Goods between countries: prices, customs, trips, late ships, and materials for businesses.</summary>
public class TradeTests
{
    private readonly LocalGameService _game = new(9, TestPack.Modern, new RunRules { Surprises = false, StartingCash = Money.FromUnits(20_000_000) });
    private GameWorld World => _game.World;
    private GoodsEngine Goods => World.Goods;
    private TradeEngine Trade => World.Trade!;
    private Money Cash => World.GetAccount(World.PlayerCash).Balance;
    private Money ShortGains => World.Taxes.FileOf(World.Player).Year.ShortGains;
    private List<string> Told => _game.Record.News(NewsGroup.You).Select(item => item.Text).ToList();

    private CommandResult Do(Command command) => Do(_game, command);
    private static CommandResult Do(LocalGameService game, Command command) => game.SubmitAsync(command).AsTask().Result;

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

    private long Kept(string good, string region) => World.Storage.RoomOf(World.Player, Goods.Settings.FindRegion(region))?.Goods.Find(item => item.Good == Goods.Settings.Find(good))?.Amount ?? 0;

    [Fact]
    public void A_load_from_another_country_costs_what_was_shown_and_arrives_on_the_day_shown()
    {
        Run(3);
        ImportView shown = TradeReader.Import(World, "motors", "DEU", "east", "ship", 100_000)!;
        Assert.Equal(shown.Cost, shown.Goods + shown.Customs + shown.Trip.Cost);
        Assert.Equal(0.04m, shown.Duty.ToDecimal());
        Assert.InRange((double)(shown.Customs.Cents / (decimal)shown.Goods.Cents), 0.038, 0.040);
        Money before = Cash;
        Ok(new BuyAbroad("motors", "east", "DEU", "ship", 100_000));
        Assert.Equal(before - shown.Cost, Cash);
        Assert.Contains(ComingUpReader.Read(World), item => item.Text == "Motors arrives in the Northeast" && item.Date == shown.Trip.Arrives);
        LoadView load = Assert.Single(FreightReader.All(World).Loads);
        Assert.Equal(("100 motors", "Germany", "Northeast", false), (load.Amount, load.From, load.To, load.IsExport));
        Assert.True(World.GoodsWorth(World.PlayerPerson) > shown.Cost * Fix.Ratio(8, 10));
        while (World.Today < shown.Trip.Arrives)
        {
            Assert.Equal(0, Kept("motors", "east"));
            Run(1);
        }
        Run(1);
        Assert.Equal(100_000, Kept("motors", "east"));
        Assert.Empty(Trade.Loads);
        Assert.Contains(Told, text => text.StartsWith("Your motors arrived in the Northeast"));
    }

    [Fact]
    public void Goods_sent_to_another_country_are_sold_on_arrival_and_the_gain_is_taxed()
    {
        Ok(new BuyGoods("chips", "west", 10_000));
        SendOffer offer = FreightReader.Keep(World, "chips", "west", 8_000)!.SendsAbroad.Single(item => item.ToId == "IND");
        Assert.Equal("plane", offer.WayId);
        Money cost = StorageOffice.CostPart(World.Storage.RoomOf(World.Player, 3)!.Goods[0], 8_000) + offer.Cost, before = Cash;
        Ok(new SendAbroad("chips", "west", "IND", "plane", 8_000));
        Assert.Equal(before - offer.Cost, Cash);
        Assert.Equal(2_000, Kept("chips", "west"));
        Money taxed = ShortGains;
        while (World.Today < offer.Arrives) Run(1);
        Run(1);
        Assert.Empty(Trade.Loads);
        Money made = ShortGains - taxed, price = made + cost;
        Assert.InRange((double)(price.Cents / (decimal)offer.WorthThere.Cents), 0.8, 1.2);
        Assert.Contains(Told, text => text.StartsWith("Your chips sold in India on arrival. You "));
    }

    [Fact]
    public void What_cannot_be_done_is_refused_and_costs_nothing()
    {
        No(new BuyAbroad("electricity", "east", "DEU", "ship", 1_000), "cannot be");
        No(new BuyAbroad("unicorns", "east", "DEU", "ship", 1_000), "lists");
        No(new BuyAbroad("motors", "moon", "DEU", "ship", 1_000), "lists");
        No(new BuyAbroad("motors", "east", "XXX", "ship", 1_000), "no such trip");
        No(new BuyAbroad("motors", "east", "TX", "ship", 1_000), "no such trip");
        No(new BuyAbroad("motors", "east", "DEU", "truck", 1_000), "no such trip");
        No(new BuyAbroad("motors", "east", "DEU", "balloon", 1_000), "no such trip");
        No(new BuyAbroad("motors", "east", "DEU", "ship", 0), "above zero");
        No(new BuyAbroad("motors", "east", "DEU", "ship", -5), "above zero");
        No(new BuyAbroad("motors", "east", "DEU", "ship", long.MaxValue), "at most");
        No(new BuyAbroad("chips", "east", "JPN", "plane", 20_000_000), "more");
        No(new SendAbroad("motors", "east", "DEU", "ship", 1_000), "do not have");
        Ok(new BuyGoods("motors", "east", 5_000));
        No(new SendAbroad("motors", "east", "DEU", "ship", 6_000), "do not have");
        No(new SendAbroad("motors", "west", "DEU", "ship", 5_000), "do not have");
        No(new SendAbroad("motors", "east", "DEU", "rail", 5_000), "no such trip");
        No(new SendAbroad("motors", "east", "DEU", "ship", 0), "above zero");
        Assert.Empty(Trade.Loads);
    }

    [Fact]
    public void Large_deals_push_the_price_and_are_felt_for_weeks()
    {
        int motors = Goods.Settings.Find("motors"), germany = Trade.Settings.Find("DEU");
        long most = Trade.LeftToBuy(germany, motors);
        Money one = Trade.CostOf(germany, motors, 1_000);
        Assert.True(Trade.CostOf(germany, motors, most) > one * Fix.FromInt((int)(most / 1_000)) * Fix.Ratio(15, 10));
        long part = most / 4;
        Trade.Bought(germany, motors, part);
        Assert.True(Trade.CostOf(germany, motors, 1_000) > one * Fix.Ratio(105, 100));
        Assert.Equal(most - part, Trade.LeftToBuy(germany, motors));
        LocalGameService other = new(9, TestPack.Modern, new RunRules { Surprises = false, StartingCash = Money.FromUnits(20_000_000) });
        Run(2);
        for (int i = 0; i < 48; i++) other.Step();
        Assert.True(Trade.PriceOf(germany, motors) > other.World.Trade!.PriceOf(germany, motors));
    }

    [Fact]
    public void Full_ports_make_ships_late_and_their_owners_hear_it()
    {
        Ok(new BuyAbroad("motors", "east", "DEU", "ship", 10_000));
        Ok(new BuyAbroad("motors", "east", "DEU", "plane", 10_000));
        Ok(new BuyAbroad("motors", "east", "JPN", "ship", 10_000));
        GameDate[] planned = Trade.Loads.Select(load => load.Arrives).ToArray();
        Trade.Hold(Trade.Settings.Find("DEU"), 0, 6, World.Today);
        Assert.Equal(new[] { planned[0].AddDays(6), planned[1], planned[2] }, Trade.Loads.Select(load => load.Arrives));
        Assert.Equal(new[] { 6, 0, 0 }, Trade.Loads.Select(load => load.Late));
        ImportTrip trip = TradeReader.Import(World, "motors", "DEU", "east", "ship", 1_000)!.Trip;
        Assert.True(trip.Late > 0);
        Run(1);
        Assert.Contains(Told, text => text.StartsWith("Full ports hold up ships in Germany") && text.Contains("6 days late"));
        Run(30);
        Assert.Equal(0, Trade.DelayOf(Trade.Settings.Find("DEU"), 0, World.Today) > 0 && World.Today >= Trade.TroubleUntil(Trade.Settings.Find("DEU")) ? 1 : 0);
        Assert.Equal(30_000, Kept("motors", "east"));
    }

    [Fact]
    public void A_business_gets_materials_from_another_country_and_its_books_agree()
    {
        Firm firm = World.Firms.Firms.Where(item => item.IsForSale && item.Asking < Cash && item.Asking > Money.FromUnits(150_000) && item.Kind.Inputs.Exists(input => Trade.Moves(input.Good))).OrderBy(item => item.Asking).First();
        Ok(new BuyFirm(firm.Number, firm.Asking));
        Ok(new MoveFirmMoney(firm.Number, Money.FromUnits(500_000), true));
        string good = Goods.Settings.Goods[firm.Kind.Inputs.First(input => Trade.Moves(input.Good)).Good].Id;
        FirmOrderView order = FreightReader.Order(World, firm.Number, good, 30)!;
        Assert.Equal(Trade.Settings.Countries.Count, order.Offers.Count(item => item.IsAbroad));
        OrderOffer offer = order.Offers.First(item => item.IsAbroad && item.Fits);
        Money cash = World.Firms.CashOf(firm), mine = Cash;
        Ok(new OrderMaterials(firm.Number, good, offer.FromId, offer.WayId, 30));
        Assert.Equal(cash - offer.Cost, World.Firms.CashOf(firm));
        Assert.Equal(mine, Cash);
        Assert.Equal(offer.Cost, firm.OnTheWay);
        Assert.Equal(Money.Zero, World.GoodsWorth(World.PlayerPerson));
        FirmView view = FirmReader.One(World, firm.Number)!;
        Assert.Equal(30, view.Materials.Single(item => item.Good == good).DaysComing);
        Assert.Equal(offer.From, Assert.Single(view.Loads).From);
        Run(offer.Days + 2);
        Assert.Equal(Money.Zero, firm.OnTheWay);
        Assert.Contains(Told, text => text.StartsWith(firm.Name + " received its "));
        Run(100);
        for (int i = 1; i < firm.Reports.Count; i++)
        {
            Assert.Equal(firm.Reports[i].Cash, firm.Reports[i - 1].Cash + firm.Reports[i].CashChange);
            Assert.Equal(firm.Reports[i].Equity, firm.Reports[i - 1].Equity + firm.Reports[i].Profit + firm.Reports[i].PaidIn - firm.Reports[i].PaidOut);
        }
        No(new OrderMaterials(firm.Number, good, "DEU", "truck", 10), "no such trip");
        No(new OrderMaterials(firm.Number, "unicorns", "DEU", "ship", 10), "Choose");
        No(new OrderMaterials(firm.Number, good, "DEU", "ship", 0), "Choose");

        // A business that is sold takes nothing on its way with it that nobody accounts for.
        Ok(new OrderMaterials(firm.Number, good, offer.FromId, offer.WayId, 10));
        Ok(new SellFirm(firm.Number));
        Run(offer.Days + 5);
    }

    [Fact]
    public void In_a_bankruptcy_loads_from_and_to_other_countries_are_sold()
    {
        Ok(new BuyGoods("coffee", "west", 8_000));
        Ok(new SendAbroad("coffee", "west", "KOR", "ship", 5_000));
        Ok(new BuyAbroad("motors", "east", "DEU", "ship", 10_000));
        Money worth = World.GoodsWorth(World.PlayerPerson), before = Cash;
        World.Storage.SellEverything(World.Player);
        Assert.Empty(World.Storage.Rooms);
        Assert.Empty(Trade.Loads);
        Assert.InRange((Cash - before - worth).Cents, -2, 2);
        Run(2);
    }

    [Fact]
    public void Prices_at_home_do_not_notice_other_countries_until_somebody_trades()
    {
        EraPack without = EraPack.Load(new TestPack());
        without.Settings.Goods!.Settings.Trade = null;
        var alone = new LocalGameService(9, without, new RunRules { Surprises = false, StartingCash = Money.FromUnits(20_000_000) });
        Assert.Null(alone.World.Trade);
        Run(60);
        for (int i = 0; i < 60 * 24; i++) alone.Step();
        for (int g = 0; g < Goods.Goods.Count; g++)
            for (int r = 0; r < Goods.Settings.Regions.Count; r++) Assert.Equal(alone.World.Goods.PriceOf(g, r), Goods.PriceOf(g, r));
        Assert.False(TradeReader.All(alone.World).Exists);
        Assert.Null(TradeReader.Good(alone.World, "motors"));
        Assert.Null(TradeReader.Nation(alone.World, "DEU"));
        Assert.Empty(FreightReader.All(alone.World).Loads);
        Assert.False(Do(alone, new BuyAbroad("motors", "east", "DEU", "ship", 1_000)).Accepted);
    }

    [Fact]
    public void Loads_and_prices_survive_saving_and_play_on_alike()
    {
        Ok(new BuyGoods("coffee", "west", 8_000));
        Ok(new SendAbroad("coffee", "west", "KOR", "ship", 5_000));
        Ok(new BuyAbroad("motors", "east", "DEU", "ship", 10_000));
        Trade.Hold(Trade.Settings.Find("DEU"), 0, 9, World.Today);
        Run(2);
        LocalGameService copy = LocalGameService.Open(SaveFile.FromBytes(_game.Save("phone", 1).ToBytes()), TestPack.Modern);
        Assert.Equal(World.StateHash(), copy.World.StateHash());
        Assert.Equal(2, copy.World.Trade!.Loads.Count);
        Run(40);
        for (int i = 0; i < 40 * 24; i++) copy.Step();
        Assert.Equal(World.StateHash(), copy.World.StateHash());
        Assert.InRange(Kept("motors", "east"), 9_900, 10_000);
    }

    [Fact]
    public void Every_country_has_a_way_there_and_something_to_trade()
    {
        foreach (TradeCountry country in Trade.Settings.Countries)
        {
            Assert.Equal(4, country.Lanes.Count);
            Assert.All(country.Lanes, lane => Assert.True(lane.Length >= 4 && lane.Length % 2 == 0, country.Name));
            NationTradeView view = TradeReader.Nation(World, country.Id)!;
            Assert.True(view.Makes.Count > 0 && view.Needs.Count > 0, country.Name);
            Assert.All(view.Makes, item => Assert.True(item.Price < item.Home, country.Name + " " + item.Name));
            Assert.All(view.Needs, item => Assert.True(item.Price > item.Home, country.Name + " " + item.Name));
        }
        foreach (Good good in Goods.Goods)
        {
            GoodAbroadView? view = TradeReader.Good(World, good.Settings.Id);
            Assert.Equal(good.Settings.Moves == GoodMoves.Loads, view != null);
            if (view != null) Assert.All(view.Countries, item => Assert.True(item.Landed > item.Price && item.Brings < item.Price, item.Country + " " + item.Name));
        }
        TradeView all = TradeReader.All(World);
        Assert.InRange(all.Deals.Count, 3, 8);
    }

    [Theory]
    [InlineData("\"id\": \"DEU\", \"size\"", "\"id\": \"TX\", \"size\"", "TX")]
    [InlineData("\"like\": \"sea\"", "\"like\": \"balloon\"", "balloon")]
    [InlineData("\"makes\": [\"motors\", \"paint\", \"sheet_steel\", \"fittings\"]", "\"makes\": [\"electricity\"]", "electricity")]
    [InlineData("\"makes\": [\"motors\", \"paint\", \"sheet_steel\", \"fittings\"]", "\"makes\": [\"crude_oil\"]", "twice")]
    [InlineData("\"steel\": 0.1", "\"cheese\": 0.1", "cheese")]
    [InlineData("\"west\": \"west seattle\"", "\"west\": \"west moon\"", "moon")]
    public void Mistakes_in_the_data_are_named(string old, string with, string says)
    {
        var broken = Assert.ThrowsAny<Exception>(() => EraPack.Load(new TestPack().Replace("trade.json", old, with)));
        Assert.Contains(says, broken.Message);
    }
}
