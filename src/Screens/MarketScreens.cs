using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>The list of companies, one company, its charts and results, and the economy.</summary>
    internal sealed class MarketScreens
    {
        private const int StatementsShown = 8;

        private enum Order
        {
            Largest = 0,
            Rising = 1,
            Falling = 2,
            Month = 3,
            Wild = 4,
            Mine = 5,
            Yield = 6,
            Ending = 7,
            Small = 8,
            Signs = 9,
            Busy = 10,
            Cheap = 11,
        }

        /// <summary>One way to sort or narrow the list, and the kinds of things it makes sense for.</summary>
        private static readonly (Order Order, string Label, string Spoken, AssetKind[] For)[] Orders =
        {
            (Order.Largest, "Largest", "Largest first", new[] { AssetKind.Share, AssetKind.Fund, AssetKind.Bond, AssetKind.Coin }),
            (Order.Largest, "All", "Everything, by kind", new[] { AssetKind.Future }),
            (Order.Largest, "All", "Most traded first", new[] { AssetKind.Currency }),
            (Order.Rising, "Up today", "Biggest rise today first", new[] { AssetKind.Share, AssetKind.Fund, AssetKind.Future, AssetKind.Currency, AssetKind.Coin }),
            (Order.Falling, "Down today", "Biggest fall today first", new[] { AssetKind.Share, AssetKind.Fund, AssetKind.Future, AssetKind.Currency, AssetKind.Coin }),
            (Order.Month, "Up this month", "Biggest rise this month first", new[] { AssetKind.Share, AssetKind.Fund, AssetKind.Future, AssetKind.Currency, AssetKind.Coin }),
            (Order.Signs, "Chart signs", "Only shares in which chart traders saw something in the last three days", new[] { AssetKind.Share }),
            (Order.Busy, "Busy", "Those that changed hands far more than usual today or the day before first", new[] { AssetKind.Share }),
            (Order.Cheap, "Under $5", "Only shares that cost less than $5, dearest first", new[] { AssetKind.Share }),
            (Order.Small, "Small", "Only small companies, which swing more and can fail", new[] { AssetKind.Share }),
            (Order.Small, "Small coins", "Only small coins, newest first, most of which disappear", new[] { AssetKind.Coin }),
            (Order.Wild, "Wild", "Only shares that crazes form around", new[] { AssetKind.Share }),
            (Order.Yield, "Earns most", "Highest yearly return first", new[] { AssetKind.Bond, AssetKind.Currency }),
            (Order.Ending, "Ends first", "The ones paid back soonest first", new[] { AssetKind.Bond }),
            (Order.Mine, "Mine", "Only what you own", new[] { AssetKind.Share, AssetKind.Fund, AssetKind.Bond, AssetKind.Future, AssetKind.Currency, AssetKind.Coin }),
        };

        /// <summary>For shares these stay behind "More" until the player has opened them once.</summary>
        private static readonly Order[] Special = { Order.Month, Order.Signs, Order.Cheap, Order.Small, Order.Mine };
        private const string MoreOrders = "more orders";

        private readonly ScreenKit _kit;
        private ChartRange _range = ChartRange.Year;
        private Order _order;
        private AssetKind _kind;
        private bool _goods;
        private readonly GoodsScreens _goodsList;
        private readonly DealScreens _deals;
        private readonly ContractScreens _contracts;
        private readonly CoinScreens _coins;
        private readonly OptionScreens _options;
        private readonly StoryScreens _stories;
        private readonly EventScreens _events;
        private string _search = "";

        /// <summary>How many rows of a long list are on the page.</summary>
        private const int FirstRows = 40;
        private const long CheapBelow = 50_000;
        private int _rows = FirstRows;

        /// <summary>The desk that shows all of this at once.</summary>
        public DeskScreens Desk { get; }
        public InvestorScreens Investors { get; }

        public MarketScreens(ScreenKit kit, GoodsScreens goods, DealScreens deals, ContractScreens contracts, CoinScreens coins, OptionScreens options, StoryScreens stories, EventScreens events)
        {
            _stories = stories;
            _events = events;
            _contracts = contracts;
            _coins = coins;
            _options = options;
            _deals = deals;
            _kit = kit;
            _goodsList = goods;
            Desk = new DeskScreens(kit, this);
            Investors = new InvestorScreens(kit, Desk);
        }

        public void Reset()
        {
            _order = Order.Largest;
            _kind = AssetKind.Share;
            _goods = false;
            _search = "";
            _rows = FirstRows;
            Desk.Reset();
            Investors.Reset();
        }

        // ---- The market -------------------------------------------------------------------------------------

        public async Task AddMarketAsync(Page page)
        {
            page.Title = "Market";
            MarketView market = await _kit.Game.GetMarketAsync();
            if (!market.Exists)
            {
                page.Text("no-market", "This run has no stock market.");
                return;
            }
            Fix change = market.IndexBefore <= 0 ? Fix.Zero : Fix.Ratio(market.Index - market.IndexBefore, market.IndexBefore);
            page.Add("index", new HeroItem
            {
                Label = "All companies together", Value = Words.Points(market.Index), Change = Words.Move(change) + " today", ChangeTone = Words.ToneOf(change),
                Note = market.Open ? "Closing bell at 4 PM" : "Few people trade now. Opening bell at 9:30 AM on weekdays", Tap = _kit.Go("Chart", "Open the large chart", "chart:"),
                Line = ChartScreens.Closes(market.IndexCandles, ChartRange.Year), LineWords = "Line of the index over the past year",
            });
            await Desk.AddRowAsync(page, market);
            await Investors.AddRowAsync(page);
            await ManagerScreens.AddRowAsync(page, _kit);
            page.Add("economy", new RowItem { Icon = "economy", Title = "The economy", Detail = "Rates, prices, jobs and growth", Tap = _kit.Go("Open", "Open the economy", "economy") });

            await _events.AddRowAsync(page, false);
            await _stories.AddRowAsync(page);
            LaunchesView launches = await _kit.Game.GetLaunchesAsync();
            page.Add("launches", new RowItem { Icon = "companies", Title = "New on the market", Detail = launches.Open.Count == 0 ? "Companies that will sell their first shares" : Words.Count(launches.Open.Count, "company").Replace("companys", "companies") + (launches.Open.Count == 1 ? " takes" : " take") + " orders now", Tap = _kit.Go("Open", "Open new companies", "launches") });
            foreach (LaunchView launch in launches.Open) DealScreens.AddLaunchRow(page, _kit, "launch " + launch.Number, launch);
            int alerts = (await _kit.Game.GetPriceAlertsAsync()).Count;
            if (alerts > 0) page.Add("alerts", new RowItem { Icon = "bell", Title = "Price alerts", Detail = alerts + " waiting", Tap = _kit.Go("Open", "Open your price alerts", "alerts") });

            page.Heading("What to look at");
            var kinds = page.Add("kinds", new ChipsItem());
            foreach ((AssetKind kind, string label) in new[] { (AssetKind.Share, "Companies"), (AssetKind.Fund, "Funds"), (AssetKind.Bond, "Bonds"), (AssetKind.Future, "Futures"), (AssetKind.Currency, "Currencies"), (AssetKind.Coin, "Crypto") })
            {
                AssetKind target = kind;
                if (kind >= AssetKind.Future && !market.Quotes.Exists(quote => quote.Kind == kind)) continue;
                PageButton chip = PageButton.Do(label, "Show " + label.ToLowerInvariant(), () => { _kind = target; _goods = false; _order = Order.Largest; _search = ""; _rows = FirstRows; return ""; });
                chip.Selected = !_goods && _kind == kind;
                kinds.Choices.Add(chip);
            }
            PageButton goods = PageButton.Do("Goods", "Show goods", () => { _goods = true; _search = ""; return ""; });
            goods.Selected = _goods;
            kinds.Choices.Add(goods);
            if (_goods)
            {
                page.Add("search", new FieldItem { Hint = "Find a good", Value = _search, Typed = text => _search = text, Refreshes = true });
                await _goodsList.AddListAsync(page, _search.Trim());
                return;
            }
            if (_kind != AssetKind.Share)
            {
                (string means, string how, string term) = About(_kind);
                page.Text("kind-means", means);
                page.Actions("kind-more", _kit.Sheet(how, how, "term:" + term, ButtonStyle.Quiet));
            }
            page.Add("search", new FieldItem { Hint = _kind == AssetKind.Share ? "Find a company" : "Find a " + OneOf(_kind), Value = _search, Typed = text => { _search = text; _rows = FirstRows; }, Refreshes = true });
            var sort = page.Add("order", new ChipsItem());
            bool all = _kind != AssetKind.Share || Array.IndexOf(Special, _order) >= 0 || _kit.Settings.CountOf(MoreOrders) > 0;
            foreach ((Order order, string label, string spoken, AssetKind[] kindsFor) in Orders)
            {
                if (Array.IndexOf(kindsFor, _kind) < 0 || (!all && Array.IndexOf(Special, order) >= 0)) continue;
                Order target = order;
                PageButton chip = PageButton.Do(label, spoken, () => { _order = target; _rows = FirstRows; return ""; });
                chip.Selected = _order == order;
                sort.Choices.Add(chip);
            }
            if (!all) sort.Choices.Add(PageButton.Do("More", "Show more ways to look at the list", () => { _kit.Settings.Count(MoreOrders); return ""; }));
            if (_order == Order.Wild)
                page.Text("wild", "Now and then everyone wants one of these. They can multiply in weeks, and lose half in one morning.");
            if (_order == Order.Small && _kind == AssetKind.Coin) page.Text("small-coins", "Anyone can start a coin. Most are gone within months, and some are emptied by the people behind them. A few grow tenfold first.", Tone.Warning);
            else if (_order == Order.Small) page.Text("small", "Small companies swing more than large ones. Some grow many times over, some are bought, and some go bankrupt.");
            if (_order == Order.Cheap) page.Text("cheap", "Penny stocks. A few cents are a large part of such a price, so they jump, and some end at nothing. A large order alone can move one far.");
            if (_order == Order.Busy) page.Text("busy", "When far more of a share changes hands than usual, something is going on. Its price often swings more on such days, either way.");
            if (_order == Order.Signs)
            {
                page.Text("signs", "Seen by traders who read charts, in the last three days of trading. At best half of these trades reach their target, but a win brings about twice what a loss costs. Always use a stop-loss.");
                page.Actions("signs-more", _kit.Sheet("How they trade it", "How chart traders trade this", "term:chart_setup", ButtonStyle.Quiet));
            }
            List<QuoteView> found = Find(market.Quotes);
            string group = "";
            foreach (QuoteView quote in found.GetRange(0, Math.Min(_rows, found.Count)))
            {
                if (_kind == AssetKind.Future && _order == Order.Largest)
                {
                    string now = ContractScreens.GroupOf(quote.Contract);
                    if (now != group) page.Heading(now);
                    group = now;
                }
                AddQuote(page, _kit, quote, _order == Order.Month || _order == Order.Wild);
                if (_order == Order.Signs) ((RowItem)page.Items[page.Items.Count - 1]).Detail = Words.SetupName(quote);
                if (_order == Order.Busy) ((RowItem)page.Items[page.Items.Count - 1]).Detail = quote.Ticker + " \u00B7 " + Words.Times(quote.Busy) + " times its usual trading";
            }
            if (found.Count > _rows)
            {
                int more = Math.Min(FirstRows, found.Count - _rows);
                page.Actions("rows", PageButton.Do("Show " + more + " more of " + found.Count, "Show " + more + " more", () => { _rows += FirstRows; return ""; }, ButtonStyle.Quiet));
            }
            if (found.Count == 0) page.Text("none", _search.Length > 0 ? "Nothing matches that." : _order == Order.Signs ? "Nothing in the last three days. Look again tomorrow." : _order != Order.Mine ? "None right now." : "You do not " + (_kind >= AssetKind.Future ? "hold" : "own") + " any " + (_kind == AssetKind.Share ? "shares" : _kind == AssetKind.Currency ? "currencies" : OneOf(_kind) + "s") + " yet.");
            page.Text("note", _kind == AssetKind.Coin ? Words.CoinDisclaimer : Words.Disclaimer);
        }

        private static string OneOf(AssetKind kind) => kind == AssetKind.Fund ? "fund" : kind == AssetKind.Bond ? "bond" : kind == AssetKind.Future ? "future" : kind == AssetKind.Coin ? "coin" : "currency";

        private static (string Means, string How, string Term) About(AssetKind kind)
        {
            switch (kind)
            {
                case AssetKind.Fund: return ("One share of a fund holds a little of many things at once, for a small yearly fee.", "How funds work", "fund");
                case AssetKind.Bond: return ("A bond is a loan you make. You get interest twice a year and $100 back at the end.", "How bonds work", "bond");
                case AssetKind.Future: return ("A future is a bet on what something costs on a later day. You put down a small deposit, and you can lose more than that. The list shows the next last day of each.", "How futures work", "future");
                case AssetKind.Coin: return ("Money and tokens that live on computers and belong to no country. They trade day and night and swing far more than shares. Nobody insures them.", "How crypto works", "crypto");
                default: return ("The money of other countries, in dollars. You trade it on a small deposit, and you can lose more than that. Each day you earn or pay the difference in interest.", "How currencies work", "currency");
            }
        }

        private List<QuoteView> Find(List<QuoteView> quotes)
        {
            string wanted = _search.Trim();
            List<QuoteView> found = quotes.FindAll(quote => quote.Kind == _kind && (_order != Order.Wild || quote.IsWild) && (_order != Order.Small || quote.IsSmall) && (_order != Order.Cheap || quote.Price < CheapBelow) && (_order != Order.Signs || quote.Setup != SetupKind.None) && (_order != Order.Mine || quote.Held != 0)
                && (wanted.Length == 0 || Has(quote.Name, wanted) || Has(quote.Ticker, wanted) || Has(Words.KindName(quote), wanted))
                && (quote.Kind != AssetKind.Future || quote.Held != 0 || !quotes.Exists(other => other.Contract == quote.Contract && other.Ticker.Split(' ')[0] == quote.Ticker.Split(' ')[0] && other.Kind == AssetKind.Future && other.Ends < quote.Ends)));
            bool grouped = _kind == AssetKind.Future && _order == Order.Largest;
            found.Sort((a, b) =>
            {
                if (_order == Order.Signs && a.Setup != b.Setup) return b.Setup.CompareTo(a.Setup);
                int order = grouped ? a.Contract != b.Contract ? a.Contract.CompareTo(b.Contract) : a.Ends != b.Ends && a.Subject == b.Subject ? a.Ends.CompareTo(b.Ends) : 0 : _order == Order.Rising ? b.Change.CompareTo(a.Change) : _order == Order.Falling ? a.Change.CompareTo(b.Change)
                    : _order == Order.Month || _order == Order.Wild ? b.MonthChange.CompareTo(a.MonthChange)
                    : _order == Order.Busy ? b.Busy.CompareTo(a.Busy) : _order == Order.Cheap ? b.Price.CompareTo(a.Price)
                    : _order == Order.Yield ? b.Yield.CompareTo(a.Yield) : _order == Order.Ending ? a.Ends.CompareTo(b.Ends) : _order == Order.Small && _kind == AssetKind.Coin ? b.Born.CompareTo(a.Born) : b.Worth.CompareTo(a.Worth);
                return order != 0 ? order : string.CompareOrdinal(a.Name, b.Name);
            });
            return found;
        }

        private static bool Has(string text, string wanted) => text.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0;

        private static void AddQuote(Page page, ScreenKit kit, QuoteView quote, bool month)
        {
            string held = quote.Held == 0 ? "" : quote.Held > 0 ? (quote.IsContract ? " \u00B7 You hold " + Words.Units(quote.Held, quote) : " \u00B7 You own " + Words.Amount(quote.Held, quote)) : " \u00B7 Short " + (quote.IsContract ? Words.Units(quote.Held, quote) : Words.Amount(-quote.Held, quote));
            var row = page.Add("quote " + quote.Id, new RowItem
            {
                Title = quote.Name, Detail = quote.Ticker + " \u00B7 " + (quote.NotOpenYet ? "Not trading yet" : quote.Halt.Length > 0 ? "Trading stopped" : quote.IsHot ? "Craze" : Words.KindName(quote)) + held,
                Value = Words.Price(quote.Price, quote), Tap = kit.Go("Open", "Open " + quote.Name, "company:" + quote.Id),
            });
            if (quote.Kind == AssetKind.Bond)
            {
                row.Detail = Words.KindName(quote) + " \u00B7 Ends " + quote.Ends.Words + held;
                row.Note = Words.Percent(quote.Yield) + " a year";
                row.NoteTone = Tone.Quiet;
                return;
            }
            if (quote.Kind == AssetKind.Future) row.Detail = "Until " + quote.Ends.Words + held;
            if (quote.Kind == AssetKind.Currency) row.Detail = quote.PricedPer + " \u00B7 Interest " + Words.Signed(quote.Yield) + held;
            row.Note = Words.Move(month ? quote.MonthChange : quote.Change) + (month ? " in a month" : "");
            row.NoteTone = Words.ToneOf(month ? quote.MonthChange : quote.Change);
        }

        // ---- Charts -----------------------------------------------------------------------------------------

        /// <summary>What the charts cover now.</summary>
        public ChartRange Range => _range;

        /// <summary>How far the price charts are slid to a side: the one on a company's page, the large one and the one on the desk.</summary>
        /// <param name="id">What is on the chart.</param>
        public ChartSlide Slide(string id) => _slide.For(id + " " + _range);

        private readonly ChartSlide _slide = new ChartSlide();

        /// <param name="last">Opens the large chart, or its tools.</param>
        private void AddRanges(Page page, PageButton last, bool aroundTheClock)
        {
            var ranges = page.Add("range", new ChipsItem());
            AddRanges(ranges, aroundTheClock);
            ranges.Choices.Add(last);
        }

        /// <summary>The buttons for how much time the charts cover.</summary>
        public void AddRanges(ChipsItem ranges, bool aroundTheClock)
        {
            (string, ChartRange, string) week = ("1W", ChartRange.Week, "Chart of one week");
            foreach ((string label, ChartRange range, string spoken) in new[]
            {
                ("1D", ChartRange.Day, "Chart of one day"), aroundTheClock ? ("4D", ChartRange.TenDays, "Chart of four days in half hours") : week,
                aroundTheClock ? week : ("10D", ChartRange.TenDays, "Chart of ten trading days in half hours"), ("1M", ChartRange.Month, "Chart of one month"), ("3M", ChartRange.Quarter, "Chart of three months"), ("1Y", ChartRange.Year, "Chart of one year"),
                ("All", ChartRange.All, "Chart of all time"),
            })
            {
                ChartRange target = range;
                PageButton chip = PageButton.Do(label, spoken, () => { _range = target; return ""; });
                chip.Selected = _range == range;
                ranges.Choices.Add(chip);
            }
        }

        /// <param name="id">A company, or empty for the whole market.</param>
        public async Task AddChartAsync(Page page, string id)
        {
            string name = "All companies";
            CandleSeries candles;
            PositionView? own = null;
            if (id.Length == 0) candles = (await _kit.Game.GetMarketAsync()).IndexCandles;
            else
            {
                CompanyView company = (await _kit.Game.GetCompanyAsync(id))!;
                name = company.Quote.Name;
                candles = company.Candles;
                own = (await _kit.Game.GetPortfolioAsync()).Positions.Find(item => item.Quote.Id == id);
            }
            page.Title = name;
            page.Subtitle = "Turn your iPhone for more room";
            AddRanges(page, _kit.Sheet("Tools", "Choose what the chart draws over the prices", "tools:" + id), candles.AroundTheClock);
            ChartRange range = _range;
            ChartStudy study = ChartScreens.Study(candles, range, _kit.Settings.Tools);
            ChartSlide slide = Slide(id);
            page.Add("chart", new ChartItem { Fills = true, Slide = slide, Draw = (width, height, text) => ChartScreens.Price(name, range, study, width, height, text, false, own, slide.By) });
            string latest = ToolWords.Latest(study);
            if (latest.Length > 0) page.Text("says", latest);
        }

        // ---- One company ------------------------------------------------------------------------------------

        public async Task AddCompanyAsync(Page page, string id)
        {
            CompanyView? found = await _kit.Game.GetCompanyAsync(id);
            if (found == null)
            {
                page.Title = "Not found";
                page.Text("gone", "There is nothing by this name on the exchange any more.");
                return;
            }
            CompanyView company = found;
            PortfolioView mine = await _kit.Game.GetPortfolioAsync();
            QuoteView quote = company.Quote;
            page.Title = quote.Name;
            page.Subtitle = company.Business.Length == 0 ? quote.Ticker : quote.Ticker + " \u00B7 " + company.Business;
            page.Add("price", new HeroItem
            {
                Stays = true, Label = quote.IsCoin ? "Price of one" : "Price", Value = Words.Price(quote.Price, quote), Change = Words.Move(quote.Change) + " today", ChangeTone = Words.ToneOf(quote.Change), Picture = quote.Kind == AssetKind.Share ? _kit.Look.Building(id, quote.Sector) : "",
                Note = quote.IsWild ? "Wild: crazes form around it" : Words.KindName(quote),
            });
            PositionView? position = mine.Positions.Find(item => item.Quote.Id == id);
            if (position != null) AddOwned(page, quote, position);
            if (quote.Kind == AssetKind.Share) _deals.AddControl(page, id, company, mine.HasAccount);
            AddHalt(page, _kit, quote);
            if (quote.IsHot)
            {
                var hot = page.Add("craze", new CardItem { Kind = CardKind.Alert, Title = "There is a craze around this share", Detail = "It can climb for weeks. It can also lose half its value in one morning, with no warning." });
                hot.Actions.Add(_kit.Term("craze"));
            }
            if (quote.Multiple != 1)
            {
                var daily = page.Add("daily", new CardItem { Kind = CardKind.Alert, Title = "Made for a single day", Detail = quote.Multiple < 0 ? "It gains when prices fall and loses when they rise. Prices rise more often than they fall, so it tends to lose over the years."
                    : "It moves " + quote.Multiple + " times as far each day, both ways. When prices swing up and down, it loses value even if they end where they began." });
                daily.Actions.Add(_kit.Term("daily_fund"));
            }
            ChartRange range = _range;
            ChartStudy study = ChartScreens.Study(company.Candles, range, ChartScreens.Plain);
            ChartSlide slide = Slide(id);
            page.Add("chart", new ChartItem { Slide = slide, Draw = (width, height, text) => ChartScreens.Everyday(quote.Name, range, study, width, height, text, position, slide.By) });
            AddRanges(page, _kit.Go("Larger", "Open the large chart", "chart:" + id), quote.IsCoin);
            if (quote.Setup != SetupKind.None)
                page.Add("setup", new RowItem { Icon = "economy", Title = "Chart traders saw a sign", Detail = Words.SetupName(quote), Tap = _kit.Sheet("Open", "How chart traders trade this", "term:chart_setup") });
            await Desk.AddRowsAsync(page, quote);

            if (position != null)
            {
                page.Heading("Your position", _kit.Go("Journal", "Open the trade journal", "journal"));
                if (quote.IsContract) _contracts.AddPosition(page, position);
                else page.Add("position", new FiguresItem()
                    .Add(position.Shares > 0 ? "Worth now" : "To buy back", Words.Money(position.Value))
                    .Add(position.Shares > 0 ? "You paid" : "You got", Words.Money(position.Cost), _kit.Term("cost_basis"))
                    .Add("Average price", Words.Price(position.AveragePrice, quote))
                    .Add("Gain or loss", Words.Money(Words.Size(position.Gain)), _kit.Term("gain"), Words.ToneOf(position.Gain))
                    .Add("Part held over a year", Words.Money(position.LongTermGain), _kit.Term("long_term")));
            }
            foreach (OrderView order in mine.Orders)
            {
                if (order.CompanyId == id) PortfolioScreens.AddOrder(page, _kit, order);
            }
            _options.AddRows(page, mine, quote);
            foreach ((int firm, string name, long shares) in company.HeldByFirms)
            {
                bool isFund = firm == GameWorld.FundNumber, isShort = shares < 0;
                page.Add("held " + firm, new RowItem
                {
                    Icon = isFund ? "hedgefund" : "companies", Title = name + (isShort ? " is short " : " owns ") + Words.Units(shares, quote), Detail = isFund ? "Your hedge fund" : "One of your businesses", Value = Words.Money(quote.Cost(quote.Price, Math.Abs(shares))),
                    Tap = _kit.Sheet(isShort ? "Buy back" : "Sell", isShort ? "Buy back what " + name + " sold short" : "Sell what " + name + " owns", "order:" + id + (isShort ? ":cover:" : ":sell:") + firm),
                });
            }

            if (company.State != CompanyState.Failed && company.State != CompanyState.Bought && !quote.IsDead) await AlertScreens.AddRowAsync(page, _kit, id, quote.Name);
            if (company.Story != null) _stories.Add(page, company.Story);
            if (company.Fund != null) AddFund(page, company, company.Fund);
            else if (company.Bond != null) AddBond(page, company, company.Bond);
            else if (company.Contract != null) _contracts.Add(page, company, company.Contract);
            else if (company.Coin != null) _coins.Add(page, company, company.Coin);
            else AddBusiness(page, id, company);
            page.Text("note", quote.IsCoin ? Words.CoinDisclaimer : Words.Disclaimer);
            AddFooter(page, company, mine);
        }

        /// <summary>How much of it the player has, right under the price, so that a trade that went through shows at once.</summary>
        private static void AddOwned(Page page, QuoteView quote, PositionView position)
        {
            string many = Words.Units(position.Shares, quote);
            page.Add("owned", new RowItem
            {
                Icon = "portfolio", Title = position.Shares < 0 ? "You are short " + many : (quote.IsContract ? "You hold " : "You own ") + many,
                Detail = (quote.IsContract ? "Gain or loss" : position.Shares > 0 ? "Worth now" : "To buy back") + ", average price " + Words.Price(position.AveragePrice, quote),
                Value = Words.Money(quote.IsContract ? position.Gain : position.Value),
                Note = quote.IsContract ? "" : Words.Money(Words.Size(position.Gain)) + (position.Gain < Money.Zero ? " loss" : " gain"), NoteTone = Words.ToneOf(position.Gain),
            });
        }

        /// <summary>The buttons to buy and sell, for whatever can be done now.</summary>
        public async Task AddFooterAsync(Page page, CompanyView company) => AddFooter(page, company, await _kit.Game.GetPortfolioAsync());

        private void AddFooter(Page page, CompanyView company, PortfolioView mine)
        {
            QuoteView quote = company.Quote;
            if (company.State == CompanyState.Failed || company.State == CompanyState.Bought || quote.IsDead) return;
            // Without borrowing turned on, the button leads to what it takes, so that nobody has to know where that is.
            if (quote.Held == 0 && (quote.IsContract || mine.Margin || company.SharesToBorrow > 0)) page.Footer.Add(Trade(quote, TradeSide.Short, ButtonStyle.Second));
            if (quote.Held > 0) page.Footer.Add(Trade(quote, TradeSide.Sell, ButtonStyle.Second));
            page.Footer.Add(quote.Held < 0 ? Trade(quote, TradeSide.Cover, ButtonStyle.Main) : Trade(quote, TradeSide.Buy, ButtonStyle.Main));
        }

        /// <summary>Says that trading is stopped, and that a price the player pushed there does not count yet.</summary>
        private static void AddHalt(Page page, ScreenKit kit, QuoteView quote)
        {
            if (quote.NotOpenYet) page.Add("halt", new CardItem { Kind = CardKind.Alert, Title = "Not trading yet", Detail = quote.Halt });
            else if (quote.Halt.Length > 0) page.Add("halt", new CardItem { Kind = CardKind.Alert, Title = "Trading is stopped", Detail = quote.Halt }).Actions.Add(kit.Term("halt"));
            if (quote.CountsAs != 0 && quote.Held != 0)
                page.Text("counts-as", "Large orders of your own moved this price. Until it has held for about two weeks, your broker and your net worth count " + Words.Price(quote.CountsAs) + " a share.");
        }

        private void AddBookRow(Page page, string id) =>
            page.Add("book", new RowItem { Title = "Buyers and sellers", Detail = "Orders waiting for a price", Tap = _kit.Sheet("Open", "Show waiting orders of other traders", "book:" + id) });

        private void AddBusiness(Page page, string id, CompanyView company)
        {
            page.Heading("Key figures");
            page.Add("figures", new FiguresItem()
                .Add("Company worth", Words.Short(company.Quote.Worth), _kit.Term("company_worth"))
                .Add("Total shares", Words.Number(company.Shares), _kit.Term("total_shares"))
                .Add("Price to profit", company.PriceToProfit <= Fix.Zero ? "No profit" : Words.Times(company.PriceToProfit), _kit.Term("price_to_profit"))
                .Add("Dividend yield", company.Dividend == 0 ? "None" : Words.Percent(company.DividendYield, "0.0#") + " a year", _kit.Term("dividend_yield"))
                .Add("Dividend", company.Dividend == 0 ? "None" : Words.Price(company.Dividend, true) + " a quarter", _kit.Term("dividend"))
                .Add("Lowest this year", Words.Price(company.YearLow), _kit.Term("year_range"))
                .Add("Highest this year", Words.Price(company.YearHigh), _kit.Term("year_range"))
                .Add("Traded today", Words.Number(company.VolumeToday), _kit.Term("volume"))
                .Add("On a normal day", Words.Number(company.NormalVolume), _kit.Term("volume"))
                .Add("Next results", company.NextReport.Words, _kit.Term("results"))
                .Add("Next dividend", company.Dividend == 0 ? "None" : company.NextDividend.Words, _kit.Term("dividend"))
                .Add("Credit rating", Words.RatingName(company.Rating), _kit.Term("rating")));
            if (company.BondId.Length > 0) page.Add("bond", new RowItem { Title = "Lend to this company", Detail = "It has a bond on the exchange", Tap = _kit.Go("Open", "Open the bond", "company:" + company.BondId) });
            AddBookRow(page, id);
            GoodsScreens.AddLinks(page, _kit, company);
            AddOwners(page, company);

            page.Heading("Results");
            if (company.Statements.Count > 0)
                page.Add("sheet", new RowItem { Title = "Profit and loss sheet", Detail = "Every line, by quarter or by year", Tap = _kit.Go("Open", "Open the profit and loss sheet", "sheet:" + id) });
            for (int i = 0; i < Math.Min(StatementsShown, company.Statements.Count); i++)
            {
                Statement q = company.Statements[i];
                bool better = q.Profit >= q.ExpectedProfit;
                page.Add("results " + q.Year + " " + q.Quarter, new RowItem
                {
                    Title = "Quarter " + q.Quarter + " of " + q.Year, Detail = "Sales " + Words.Short(q.Revenue), Value = Words.Short(q.Profit) + " profit",
                    Note = Beat(q), NoteTone = q.Profit == q.ExpectedProfit ? Tone.Quiet : better ? Tone.Up : Tone.Down,
                    Tap = _kit.Sheet("Open", "Open these results", "statement:" + id + ":" + q.Year + "-" + q.Quarter),
                });
            }
        }

        /// <summary>Everyone who owns more than 5%, and the way to all others.</summary>
        private void AddOwners(Page page, CompanyView company)
        {
            if (!company.ShowsOwners) return;
            page.Heading("Who owns more than 5%");
            if (company.Owners.Count == 0) page.Text("no-owners", "Nobody owns more than 5% of this company.");
            foreach (BigOwnerView owner in company.Owners)
            {
                string number = owner.Number.ToString(CultureInfo.InvariantCulture);
                (string icon, string detail, string to) = owner.Kind switch
                {
                    BigOwnerKind.You => ("profile", "Your own shares", ""),
                    BigOwnerKind.YouTogether => ("profile", "With your businesses, trusts and hedge fund", ""),
                    BigOwnerKind.YourBusiness => ("companies", "One of your businesses", "firm:" + number),
                    BigOwnerKind.YourTrust => ("savings", "One of your trusts", "trust:" + number),
                    BigOwnerKind.YourFund => ("hedgefund", "Your hedge fund", "myfund"),
                    BigOwnerKind.HedgeFund => ("hedgefund", "Hedge fund of " + owner.About, "hedgefund:" + number),
                    BigOwnerKind.Person => ("profile", owner.About == company.Quote.Name ? "Built a fortune with this company" : "Fortune from " + owner.About, "rich:" + number),
                    BigOwnerKind.CentralBank => ("economy", "From a rescue. It sells these shares bit by bit", "reserve"),
                    BigOwnerKind.IndexFund => ("market", "A fund that anyone can buy", "company:" + owner.Id),
                    _ => ("profile", "", ""),
                };
                page.Add("owner " + (int)owner.Kind + " " + number, new RowItem
                {
                    Icon = icon, Title = owner.Name, Detail = detail, Value = Words.Percent(owner.Part), Note = Words.Short(owner.Value), NoteTone = Tone.Quiet,
                    Tap = to.Length == 0 ? null : _kit.Go("Open", "Open " + owner.Name, to),
                });
            }
            if (company.Owners.Count > 0) page.Text("other-owners", "Everyone else owns " + Words.Percent(company.EveryoneElse) + ", each of them 5% or less.");
            if (_kit.Game.HasInvestors) Investors.AddTradersRow(page, company.Quote);
        }

        private void AddFund(Page page, CompanyView company, FundView fund)
        {
            if (fund.IsMade) ManagerScreens.AddMaker(page, _kit, company.Quote, fund);
            if (fund.HasEnded) return;
            page.Heading("Key figures");
            var figures = page.Add("figures", new FiguresItem()
                .Add("Yearly fee", Words.Percent(fund.Fee, "0.0##"), _kit.Term("fund_fee"))
                .Add("Worth of what is inside", Words.Price(fund.Value), _kit.Term("fund_value")));
            if (fund.PaysOut)
            {
                bool interest = fund.Kind != FundKind.Shares;
                figures.Add("Pays out", "About " + Words.Percent(fund.Income) + " a year", _kit.Term(interest ? "bond_yield" : "dividend_yield")).Add("Next payout", fund.NextPayout.Words)
                    .Add("Built up for it", Words.Price(fund.Collected) + " a share", _kit.Term("dividend"));
            }
            figures.Add("Fund size", Words.Short(company.Quote.Worth))
                .Add("Lowest this year", Words.Price(company.YearLow), _kit.Term("year_range")).Add("Highest this year", Words.Price(company.YearHigh), _kit.Term("year_range"))
                .Add("Traded today", Words.Number(company.VolumeToday), _kit.Term("volume")).Add("On a normal day", Words.Number(company.NormalVolume), _kit.Term("volume"));
            AddBookRow(page, company.Quote.Id);

            page.Heading("What is inside");
            if (fund.Kind == FundKind.Gold) page.Text("inside", "Gold bars in a vault. A little is sold each day to pay the fee.");
            else if (fund.Kind == FundKind.GovernmentBonds) page.Text("inside", "Hundreds of government bonds that end at different times. New ones are bought as old ones end.");
            else if (fund.Kind == FundKind.CompanyBonds) page.Text("inside", "Bonds of hundreds of companies. If one cannot pay, the fund loses a little, not everything.");
            if (fund.Companies == 0) return;
            if (fund.IsMade)
            {
                foreach (FundPart part in fund.Largest) ManagerScreens.AddPart(page, _kit, part);
                page.Text("inside-count", (fund.Companies > fund.Largest.Count ? "And " + Words.Count(fund.Companies - fund.Largest.Count, "smaller part") + ". " : "") + "Its asset manager decides what is inside. The parts are set right again every quarter.");
                return;
            }
            foreach (FundPart part in fund.Largest)
            {
                page.Add("inside " + part.Id, new RowItem
                {
                    Title = part.Name, Value = Words.Percent(part.Share), Meter = Math.Min(1, (double)part.Share.ToDecimal()), Tap = _kit.Go("Open", "Open " + part.Name, "company:" + part.Id),
                });
            }
            page.Text("inside-count", (fund.Companies > fund.Largest.Count ? "And " + Words.Count(fund.Companies - fund.Largest.Count, "smaller company").Replace("companys", "companies") + ". " : "") + "The list is checked again every quarter.");
        }

        private void AddBond(Page page, CompanyView company, BondView bond)
        {
            QuoteView quote = company.Quote;
            page.Heading("What you get");
            page.Text("example", "One bond costs " + Words.Price(quote.Price) + ". " + bond.Issuer + (bond.PaymentsLeft > 1 ? " pays you " + Words.Price(bond.Payment, true) + " every six months, and $100 at the end." : " pays you a last " + Words.Price(bond.Payment, true) + " and $100 at the end."), Tone.Normal);
            page.Add("figures", new FiguresItem()
                .Add("Yearly return", Words.Percent(quote.Yield, "0.00"), _kit.Term("bond_yield")).Add("Interest", Words.Percent(bond.Interest, "0.00#"), _kit.Term("coupon"))
                .Add("Next interest", bond.NextPayment.Words, _kit.Term("coupon")).Add("Ends", bond.Ends.Words, _kit.Term("maturity"))
                .Add("Payments left", Words.Number(bond.PaymentsLeft)).Add("Interest built up", Words.Price(bond.BuiltUp), _kit.Term("built_up_interest"))
                .Add("Rating", bond.IssuerId.Length == 0 ? "Government" : Words.RatingName(bond.Rating), _kit.Term("rating"))
                .Add("Lowest this year", Words.Price(company.YearLow), _kit.Term("year_range")).Add("Highest this year", Words.Price(company.YearHigh), _kit.Term("year_range"))
                .Add("Traded today", Words.Number(company.VolumeToday), _kit.Term("volume")));
            page.Text("moves", bond.IssuerId.Length == 0 ? "If you keep it to the end, you know exactly what you get. If you sell early, the price depends on interest rates: it falls when they rise."
                : bond.Rating >= CreditRating.BB ? "Lenders see a real chance that this company cannot pay everything back. That is why it earns more."
                : "It earns more than a government bond, because a company can fail. If that happens, you get back only part of your money.");
            if (bond.IssuerId.Length > 0)
                page.Add("issuer", new RowItem { Title = bond.Issuer, Detail = "The company that owes you", Tap = _kit.Go("Open", "Open " + bond.Issuer, "company:" + bond.IssuerId) });
            AddBookRow(page, quote.Id);
        }

        private PageButton Trade(QuoteView quote, TradeSide side, ButtonStyle style) =>
            _kit.Sheet(Words.SideName(side), Words.SideName(side) + " " + quote.Name, "order:" + quote.Id + ":" + side.ToString().ToLowerInvariant(), style);

        private static string Beat(Statement q)
        {
            if (q.Profit == q.ExpectedProfit) return "As expected";
            return Words.Short(Words.Size(q.Profit - q.ExpectedProfit)) + (q.Profit > q.ExpectedProfit ? " above" : " below") + " forecast";
        }

        public async Task AddStatementAsync(Page page, string about)
        {
            string[] parts = about.Split(':');
            CompanyView company = (await _kit.Game.GetCompanyAsync(parts[0]))!;
            Statement? q = company.Statements.Find(item => item.Year + "-" + item.Quarter == parts[1]);
            page.Title = company.Quote.Name;
            if (q == null)
            {
                page.Text("gone", "These results are too old to be kept.");
                return;
            }
            page.Subtitle = "Quarter " + q.Quarter + " of " + q.Year + ", published " + q.Published.Words;
            page.Heading("Sales and profit");
            page.Add("profit", new FiguresItem()
                .Add("Sales", Words.Short(q.Revenue), _kit.Term("sales")).Add("Expected", Words.Short(q.ExpectedRevenue), _kit.Term("expected"))
                .Add("Profit", Words.Short(q.Profit), _kit.Term("profit")).Add("Expected", Words.Short(q.ExpectedProfit), _kit.Term("expected"))
                .Add("Profit per share", Words.Price(q.ProfitPerShare), _kit.Term("profit_per_share")).Add("Expected", Words.Price(q.ExpectedPerShare), _kit.Term("expected")));
            page.Heading("Where the sales went");
            FiguresItem costs = new FiguresItem().Add("Materials", Words.Short(q.Materials)).Add("Wages", Words.Short(q.Wages)).Add("Research", Words.Short(q.Research))
                .Add("Selling and other", Words.Short(q.Selling)).Add("Wear and tear", Words.Short(q.Depreciation)).Add("Interest", Words.Short(q.Interest)).Add("Tax", Words.Short(q.Tax));
            if (q.OneTime != Money.Zero) costs.Add("One-time costs", Words.Short(q.OneTime));
            page.Add("costs", costs);
            page.Heading("Cash");
            page.Add("cash", new FiguresItem().Add("From the business", Words.Short(q.OperatingCash)).Add("Invested", Words.Short(q.Invested))
                .Add("Dividends paid", Words.Short(q.Dividends)).Add(q.Buybacks < Money.Zero ? "New shares sold" : "Own shares bought", Words.Short(Words.Size(q.Buybacks))));
            page.Heading("What it has and owes");
            page.Add("balance", new FiguresItem().Add("Cash", Words.Short(q.Cash)).Add("Property", Words.Short(q.Property)).Add("Working money", Words.Short(q.WorkingCapital))
                .Add("Debt", Words.Short(q.Debt)).Add("Left for owners", Words.Short(q.Equity)));
        }

        public async Task AddBookAsync(Page page, string id)
        {
            CompanyView company = (await _kit.Game.GetCompanyAsync(id))!;
            page.Title = "Buyers and sellers";
            page.Subtitle = company.Quote.Name;
            page.Text("about", "Orders of other traders that wait for a price. The best ones come first. A market order trades with these.");
            AddLevels(page, "Selling", company.Sells, company.Quote);
            AddLevels(page, "Buying", company.Buys, company.Quote);
        }

        private static void AddLevels(Page page, string who, List<BookLevel> levels, QuoteView quote)
        {
            page.Heading(who);
            for (int i = 0; i < levels.Count; i++) page.Row(who + " " + i, Words.Lots(levels[i].Shares, quote), "", Words.Price(levels[i].Price, quote));
            if (levels.Count == 0) page.Text(who + " none", "Nobody right now.");
        }

        // ---- The economy ------------------------------------------------------------------------------------

        public async Task AddEconomyAsync(Page page)
        {
            page.Title = "The economy";
            MacroView macro = await _kit.Game.GetMacroAsync();
            page.Add("figures", new FiguresItem()
                .Add("Base rate", Words.Percent(macro.BaseRate, "0.00"), _kit.Term("base_rate")).Add("Inflation", Words.Percent(macro.Inflation), _kit.Term("inflation"))
                .Add("Unemployment", Words.Percent(macro.Unemployment), _kit.Term("unemployment")).Add("Growth", Words.Percent(macro.RealGrowth), _kit.Term("growth"))
                .Add("2-year interest", Words.Percent(macro.Yield2Year, "0.00")).Add("10-year interest", Words.Percent(macro.Yield10Year, "0.00")));
            await _events.AddRowAsync(page, true);
            page.Add("reserve", new RowItem { Title = "The Central Bank", Detail = "Its books, its loans, and companies it rescued", Tap = _kit.Go("Open", "Open the Central Bank", "reserve") });
            if ((await _kit.Game.GetCountriesAsync()).Count > 0) page.Add("countries", new RowItem { Title = "Other countries", Detail = "Their interest rates, prices and money", Tap = _kit.Go("Open", "Open other countries", "countries") });
            IReadOnlyList<PublishedFigure>[] lines =
            {
                await _kit.Game.GetPublishedAsync(MacroNewsKind.RateDecision), await _kit.Game.GetPublishedAsync(MacroNewsKind.Inflation), await _kit.Game.GetPublishedAsync(MacroNewsKind.Jobs),
            };
            GameDate today = (await _kit.Game.GetClockAsync()).Date;
            page.Add("chart", new ChartItem { Height = 300, Draw = (width, height, text) => ChartScreens.Economy(today, lines[0], lines[1], lines[2], width, height, text) });
            ContractScreens.AddExpected(page, _kit, await _kit.Game.GetMarketAsync(), quote => quote.Contract == Sim.Contracts.ContractKind.BaseRate);
            page.Heading("Latest");
            IReadOnlyList<NewsItem> news = await _kit.Game.GetNewsAsync(NewsGroup.Economy);
            int shown = 0;
            for (int i = 0; i < news.Count && shown < 8; i++)
            {
                if (news[i].Topic != NoticeTopic.Goods && news[i].Topic != NoticeTopic.Abroad) page.Row("news " + shown++, news[i].Text, news[i].Date.Words);
            }
            if (shown == 0) page.Text("no-news", "Nothing has been published yet.");
        }
    }
}
