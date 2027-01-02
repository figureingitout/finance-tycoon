using System;
using System.IO;
using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Businesses in other countries: starting, buying, running and selling them, their taxes, and old saves.</summary>
public class FirmsAbroadTests
{
    private readonly LocalGameService _game = new(9, TestPack.Modern, new RunRules { Surprises = false, StartingCash = Money.FromUnits(50_000_000) });
    private GameWorld World => _game.World;
    private FirmEngine Firms => World.Firms;
    private TradeEngine Trade => World.Trade!;
    private Money Cash => World.GetAccount(World.PlayerCash).Balance;

    private CommandResult Do(Command command) => _game.SubmitAsync(command).AsTask().Result;

    private string Ok(Command command)
    {
        CommandResult result = Do(command);
        Assert.True(result.Accepted, result.Message);
        return result.Message;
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
        Assert.All(World.Goods.Goods, good => Assert.Equal(0, good.Missing));
    }

    private Firm Start(string kind, string country, string name, int more = 500_000)
    {
        StartKindView start = DealReader.Starts(World, country).Kinds.Single(item => item.Id == kind);
        Ok(new FoundFirm(kind, country, name, start.SiteCost + start.Reserve + Money.FromUnits(more), 0));
        return Firms.Firms.Single(firm => firm.Name == name);
    }

    [Fact]
    public void Starting_one_costs_what_was_shown_and_needs_no_hours()
    {
        StartFirmView starts = DealReader.Starts(World, "JPN");
        Assert.Equal(("Japan", 23), (starts.Nation!.Name, starts.Kinds.Count));
        StartKindView bakery = starts.Kinds.Single(item => item.Id == "bakery"), home = DealReader.Starts(World).Kinds.Single(item => item.Id == "bakery");
        Assert.True(bakery.Papers > home.Papers);
        Assert.Equal(home.DaysToOpen + FirmEngine.MoreDaysAbroad, bakery.DaysToOpen);
        Money before = Cash, put = bakery.SiteCost + bakery.Reserve;
        Ok(new FoundFirm("bakery", "JPN", "Sakura", put, 40));
        Assert.Equal(before - put - bakery.Papers, Cash);
        Firm firm = Firms.Firms.Single(item => item.Name == "Sakura");
        Assert.Equal((0, true), (firm.OwnerHours, firm.IsAbroad));
        Assert.Contains(World.NationOfTrade(firm.Country).Owners, family => firm.Manager.EndsWith(family, StringComparison.Ordinal));
        FirmView view = FirmReader.One(World, firm.Number)!;
        Assert.Equal(("Japan", "in Japan", "JPN"), (view.Quote.Region, view.Quote.Where, view.Quote.CountryId));
        Assert.Equal(0.30m, view.TaxAbroad.ToDecimal());
        Assert.All(view.Materials, material => Assert.False(material.CanOrder));
        Run(bakery.DaysToOpen + 1);
        Assert.Equal(1, firm.Sites);
        Run(120);
        Assert.True(firm.Reports[0].Sales > Money.Zero);
        Assert.Equal(1, FirmReader.Nation(World, "JPN")!.Quote.Mine);
    }

    [Fact]
    public void What_only_works_at_home_is_refused_and_costs_nothing()
    {
        No(new FoundFirm("bakery", "XXX", "Nowhere", Money.FromUnits(900_000), 0), "region");
        string[] homeOnly = Firms.Settings.Kinds.Where(kind => !FirmEngine.CanGoAbroad(kind)).Select(kind => kind.Id).ToArray();
        Assert.Equal(10, homeOnly.Length);
        foreach (string kind in homeOnly) No(new FoundFirm(kind, "DEU", "Not There", Money.FromUnits(20_000_000), 0), "home");
        Firm firm = Start("furniture_maker", "DEU", "Werkstatt");
        int number = firm.Number;
        string good = World.Goods.Settings.Goods[firm.Kind.Inputs[0].Good].Id;
        No(new SetFirmBoss(number, 0, 40), "manager");
        No(new SetFirmTax(number, true), "abroad");
        No(new OrderMaterials(number, good, "west", "truck", 30), "abroad");
        No(new OrderMaterials(number, good, "CHN", "ship", 30), "abroad");
        No(new AskReserveForFirm(number, Money.FromUnits(10_000)), "home");
        Assert.Null(FreightReader.Order(World, number, good, 30));
        Ok(new SetFirmBoss(number, 2, 0));
        Ok(new RenameFirm(number, "Feine Werkstatt"));
    }

