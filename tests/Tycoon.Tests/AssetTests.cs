using System;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Index funds, gold, daily funds and bonds on the same exchange as shares.</summary>
public class AssetTests
{
    private readonly GameWorld _world = TestPack.NewWorld(3, new RunRules { Surprises = false });

    private BrokerAccount Mine => _world.PlayerBroker!;
    private CommandResult Do(Command command) => _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command);
    private CommandResult Trade(TradeSide side, string id, long count) => Do(new PlaceOrder(id, side, TradeType.Market, count, 0, false));
    private int At(string id) => _world.Assets.Find(id);
    private long Held(string id) => _world.Broker.SharesOf(Mine, At(id));

    private void Fund(long dollars)
    {
        var gift = new TransferMoney(_world.MoneyIssuer, _world.PlayerCash, Money.FromUnits(dollars));
        Assert.True(_world.Submit(_world.CentralBank, _world.Actors.LastNumber(_world.CentralBank) + 1, gift).Accepted);
        Assert.True(Do(new OpenBrokerage(Money.FromUnits(dollars))).Accepted);
        while (!_world.IsStockMarketOpen || _world.Hour != 11) _world.Tick();
    }

    private void CheckEverything()
    {
        Assert.Equal(Money.Zero, _world.LedgerSum());
        for (int i = 0; i < _world.Exchange.Listings.Count; i++) Assert.Equal(_world.Exchange.Listings[i].Shares, _world.Exchange.CountShares(i));
    }

    [Theory]
    [InlineData(0.05, 0.05, 20, 1_000_000)] // Paying what the market asks is worth the face value.
    [InlineData(0.05, 0.10, 2, 953_514)] // 25,000 / 1.05 + 1,025,000 / 1.05², in ten-thousandths of a dollar. Half the yield for each half year.
    [InlineData(0.05, 0.00, 2, 1_049_481)] // No yield goes below 0.05%.
    public void Bonds_are_priced_by_their_payments(double coupon, double yield, int payments, long expected)
    {
        long price = BondMath.Price(Rate(coupon), payments, Fix.One, Rate(yield));
        Assert.InRange(price, expected - 60, expected + 60);
        if (yield > 0) Assert.InRange((BondMath.YieldAt(price, Rate(coupon), payments, Fix.One).ToDecimal() - (decimal)yield) * 10_000, -1m, 1m);
        static Fix Rate(double rate) => Fix.Ratio((long)Math.Round(rate * 10_000), 10_000);
    }

    [Fact]
    public void A_giant_with_a_few_cents_of_debt_can_still_be_rated()
    {
        Money cash = Money.FromUnits(400_000_000_000), profit = Money.FromUnits(90_000_000_000);
        foreach (long cents in new long[] { 1, 40, 5_000 })
            Assert.Equal(100, Tycoon.Sim.Companies.RatingMath.Points(profit, Money.Zero, Money.FromUnits(200_000_000_000), Money.FromCents(cents), cash, Fix.Ratio(5, 100)));
        Assert.InRange(Tycoon.Sim.Companies.RatingMath.Points(-profit, Money.Zero, Money.FromCents(1), Money.FromCents(1), Money.Zero, Fix.Ratio(5, 100)), 0, 20);
    }

    [Fact]
    public void Prices_stay_close_to_what_is_inside_and_books_balance()
    {
        for (int month = 0; month < 18; month++)
        {
            TestPack.Run(_world, 30);
            while (!_world.IsStockMarketOpen || _world.Hour != 15) _world.Tick();
            foreach (Fund fund in _world.Assets.Funds) Near(fund.Listing, fund.Value, 0.02m);
            foreach (Bond bond in _world.Assets.Bonds) Near(bond.Listing, bond.Value, 0.04m);
        }
        CheckEverything();

        void Near(int listing, long value, decimal most) =>
            Assert.True(Math.Abs(_world.Exchange.Listings[listing].Last / (decimal)value - 1) < most, _world.NameOf(listing) + ": " + _world.Exchange.Listings[listing].Last + " for " + value);
    }

    [Fact]
    public void An_index_fund_follows_its_companies_and_daily_funds_multiply_each_day()
    {
        Fund big = _world.Assets.Funds[_world.Assets.Find("big_30_fund") - _world.Assets.Funds[0].Listing];
        Fund twice = _world.Assets.FundAt(At("big_30_double"))!, other = _world.Assets.FundAt(At("big_30_inverse"))!;
        Assert.Equal(30, big.Companies.Distinct().Count());
        Assert.Equal(30, Enumerable.Range(0, 30).Count(i => _world.Assets.ShareOf(big, i) > Fix.Zero));
        Assert.InRange(Enumerable.Range(0, 30).Sum(i => _world.Assets.ShareOf(big, i).ToDecimal()), 0.999m, 1.001m);
        decimal b = big.Value, t = twice.Value, o = other.Value;
        int days = 0;
        while (days < 40)
        {
            _world.Tick();
            if (_world.Hour != 18 || _world.Today.IsWeekend) continue;
            days++;
            decimal move = big.Value / b - 1;
            Assert.InRange(twice.Value / t - 1 - 2 * move, -0.004m, 0.004m);
            Assert.InRange(other.Value / o - 1 + move, -0.004m, 0.004m);
            (b, t, o) = (big.Value, twice.Value, other.Value);
        }
    }

    [Fact]
    public void Fund_payouts_and_bond_interest_are_taxed_as_what_they_are()
    {
        Fund(1_000_000);
        Assert.StartsWith("Bought 1,000 shares of Whole Market Fund", Trade(TradeSide.Buy, "whole_market_fund", 1_000).Message);
        TestPack.Run(_world, 170);
        Assert.Equal(1_000, Held("whole_market_fund"));
        Money dividends = _world.Taxes.FileOf(_world.Player).Year.Dividends, interest = _world.Taxes.FileOf(_world.Player).Year.Interest;
        Assert.True(dividends > Money.Zero);
        while (!_world.IsStockMarketOpen) _world.Tick();
        Assert.StartsWith("Bought 500 bonds of 10-year government bond A", Trade(TradeSide.Buy, "government_10_a", 500).Message);
        Bond bond = _world.Assets.BondAt(At("government_10_a"))!;
        GameDate due = bond.NextPayment;
        Money before = Mine.DividendsPaid;
        int left = bond.PaymentsLeft;
        while (bond.NextPayment == due) _world.Tick();
        Assert.Equal(left - 1, bond.PaymentsLeft);
        Assert.True(_world.Taxes.FileOf(_world.Player).Year.Interest - interest >= Money.FromCents(bond.Payment * 500 / 100));
        Assert.True(Mine.DividendsPaid - before >= Money.FromCents(bond.Payment * 500 / 100));
        CheckEverything();
    }

    [Fact]
    public void A_bond_pays_back_in_full_at_the_end_and_a_new_one_takes_its_place()
    {
        Fund(100_000);
        Bond bond = _world.Assets.BondAt(At("government_2_b"))!;
        Assert.True(Trade(TradeSide.Buy, "government_2_b", 100).Accepted);
        Do(new PlaceOrder("government_2_b", TradeSide.Buy, TradeType.Limit, 10, 500_000, true));
        Assert.Single(Mine.Orders);
        Money paid = Mine.Lots.Aggregate(Money.Zero, (sum, lot) => sum + lot.Cost);
        GameDate ends = bond.Matures;
        while (bond.Matures == ends) _world.Tick();
        Assert.Equal(0, Held("government_2_b"));
        Assert.Empty(Mine.Orders);
        Assert.Equal(Money.FromUnits(10_000) - paid, Mine.GainsTaken);
        Assert.InRange(bond.Matures.DayNumber - _world.Today.DayNumber, 700, 735);
        Assert.Equal(4, bond.PaymentsLeft);
        while (!_world.IsStockMarketOpen) _world.Tick();
        Assert.True(Trade(TradeSide.Buy, "government_2_b", 10).Accepted);
        CheckEverything();
    }

    [Fact]
    public void When_a_company_cannot_pay_its_bond_gives_back_what_the_court_leaves()
    {
        Fund(100_000);
        Bond bond = _world.Assets.BondAt(At("quillstone_bond"))!;
        Company issuer = _world.Companies.At(bond.Issuer)!;
        Assert.True(Trade(TradeSide.Buy, "quillstone_bond", 50).Accepted);
        Money paid = Mine.Lots.Aggregate(Money.Zero, (sum, lot) => sum + lot.Cost);
        _world.TakeEvents();
        typeof(Company).GetProperty(nameof(Company.Rating))!.SetValue(issuer, CreditRating.D);
        while (Held("quillstone_bond") > 0) _world.Tick();
        CaseLine lenders = _world.CaseOf(issuer.Listing)!.Lines.Single(line => line.Who == Creditor.Lenders);
        double part = (double)(Mine.GainsTaken + paid).Cents / Money.FromUnits(50 * 100).Cents;
        Assert.InRange(part, 0.2, 0.6);
        Assert.Equal((double)lenders.Got.Cents / lenders.Owed.Cents, part, 3);
        TestPack.Run(_world, 40);
        Assert.NotEqual(CreditRating.D, issuer.Rating);
        Assert.True(_world.Assets.YieldOf(bond) > _world.Assets.GovernmentYield(Fix.FromInt(5)) + Fix.Ratio(2, 100));
        TestPack.Run(_world, 10);
        CheckEverything();
    }

    [Fact]
    public async Task Funds_and_bonds_survive_saving_and_give_the_same_world()
    {
        var game = new LocalGameService(3, TestPack.Modern);
        GameWorld world = game.World;
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(50_000)));
        await game.SubmitAsync(new OpenBrokerage(Money.FromUnits(50_000)));
        while (!world.IsStockMarketOpen) world.Tick();
        Assert.True((await game.SubmitAsync(new PlaceOrder("growth_20_triple", TradeSide.Buy, TradeType.Market, 100, 0, false))).Accepted);
        Assert.True((await game.SubmitAsync(new PlaceOrder("peach_bond", TradeSide.Buy, TradeType.Market, 20, 0, false))).Accepted);
        TestPack.Run(world, 40);
        GameWorld copy = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern).World;
        Assert.Equal(world.StateHash(), copy.StateHash());
        TestPack.Run(world, 60);
        TestPack.Run(copy, 60);
        Assert.Equal(world.StateHash(), copy.StateHash());
    }

    [Fact]
    public async Task Every_fund_and_bond_has_a_page_with_true_numbers()
    {
        LocalGameService game = new LocalGameService(5, TestPack.Modern);
        MarketView market = await game.GetMarketAsync();
        Assert.Equal(14, market.Quotes.Count(quote => quote.Kind == AssetKind.Fund));
        Assert.Equal(20, market.Quotes.Count(quote => quote.Kind == AssetKind.Bond));
        foreach (QuoteView quote in market.Quotes)
        {
            CompanyView view = (await game.GetCompanyAsync(quote.Id))!;
            Assert.Equal(quote.Kind == AssetKind.Fund, view.Fund != null);
            Assert.Equal(quote.Kind == AssetKind.Bond, view.Bond != null);
            if (view.Fund != null) Assert.True(view.Fund.Kind != FundKind.Shares || view.Fund.Largest.Count > 3);
            if (view.Bond == null) continue;
            Assert.Equal(view.Bond.IssuerId.Length > 0, view.Bond.Rating != 0);
            Assert.InRange(quote.Yield.ToDecimal(), 0.005m, 0.2m);
            if (view.Bond.IssuerId.Length > 0) Assert.Equal(quote.Id, (await game.GetCompanyAsync(view.Bond.IssuerId))!.BondId);
        }
    }

    [Theory]
    [InlineData("\"multiple\": 3", "\"multiple\": 0", "must be -3 to 3 without 0")]
    [InlineData("\"kind\": \"gold\"", "\"kind\": \"silver\"", "must be one of")]
    [InlineData("\"issuer\": \"peach\"", "\"issuer\": \"plum\"", "is not a listed company")]
    [InlineData("\"ticker\": \"GV2A\"", "\"ticker\": \"GV2B\"", "")]
    [InlineData("\"years\": 2, \"months_old\": 16", "\"years\": 2, \"months_old\": 23", "at least two months")]
    [InlineData("\"fee\": 0.0025", "\"fee\": 0.25", "must be from")]
    [InlineData("\"reach\": 6, \"fee\": 0.0003", "\"reach\": 6, \"fees\": 0.0003", "")]
    public void Bad_fund_and_bond_files_are_refused_with_a_clear_message(string old, string with, string expected) =>
        Assert.Contains(EraPack.Validate(new TestPack().Replace("assets.json", old, with)).Select(p => p.ToString()), p => p.StartsWith("assets.json line ") && p.Contains(expected));
}
