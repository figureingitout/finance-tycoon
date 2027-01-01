using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Starting a business, bidding for new shares, going public, and buying and running a listed company.</summary>
    internal sealed class DealScreens
    {
        private const int ProblemsShown = 12;
        private readonly ScreenKit _kit;

        // What is being typed or planned, and for which screen.
        private string _about = "";
        private string _name = "", _ticker = "", _amount = "", _shares = "", _price = "";
        private string _region = "", _city = "";
        private int _hours, _asking;
        private Fix _part;
        private (int Parts, bool Merge) _split = (2, false);

        /// <summary>The business that pays, or 0 for the player.</summary>
        private int _payer;
        private CompanyPlan _plan;

        public DealScreens(ScreenKit kit) { _kit = kit; }

        public void Reset() => _about = "";

        private bool IsNew(string about)
        {
            if (_about == about) return false;
            _about = about;
            return true;
        }

        private static string Range(LaunchView launch) => Words.Price(launch.Low) + " to " + Words.Price(launch.High);

        // ---- New shares -------------------------------------------------------------------------------------

        public async Task AddLaunchesAsync(Page page)
        {
            page.Title = "New on the market";
            LaunchesView launches = await _kit.Game.GetLaunchesAsync();
            page.Text("about", "These companies sell shares for the first time. You place your order before trading starts, and everyone who gets shares pays the same launch price.");
            page.Actions("more", _kit.Sheet("How launches work", "How share launches work", "term:share_launch", ButtonStyle.Quiet));
            page.Heading("Taking orders now");
            foreach (LaunchView launch in launches.Open) AddLaunchRow(page, _kit, "launch " + launch.Number, launch);
            if (launches.Open.Count == 0) page.Text("none", "No company takes orders right now. A few come every year, more of them in good times.");
            if (launches.Coming.Count > 0) page.Heading("Coming later");
            for (int i = 0; i < Math.Min(6, launches.Coming.Count); i++)
            {
                ComingLaunchView coming = launches.Coming[i];
                page.Row("coming " + i, coming.Name, coming.Business + "\nOrders from " + coming.Opens.Words, Words.Short(coming.Worth), _kit.Go("Open", "Open " + coming.Name, "soon:" + coming.Name));
            }
            if (launches.Coming.Count > 6) page.Text("coming-more", "And " + (launches.Coming.Count - 6) + " more after those.");

            page.Heading("Add your own companies");
            IReadOnlyList<string> packs = _kit.Session.Packs();
            foreach (string file in packs) page.Row("pack " + file, file, "Look inside before you add it", "", _kit.Go("Open", "Look inside " + file, "launchpack:" + file));
            page.Text("packs", (packs.Count == 0 ? "" : "More: ") + "Put a list of companies, as a .csv or .json file, in this game's folder in the Files app, under On My iPhone.");
            page.Actions("sample", PageButton.Do("Save an example file", "Save an example list of companies to the Files app", () => _kit.Session.SaveText("example companies.csv", LaunchPack.Example), ButtonStyle.Quiet));
            page.Text("note", Words.Disclaimer);
        }

        /// <summary>A company that takes orders for its first shares. Tapping it leads to the order.</summary>
        public static void AddLaunchRow(Page page, ScreenKit kit, string key, LaunchView launch) => page.Add(key, new RowItem
        {
            Title = launch.Name, Detail = launch.Business + "\nOrders until " + launch.Closes.Words, Value = Range(launch), Note = launch.Mine ? "Yours" : launch.MyShares > 0 ? "You ordered " + Words.Number(launch.MyShares) : "Order now", NoteTone = Tone.Accent,
            Tap = kit.Go("Open", "Open the launch of " + launch.Name, "launch:" + launch.Number),
        });

        /// <summary>A company that will come to the market but takes no orders yet.</summary>
        public async Task AddSoonAsync(Page page, string name)
        {
            LaunchesView launches = await _kit.Game.GetLaunchesAsync();
            page.Title = name;
            LaunchView? open = launches.Open.Find(item => item.Name == name);
            ComingLaunchView? coming = launches.Coming.Find(item => item.Name == name);
            if (open != null)
            {
                page.Text("open", "It takes orders for its first shares now.", Tone.Normal);
                page.Actions("order", _kit.Go("Place order", "Order shares of " + name, "launch:" + open.Number, ButtonStyle.Main));
                return;
            }
            if (coming == null)
            {
                page.Text("gone", "This company is not waiting to come to the market any more. If the launch worked, you find it on the market.");
                page.Actions("others", _kit.Go("See others", "See other new companies", "launches"));
                return;
            }
            page.Subtitle = coming.Business;
            page.Add("worth", new HeroItem { Label = "Could be worth", Value = Words.Short(coming.Worth), Note = "Not on the market yet", Picture = _kit.Look.Building("", coming.Sector) });
            page.Add("dates", new FiguresItem().Add("Orders from", coming.Opens.Words, _kit.Term("share_launch")).Add("Trading from about", coming.Date.Words));
            page.Text("wait", "On the day orders open, it sets a price range. From then on you can place your order here, on the Market tab and from the news.", Tone.Normal);
            page.Actions("more", _kit.Sheet("How launches work", "How share launches work", "term:share_launch", ButtonStyle.Quiet));
        }

        public async Task AddLaunchAsync(Page page, string number)
        {
            LaunchesView launches = await _kit.Game.GetLaunchesAsync();
            LaunchView? launch = launches.Open.Find(item => item.Number.ToString(CultureInfo.InvariantCulture) == number);
            if (launch == null)
            {
                page.Title = "Share launch";
                page.Text("gone", "This company takes no more orders. If the launch worked, you find it on the market.");
                page.Actions("others", _kit.Go("See others", "See other new companies", "launches"));
                return;
            }
            page.Title = launch.Name;
            page.Subtitle = launch.Ticker + " \u00B7 " + launch.Business;
            page.Add("price", new HeroItem { Label = "Launch price", Value = Range(launch), Note = "Orders until the close of " + launch.Closes.Words, Picture = _kit.Look.Building("", launch.Sector) });
            page.Add("figures", new FiguresItem()
                .Add("Company worth", Words.Short(launch.WorthLow) + " to " + Words.Short(launch.WorthHigh), _kit.Term("company_worth")).Add("Part that is sold", Words.Percent(launch.Sold, "0"), _kit.Term("share_launch"))
                .Add("Yearly sales", Words.Short(launch.Sales), _kit.Term("sales")).Add(launch.Profit < Money.Zero ? "Yearly loss" : "Yearly profit", Words.Short(Words.Size(launch.Profit)), _kit.Term("profit"))
                .Add("Cash", Words.Short(launch.Cash)).Add("Debt", Words.Short(launch.Debt))
                .Add("Orders so far", BidWords(launch.Bids), _kit.Term("bids_so_far")).Add("Shares on offer", Words.Number(launch.Offered)));
            if (launch.Waits) page.Text("waits", "It may only start to trade once the Central Bank says yes. Until then it keeps taking orders.", Tone.Warning);
            page.Text("bids-mean", "Large investors order in the last days, so this number starts low. It is the bank's guess.");
            if (launch.Mine)
            {
                page.Text("mine", "This is your own business. The price is set after the last day for orders. If too few people want the shares, it stays private.", Tone.Normal);
                return;
            }
            if (!launches.HasAccount)
            {
                await OrderScreens.AddAccountAsync(page, _kit, true);
                return;
            }
            page.Heading("Your order");
            if (launch.MyShares > 0) page.Row("mine", Words.Units(launch.MyShares, AssetKind.Share) + " at up to " + Words.Price(launch.MyLimit), "Set aside until " + launch.Closes.Words, Words.Money(launch.MySetAside), _kit.Act("Take back", "Take back your order", new BidForLaunch(launch.Number, 0, 0)));
            if (IsNew("launch:" + number))
            {
                _shares = "";
                _price = Words.Typed(launch.MyLimit > 0 ? launch.MyLimit : launch.High);
            }
            page.Add("shares", new FieldItem { Label = "How many shares", Value = _shares, Hint = "0", Numeric = true, MostLetters = 15, Typed = text => _shares = text, Refreshes = true });
            page.Add("limit", new FieldItem { Label = "Your highest price", Value = _price, Hint = Words.Typed(launch.High), Numeric = true, MostLetters = 12, Typed = text => _price = text, Refreshes = true });
            var limits = page.Add("limits", new ChipsItem());
            foreach ((string label, long price) in new[] { ("Lowest", launch.Low), ("Highest", launch.High), ("A little above", launch.MostPrice) })
            {
                string typed = Words.Typed(price);
                PageButton chip = PageButton.Do(label, label + ", " + Words.Price(price), () => { _price = typed; return ""; });
                chip.Selected = _price == typed;
                limits.Choices.Add(chip);
            }
            bool good = Words.TryCount(_shares, out long shares) & Words.TryPrice(_price, out long limit);
            Money free = launches.FreeCash + launch.MySetAside;
            page.Add("cost", new FiguresItem().Add("Costs at most", good && shares <= Exchange.MostShares ? Words.Money(Exchange.Cost(limit, shares)) : "-").Add("Cash at your broker", Words.Money(free), _kit.Term("brokerage")));
            GroupScreens.AddTopUp(page, _kit, good && shares <= Exchange.MostShares ? Exchange.Cost(limit, shares) : Money.Zero, free, (await _kit.Game.GetPlayerAsync()).Cash);
            page.Text("rules", "The money is set aside until the price is set. If more shares are wanted than there are, small orders are filled first and large ones only in part. Borrowed money does not count here.");
            page.Text("note", Words.Disclaimer);
            page.Footer.Add(new PageButton(launch.MyShares > 0 ? "Change the order" : "Place order", "Order shares of " + launch.Name, async () =>
            {
                if (!good) return "Enter a whole number of shares and a price such as 18.50.";
                Money cost = shares <= Exchange.MostShares ? Exchange.Cost(limit, shares) : Money.Zero;
                PortfolioView mine = await _kit.Game.GetPortfolioAsync();
                var bid = new BidForLaunch(launch.Number, shares, limit);
                return cost > Money.FromUnits(1_000) && cost > (mine.BankCash + mine.Equity) * Fix.Ratio(1, 2) ? await _kit.AskAsync("large_order", async () => (await _kit.SubmitAsync(bid)).Message) : (await _kit.SubmitAsync(bid)).Message;
            }, ButtonStyle.Main));
        }

        private static string BidWords(Fix bids) => bids < Fix.Ratio(1, 10) ? "Hardly any" : bids.ToDecimal().ToString("0.0", CultureInfo.InvariantCulture) + " for each share";

        /// <summary>What a file from the player contains, before anything is added.</summary>
        public void AddPack(Page page, string file)
        {
            page.Title = file;
            var problems = new List<PackProblem>();
            LaunchPack? pack = _kit.Session.ReadPack(file, problems);
            if (pack == null)
            {
                page.Add("bad", new CardItem { Kind = CardKind.Alert, Title = "This file cannot be used yet", Detail = "Change these lines, then open it again. Nothing was added." });
                for (int i = 0; i < Math.Min(ProblemsShown, problems.Count); i++) page.Text("problem " + i, problems[i].ToString(), Tone.Normal);
                if (problems.Count > ProblemsShown) page.Text("more", "And " + (problems.Count - ProblemsShown) + " more.");
                return;
            }
            page.Subtitle = pack.Name;
            page.Text("about", "Nothing is wrong with it. These companies would join the stock market in this run only. Those whose day has passed come one after the other, a month apart.", Tone.Normal);
            for (int i = 0; i < pack.Entries.Count; i++)
            {
                LaunchEntry entry = pack.Entries[i];
                page.Add("entry " + i, new RowItem
                {
                    Title = entry.Name + " (" + entry.Ticker + ")", Detail = Words.SectorName(entry.Sector) + " \u00B7 " + entry.Business + "\n" + entry.Date.Words, Value = Words.Short(entry.Valuation),
                    Note = Words.Short(entry.Revenue) + " sales, " + Words.Percent(entry.NetMargin, "0.#") + " margin", NoteTone = Tone.Quiet,
                });
            }
            page.Text("names", "Use made-up names. You are responsible for what is in your own file.");
            page.Footer.Add(new PageButton("Add to this run", "Add these companies to this run", async () =>
            {
                CommandResult result = await _kit.SubmitAsync(new AddLaunches(pack.Name, pack.Entries));
                if (result.Accepted) _kit.Nav.Go("launches");
                return result.Message;
            }, ButtonStyle.Main));
        }

        // ---- Starting a business ----------------------------------------------------------------------------

        /// <param name="about">Nothing for the list, a kind, a country such as "JPN", or both as "JPN:bakery".</param>
        public Task AddFoundingAsync(Page page, string about)
        {
            string[] parts = about.Split(':');
            bool isAbroad = parts[0].Length == 3 && char.IsUpper(parts[0][0]);
            string country = isAbroad ? parts[0] : "", kind = isAbroad ? parts.Length > 1 ? parts[1] : "" : parts[0];
            return kind.Length == 0 ? AddStartsAsync(page, country) : AddStartAsync(page, country, kind);
        }

        private async Task AddStartsAsync(Page page, string country)
        {
            StartFirmView starts = await _kit.Game.GetStartsAsync(country);
            page.Title = starts.Nation == null ? "Start a business" : "Start in " + starts.Nation.Called;
            if (country.Length > 0 && starts.Nation == null)
            {
                page.Text("gone", "You cannot start a business there.");
                return;
            }
            if (starts.Nation != null) page.Text("about", "Papers, a local lawyer and a longer wait make a start here dearer than at home, and a manager from here runs it from the first day. Costs and sales are in dollars at today's exchange rate. You have " + Words.Money(starts.Cash) + " in the bank.");
            else page.Text("about", "You choose what it does, where and what it is called. You pay for the first place of work and need some money until customers know you. You have " + Words.Money(starts.Cash) + " in the bank.");
            foreach (StartKindView kind in starts.Kinds)
            {
                page.Add("kind " + kind.Id, new RowItem
                {
                    Title = kind.Name, Detail = kind.About, Value = Words.Money(kind.Needed), Note = kind.Needed <= starts.Cash ? "You have enough" : "To start well", NoteTone = kind.Needed <= starts.Cash ? Tone.Accent : Tone.Quiet,
                    Tap = _kit.Go("Open", "Start: " + kind.Name, "founding:" + (country.Length > 0 ? country + ":" : "") + kind.Id),
                });
            }
            if (starts.Nation != null)
            {
                page.Text("only-home", "Carriers, warehouses, builders and casinos only work at home.");
                return;
            }
            if (starts.WorksAbroad) page.Add("abroad", new RowItem { Icon = "economy", Title = "Start it in another country", Detail = "Compare taxes, pay and customers", Tap = _kit.Go("Open", "Compare business in other countries", "firmnations") });
            page.Text("or", "Buying a running business costs more for the same size, but it earns from the first day.");
            page.Actions("buy", _kit.Go("See businesses for sale", "See businesses for sale", "firms"));
        }

        private async Task AddStartAsync(Page page, string country, string id)
        {
            string screen = "founding:" + (country.Length > 0 ? country + ":" : "") + id;
            StartFirmView starts = await _kit.Game.GetStartsAsync(country);
            StartKindView? kind = starts.Kinds.Find(item => item.Id == id);
            if (kind == null)
            {
                page.Title = "Start a business";
                page.Text("gone", "That kind of business cannot be started here.");
                return;
            }
            page.Title = kind.Name;
            page.Subtitle = starts.Nation == null ? "Start from nothing" : "Start in " + starts.Nation.Called;
            page.Text("about", kind.About, Tone.Normal);
            var figures = page.Add("figures", new FiguresItem()
                .Add("First " + kind.Site, Words.Money(kind.SiteCost)).Add("Papers", Words.Money(kind.Papers)).Add("For the first months", Words.Money(kind.Reserve), _kit.Term("reserve")).Add("To start well", Words.Money(kind.Needed))
                .Add("Opens after", Words.Count(kind.DaysToOpen, "day")).Add("Sales once it is known", Words.Money(kind.SiteSales) + " a year", _kit.Term("sales")).Add("Staff", Words.Number(kind.Staff)));
            if (starts.Nation == null) figures.Add("Hours a week for you", Words.Number(kind.HoursNeeded));
            else figures.Add("A manager from there", Words.Money(kind.ManagerPay) + " a year").Add("Tax on profit there", Words.Percent(starts.Nation.Tax, "0"), _kit.Term("business_abroad"));
            page.Text("slow", "At first nobody knows it. Most new businesses lose money for some months, so keep a reserve.");
            if (IsNew(screen))
            {
                _name = "";
                _city = starts.Nation == null && kind.HasCity && starts.Cities.Count > 0 ? starts.Cities[0].Id : "";
                _region = starts.Nation != null ? country : _city.Length > 0 ? starts.Cities[0].Region : starts.Regions.Count == 0 ? "" : starts.Regions[0].Id;
                _hours = starts.Nation != null ? 0 : Math.Min(starts.FreeHours, kind.HoursNeeded);
                _amount = Words.Typed(Money.FromUnits((kind.SiteCost + kind.Reserve).Cents / 100));
                _payer = 0;
            }
            page.Heading("Your business");
            page.Add("name", new FieldItem { Label = "Name", Value = _name, Hint = "2 to 32 letters", MostLetters = 32, Typed = text => _name = text });
            if (starts.Nation == null)
            {
                page.Heading("Where");
                var regions = page.Add("region", new ChipsItem());
                foreach ((string region, string name) in starts.Regions)
                {
                    PageButton chip = PageButton.Do(name, "Start it in " + name, () => { _region = region; return ""; });
                    chip.Selected = _region == region;
                    regions.Choices.Add(chip);
                }
            }
            if (kind.HasCity)
            {
                var near = starts.Cities.FindAll(city => city.Region == _region);
                if (!near.Exists(city => city.Id == _city)) _city = near.Count == 0 ? "" : near[0].Id;
                page.Heading("In which city");
                var cities = page.Add("city", new ChipsItem());
                foreach ((string city, string name, _) in near)
                {
                    PageButton chip = PageButton.Do(name, "Build it in " + name, () => { _city = city; return ""; });
                    chip.Selected = _city == city;
                    cities.Choices.Add(chip);
                }
                page.Text("city-means", "It goes up on the map there, and you can watch it being built. The city makes no difference to what it earns, only the region does.");
            }
            string place = kind.HasCity ? _city : "";
            page.Heading(starts.Nation == null ? "Money and time" : "Money");
            await GroupScreens.AddPayersAsync(page, _kit, "Who pays and owns it", _payer, firm => _payer = firm, firm => firm.WhyNoFirms.Length == 0, firm => firm.WhyNoFirms);
            page.Add("amount", new FieldItem { Label = "Money to put in", Value = _amount, Hint = "0", Numeric = true, MostLetters = 14, Typed = text => _amount = text });
            page.Text("amount-means", "The first " + kind.Site + " is paid from it, and the rest stays in the bank account of the business. The papers cost extra.");
            if (starts.Nation == null) page.Add("hours", new StepperItem
            {
                Title = "Your hours each week", Detail = "It needs about " + kind.HoursNeeded + ". You have " + starts.FreeHours + " free. You can hire a manager later.", Value = Words.Count(_hours, "hour"),
                Less = PageButton.Do("Less", "Fewer hours", () => { _hours = Math.Max(0, _hours - 1); return ""; }), More = PageButton.Do("More", "More hours", () => { _hours = Math.Min(60, _hours + 1); return ""; }),
            });
            string here = screen;
            page.Footer.Add(new PageButton("Start it", "Start this business", async () => !Words.TryMoney(_amount, out Money amount) ? Words.BadMoney : await _kit.AskAsync("found_firm", async () =>
            {
                CommandResult result = await _kit.SubmitAsync(new FoundFirm(id, _region, _name, amount, _hours, _payer, place));
                if (result.Accepted && _kit.Nav.Here == here)
                {
                    Reset();
                    _kit.Nav.Go("companies");
                }
                return result.Message;
            }), ButtonStyle.Main));
        }

        // ---- Going public -----------------------------------------------------------------------------------

        public async Task AddGoPublicAsync(Page page, string about)
        {
            page.Title = "Go public";
            if (IsNew("gopublic:" + about))
            {
                _part = Fix.Ratio(25, 100);
                _asking = 0;
                _ticker = "";
            }
            GoPublicView? view = int.TryParse(about, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? await _kit.Game.GetGoPublicAsync(number, _part) : null;
            if (view == null)
            {
                page.Text("gone", "You do not own this business any more.");
                return;
            }
            page.Subtitle = view.Name;
            page.Text("about", "You sell part of the business to investors. The money goes into the business. Your own shares go to your brokerage account, and from then on you can sell them any day.", Tone.Normal);
            page.Actions("more", _kit.Sheet("How launches work", "How share launches work", "term:share_launch", ButtonStyle.Quiet));
            if (view.Launch > 0)
            {
                page.Actions("open", _kit.Go("See the launch", "See how the launch is going", "launch:" + view.Launch, ButtonStyle.Main));
                return;
            }
            if (view.Problem.Length > 0) page.Add("problem", new CardItem { Kind = CardKind.Step, Title = "Not yet", Detail = view.Problem });
            Step(page, "part", "How much you sell", "From 10% to 49%. As long as you keep more than half, nobody can vote you out.", _part, 10, 49, value => _part = value);
            page.Heading("What you ask");
            var asking = page.Add("asking", new ChipsItem());
            foreach ((string label, int level) in new[] { ("Less than fair", -1), ("A fair price", 0), ("More than fair", 1) })
            {
                PageButton chip = PageButton.Do(label, "Ask for " + label.ToLowerInvariant(), () => { _asking = level; return ""; });
                chip.Selected = _asking == level;
                asking.Choices.Add(chip);
            }
            page.Text("asking-means", _asking < 0 ? "The launch nearly always works, but you get less for the shares." : _asking > 0 ? "You get more if it works. Investors may also turn it down, and then you wait three months." : "The bank thinks this is about what the business is worth.");
            page.Add("figures", new FiguresItem().Add("Whole business afterwards", "About " + Words.Short(view.Worth), _kit.Term("company_worth")).Add("Raised", "About " + Words.Short(view.Raised)).Add("The bank keeps", "About " + Words.Short(view.Fee)).Add("You keep", Words.Percent(Fix.One - _part, "0"), _kit.Term("majority")));
            if (view.Spare > Money.Zero) page.Text("spare", Words.Short(view.Spare) + " of cash goes back to your bank account first. The business keeps a year of sales, and investors do not pay extra for more.");
            page.Add("ticker", new FieldItem { Label = "Ticker", Value = _ticker, Hint = "1 to 5 letters", MostLetters = 5, Typed = text => _ticker = text.Trim().ToUpperInvariant() });
            page.Text("for-good", "This cannot be undone. A listed company publishes its results every quarter, and it is run with other decisions than a private business.");
            page.Footer.Add(new PageButton("Go public", "Take " + view.Name + " public", () => _kit.AskAsync("go_public", async () => (await _kit.SubmitAsync(new GoPublic(number, _ticker, _part, _asking))).Message), ButtonStyle.Main));
        }

        private static void Step(Page page, string key, string title, string detail, Fix value, int low, int high, Action<Fix> set) => FirmScreens.Step(page, key, title, detail, value, low, high, set);

        // ---- Buying a listed company ------------------------------------------------------------------------

        /// <summary>What the company page says about owning and running it.</summary>
        public void AddControl(Page page, string id, CompanyView company, bool hasAccount)
        {
            string name = company.Quote.Name;
            CourtCase? c = company.Case;
            PageButton? report = c == null ? null : _kit.Go("Read the report", "Read who gets what from " + name, "case:" + c.Number);
            long left = c == null || c.IsOver ? 0 : c.PerShare;
            if (company.State == CompanyState.Failing)
                AddWith(page.Add("failing", new CardItem { Kind = CardKind.Alert, Title = "This company is bankrupt", Detail = "Its shares end on " + company.Ends.Words + (left <= 0 ? " and will then be worth nothing." : " and then pay about " + Words.Price(left) + " each.") }), _kit.Term("bankrupt_company"), report);
            else if (company.State == CompanyState.BeingBought)
            {
                // A group of investors is not a company, so there is no page to open for it.
                bool known = company.BuyerId.Length > 0;
                CardItem bought = page.Add("bought", new CardItem { Kind = CardKind.Alert, Title = (known ? company.Buyer : "A group of investors") + " is buying this company", Detail = "On " + company.Ends.Words + " every share turns into " + Words.Price(company.PaidPerShare) + ". The price barely moves until then." });
                if (known) bought.Actions.Add(_kit.Go("Open the buyer", "Open " + company.Buyer, "company:" + company.BuyerId));
            }
            else if (company.State == CompanyState.Failed) AddWith(page.Add("failed", new CardItem { Kind = CardKind.Alert, Title = "This company is gone", Detail = "It went bankrupt, and its shares ended on " + company.Ends.Words + "." }), report);
            else if (company.State == CompanyState.Bought) page.Add("over", new CardItem { Kind = CardKind.Alert, Title = "This company was bought", Detail = "Its shares ended on " + company.Ends.Words + (company.PaidPerShare > 0 ? " and paid " + Words.Price(company.PaidPerShare) + " each." : ".") });
            if (company.State != CompanyState.Listed) return;
            if (company.CourtUntil.DayNumber != 0 && c != null)
            {
                bool rescue = c.Kind == CaseKind.Rescue;
                AddWith(page.Add("court", new CardItem
                {
                    Kind = CardKind.Alert, Title = rescue ? "The Central Bank rescues this company" : "This company is in bankruptcy court",
                    Detail = "On " + company.CourtUntil.Words + (rescue ? " the Central Bank" : " its lenders") + " will get most of the company, and its debt goes down. Until then a share follows what it will be worth: about " + Words.Price(left) + ".",
                }), _kit.Term(rescue ? "rescue" : "bankrupt_company"), report);
            }
            else if (c != null && c.IsOver) page.Add("case", new RowItem { Title = c.Kind == CaseKind.Rescue ? "It was rescued" : "It went through bankruptcy", Detail = "Its debt was cut on " + c.Ends.Words, Tap = report });
            if (company.Emergency > Money.Zero || company.ReservePart > Fix.Zero)
                page.Add("reserve", new RowItem
                {
                    Title = company.Emergency > Money.Zero ? "It owes the Central Bank " + Words.Short(company.Emergency) : "The Central Bank owns " + Words.Percent(company.ReservePart) + " of it",
                    Detail = company.Emergency > Money.Zero ? "At " + Words.Percent(company.EmergencyRate) + " a year. No dividends until it is repaid" + (company.ReservePart > Fix.Zero ? ". The Central Bank also owns " + Words.Percent(company.ReservePart) + " of it" : "") : "It sells these shares bit by bit",
                    Tap = _kit.Go("Open", "Open the Central Bank", "reserve"),
                });

            OfferView? offer = company.Offer;
            if (offer != null)
            {
                bool rival = offer.Rival.Length > 0;
                var card = page.Add("offer", new CardItem
                {
                    Kind = rival ? CardKind.Alert : CardKind.Step, Title = rival ? offer.Rival + " offers more than you" : "Your offer is open until " + offer.Closes.Words,
                    Detail = rival ? "It offers " + Words.Price(offer.RivalPrice) + " a share, you " + Words.Price(offer.Price) + ". Offer more by " + offer.Closes.Words + ", or it gets the company." : "You offer " + Words.Price(offer.Price) + " a share. " + Words.Money(offer.SetAside) + " is set aside.",
                });
                card.Actions.Add(_kit.Go("Offer more", "Raise your offer for " + name, "offer:" + id, rival ? ButtonStyle.Main : ButtonStyle.Second));
                card.Actions.Add(_kit.Act("Take it back", "Take back your offer for " + name, new WithdrawOffer(id), ButtonStyle.Quiet));
            }
            if (company.IsMine)
                page.Add("boss", new RowItem { Icon = "companies", Title = "You run this company", Detail = company.Control!.Automatic ? "Its managers follow the usual plan" : "Prices, pay, spending and new shares", Note = "You own " + Words.Percent(company.MyPart), NoteTone = Tone.Accent, Tap = _kit.Go("Decide", "Decide how " + name + " is run", "boss:" + id) });
            else if (hasAccount && offer == null)
                page.Add("take-over", new RowItem { Title = "Buy the whole company", Detail = "Offer a price to everyone who owns shares", Note = company.MyPart > Fix.Zero ? "You own " + Words.Percent(company.MyPart, company.MyPart < Fix.Ratio(1, 1000) ? "0.####" : "0.0#") : "", NoteTone = Tone.Quiet, Tap = _kit.Go("Open", "Make an offer for " + name, "offer:" + id) });
        }

        private static void AddWith(CardItem card, params PageButton?[] buttons)
        {
            foreach (PageButton? button in buttons) if (button != null) card.Actions.Add(button);
        }

        public async Task AddOfferAsync(Page page, string id)
        {
            CompanyView? company = await _kit.Game.GetCompanyAsync(id);
            page.Title = company == null ? "Offer" : company.Quote.Name;
            bool typed = Words.TryPrice(_price, out long price);
            if (IsNew("offer:" + id))
            {
                OfferPlanView? first = await _kit.Game.GetOfferPlanAsync(id, 0, Fix.One);
                _part = company?.Offer?.Wanted ?? Fix.Ratio(60, 100);
                _payer = 0;
                price = first == null ? 0 : Math.Max(first.BoardPrice, first.LowestPrice);
                _price = Words.Typed(price);
                typed = true;
            }
            if (company?.Offer != null) _payer = company.Offer.Firm;
            OfferPlanView? plan = await _kit.Game.GetOfferPlanAsync(id, typed ? price : 0, _part, _payer);
            PortfolioView mine = await _kit.Game.GetPortfolioAsync();
            if (company == null || plan == null)
            {
                page.Text("gone", "This company cannot be bought.");
                return;
            }
            page.Subtitle = "Offer for the whole company";
            if (!mine.HasAccount && _payer == 0 && !(await _kit.Game.GetOwnFundAsync()).Exists && !(await _kit.Game.GetFirmsAsync()).Mine.Exists(firm => firm.WhyNoShares.Length == 0))
            {
                await OrderScreens.AddAccountAsync(page, _kit, true);
                return;
            }
            if (company.Offer is { } open)
                page.Add("open", new CardItem { Title = open.Rival.Length > 0 ? open.Rival + " offers " + Words.Price(open.RivalPrice) : "You offer " + Words.Price(open.Price) + " now", Detail = (open.Rival.Length > 0 ? "You offer " + Words.Price(open.Price) + ". Offer more by " : "Your offer is open until ") + open.Closes.Words + (open.Rival.Length > 0 ? ", or it gets the company." : ". You can raise it, not lower it.") });
            page.Text("about", "You offer everyone the same price. If you end up with more than half of the shares, you run the company. If too few people sell, nothing is bought and you only lose the fee.", Tone.Normal);
            page.Actions("more", _kit.Sheet("How takeovers work", "How takeovers work", "term:takeover", ButtonStyle.Quiet));
            page.Add("figures", new FiguresItem().Add("Last price", Words.Price(company.Quote.Price), _kit.Term("price")).Add("The board would back", "About " + Words.Price(plan.BoardPrice), _kit.Term("board_backing")).Add("You own now", Words.Percent(company.MyPart, "0.0#")).Add("Company worth", Words.Short(company.Quote.Worth), _kit.Term("company_worth")));
            page.Heading("Your offer");
            if (company.Offer == null) await GroupScreens.AddPayersAsync(page, _kit, "Who pays", _payer, firm => _payer = firm, firm => firm.WhyNoShares.Length == 0, firm => firm.WhyNoShares, true);
            else if (_payer != 0) page.Text("payer", company.Offer.Payer + " pays for it.", Tone.Normal);
            page.Add("price", new FieldItem { Label = "Price for each share", Value = _price, Hint = Words.Typed(plan.BoardPrice), Numeric = true, MostLetters = 12, Typed = text => _price = text, Refreshes = true });
            var prices = page.Add("prices", new ChipsItem());
            foreach ((string label, long amount) in new[] { ("Lowest", plan.LowestPrice), ("With the board", Math.Max(plan.LowestPrice, plan.BoardPrice)), ("10% more", Exchange.RoundPrice(Math.Max(plan.LowestPrice, plan.BoardPrice) * 11 / 10)) })
            {
                string text = Words.Typed(amount);
                PageButton chip = PageButton.Do(label, label + ", " + Words.Price(amount), () => { _price = text; return ""; });
                chip.Selected = _price == text;
                prices.Choices.Add(chip);
            }
            page.Heading("How much you want to own", _kit.Term("majority"));
            var parts = page.Add("parts", new ChipsItem());
            foreach (int percent in new[] { 51, 60, 75, 95 })
            {
                PageButton chip = PageButton.Do(percent + "%", "Own up to " + percent + "% of it", () => { _part = Fix.Ratio(percent, 100); return ""; });
                chip.Selected = _part == Fix.Ratio(percent, 100);
                parts.Choices.Add(chip);
            }
            page.Add("cost", new FiguresItem().Add("Costs at most", typed ? Words.Money(plan.Cost) : "-").Add("Advisers and lawyers", typed ? plan.Fee == Money.Zero ? "Paid already" : Words.Money(plan.Fee) : "-").Add(_payer == 0 ? "Cash at your broker" : "It can spend", Words.Money(plan.FreeCash), _payer == 0 ? _kit.Term("brokerage") : null)
                .Add("You would end up with", !typed ? "-" : "About " + Words.Percent(plan.Expected.RoundTo(Fix.Ratio(5, 100)), "0"), _kit.Term("takeover"), plan.Expected > Fix.Ratio(1, 2) ? Tone.Accent : Tone.Warning));
            if (_payer == 0 && mine.HasAccount) GroupScreens.AddTopUp(page, _kit, typed ? plan.Cost + plan.Fee : Money.Zero, plan.FreeCash, mine.BankCash);
            page.Text("chance", !typed ? "Enter a price such as 12.50." : plan.Expected > Fix.Ratio(1, 2) ? "At this price your advisers expect it to work. Another company may still offer more." : "At this price your advisers expect too few people to sell.", Tone.Normal);
            page.Text("rules", "The money is set aside while the offer is open, for two weeks if the board backs it and four if not. Until a week after it ends you cannot trade these shares.");
            page.Text("note", Words.Disclaimer);
            page.Footer.Add(new PageButton(company.Offer == null ? "Make the offer" : "Offer more", "Make this offer for " + company.Quote.Name, async () => !Words.TryPrice(_price, out long now) ? "Enter a price such as 12.50."
                : await _kit.AskAsync("make_offer", async () =>
                {
                    CommandResult result = await _kit.SubmitAsync(new MakeOffer(id, now, _part, _payer));
                    if (result.Accepted && _kit.Nav.Here == "offer:" + id) _kit.Nav.Go("company:" + id);
                    return result.Message;
                }), ButtonStyle.Main));
        }

        // ---- Running a listed company -----------------------------------------------------------------------

        private static readonly (PlanLever Lever, string Title, string Detail)[] Levers =
        {
            (PlanLever.Price, "Prices", "Higher prices earn more now and lose customers over the years."),
            (PlanLever.Pay, "Pay", "Better pay costs money now and keeps good people."),
            (PlanLever.Staff, "Staff", "More people can grow the company. Fewer save wages."),
            (PlanLever.Research, "Research", "New products bring growth in later years."),
            (PlanLever.Marketing, "Marketing", "Brings customers, up to a point."),
            (PlanLever.Expansion, "Growing bigger", "New places and machines, against the usual pace."),
        };

        public async Task AddBossAsync(Page page, string id)
        {
            CompanyView? company = await _kit.Game.GetCompanyAsync(id);
            page.Title = company == null ? "Company" : company.Quote.Name;
            ControlView? control = company?.Control;
            if (company == null || control == null)
            {
                page.Text("gone", "You do not run this company. You need more than half of its shares.");
                page.Actions("back", _kit.Go("My companies", "Open my companies", "companies"));
                return;
            }
            page.Subtitle = "You run it";
            if (IsNew("boss:" + id))
            {
                _plan = control.NextPlan;
                _part = Fix.Ratio(5, 100);
                _split = (2, false);
            }
            page.Add("figures", new FiguresItem().Add("You own", Words.Percent(company.MyPart), _kit.Term("majority")).Add("Staff", "About " + Words.Number(Rounded(control.Staff))).Add("Profit last year", Words.Short(company.YearProfit), _kit.Term("profit"), company.YearProfit < Money.Zero ? Tone.Down : Tone.Normal).Add("Credit rating", Words.RatingName(company.Rating), _kit.Term("rating")));
            if (control.OnlyAsFounder)
                page.Add("founder", new CardItem { Kind = control.LossQuarters > 0 ? CardKind.Alert : CardKind.Step, Title = "You run it as its founder", Detail = "You own half or less. After four quarters in a row with a loss, the other owners choose a new boss." + (control.LossQuarters > 0 ? " So far it is " + Words.Count(control.LossQuarters, "quarter") + "." : "") });
            page.Add("automatic", new ToggleItem
            {
                Title = "Leave it to its managers", On = control.Automatic, Detail = control.Automatic ? "They follow the usual plan." : "You decide.",
                Tap = new PageButton("Leave it to its managers", control.Automatic ? "Decide everything yourself" : "Leave it to its managers", async () =>
                {
                    CommandResult result = await _kit.SubmitAsync(new SetCompanyPlan(id, control.Automatic ? _plan : control.NextPlan, !control.Automatic));
                    if (result.Accepted && !control.Automatic) _about = "";
                    return !control.Automatic || !result.Accepted ? result.Message : "From now on you decide.";
                }),
            });
            page.Heading("From " + control.NextQuarter.Words, _kit.Term("advisers"));
            page.Text("usual", "100% is what this company usually does. Its best plan is a little different, and nobody knows it exactly. Advisers get closer the better your management skill is.");
            foreach ((PlanLever lever, string title, string detail) in Levers)
            {
                int reach = (int)(CompanyPlan.Reach(lever).ToDecimal() * 100);
                Step(page, "lever " + lever, title, detail + "\nAdvisers say " + Words.Percent(control.Advice[(int)lever], "0"), _plan[lever], 100 - reach, 100 + reach, value => _plan[lever] = value);
            }
            page.Actions("advice", PageButton.Do("Take all advice", "Set everything to what advisers say", () => { for (int i = 0; i < CompanyPlan.Levers; i++) _plan[(PlanLever)i] = control.Advice[i]; return ""; }),
                PageButton.Do("Back to usual", "Set everything to the usual", () => { _plan = control.Usual; return ""; }));
            page.Heading("What happens with the money");
            Step(page, "payout", "Dividends", "Share of normal profit that is paid to all owners.", _plan.Payout, 0, 100, value => _plan.Payout = value);
            Step(page, "buybacks", "Own shares bought back", "Share of spare cash. The rest stays in the company's bank.", _plan.Buybacks, 0, 100, value => _plan.Buybacks = value);
            Step(page, "debt", "Debt it aims for", "Against a year of sales. More debt means more risk and more interest.", _plan.Debt, 0, (int)(control.MostDebt.ToDecimal() * 100), value => _plan.Debt = value);

            page.Heading("Sell new shares", _kit.Term("new_shares"));
            if (control.MayIssueFrom > (await _kit.Game.GetClockAsync()).Date) page.Text("issue-later", "The company can do this again from " + control.MayIssueFrom.Words + ".");
            else
            {
                var parts = page.Add("issue-part", new ChipsItem());
                foreach (int percent in new[] { 5, 10, 20 })
                {
                    PageButton chip = PageButton.Do(percent + "%", "New shares for " + percent + "% of today's number", () => { _part = Fix.Ratio(percent, 100); return ""; });
                    chip.Selected = _part == Fix.Ratio(percent, 100);
                    parts.Choices.Add(chip);
                }
                long shares = WideMath.MulDiv(company.Shares, _part.Raw, Fix.Scale);
                Fix after = company.MyPart / (Fix.One + _part);
                page.Text("issue-means", "Investors pay " + Words.Price(control.IssuePrice) + " each, which brings the company about " + Words.Short(Exchange.Cost(control.IssuePrice, shares)) + ". You would then own " + Words.Percent(after) + "." + (company.MyPart > Fix.Ratio(1, 2) && after <= Fix.Ratio(1, 2) ? " That is not more than half, so you could lose control." : ""), Tone.Normal);
                page.Actions("issue", _kit.Risky("new_shares", "Sell new shares", "Sell new shares to investors", new IssueShares(id, _part)));
            }
            AddSplits(page, id, company, control);
            page.Text("note", Words.Disclaimer);
            page.Footer.Add(new PageButton("Use this plan", "Use this plan from next quarter", async () => (await _kit.SubmitAsync(new SetCompanyPlan(id, _plan, false))).Message, ButtonStyle.Main));
        }

        /// <summary>Turning each share into several, or several into one.</summary>
        private void AddSplits(Page page, string id, CompanyView company, ControlView control)
        {
            page.Heading("Split the shares", _kit.Term("share_split"));
            page.Text("split-about", "One share costs " + Words.Price(company.Quote.Price) + " now. " + (control.Automatic ? "The company's managers split shares when they think it is time." : "This only happens when you decide it."), Tone.Normal);
            if (control.WhyNoSplits.Length > 0)
            {
                page.Text("split-later", control.WhyNoSplits);
                return;
            }
            if (!control.Splits.Exists(item => (item.Parts, item.Merge) == _split)) _split = (control.Splits[0].Parts, control.Splits[0].Merge);
            var ways = page.Add("split-ways", new ChipsItem());
            foreach ((int parts, bool merge, long price) in control.Splits)
            {
                PageButton chip = PageButton.Do(merge ? "1 for " + parts : parts + " for 1", merge ? "Turn " + parts + " shares into 1" : "Turn 1 share into " + parts, () => { _split = (parts, merge); return ""; });
                chip.Selected = _split == (parts, merge);
                ways.Choices.Add(chip);
                if (!chip.Selected) continue;
                page.Text("split-means", (merge ? "Every " + parts + " shares become one" : "Every share becomes " + parts) + ", for about " + Words.Price(price) + " each. What you and everyone else own stays worth the same" + (merge ? ", and shares left over are paid out." : "."), Tone.Normal);
            }
            page.Actions("split", new PageButton(_split.Merge ? "Merge the shares" : "Split the shares", _split.Merge ? "Turn every " + _split.Parts + " shares into one" : "Split every share into " + _split.Parts, async () => (await _kit.SubmitAsync(new SplitShares(id, _split.Parts, _split.Merge))).Message));
        }

        private static long Rounded(long staff) => staff < 100 ? staff : staff < 10_000 ? staff / 10 * 10 : staff / 1_000 * 1_000;
    }
}
