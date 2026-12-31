using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Tycoon.Tests")]

namespace Tycoon.Sim.Companies
{
    /// <summary>A company during a run. Everything named "True" is hidden from players and AI traders alike.</summary>
    public sealed class Company
    {
        public const int StatementsKept = 20;

        public CompanySettings Settings { get; internal set; } = new CompanySettings();

        /// <summary>Its place on the exchange. The same for good, also after its shares have ended.</summary>
        public int Listing { get; internal set; } = -1;

        /// <summary>Its place in the order of joining, from 0. Spreads results over the weeks.</summary>
        public int Number { get; internal set; }

        /// <summary>True for a company that is not in the era pack, so its settings are saved with the game.</summary>
        public bool OwnSettings { get; internal set; }
        public CompanyState State { get; internal set; }

        /// <summary>The player who took it public, or -1.</summary>
        public long Founder { get; internal set; } = -1;

        /// <summary>The player who runs it, or -1 while the board does.</summary>
        public long Boss { get; internal set; } = -1;

        /// <summary>False as long as nobody but the board has ever decided anything.</summary>
        public bool HasPlan { get; internal set; }
        public CompanyPlan Plan { get; internal set; }
        public CompanyPlan NextPlan { get; internal set; }

        /// <summary>The staff keep to the usual plan while the boss does nothing.</summary>
        public bool Automatic { get; internal set; }

        /// <summary>Quarters with a loss in a row, counted while a player has a say.</summary>
        public int LossQuarters { get; internal set; }

        /// <summary>The best setting of each lever, from -1 to 1. Hidden.</summary>
        internal readonly List<Fix> Best = new List<Fix>();

        /// <summary>Money from new shares since the last results.</summary>
        internal Money NewCash;
        public GameDate LastIssue { get; internal set; }

        /// <summary>The largest part that a player has bought.</summary>
        public Fix Stake { get; internal set; }

        /// <summary>What somebody offers for each share, or 0, and how much of their shares people expect to sell for it.</summary>
        public long OfferPrice { get; internal set; }
        internal Fix OfferPart;

        /// <summary>The day its shares end, while it is failing or being bought. After that, the day they ended.</summary>
        public GameDate Ends { get; internal set; }

        /// <summary>What each share pays when the company is bought, in ten-thousandths of a dollar. 0 without a buyer.</summary>
        public long PaidPerShare { get; internal set; }

        /// <summary>The company that buys it, by its place on the exchange, or -1.</summary>
        public int Buyer { get; internal set; } = -1;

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

        /// <summary>How many times livelier than usual the share is traded today. 1 on an ordinary day, and up to 6 after big news.</summary>
        public Fix Stir { get; internal set; } = Fix.One;

        /// <summary>How far people who read charts will still carry the price in the next weeks, up or down.</summary>
        internal Fix Pull;

        /// <summary>How far a craze has carried the share above its normal worth, as a power of e. Below zero when it is out of favor.</summary>
        public Fix Heat { get; internal set; }

        /// <summary>How fast a craze is climbing each trading day, or zero when there is none.</summary>
        internal Fix HeatSpeed;

        /// <summary>True while a craze is climbing.</summary>
        public bool IsHot => HeatSpeed > Fix.Zero;

        /// <summary>The craze, and what people think of the company, as they stood at the last close.</summary>
        internal Fix CloseHeat, CloseFeeling;

        /// <summary>What has been going on around the company over the last weeks, or null. An old one stays until the next begins.</summary>
        public Story? Story { get; internal set; }

        /// <summary>The last day it was in the news.</summary>
        public GameDate LastNews { get; set; }

        /// <summary>Makes the worked-out value match the price on the first day. Never changes after that.</summary>
        internal Fix StartFactor = Fix.One;

        /// <summary>The company's size on the first day, as revenue. The trends above multiply this.</summary>
        internal Money StartRevenue;

