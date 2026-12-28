using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;

namespace Tycoon.Service
{
    public enum NewsGroup
    {
        /// <summary>Things that happened to the player.</summary>
        You = 0,
        Economy = 1,
        Companies = 2,
    }

    public sealed class NewsItem
    {
        public GameDate Date;
        public NewsGroup Group;
        public NoticeKind Kind = NoticeKind.Info;
        public NoticeTopic Topic;

        /// <summary>The ID of the company it is about, a good's ID for news about goods, the number of one of the player's businesses or lots, or empty.</summary>
        public string Company = "";

        /// <summary>Stands in the place of a company when the news is about all shares together.</summary>
        public const string WholeMarket = "*";
        public string Text = "";

        /// <summary>Money that came in or went out, or zero.</summary>
        public Money Amount;

        /// <summary>The launch it is about, while the company takes orders for its first shares. Not kept in saves.</summary>
        public int Launch;

        /// <summary>The ID of the company if its launch is over and it is listed now. Not kept in saves.</summary>
        public string Listed = "";

        internal static NewsItem Sync(StateSync s, NewsItem item)
        {
            item ??= new NewsItem();
            item.Date = s.Value("date", item.Date);
            item.Group = (NewsGroup)s.Value("group", (int)item.Group);
            item.Kind = (NoticeKind)s.Value("kind", (int)item.Kind);
            item.Topic = (NoticeTopic)s.Value("topic", (int)item.Topic);
            item.Company = s.Value("company", item.Company);
            item.Text = s.Value("text", item.Text);
            item.Amount = s.Value("amount", item.Amount);
            return item;
        }
    }

    public readonly struct WorthPoint
    {
        public readonly GameDate Date;
        public readonly Money Worth;

        public WorthPoint(GameDate date, Money worth)
        {
            Date = date;
            Worth = worth;
        }
    }

    /// <summary>Net worth over time.</summary>
    public sealed class WorthView
    {
        public Money Now;

        /// <summary>At the start of this month, or when the run began if that was later.</summary>
        public Money MonthStart;

        /// <summary>The first value on record, and its day.</summary>
        public Money First;
        public GameDate Since;

        /// <summary>About the last 13 months, oldest first.</summary>
        public List<WorthPoint> Days { get; } = new List<WorthPoint>();

        /// <summary>The first of every month since the start, oldest first.</summary>
        public List<WorthPoint> Months { get; } = new List<WorthPoint>();
    }

    /// <summary>Something with a known date, such as a bill or a results day.</summary>
    public sealed class ComingUpView
    {
        public GameDate Date;
        public NoticeTopic Topic;
        public string Company = "";
        public string Text = "";
        public Money Amount;

        /// <summary>True for things that cost money or need the player.</summary>
        public bool IsPayment;
    }

    /// <summary>What happened while the app was closed, or while time was skipped.</summary>
    public sealed class AwayReport
    {
        public GameDate From;
        public GameDate To;
        public int Days;

        /// <summary>True if the player asked for the time to be skipped.</summary>
        public bool Skipped;

        /// <summary>True if time stopped early because something needs the player.</summary>
        public bool StoppedEarly;
        public Money NetWorthBefore;
        public Money NetWorthAfter;

        /// <summary>Everything that happened to the player, oldest first. Ordinary bills are included, marked as quiet.</summary>
        public List<NewsItem> Yours { get; } = new List<NewsItem>();

        /// <summary>News about companies the player holds, and the economy, oldest first.</summary>
        public List<NewsItem> News { get; } = new List<NewsItem>();
    }

    /// <summary>Something that will happen while the app is closed, and when in the real world.</summary>
    public readonly struct ForeseenNews
    {
        /// <summary>In milliseconds since 1970.</summary>
        public readonly long At;
        public readonly GameDate Date;
        public readonly NewsItem Item;

        public ForeseenNews(long at, GameDate date, NewsItem item)
        {
            At = at;
            Date = date;
            Item = item;
        }
    }

    public readonly struct ForeseenDay
    {
        public readonly long At;
        public readonly GameDate Date;
        public readonly Money Worth;

        public ForeseenDay(long at, GameDate date, Money worth)
        {
            At = at;
            Date = date;
            Worth = worth;
        }
    }

    /// <summary>What will happen while the app is closed. Empty if the game waits where it was left.</summary>
    public sealed class AwayForecast
    {
        /// <summary>When the app was left, and when time in the game stops, in milliseconds since 1970.</summary>
        public long From, Until;

        /// <summary>The game's date when it stops, and whether something made it stop early.</summary>
        public GameDate Ends;
        public bool StoppedEarly;

        /// <summary>The player's own news, with the news a summary of time away would show, oldest first.</summary>
        public List<ForeseenNews> Items { get; } = new List<ForeseenNews>();

        /// <summary>Net worth at the start of every day that passes.</summary>
        public List<ForeseenDay> Days { get; } = new List<ForeseenDay>();
    }

    /// <summary>Why the player made a trade, in their own judgment.</summary>
    public enum TradeReason
    {
        None = 0,
        LooksCheap = 1,
        Growing = 2,
        PriceTrend = 3,
        News = 4,
        Dividends = 5,
        LongTerm = 6,
        TakeProfit = 7,
        CutLoss = 8,
        NeedMoney = 9,
        TryingItOut = 10,
        FallingPrice = 11,

        /// <summary>To own a currency for its high interest, and to make up for a loss somewhere else.</summary>
        Interest = 12,
        Protects = 13,
    }

    /// <summary>One trade with its note. Trades that closed something also have a result.</summary>
    public sealed class JournalEntry
    {
        /// <summary>Names the trade when saving a note.</summary>
        public string Id = "";
        public GameDate Date;
        public string CompanyId = "";
        public string Company = "";
        public AssetKind Kind;
        public TradeSide Side;
        public long Shares;
        public long Price;
        public Money Value;

        /// <summary>Taxable profit or loss, for a trade that closed something.</summary>
        public Money Gain;
        public TradeReason Reason;
        public string Note = "";

        /// <summary>What the price has done from this trade until now.</summary>
        public Fix PriceSince;

        /// <summary>True for a future that has reached its last day since.</summary>
        public bool HasEnded;

        /// <summary>True if it closed shares whose purchase is still on record. The fields below are only set then.</summary>
        public bool HasResult;

        /// <summary>Profit compared with what the closed shares cost.</summary>
        public Fix Return;
        public int DaysHeld;

        /// <summary>Why the closed shares were bought.</summary>
        public TradeReason OpenedFor;
        public string OpenedNote = "";

        /// <summary>False for trades from before the market was tracked.</summary>
        public bool HasMarket;

        /// <summary>What all companies together did over the same time.</summary>
        public Fix Market;
        public bool IsClosing => Side == TradeSide.Sell || Side == TradeSide.Cover;
    }

    /// <summary>Every trade on record, newest first.</summary>
    public sealed class JournalView
    {
        public List<JournalEntry> Entries { get; } = new List<JournalEntry>();
    }
}
