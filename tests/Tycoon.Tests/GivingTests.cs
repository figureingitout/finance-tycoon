using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;
using Tycoon.Sim.Tax;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Giving to hospitals and schools, names on walls, and what people remember about somebody.</summary>
public sealed class GivingTests
{
    private static readonly WorldSettings Settings = TestPack.Modern.Settings.WithoutMarket();
    private static GivingSettings Pack => Settings.Giving!;
    private GameWorld _world = World();

    private static GameWorld World(ulong seed = 1, bool aging = false) => new(seed, Settings, new RunRules { StartingCash = Money.FromUnits(5_000), Surprises = false, Aging = aging, PlayerName = "Ada Quill" });
    private Person Me => _world.PlayerPerson;
    private Money Cash => _world.GetAccount(_world.PlayerCash).Balance;
    private string Home => _world.Estate.Map.Cities[Me.City].Id;
    private static Money Usd(long dollars) => Money.FromUnits(dollars);
    private Fix Trust(TrustGroup group) => _world.TrustOf(_world.Player, group);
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

    private void Owner(OwnerCommand what) => Assert.True(_world.Submit(_world.GameOwner, _world.Actors.LastNumber(_world.GameOwner) + 1, new OwnerAction(OwnerReason.Test, what)).Accepted);

    private void GetRich(long dollars)
    {
        for (Money left = Usd(dollars); left > Money.Zero; left -= GameWorld.MostByHand) Owner(new GiveMoney(_world.Player, Money.Min(left, GameWorld.MostByHand)));
    }

    private NamedGift Give(string cause, string gift, bool pledges = false, string? city = null)
    {
        Ok(new GiveNamed(cause, gift, city ?? Home, "Ada Quill", pledges));
        return _world.NamedGifts[^1];
    }

    private static string Kind(string cause, Func<GiftKind, bool> which) => Pack.Find(cause)!.Gifts.First(which).Id;
    private List<string> News(int days)
    {
        _world.TakeEvents();
        TestPack.Run(_world, days);
        return _world.TakeEvents().Where(item => item.Kind == GameEventKind.Personal).Select(item => item.Message).ToList();
    }

