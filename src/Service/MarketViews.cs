using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;

namespace Tycoon.Service
{
    /// <summary>One line in the list of shares. Prices are in ten-thousandths of a dollar.</summary>
    public sealed class QuoteView
    {
        public string Id = "";
        public string Name = "";
        public string Ticker = "";
        public Sector Sector;
        public long Price;
        public long PreviousClose;

        /// <summary>What the price has done over the past month.</summary>
        public Fix MonthChange;

        /// <summary>True during a craze that has been in the news.</summary>
        public bool IsHot;

        /// <summary>True for the few shares that crazes form around.</summary>
        public bool IsWild;

        /// <summary>The price of the whole company.</summary>
        public Money Worth;

        /// <summary>The player's shares, below zero if sold short.</summary>
        public long Held;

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

    public sealed class CompanyView
    {
        public QuoteView Quote = new QuoteView();
        public string Business = "";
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

    public sealed class PositionView
    {
        public QuoteView Quote = new QuoteView();
        public long Shares;

        /// <summary>What it is worth now. For shares sold short, what buying them back would cost.</summary>
        public Money Value;

        /// <summary>What it cost, or what selling short brought in.</summary>
        public Money Cost;
        public Money Gain;

        /// <summary>The part of the gain that is on shares held for more than a year.</summary>
        public Money LongTermGain;
    }

    public sealed class OrderView
    {
        public long Number;
        public string CompanyId = "";
        public string Company = "";
        public TradeSide Side;
        public TradeType Type;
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
        public Money ShortValue;
        public Money Loan;
        public Money Equity;
        public Money BuyingPower;

        /// <summary>What can be moved to the bank account now.</summary>
        public Money FreeCash;
        public bool Margin;
        public Fix LoanRate;

        /// <summary>The least equity the broker accepts.</summary>
        public Money MustKeep;
        public MarginState State;
        public GameDate Deadline;
        public Money GainsTaken;
        public Money Dividends;
        public Money CostsPaid;
        public List<PositionView> Positions { get; } = new List<PositionView>();
        public List<OrderView> Orders { get; } = new List<OrderView>();
    }
}