    [Fact]
    public void Its_profit_is_taxed_there_and_not_at_home()
    {
        // The same business in a country with the lowest tax and in one with a high one
        Firm low = Start("software_studio", "ARE", "Low Tax", 3_000_000), high = Start("software_studio", "DEU", "High Tax", 3_000_000);
        foreach (Firm firm in new[] { low, high }) Ok(new SetFirmControl(firm.Number, PlanControl.Owner));
        Run(700);
        foreach ((Firm firm, decimal rate) in new[] { (low, 0.09m), (high, 0.30m) })
        {
            Assert.Equal(rate, Firms.TaxRateOf(firm).ToDecimal());
            FirmReport[] taxed = firm.Reports.Where(report => report.Tax > Money.Zero).ToArray();
            Assert.NotEmpty(taxed);
            Assert.All(taxed, report => Assert.True((decimal)report.Tax.Cents <= report.BeforeTax.Cents * rate + 1));
            Assert.Contains(taxed, report => Math.Abs(report.Tax.Cents - report.BeforeTax.Cents * rate) < 2);
        }
    }

    [Fact]
    public void Every_country_has_one_for_sale_and_it_can_be_bought_and_sold_again()
    {
        Assert.DoesNotContain(Firms.Firms, firm => firm.IsAbroad);
        Run(30);
        Firm[] offers = Firms.Firms.Where(firm => firm.IsAbroad).ToArray();
        Assert.Equal(Enumerable.Range(0, Trade.Settings.Countries.Count), offers.Select(firm => firm.Country).Order());
        Assert.All(offers, firm => Assert.True(firm.Asking > Money.Zero && FirmEngine.CanGoAbroad(firm.Kind)));
        Assert.All(FirmReader.Nations(World), nation => Assert.Equal((1, 0), (nation.ForSale, nation.Mine)));
        Firm firm = offers.OrderBy(item => item.Asking.Cents).First();
        Money before = Cash, asking = firm.Asking;
        Ok(new BuyFirm(firm.Number, asking));
        Assert.Equal(before - asking * Fix.Ratio(102, 100), Cash); // With the usual 2% fee
        Assert.True(firm.Manager.Length > 0 && firm.OwnerHours == 0);
        Run(2);
        Assert.Equal(1, Firms.Firms.Count(item => item.Country == firm.Country && item.Owner == null));
        Run(100);
        before = Cash;
        Ok(new SellFirm(firm.Number));
        Assert.True(Cash > before);
        Assert.Null(Firms.Find(firm.Number));
    }

    [Fact]
    public void A_maker_sells_at_the_price_of_its_country_and_moves_it()
    {
        Firm firm = Start("sawmill", "CHN", "Good Boards", 3_000_000);
        Run(400);
        FirmReport quarter = firm.Reports[0];
        Assert.True(quarter.Sales > Money.Zero);
        Assert.True(firm.UsualStaff > firm.Kind.Staff); // Work is done by more hands where pay is low.
        foreach (GoodShare input in firm.Kind.Inputs) Assert.Equal(Trade.PriceOf(firm.Country, input.Good), Firms.MaterialPrice(firm, input.Good));
        Ok(new StockUp(firm.Number, World.Goods.Settings.Goods[firm.Kind.Inputs[0].Good].Id, 30));
    }