    [Fact]
    public void Every_cause_has_a_picture_a_building_and_something_for_every_purse()
    {
        Assert.Equal(6, Pack.Causes.Count);
        foreach (CauseKind cause in Pack.Causes)
        {
            Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "art", "photo", "cause-" + cause.Id + ".jpg")), cause.Id);
            Assert.Equal(7, cause.Gifts.Count);
            Assert.Single(cause.Gifts, gift => gift.IsBuilding);
            Assert.Single(cause.Gifts, gift => gift.IsCountry);
            Assert.True(cause.Gifts[0].Price <= Usd(5_000) && cause.Gifts[^1].Price >= Usd(1_000_000_000), cause.Id);
            for (int i = 1; i < cause.Gifts.Count; i++) Assert.True(cause.Gifts[i].Price > cause.Gifts[i - 1].Price && cause.Gifts[i].Lasting >= cause.Gifts[i - 1].Lasting, cause.Gifts[i].Id);
            Assert.All(cause.Gifts, gift => Assert.Contains("{sign}", gift.Opening));
            Assert.True(cause.Letters.Count >= 2);
        }
    }

    [Fact]
    public void A_name_goes_up_and_the_money_is_gone()
    {
        GetRich(2_000_000);
        GiftKind kind = Pack.Find("school")!.Gifts.First(gift => !gift.IsBuilding && _world.PriceOf(gift) > Usd(50_000));
        Money before = Cash, worth = _world.NetWorthOf(Me), price = _world.PriceOf(kind);
        NamedGift gift = Give("school", kind.Id);
        Assert.Equal((before - price, worth - price), (Cash, _world.NetWorthOf(Me)));
        Assert.Equal("Ada Quill " + kind.Sign, _world.SignOf(gift));
        Assert.Equal((price, Money.Zero, false), (gift.Paid, gift.Owed, gift.IsOpen));
        Assert.Equal(price, _world.FindName(_world.Player)!.Given);
        Assert.Contains("already yours", No(new GiveNamed("school", kind.Id, Home, "Ada Quill", false)));
        Assert.Contains(News(kind.Days + 1), text => text.Contains("Ada Quill " + kind.Sign));
        Assert.True(gift.IsOpen);

        // The same thing in another city is another gift.
        Assert.NotEqual(gift.City, Give("school", kind.Id, city: _world.Estate.Map.Cities[(Me.City + 1) % _world.Estate.Map.Cities.Count].Id).City);
    }

    [Fact]
    public void What_makes_no_sense_is_refused_and_costs_nothing()
    {
        string bench = Pack.Find("hospital")!.Gifts[0].Id, big = Kind("hospital", gift => gift.IsBuilding);
        No(new GiveNamed("hospital", big, Home, "Ada Quill", false));
        GetRich(10_000_000);
        No(new GiveNamed("volcano", bench, Home, "Ada Quill", false));
        No(new GiveNamed("hospital", "volcano", Home, "Ada Quill", false));
        No(new GiveNamed("hospital", bench, "nowhere", "Ada Quill", false));
        Assert.Contains("name", No(new GiveNamed("hospital", bench, Home, "Somebody Else", false)));
        Assert.Contains("over 5 years", No(new GiveNamed("hospital", bench, Home, "Ada Quill", true)));
        No(new GiveToCause("hospital", Home, Money.Zero));
        No(new GiveToCause("hospital", Home, Usd(-500)));
        No(new GiveToCause("hospital", "nowhere", Usd(500)));
        No(new GiveToCause("hospital", Home, Cash + Usd(1)));
        No(new PayPledge(1));
        Assert.Empty(_world.NamedGifts);
        Assert.Equal(Fix.Zero, Trust(TrustGroup.Town));
    }

    [Fact]
    public void A_promise_is_paid_in_five_parts()
    {
        GetRich(2_000_000_000);
        NamedGift gift = Give("library", Kind("library", item => item.IsBuilding), true);
        Money price = gift.Price;
        Assert.Equal((_world.PartOf(price), price - _world.PartOf(price)), (gift.Paid, gift.Owed));
        Assert.Equal(gift.Owed, _world.PledgedBy(Me));
        for (int year = 2; year <= Pack.PledgeYears; year++)
        {
            Money paid = gift.Paid;
            TestPack.Run(_world, 366);
            Assert.True(gift.Paid > paid, "Year " + year);
        }
        Assert.Equal((price, Money.Zero), (gift.Paid, gift.Owed));
        Assert.Equal(price, _world.FindName(_world.Player)!.Given);
        Assert.Contains(gift, _world.NamedGifts);

        NamedGift second = Give("museum", Kind("museum", item => item.IsBuilding), true);
        Money cash = Cash, owed = second.Owed;
        Ok(new PayPledge(second.Number));
        Assert.Equal((cash - owed, Money.Zero), (Cash, second.Owed));
        No(new PayPledge(second.Number));
    }

    [Fact]
    public void A_broken_promise_takes_the_name_down_and_people_remember()
    {
        GiftKind kind = Pack.Find("college")!.Gifts.First(gift => _world.CanPledge(gift));
        GetRich(_world.PartOf(_world.PriceOf(kind)).Cents / 100 + 20_000);
        NamedGift gift = Give("college", kind.Id, true);
        Fix before = Trust(TrustGroup.Town);
        List<string> told = News(366 + Pack.PledgeWaits + 1);
        Assert.Contains(told, text => text.Contains("You promised"));
        Assert.Contains(told, text => text.Contains("lost its name"));
        Assert.DoesNotContain(gift, _world.NamedGifts);
        Assert.True(before > Fix.Zero && Trust(TrustGroup.Town) < Fix.Zero, before + " then " + Trust(TrustGroup.Town) + ": " + string.Join(" | ", _world.FindName(_world.Player)!.Deeds.Select(deed => deed.Date + " " + deed.Kind + " " + deed.Change)));
        Assert.Equal(Money.Zero, _world.PledgedBy(Me));
    }

    [Fact]
    public void A_building_stands_on_its_own_block_and_survives_saving()
    {
        GetRich(40_000_000_000);
        var blocks = new HashSet<(int, int)>();
        foreach (CauseKind cause in Pack.Causes)
        {
            NamedGift gift = Give(cause.Id, Kind(cause.Id, item => item.IsBuilding));
            Assert.True(gift.Neighborhood >= 0 && gift.Block >= 0, cause.Id);
            Assert.Equal(gift.City, gift.Neighborhood / MapSettings.PerCity);
            MapSettings map = _world.Estate.Map;
            Assert.Contains(map.Characters, kind => kind.Id == cause.Near);
            if (Enumerable.Range(map.Cities[gift.City].First, MapSettings.PerCity).Any(n => map.Characters[map.Neighborhoods[n].Character].Id == cause.Near))
                Assert.Equal(cause.Near, map.Characters[map.Neighborhoods[gift.Neighborhood].Character].Id);
            Assert.True(blocks.Add((gift.Neighborhood, gift.Block)), cause.Id);
        }
        NamedGift country = Give("school", Kind("school", item => item.IsCountry));
        Assert.Equal((-1, -1), (country.City, country.Neighborhood));
        TestPack.Run(_world, 40);

        GameWorld again = Loaded(_world);
        Assert.Equal(_world.StateHash(), again.StateHash());
        Assert.Equal(_world.NamedGifts.Select(item => (item.Number, item.Name, item.Block, item.Paid)), again.NamedGifts.Select(item => (item.Number, item.Name, item.Block, item.Paid)));
        TestPack.Run(_world, 30);
        TestPack.Run(again, 30);
        Assert.Equal(_world.StateHash(), again.StateHash());
    }

    private static GameWorld Loaded(GameWorld world)
    {
        var state = new JObject();
        world.Sync(new JsonStateWriter(state));
        return GameWorld.Load(world.Seed, Settings, world.Rules, new JsonStateReader(state), world.Log);
    }

    [Fact]
    public void Gifts_lower_the_tax_but_never_by_as_much_as_they_cost()
    {
        TaxRules rules = Settings.Tax;
        foreach (long income in new long[] { 40_000, 200_000, 2_000_000, 3_000_000_000 })
        {
            Money without = TaxMath.Work(rules, new TaxYear { Wages = Usd(income) }).Federal, last = without;
            foreach (long gift in new[] { 100, income / 100, income / 10, income / 2, income, income * 20 })
            {
                TaxResult with = TaxMath.Work(rules, new TaxYear { Wages = Usd(income), Gifts = Usd(gift) });
                Money saved = without - with.Federal;
                Assert.True(saved >= Money.Zero && saved <= Usd(gift) * Fix.Ratio(36, 100) + Usd(1), income + " " + gift + " saved " + saved);
                Assert.True(with.Federal <= last, income + " " + gift);
                last = with.Federal;
                Assert.True(with.GiftsCarriedOut.All(item => item >= Money.Zero));
            }
        }
    }

    [Fact]
    public void A_gift_too_large_for_one_year_helps_in_the_next_five()
    {
        TaxRules rules = Settings.Tax;
        Money carried = Money.Zero, none = TaxMath.Work(rules, new TaxYear { Wages = Usd(1_000_000) }).Federal;
        Money[] left = new Money[TaxYear.YearsToCarry];
        Money used = Money.Zero;
        for (int year = 0; year < 8; year++)
        {
            TaxResult result = TaxMath.Work(rules, new TaxYear { Wages = Usd(1_000_000), Gifts = year == 0 ? Usd(20_000_000) : Money.Zero, GiftsCarriedIn = left });
            left = result.GiftsCarriedOut;
            if (year < 6) Assert.True(result.Federal < none, "Year " + year);
            else Assert.Equal(none, result.Federal);
            used += none - result.Federal;
            carried = left.Aggregate(Money.Zero, (sum, item) => sum + item);
        }
        Assert.Equal(Money.Zero, carried);
        Assert.True(used > Usd(1_000_000) && used < Usd(1_300_000), used.ToString());
    }

    [Fact]
    public void Being_rich_never_counts_against_anybody()
    {
        GetRich(900_000_000_000);
        TestPack.Run(_world, 400);
        foreach (TrustGroup group in Enum.GetValues<TrustGroup>()) Assert.Equal(Fix.Zero, Trust(group));
        Assert.Equal((Fix.Zero, Fix.Zero, Fix.Zero, Fix.Zero), (_world.SellersGive(Me), _world.BusinessOwnersGive(Me), _world.StaffFeels(_world.Player), _world.TownAdds(Me)));
        Assert.Equal((Fix.One, Fix.One), (_world.BuildersAsk(_world.Player), _world.TenantsStay(_world.Player)));
    }

    [Fact]
    public void A_gift_counts_for_what_it_is_and_cutting_it_up_does_not_help()
    {
        GetRich(10_000_000);
        Ok(new GiveToCause("shelter", Home, Usd(1_000_000)));
        Fix once = Trust(TrustGroup.Town);
        Assert.InRange(once.ToDouble(), 8, 20);

        _world = World();
        GetRich(10_000_000);
        for (int i = 0; i < 100; i++) Ok(new GiveToCause("shelter", Home, Usd(10_000)));
        Assert.InRange(Trust(TrustGroup.Town).ToDouble(), once.ToDouble() * .7, once.ToDouble() * 1.15);

        // Somebody with little who gives much of it is seen as well as somebody rich who gives more.
        _world = World();
        Ok(new GiveToCause("shelter", Home, Usd(1_000)));
        Assert.True(Trust(TrustGroup.Town) > Fix.FromInt(6));
    }

    [Fact]
    public void Trust_fades_and_names_on_walls_hold_it_up()
    {
        GetRich(3_000_000_000);
        Ok(new GiveToCause("library", Home, Usd(50_000_000)));
        Fix start = Trust(TrustGroup.Town);
        TestPack.Run(_world, 720);
        Assert.InRange((Trust(TrustGroup.Town) / start).ToDouble(), .55, .70);

        foreach (CauseKind cause in Pack.Causes) Give(cause.Id, Kind(cause.Id, item => item.IsBuilding));
        TestPack.Run(_world, 2200);
        Assert.All(_world.NamedGifts, gift => Assert.True(gift.IsOpen));
        Assert.True(Trust(TrustGroup.Town) >= _world.NamesHold(Me) * Fix.Ratio(99, 100) && _world.NamesHold(Me) > Fix.FromInt(50), Trust(TrustGroup.Town).ToString());
    }

    private List<Holding> ForSale()
    {
        Estate estate = _world.Estate;
        var found = new List<Holding>();
        for (int n = 0; n < estate.Map.Neighborhoods.Count && found.Count < 60; n++)
            foreach (Lot ground in estate.Lots.In(n))
            {
                Holding lot = estate.Of(ground);
                if (lot.Building >= 0 && lot.Owner == null && estate.ListingOf(lot).ForSale && estate.AuctionOf(lot.Lot) == null) found.Add(lot);
            }
        return found;
    }

    [Fact]
    public void Sellers_remember_fair_deals_and_insults()
    {
        GetRich(2_000_000_000);
        TestPack.Run(_world, 1);
        Holding first = ForSale()[0];
        Money asking = _world.Estate.ListingOf(first).Asking;
        Do(new BuyLot(first.Lot, asking * Fix.Ratio(85, 100), Money.Zero, 30, false));
        Assert.True(Trust(TrustGroup.Sellers) >= Fix.Zero);
        Money kept = Cash;
        Do(new BuyLot(ForSale()[1].Lot, Usd(1), Money.Zero, 30, false));
        Assert.Equal(kept, Cash);
        Fix hurt = Trust(TrustGroup.Sellers);
        Assert.True(hurt < Fix.Zero && _world.SellersGive(Me) < Fix.Zero);
        Assert.Equal(DeedKind.Insulted, _world.FindName(_world.Player)!.Deeds[^1].Kind);

        for (int deal = 0; deal < 14; deal++)
        {
            TestPack.Run(_world, 15);
            Holding lot = ForSale()[deal];
            Ok(new BuyLot(lot.Lot, _world.Estate.ListingOf(lot).Asking, Money.Zero, 30, false));
        }
        Assert.True(Trust(TrustGroup.Sellers) > Fix.FromInt(GameWorld.TrustedFrom), Trust(TrustGroup.Sellers).ToString());
        Assert.InRange(_world.SellersGive(Me).ToDouble(), .008, .02);

        // Owners now call before a sign goes up, and what they ask can really be paid.
        var told = new List<string>();
        for (int month = 0; month < 30 && _world.Estate.Calls.Count == 0; month++) told.AddRange(News(10));
        Assert.Contains(told, text => text.Contains("called you first"));
        OwnersCall call = _world.Estate.Calls[^1];
        Assert.True(_world.Estate.CallOf(call.Lot) == call && _world.Estate.Find(call.Lot)?.Owner == null);
        string said = Ok(new BuyLot(call.Lot, call.Price, Money.Zero, 30, false));
        Assert.True(_world.Estate.Find(call.Lot)!.Owner == _world.Player, call.Price + " until " + call.Until + " on " + _world.Today + ": " + said);
    }

    [Fact]
    public void What_trust_changes_stays_small()
    {
        // At the very most. Nobody should have to be nice to win, and nobody gets rich by being nice alone.
        GetRich(1_000);
        GoodName name = _world.NameOf(Me);
        foreach (int level in new[] { -100, 100 })
        {
            for (int i = 0; i < name.Trust.Length; i++) name.Trust[i] = Fix.FromInt(level);
            Assert.InRange(Math.Abs(_world.SellersGive(Me).ToDouble()), .019, .021);
            Assert.InRange(Math.Abs(_world.BusinessOwnersGive(Me).ToDouble()), .029, .031);
            Assert.InRange(Math.Abs(1 - _world.BuildersAsk(_world.Player).ToDouble()), .039, .051);
            Assert.InRange(Math.Abs(_world.StaffFeels(_world.Player).ToDouble()), .049, .051);
            Assert.InRange(Math.Abs(1 - _world.TenantsStay(_world.Player).ToDouble()), .149, .151);
            Assert.InRange(Math.Abs(_world.TownAdds(Me).ToDouble()), 14.9, 15.1);
        }
    }

    [Fact]
    public void Nobody_gets_richer_by_giving()
    {
        // The same five years twice: once with a tenth given away every year, once without.
        static Money Worth(bool gives)
        {
            var test = new GivingTests();
            test.GetRich(20_000_000);
            for (int year = 0; year < 5; year++)
            {
                if (gives) test.Ok(new GiveToCause("hospital", test.Home, Usd(1_000_000)));
                TestPack.Run(test._world, 365);
            }
            return test._world.NetWorthOf(test.Me);
        }
        Money lost = Worth(false) - Worth(true);
        Assert.InRange(lost.Cents / 100, 3_000_000, 5_400_000);
    }

    [Fact]
    public void An_heir_keeps_half_the_trust_and_all_the_names()
    {
        _world = World(3, true);
        GetRich(3_000_000_000);
        NamedGift gift = Give("hospital", Kind("hospital", item => item.IsBuilding));
        GoodName name = _world.NameOf(Me);
        Family family = _world.FamilyOf(_world.Player);
        while (family.Partner == null)
        {
            if (family.Candidates.Count > 0) Ok(new AskOut(family.Candidates[0].Number));
            else TestPack.Run(_world, 31);
        }
        for (int week = 0; week < 80 && _world.WhyNotMarry(family).Length > 0; week++)
        {
            Do(new GoOut("walk"));
            TestPack.Run(_world, 7);
        }
        Ok(new Marry("town_hall"));
        Ok(new PlanChild(false, ""));
        for (int day = 0; day < 400 && family.Children().Count == 0; day++) TestPack.Run(_world, 1);
        Assert.Contains(_world.NamesFor(Me), item => item.EndsWith(" Family"));
        Assert.True(_world.NamesFor(Me).Count >= 4);
        for (int i = 0; i < 4; i++) Owner(new AgeFamily(_world.Player, 20));
        name.Trust[(int)TrustGroup.Sellers] = Fix.FromInt(80);
        Fix before = Fix.Zero;
        for (int hour = 0; hour < 24 * 366 * 20 && !family.IsWaiting; hour++)
        {
            before = Trust(TrustGroup.Sellers);
            _world.Tick();
        }
        Assert.True(family.IsWaiting);
        Ok(new ContinueAs(family.Children()[0].Number));
        Assert.InRange((Trust(TrustGroup.Sellers) / before).ToDouble(), .49, .51);
        Assert.Contains(gift, _world.NamedGifts);
        Assert.Contains("Ada Quill", _world.NamesFor(Me));
    }
}

internal static class FixNumbers
{
    public static double ToDouble(this Fix value) => (double)value.Raw / Fix.One.Raw;
}
