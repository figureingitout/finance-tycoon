using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;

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
        private readonly MarketScreens _market;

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
            CompanyView company = (await _kit.Game.GetCompanyAsync(id))!;
            QuoteView quote = company.Quote;
            ClockView clock = await _kit.Game.GetClockAsync();
            page.Title = "Your desk";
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
            desk.Draw = (width, height, text) => ChartScreens.Price(quote.Name, company.Candles, range, tools, width, height, text, true);
            await _market.AddFooterAsync(page, company);
        }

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
