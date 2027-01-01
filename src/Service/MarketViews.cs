using System.Collections.Generic;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    public enum AssetKind
    {
        Share = 0,
        Fund = 1,
        Bond = 2,

        /// <summary>A bet on what something costs on a day to come, on a deposit.</summary>
        Future = 3,
        Currency = 4,

        /// <summary>Crypto. It trades day and night, in units of some power of ten of coins.</summary>
        Coin = 5,
    }

    /// <summary>One line in the list of everything on the exchange. Prices are in ten-thousandths of a dollar.</summary>
    public sealed class QuoteView
    {
        public string Id = "";
        public string Name = "";
        public string Ticker = "";
        public AssetKind Kind;

        /// <summary>Only for shares.</summary>
        public Sector Sector;

        /// <summary>Only for funds. A daily fund multiplies each day's move by something other than 1.</summary>
        public FundKind Fund;
        public int Multiple = 1;

        /// <summary>True for a fund of every company or of the largest ones, whatever they do.</summary>
        public bool IsBroad;

        /// <summary>Only for futures and currencies: what it is about, and how many times the price one contract is worth. Everything else counts once.</summary>
        public ContractKind Contract;
        public int Size = 1;

        /// <summary>Contracts are counted in micro contracts. One of the usual size is this many.</summary>
        public int Full = 1;

        public Fix FullTimes => Fix.FromInt(Full);

        /// <summary>The smallest move of the price, which traders call a tick, and what it is worth for one micro contract.</summary>
        public long Step = Exchange.Tick;
        public Money StepWorth => Cost(Step, 1);

        /// <summary>Only for coins: one unit is ten to this power of coins. Prices are for one unit, and pages show the price of one coin.</summary>
        public int Power;

        /// <summary>Only for coins: the network stands still, it began less than a month ago, or nobody trades it any more.</summary>
        public bool IsDown, IsNew, IsDead;
        public GameDate Born;

        /// <summary>Only for coins: the part of what the player holds that the broker cannot reach.</summary>
        public long InWallet;
        public bool IsCoin => Kind == AssetKind.Coin;

        /// <summary>What the price is for, such as "barrel" or "100 florins".</summary>
        public string PricedPer = "";

        /// <summary>The good, share fund or country it is about, or empty.</summary>
        public string Subject = "";
        public bool IsContract => Kind == AssetKind.Future || Kind == AssetKind.Currency;

        /// <summary>For bonds and futures: the last day. For bonds the rating is of the company that owes the money, or 0 for the government.</summary>
        public GameDate Ends;
        public Fix Interest;
        public CreditRating Rating;

        /// <summary>For bonds and bond funds: what a buyer earns a year. For currencies: the interest there less the interest here. Zero for everything else.</summary>
        public Fix Yield;
        public long Price;
        public long PreviousClose;

        /// <summary>What the price has done over the past month.</summary>
        public Fix MonthChange;

        /// <summary>True during a craze that has been in the news.</summary>
        public bool IsHot;

        /// <summary>True for the few shares that crazes form around.</summary>
        public bool IsWild;

        /// <summary>For shares: what people who read charts saw in the last days, 1 for a rise or -1 for a fall, and when.</summary>
        public SetupKind Setup;
        public int SetupSide;
        public GameDate SetupDay;

        /// <summary>True for companies that are small enough to go bankrupt or be bought, and for coins that may disappear.</summary>
        public bool IsSmall;

        /// <summary>For companies: whether the shares trade as usual.</summary>
        public CompanyState State;

        /// <summary>Says that trading is stopped and until when, or empty.</summary>
        public string Halt = "";

        /// <summary>It has just sold its first shares, and trading has not begun.</summary>
        public bool NotOpenYet;

        /// <summary>The price that lenders and net worth count, or 0 if it is the last one. It differs after players' own orders moved a price far.</summary>
        public long CountsAs;

        /// <summary>The price of the whole company, or of all units of a fund or bond. For contracts: what changes hands on a normal day.</summary>
        public Money Worth;

        /// <summary>How much of it changed hands on the busier of the last two days of trading, where 1 is usual. Only for company shares.</summary>
        public Fix Busy;

        /// <summary>The player's shares, below zero if sold short.</summary>
        public long Held;

        /// <summary>What a number of these is worth at a price.</summary>
        public Money Cost(long price, long number) => Exchange.Cost(price, checked(number * Size));

        public Fix Change => PreviousClose <= 0 ? Fix.Zero : Fix.Ratio(Price - PreviousClose, PreviousClose);
    }

    public sealed class MarketView
    {
        /// <summary>False in runs without a stock market.</summary>
        public bool Exists;
        public bool Open;

        /// <summary>The index of all listed companies, in ten-thousandths of a point.</summary>
        public long Index;
        public long IndexBefore;
        public CandleSeries IndexCandles = new CandleSeries();
        public List<QuoteView> Quotes { get; } = new List<QuoteView>();
    }

    /// <summary>Waiting orders at one price.</summary>
    public readonly struct BookLevel
    {
        public readonly long Price;
        public readonly long Shares;

        public BookLevel(long price, long shares)
        {
            Price = price;
            Shares = shares;
        }
    }

    /// <summary>One company in a fund.</summary>
    public readonly struct FundPart
    {
        public readonly string Id;
        public readonly string Name;
        public readonly Fix Share;

        public FundPart(string id, string name, Fix share)
        {
            Id = id;
            Name = name;
            Share = share;
        }
    }

    public sealed class FundView
    {
        public FundKind Kind;

        /// <summary>1, or how many times each day's move is multiplied.</summary>
        public int Multiple;

        /// <summary>Taken out of the value a little each day, as a share per year.</summary>
        public Fix Fee;

        /// <summary>What one unit's holdings are worth.</summary>
        public long Value;
        public bool PaysOut;

        /// <summary>Collected for each unit and paid out on the next payout day.</summary>
        public long Collected;
        public GameDate NextPayout;

        /// <summary>What it pays out in a year at today's price.</summary>
        public Fix Income;
        public int Companies;

        /// <summary>True for an ETF that an asset manager made, and whether that is the player's. The house is empty once nobody the player knows runs it.</summary>
        public bool IsMade, IsOwn;
        public string House = "";
        public GameDate Born;
        public bool IsClosing, HasEnded;

        /// <summary>The largest companies in the fund, largest first. Cash in one that somebody made has no id.</summary>
        public List<FundPart> Largest { get; } = new List<FundPart>();
    }

    public sealed class BondView
    {
        /// <summary>The company that owes the money, or empty for the government.</summary>
        public string IssuerId = "";
        public string Issuer = "";
        public CreditRating Rating;

        /// <summary>Yearly interest as a share of $100.</summary>
        public Fix Interest;

        /// <summary>One payment for one bond, twice a year.</summary>
        public long Payment;
        public GameDate NextPayment;
        public int PaymentsLeft;
        public GameDate Ends;

        /// <summary>Interest built up since the last payment. It is part of the price.</summary>
        public long BuiltUp;
    }

    /// <summary>Everything about one listed company, fund or bond.</summary>
    public sealed class StoryView
    {
        /// <summary>The company it is about.</summary>
        public QuoteView Quote = new QuoteView();

        /// <summary>What kind of story it is, such as "Court case".</summary>
        public string Title = "";

        /// <summary>The other company in it, or empty.</summary>
        public string OtherId = "", Other = "";

        /// <summary>Every headline so far, newest first.</summary>
        public List<StoryLine> Lines { get; } = new List<StoryLine>();
        public bool IsOver;

        /// <summary>What everyone waits for, such as "The judge rules", and the day it has happened by at the latest.</summary>
        public string Next = "";
        public GameDate NoLaterThan;

        /// <summary>How likely other traders think a good end is, and what each end would do to today's price.</summary>
        public Fix Chance, IfGood, IfBad;
    }

    public sealed class CompanyView
    {
        /// <summary>What has been going on around it in the past weeks, or null.</summary>
        public StoryView? Story;

        /// <summary>The goods it buys, as shares of its materials, and the goods it makes, as shares of its sales.</summary>
        public List<GoodLink> Uses { get; } = new List<GoodLink>();
        public List<GoodLink> Makes { get; } = new List<GoodLink>();

        /// <summary>Kinds of freight or storage it sells, as shares of its sales.</summary>
        public List<GoodLink> Carries { get; } = new List<GoodLink>();

        public QuoteView Quote = new QuoteView();

        /// <summary>The player's businesses that hold some of it, and how much.</summary>
        public List<(int Firm, string Name, long Shares)> HeldByFirms { get; } = new List<(int Firm, string Name, long Shares)>();

        /// <summary>Only for funds.</summary>
        public FundView? Fund;

        /// <summary>Only for bonds.</summary>
        public BondView? Bond;

        /// <summary>Only for futures and currencies.</summary>
        public ContractView? Contract;

        /// <summary>Only for crypto.</summary>
        public CoinView? Coin;

        /// <summary>For companies: how safe lenders think it is.</summary>
        public CreditRating Rating;

        /// <summary>The bond this company has on the exchange, or empty.</summary>
        public string BondId = "";

        /// <summary>The most the player could buy of this one. Funds that multiply moves need more of the player's own money.</summary>
        public Money BuyingPower;

        /// <summary>The share of the price that must be the player's own money when borrowing from the broker.</summary>
        public Fix OwnMoney;
        public string Business = "";

        /// <summary>For companies: whether the shares still trade, when they end, and who buys the company for how much a share.</summary>
        public CompanyState State;
        public GameDate Ends;
        public string BuyerId = "";
        public string Buyer = "";
        public long PaidPerShare;

        /// <summary>While a court or the Central Bank settles its debt: the day that takes effect. Day 0 otherwise.</summary>
        public GameDate CourtUntil;

        /// <summary>The newest report on a bankruptcy or rescue, or null.</summary>
        public CourtCase? Case;

        /// <summary>What it owes the Central Bank, and the part that the Central Bank owns.</summary>
        public Money Emergency;
        public Fix EmergencyRate;
        public Fix ReservePart;

        /// <summary>The part that the player owns, and whether the player runs it.</summary>
        public Fix MyPart;

        /// <summary>Everyone who owns more than 5% of the company, the largest first, and the part of all others. False for something that is not a company, or one that is gone.</summary>
        public bool ShowsOwners;
        public List<BigOwnerView> Owners { get; } = new List<BigOwnerView>();
        public Fix EveryoneElse;
        public bool IsMine;

        /// <summary>Only while the player runs it.</summary>
        public ControlView? Control;

        /// <summary>The player's open offer for the whole company, or null.</summary>
        public OfferView? Offer;
        public long YearHigh;
        public long YearLow;
        public long VolumeToday;
        public long NormalVolume;
        public long Shares;

        /// <summary>Profit of the last four published quarters.</summary>
        public Money YearProfit;

        /// <summary>Price compared with a year of profit, or zero if there was none.</summary>
        public Fix PriceToProfit;

        /// <summary>Paid per share each quarter.</summary>
        public long Dividend;
        public Fix DividendYield;
        public GameDate NextDividend;

        /// <summary>False while the next results could still change the dividend and its day.</summary>
        public bool DividendDeclared;
        public GameDate NextReport;
        public long SharesToBorrow;
        public Fix BorrowFee;
        public CandleSeries Candles = new CandleSeries();

        /// <summary>Published quarters, newest first.</summary>
        public List<Statement> Statements { get; } = new List<Statement>();

        /// <summary>The best prices first.</summary>
        public List<BookLevel> Buys { get; } = new List<BookLevel>();
        public List<BookLevel> Sells { get; } = new List<BookLevel>();
    }

    /// <summary>What an order would do if it went out now. A sleeping or waiting order is counted as if its price had come.</summary>
    public sealed class EstimateView
    {
        /// <summary>How many would trade at once. Fewer than asked if money, sellers or buyers run out.</summary>
        public long Shares;
        public Money Value;

        /// <summary>Where the price ends, and how far that is from the last one.</summary>
        public long LastPrice;
        public Fix Move;

        /// <summary>True if trading in it would stop for an hour, or for two weeks.</summary>
        public bool Pauses;
        public bool Suspends;
    }

    public sealed class PositionView
    {
        public QuoteView Quote = new QuoteView();
        public long Shares;

        /// <summary>What it is worth now. For shares sold short, what buying them back would cost.</summary>
        public Money Value;

        /// <summary>What it cost, or what selling short brought in.</summary>
        public Money Cost;
        public Money Gain;

        /// <summary>What one share or contract cost on average, or brought in if sold short, in ten-thousandths of a dollar.</summary>
        public long AveragePrice => Shares == 0 ? 0 : WideMath.MulDiv(Cost.Cents, 100, checked(System.Math.Abs(Shares) * Quote.Size));

        /// <summary>The gain at the last price. The broker counts contracts at a price it sets once an hour, so for those <see cref="Gain"/> can differ a little.</summary>
        public Money GainNow => Shares < 0 ? Cost - Quote.Cost(Quote.Price, -Shares) : Quote.Cost(Quote.Price, Shares) - Cost;

        /// <summary>The part of the gain that is on shares held for more than a year.</summary>
        public Money LongTermGain;

        /// <summary>For futures and currencies: the deposit that must stay, interest so far, and the part of the gain not yet paid out in cash.</summary>
        public Money Deposit;
        public Money Interest;
        public Money Unsettled;

        /// <summary>For futures: true if the broker moves it into the next one by itself before the last day.</summary>
        public bool Rolls;

        /// <summary>For futures: the one with the next later last day, or null when none trades yet, the price to open it at, the deposit it needs, and how much of the position fits.</summary>
        public QuoteView? RollsTo;
        public long RollShares;
        public long RollPrice;
        public Money RollDeposit;
    }

    public sealed class OrderView
    {
        public long Number;
        public string CompanyId = "";
        public string Company = "";
        public AssetKind Kind;
        public int Full = 1, Power;
        public TradeSide Side;
        public TradeType Type;

        /// <summary>Where it gets out at a loss and with a profit, or 0.</summary>
        public long ExitStop;
        public long ExitTarget;
        public long Shares;
        public long Filled;

        /// <summary>The limit, or the stop price for a stop order.</summary>
        public long Price;
        public bool Lasting;
    }

    public sealed class PortfolioView
    {
        public bool HasAccount;
        public Money BankCash;
        public Money Cash;
        public Money HeldValue;

        /// <summary>Coins in the player's own wallet. They are not part of the account's value.</summary>
        public Money WalletValue;
        public Money ShortValue;
        public Money Loan;
        public Money Equity;
        public Money BuyingPower;

        /// <summary>What can be moved to the bank account now.</summary>
        public Money FreeCash;

        /// <summary>What the player can spend on anything. Money at the broker only buys shares, funds and bonds, so it is left out.</summary>
        public Money FreeToSpend => Money.Max(Money.Zero, BankCash);

        /// <summary>Promised to bids for new shares and to an offer for a company.</summary>
        public Money SetAside;
        public bool Margin;
        public Fix LoanRate;

        /// <summary>What stands behind loans, short sales and contracts, and the least of it the broker accepts.</summary>
        public Money Backing;
        public Money MustKeep;

        /// <summary>Futures and currencies: their full value, the deposits that must stay, and today's gain or loss until it is paid after the close.</summary>
        public Money ContractValue;
        public Money ContractDeposit;
        public Money Unsettled;
        public MarginState State;
        public GameDate Deadline;
        public Money GainsTaken;
        public Money Dividends;
        public Money CostsPaid;

        /// <summary>What prices and trades have won or lost since midnight: all together, and for each thing held or traded today.</summary>
        public Money GainToday;
        public List<(string Id, Money Gain)> Today { get; } = new List<(string Id, Money Gain)>();
        public List<PositionView> Positions { get; } = new List<PositionView>();
        public List<OrderView> Orders { get; } = new List<OrderView>();

        /// <summary>What options the player holds are worth, what it would take to buy back the ones sold, and what stands behind those.</summary>
        public Money OptionsOwned, OptionsOwed, OptionDeposit;
        public List<OptionHoldingView> Options { get; } = new List<OptionHoldingView>();
        public List<OptionOrderView> OptionOrders { get; } = new List<OptionOrderView>();
    }
}
