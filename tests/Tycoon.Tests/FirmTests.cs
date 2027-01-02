using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Tax;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public class FirmTests
{
    private readonly GameWorld _world = NewWorld();

    /// <summary>Not every world has a fitting business for sale at the start.</summary>
    private static GameWorld NewWorld()
    {
        for (ulong seed = 4; ; seed++)
        {
            GameWorld world = TestPack.NewBusinessWorld(seed, new RunRules { Surprises = false, StartingCash = Money.FromUnits(3_000_000) });
            if (world.Firms.Firms.Any(Fits) || seed == 40) return world;
        }
    }

    private static bool Fits(Firm f) => f.IsForSale && f.Kind.Inputs.Count > 0 && f.Asking < Money.FromUnits(2_000_000) && f.Asking > Money.FromUnits(150_000) && f.Kind.SiteCost < Money.FromUnits(700_000) && f.LastYear(q => q.Profit) > Money.Zero;

    private Money Cash => _world.GetAccount(_world.PlayerCash).Balance;
    private FirmEngine Firms => _world.Firms;
    private TaxYear Year => _world.Taxes.FileOf(_world.Player).Year;

    private CommandResult Do(Command command) => _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command);

    private string Ok(Command command)
    {
        CommandResult result = Do(command);
        Assert.True(result.Accepted, result.Message);
        return result.Message;
    }

    private List<string> Run(int days, GameWorld? world = null)
    {
        world ??= _world;
        TestPack.Run(world, days);
        Assert.Equal(Money.Zero, world.LedgerSum());
        return world.TakeEvents().Where(e => e.Kind == GameEventKind.Personal).Select(e => e.Message).ToList();
    }

    /// <summary>Buys the most profitable business for its price, with a store of materials.</summary>
    private Firm Buy()
    {
        Firm firm = Firms.Firms.Where(Fits).OrderByDescending(f => (double)f.LastYear(q => q.Profit).Cents / f.Asking.Cents).First();
        Ok(new BuyFirm(firm.Number, firm.Asking));
        return firm;
    }

    private static void CheckBooks(Firm firm)
    {
        for (int i = 1; i < firm.Reports.Count; i++)
        {
            FirmReport was = firm.Reports[i - 1], now = firm.Reports[i];
            Assert.Equal(now.Cash, was.Cash + now.CashChange);
            Assert.Equal(now.Equity, was.Equity + now.Profit + now.PaidIn - now.PaidOut);
        }
    }

    [Fact]
    public void Buying_costs_the_price_and_a_fee_and_counts_in_net_worth()
    {
        Money before = Cash;
        Firm firm = Buy();
        Assert.Equal(before - firm.Bought, Cash);
        Assert.Equal(_world.Player, firm.Owner);
        Assert.Equal(4, firm.Reports.Count);
        Assert.Equal(Firms.ValueOf(firm), _world.BusinessWorth(_world.PlayerPerson));
        Assert.True(_world.NetWorthOf(_world.PlayerPerson) > Cash);
        Assert.False(Do(new BuyFirm(firm.Number, Money.FromUnits(1))).Accepted);
    }

    [Fact]
    public void A_low_offer_ends_the_talks_for_a_few_days()
    {
        Firm firm = Firms.Firms.First(f => f.IsForSale && f.Asking < Money.FromUnits(1_000_000));
        Assert.Contains("said no", Do(new BuyFirm(firm.Number, firm.Asking * Fix.Ratio(1, 2))).Message);
        Assert.Contains("talk again", Do(new BuyFirm(firm.Number, firm.Asking)).Message);
        Run(5);
        Ok(new BuyFirm(firm.Number, firm.Asking));
    }

    [Fact]
    public void Sellers_keep_their_price_near_what_the_business_is_worth()
    {
        int seen = 0;
        for (int day = 0; day < 270; day++)
        {
            Run(1);
            // The day begins at midnight, so this is right after the look at the price on Monday.
            if (_world.Today.Weekday != 2) continue;
            foreach (Firm firm in Firms.Firms.Where(f => f.Owner == null && f.IsForSale))
            {
                double part = (double)firm.Asking.Cents / Math.Max(1, Firms.ValueOf(firm).Cents);
                if (firm.Asking <= Money.FromUnits(2_000) * _world.Macro.PriceLevel * Fix.Ratio(101, 100)) continue;

                // They ask at least 98%. Rounding takes off up to 1%, and the value can still move a little on that day.
                Assert.InRange(part, 0.965, 1.19);
                seen++;
            }
        }
        Assert.True(seen > 300, "Only " + seen + " offers were seen.");
    }

    [Fact]
    public void Books_balance_for_everyone_and_money_is_never_made_up()
    {
        Buy();
        Run(500);
        Assert.All(Firms.Firms, CheckBooks);
    }

    [Fact]
    public void Dearer_brings_fewer_customers_and_cheaper_brings_more()
    {
        long Made(Fix price)
        {
            GameWorld world = TestPack.NewBusinessWorld(4, new RunRules { Surprises = false, StartingCash = Money.FromUnits(3_000_000) });
            Firm firm = world.Firms.Firms.First(f => f.IsForSale && f.Asking < Money.FromUnits(2_000_000));
            Assert.True(world.Submit(world.Player, 1, new BuyFirm(firm.Number, firm.Asking)).Accepted);
            FirmPlan plan = firm.NextPlan;
            plan.Price = price;
            Assert.True(world.Submit(world.Player, 2, new SetFirmPlan(firm.Number, plan, false)).Accepted);
            Run(200, world);
            return firm.Reports[^1].Busy.Raw;
        }
        long cheap = Made(Fix.Ratio(90, 100)), usual = Made(Fix.One), dear = Made(Fix.Ratio(125, 100));
        Assert.True(cheap > usual && usual > dear, cheap + " " + usual + " " + dear);
    }

    [Fact]
    public void Plans_outside_the_limits_are_refused_with_a_reason()
    {
        Firm firm = Buy();
        FirmPlan plan = firm.NextPlan;
        plan.Price = Fix.FromInt(3);
        Assert.StartsWith("The price must be", Do(new SetFirmPlan(firm.Number, plan, false)).Message);
        Assert.False(Do(new SetFirmPlan(firm.Number + 9_999, firm.NextPlan, false)).Accepted);
        Firm others = Firms.Firms.First(f => f.Owner == null);
        Assert.StartsWith("You do not own", Do(new SetFirmPlan(others.Number, others.NextPlan, false)).Message);
        Assert.False(Do(new OpenFirmSites(firm.Number, 400)).Accepted);
        Assert.False(Do(new MoveFirmMoney(firm.Number, Money.FromUnits(900_000_000), true)).Accepted);
        Assert.False(Do(new StockUp(firm.Number, "unicorns", 30)).Accepted);
    }

    [Fact]
    public void A_manager_asks_first_and_changes_nothing_without_a_yes()
    {
        Firm firm = Buy();
        Assert.Equal(PlanControl.Asks, firm.Control);
        FirmPlan mine = firm.NextPlan;
        List<string> told = new List<string>();
        for (int day = 0; day < 400 && !firm.HasIdea; day++) told.AddRange(Run(1));
        Assert.True(firm.HasIdea);
        Assert.Contains(told, m => m.Contains("without your yes", StringComparison.Ordinal));
        Assert.True(firm.NextPlan.Same(mine) && firm.Plan.Same(mine));
        FirmPlan idea = firm.Idea;
        Ok(new AnswerFirmIdea(firm.Number, false));
        Assert.True(firm.NextPlan.Same(mine) && !firm.HasIdea);
        Assert.False(Do(new AnswerFirmIdea(firm.Number, true)).Accepted);

        for (int day = 0; day < 400 && !firm.HasIdea; day++) Run(1);
        idea = firm.Idea;
        Ok(new AnswerFirmIdea(firm.Number, true));
        Assert.True(firm.NextPlan.Same(idea) && firm.Plan.Same(idea));

        // Two years of silence change nothing.
        int sites = firm.Sites + firm.Opening.Count;
        Run(730);
        Assert.True(firm.NextPlan.Same(idea));
        Assert.Equal(sites, firm.Sites + firm.Opening.Count);
        CheckBooks(firm);
    }

    [Fact]
    public void The_owner_picks_who_decides()
    {
        Firm firm = Buy();
        FirmPlan mine = firm.NextPlan;
        Ok(new SetFirmControl(firm.Number, PlanControl.Owner));
        for (int day = 0; day < 400; day++)
        {
            Run(1);
            Assert.False(firm.HasIdea);
        }
        Assert.True(firm.NextPlan.Same(mine));
        Ok(new SetFirmControl(firm.Number, PlanControl.Manager));
        Run(400);
        Assert.False(firm.HasIdea);
        Assert.False(firm.NextPlan.Same(mine));
        Assert.False(Do(new SetFirmControl(firm.Number, (PlanControl)9)).Accepted);
        Ok(new SetFirmPlan(firm.Number, mine, false));
        Assert.Equal(PlanControl.Asks, firm.Control);
        Assert.False(Do(new SetFirmControl(Firms.Firms.First(f => f.Owner == null).Number, PlanControl.Owner)).Accepted);
    }

    [Fact]
    public void Running_it_yourself_takes_hours_and_saves_the_manager()
    {
        Firm firm = Buy();
        Ok(new SetFirmBoss(firm.Number, 2, 0));
        Assert.True(Firms.ManagerPay(firm, firm.Skill) > Money.Zero);
        int before = _world.Life.PlannedHours(_world.PlayerPerson);
        Ok(new SetFirmBoss(firm.Number, 0, 40));
        Assert.Equal(before + 40, _world.Life.PlannedHours(_world.PlayerPerson));
        Fix skill = _world.PlayerPerson.Skills.Management;
        Run(120);
        Assert.Equal(Money.Zero, firm.Current.Manager);
        Assert.True(_world.PlayerPerson.Skills.Management > skill);
        Assert.False(Do(new SetFirmBoss(firm.Number, 0, 61)).Accepted);
    }

    [Fact]
    public void Money_you_put_in_comes_back_free_of_tax_and_the_rest_is_a_dividend()
    {
        Firm firm = Buy();
        Assert.Equal(CommandCode.NotAllowed, Do(new TransferMoney(_world.PlayerCash, firm.Account, Money.FromUnits(1))).Code);
        Money taxed = Year.Dividends;
        Ok(new MoveFirmMoney(firm.Number, Money.FromUnits(5_000), true));
        Ok(new MoveFirmMoney(firm.Number, Money.FromUnits(5_000), false));
        Assert.Equal(taxed, Year.Dividends);
        Ok(new MoveFirmMoney(firm.Number, Money.FromUnits(1_000), false));
        Assert.Equal(taxed + Money.FromUnits(1_000), Year.Dividends);
    }

    [Fact]
    public void Profit_can_be_taxed_as_your_own_income_from_january()
    {
        Firm firm = Buy();
        Ok(new SetFirmTax(firm.Number, true));
        Assert.False(firm.PassesThrough);
        while (_world.Today < GameDate.Of(2028, 1, 2)) Run(1);
        Assert.True(firm.PassesThrough);
        while (_world.Today < GameDate.Of(2028, 4, 2)) Run(1);
        FirmReport first = firm.Reports[^1];
        Assert.Equal(Money.Zero, first.Tax);
        Assert.Equal(first.BeforeTax, Year.PassedProfit);
        Assert.Equal(Money.Zero, Year.Dividends);
    }

    [Fact]
    public void A_fixed_price_holds_until_it_ends()
    {
        Firm firm = Buy();
        string good = _world.Goods.Settings.Goods[firm.Kind.Inputs[0].Good].Id;
        Ok(new MoveFirmMoney(firm.Number, Money.FromUnits(300_000), true));
        Ok(new SignContract(firm.Number, good, 6, Fix.Ratio(1, 2)));
        Assert.False(Do(new SignContract(firm.Number, good, 6, Fix.Ratio(1, 2))).Accepted);
        Money price = firm.Contracts[0].UnitPrice;
        long before = firm.Stocks[0].Amount;
        Ok(new StockUp(firm.Number, good, 20));
        Assert.True(firm.Stocks[0].Amount > before);
        Run(100);
        Assert.Equal(price, firm.Contracts[0].UnitPrice);
        Assert.Contains(Run(100), text => text.Contains("supply contract"));
        Assert.Empty(firm.Contracts);
    }

    [Fact]
    public void New_sites_open_later_and_can_be_closed()
    {
        Firm firm = Buy();
        Ok(new MoveFirmMoney(firm.Number, Firms.SiteCostNow(firm.Kind) * Fix.Ratio(3, 2), true));
        int sites = firm.Sites;
        Ok(new OpenFirmSites(firm.Number, 1));
        Assert.Equal(sites, firm.Sites);
        Assert.Contains(ComingUpReader.Read(_world), item => item.Topic == NoticeTopic.OwnBusiness || firm.Kind.DaysToOpen > ComingUpReader.DaysAhead);
        Run(firm.Kind.DaysToOpen + 1);
        Assert.Equal(sites + 1, firm.Sites);
        Ok(new CloseFirmSite(firm.Number));
        Assert.Equal(sites, firm.Sites);
        Run(100);
        CheckBooks(firm);
    }

    /// <summary>Takes all the money out so that it cannot pay its bills.</summary>
    private Firm Ruin(bool guaranteed)
    {
        Firm firm = Buy();
        Ok(new SetFirmBoss(firm.Number, 3, 0));
        Ok(new BorrowForFirm(firm.Number, Firms.LoanFor(firm, guaranteed).Most, guaranteed));
        FirmPlan plan = firm.NextPlan;
        plan.Price = Fix.FromInt(2);
        plan.Payout = Fix.One;
        Ok(new SetFirmPlan(firm.Number, plan, false));
        for (int day = 0; day < 700 && Firms.Find(firm.Number) != null; day++)
        {
            if (firm.Bills == Money.Zero && Firms.CashOf(firm) > Money.Zero) Do(new MoveFirmMoney(firm.Number, Firms.CashOf(firm), false));
            Run(1);
        }
        Assert.Null(Firms.Find(firm.Number));
        return firm;
    }

    [Fact]
    public void A_failed_business_only_costs_what_you_put_in()
    {
        Ruin(false);
        Assert.DoesNotContain(_world.PlayerPerson.Credit.Accounts, account => account.Balance > Money.Zero);
    }

    [Fact]
    public void A_guaranteed_loan_becomes_your_own_debt()
    {
        Firm firm = Ruin(true);
        Assert.True(firm.Guaranteed);
        Assert.Contains(_world.PlayerPerson.Credit.Accounts, account => account.Kind == Sim.Credit.CreditKind.BusinessDebt && account.Balance > Money.Zero);
    }

    [Fact]
    public void Selling_pays_you_and_taxes_the_gain()
    {
        Firm firm = Buy();
        Money before = Cash, price = Firms.QuickPrice(firm);
        Ok(new SellFirm(firm.Number));
        Assert.Equal(before + price, Cash);
        Assert.Equal(price - firm.Bought, Year.ShortGains);
        Assert.Null(FirmReader.One(_world, firm.Number));

        Firm second = Firms.Firms.First(f => f.IsForSale && f.Asking < Money.FromUnits(500_000));
        Ok(new BuyFirm(second.Number, second.Asking));
        Ok(new OfferFirm(second.Number, Money.FromUnits(1_000)));
        Assert.Contains(Run(60), text => text.StartsWith("You sold", StringComparison.Ordinal));
        Assert.Equal(0, Firms.OwnedBy(_world.Player));
    }

    [Fact]
    public void Names_must_be_plain_and_new()
    {
        Firm firm = Buy();
        Ok(new RenameFirm(firm.Number, "  Reed & Sons  "));
        Assert.Equal("Reed & Sons", firm.Name);
        Assert.False(Do(new RenameFirm(firm.Number, "<b>")).Accepted);
        Assert.False(Do(new RenameFirm(firm.Number, Firms.Firms.First(f => f != firm).Name)).Accepted);
    }

    [Fact]
    public async System.Threading.Tasks.Task The_news_about_a_business_opens_that_business()
    {
        var game = new LocalGameService(4, TestPack.Modern, new RunRules { Surprises = false, StartingCash = Money.FromUnits(3_000_000) });
        Firm firm = game.World.Firms.Firms.First(f => f.IsForSale && f.Asking < Money.FromUnits(2_000_000));
        Assert.True((await game.SubmitAsync(new BuyFirm(firm.Number, firm.Asking))).Accepted);
        for (int hour = 0; hour < 100 * 24; hour++) game.Step();
        List<NewsItem> about = game.Record.News(NewsGroup.You).Where(item => item.Topic == NoticeTopic.OwnBusiness).ToList();
        Assert.NotEmpty(about);
        Assert.All(about, item => Assert.Equal(firm.Number.ToString(), item.Company));
        FirmView view = FirmReader.One(game.World, firm.Number)!;
        Assert.True(view.Quote.Mine);
        Assert.Equal(firm.Kind.Inputs.Count, view.Materials.Count);
    }
}
