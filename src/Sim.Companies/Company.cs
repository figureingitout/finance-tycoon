using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.Companies
{
    /// <summary>A company during a run. Everything named "True" is hidden from players and AI traders alike.</summary>
    public sealed class Company
    {
        public const int StatementsKept = 20;

        public CompanySettings Settings { get; internal set; } = new CompanySettings();

        /// <summary>The company as a holder of money.</summary>
        public ActorId Actor { get; internal set; }

        /// <summary>The company's bank account in the ledger.</summary>
        public AccountId Account { get; internal set; }

        /// <summary>Shares in existence.</summary>
        public long Shares { get; internal set; }

        internal Fix TrueTrend = Fix.One;
        internal Fix TrueGap;
        internal Fix TrueGrowth;

        // The same three as the public last saw them, moved along by what everyone expects.
        internal Fix SeenTrend = Fix.One;
        internal Fix SeenGap;
        internal Fix SeenGrowth;

        /// <summary>What people think of the company's long-run future. Moves with news and fades over many years.</summary>
        internal Fix Outlook;

        /// <summary>How far today's prices of the goods it buys are from normal, as a share of its materials.</summary>
        public Fix BuysAt { get; internal set; }

        /// <summary>The same for the goods it makes, as a share of its sales.</summary>
        public Fix SellsAt { get; internal set; }

        // Added up each day of the quarter, for its average.
        internal Fix BuysSum, SellsSum;
        internal int PriceDays;

        /// <summary>Passing enthusiasm or gloom about this one share.</summary>
        internal Fix Mood;

        /// <summary>How far a craze has carried the share above its normal worth, as a power of e. Below zero when it is out of favor.</summary>
        public Fix Heat { get; internal set; }

        /// <summary>How fast a craze is climbing each trading day, or zero when there is none.</summary>
        internal Fix HeatSpeed;

        /// <summary>True while a craze is climbing.</summary>
        public bool IsHot => HeatSpeed > Fix.Zero;

        /// <summary>Makes the worked-out value match the price on the first day. Never changes after that.</summary>
        internal Fix StartFactor = Fix.One;

        /// <summary>The company's size on the first day, as revenue. The trends above multiply this.</summary>
        internal Money StartRevenue;

        public Money WorkingCapital { get; internal set; }
        public Money Property { get; internal set; }
        public Money Debt { get; internal set; }

        /// <summary>The yearly interest rate on its debt. Old debt is replaced a little at a time.</summary>
        public Fix DebtRate { get; internal set; }

        /// <summary>How likely lenders think it is to pay them back. Looked at again after each result.</summary>
        public CreditRating Rating { get; internal set; } = CreditRating.BBB;

        /// <summary>Growth beyond the whole economy's that analysts expect.</summary>
        public Fix ExpectedGrowth => SeenGrowth;
        internal Money TaxLosses;
        internal Money DividendsThisQuarter;
        internal Money BuybacksThisQuarter;

        /// <summary>Set aside for buying back shares this quarter.</summary>
        public Money BuybackBudget { get; internal set; }

        /// <summary>Paid per share each quarter, in ten-thousandths of a dollar.</summary>
        public long Dividend { get; internal set; }

        /// <summary>The last and next days on which people holding the share are paid.</summary>
        public GameDate LastDividend { get; internal set; }
        public GameDate NextDividend { get; internal set; }

        /// <summary>Finished results waiting for their publication day, or null.</summary>
        internal Statement? Waiting;
        public GameDate NextReport { get; internal set; }

        /// <summary>Published results, oldest first.</summary>
        public List<Statement> Statements { get; } = new List<Statement>();

        /// <summary>What analysts think one share is worth, in ten-thousandths of a dollar.</summary>
        public long Value { get; internal set; }

        /// <summary>Profit of the last four published quarters.</summary>
        public Money YearProfit()
        {
            Money total = Money.Zero;
            for (int i = System.Math.Max(0, Statements.Count - 4); i < Statements.Count; i++) total += Statements[i].Profit;
            return total;
        }

        public Money YearRevenue()
        {
            Money total = Money.Zero;
            for (int i = System.Math.Max(0, Statements.Count - 4); i < Statements.Count; i++) total += Statements[i].Revenue;
            return total;
        }

        internal void Sync(StateSync s)
        {
            Actor = new ActorId(s.Value("actor", Actor.Value));
            Account = new AccountId(s.Value("account", Account.Value));
            Shares = s.Value("shares", Shares);
            TrueTrend = s.Value("true_trend", TrueTrend);
            TrueGap = s.Value("true_gap", TrueGap);
            TrueGrowth = s.Value("true_growth", TrueGrowth);
            SeenTrend = s.Value("seen_trend", SeenTrend);
            SeenGap = s.Value("seen_gap", SeenGap);
            SeenGrowth = s.Value("seen_growth", SeenGrowth);
            Outlook = s.Value("outlook", Outlook);
            Mood = s.Value("mood", Mood);
            BuysAt = s.Value("buys_at", BuysAt);
            SellsAt = s.Value("sells_at", SellsAt);
            BuysSum = s.Value("buys_sum", BuysSum);
            SellsSum = s.Value("sells_sum", SellsSum);
            PriceDays = s.Value("price_days", PriceDays);
            Heat = s.Value("heat", Heat);
            HeatSpeed = s.Value("heat_speed", HeatSpeed);
            StartFactor = s.Value("start_factor", StartFactor);
            StartRevenue = s.Value("start_revenue", StartRevenue);
            WorkingCapital = s.Value("working_capital", WorkingCapital);
            Property = s.Value("property", Property);
            Debt = s.Value("debt", Debt);
            DebtRate = s.Value("debt_rate", DebtRate);
            Rating = (CreditRating)s.Value("rating", (int)Rating);
            TaxLosses = s.Value("tax_losses", TaxLosses);
            DividendsThisQuarter = s.Value("dividends_this_quarter", DividendsThisQuarter);
            BuybacksThisQuarter = s.Value("buybacks_this_quarter", BuybacksThisQuarter);
            BuybackBudget = s.Value("buyback_budget", BuybackBudget);
            Dividend = s.Value("dividend", Dividend);
            LastDividend = s.Value("last_dividend", LastDividend);
            NextDividend = s.Value("next_dividend", NextDividend);
            NextReport = s.Value("next_report", NextReport);
            Value = s.Value("value", Value);
            s.List("statements", Statements, Statement.Sync);
            var waiting = new List<Statement>();
            if (Waiting != null) waiting.Add(Waiting);
            s.List("waiting", waiting, Statement.Sync);
            Waiting = waiting.Count == 0 ? null : waiting[0];
        }
    }

    public enum CompanyNewsKind
    {
        /// <summary>Quarterly results. The size is profit compared with what analysts expected.</summary>
        Results = 1,
        NewProduct = 2,
        BigCustomer = 3,
        CostsChange = 4,
        CourtCase = 5,
        NewBoss = 6,

        /// <summary>Each share became several. The size is how many.</summary>
        Split = 7,

        /// <summary>The quarterly dividend changed. The size is the change.</summary>
        Dividend = 8,

        /// <summary>A craze began. The size is how far the first jump went.</summary>
        CrazeBegan = 9,

        /// <summary>A craze burst. The size is what it took off the price, below zero.</summary>
        CrazeEnded = 10,

        /// <summary>The credit rating changed. The size is how many steps, above zero for better.</summary>
        Rating = 11,

        /// <summary>It could not pay its lenders in full and agreed on less with them.</summary>
        MissedPayment = 12,

        /// <summary>The company was added to a fund that people follow. The size is the fund's place on the exchange.</summary>
        JoinedFund = 13,
        LeftFund = 14,
    }

    public readonly struct CompanyNews
    {
        public readonly int Company;
        public readonly CompanyNewsKind Kind;

        /// <summary>Above zero for good news and below zero for bad.</summary>
        public readonly Fix Size;

        public CompanyNews(int company, CompanyNewsKind kind, Fix size)
        {
            Company = company;
            Kind = kind;
            Size = size;
        }
    }
}
