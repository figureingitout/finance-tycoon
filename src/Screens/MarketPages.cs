using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>The plain test screens for shares: the market list, one company with its order form, and the portfolio.</summary>
    internal sealed class MarketPages
    {
        private const int StatementsShown = 8;
        private const int TradesShown = 20;

        private enum Sorting
        {
            Size = 0,
            Rising = 1,
            Falling = 2,
            Name = 3,
        }

        private string _company = "";
        private ChartRange _range = ChartRange.Year;
        private Sorting _sorting;
        private string _shares = "10";
        private string _price = "";
        private TradeType _type = TradeType.Market;
        private bool _lasting;

        public void Reset()
        {
            _company = "";
            _shares = "10";
            _price = "";
            _type = TradeType.Market;
        }

        // ---- The market ------------------------------------------------------------------------------------

        public async Task AddMarketAsync(Page page, IGameService game)
        {
            MarketView market = await game.GetMarketAsync();
            if (!market.Exists)
            {
                page.Text("no-market", "This run has no stock market.");
                return;
            }
            CompanyView? company = _company.Length == 0 ? null : await game.GetCompanyAsync(_company);
            if (company != null)
            {
                await AddCompanyAsync(page, game, company, market.Open);
                return;
            }

            page.Heading("All companies " + Points(market.Index));
            page.Text("index", Move(Fix.Ratio(market.Index - market.IndexBefore, market.IndexBefore)) + " since the last close",
                market.Open ? "The market is open until 17:00." : "The market is closed. It opens at 9:00 on weekdays.");
            AddChart(page, "index", "All companies", market.IndexCandles);
            PageItem sort = page.Text("sort", "Sorted by " + _sorting.ToString().ToLowerInvariant());
            foreach (Sorting way in new[] { Sorting.Size, Sorting.Rising, Sorting.Falling, Sorting.Name })
                sort.Buttons.Add(Button(way.ToString(), "Sort by " + way, () => { _sorting = way; return "Sorted by " + way.ToString().ToLowerInvariant() + "."; }));
            foreach (QuoteView quote in Sorted(market.Quotes))
            {
                page.Text("quote " + quote.Id, quote.Name + "  " + Price(quote.Price) + "  " + Move(quote.Change),
                    quote.Ticker + ", " + SectorName(quote.Sector) + ", worth " + Short(quote.Worth) + (quote.Held == 0 ? "" : "\nYou " + (quote.Held > 0 ? "own " : "are short ") + Count(Math.Abs(quote.Held))))
                    .Buttons.Add(Open(quote));
            }
            AddNote(page);
        }

        private List<QuoteView> Sorted(List<QuoteView> quotes)
        {
            var sorted = new List<QuoteView>(quotes);
            sorted.Sort((a, b) =>
            {
                int order = _sorting == Sorting.Size ? b.Worth.CompareTo(a.Worth) : _sorting == Sorting.Rising ? b.Change.CompareTo(a.Change)
                    : _sorting == Sorting.Falling ? a.Change.CompareTo(b.Change) : 0;
                return order != 0 ? order : string.CompareOrdinal(a.Name, b.Name);
            });
            return sorted;
        }

        private PageButton Open(QuoteView quote) => Button("Open", "Open " + quote.Name, () =>
        {
            _company = quote.Id;
            _price = "";
            return "Showing " + quote.Name + ".";
        });

        private void AddChart(Page page, string key, string name, CandleSeries candles)
        {
            page.Text("chart " + key, "").Chart = (width, height, text) => ChartScreens.Price(name, candles, _range, width, height, text);
            PageItem ranges = page.Text("range " + key, "");
            foreach ((string label, ChartRange range, string spoken) in new[]
            {
                ("1D", ChartRange.Day, "one day"), ("1W", ChartRange.Week, "one week"), ("1M", ChartRange.Month, "one month"), ("1Y", ChartRange.Year, "one year"),
            })
                ranges.Buttons.Add(Button(label, "Chart of " + spoken, () => { _range = range; return "Showing " + spoken + "."; }));
        }

        // ---- One company -----------------------------------------------------------------------------------

        private async Task AddCompanyAsync(Page page, IGameService game, CompanyView company, bool open)
        {
            QuoteView quote = company.Quote;
            page.Subject = quote.Id;
            page.Heading(quote.Name + " (" + quote.Ticker + ")");
            page.Text("price", Price(quote.Price) + "  " + Move(quote.Change), company.Business + "\n" + SectorName(quote.Sector))
                .Buttons.Add(Button("All companies", "Back to all companies", () => { _company = ""; return "Showing all companies."; }));
            AddChart(page, quote.Id, quote.Name, company.Candles);
            await AddOrderFormAsync(page, game, company, open);

            page.Heading("Key figures");
            page.Text("figures", "Worth " + Short(quote.Worth), "Price is " + (company.PriceToProfit <= Fix.Zero ? "not covered by any profit" : Number(company.PriceToProfit, "0.0") + " times a year of profit")
                + "\nDividend " + (company.Dividend == 0 ? "none" : Price(company.Dividend, 4) + " a quarter, " + Percent(company.DividendYield) + " a year, next on " + company.NextDividend)
                + "\nPast year from " + Price(company.YearLow) + " to " + Price(company.YearHigh)
                + "\nTraded today " + Count(company.VolumeToday) + ", normal day " + Count(company.NormalVolume)
                + "\nNext results on " + company.NextReport);
            page.Text("book", "Waiting orders", Book("Sellers", company.Sells) + "\n" + Book("Buyers", company.Buys));

            page.Heading("Results");
            for (int i = 0; i < Math.Min(StatementsShown, company.Statements.Count); i++) AddStatement(page, company.Statements[i], i == 0);
            AddNote(page);
        }

        private static string Book(string who, List<BookLevel> levels)
        {
            if (levels.Count == 0) return who + ": none";
            var parts = new List<string>();
            foreach (BookLevel level in levels) parts.Add(level.Shares.ToString("N0", CultureInfo.InvariantCulture) + " at " + Price(level.Price));
            return who + ": " + string.Join(", ", parts);
        }

        private static void AddStatement(Page page, Statement q, bool full)
        {
            string detail = "Profit " + Short(q.Profit) + ", " + Price(q.ProfitPerShare) + " a share. Expected " + Price(q.ExpectedPerShare) + ".";
            if (full)
            {
                detail += "\nMaterials " + Short(q.Materials) + ", wages " + Short(q.Wages) + ", research " + Short(q.Research) + ", selling and other " + Short(q.Selling)
                    + "\nWear and tear " + Short(q.Depreciation) + ", interest " + Short(q.Interest) + ", tax " + Short(q.Tax)
                    + "\nCash from the business " + Short(q.OperatingCash) + ", invested " + Short(q.Invested) + ", dividends " + Short(q.Dividends) + ", own shares bought " + Short(q.Buybacks)
                    + "\nCash " + Short(q.Cash) + ", property " + Short(q.Property) + ", debt " + Short(q.Debt) + ", equity " + Short(q.Equity);
            }
            page.Text("results " + q.Year + " " + q.Quarter, "Quarter " + q.Quarter + " of " + q.Year + ": sales " + Short(q.Revenue), detail);
        }

        // ---- Orders ----------------------------------------------------------------------------------------

        private async Task AddOrderFormAsync(Page page, IGameService game, CompanyView company, bool open)
        {
            PortfolioView mine = await game.GetPortfolioAsync();
            page.Heading("Trade");
            if (!mine.HasAccount)
            {
                page.Text("no-account", "Open a brokerage account to trade", "You can do that on the Life tab.");
                return;
            }
            QuoteView quote = company.Quote;
            page.Text("shares", "Shares", _shares).Typed = text => _shares = text;
            PageItem kind = page.Text("order-type", _type == TradeType.Market ? "Market order: trades now, at most 3% from the last price"
                : _type == TradeType.Limit ? "Limit order: trades only at your price or better" : "Stop order: wakes up when the price reaches yours, then trades at once");
            kind.Buttons.Add(Button("Market", "Market order", () => { _type = TradeType.Market; return "This is now a market order."; }));
            kind.Buttons.Add(Button("Limit", "Limit order", () => PickPriced(TradeType.Limit, quote.Price)));
            kind.Buttons.Add(Button("Stop", "Stop order", () => PickPriced(TradeType.Stop, quote.Price)));
            if (_type != TradeType.Market)
            {
                page.Text("order-price", "Price", _price).Typed = text => _price = text;
                page.Text("order-lasts", _lasting ? "It waits until you cancel it" : "It ends at the next close")
                    .Buttons.Add(Button(_lasting ? "End today" : "Keep waiting", _lasting ? "End the order at the next close" : "Keep the order until cancelled",
                        () => { _lasting = !_lasting; return _lasting ? "Orders now wait until you cancel them." : "Orders now end at the next close."; }));
            }

            string about = "Buying power " + mine.BuyingPower;
            if (TryShares(out long shares) && shares <= Exchange.MostShares / 1000) about = Count(shares) + " cost about " + Exchange.Cost(quote.Price, shares) + "\n" + about;
            if (!open) about += "\nThe market is closed. Orders trade at 9:00 on the next weekday.";
            PageItem act = page.Text("order", quote.Held == 0 ? "You own none of these" : quote.Held > 0 ? "You own " + Count(quote.Held) : "You are short " + Count(-quote.Held), about);
            if (quote.Held >= 0) act.Buttons.Add(Order(game, quote, "Buy", TradeSide.Buy));
            if (quote.Held > 0) act.Buttons.Add(Order(game, quote, "Sell", TradeSide.Sell));
            if (quote.Held > 0) act.Buttons.Add(Act(game, "Sell all", "Sell all shares of " + quote.Name, new PlaceOrder(quote.Id, TradeSide.Sell, TradeType.Market, quote.Held, 0, false)));
            if (quote.Held <= 0 && mine.Margin) act.Buttons.Add(Order(game, quote, "Short", TradeSide.Short));
            if (quote.Held < 0) act.Buttons.Add(Order(game, quote, "Buy back", TradeSide.Cover));
            if (mine.Margin && quote.Held <= 0)
                page.Text("borrow", "Selling short", Count(company.SharesToBorrow) + " can be borrowed, for " + Percent(company.BorrowFee) + " a year. Losses have no limit if the price climbs.");
        }

        private string PickPriced(TradeType type, long last)
        {
            _type = type;
            _price = Dollars(last);
            return type == TradeType.Limit ? "This is now a limit order." : "This is now a stop order.";
        }

        private bool TryShares(out long shares) =>
            long.TryParse(_shares.Replace(",", "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out shares) && shares > 0;

        private PageButton Order(IGameService game, QuoteView quote, string label, TradeSide side) => new PageButton(label, label + " shares of " + quote.Name, async () =>
        {
            if (!TryShares(out long shares)) return "Enter a whole number of shares above zero.";
            long price = 0;
            if (_type != TradeType.Market)
            {
                if (!decimal.TryParse(_price.Replace("$", "").Replace(",", "").Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal typed)
                    || typed <= 0 || typed > 10_000_000m)
                    return "Enter a price such as 12.50.";
                price = (long)(typed * 10_000m);
            }
            return (await game.SubmitAsync(new PlaceOrder(quote.Id, side, _type, shares, price, _lasting))).Message;
        });

        // ---- The portfolio ---------------------------------------------------------------------------------

        public async Task AddPortfolioAsync(Page page, IGameService game)
        {
            PortfolioView mine = await game.GetPortfolioAsync();
            page.Heading("Portfolio");
            if (!mine.HasAccount)
            {
                page.Text("no-account", "Open a brokerage account to trade", "You can do that on the Life tab.");
                return;
            }
            if (mine.State == MarginState.Called)
                page.Text("call", "Margin call", "Add " + (mine.MustKeep - mine.Equity) + " or close positions before the market closes on " + mine.Deadline + ". After that your broker sells for you.");
            else if (mine.State == MarginState.Selling) page.Text("call", "Your broker is closing positions", "You can trade again when it is done.");
            else if (mine.State == MarginState.Warned) page.Text("call", "Your loan is close to its limit", "You have " + (mine.Equity - mine.MustKeep) + " of room before a margin call.");

            page.Text("equity", "Account worth " + mine.Equity, "Shares " + mine.HeldValue + ", cash " + mine.Cash
                + (mine.ShortValue > Money.Zero ? "\nTo buy back shorts " + mine.ShortValue : "") + (mine.Loan > Money.Zero ? "\nBroker loan " + mine.Loan + " at " + Percent(mine.LoanRate) + " a year" : "")
                + "\nBuying power " + mine.BuyingPower);
            PageItem cash = page.Text("cash", "Move money", "Bank account " + mine.BankCash + "\nFree to take out " + mine.FreeCash);
            cash.Buttons.Add(Act(game, "Add $500", "Add $500 from your bank account", new MoveBrokerageCash(Money.FromUnits(500), true)));
            cash.Buttons.Add(Act(game, "Add half", "Add half of your bank account", new MoveBrokerageCash(Money.FromCents(mine.BankCash.Cents / 2), true)));
            cash.Buttons.Add(Act(game, "Take $500", "Take out $500", new MoveBrokerageCash(Money.FromUnits(500), false)));
            cash.Buttons.Add(Act(game, "Take all", "Take out all free cash", new MoveBrokerageCash(mine.FreeCash, false)));
            page.Text("margin", "Borrowing from your broker is " + (mine.Margin ? "on" : "off"), mine.Margin
                    ? "You can own up to twice your own money, and sell short. Loans cost " + Percent(mine.LoanRate) + " a year."
                    : "It lets you own more than you can pay for, and sell short. Losses grow just as fast as gains.")
                .Buttons.Add(Act(game, mine.Margin ? "Turn off" : "Turn on", mine.Margin ? "Stop borrowing from your broker" : "Allow borrowing from your broker", new SetMargin(!mine.Margin)));

            page.Heading("Positions");
            if (mine.Positions.Count == 0) page.Text("no-positions", "Nothing yet.", "Pick a company on the Market tab.");
            foreach (PositionView position in mine.Positions)
            {
                page.Text("position " + position.Quote.Id, position.Quote.Name + "  " + position.Value + "  " + Move(position.Quote.Change),
                    (position.Shares < 0 ? "Short " : "") + Count(Math.Abs(position.Shares)) + " at " + Price(position.Quote.Price)
                    + "\n" + (position.Gain < Money.Zero ? "Down " + -position.Gain : "Up " + position.Gain) + " from " + position.Cost
                    + (position.LongTermGain == Money.Zero ? "" : "\n" + position.LongTermGain + " of that is long-term, which is taxed less"))
                    .Buttons.Add(Open(position.Quote));
            }

            if (mine.Orders.Count > 0) page.Heading("Waiting orders");
            foreach (OrderView order in mine.Orders)
            {
                page.Text("waiting " + order.Number, SideName(order.Side) + " " + Count(order.Shares) + " of " + order.Company,
                    (order.Type == TradeType.Stop ? "When the price reaches " : "At ") + Price(order.Price)
                    + (order.Filled > 0 ? ", " + Count(order.Filled) + " done" : "") + (order.Lasting ? ", until cancelled" : ", until the next close"))
                    .Buttons.Add(Act(game, "Cancel", "Cancel the order for " + order.Company, new CancelOrder(order.Number)));
            }

            page.Heading("So far");
            page.Text("totals", "Gains taken " + mine.GainsTaken, "Dividends " + mine.Dividends + "\nInterest and fees " + mine.CostsPaid);
            for (int i = 0; i < Math.Min(TradesShown, mine.History.Count); i++)
            {
                TradeView trade = mine.History[i];
                page.Text("trade " + i, trade.Date + "  " + Did(trade.Side) + " " + Count(trade.Shares) + " of " + trade.Company,
                    "At " + Price(trade.Price) + ", " + trade.Value + (trade.Gain == Money.Zero ? "" : trade.Gain > Money.Zero ? ", gain " + trade.Gain : ", loss " + -trade.Gain));
            }
            AddNote(page);
        }

        // ---- Words -----------------------------------------------------------------------------------------

        private static void AddNote(Page page) => page.Text("market-note", "", "All companies are fictional. This is a game, not financial advice.");

        private static PageButton Act(IGameService game, string label, string spoken, Command command) =>
            new PageButton(label, spoken, async () => (await game.SubmitAsync(command)).Message);

        private static PageButton Button(string label, string spoken, Func<string> run) => new PageButton(label, spoken, () => Task.FromResult(run()));

        private static string SideName(TradeSide side) => side == TradeSide.Buy ? "Buy" : side == TradeSide.Sell ? "Sell" : side == TradeSide.Short ? "Sell short" : "Buy back";
        private static string Did(TradeSide side) => side == TradeSide.Buy ? "Bought" : side == TradeSide.Sell ? "Sold" : side == TradeSide.Short ? "Sold short" : "Bought back";
        private static string Count(long shares) => shares.ToString("N0", CultureInfo.InvariantCulture) + (shares == 1 ? " share" : " shares");
        private static string Dollars(long price) => (price / 10_000m).ToString("0.00", CultureInfo.InvariantCulture);
        private static string Points(long index) => (index / 10_000m).ToString("N0", CultureInfo.InvariantCulture);
        private static string Number(Fix value, string format) => value.ToDecimal().ToString(format, CultureInfo.InvariantCulture);
        private static string Percent(Fix share) => (share.ToDecimal() * 100).ToString("0.0#", CultureInfo.InvariantCulture) + "%";
        internal static string Move(Fix change) => (change < Fix.Zero ? "down " : "up ") + (Math.Abs(change.ToDecimal()) * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%";

        private static string Price(long price, int decimals = 2) =>
            (price < 0 ? "-$" : "$") + (Math.Abs(price) / 10_000m).ToString(decimals == 2 ? "N2" : "#,0.00##", CultureInfo.InvariantCulture);

        /// <summary>Large amounts in a few letters, such as $4.9T.</summary>
        private static string Short(Money amount)
        {
            decimal dollars = Math.Abs(amount.Cents / 100m);
            string text = dollars >= 1_000_000_000_000m ? (dollars / 1_000_000_000_000m).ToString("0.00", CultureInfo.InvariantCulture) + "T"
                : dollars >= 1_000_000_000m ? (dollars / 1_000_000_000m).ToString("0.0", CultureInfo.InvariantCulture) + "B"
                : dollars >= 1_000_000m ? (dollars / 1_000_000m).ToString("0.0", CultureInfo.InvariantCulture) + "M" : dollars.ToString("N0", CultureInfo.InvariantCulture);
            return (amount < Money.Zero ? "-$" : "$") + text;
        }

        private static string SectorName(Sector sector)
        {
            switch (sector)
            {
                case Sector.ConsumerDiscretionary: return "Shopping and leisure";
                case Sector.ConsumerStaples: return "Everyday goods";
                case Sector.HealthCare: return "Health care";
                case Sector.RealEstate: return "Real estate";
                default: return sector.ToString();
            }
        }
    }
}
