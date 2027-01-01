using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Companies that come and go: launches, new businesses, going public, takeovers, and running a listed company.</summary>
public class DealTests
{
    private static readonly Money Fortune = Money.FromUnits(30_000_000_000);

    private static GameWorld NewWorld(ulong seed = 3, bool broker = true)
    {
        GameWorld world = TestPack.NewWorld(seed, new RunRules { Surprises = false, StartingCash = Fortune });
        if (broker) Ok(world, new OpenBrokerage(Money.FromUnits(25_000_000_000)));
        return world;
    }

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);

    private static string Ok(GameWorld world, Command command)
    {
        CommandResult result = Do(world, command);
        Assert.True(result.Accepted, result.Message);
        return result.Message;
    }

    private static void Refused(GameWorld world, Command command, string because)
    {
        CommandResult result = Do(world, command);
        Assert.False(result.Accepted);
        Assert.Contains(because, result.Message);
    }

    /// <summary>Runs until something is true and returns what the player was told.</summary>
    private static List<string> Until(GameWorld world, Func<bool> done, int mostDays = 400)
    {
        var told = new List<string>();
        for (int hour = 0; !done(); hour++)
        {
            Assert.True(hour < mostDays * GameClock.TicksPerDay, "It never happened.");
            world.Tick();
            told.AddRange(world.TakeEvents().Where(e => e.Kind == GameEventKind.Personal).Select(e => e.Message));
        }
        CheckBooks(world);
        return told;
    }

    private static List<string> Days(GameWorld world, int days)
    {
        long end = world.CurrentTick + days * GameClock.TicksPerDay;
        return Until(world, () => world.CurrentTick >= end, days + 1);
    }

    private static void CheckBooks(GameWorld world)
    {
        Assert.Equal(Money.Zero, world.LedgerSum());
        foreach (Company company in world.Companies.Companies) Assert.Equal(company.Shares, world.Exchange.CountShares(company.Listing));
    }

    private static Company Small(GameWorld world) => world.Companies.Companies.Where(c => c.State == CompanyState.Listed && world.Companies.IsSmall(c)).OrderByDescending(c => c.Value * (decimal)c.Shares).First();
    private static long HeldBy(GameWorld world, Company company) => world.Broker.SharesOf(world.PlayerBroker!, company.Listing);

    /// <summary>Buys 80% of a company with an offer the board backs, raising it if a rival comes.</summary>
    private static Company TakeOver(GameWorld world)
    {
        Company company = Small(world);
        Ok(world, new MakeOffer(company.Settings.Id, Math.Max(world.BoardPrice(company), world.Exchange.Listings[company.Listing].Last), Fix.Ratio(80, 100)));
        while (world.OfferFor(company.Listing) is { } offer)
        {
            if (offer.Rival >= 0) Ok(world, new MakeOffer(company.Settings.Id, Exchange.RoundPrice(offer.RivalPrice * 105 / 100), Fix.Ratio(80, 100)));
            Days(world, 1);
        }
        Assert.Equal(world.Player.Value, company.Boss);
        return company;
    }

    /// <summary>Saves and opens a world, and checks that both go on in the same way.</summary>
    private static void SaveAndGoOn(GameWorld world, int days = 20)
    {
        SaveFile save = SaveFile.FromBytes(SaveFile.Create(new SaveHeader { RunId = "test", EraId = "modern", EraName = "Modern", GameDate = world.Today }, world, new RunRecord(), false).ToBytes());
        GameWorld copy = save.Restore(TestPack.Modern);
        Assert.Equal(Hashes(world), Hashes(copy));
        Days(world, days);
        Days(copy, days);
        Assert.Equal(Hashes(world), Hashes(copy));
    }

    private static string Hashes(GameWorld world) => string.Join("\n", world.ModuleHashes().Select(module => module.Module + " " + module.Hash));

    // ---- Launches ------------------------------------------------------------------------------------------

    [Fact]
    public void A_bid_is_set_aside_and_becomes_shares_at_the_launch_price()
    {
        GameWorld world = NewWorld();
        Company? joined = null;
        for (int tries = 0; tries < 6 && joined == null; tries++)
        {
            Until(world, () => world.Launches.Count > 0, 900);
            Launch launch = world.Launches[^1];
            Money free = world.Broker.FreeCash(world.PlayerBroker!);
            Refused(world, new BidForLaunch(launch.Number, 100, launch.Low - 1_000), "highest price must be from");
            Refused(world, new BidForLaunch(launch.Number, launch.Offered, launch.High), "a quarter");
            Ok(world, new BidForLaunch(launch.Number, 400, launch.High));
            Ok(world, new BidForLaunch(launch.Number, 300, launch.High * 11 / 10));
            Assert.Equal(Exchange.Cost(launch.High * 11 / 10, 300), launch.Bids.Single().SetAside);
            Assert.Equal(free - launch.Bids[0].SetAside, world.Broker.FreeCash(world.PlayerBroker!));
            if (tries == 0) SaveAndGoOn(world, 3);
            Until(world, () => !world.Launches.Contains(launch), 40);
            Assert.Equal(Money.Zero, world.PlayerBroker!.SetAside);
            joined = world.Companies.Find(launch.Settings.Id);
        }
        Assert.NotNull(joined);
        Lot lot = world.PlayerBroker!.Lots.Single(l => l.Listing == joined!.Listing);
        Assert.InRange(lot.Shares, 1, 300);
        Assert.Equal(Exchange.Cost(world.Exchange.Listings[joined!.Listing].PreviousClose, lot.Shares), lot.Cost);
        Days(world, 10);
        Assert.True(world.Exchange.Listings[joined.Listing].Candles.Daily.Count >= 5);
    }

    [Fact]
    public void A_bid_can_be_taken_back()
    {
        GameWorld world = NewWorld();
        Until(world, () => world.Launches.Count > 0, 900);
        Launch launch = world.Launches[0];
        Refused(world, new BidForLaunch(launch.Number, 0, 0), "no order");
        Ok(world, new BidForLaunch(launch.Number, 100, launch.High));
        Ok(world, new BidForLaunch(launch.Number, 0, 0));
        Assert.Empty(launch.Bids);
        Assert.Equal(Money.Zero, world.PlayerBroker!.SetAside);
        Refused(world, new BidForLaunch(9_999, 1, 100), "no more orders");
    }

    // ---- Packs ---------------------------------------------------------------------------------------------

    private sealed class OneFile(string text) : IPackFiles
    {
        public string? Read(string name) => text;
    }

    private static LaunchPack? ReadPack(string file, string text, out List<string> problems)
    {
        var found = new List<PackProblem>();
        LaunchPack? pack = LaunchPack.Read(new OneFile(text), file, TestPack.Modern.Settings.Goods!.Settings, found);
        problems = found.ConvertAll(p => p.ToString());
        return pack;
    }

    [Fact]
    public void A_pack_as_a_table_names_the_line_and_the_limit_of_every_mistake()
    {
        LaunchPack? pack = ReadPack("ipos.csv", LaunchPack.Example, out List<string> problems);
        Assert.Empty(problems);
        Assert.Equal(new[] { "EXRO", "EXSN" }, pack!.Entries.Select(e => e.Ticker));
        Assert.Equal(2, pack.Entries[0].Uses.Count);

        Assert.Null(ReadPack("ipos.csv", LaunchPack.Example.Replace(",0.05,0.12,", ",4.2,0.12,").Replace("EXSN", "exsn"), out problems));
        Assert.Contains("ipos.csv line 3: net_margin 4.2 is above the 0.6 limit", problems);
        Assert.Contains(problems, p => p.StartsWith("ipos.csv line 4: ticker", StringComparison.Ordinal));

        foreach (string broken in new[] { "", "\n\n", "id,name\n\"open", "id;name;ticker", LaunchPack.Example + "a,b,c", LaunchPack.Example.Replace("net_margin", "margin") })
        {
            Assert.Null(ReadPack("ipos.csv", broken, out problems));
            Assert.All(problems, p => Assert.StartsWith("ipos.csv", p));
            Assert.NotEmpty(problems);
        }
        foreach (string broken in new[] { "", "{", "[]", "{\"format\": 99, \"name\": \"x\", \"launches\": []}", "{\"format\": 1, \"name\": \"x\", \"launches\": 5}" })
        {
            Assert.Null(ReadPack("ipos.json", broken, out problems));
            Assert.NotEmpty(problems);
        }
    }

    [Fact]
    public void Companies_from_a_file_join_once_and_are_saved_with_the_run()
    {
        GameWorld world = NewWorld(5);
        LaunchPack pack = ReadPack("ipos.csv", LaunchPack.Example.Replace("2027-06-01", "2020-01-01"), out _)!;
        Assert.Equal("2 new companies will join the stock market.", Ok(world, new AddLaunches(pack.Name, pack.Entries)));
        Refused(world, new AddLaunches(pack.Name, pack.Entries), "already in this game");
        Assert.True(world.ComingLaunches.First(e => e.Id == "example_robots").Date > world.Today);
        Until(world, () => world.Launches.Any(l => l.Settings.Id == "example_robots"), 90);
        Until(world, () => world.Launches.All(l => l.Settings.Id != "example_robots"), 30);
        SaveAndGoOn(world);
    }

    // ---- Starting a business and taking it public ----------------------------------------------------------

    [Fact]
    public void A_business_started_from_nothing_opens_later_and_begins_unknown()
    {
        GameWorld world = NewWorld(4, false);
        FirmKind kind = world.Firms.Settings.Kinds.OrderBy(k => k.SiteCost.Cents).First();
        (Money site, Money papers, Money reserve) = world.Firms.StartCosts(kind);
        Money cash = world.GetAccount(world.PlayerCash).Balance;
        Refused(world, new FoundFirm(kind.Id, "north", "Tiny", site - Money.FromUnits(1), 0), "Put in at least");
        Refused(world, new FoundFirm(kind.Id, "nowhere", "Tiny", site, 0), "Choose");
        Refused(world, new FoundFirm(kind.Id, "north", "", site, 0), "");
        Assert.Contains("opens on", Ok(world, new FoundFirm(kind.Id, "north", "Corner Test", site + reserve, 0)));
        Firm firm = world.Firms.Firms.Single(f => f.Owner == world.Player);
        Assert.Equal(cash - site - reserve - papers, world.GetAccount(world.PlayerCash).Balance);
        Assert.Equal(0, firm.Sites);
        Assert.True(firm.Reputation < Fix.One);
        Fix before = firm.Reputation;
        Days(world, kind.DaysToOpen + 1);
        Assert.Equal(1, firm.Sites);
        Days(world, 200);
        Assert.True(firm.Reputation > before);
        Assert.True(firm.LastYear(q => q.Sales) > Money.Zero);
        Assert.Contains("worth", world.WhyNotPublic(firm));
        Ok(world, new MoveFirmMoney(firm.Number, world.WorthNeededToLaunch * Fix.FromInt(3), true));
        Assert.Contains("cash beyond a year of sales does not count", world.WhyNotPublic(firm));
        Refused(world, new GoPublic(firm.Number, "CRNR", Fix.Ratio(25, 100), 0), "worth");
    }

    /// <summary>Buys the largest business and adds money until a bank would take it public.</summary>
    private static Firm Ready(GameWorld world)
    {
        bool Large(Firm f) => f.IsForSale && f.LastYear(q => q.Profit) > f.Asking * Fix.Ratio(12, 100) && f.Asking + f.LastYear(q => q.Sales) > world.WorthNeededToLaunch * Fix.Ratio(5, 4);
        Until(world, () => world.Firms.Firms.Any(Large), 900);
        Firm firm = world.Firms.Firms.Where(Large).OrderByDescending(f => f.Asking).First();
        Ok(world, new BuyFirm(firm.Number, firm.Asking));
        Ok(world, new SetFirmBoss(firm.Number, 3, 0));
        Ok(world, new MoveFirmMoney(firm.Number, firm.LastYear(q => q.Sales) * Fix.FromInt(3), true));
        return firm;
    }

    [Fact]
    public void Going_public_turns_a_business_into_a_listed_company_that_its_founder_runs()
    {
        GameWorld world = NewWorld(4);
        Firm firm = Ready(world);
        Refused(world, new GoPublic(firm.Number, "MINE", Fix.Ratio(25, 100), 0), "two years");
        Until(world, () => world.WhyNotPublic(firm) == null, 1_500);
        Refused(world, new GoPublic(firm.Number, "mine!", Fix.Ratio(25, 100), 0), "capital letters");
        Refused(world, new GoPublic(firm.Number, world.Companies.Companies[0].Settings.Ticker, Fix.Ratio(25, 100), 0), "already uses");
        Refused(world, new GoPublic(firm.Number, "MINE", Fix.Ratio(60, 100), 0), "10% to 49%");
        Company? company = null;
        for (int tries = 0; tries < 6 && company == null; tries++)
        {
            Until(world, () => world.WhyNotPublic(firm) == null, 400);
            Ok(world, new MoveFirmMoney(firm.Number, firm.LastYear(q => q.Sales), true));
            Money spare = world.SpareForLaunch(firm), before = world.GetAccount(world.PlayerCash).Balance, cash = world.Firms.CashOf(firm);
            Ok(world, new GoPublic(firm.Number, "MINE", Fix.Ratio(30, 100), -1));
            Assert.Equal(before + spare, world.GetAccount(world.PlayerCash).Balance);
            Assert.Equal(cash - spare, world.Firms.CashOf(firm));
            Assert.True(spare > Money.Zero, "The money that was put in should be spare.");
            Refused(world, new BidForLaunch(world.LaunchOf(firm)!.Number, 1_000_000_000, world.LaunchOf(firm)!.Low), "");
            Until(world, () => world.LaunchOf(firm) == null, 40);
            company = world.Companies.Find("own_" + firm.Number);
        }
        Assert.NotNull(company);
        Assert.DoesNotContain(world.Firms.Firms, f => f == firm);
        Assert.InRange((double)HeldBy(world, company!) / company!.Shares, 0.699, 0.701);
        Days(world, 5);
        Assert.Equal(world.Player.Value, company.Boss);
        Assert.InRange((double)world.Exchange.Listings[company.Listing].Last / company.Value, 0.6, 1.6);
        SaveAndGoOn(world);
        Until(world, () => company.Statements.Count >= 2, 400);
        Assert.All(company.Statements, q => Assert.Equal(q.Equity, q.Assets - q.Debt));
    }

    // ---- Takeovers -----------------------------------------------------------------------------------------

    [Fact]
    public void An_offer_the_board_backs_buys_the_company_and_puts_the_player_in_charge()
    {
        GameWorld world = NewWorld();
        Company company = TakeOver(world);
        Assert.InRange((double)world.PartOf(world.Player, company).ToDecimal(), 0.5, 0.801);
        Assert.Equal(CompanyState.Listed, company.State);
        Assert.Equal(Money.Zero, world.PlayerBroker!.SetAside);
        Refused(world, new PlaceOrder(company.Settings.Id, TradeSide.Sell, TradeType.Market, 100, 0, false), "cannot trade");
        Days(world, 10);
        Ok(world, new PlaceOrder(company.Settings.Id, TradeSide.Sell, TradeType.Market, 100, 0, true));
        SaveAndGoOn(world);
    }

    [Fact]
    public void An_offer_that_is_too_low_buys_nothing_and_gives_the_money_back()
    {
        for (ulong seed = 3; seed < 9; seed++)
        {
            GameWorld world = NewWorld(seed);
            Company company = Small(world);
            long last = world.Exchange.Listings[company.Listing].Last;
            Money before = world.Broker.FreeCash(world.PlayerBroker!);
            Refused(world, new MakeOffer(company.Settings.Id, last - 100, Fix.Ratio(60, 100)), "at least the last price");
            Refused(world, new MakeOffer(company.Settings.Id, last, Fix.Ratio(50, 100)), "more than 50%");
            Refused(world, new MakeOffer("nobody", last, Fix.Ratio(60, 100)), "cannot be bought");
            Ok(world, new MakeOffer(company.Settings.Id, last, Fix.Ratio(60, 100)));
            Money cost = world.Offers[0].SetAside;
            Refused(world, new PlaceOrder(company.Settings.Id, TradeSide.Buy, TradeType.Market, 1, 0, false), "cannot trade");
            Refused(world, new MakeOffer(company.Settings.Id, last, Fix.Ratio(60, 100)), "must be higher");
            SaveAndGoOn(world);
            long low = long.MaxValue;
            List<string> told = Until(world, () =>
            {
                low = Math.Min(low, world.Companies.WorthAlone(company, world.Today));
                return world.OfferFor(company.Listing) == null;
            }, 60);

            // Bad news in the meantime can make the same offer a good one. Then the owners are right to say yes.
            if (last * 100 > low * 115) continue;
            Assert.Contains(told, m => m.Contains("not enough", StringComparison.Ordinal));
            Assert.Equal(0, HeldBy(world, company));
            Assert.Equal(-1, company.Boss);
            Assert.InRange((before - world.Broker.FreeCash(world.PlayerBroker!)).Cents, 1, (cost * Fix.Ratio(6, 1000)).Cents);
            return;
        }
        Assert.Fail("Bad news came every time.");
    }

    [Fact]
    public void Taking_an_offer_back_costs_only_the_fee()
    {
        GameWorld world = NewWorld();
        Company company = Small(world);
        Refused(world, new WithdrawOffer(company.Settings.Id), "no offer");
        Money before = world.Broker.FreeCash(world.PlayerBroker!);
        Ok(world, new MakeOffer(company.Settings.Id, world.BoardPrice(company), Fix.Ratio(60, 100)));
        Money cost = world.Offers[0].SetAside;
        Ok(world, new WithdrawOffer(company.Settings.Id));
        Assert.Equal(before - cost * GameWorld.OfferFee, world.Broker.FreeCash(world.PlayerBroker!));
        Refused(world, new MakeOffer(company.Settings.Id, world.BoardPrice(company), Fix.Ratio(60, 100)), "only just ended");
    }

    [Fact]
    public void Offers_over_many_games_keep_the_books_right_and_sometimes_meet_a_rival()
    {
        int rivals = 0, lost = 0;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            GameWorld world = NewWorld(seed);
            Company company = Small(world);
            Ok(world, new MakeOffer(company.Settings.Id, Math.Max(world.BoardPrice(company), world.Exchange.Listings[company.Listing].Last), Fix.Ratio(70, 100)));
            bool rival = false;
            Until(world, () => { rival |= world.OfferFor(company.Listing)?.Rival >= 0; return world.OfferFor(company.Listing) == null; }, 60);
            if (rival) rivals++;
            if (!rival) continue;
            Until(world, () => company.State == CompanyState.Bought, 90);
            lost++;
            Assert.Null(world.Companies.Find(company.Settings.Id));
        }
        Assert.InRange(rivals, 1, 7);
        Assert.Equal(rivals, lost);
    }

    // ---- Running a company ---------------------------------------------------------------------------------

    [Fact]
    public void The_usual_plan_changes_nothing_and_layoffs_move_unemployment()
    {
        GameWorld world = NewWorld();
        Company company = TakeOver(world);
        Refused(world, new SetCompanyPlan(world.Companies.Companies.First(c => c != company).Settings.Id, CompanyPlan.Usual(company.Settings), false), "do not run");
        CompanyPlan plan = CompanyPlan.Usual(company.Settings);
        plan.Price = Fix.Ratio(140, 100);
        Refused(world, new SetCompanyPlan(company.Settings.Id, plan, false), "at most 15%");
        plan = CompanyPlan.Usual(company.Settings);
        plan.Staff = Fix.Ratio(80, 100);
        plan.Payout = Fix.One;
        Ok(world, new SetCompanyPlan(company.Settings.Id, plan, false));
        long before = world.Companies.StaffOf(company);
        Fix sold = company.SeenTrend;
        int quarter = world.Today.Quarter;
        Until(world, () => world.Today.Quarter != quarter, 100);
        Days(world, 3);
        Assert.InRange(world.Companies.StaffOf(company) / (double)before / (double)(company.SeenTrend / sold).ToDecimal(), 0.75, 0.86); // A small company's sales may change a lot in a quarter.
        Assert.Equal(Fix.Ratio(80, 100), company.Plan.Staff);
        Days(world, 500);
        Assert.False(company.Automatic); // Nobody takes over from an owner who does nothing.
        Assert.Equal(Fix.Ratio(80, 100), company.Plan.Staff);
    }

    [Fact]
    public void Advice_taken_all_together_never_costs_more_than_half_the_profit()
    {
        GameWorld world = NewWorld();
        int spends = 0;
        foreach (Company company in world.Companies.Companies.Where(c => c.State == CompanyState.Listed))
        {
            for (ulong seed = 1; seed <= 20; seed++)
            {
                CompanySettings s = company.Settings;
                CompanyPlan plan = CompanyPlan.Usual(s);
                for (int i = 0; i < CompanyPlan.Levers; i++) plan[(PlanLever)i] = world.Companies.Advice(company, (PlanLever)i, Fix.Zero, seed, world.Today);
                Assert.Null(plan.Problem(s));
                Fix gain = plan.Price - Fix.One, wages = s.Wages * (plan.Pay * plan.Staff - Fix.One), rest = s.Research * (plan.Research - Fix.One) + s.Selling * (plan.Marketing - Fix.One) + Fix.Ratio(5, 100) * (plan.Expansion - Fix.One);
                Fix cost = wages + rest - gain;
                Assert.True(cost <= Fix.Max(Fix.Zero, s.NormalMargin) * Fix.Ratio(1, 2), $"{s.Id} {seed}: advice costs {cost} of sales, and the company earns {s.NormalMargin}");
                if (cost > Fix.Ratio(1, 100)) spends++;
            }
        }
        Assert.True(spends > 100, "Advisers should still tell many companies to spend on growth");
    }

    [Fact]
    public void Hiring_lowers_unemployment_and_layoffs_raise_it()
    {
        Fix After(long hired)
        {
            GameWorld world = TestPack.NewQuietWorld(9);
            for (int month = 0; month < 3; month++)
            {
                world.Macro.Hire(hired);
                TestPack.Run(world, 30);
            }
            return world.Macro.Unemployment;
        }
        Fix usual = After(0);
        Assert.True(After(400_000) < usual);
        Assert.True(After(-400_000) > usual);
    }

    [Fact]
    public void New_shares_bring_money_and_make_every_part_smaller()
    {
        GameWorld world = NewWorld();
        Company company = TakeOver(world);
        Days(world, 10);
        Refused(world, new IssueShares(company.Settings.Id, Fix.Ratio(30, 100)), "1% to 20%");
        Fix part = world.PartOf(world.Player, company);
        Money cash = world.GetAccount(company.Account).Balance;
        Money raised = Exchange.Cost(world.IssuePrice(company), company.Shares / 10);
        Ok(world, new IssueShares(company.Settings.Id, Fix.Ratio(10, 100)));
        Assert.InRange((world.GetAccount(company.Account).Balance - cash - raised).Cents, -10_000, 10_000);
        Assert.InRange((double)(world.PartOf(world.Player, company) / part).ToDecimal(), 0.909, 0.9095);
        Refused(world, new IssueShares(company.Settings.Id, Fix.Ratio(10, 100)), "again from");
        Until(world, () => company.Statements[^1].Buybacks < Money.Zero, 200);
        Assert.Equal(company.Statements[^1].Equity, company.Statements[^1].Assets - company.Statements[^1].Debt);
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(3, true)]
    public void A_boss_splits_the_shares_and_nobody_gets_richer(int parts, bool merge)
    {
        GameWorld world = NewWorld();
        Company company = TakeOver(world);
        Days(world, 10);
        int listing = company.Listing;
        string id = company.Settings.Id;
        if (!merge && world.Exchange.Listings[listing].Last < 100_000)
        {
            Ok(world, new SplitShares(id, 20, true)); // Too cheap to split.
            Days(world, 91);
        }
        Refused(world, new SplitShares(id, 4, merge), "can become 2, 3, 5");
        Refused(world, new SplitShares(world.Companies.Companies.First(c => c != company).Settings.Id, parts, merge), "do not run");
        long mine = world.Broker.SharesOf(world.PlayerBroker!, listing), price = world.Exchange.Listings[listing].Last, all = company.Shares;
        Money worth = world.Broker.ValueOf(listing, mine);
        Fix part = world.PartOf(world.Player, company);
        Ok(world, new SplitShares(id, parts, merge));
        Assert.Equal(merge ? mine / parts : mine * parts, world.Broker.SharesOf(world.PlayerBroker!, listing));
        Assert.InRange(company.Shares, merge ? all / parts - 100 : all * parts, merge ? all / parts : all * parts);
        Assert.Equal(company.Shares, world.Exchange.CountShares(listing));
        Assert.InRange((double)world.Broker.ValueOf(listing, world.Broker.SharesOf(world.PlayerBroker!, listing)).Cents / worth.Cents, 0.97, 1.03);
        Assert.InRange((double)(world.PartOf(world.Player, company) / part).ToDecimal(), 0.999, 1.001);
        Refused(world, new SplitShares(id, 2, false), "again from");
        Days(world, 3);
        double after = world.Exchange.Listings[listing].Last / (merge ? price * (double)parts : price / (double)parts);
        Assert.InRange(after, 0.85, 1.18); // Three days of usual trading, and no jump because the number of shares changed.
        Assert.Equal(Money.Zero, world.LedgerSum());
        SaveAndGoOn(world);
        Assert.True(world.MaySplitFrom(company) > world.Today);
        Days(world, 90);
        Assert.Equal(world.Today, world.MaySplitFrom(company));
    }

    [Fact]
    public void Every_company_decides_for_itself_when_a_share_is_too_dear()
    {
        GameWorld world = NewWorld();
        List<Company> ordinary = world.Companies.Companies.Where(c => c.Settings.Price < 15_000_000).ToList();
        List<long> from = ordinary.Select(c => world.SplitsFrom(c)).ToList();
        Assert.True(ordinary.All(c => world.SplitsFrom(c) >= c.Settings.Price * 2));
        Assert.InRange(from.Count(price => price <= 15_000_000) / (double)from.Count, 0.70, 0.92);
        Assert.InRange(from.Count(price => price >= 30_000_000) / (double)from.Count, 0.01, 0.12);
        Assert.True(from.Distinct().Count() > 40);
        Assert.Equal(from, ordinary.Select(c => world.SplitsFrom(c)));
    }

    [Fact]
    public void Selling_down_to_half_gives_the_company_back_to_its_board()
    {
        GameWorld world = NewWorld();
        Company company = TakeOver(world);
        Until(world, () => world.Offers.Count == 0, 30);
        List<string> told = Until(world, () =>
        {
            if (world.IsStockMarketOpen && world.PlayerBroker!.Orders.Count == 0) Do(world, new PlaceOrder(company.Settings.Id, TradeSide.Sell, TradeType.Market, Math.Max(1, world.Exchange.Listings[company.Listing].NormalVolume), 0, false));
            return company.Boss < 0;
        }, 900);
        Assert.Contains(told, m => m.Contains("its board runs it again", StringComparison.Ordinal));
        Refused(world, new IssueShares(company.Settings.Id, Fix.Ratio(5, 100)), "do not run");
    }

    // ---- Small companies -----------------------------------------------------------------------------------

    [Fact]
    public void Small_companies_come_and_go_and_the_books_stay_right()
    {
        int failed = 0, bought = 0, joined = 0;
        for (ulong seed = 1; seed <= 4; seed++)
        {
            GameWorld world = TestPack.NewWorld(seed);
            int before = world.Companies.Companies.Count;
            Assert.Equal(250, before);
            for (int year = 0; year < 5; year++)
            {
                TestPack.Run(world, 365);
                CheckBooks(world);
            }
            failed += world.Companies.Gone.Count(c => c.State == CompanyState.Failed);
            bought += world.Companies.Gone.Count(c => c.State == CompanyState.Bought);
            joined += world.Companies.Companies.Count + world.Companies.Gone.Count - before;
            Assert.All(world.Companies.Gone, c => Assert.Equal(0, world.Exchange.CountShares(c.Listing)));
        }
        Assert.True(bought > 0 && joined > 20 && failed + bought < 190, $"{failed} failed, {bought} bought, {joined} joined");
    }
}