        public Money WorkingCapital { get; internal set; }
        public Money Property { get; internal set; }
        public Money Debt { get; internal set; }

        /// <summary>A year's rent for buildings it sold and now rents back, and what those buildings were worth on its books.</summary>
        public Money Leases { get; internal set; }
        internal Money SoldProperty;

        /// <summary>What it still owes the Central Bank, at which rate, and how much it pays back each quarter.</summary>
        public Money Emergency { get; internal set; }
        public Fix EmergencyRate { get; internal set; }
        internal Money EmergencyPart;

        /// <summary>Everything it owes to anyone.</summary>
        public Money AllDebt => Debt + Emergency;

        /// <summary>What it must pay for something that went very wrong. It is booked when the quarter ends.</summary>
        public Money Damage { get; internal set; }

        /// <summary>While a court or the Central Bank settles its debts: the day it is done, and what a share will be worth then.</summary>
        public GameDate CourtUntil { get; internal set; }
        internal long CourtValue;
        public bool InCourt => CourtUntil.DayNumber != 0;

        /// <summary>The last day it could not pay its debts, and the last day it was rescued. Day 0 means never.</summary>
        public GameDate LastCase { get; internal set; }
        public GameDate LastRescue { get; internal set; }

        /// <summary>Nobody who owns the shares gets money out while others wait for theirs.</summary>
        public bool PaysNothingOut => InCourt || Emergency > Money.Zero;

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
            Listing = s.Value("listing", Listing);
            Number = s.Value("number", Number);
            State = (CompanyState)s.Value("state", (int)State);
            Founder = s.Value("founder", Founder);
            Boss = s.Value("boss", Boss);
            HasPlan = s.Value("has_plan", HasPlan);
            if (HasPlan)
            {
                s.Group("plan", x => Plan = CompanyPlan.Sync(x, Plan));
                s.Group("next_plan", x => NextPlan = CompanyPlan.Sync(x, NextPlan));
            }
            Automatic = s.Value("automatic", Automatic);
            LossQuarters = s.Value("loss_quarters", LossQuarters);
            s.List("best", Best, (x, best) => x.Value("at", best));
            NewCash = s.Value("new_cash", NewCash);
            LastIssue = s.Value("last_issue", LastIssue);
            Stake = s.Value("stake", Stake);
            OfferPrice = s.Value("offer_price", OfferPrice);
            OfferPart = s.Value("offer_part", OfferPart);
            Ends = s.Value("ends", Ends);
            PaidPerShare = s.Value("paid_per_share", PaidPerShare);
            Buyer = s.Value("buyer", Buyer);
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
            Stir = s.Value("stir", Stir);
            Pull = s.Value("pull", Pull);
            BuysAt = s.Value("buys_at", BuysAt);
            SellsAt = s.Value("sells_at", SellsAt);
            BuysSum = s.Value("buys_sum", BuysSum);
            SellsSum = s.Value("sells_sum", SellsSum);
            PriceDays = s.Value("price_days", PriceDays);
            Heat = s.Value("heat", Heat);
            HeatSpeed = s.Value("heat_speed", HeatSpeed);
            CloseHeat = s.Value("close_heat", CloseHeat);
            CloseFeeling = s.Value("close_feeling", CloseFeeling);
            LastNews = s.Value("last_news", LastNews);
            var story = new List<Story>();
            if (Story != null) story.Add(Story);
            s.List("story", story, Story.Sync);
            Story = story.Count == 0 ? null : story[0];
            StartFactor = s.Value("start_factor", StartFactor);
            StartRevenue = s.Value("start_revenue", StartRevenue);
            WorkingCapital = s.Value("working_capital", WorkingCapital);
            Property = s.Value("property", Property);
            Debt = s.Value("debt", Debt);
            Leases = s.Value("leases", Leases);
            SoldProperty = s.Value("sold_property", SoldProperty);
            DebtRate = s.Value("debt_rate", DebtRate);
            Emergency = s.Value("emergency", Emergency);
            EmergencyRate = s.Value("emergency_rate", EmergencyRate);
            EmergencyPart = s.Value("emergency_part", EmergencyPart);
            Damage = s.Value("damage", Damage);
            CourtUntil = s.Value("court_until", CourtUntil);
            CourtValue = s.Value("court_value", CourtValue);
            LastCase = s.Value("last_case", LastCase);
            LastRescue = s.Value("last_rescue", LastRescue);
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

