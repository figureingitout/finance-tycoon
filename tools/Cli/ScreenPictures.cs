using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.AdminTools;
using Tycoon.Charts;
using Tycoon.Content;
using Tycoon.Screens;
using Tycoon.Screens.Layout;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>Plays a sensible life for a few years, then writes every screen of the app as a web page.</summary>
    internal static class ScreenPictures
    {
        public static async Task WriteAsync(EraPack pack, GuideBook guide, string repository, string folder, ulong seed, int years, bool onlyEstate, bool onlyBank, bool onlyBanks, bool onlyContracts, bool onlyGoals, bool onlyFamily, bool onlyGroups, bool onlyGrand, bool onlyEvents, bool onlyLessons, bool onlyAlerts, bool onlyStates, bool onlyStocks, bool onlyMoments, bool onlyDesk, bool onlyFirst, bool onlySky, bool onlyYears, bool onlyRivals, bool onlyChoices, bool onlyThings, bool onlyInvestors, bool onlyBeach, bool onlyCasino, bool onlyEtfs, bool onlyAbroad, bool onlyTrade, bool onlyFirmsAbroad, bool large, bool onlyRanches, bool onlyCoins, bool onlyOptions, bool onlyGiants, bool onlyGiving, bool onlyChallenges)
        {
            Directory.CreateDirectory(folder);
            string saves = Path.Combine(Path.GetTempPath(), "tycoon-screens-" + Guid.NewGuid().ToString("N"));
            string shared = Path.Combine(saves, "shared");
            Directory.CreateDirectory(shared);
            try
            {
                var phone = new AlertPictures.PretendPhone();
                var session = new GameSession(pack, new SaveStore(Path.Combine(saves, "saves")), "pictures", () => phone.Now, shared);
                var settings = new DeviceSettings();
                var app = new AppScreens(session, settings, guide, new AppTools { NewSeed = () => seed, Version = "0.47.0", Notes = phone, Widget = phone, SelfTest = () => "", OpenLink = _ => { }, Share = (_, _) => { }, Feedback = onlyGroups ? new FeedbackBox(Path.Combine(saves, "notes.json"), new NoMail(), () => 1_798_200_000_000, "0.47.0", "Pictures") : null, Reports = onlyGroups ? new ReportBook(() => GameDate.Of(2027, 1, 1), "0.47.0") { ForPlayers = true } : null, Extra = onlyBank || onlyBanks || onlyGoals || onlyEvents ? new OwnerScreens(Path.Combine(saves, "copies")) : null });
                var options = new LayoutOptions { Width = 440, Height = 956, Safe = new Edges(59, 0, 34, 0) };
                string art = new Uri(Path.GetFullPath(Path.Combine(repository, "app/Unity/Assets/Resources/Art"))).AbsoluteUri;
                string fonts = new Uri(Path.GetFullPath(Path.Combine(repository, "app/Unity/Assets/Resources/Fonts"))).AbsoluteUri;

                async Task Shoot(string name, LayoutOptions? other = null, string toast = "")
                {
                    LayoutOptions used = other ?? options;
                    // The smallest iPhone with the largest text, for tools/check-reading.js.
                    if (large) used = used.Sideways ? new LayoutOptions { Width = 812, Height = 375, Safe = new Edges(0, 47, 21, 47), TextScale = 2.2f, Bold = true } : new LayoutOptions { Width = 375, Height = Math.Max(812, used.Height), Safe = new Edges(47, 0, 34, 0), TextScale = 2.2f, Bold = true };
                    AppFrame frame = await app.PageAsync();
                    if (frame.Result != null) toast = frame.Result.Words;
                    View view = new PageLayout(used).Screen(frame, toast.Length == 0 ? null : PageButton.Do(toast, toast, () => ""), frame.Result);
                    File.WriteAllText(Path.Combine(folder, name + ".html"), HtmlWriter.Write(view, used, settings.Colors, art, fonts));
                }

                async Task Touch(string name, float finger, LayoutOptions? other = null)
                {
                    HtmlWriter.Finger = finger;
                    await Shoot(name, other);
                    HtmlWriter.Finger = -1;
                }

                if (onlyFirst)
                {
                    await FirstPictures.ShootAsync(app, session, (name, other) => Shoot(name, other));
                    return;
                }

                if (onlyChallenges)
                {
                    await ChallengePictures.ShootAsync(app, session, settings, (name, other) => Shoot(name, other));
                    return;
                }

                // The chart slid to a side, and the page scrolled.
                async Task Slide(string name, float by, float scrolled = 0, LayoutOptions? other = null)
                {
                    AppFrame frame = await app.BuildAsync();
                    ChartSlide? slide = (frame.Sheet ?? frame.Page).Items.Select(item => item is ChartItem chart ? chart.Slide : item is DeskItem desk ? desk.Slide : null).FirstOrDefault(found => found != null);
                    if (slide != null) slide.By = by;
                    HtmlWriter.Scrolled = scrolled;
                    await Shoot(name, other);
                    HtmlWriter.Scrolled = 0;
                    if (slide != null) slide.By = 0;
                }

                await Shoot("start");
                if (onlyGoals) await GoalPictures.ShootStartAsync(app, (name, other) => Shoot(name, other));
                if (onlyStates) await StatePictures.ShootStartAsync(app, (name, other) => Shoot(name, other));
                if (onlyEvents) await EventPictures.ShootStartAsync(app, (name, other) => Shoot(name, other));
                RunRules rules = RunRules.WealthTarget(Money.FromUnits(onlySky || onlyYears || onlyRivals || onlyChoices || onlyThings || onlyInvestors || onlyBeach || onlyCasino || onlyEtfs || onlyGiving || onlyGrand ? 100_000_000_000 : onlyGoals ? 1_000_000 : 10_000_000));
                (rules.Start, rules.PlayerName) = ("graduate", "Alex Reed");
                rules.Aging = onlyFamily || onlyGroups;
                session.Start(seed, rules);
                LocalGameService game = session.Game!;
                await app.BuildAsync();
                app.Show("portfolio");
                await Shoot("new-portfolio");
                if (onlyLessons)
                {
                    await LessonPictures.ShootAsync(app, game, guide, (name, other) => Shoot(name, other));
                    return;
                }
                settings.Tips = settings.Lessons = false;
                if (onlyGroups)
                {
                    while (game.PlayMilliseconds < 21 * 60_000) session.Update(1_000);
                    app.Show("portfolio");
                    await Shoot("reports-question");
                    app.Show("profile");
                    app.Show("report");
                    await Shoot("reports-page");
                }
                if (onlySky)
                {
                    settings.FirstSteps = false;
                    await SkyPictures.ShootAsync(app, session, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyRivals)
                {
                    settings.FirstSteps = false;
                    await RivalPictures.ShootAsync(app, session, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyCasino)
                {
                    settings.FirstSteps = false;
                    await CasinoPictures.ShootAsync(app, session, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyGiving)
                {
                    settings.FirstSteps = false;
                    await GivingPictures.ShootAsync(app, session, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyEtfs)
                {
                    settings.FirstSteps = false;
                    await EtfPictures.ShootAsync(app, session, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyGiants)
                {
                    settings.FirstSteps = false;
                    await GiantPictures.ShootAsync(app, session, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyThings)
                {
                    settings.FirstSteps = false;
                    await ThingPictures.ShootAsync(app, session, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyInvestors)
                {
                    settings.FirstSteps = false;
                    await InvestorPictures.ShootAsync(app, session, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyChoices)
                {
                    settings.FirstSteps = false;
                    await ChoicePictures.ShootAsync(app, session, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyBeach)
                {
                    settings.FirstSteps = false;
                    await BeachPictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyRanches)
                {
                    settings.FirstSteps = false;
                    await RanchPictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyEstate)
                {
                    await EstatePictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyDesk)
                {
                    await DeskPictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                await PlayAsync(game, years);
                if (onlyGoals)
                {
                    await GoalPictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyYears)
                {
                    await SkyPictures.ShootYearsAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyAlerts)
                {
                    await AlertPictures.ShootAsync(app, game, settings, phone, folder, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyStocks)
                {
                    await StockPictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyCoins)
                {
                    await CoinPictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyOptions)
                {
                    await OptionPictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyFamily)
                {
                    await FamilyPictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyGroups)
                {
                    await GroupPictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyEvents)
                {
                    await EventPictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyStates)
                {
                    await StatePictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyTrade)
                {
                    await TradePictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyFirmsAbroad)
                {
                    await FirmsAbroadPictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyAbroad)
                {
                    await AbroadPictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyMoments)
                {
                    await MomentPictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyGrand)
                {
                    await GrandPictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyContracts)
                {
                    await ContractPictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyBanks)
                {
                    await OwnBankPictures.ShootAsync(app, game, (name, other) => Shoot(name, other));
                    return;
                }
                if (onlyBank)
                {
                    await BankPictures.ShootAsync(app, game, name => Shoot(name));
                    return;
                }

                foreach (string path in new[] { "market", "economy", "portfolio", "portfolio worth", "portfolio coming", "portfolio orders", "portfolio money", "portfolio journal", "property", "companies", "news", "profile", "profile work", "profile study", "profile living", "profile debts", "profile credit", "profile credit borrow", "profile credit bankruptcy", "profile taxes", "profile settings", "profile help" })
                {
                    string place = path[(path.LastIndexOf(' ') + 1)..];
                    foreach (string step in path.Split(' ')) app.Show(step);
                    await Shoot(place);
                    if (place is "economy" or "portfolio" or "worth" or "market") await Touch(place + "-touched", 0.4f);
                }
                app.Show("profile");
                app.Show("borrow");
                CreditView credit = await game.GetCreditAsync();
                foreach ((string place, string name) in new[] { ("loan:personal_loan", "loan"), ("newcard:preferred_card", "newcard"), ("card:" + credit.Accounts.Find(account => account.IsCard && !account.IsClosed)!.Number, "card") })
                {
                    app.Show(place);
                    await Shoot(name);
                }
                app.Show("market");
                foreach (string kind in new[] { "Bonds", "Funds" })
                {
                    await (await app.BuildAsync()).Page.AllButtons().First(button => button.Label == kind).Run();
                    await Shoot("market-" + kind.ToLowerInvariant());
                }
                foreach ((string id, string name) in new[] { ("growth_20_triple", "fund-daily"), ("peach_bond", "bond"), ("big_30_fund", "fund") })
                {
                    app.Show("company:" + id);
                    await Shoot(name);
                }
                app.ShowSheet("order:peach_bond:buy");
                await Shoot("order-bond");
                app.ShowSheet("free");
                await Shoot("free");
                await (await app.BuildAsync()).Sheet!.Help!.Run();
                app.Show("market");
                await (await app.BuildAsync()).Page.AllButtons().First(button => button.Label == "Goods").Run();
                await Shoot("market-goods");
                foreach (string choice in new[] { "Companies", "More", "Chart signs" }) await (await app.BuildAsync()).Page.Items.OfType<ChipsItem>().SelectMany(chips => chips.Choices).First(button => button.Label == choice).Run();
                await Shoot("market-signs");
                app.Show("good:framing_lumber");
                await Shoot("good");
                await Touch("good-touched", 0.02f);
                app.Show("freight");
                await Shoot("freight");
                RouteView route = (await game.GetFreightAsync()).Routes.OrderByDescending(item => item.Blocked).First();
                app.Show("route:" + route.Id);
                await Shoot("route");
                app.Show("keep:copper_wire");
                await (await app.BuildAsync()).Page.AllButtons().First(button => button.Label == "$10,000").Run();
                await Shoot("keep");
                app.Show("kept:framing_lumber:south");
                await Shoot("kept");
                await (await app.BuildAsync()).Page.AllButtons().First(button => button.Label == "Send to another region").Run();
                await Shoot("kept-send");
                app.Show("companies");
                app.Show("firms");
                await Shoot("firms");
                FirmsView firms = await game.GetFirmsAsync();
                app.Show("firm:" + firms.ForSale.OrderByDescending(firm => firm.Asking).First().Number);
                await Shoot("firm-for-sale");
                FirmQuote? carrier = firms.ForSale.Find(firm => game.GetFirmAsync(firm.Number).AsTask().Result!.Carries.Length > 0);
                if (carrier != null)
                {
                    app.Show("firm:" + carrier.Number);
                    await Shoot("firm-carrier");
                }
                int mine = firms.Mine[0].Number;
                foreach (string page in new[] { "firm", "firmplan", "firmboss", "firmmoney", "firmgoods", "firmsites", "firmsell" })
                {
                    app.Show(page + ":" + mine);
                    await Shoot(page);
                }
                app.Show("firmorder:" + mine + ":" + (await game.GetFirmAsync(mine))!.Materials.First(item => item.CanOrder).Good);
                await Shoot("firmorder");
                FirmReport books = (await game.GetFirmAsync(mine))!.Reports[0];
                app.ShowSheet("firmbooks:" + mine + ":" + books.Year + "-" + books.Quarter);
                await Shoot("firmbooks");
                await (await app.BuildAsync()).Sheet!.Help!.Run();
                IReadOnlyList<QuoteView> quotes = (await game.GetMarketAsync()).Quotes;
                string own = (await game.GetPortfolioAsync()).Positions.Where(p => p.Quote.Kind == AssetKind.Share).OrderByDescending(p => p.Value).First().Quote.Id;
                string wild = quotes.OrderByDescending(q => q.IsHot).ThenByDescending(q => q.IsWild).First().Id;
                app.Show("market");
                app.Show("company:" + own);
                await Shoot("company");
                await Touch("company-touched", 0.62f);
                await Slide("company-slid", 0.5f);
                await Slide("company-scrolled", 0.5f, 180);
                const string Message = "Bought 12 shares at $184.20. The order is done, and the money has left your brokerage account.";
                await Shoot("company-message", null, Message);
                app.Show("company:" + wild);
                await Shoot("company-wild");
                app.Show("chart:" + own);
                await Shoot("chart");
                await Touch("chart-touched", 0.3f);
                await Slide("chart-slid", 0.5f);
                await Slide("chart-slid-back", -1f);
                await Shoot("chart-sideways", new LayoutOptions { Width = 956, Height = 440, Safe = new Edges(0, 59, 21, 59) });
                await Touch("chart-sideways-touched", 0.5f, new LayoutOptions { Width = 956, Height = 440, Safe = new Edges(0, 59, 21, 59) });
                async Task Range(string label) => await (await app.BuildAsync()).Page.Items.OfType<ChipsItem>().First().Choices.First(chip => chip.Label == label).Run();
                await Range("10D");
                await Shoot("chart-ten-days");
                await Shoot("chart-ten-days-sideways", new LayoutOptions { Width = 956, Height = 440, Safe = new Edges(0, 59, 21, 59) });
                await Range("3M");
                await Shoot("chart-quarter");
                await Shoot("chart-quarter-sideways", new LayoutOptions { Width = 956, Height = 440, Safe = new Edges(0, 59, 21, 59) });
                app.ShowSheet("tools:" + own);
                await Shoot("tools");
                await Shoot("tools-whole", new LayoutOptions { Width = 440, Height = 1900, Safe = new Edges(59, 0, 34, 0) });
                await (await app.BuildAsync()).Sheet!.Help!.Run();
                app.Show("desk:" + own);
                await Shoot("desk");
                await Shoot("desk-sideways", new LayoutOptions { Width = 956, Height = 440, Safe = new Edges(0, 59, 21, 59) });
                await Shoot("desk-small", new LayoutOptions { Width = 375, Height = 667, Safe = new Edges(20, 0, 0, 0) });
                await Shoot("desk-large-text", new LayoutOptions { Width = 440, Height = 956, TextScale = 1.6f, Safe = new Edges(59, 0, 34, 0) });
                await Shoot("desk-small-sideways", new LayoutOptions { Width = 844, Height = 390, Safe = new Edges(0, 47, 21, 47) });
                app.ShowSheet("yourlist:" + own);
                await Shoot("desk-list");
                app.Show("chart:" + own);
                await Range("All");
                await Shoot("chart-all");
                await Shoot("chart-all-sideways", new LayoutOptions { Width = 956, Height = 440, Safe = new Edges(0, 59, 21, 59) });
                app.Show("company:" + own);
                await Shoot("company-all");
                await Range("1Y");
                app.Show("sheet:" + own);
                await Shoot("sheet");
                await Shoot("sheet-whole", new LayoutOptions { Width = 440, Height = 1900, Safe = new Edges(59, 0, 34, 0) });
                await Shoot("sheet-large-text", new LayoutOptions { Width = 440, Height = 956, TextScale = 2, Safe = new Edges(59, 0, 34, 0) });
                await Range("Years");
                await Shoot("sheet-years");
                await Range("Quarters");
                app.Show("firmsheet:" + mine);
                await Shoot("firmsheet");

                app.Show("company:" + own);
                async Task Sheet(string sheet, string name)
                {
                    app.ShowSheet(sheet);
                    await Shoot(name);
                    await (await app.BuildAsync()).Sheet!.Help!.Run();
                }
                await Sheet("order:" + own + ":buy", "order");
                await Sheet("term:dividend", "term");
                StoryView? told = (await game.GetStoriesAsync()).FirstOrDefault(story => !story.IsOver && story.Lines.Count >= 3);
                if (told != null)
                {
                    app.Show("company:" + told.Quote.Id);
                    await Shoot("story-whole", new LayoutOptions { Width = 440, Height = 2200, Safe = new Edges(59, 0, 34, 0) });
                    await Sheet("term:story", "story-term");
                    app.Show("company:" + own);
                }
                app.ShowSheet("order:" + own + ":buy");
                await (await app.BuildAsync()).Sheet!.Items.OfType<ToggleItem>().First(item => item.Title == "Get out by itself").Tap.Run();
                foreach (string label in new[] { "10% below", "2 to 1" }) await (await app.BuildAsync()).Sheet!.Items.OfType<ChipsItem>().SelectMany(item => item.Choices).First(chip => chip.Label == label).Run();
                await Shoot("order-exits", new LayoutOptions { Width = 440, Height = 1400, Safe = new Edges(59, 0, 34, 0) });
                await (await app.BuildAsync()).Sheet!.Items.OfType<ToggleItem>().First(item => item.Title == "Get out by itself").Tap.Run();
                await Shoot("order-message", null, Message);
                await Shoot("order-message-large-text", new LayoutOptions { Width = 375, Height = 812, TextScale = 1.9f, Safe = new Edges(50, 0, 34, 0) }, Message);
                await (await app.BuildAsync()).Sheet!.Help!.Run();
                await Sheet("explain:company", "explain");
                Statement results = (await game.GetCompanyAsync(own))!.Statements[0];
                await Sheet("statement:" + own + ":" + results.Year + "-" + results.Quarter, "statement");
                await Sheet("book:" + own, "book");
                await Sheet("statistics", "statistics");
                await Sheet("privacy", "privacy");
                JournalEntry? reviewed = (await game.GetJournalAsync()).Entries.Find(entry => entry.HasResult);
                if (reviewed != null) await Sheet("trade:" + reviewed.Id, "trade");

                app.Show("portfolio");
                await Shoot("portfolio-large-text", new LayoutOptions { Width = 375, Height = 812, TextScale = 1.9f, Safe = new Edges(50, 0, 34, 0) });
                await Shoot("portfolio-small-phone", new LayoutOptions { Width = 375, Height = 812, Safe = new Edges(50, 0, 34, 0) });
                session.Away = game.SkipToNextQuarter();
                await Shoot("away");
                session.Away = null;
                settings.Colors = ColorChoice.GreenRed;
                app.Show("market");
                await Shoot("market-green-red");
                settings.Colors = default;
                await DealsAsync(app, game, shared, (path, name) => { app.Show(path); return Shoot(name); });
            }
            finally
            {
                Directory.Delete(saves, true);
            }
            Console.WriteLine("Screens saved to " + folder);
        }

        /// <summary>A billionaire's year: starts a business, takes over a small company, bids for new shares, and takes a business public.</summary>
        private static async Task DealsAsync(AppScreens app, LocalGameService game, string shared, Func<string, string, Task> show)
        {
            GameWorld world = game.World;
            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(9_000_000_000)));
            await Must(game, new MoveBrokerageCash(Money.FromUnits(6_000_000_000), true));
            app.Show("companies");
            await show("founding", "founding");
            FirmKind kind = world.Firms.Settings.Kinds.OrderBy(k => k.SiteCost.Cents).First();
            await show("founding:" + kind.Id, "founding-kind");
            await Must(game, new FoundFirm(kind.Id, "north", "Reed & Co", Money.FromUnits(400_000), 0));
            await show("firm:" + world.Firms.Firms[world.Firms.Firms.Count - 1].Number, "firm-new");

            Company target = world.Companies.Companies.Where(c => c.State == CompanyState.Listed && world.Companies.IsSmall(c)).OrderByDescending(c => c.Value * (decimal)c.Shares).First();
            string id = target.Settings.Id;
            app.Show("market");
            await show("company:" + id, "company-small");
            await show("offer:" + id, "offer");
            await Must(game, new MakeOffer(id, Math.Max(world.BoardPrice(target), world.Exchange.Listings[target.Listing].Last), Fix.Ratio(80, 100)));
            await show("offer:" + id, "offer-open");
            while (world.OfferFor(target.Listing) is { } offer)
            {
                if (offer.Rival >= 0) await Must(game, new MakeOffer(id, Exchange.RoundPrice(offer.RivalPrice * 106 / 100), Fix.Ratio(80, 100)));
                Hours(game, 24);
            }
            Hours(game, 60);
            await show("company:" + id, "company-mine");
            await show("boss:" + id, "boss");

            File.WriteAllText(Path.Combine(shared, "my companies.csv"), LaunchPack.Example);
            while (world.Launches.Count == 0) Hours(game, 24);
            app.Show("market");
            await show("market", "market-launch");
            await show("launches", "launches");
            while ((await game.GetStoriesAsync()).Count(story => !story.IsOver) < 6 || !(await game.GetStoriesAsync()).Any(story => !story.IsOver && story.Lines.Count >= 3)) Hours(game, 24);
            await show("stories", "stories");
            StoryView newest = (await game.GetStoriesAsync()).First(story => !story.IsOver && story.Lines.Count >= 3);
            await show("company:" + newest.Quote.Id, "story-company");
            await show("launchpack:my companies.csv", "launchpack");
            Launch launch = world.Launches[0];
            await show("launch:" + launch.Number, "launch");
            await Must(game, new BidForLaunch(launch.Number, 500, launch.High));
            await show("launch:" + launch.Number, "launch-bid");
            while (world.Launches.Contains(launch)) Hours(game, 24);
            await show("portfolio", "portfolio-rich");

            await show("gopublic:" + (await game.GetFirmsAsync()).Mine[0].Number, "gopublic-early");
            Firm large = world.Firms.Firms.Where(firm => firm.IsForSale && !firm.IsAbroad && firm.LastYear(q => q.Profit) > Money.Zero).OrderByDescending(firm => firm.Asking).First();
            int mine = large.Number;
            await Must(game, new BuyFirm(mine, large.Asking));
            await Must(game, new SetFirmBoss(mine, 3, 0));
            await Must(game, new MoveFirmMoney(mine, large.LastYear(q => q.Sales), true));
            for (int day = 0; day < 1_000 && world.WhyNotPublic(world.Firms.Firms.First(firm => firm.Number == mine)) != null; day++) Hours(game, 24);
            await show("gopublic:" + mine, "gopublic");
            await show("companies", "companies-rich");
        }

        private static async Task Must(LocalGameService game, Command command)
        {
            CommandResult result = await game.SubmitAsync(command);
            if (!result.Accepted) throw new InvalidOperationException(command.Kind + ": " + result.Message);
        }

        /// <summary>An inheritance pays for a business that uses materials, with one long price deal.</summary>
        private static async Task BuyFirmAsync(LocalGameService game)
        {
            GameWorld world = game.World;
            foreach (FirmQuote offer in (await game.GetFirmsAsync()).ForSale.Where(firm => !firm.IsAbroad).OrderBy(firm => firm.Profit * Fix.FromInt(5) < firm.Asking).ThenBy(firm => firm.Asking))
            {
                // The smallest ones only pay while their owner works in them, and this one has a job.
                if (offer.Asking < Money.FromUnits(100_000) || (await game.GetFirmAsync(offer.Number))!.Materials.Count < 2) continue;
                world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, offer.Asking + Money.FromUnits(40_000)));
                if (!(await game.SubmitAsync(new BuyFirm(offer.Number, offer.Asking))).Accepted) continue;
                await game.SubmitAsync(new MoveFirmMoney(offer.Number, Money.FromUnits(40_000), true));
                FirmView firm = (await game.GetFirmAsync(offer.Number))!;
                await game.SubmitAsync(new SetFirmPlan(offer.Number, firm.NextPlan, true));
                await game.SubmitAsync(new SignContract(offer.Number, firm.Materials[0].Good, 24, Fix.Ratio(1, 2)));
                return;
            }
            throw new InvalidOperationException("No business to buy. Try another seed.");
        }

        /// <summary>Lumber in store, some of it on the way, and materials for the business from another region.</summary>
        private static async Task KeepGoodsAsync(LocalGameService game)
        {
            GameWorld world = game.World;
            world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(60_000)));
            await game.SubmitAsync(new BuyGoods("framing_lumber", "south", 60_000));
            await game.SubmitAsync(new BuyGoods("coffee", "east", 4_000));
            await game.SubmitAsync(new SendGoods("framing_lumber", "south", "west", "rail", 20_000));
            FirmView firm = (await game.GetFirmAsync((await game.GetFirmsAsync()).Mine[0].Number))!;
            string good = firm.Materials.First(item => item.CanOrder).Good;
            await game.SubmitAsync(new MoveFirmMoney(firm.Quote.Number, Money.FromUnits(20_000), true));
            FirmOrderView order = (await game.GetFirmOrderAsync(firm.Quote.Number, good, 30))!;
            OrderOffer offer = order.Offers.First(item => item.Days > 4);
            await game.SubmitAsync(new OrderMaterials(firm.Quote.Number, good, offer.FromId, offer.WayId, 30));
            Hours(game, 60);
        }

        private static void Hours(LocalGameService game, int hours)
        {
            game.Pass(hours);
        }

        /// <summary>Works, saves, and buys a few shares each month with reasons, like someone who is learning.</summary>
        private static async Task PlayAsync(LocalGameService game, int years)
        {
            var random = new Random(7);
            TradeReason[] reasons = { TradeReason.LooksCheap, TradeReason.Growing, TradeReason.LongTerm };
            for (int month = 0; month < years * 12; month++)
            {
                Hours(game, 30 * 24);
                JobView? better = (await game.GetJobsAsync()).Where(job => job.Status == JobStatus.Open && job.Chance > Fix.Ratio(15, 100)).OrderByDescending(job => job.YearlyPay).FirstOrDefault();
                LifeView life = await game.GetLifeAsync();
                if (better != null && better.YearlyPay > life.YearlyPay) await game.SubmitAsync(new ApplyForJob(better.Id));
                CardOfferView card = (await game.GetCreditAsync()).Cards.Find(offer => !offer.Secured && offer.Refusal.Length == 0) ?? (await game.GetCreditAsync()).Cards[0];
                if (month < 24 && card.Refusal.Length == 0) await game.SubmitAsync(new OpenCard(card.Id, card.Secured ? Money.FromUnits(500) : Money.Zero));
                if (month == years * 12 - 14) await game.SubmitAsync(new TakeLoan("personal_loan", Money.FromUnits(6_000), 24));
                if (!life.HasBrokerage)
                {
                    if (life.Cash > life.BrokerageMinimum * Fix.FromInt(2)) await game.SubmitAsync(new OpenBrokerage(life.BrokerageMinimum));
                    continue;
                }
                if (month == years * 12 - 20) await BuyFirmAsync(game);
                if (life.Cash > Money.FromUnits(6_000)) await game.SubmitAsync(new MoveBrokerageCash(life.Cash - Money.FromUnits(5_000), true));
                while ((await game.GetClockAsync()).Session != MarketSession.Main) Hours(game, 1);

                PortfolioView mine = await game.GetPortfolioAsync();
                AssetKind kind = month % 4 == 1 ? AssetKind.Fund : month % 4 == 3 ? AssetKind.Bond : AssetKind.Share;
                List<QuoteView> quotes = (await game.GetMarketAsync()).Quotes.FindAll(quote => quote.Kind == kind && quote.Multiple == 1);
                if (month % 5 == 4 && mine.Positions.Count > 3)
                {
                    PositionView sold = mine.Positions[random.Next(mine.Positions.Count)];
                    await game.SubmitAsync(new PlaceOrder(sold.Quote.Id, TradeSide.Sell, TradeType.Market, sold.Shares, 0, false));
                    await game.NoteNewestOrderAsync(TradeReason.TakeProfit, "");
                }
                else
                {
                    QuoteView pick = quotes[random.Next(quotes.Count)];
                    long shares = mine.FreeCash.Cents * 94 / Math.Max(1, pick.Price);
                    if (shares > 0)
                    {
                        await game.SubmitAsync(new PlaceOrder(pick.Id, TradeSide.Buy, TradeType.Market, shares, 0, false));
                        await game.NoteNewestOrderAsync(reasons[random.Next(reasons.Length)], "");
                    }
                }
                Hours(game, 2);
            }
            await KeepGoodsAsync(game);
            QuoteView waiting = (await game.GetMarketAsync()).Quotes.Where(quote => quote.Kind == AssetKind.Share).OrderBy(quote => quote.Price).First();
            await game.SubmitAsync(new PlaceOrder(waiting.Id, TradeSide.Buy, TradeType.Limit, 1, Exchange.RoundPrice(waiting.Price * 8 / 10), true));
        }
    }
}