    [Fact]
    public void A_building_there_can_hold_a_business_there_but_not_one_from_elsewhere()
    {
        Firm there = Start("coffee_shop", "FRA", "Chez Nous"), elsewhere = Start("coffee_shop", "ITA", "Da Noi");
        Run((int)(there.Opening[0].DayNumber - World.Today.DayNumber) + 1);
        MapSettings map = World.Estate.Map;
        int city = map.Cities.FindIndex(item => item.Id == "lyon");
        Holding shop = Enumerable.Range(map.Cities[city].First, MapSettings.PerCity).SelectMany(town => World.Estate.Lots.In(town)).Select(lot => World.Estate.Of(lot))
            .First(item => item.Owner == null && item.Building >= 0 && map.Uses[map.Buildings[item.Building].Use].Id == there.Kind.Space && World.Estate.ListingOf(item).ForSale && World.Estate.ListingOf(item).Asking < Money.FromUnits(20_000_000));
        Ok(new BuyLot(shop.Lot, World.Estate.ListingOf(shop).Asking, Money.Zero, 0, false));
        shop = World.Estate.Of(World.Estate.Lots.Find(shop.Lot)!);
        shop.Let = 0;
        No(new UseLot(shop.Lot, elsewhere.Number), "another country");
        Assert.Equal(new[] { there.Number }, EstateReader.One(World, shop.Lot)!.Users.Select(user => user.Number));
        Ok(new UseLot(shop.Lot, there.Number));
        Run(40);
        Assert.Equal(there.Number, shop.UsedBy);
        Assert.Contains("in the United Kingdom", FirmReader.One(World, Start("bakery", "GBR", "Crumbs").Number)!.Quote.Where);
    }

    [Fact]
    public void It_survives_saving_and_plays_on_alike()
    {
        Start("coffee_shop", "IND", "Chai");
        Start("appliance_maker", "KOR", "Seoul Works", 2_000_000);
        Run(75);
        LocalGameService again = LocalGameService.Open(SaveFile.FromBytes(_game.Save("phone", 1).ToBytes()), TestPack.Modern);
        Assert.Equal(World.StateHash(), again.World.StateHash());
        for (int i = 0; i < 24 * 60; i++)
        {
            _game.Step();
            again.Step();
        }
        Assert.Equal(World.StateHash(), again.World.StateHash());
    }

    [Fact]
    public void An_old_game_gets_offers_in_every_country_within_weeks()
    {
        string file = Path.Combine(AppContext.BaseDirectory, "golden", "saves", "format-36.tycoonsave");
        GameWorld old = LocalGameService.Open(SaveFile.FromBytes(File.ReadAllBytes(file)), TestPack.Modern).World;
        Assert.DoesNotContain(old.Firms.Firms, firm => firm.IsAbroad);
        for (int i = 0; i < 24 * 30; i++) old.Tick();
        Assert.All(FirmReader.Nations(old), nation => Assert.Equal(1, nation.ForSale));
    }

    [Fact]
    public void Businesses_at_home_do_not_notice_those_abroad()
    {
        var other = new LocalGameService(9, TestPack.Modern, new RunRules { Surprises = false, StartingCash = Money.FromUnits(50_000_000) });
        Start("bakery", "ESP", "Pan Nuevo");
        Run(200);
        for (int i = 0; i < 24 * 200; i++) other.Step();
        static string Home(GameWorld world) => string.Join("\n", world.Firms.Firms.Where(firm => !firm.IsAbroad).Select(firm => firm.Name + " " + firm.Kind.Id + " " + world.Firms.ValueOf(firm)));
        Assert.Equal(Home(other.World), Home(World));
    }

    [Fact]
    public void Names_of_countries_read_well_in_a_sentence()
    {
        Assert.Equal(new[] { "the Netherlands", "the United Arab Emirates", "the United Kingdom" }, Trade.Settings.Countries.Select(country => country.Called).Where(name => name.StartsWith("the ", StringComparison.Ordinal)).Order());
    }
}
