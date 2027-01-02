using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Trading at a desk: monitors with the player's list, the news, a chart, and the orders that wait for a price.</summary>
    internal sealed class DeskScreens
    {
        /// <summary>How much of everything is made ready. The layout shows what has room.</summary>
        private const int ListShown = 6, NewsShown = 5, OrdersShown = 4;

        /// <summary>How many of the day's biggest moves the whole list ends with.</summary>
        private const int MoversListed = 12;
        private readonly ScreenKit _kit;

        // What is about to be traded, and of what. The numbers on offer stay while the same thing is on the chart, so none changes under a finger.
        private string _tradedId = "", _amount = "";
        private long[] _amounts = Array.Empty<long>();
        private bool _micro;
        private readonly MarketScreens _market;

        /// <summary>Who trades here: the player, or their hedge fund.</summary>
        private int _firm;

        public DeskScreens(ScreenKit kit, MarketScreens market)
        {
            _kit = kit;
            _market = market;
        }

        /// <summary>The rows on a page that lead to the desk and put something on the player's list.</summary>
        public async Task AddRowsAsync(Page page, QuoteView quote)
        {
            string id = quote.Id;
            page.Add("desk", new RowItem { Icon = "desk", Title = "Sit at your desk", Detail = "Chart, news and orders side by side", Tap = _kit.Go("Open", "Sit at your desk with " + quote.Name, "desk:" + id) });
            bool pinned = Contains(await _kit.Game.GetPinnedAsync(), id);
            page.Add("pin", new ToggleItem
            {
                Title = "On your list", Detail = "Keeps it on the monitor at your desk", On = pinned,
                Tap = new PageButton("On your list", "Keep " + quote.Name + " on your list", async () => await _kit.Game.PinAsync(id, !pinned) ? "" : "Your list is full. Take something off it first."),
            });
        }

        /// <summary>The way to the desk from the market's own page, with the first thing on the list.</summary>
        public async Task AddRowAsync(Page page, MarketView market)
        {
            List<QuoteView> list = await ListAsync(market, "", 1);
            if (list.Count > 0) page.Add("desk", new RowItem { Icon = "desk", Title = "Sit at your desk", Detail = "Your list, charts, news and orders side by side", Tap = _kit.Go("Open", "Sit at your desk", "desk:" + list[0].Id) });
        }

        public async Task AddDeskAsync(Page page, string id)
        {
            OwnFundView fund = await _kit.Game.GetOwnFundAsync();
            bool hasFund = fund.Exists && !fund.IsClosing, hasAccount = !hasFund || (await _kit.Game.GetPortfolioAsync()).HasAccount;
            if (!hasFund) _firm = 0;
            else if (!hasAccount) _firm = GameWorld.FundNumber; // Someone without an account of their own has only the fund to trade for.
            CompanyView company = (await _kit.Game.GetCompanyAsync(id, _firm))!;
            QuoteView quote = company.Quote;
            ClockView clock = await _kit.Game.GetClockAsync();
            page.Title = _firm == 0 ? "Your desk" : "Desk of " + fund.Name;
            var desk = page.Add("desk", new DeskItem
            {
                IsDark = clock.Hour < 7 || clock.Hour >= 18, Name = quote.Name, Ticker = quote.Ticker, Price = Words.Price(quote.Price, quote), Change = Words.Move(quote.Change), Tone = Words.ToneOf(quote.Change),
                OpenList = _kit.Sheet("Your list", "Open your list, and choose what the chart shows", "yourlist:" + id),
                OpenNews = _kit.Sheet("News", "Open the news", "news"),
                OpenChart = _kit.Go("Chart", "Open the large chart of " + quote.Name, "chart:" + id),
                OpenOrders = _kit.Sheet("Buyers and sellers", "Show waiting orders of other traders", "book:" + id),
            });
            foreach (QuoteView item in await ListAsync(await _kit.Game.GetMarketAsync(), id, ListShown))
                desk.List.Add(new DeskQuote { Name = item.Name, Ticker = item.Ticker, Price = Words.Price(item.Price, item).Replace("$", ""), Change = Words.Move(item.Change), Tone = Words.ToneOf(item.Change), IsShown = item.Id == id });
            await AddNewsAsync(desk, id);
            AddOrders(desk, company);

            _market.AddRanges(desk.Ranges, quote.IsCoin);
            ChartRange range = _market.Range;
            ChartTools tools = _kit.Settings.Tools;
            PortfolioView mine = await _kit.Game.GetPortfolioAsync(_firm);
            PositionView? position = mine.Positions.Find(item => item.Quote.Id == id);
            ChartStudy study = ChartScreens.Study(company.Candles, range, tools);
            ChartSlide slide = desk.Slide = _market.Slide(id);
            desk.Draw = (width, height, text) => ChartScreens.Price(quote.Name, range, study, width, height, text, true, position, slide.By);
            if (mine.HasAccount && company.State != CompanyState.Failed && company.State != CompanyState.Bought) desk.Pad = await PadAsync(company, mine, position, hasFund && hasAccount ? fund : null);
            else await _market.AddFooterAsync(page, company);
        }

        public void Reset()
        {
            _tradedId = "";
            _firm = 0;
        }

        /// <summary>Goes to the desk to trade for somebody.</summary>
        /// <param name="id">What the chart shows, or empty for the first thing on the list.</param>
        public async Task SitDownAsync(int firm, string id)
        {
            if (id.Length == 0)
            {
                List<QuoteView> list = await ListAsync(await _kit.Game.GetMarketAsync(), "", 1);
                if (list.Count == 0) return;
                id = list[0].Id;
            }
            _tradedId = "";
            _firm = firm;
            _kit.Nav.Go("desk:" + id);
        }

        // ---- Trading at once --------------------------------------------------------------------------------

        private async Task<DeskPad> PadAsync(CompanyView company, PortfolioView mine, PositionView? position, OwnFundView? fund)
        {
            QuoteView quote = company.Quote;
            bool chooses = quote.IsContract && quote.Full > 1;
            if (_tradedId != quote.Id)
            {
                _tradedId = quote.Id;
                long whole = chooses ? quote.Full : 1, able = AbleToBuy(company, mine);
                _micro = chooses && (position != null ? position.Shares % whole != 0 : able < whole);
                _amounts = AmountsFor(able / (_micro ? 1 : whole));
                _amount = Typed(_amounts[Math.Max(0, _amounts.Length - 2)], quote);
            }
            int unit = chooses && !_micro ? quote.Full : 1;
            var pad = new DeskPad
            {
                Held = position == null ? (_firm == 0 ? "You have none" : "It has none") : (position.Shares < 0 ? "Short " : quote.IsContract ? (_firm == 0 ? "You hold " : "It holds ") : _firm == 0 ? "You own " : "It owns ") + (quote.IsContract ? Words.Units(position.Shares, quote) : Words.Amount(Math.Abs(position.Shares), quote)) + " at " + Words.Price(position.AveragePrice, quote),
                Unit = chooses ? _micro ? "Micros" : "Contracts" : char.ToUpperInvariant(Words.UnitName(quote.Kind)[0]) + Words.UnitName(quote.Kind).Substring(1) + "s",
                Amount = new FieldItem { Label = "How many", Value = _amount, Hint = "0", Numeric = true, MostLetters = quote.IsCoin ? 24 : 11, Typed = text => _amount = text, Refreshes = true },
            };
            (Money Gain, bool Any) today = TodayIn(mine, quote.Id);
            Money gain = position?.GainNow ?? today.Gain;
            if (position != null || today.Any)
            {
                pad.Gain = Words.Money(Words.Size(gain)) + (position != null && position.Cost > Money.Zero ? " (" + Words.Move(Fix.Ratio(gain.Cents, position.Cost.Cents)) + ")" : " today");
                pad.GainTone = Words.ToneOf(gain);
            }
            pad.Today = Words.Money(Words.Size(mine.GainToday));
            pad.TodayTone = Words.ToneOf(mine.GainToday);

            if (fund != null)
            {
                int other = _firm == 0 ? GameWorld.FundNumber : 0;
                pad.TodayOf = _firm == 0 ? "You, today" : "Fund, today";
                pad.ChangeTrader = PageButton.Do(pad.TodayOf, _firm == 0 ? "Trade for " + fund.Name + " instead of yourself" : "Trade for yourself instead of " + fund.Name, () =>
                {
                    _firm = other;
                    _tradedId = "";
                    return "";
                });
            }

            if (chooses)
                pad.ChangeUnit = PageButton.Do(pad.Unit, _micro ? "Count in whole contracts instead of micro ones" : "Count in micro contracts instead of whole ones", () => { _micro = !_micro; return ""; });
            foreach (long number in _amounts)
            {
                string typed = Typed(number, quote);
                PageButton chip = PageButton.Do(Tight(number, quote), Words.Amount(number, quote) + " " + pad.Unit.ToLowerInvariant(), () => { _amount = typed; return ""; });
                chip.Selected = _amount == typed;
                pad.Amounts.Add(chip);
            }
            pad.Amounts.Add(new PageButton("Max", "As many as your money allows", async () =>
            {
                TradeSide side = quote.Held < 0 ? TradeSide.Short : TradeSide.Buy;
                long most = OrderScreens.Most(company, side, _firm);
                if (most > 0) most = Math.Min(most, (await EstimateAsync(quote, side, most))?.Shares ?? most);
                if (most / unit <= 0) return "There is not enough money for one.";
                _amount = Typed(most / unit, quote);
                return "";
            }));
            pad.More = _kit.Sheet("More", "Trade at your own price, or with a stop-loss and a target", "order:" + quote.Id + (quote.Held > 0 ? ":sell" : quote.Held < 0 ? ":cover" : ":buy") + (_firm == 0 ? "" : ":" + _firm.ToString(CultureInfo.InvariantCulture)));

            long number2;
            bool counted = quote.IsCoin ? Words.TryCoins(_amount, quote.Power, out number2) : long.TryParse(_amount.Replace(",", "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out number2) && number2 > 0 && number2 <= Exchange.MostShares / unit;
            long shares = counted ? number2 * unit : 0, held = OrderScreens.Held(company, _firm);
            if (quote.Held <= 0 && (quote.Held < 0 || quote.IsContract || mine.Margin || company.SharesToBorrow > 0)) await Add(TradeSide.Short, shares, "Sell short", ButtonStyle.Second);
            if (held != 0)
            {
                TradeSide side = quote.Held > 0 ? TradeSide.Sell : TradeSide.Cover;
                string name = Words.SideName(side);

                // Once the number covers all of it, one button is enough.
                if (shares < held) await Add(side, shares, name, ButtonStyle.Second);
                await Add(side, held, name + " all", ButtonStyle.Second);
            }
            if (quote.Held >= 0) await Add(TradeSide.Buy, shares, "Buy", ButtonStyle.Main);
            return pad;

            async Task Add(TradeSide side, long count, string label, ButtonStyle style)
            {
                string what = count > 0 ? " " + Words.Units(count, quote) + " of " + quote.Name : " " + quote.Name;
                bool explains = side == TradeSide.Short && !quote.IsContract && !mine.Margin;
                PageButton button = explains ? _kit.Sheet(label, label + what + ". First you turn on borrowing", "order:" + quote.Id + ":short", style)
                    : new PageButton(label, label + what, () => TradeAsync(new PlaceOrder(quote.Id, side, TradeType.Market, count, 0, false, _firm), quote), style);
                (string note, Tone tone) = explains ? ("Turn on first", Tone.Quiet) : count <= 0 ? ("", Tone.Quiet) : await NoteAsync(company, side, count);
                pad.Trades.Add((button, note, tone));
            }
        }

        /// <summary>No page and no question comes between the finger and the trade, so what it means is said right after it.</summary>
        private async Task<string> TradeAsync(PlaceOrder order, QuoteView quote)
        {
            if (order.Shares <= 0) return quote.IsCoin ? "Enter how many coins, such as 0.25." : "Enter a whole number above zero.";
            CommandResult result = await _kit.SubmitAsync(order);
            return result.Accepted && order.Side == TradeSide.Short && quote.Held == 0 ? result.Message + " You gain if the price falls, and lose without a limit if it rises." : result.Message;
        }

        /// <summary>What an order costs or brings in, or why it does not go as planned.</summary>
        private async Task<(string Note, Tone Tone)> NoteAsync(CompanyView company, TradeSide side, long shares)
        {
            QuoteView quote = company.Quote;
            if (quote.Halt.Length > 0) return ("Trading stopped", Tone.Warning);
            EstimateView? estimate = await EstimateAsync(quote, side, shares);
            if (estimate == null) return ("", Tone.Quiet);
            if (estimate.Shares < shares) return (estimate.Shares <= 0 ? (side == TradeSide.Buy || side == TradeSide.Short ? "Too much" : "No buyers") : "Only " + Tight(quote.IsContract && quote.Full > 1 && !_micro ? estimate.Shares / quote.Full : estimate.Shares, quote), Tone.Warning);
            Fix move = estimate.Move < Fix.Zero ? -estimate.Move : estimate.Move;
            if (move >= OrderScreens.Large) return ("Moves it " + Words.Move(move), Tone.Warning);
            if (company.Contract != null && (side == TradeSide.Buy || side == TradeSide.Short)) return (Words.Tight(estimate.Value * company.Contract.ToOpenPart) + " down", Tone.Quiet);
            return (Words.Tight(estimate.Value), Tone.Quiet);
        }

        private async Task<EstimateView?> EstimateAsync(QuoteView quote, TradeSide side, long shares) =>
            await _kit.Game.GetEstimateAsync(new PlaceOrder(quote.Id, side, TradeType.Market, shares, 0, false, _firm));

        /// <summary>How many the whole account would buy, whatever it is in now, so that the numbers on offer do not depend on what is held already.</summary>
        private static long AbleToBuy(CompanyView company, PortfolioView mine)
        {
            long able = WideMath.MulDiv(Money.Max(Money.Zero, mine.Equity).Cents, 100, checked(Math.Max(1, company.Quote.Price) * company.Quote.Size));
            if (company.Contract != null && company.Contract.ToOpenPart > Fix.Zero) able = Math.Min(company.Contract.Most, (long)(Math.Min(1_000_000_000, able) / company.Contract.ToOpenPart.ToDecimal()));
            return able;
        }

        /// <summary>Up to three powers of ten, the largest one within reach.</summary>
        private static long[] AmountsFor(long able)
        {
            long largest = 1;
            while (largest <= able / 10) largest *= 10;
            var amounts = new List<long>();
            for (long part = 100; part >= 1; part /= 10) if (largest >= part) amounts.Add(largest / part);
            return amounts.ToArray();
        }

        private static (Money Gain, bool Any) TodayIn(PortfolioView mine, string id)
        {
            foreach ((string other, Money gain) in mine.Today) if (other == id) return (gain, true);
            return (Money.Zero, false);
        }

        private static string Typed(long number, QuoteView quote) => quote.IsCoin ? Words.TypedCoins(number, quote.Power) : number.ToString(CultureInfo.InvariantCulture);

        /// <summary>Like <see cref="Tight(long)"/>, and for coins in coins, which can be parts of one or more than a long number holds.</summary>
        private static string Tight(long number, QuoteView quote)
        {
            if (!quote.IsCoin) return Tight(number);
            decimal coins = number;
            for (int i = 0; i < quote.Power; i++) coins *= 10;
            for (int i = quote.Power; i < 0; i++) coins /= 10;
            return coins >= 1_000_000_000_000m ? Words.Number((long)Math.Min(long.MaxValue, coins / 1_000_000_000_000m)) + "T" : coins >= 1_000 ? Tight((long)coins) : Words.Amount(number, quote);
        }

        /// <summary>A round number in as few letters as fit on a small button, such as 10K.</summary>
        private static string Tight(long number) => number >= 1_000_000_000 ? Words.Number(number / 1_000_000_000) + "B" : number >= 1_000_000 ? Words.Number(number / 1_000_000) + "M" : number >= 10_000 || (number >= 1_000 && number % 1_000 == 0) ? Words.Number(number / 1_000) + "K" : Words.Number(number);

        /// <summary>The latest about companies and the economy.</summary>
        private async Task AddNewsAsync(DeskItem desk, string id)
        {
            var news = new List<NewsItem>(await _kit.Game.GetNewsAsync(NewsGroup.Companies));
            news.AddRange(await _kit.Game.GetNewsAsync(NewsGroup.Economy));
            var order = new Dictionary<NewsItem, int>();
            for (int i = 0; i < news.Count; i++) order[news[i]] = i;

            // The newest day first. On one day, what is about the share on the chart goes before the rest.
            news.Sort((a, b) => a.Date != b.Date ? b.Date.CompareTo(a.Date) : (a.Company == id) != (b.Company == id) ? (a.Company == id ? -1 : 1) : order[a].CompareTo(order[b]));
            for (int i = 0; i < news.Count && desk.News.Count < NewsShown; i++)
            {
                if (news[i].Topic != NoticeTopic.Goods) desk.News.Add(new DeskNews { When = ShortDay(news[i].Date), Text = news[i].Text });
            }
        }

        private static string ShortDay(GameDate date) => date.Words.Split(',')[0];

        private static void AddOrders(DeskItem desk, CompanyView company)
        {
            int sells = Math.Min(OrdersShown, company.Sells.Count), buys = Math.Min(OrdersShown, company.Buys.Count);
            long most = 1;
            for (int i = 0; i < sells; i++) most = Math.Max(most, company.Sells[i].Shares);
            for (int i = 0; i < buys; i++) most = Math.Max(most, company.Buys[i].Shares);
            DeskOrder Read(BookLevel level) => new DeskOrder { Price = Words.Price(level.Price, company.Quote).Replace("$", ""), Shares = Words.Amount(level.Shares, company.Quote), Part = (float)level.Shares / most };
            for (int i = 0; i < sells; i++) desk.Sellers.Add(Read(company.Sells[i]));
            for (int i = 0; i < buys; i++) desk.Buyers.Add(Read(company.Buys[i]));
            if (sells > 0 && buys > 0) desk.Apart = (company.Quote.IsCoin ? Words.Price(company.Sells[0].Price - company.Buys[0].Price, company.Quote) : Words.Price(company.Sells[0].Price - company.Buys[0].Price, true)) + " apart";
        }

        // ---- The list ---------------------------------------------------------------------------------------

        /// <summary>What the player put on the list and what they own, filled up with the day's biggest moves.</summary>
        /// <param name="shown">What the chart shows. It is always on the list.</param>
        private async Task<List<QuoteView>> ListAsync(MarketView market, string shown, int count)
        {
            var list = new List<QuoteView>();
            void Add(QuoteView? quote)
            {
                if (quote != null && list.Count < count && !list.Contains(quote)) list.Add(quote);
            }
            foreach (string id in await _kit.Game.GetPinnedAsync()) Add(market.Quotes.Find(quote => quote.Id == id));
            foreach (QuoteView quote in Owned(market)) Add(quote);
            foreach (QuoteView quote in Movers(market)) Add(quote);
            QuoteView? now = market.Quotes.Find(quote => quote.Id == shown);
            if (now != null && !list.Contains(now))
            {
                if (list.Count == count) list.RemoveAt(count - 1);
                list.Insert(0, now);
            }
            return list;
        }

        private static List<QuoteView> Owned(MarketView market)
        {
            List<QuoteView> owned = market.Quotes.FindAll(quote => quote.Held != 0);
            owned.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : string.CompareOrdinal(a.Name, b.Name));
            return owned;
        }

        private static List<QuoteView> Movers(MarketView market)
        {
            List<QuoteView> shares = market.Quotes.FindAll(quote => quote.Kind == AssetKind.Share);
            shares.Sort((a, b) =>
            {
                int order = Size(b.Change).CompareTo(Size(a.Change));
                return order != 0 ? order : string.CompareOrdinal(a.Id, b.Id);
            });
            return shares;
        }

        private static Fix Size(Fix change) => change < Fix.Zero ? -change : change;

        /// <param name="shown">What the chart at the desk shows now.</param>
        public async Task AddListAsync(Page page, string shown)
        {
            page.Title = "Your list";
            MarketView market = await _kit.Game.GetMarketAsync();
            var listed = new HashSet<string>();
            var pinned = new List<QuoteView>();
            foreach (string id in await _kit.Game.GetPinnedAsync()) if (market.Quotes.Find(quote => quote.Id == id) is QuoteView quote) pinned.Add(quote);
            page.Text("about", "Tap one to see it on the chart. To put something here, turn on \"On your list\" on its page.");
            Add("On your list", pinned, int.MaxValue);
            Add("You own", Owned(market), int.MaxValue);
            Add("Moving most today", Movers(market), MoversListed);
            page.Actions("market", _kit.Go("Find something else", "Open the whole market", "market"));

            void Add(string title, List<QuoteView> quotes, int most)
            {
                quotes.RemoveAll(quote => listed.Contains(quote.Id));
                if (quotes.Count == 0) return;
                page.Heading(title);
                for (int i = 0; i < Math.Min(most, quotes.Count); i++)
                {
                    QuoteView quote = quotes[i];
                    listed.Add(quote.Id);
                    page.Add("list " + quote.Id, new RowItem
                    {
                        Title = quote.Name, Detail = quote.Ticker + " \u00B7 " + (quote.NotOpenYet ? "Not trading yet" : quote.Halt.Length > 0 ? "Trading stopped" : Words.KindName(quote)), Value = Words.Price(quote.Price, quote), Note = Words.Move(quote.Change), NoteTone = Words.ToneOf(quote.Change),
                        Chosen = quote.Id == shown, Tap = PageButton.Do("Show", "Show " + quote.Name + " on the chart", () => { _kit.Nav.Swap("desk:" + quote.Id); return ""; }),
                    });
                }
            }
        }

        private static bool Contains(IReadOnlyList<string> ids, string id)
        {
            foreach (string other in ids) if (other == id) return true;
            return false;
        }
    }
}
