using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>
    /// What screens want to look back on, but the simulation never needs: net worth by day, news and trade notes. It is
    /// saved with the run and left out of the game's fingerprint, so notes and wording can never make two runs differ.
    /// </summary>
    internal sealed class RunRecord
    {
        private const int DaysKept = 400;
        private const int MonthsKept = 1_200;
        private const int YoursKept = 80;
        private const int EconomyKept = 80;
        private const int CompaniesKept = 300;
        private const int OrdersKept = 100;

        /// <summary>More achievements than this on one day are only counted.</summary>
        private const int MostNamed = 3;

        private readonly List<long> _days = new List<long>();
        private readonly List<long> _dayWorth = new List<long>();
        private readonly List<long> _months = new List<long>();
        private readonly List<long> _monthWorth = new List<long>();

        /// <summary>Newest last, one list for each <see cref="NewsGroup"/>.</summary>
        private readonly List<NewsItem>[] _news = { new List<NewsItem>(), new List<NewsItem>(), new List<NewsItem>() };
        private readonly List<TradeNote> _notes = new List<TradeNote>();

        /// <summary>Notes on orders that may still trade.</summary>
        private readonly List<OrderNote> _orders = new List<OrderNote>();

        /// <summary>News that comes from looking back, not from the simulation, until it is handed out.</summary>
        private readonly List<NewsItem> _fresh = new List<NewsItem>();

        public RunMarks Marks { get; } = new RunMarks();
        public PriceAlerts Alerts { get; } = new PriceAlerts();
        public YearBook Book { get; } = new YearBook();
        public WeeklyGoals Weekly { get; } = new WeeklyGoals();

        /// <summary>What the clock of the phone says, in milliseconds since 1970. Weekly goals go by it, and nothing else does.</summary>
        public Func<long> Clock { get; set; } = () => 0;

        /// <summary>Lots the player wants to look at again, the oldest first.</summary>
        private readonly List<long> _savedLots = new List<long>();
        public const int MostSavedLots = 100;

        public IReadOnlyList<int> SavedLots()
        {
            var newestFirst = new List<int>(_savedLots.ConvertAll(lot => (int)lot));
            newestFirst.Reverse();
            return newestFirst;
        }

        /// <returns>False if nothing changed, or there is no more room.</returns>
        public bool SaveLot(int lot, bool saved)
        {
            if (!saved) return _savedLots.Remove(lot);
            if (_savedLots.Contains(lot) || _savedLots.Count >= MostSavedLots) return false;
            _savedLots.Add(lot);
            return true;
        }

        /// <summary>What the player keeps an eye on, by its ID, the oldest first.</summary>
        private readonly List<string> _pinned = new List<string>();
        public const int MostPinned = 50;
        public IReadOnlyList<string> Pinned => _pinned;

        /// <returns>False if nothing changed, or there is no more room.</returns>
        public bool Pin(string id, bool pinned)
        {
            if (!pinned) return _pinned.Remove(id);
            if (_pinned.Contains(id) || _pinned.Count >= MostPinned) return false;
            _pinned.Add(id);
            return true;
        }

        /// <summary>Names the player put on the roofs of their buildings, by lot. Only the map shows them.</summary>
        private readonly SortedDictionary<int, string> _signs = new SortedDictionary<int, string>();
        public const int LongestSign = 14;

        public string SignOn(int lot) => _signs.TryGetValue(lot, out string text) ? text : "";

        // Phones differ in what they know about accents, and a save must read the same on all of them.
        private const string Accents = "\u00C0\u00C1\u00C2\u00C3\u00C4\u00C5\u00C7\u00C8\u00C9\u00CA\u00CB\u00CC\u00CD\u00CE\u00CF\u00D1\u00D2\u00D3\u00D4\u00D5\u00D6\u00D8\u00D9\u00DA\u00DB\u00DC\u00DD";
        private const string Plain = "AAAAAACEEEEIIIINOOOOOOUUUUY";

        /// <summary>What can stand on a roof: capital letters, numbers, spaces and four marks. Anything else is left out.</summary>
        public static string SignFrom(string typed)
        {
            string text = Letters(typed);
            return text.Substring(0, Math.Min(LongestSign, text.Length)).TrimEnd();
        }

        /// <summary>The same for a name of any length.</summary>
        internal static string Letters(string typed)
        {
            var text = new StringBuilder();
            foreach (char c in typed.Trim().ToUpperInvariant())
            {
                int accent = Accents.IndexOf(c);
                char letter = c == '\u2019' ? '\'' : c == '\u2013' ? '-' : accent >= 0 ? Plain[accent] : c;
                bool space = letter == ' ';
                if (space ? text.Length > 0 && text[text.Length - 1] != ' ' : (letter >= 'A' && letter <= 'Z') || (letter >= '0' && letter <= '9') || letter == '&' || letter == '\'' || letter == '-' || letter == '.') text.Append(letter);
            }
            return text.ToString().TrimEnd();
        }

        /// <param name="text">Empty takes the letters down.</param>
        /// <returns>False if nothing changed.</returns>
        public bool PutSign(int lot, string text)
        {
            if (SignOn(lot) == text) return false;
            if (text.Length == 0) _signs.Remove(lot);
            else _signs[lot] = text;
            return true;
        }

        /// <summary>Whoever buys the building takes the letters down.</summary>
        private void TakeSignsDown(GameWorld world)
        {
            if (_signs.Count == 0) return;
            foreach (int lot in new List<int>(_signs.Keys))
            {
                Holding? holding = world.Estate.Find(lot);
                if (holding == null || holding.Owner != world.Player || world.Estate.KindOf(holding) == null) _signs.Remove(lot);
            }
        }

        // ---- Watching the game ------------------------------------------------------------------------------

        /// <summary>Call after every hour and every action.</summary>
        public void Watch(GameWorld world)
        {
            if (_days.Count == 0 || _days[_days.Count - 1] != world.Today.DayNumber) AddDay(world);
            if (world.PlayerBroker != null) NoteTrades(world, world.PlayerBroker.History);
            foreach (NewsItem news in Alerts.Look(world)) Keep(news);
            string reached = Weekly.Look(world, Marks, Clock());
            if (reached.Length > 0) Keep(new NewsItem { Date = world.Today, Group = NewsGroup.You, Topic = NoticeTopic.Weekly, Text = "Weekly goal reached: " + reached + (Weekly.Streak > 1 ? ". " + Weekly.Streak + " weeks in a row" : "") });
        }

        private void AddDay(GameWorld world)
        {
            TakeSignsDown(world);
            long day = world.Today.DayNumber, worth = world.NetWorthOf(world.PlayerPerson).Cents;
            bool first = _days.Count == 0;
            YearView? year = Book.Look(world, Money.FromCents(worth), Marks, WorthOn);
            if (year != null) Keep(new NewsItem { Date = world.Today, Group = NewsGroup.You, Topic = NoticeTopic.Year, Text = year.Year + " is over. Look back at your year" });
            Append(_days, day, DaysKept);
            Append(_dayWorth, worth, DaysKept);
            Announce(world.Today, Marks.Look(world, Money.FromCents(worth)));
            foreach (NewsItem news in BuyersReader.SoldOn(world, world.Today.AddDays(-1), SavedLots())) Keep(news);
            if (!first && world.Today.Day != 1) return;
            Append(_months, day, MonthsKept);
            Append(_monthWorth, worth, MonthsKept);
        }

        /// <summary>Net worth on an earlier day, or null if it was not kept.</summary>
        private Money? WorthOn(GameDate day)
        {
            for (int i = _days.Count - 1; i >= 0 && _days[i] >= day.DayNumber; i--) if (_days[i] == day.DayNumber) return Money.FromCents(_dayWorth[i]);
            return null;
        }

        private void Announce(GameDate today, List<Achievement> earned)
        {
            if (earned.Count == 0) return;
            string text = earned.Count == 1 ? "New achievement: " + earned[0].Title : earned.Count > MostNamed ? earned.Count + " new achievements" : "New achievements: " + string.Join(", ", earned.ConvertAll(item => item.Title));
            var news = new NewsItem { Date = today, Group = NewsGroup.You, Topic = NoticeTopic.Achievement, Text = text };
            Keep(news);
        }

        private void Keep(NewsItem news)
        {
            Append(_news[(int)NewsGroup.You], news, YoursKept);
            _fresh.Add(news);
        }

        /// <summary>What <see cref="Watch"/> found since this was last called.</summary>
        public List<NewsItem> TakeFresh()
        {
            var taken = new List<NewsItem>(_fresh);
            _fresh.Clear();
            return taken;
        }

        private static void Append<T>(List<T> list, T item, int most)
        {
            if (list.Count == most) list.RemoveAt(0);
            list.Add(item);
        }

        /// <summary>Remembers where the whole market stood at each trade, so that a review can compare the two later.</summary>
        private void NoteTrades(GameWorld world, List<TradeRecord> history)
        {
            int at = history.Count;
            while (at > 0 && Find(history[at - 1]) == null) at--;
            for (; at < history.Count; at++)
            {
                var note = new TradeNote(history[at], world.Index.Value);
                OrderNote? planned = _orders.Find(item => item.Order == note.Order);
                if (planned != null) note.Write(planned.Reason, planned.Text);
                Append(_notes, note, Broker.HistoryKept);
            }
        }

        /// <summary>Notes why an order was placed, for every trade it leads to.</summary>
        public void NoteOrder(long order, TradeReason reason, string text)
        {
            _orders.RemoveAll(item => item.Order == order);
            Append(_orders, new OrderNote { Order = order, Reason = reason, Text = text }, OrdersKept);
            foreach (TradeNote note in _notes)
            {
                if (note.Order == order) note.Write(reason, text);
            }
        }

        public TradeNote? Find(TradeRecord trade)
        {
            for (int i = _notes.Count - 1; i >= 0; i--)
            {
                if (_notes[i].Date < trade.Date) return null;
                if (_notes[i].IsFor(trade)) return _notes[i];
            }
            return null;
        }

        /// <returns>What the event says, or null if it is not news.</returns>
        public NewsItem? AddNews(GameWorld world, GameEvent item)
        {
            bool quiet = item.Kind == GameEventKind.Personal && item.Notice.Kind == NoticeKind.Quiet;
            string? text = quiet ? item.Message : NewsText.Headline(item, world);
            if (text == null) return null;
            NewsGroup group = item.Kind == GameEventKind.Personal ? NewsGroup.You : item.Kind == GameEventKind.MacroNews || item.Kind == GameEventKind.GoodsNews || item.Kind == GameEventKind.BankNews || item.Kind == GameEventKind.ForeignNews || item.Kind == GameEventKind.RichNews || item.Kind == GameEventKind.WorldNews ? NewsGroup.Economy : NewsGroup.Companies;
            var news = new NewsItem
            {
                Date = item.Date,
                Group = group,
                Topic = item.Kind == GameEventKind.Personal ? item.Notice.Topic : item.Kind == GameEventKind.GoodsNews ? item.Goods.Good < 0 ? NoticeTopic.Freight : NoticeTopic.Goods : item.Kind == GameEventKind.BankNews ? NoticeTopic.Bank : item.Kind == GameEventKind.ForeignNews ? NoticeTopic.Abroad : item.Kind == GameEventKind.RichNews ? NoticeTopic.Rich : item.Kind == GameEventKind.WorldNews ? NoticeTopic.World : NoticeTopic.Other,
                Kind = item.Kind == GameEventKind.Personal ? item.Notice.Kind : NoticeKind.Info,
                Company = About(world, item),
                Text = text,
                Amount = item.Kind == GameEventKind.Personal ? item.Notice.Amount : Money.Zero,
            };
            if (!quiet) Append(_news[(int)group], news, group == NewsGroup.You ? YoursKept : group == NewsGroup.Economy ? EconomyKept : CompaniesKept);
            return news;
        }

        /// <summary>The ID of what it is about, or empty.</summary>
        private static string About(GameWorld world, GameEvent item)
        {
            if (item.Kind == GameEventKind.GoodsNews) return item.Goods.Good < 0 ? world.Goods.Settings.Freight.Routes[item.Goods.Region].Id : world.Goods.Settings.Goods[item.Goods.Good].Id;
            if (item.Kind == GameEventKind.WorldNews || (item.Kind == GameEventKind.Personal && item.Notice.Topic == NoticeTopic.World))
            {
                int behind = EventReader.Behind(world, item.Message);
                return behind == 0 ? "" : behind.ToString(CultureInfo.InvariantCulture);
            }
            int number = item.Kind == GameEventKind.Personal ? item.Notice.Listing : item.Kind == GameEventKind.CompanyNews || item.Kind == GameEventKind.ForeignNews || item.Kind == GameEventKind.CoinNews ? item.Company.Listing : -1;
            if (number < 0) return item.Kind == GameEventKind.CompanyNews && item.Company.Kind == CompanyNewsKind.Moved ? NewsItem.WholeMarket : "";
            return item.Kind == GameEventKind.Personal && (item.Notice.Topic == NoticeTopic.OwnBusiness || item.Notice.Topic == NoticeTopic.Bank || item.Notice.Topic == NoticeTopic.Property || item.Notice.Topic == NoticeTopic.Offices || item.Notice.Topic == NoticeTopic.Rival || item.Notice.Topic == NoticeTopic.Choice || item.Notice.Topic == NoticeTopic.Giving) ? number.ToString(CultureInfo.InvariantCulture) : world.IdOf(number);
        }

        // ---- Looking back -----------------------------------------------------------------------------------

        public IReadOnlyList<NewsItem> News(NewsGroup group)
        {
            var newestFirst = new List<NewsItem>(_news[(int)group]);
            newestFirst.Reverse();
            return newestFirst;
        }

        public WorthView Worth(GameDate today, Money now)
        {
            var view = new WorthView { Now = now, First = Money.FromCents(_monthWorth[0]), Since = GameDate.FromDayNumber(_months[0]) };
            for (int i = 0; i < _days.Count; i++) view.Days.Add(new WorthPoint(GameDate.FromDayNumber(_days[i]), Money.FromCents(_dayWorth[i])));
            for (int i = 0; i < _months.Count; i++) view.Months.Add(new WorthPoint(GameDate.FromDayNumber(_months[i]), Money.FromCents(_monthWorth[i])));
            view.MonthStart = view.Days[0].Worth;
            foreach (WorthPoint point in view.Days)
            {
                if (point.Date <= GameDate.Of(today.Year, today.Month, 1)) view.MonthStart = point.Worth;
            }
            return view;
        }

        // ---- Saving -----------------------------------------------------------------------------------------

        public void Sync(StateSync s)
        {
            s.Packed("days", _days);
            s.Packed("day_worth", _dayWorth);
            s.Packed("months", _months);
            s.Packed("month_worth", _monthWorth);
            s.List("yours", _news[0], NewsItem.Sync);
            s.List("economy", _news[1], NewsItem.Sync);
            s.List("companies", _news[2], NewsItem.Sync);
            s.List("notes", _notes, TradeNote.Sync);
            s.List("order_notes", _orders, OrderNote.Sync);
            s.Group("marks", Marks.Sync);
            s.Group("alerts", Alerts.Sync);
            s.Group("book", Book.Sync);
            s.Group("weekly", Weekly.Sync);
            s.Packed("saved_lots", _savedLots);
            string pinned = s.Value("pinned", string.Join(",", _pinned));
            _pinned.Clear();
            _pinned.AddRange(pinned.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            var signs = new List<string>();
            foreach (KeyValuePair<int, string> sign in _signs) signs.Add(sign.Key.ToString(CultureInfo.InvariantCulture) + "=" + sign.Value);
            string put = s.Value("signs", string.Join(",", signs)); // Neither "=" nor "," can be in a name.
            _signs.Clear();
            foreach (string sign in put.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int at = sign.IndexOf('=');
                if (at > 0 && int.TryParse(sign.Substring(0, at), NumberStyles.None, CultureInfo.InvariantCulture, out int lot)) _signs[lot] = SignFrom(sign.Substring(at + 1));
            }
        }
    }

    /// <summary>What the player wrote about one order.</summary>
    internal sealed class OrderNote
    {
        public long Order;
        public TradeReason Reason;
        public string Text = "";

        internal static OrderNote Sync(StateSync s, OrderNote note)
        {
            note ??= new OrderNote();
            note.Order = s.Value("order", note.Order);
            note.Reason = (TradeReason)s.Value("reason", (int)note.Reason);
            note.Text = s.Value("text", note.Text);
            return note;
        }
    }

    /// <summary>What the player wrote about one trade, and where the market stood.</summary>
    internal sealed class TradeNote
    {
        public const int LongestText = 300;

        private int _hour, _listing;

        private TradeNote() { }

        public TradeNote(TradeRecord trade, long index)
        {
            Date = trade.Date;
            _hour = trade.Hour;
            Order = trade.Order;
            _listing = trade.Listing;
            Index = index;
        }

        public GameDate Date { get; private set; }
        public long Order { get; private set; }

        /// <summary>The index of all companies at the time, or 0 for trades from before notes existed.</summary>
        public long Index { get; private set; }
        public TradeReason Reason { get; private set; }
        public string Text { get; private set; } = "";

        public void Write(TradeReason reason, string text)
        {
            Reason = reason;
            Text = text.Length > LongestText ? text.Substring(0, LongestText) : text;
        }

        public bool IsFor(TradeRecord trade) => trade.Date == Date && trade.Hour == _hour && trade.Order == Order && trade.Listing == _listing;

        internal static TradeNote Sync(StateSync s, TradeNote note)
        {
            note ??= new TradeNote();
            note.Date = s.Value("date", note.Date);
            note._hour = s.Value("hour", note._hour);
            note.Order = s.Value("order", note.Order);
            note._listing = s.Value("listing", note._listing);
            note.Index = s.Value("index", note.Index);
            note.Reason = (TradeReason)s.Value("reason", (int)note.Reason);
            note.Text = s.Value("text", note.Text);
            return note;
        }
    }
}
