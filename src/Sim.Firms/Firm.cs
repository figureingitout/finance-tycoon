using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.Firms
{
    /// <summary>What the boss decides. Changes start with the next quarter.</summary>
    public struct FirmPlan
    {
        /// <summary>The price against what others charge. 1 is the same.</summary>
        public Fix Price;

        /// <summary>Pay against the usual for the work.</summary>
        public Fix Pay;

        /// <summary>Staff against the usual number for the sites.</summary>
        public Fix Staff;

        /// <summary>Shares of sales.</summary>
        public Fix Marketing;
        public Fix Research;

        /// <summary>Days of materials to keep in store.</summary>
        public int StockDays;

        /// <summary>The share of each quarter's profit that goes to the owner.</summary>
        public Fix Payout;

        public static FirmPlan Usual => new FirmPlan
        {
            Price = Fix.One, Pay = Fix.One, Staff = Fix.One, Marketing = Fix.Ratio(2, 100), Research = Fix.Ratio(1, 100), StockDays = 30, Payout = Fix.Ratio(1, 2),
        };

        /// <summary>Says what is wrong with a plan, or returns null.</summary>
        public string? Problem()
        {
            if (Outside(Price, 50, 200)) return "The price must be from 50% to 200% of what others charge.";
            if (Outside(Pay, 60, 200)) return "Pay must be from 60% to 200% of the usual.";
            if (Outside(Staff, 40, 130)) return "Staff must be from 40% to 130% of the usual.";
            if (Outside(Marketing, 0, 25)) return "Marketing can be at most 25% of sales.";
            if (Outside(Research, 0, 25)) return "Research can be at most 25% of sales.";
            if (StockDays < 1 || StockDays > 180) return "Materials must cover from 1 to 180 days.";
            if (Outside(Payout, 0, 100)) return "The payout must be from 0% to 100% of profit.";
            return null;
        }

        public bool Same(FirmPlan other) => Price == other.Price && Pay == other.Pay && Staff == other.Staff && Marketing == other.Marketing && Research == other.Research && StockDays == other.StockDays && Payout == other.Payout;

        private static bool Outside(Fix value, int low, int high) => value < Fix.Ratio(low, 100) || value > Fix.Ratio(high, 100);

        public static FirmPlan Sync(StateSync s, FirmPlan p) => new FirmPlan
        {
            Price = s.Value("price", p.Price), Pay = s.Value("pay", p.Pay), Staff = s.Value("staff", p.Staff), Marketing = s.Value("marketing", p.Marketing),
            Research = s.Value("research", p.Research), StockDays = s.Value("stock_days", p.StockDays), Payout = s.Value("payout", p.Payout),
        };
    }

    /// <summary>One material in a business's own store.</summary>
    public sealed class FirmStock
    {
        public int Good { get; internal set; }

        /// <summary>In millionths of a unit, because small shops use very little at a time.</summary>
        public long Amount { get; internal set; }

        /// <summary>What it cost.</summary>
        public Money Value { get; internal set; }

        /// <summary>What is on the way from other regions, in millionths of a unit.</summary>
        public long Coming { get; internal set; }

        internal static FirmStock Sync(StateSync s, FirmStock stock)
        {
            stock ??= new FirmStock();
            stock.Good = s.Value("good", stock.Good);
            stock.Amount = s.Value("amount", stock.Amount);
            stock.Value = s.Value("value", stock.Value);
            stock.Coming = s.Value("coming", stock.Coming);
            return stock;
        }
    }

    /// <summary>A promise to take the same amount of a material every day at a fixed price.</summary>
    public sealed class FirmContract
    {
        public int Good { get; internal set; }

        /// <summary>Thousandths of a unit each day.</summary>
        public long Daily { get; internal set; }
        public Money UnitPrice { get; internal set; }
        public GameDate Until { get; internal set; }

        internal static FirmContract Sync(StateSync s, FirmContract contract)
        {
            contract ??= new FirmContract();
            contract.Good = s.Value("good", contract.Good);
            contract.Daily = s.Value("daily", contract.Daily);
            contract.UnitPrice = s.Value("unit_price", contract.UnitPrice);
            contract.Until = s.Value("until", contract.Until);
            return contract;
        }
    }

    /// <summary>A private business. Everything about it follows the same rules, whoever owns it.</summary>
    public sealed class Firm
    {
        public const int ReportsKept = 20;

        public int Number { get; internal set; }
        public FirmKind Kind { get; internal set; } = new FirmKind();
        /// <summary>The region at home, or -1 in another country.</summary>
        public int Region { get; internal set; }

        /// <summary>The country of the trade list it works in, or -1 at home.</summary>
        public int Country { get; internal set; } = -1;
        public bool IsAbroad => Country >= 0;

        /// <summary>How many hands the work takes there against home. Found again after loading.</summary>
        internal Fix Hands = Fix.One;
        public string Name { get; internal set; } = "";

        /// <summary>The business as a holder of money, and its bank account.</summary>
        public ActorId Actor { get; internal set; }
        public AccountId Account { get; internal set; }

        /// <summary>Who decides. Null for businesses that belong to people the game does not follow one by one.</summary>
        public ActorId? Owner { get; internal set; }

        /// <summary>The number of the business that holds this one, or 0.</summary>
        public int Parent { get; internal set; }

        /// <summary>The family trust that holds this one, or -1.</summary>
        public long Trust { get; internal set; } = -1;

        /// <summary>True when its money is the owner's own, with no business or trust in between.</summary>
        public bool IsHeldDirectly => Parent == 0 && Trust < 0;

        /// <summary>Its account at the broker, or -1 before it first buys shares.</summary>
        public AccountId Brokerage { get; set; } = new AccountId(-1);

        /// <summary>Where payouts go: the bank account of whoever holds it.</summary>
        public AccountId OwnerAccount { get; internal set; }
        public GameDate OwnedSince { get; internal set; }

        /// <summary>Until this day people are curious about it, so its name spreads faster. Only for a business that a player started.</summary>
        public GameDate NewUntil { get; internal set; }

        /// <summary>The first day on which it can try to go public again.</summary>
        public GameDate LaunchFrom { get; set; }

        public int Sites { get; internal set; }

        /// <summary>The staff that the jobs figure already counts, or -1 for a business that a player has just taken over.</summary>
        internal int StaffCounted = -1;
        /// <summary>The usual number of people for its places of work.</summary>
        public int UsualStaff => (int)WideMath.MulDiv(Kind.Staff * Sites, Hands.Raw, Fix.Scale);
        public int Staff => (int)(WideMath.MulDiv(Kind.Staff * Sites, (Plan.Staff * Hands).Raw, Fix.Scale));

        /// <summary>The days on which ordered sites open.</summary>
        public List<GameDate> Opening { get; } = new List<GameDate>();

        /// <summary>1 is usual for each of these.</summary>
        public Fix Quality { get; internal set; } = Fix.One;
        public Fix Reputation { get; internal set; } = Fix.One;
        public Fix Morale { get; internal set; } = Fix.One;

        /// <summary>Something happened there that customers and staff talk about.</summary>
        public void Feel(Fix reputation, Fix morale)
        {
            Reputation = reputation;
            Morale = morale;
        }

        /// <summary>Good and bad runs of customers.</summary>
        internal Fix Luck;

        /// <summary>No work is done before this day.</summary>
        public GameDate StoppedUntil { get; internal set; }

        public FirmPlan Plan { get; internal set; } = FirmPlan.Usual;
        public FirmPlan NextPlan { get; internal set; } = FirmPlan.Usual;

        /// <summary>Who changes the plan. Nobody takes over from an owner who does nothing.</summary>
        public PlanControl Control { get; internal set; } = PlanControl.Asks;

        /// <summary>True while a suggestion waits for the owner's answer. A new quarter brings a new one.</summary>
        public bool HasIdea { get; internal set; }
        public FirmPlan Idea { get; internal set; } = FirmPlan.Usual;

        /// <summary>The suggestion includes one more place of work.</summary>
        public bool IdeaSite { get; internal set; }

        /// <summary>Empty when an owner runs it.</summary>
        public string Manager { get; internal set; } = "";

        /// <summary>From 0 to 1. The world sets it from the owner's own skill when there is no manager.</summary>
        public Fix Skill { get; internal set; } = Fix.Ratio(1, 2);

        /// <summary>Hours a week that the owner puts in.</summary>
        public int OwnerHours { get; internal set; }

        /// <summary>One for each of the kind's inputs, in the same order.</summary>
        public List<FirmStock> Stocks { get; } = new List<FirmStock>();
        public List<FirmContract> Contracts { get; } = new List<FirmContract>();

        /// <summary>What was paid for materials that are still on the way.</summary>
        public Money OnTheWay { get; internal set; }

        /// <summary>Work for loads that the owner sends, in thousandths of a unit. It is done before other orders.</summary>
        public long Booked { get; internal set; }

        /// <summary>For a builder: what its own bids add to the costs. Below zero it bids only when told to.</summary>
        public Fix JobMargin { get; internal set; } = Fix.Ratio(8, 100);

        /// <summary>What sites and machines are worth on the books.</summary>
        public Money Property { get; internal set; }
        public Money Debt { get; internal set; }
        public Fix DebtRate { get; internal set; }

        /// <summary>What is paid back each month, besides interest.</summary>
        public Money Payment { get; internal set; }

        /// <summary>The owner pays the loan if the business cannot.</summary>
        public bool Guaranteed { get; internal set; }

        /// <summary>What it owes the Central Bank, at which rate, and what it pays back each month.</summary>
        public Money Emergency { get; internal set; }
        public Fix EmergencyRate { get; internal set; }
        public Money EmergencyPayment { get; internal set; }

        /// <summary>Costs that could not be paid.</summary>
        public Money Bills { get; internal set; }
        public GameDate BillsSince { get; internal set; }
        internal Money TaxLosses;

        /// <summary>Losses on shares and sold businesses. They only count against such gains.</summary>
        internal Money GainLosses;

        /// <summary>True when profit is taxed as the owner's own income. Changes at the start of a year.</summary>
        public bool PassesThrough { get; internal set; }
        public bool PassesNextYear { get; internal set; }

        /// <summary>What the owner paid for it.</summary>
        public Money Bought { get; internal set; }

        /// <summary>Money the owner put in and has not taken back. It comes back free of tax.</summary>
        public Money PutIn { get; internal set; }

        /// <summary>Profit the owner has paid tax on but left in the business.</summary>
        public Money TaxedProfit { get; internal set; }

        /// <summary>The asking price, or zero when it is not for sale.</summary>
        public Money Asking { get; internal set; }
        public GameDate ListedUntil { get; internal set; }

        /// <summary>How far below the asking price the seller would go. Hidden.</summary>
        internal Fix Patience;

        /// <summary>The seller will not talk again before this day.</summary>
        public GameDate TalksFrom { get; internal set; }

        /// <summary>The quarter so far.</summary>
        public FirmReport Current { get; internal set; } = new FirmReport();
        internal long Made, CouldMake;
        public List<FirmReport> Reports { get; } = new List<FirmReport>();

        /// <summary>While a new business works through its made-up past, no real money or goods move.</summary>
        internal bool Rehearsing;
        internal Money RehearsalCash, RehearsalKeeps;

        /// <summary>Only used by casinos.</summary>
        public TableBook Tables { get; internal set; } = new TableBook();

        public bool IsForSale => Asking > Money.Zero;

        /// <summary>True for players without a manager, and for small shops whose owner stands behind the counter.</summary>
        public bool RunByOwner => Manager.Length == 0;

        // Worked out from the plan and kept until it changes, because both are slow to find. Not saved.
        internal Fix PullPrice, PullOfPrice, ResearchShare = Fix.FromInt(-1), ResearchRoot, MarketingShare = Fix.FromInt(-1), MarketingRoot;

        /// <summary>A quarter's worth of reports back, added up.</summary>
        public Money LastYear(System.Func<FirmReport, Money> line)
        {
            Money total = Money.Zero;
            for (int i = System.Math.Max(0, Reports.Count - 4); i < Reports.Count; i++) total += line(Reports[i]);
            return total;
        }

        public Money StockValue
        {
            get
            {
                Money total = OnTheWay;
                foreach (FirmStock stock in Stocks) total += stock.Value;
                return total;
            }
        }

        internal void Sync(StateSync s)
        {
            Number = s.Value("number", Number);
            Region = s.Value("region", Region);
            Name = s.Value("name", Name);
            Actor = new ActorId(s.Value("actor", Actor.Value));
            Account = new AccountId(s.Value("account", Account.Value));
            long owner = s.Value("owner", Owner?.Value ?? -1);
            Owner = owner < 0 ? (ActorId?)null : new ActorId(owner);
            Parent = s.Value("parent", Parent);
            Trust = s.Value("trust", Trust);
            Brokerage = new AccountId(s.Value("brokerage", Brokerage.Value));
            OwnerAccount = new AccountId(s.Value("owner_account", OwnerAccount.Value));
            OwnedSince = s.Value("owned_since", OwnedSince);
            NewUntil = s.Value("new_until", NewUntil);
            LaunchFrom = s.Value("launch_from", LaunchFrom);
            Sites = s.Value("sites", Sites);
            StaffCounted = s.Value("staff_counted", StaffCounted);
            s.List("opening", Opening, (x, day) => x.Value("day", day));
            Quality = s.Value("quality", Quality);
            Reputation = s.Value("reputation", Reputation);
            Morale = s.Value("morale", Morale);
            Luck = s.Value("luck", Luck);
            StoppedUntil = s.Value("stopped_until", StoppedUntil);
            s.Group("plan", x => Plan = FirmPlan.Sync(x, Plan));
            s.Group("next_plan", x => NextPlan = FirmPlan.Sync(x, NextPlan));
            Control = (PlanControl)s.Value("control", (int)Control);
            HasIdea = s.Value("has_idea", HasIdea);
            s.Group("idea", x => Idea = FirmPlan.Sync(x, Idea));
            IdeaSite = s.Value("idea_site", IdeaSite);
            Manager = s.Value("manager", Manager);
            Skill = s.Value("skill", Skill);
            OwnerHours = s.Value("owner_hours", OwnerHours);
            s.List("stocks", Stocks, FirmStock.Sync);
            s.List("contracts", Contracts, FirmContract.Sync);
            OnTheWay = s.Value("on_the_way", OnTheWay);
            Booked = s.Value("booked", Booked);
            JobMargin = s.Value("job_margin", JobMargin);
            Property = s.Value("property", Property);
            Debt = s.Value("debt", Debt);
            DebtRate = s.Value("debt_rate", DebtRate);
            Payment = s.Value("payment", Payment);
            Guaranteed = s.Value("guaranteed", Guaranteed);
            Emergency = s.Value("emergency", Emergency);
            EmergencyRate = s.Value("emergency_rate", EmergencyRate);
            EmergencyPayment = s.Value("emergency_payment", EmergencyPayment);
            Bills = s.Value("bills", Bills);
            BillsSince = s.Value("bills_since", BillsSince);
            TaxLosses = s.Value("tax_losses", TaxLosses);
            GainLosses = s.Value("gain_losses", GainLosses);
            PassesThrough = s.Value("passes_through", PassesThrough);
            PassesNextYear = s.Value("passes_next_year", PassesNextYear);
            Bought = s.Value("bought", Bought);
            PutIn = s.Value("put_in", PutIn);
            TaxedProfit = s.Value("taxed_profit", TaxedProfit);
            Asking = s.Value("asking", Asking);
            ListedUntil = s.Value("listed_until", ListedUntil);
            Patience = s.Value("patience", Patience);
            TalksFrom = s.Value("talks_from", TalksFrom);
            s.Group("current", x => FirmReport.Sync(x, Current));
            Made = s.Value("made", Made);
            CouldMake = s.Value("could_make", CouldMake);
            s.List("reports", Reports, FirmReport.Sync);
        }
    }

    public enum FirmEventKind
    {
        /// <summary>Money for the owner. Tax-free up to what they put in.</summary>
        PaidOut = 1,

        /// <summary>The quarter's profit counts as the owner's own income.</summary>
        PassedOn = 2,
        SiteOpened = 3,
        Strike = 4,
        BillsUnpaid = 5,

        /// <summary>It is closed. The amount is what the owner got, or below zero what they still owe.</summary>
        Failed = 6,

        /// <summary>A buyer paid the amount.</summary>
        Sold = 7,

        /// <summary>A buyer offered too little.</summary>
        OfferRefused = 8,
        ContractEnded = 9,
        QuarterClosed = 10,

        /// <summary>The boss suggests a new plan and waits for the owner's answer.</summary>
        Suggests = 11,

        /// <summary>Materials from another region arrived.</summary>
        LoadArrived = 12,

        /// <summary>It handed one of the businesses it owns to whoever holds it, which counts as a payout of its value.</summary>
        HandedOver = 13,

        /// <summary>Guests of a casino with high limits won the amount in one day.</summary>
        BigWinner = 14,
    }

    /// <summary>Something that the owner needs to hear about or pay tax on.</summary>
    public readonly struct FirmEvent
    {
        public readonly Firm Firm;
        public readonly FirmEventKind Kind;
        public readonly Money Amount;

        /// <summary>The part that is taxed: a dividend, or the gain on a sale.</summary>
        public readonly Money Taxed;

        /// <summary>The material that arrived, or -1.</summary>
        public readonly int Good;

        public FirmEvent(Firm firm, FirmEventKind kind, Money amount = default, Money taxed = default, int good = -1)
        {
            Good = good;
            Firm = firm;
            Kind = kind;
            Amount = amount;
            Taxed = taxed;
        }
    }
}