    public enum CompanyState
    {
        Listed = 0,

        /// <summary>Another company has agreed to buy it. Its shares trade until everyone is paid out.</summary>
        BeingBought = 1,

        /// <summary>It is bankrupt. Its shares trade for a few last days.</summary>
        Failing = 2,

        /// <summary>It failed, and its shares are worth nothing.</summary>
        Failed = 3,

        /// <summary>Another company bought it, and its shares were paid out.</summary>
        Bought = 4,
    }

    public enum CompanyNewsKind
    {
        /// <summary>Quarterly results. The size is profit compared with what analysts expected.</summary>
        Results = 1,

        // 2 to 6 were short news without a story, up to version 0.12.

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

        /// <summary>Several cheap shares became one. The size is how many.</summary>
        Merged = 15,

        /// <summary>It cannot pay its lenders and is bankrupt.</summary>
        Failing = 16,

        /// <summary>Its shares have ended and are worth nothing.</summary>
        Failed = 17,

        /// <summary>Another company agreed to buy it. The size is what it pays above the last price.</summary>
        BeingBought = 18,

        /// <summary>A company plans to sell shares for the first time. It has no place on the exchange yet.</summary>
        LaunchPlanned = 19,

        /// <summary>Its launch was called off, because too few people wanted the shares.</summary>
        LaunchCalledOff = 20,

        /// <summary>Its shares start to trade.</summary>
        Launched = 21,

        /// <summary>Somebody offers to buy the whole company, or gave up trying. The text says who.</summary>
        Offer = 22,

        /// <summary>It cannot pay and asks a court to cut its debt. It goes on in the meantime.</summary>
        InCourt = 23,

        /// <summary>The court is done. Lenders own most of the company now.</summary>
        OutOfCourt = 24,

        /// <summary>The Central Bank keeps it alive with a loan and new shares.</summary>
        Rescued = 25,

        /// <summary>The company paid back everything it owed the Central Bank.</summary>
        RescueRepaid = 26,

        /// <summary>The owner of the game took it off the exchange or changed its name. The text says it.</summary>
        Decision = 27,

        /// <summary>Something went very wrong and costs a lot at once. The text says what. The size is what it takes off a share's worth.</summary>
        Disaster = 28,

        /// <summary>A story begins, goes on or ends. The text says it. The size is what it does to a share's worth.</summary>
        Story = 29,

        /// <summary>A share moved far on a day without news about it. The text says why. The size is the move.</summary>
        Moved = 30,

        /// <summary>Trading stopped for a while after a wild move. The text says it. The size is the move.</summary>
        Halted = 31,

        /// <summary>A hedge fund took a large position, opened or closed. The text says it. The size is its part of the shares, below zero for a bet on a fall.</summary>
        Fund = 32,
    }

    public readonly struct CompanyNews
    {
        /// <summary>The company's place on the exchange.</summary>
        public readonly int Listing;
        public readonly CompanyNewsKind Kind;

        /// <summary>Above zero for good news and below zero for bad.</summary>
        public readonly Fix Size;

        /// <summary>The whole headline, for news that needs more than a name. Null otherwise.</summary>
        public readonly string? Text;

        public CompanyNews(int listing, CompanyNewsKind kind, Fix size, string? text = null)
        {
            Text = text;
            Listing = listing;
            Kind = kind;
            Size = size;
        }
    }
}
