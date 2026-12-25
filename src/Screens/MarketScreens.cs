using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;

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
        }

        private readonly ScreenKit _kit;
        private ChartRange _range = ChartRange.Year;
        private Order _order;
        private string _search = "";

        public MarketScreens(ScreenKit kit) { _kit = kit; }

        public void Reset()
        {
            _order = Order.Largest;
            _search = "";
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
                Note = market.Open ? "Open until 17:00" : "Closed. Opens at 9:00 on weekdays", Tap = _kit.Go("Chart", "Open the large chart", "chart:"),
                Line = Closes(market.IndexCandles, ChartRange.Year), LineWords = "Line of the index over the past year",
            });
            page.Add("economy", new RowItem { Icon = "economy", Title = "The economy", Detail = "Rates, prices, jobs and growth", Tap = _kit.Go("Open", "Open the economy", "economy") });

            page.Heading("Companies");
            page.Add("search", new FieldItem { Hint = "Find a company", Value = _search, Typed = text => _search = text, Refreshes = true });
            var sort = page.Add("order", new ChipsItem());
            foreach ((Order order, string label, string spoken) in new[]
            {
                (Order.Largest, "Largest", "Largest first"), (Order.Rising, "Up today", "Biggest rise today first"), (Order.Falling, "Down today", "Biggest fall today first"),
                (Order.Month, "Up this month", "Biggest rise this month first"), (Order.Wild, "Wild", "Only shares that crazes form around"), (Order.Mine, "Mine", "Only companies you own"),
            })
            {
                Order target = order;
                PageButton chip = PageButton.Do(label, spoken, () => { _order = target; return ""; });
                chip.Selected = _order == order;
                sort.Choices.Add(chip);
            }
            if (_order == Order.Wild)
                page.Text("wild", "Now and then everyone wants one of these. They can multiply in weeks, and lose half in one morning.");
            List<QuoteView> found = Find(market.Quotes);
            foreach (QuoteView quote in found) AddQuote(page, _kit, quote, _order == Order.Month || _order == Order.Wild);
            if (found.Count == 0) page.Text("none", _search.Length > 0 ? "No company matches that." : "You do not own any shares yet.");
            page.Text("note", Words.Disclaimer);
        }

        private List<QuoteView> Find(List<QuoteView> quotes)
        {
            string wanted = _search.Trim();
            List<QuoteView> found = quotes.FindAll(quote => (_order != Order.Wild || quote.IsWild) && (_order != Order.Mine || quote.Held != 0)
                && (wanted.Length == 0 || Has(quote.Name, wanted) || Has(quote.Ticker, wanted) || Has(Words.SectorName(quote.Sector), wanted)));
            found.Sort((a, b) =>
            {
                int order = _order == Order.Rising ? b.Change.CompareTo(a.Change) : _order == Order.Falling ? a.Change.CompareTo(b.Change)
                    : _order == Order.Month || _order == Order.Wild ? b.MonthChange.CompareTo(a.MonthChange) : b.Worth.CompareTo(a.Worth);
                return order != 0 ? order : string.CompareOrdinal(a.Name, b.Name);
            });
            return found;
        }

        private static bool Has(string text, string wanted) => text.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0;

        private static void AddQuote(Page page, ScreenKit kit, QuoteView quote, bool month) => page.Add("quote " + quote.Id, new RowItem
        {
            Title = quote.Name,
            Detail = quote.Ticker + " \u00B7 " + (quote.IsHot ? "Craze" : Words.SectorName(quote.Sector))
                + (quote.Held == 0 ? "" : quote.Held > 0 ? " \u00B7 You own " + Words.Number(quote.Held) : " \u00B7 Short " + Words.Number(-quote.Held)),
            Value = Words.Price(quote.Price), Note = Words.Move(month ? quote.MonthChange : quote.Change) + (month ? " in a month" : ""),
            NoteTone = Words.ToneOf(month ? quote.MonthChange : quote.Change), Tap = kit.Go("Open", "Open " + quote.Name, "company:" + quote.Id),
        });

        // ---- Charts -----------------------------------------------------------------------------------------

        private static List<double> Closes(CandleSeries series, ChartRange range)
        {
            var line = new List<double>();
            foreach (Candle candle in series.For(range)) line.Add(candle.Close / 10000.0);
            return line;
        }

        private void AddRanges(Page page)
        {
            var ranges = page.Add("range", new ChipsItem());
            foreach ((string label, ChartRange range, string spoken) in new[]
            {
                ("1D", ChartRange.Day, "Chart of one day"), ("1W", ChartRange.Week, "Chart of one week"), ("1M", ChartRange.Month, "Chart of one month"), ("1Y", ChartRange.Year, "Chart of one year"),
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
            if (id.Length == 0) candles = (await _kit.Game.GetMarketAsync()).IndexCandles;
            else
            {
                CompanyView company = (await _kit.Game.GetCompanyAsync(id))!;
                name = company.Quote.Name;
                candles = company.Candles;
            }
            page.Title = name;
            page.Subtitle = "Turn your iPhone for more room";
            AddRanges(page);
            ChartRange range = _range;
            page.Add("chart", new ChartItem { Fills = true, Draw = (width, height, text) => ChartScreens.Price(name, candles, range, width, height, text) });
        }

        // ---- One company ------------------------------------------------------------------------------------

        public async Task AddCompanyAsync(Page page, string id)
        {
            CompanyView company = (await _kit.Game.GetCompanyAsync(id))!;
            PortfolioView mine = await _kit.Game.GetPortfolioAsync();
            QuoteView quote = company.Quote;
            page.Title = quote.Name;
            page.Subtitle = quote.Ticker + " \u00B7 " + company.Business;
            page.Add("price", new HeroItem
            {
                Label = "Price", Value = Words.Price(quote.Price), Change = Words.Move(quote.Change) + " today", ChangeTone = Words.ToneOf(quote.Change), Picture = _kit.Look.Building(id),
                Note = quote.IsWild ? "Wild: crazes form around it" : Words.SectorName(quote.Sector),
            });
            if (quote.IsHot)
            {
                var hot = page.Add("craze", new CardItem { Kind = CardKind.Alert, Title = "There is a craze around this share", Detail = "It can climb for weeks. It can also lose half its value in one morning, with no warning." });
                hot.Actions.Add(_kit.Term("craze"));
            }
            ChartRange range = _range;
            page.Add("chart", new ChartItem
            {
                Draw = (width, height, text) => ChartScreens.Everyday(quote.Name, company.Candles, range, width, height, text), Tap = _kit.Go("Large chart", "Open the large chart", "chart:" + id),
            });
            AddRanges(page);

            PositionView? position = mine.Positions.Find(item => item.Quote.Id == id);
            if (position != null)
            {
                page.Heading(position.Shares > 0 ? "You own " + Words.Shares(position.Shares) : "You are short " + Words.Shares(position.Shares), _kit.Go("Journal", "Open the trade journal", "journal"));
                page.Add("position", new FiguresItem()
                    .Add(position.Shares > 0 ? "Worth now" : "To buy back", Words.Money(position.Value))
                    .Add(position.Shares > 0 ? "You paid" : "You got", Words.Money(position.Cost), _kit.Term("cost_basis"))
                    .Add("Gain or loss", Words.Money(Words.Size(position.Gain)), _kit.Term("gain"), Words.ToneOf(position.Gain))
                    .Add("Part held over a year", Words.Money(position.LongTermGain), _kit.Term("long_term")));
            }
            foreach (OrderView order in mine.Orders)
            {
                if (order.CompanyId == id) PortfolioScreens.AddOrder(page, _kit, order);
            }

            page.Heading("Key figures");
            page.Add("figures", new FiguresItem()
                .Add("Company worth", Words.Short(quote.Worth), _kit.Term("company_worth"))
                .Add("Price to profit", company.PriceToProfit <= Fix.Zero ? "No profit" : Words.Times(company.PriceToProfit), _kit.Term("price_to_profit"))
                .Add("Dividend yield", company.Dividend == 0 ? "None" : Words.Percent(company.DividendYield, "0.0#") + " a year", _kit.Term("dividend_yield"))
                .Add("Dividend", company.Dividend == 0 ? "None" : Words.Price(company.Dividend, true) + " a quarter", _kit.Term("dividend"))
                .Add("Lowest this year", Words.Price(company.YearLow), _kit.Term("year_range"))
                .Add("Highest this year", Words.Price(company.YearHigh), _kit.Term("year_range"))
                .Add("Traded today", Words.Number(company.VolumeToday), _kit.Term("volume"))
                .Add("On a normal day", Words.Number(company.NormalVolume), _kit.Term("volume"))
                .Add("Next results", company.NextReport.Words, _kit.Term("results"))
                .Add("Next dividend", company.Dividend == 0 ? "None" : company.NextDividend.Words, _kit.Term("dividend")));
            page.Add("book", new RowItem { Title = "Buyers and sellers", Detail = "Orders waiting for a price", Tap = _kit.Sheet("Open", "Show waiting orders of other traders", "book:" + id) });

            page.Heading("Results");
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
            page.Text("note", Words.Disclaimer);
            if (quote.Held >= 0 && quote.Held == 0 && mine.HasAccount && mine.Margin) page.Footer.Add(Trade(quote, TradeSide.Short, ButtonStyle.Second));
            if (quote.Held > 0) page.Footer.Add(Trade(quote, TradeSide.Sell, ButtonStyle.Second));
            page.Footer.Add(quote.Held < 0 ? Trade(quote, TradeSide.Cover, ButtonStyle.Main) : Trade(quote, TradeSide.Buy, ButtonStyle.Main));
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
            page.Add("costs", new FiguresItem().Add("Materials", Words.Short(q.Materials)).Add("Wages", Words.Short(q.Wages)).Add("Research", Words.Short(q.Research))
                .Add("Selling and other", Words.Short(q.Selling)).Add("Wear and tear", Words.Short(q.Depreciation)).Add("Interest", Words.Short(q.Interest)).Add("Tax", Words.Short(q.Tax)));
            page.Heading("Cash");
            page.Add("cash", new FiguresItem().Add("From the business", Words.Short(q.OperatingCash)).Add("Invested", Words.Short(q.Invested))
                .Add("Dividends paid", Words.Short(q.Dividends)).Add("Own shares bought", Words.Short(q.Buybacks)));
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
            AddLevels(page, "Selling", company.Sells);
            AddLevels(page, "Buying", company.Buys);
        }

        private static void AddLevels(Page page, string who, List<BookLevel> levels)
        {
            page.Heading(who);
            for (int i = 0; i < levels.Count; i++) page.Row(who + " " + i, Words.Shares(levels[i].Shares), "", Words.Price(levels[i].Price));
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
            IReadOnlyList<PublishedFigure>[] lines =
            {
                await _kit.Game.GetPublishedAsync(MacroNewsKind.RateDecision), await _kit.Game.GetPublishedAsync(MacroNewsKind.Inflation), await _kit.Game.GetPublishedAsync(MacroNewsKind.Jobs),
            };
            GameDate today = (await _kit.Game.GetClockAsync()).Date;
            page.Add("chart", new ChartItem { Height = 300, Draw = (width, height, text) => ChartScreens.Economy(today, lines[0], lines[1], lines[2], width, height, text) });
            page.Heading("Latest");
            IReadOnlyList<NewsItem> news = await _kit.Game.GetNewsAsync(NewsGroup.Economy);
            for (int i = 0; i < Math.Min(8, news.Count); i++) page.Row("news " + i, news[i].Text, news[i].Date.Words);
            if (news.Count == 0) page.Text("no-news", "Nothing has been published yet.");
        }
    }
}
