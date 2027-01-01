using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;

namespace Tycoon.Sim.World
{
    /// <summary>Anything an owner does with one private business.</summary>
    public abstract class FirmCommand : Command
    {
        protected FirmCommand(int firm) { Firm = firm; }

        /// <summary>The number of the business.</summary>
        public int Firm { get; private set; }

        public override void Sync(StateSync s) => Firm = s.Value("firm", Firm);
    }

    /// <summary>Starts a new business with one place of work. Its number is given when it starts.</summary>
    public sealed class FoundFirm : FirmCommand
    {
        public FoundFirm(string type, string region, string name, Money money, int weeklyHours, int parent = 0, string city = "") : base(0)
        {
            City = city;
            Parent = parent;
            Type = type;
            Region = region;
            Name = name;
            Money = money;
            WeeklyHours = weeklyHours;
        }

        /// <summary>The kind of business, by its ID.</summary>
        public string Type { get; private set; }
        public string Region { get; private set; }
        public string Name { get; private set; }

        /// <summary>What the owner puts in. It pays for the first place of work, and the rest stays in the bank.</summary>
        public Money Money { get; private set; }
        public int WeeklyHours { get; private set; }

        /// <summary>The business that pays for it and owns it, or 0 for the player.</summary>
        public int Parent { get; private set; }

        /// <summary>The city in which a casino goes up, or empty if it does not matter.</summary>
        public string City { get; private set; }
        public override string Kind => "found_firm";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Type = s.Value("type", Type);
            Region = s.Value("region", Region);
            Name = s.Value("name", Name);
            Money = s.Value("cents", Money);
            WeeklyHours = s.Value("weekly_hours", WeeklyHours);
            Parent = s.Value("parent", Parent);
            City = s.Value("city", City);
        }
    }

    /// <summary>Offers a price for a private business that is for sale.</summary>
    public sealed class BuyFirm : FirmCommand
    {
        public BuyFirm(int firm, Money offer, int parent = 0) : base(firm)
        {
            Parent = parent;
            Offer = offer;
        }

        public Money Offer { get; private set; }

        /// <summary>The business that pays for it and owns it, or 0 for the player.</summary>
        public int Parent { get; private set; }
        public override string Kind => "buy_firm";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Offer = s.Value("offer", Offer);
            Parent = s.Value("parent", Parent);
        }
    }

    /// <summary>
    /// Gives a business another holder. Above zero is the number of another business of the player, below zero a family trust.
    /// Zero hands it one step up: from a business to whoever holds that one, or from a trust to its heir.
    /// </summary>
    public sealed class MoveFirm : FirmCommand
    {
        public MoveFirm(int firm, int to) : base(firm) { To = to; }
        public int To { get; private set; }
        public override string Kind => "move_firm";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            To = s.Value("to", To);
        }
    }

    /// <summary>The plan for the next quarter, and whether the boss may change it every quarter.</summary>
    public sealed class SetFirmPlan : FirmCommand
    {
        public SetFirmPlan(int firm, FirmPlan plan, bool automatic) : base(firm)
        {
            Plan = plan;
            Automatic = automatic;
        }

        public FirmPlan Plan { get; private set; }
        public bool Automatic { get; private set; }
        public override string Kind => "set_firm_plan";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            s.Group("plan", x => Plan = FirmPlan.Sync(x, Plan));
            Automatic = s.Value("automatic", Automatic);
        }
    }

    /// <summary>Whether the plan is changed by the owner, by the manager, or by the manager after asking.</summary>
    public sealed class SetFirmControl : FirmCommand
    {
        public SetFirmControl(int firm, PlanControl control) : base(firm) { Control = control; }
        public PlanControl Control { get; private set; }
        public override string Kind => "set_firm_control";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Control = (PlanControl)s.Value("control", (int)Control);
        }
    }

    /// <summary>The owner's yes or no to what the manager suggests.</summary>
    public sealed class AnswerFirmIdea : FirmCommand
    {
        public AnswerFirmIdea(int firm, bool yes) : base(firm) { Yes = yes; }
        public bool Yes { get; private set; }
        public override string Kind => "answer_firm_idea";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Yes = s.Value("yes", Yes);
        }
    }

    /// <summary>Hires a manager of level 1 to 3, or takes over with level 0 and some hours a week.</summary>
    public sealed class SetFirmBoss : FirmCommand
    {
        public SetFirmBoss(int firm, int level, int weeklyHours) : base(firm)
        {
            Level = level;
            WeeklyHours = weeklyHours;
        }

        public int Level { get; private set; }
        public int WeeklyHours { get; private set; }
        public override string Kind => "set_firm_boss";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Level = s.Value("level", Level);
            WeeklyHours = s.Value("weekly_hours", WeeklyHours);
        }
    }

    /// <summary>Moves money between the owner's bank account and the business.</summary>
    public sealed class MoveFirmMoney : FirmCommand
    {
        public MoveFirmMoney(int firm, Money amount, bool intoFirm) : base(firm)
        {
            Amount = amount;
            IntoFirm = intoFirm;
        }

        public Money Amount { get; private set; }
        public bool IntoFirm { get; private set; }
        public override string Kind => "move_firm_money";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Amount = s.Value("cents", Amount);
            IntoFirm = s.Value("into_firm", IntoFirm);
        }
    }

    /// <summary>A loan to the business. With a guarantee the owner pays it if the business cannot.</summary>
    public sealed class BorrowForFirm : FirmCommand
    {
        public BorrowForFirm(int firm, Money amount, bool guaranteed) : base(firm)
        {
            Amount = amount;
            Guaranteed = guaranteed;
        }

        public Money Amount { get; private set; }
        public bool Guaranteed { get; private set; }
        public override string Kind => "borrow_for_firm";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Amount = s.Value("cents", Amount);
            Guaranteed = s.Value("guaranteed", Guaranteed);
        }
    }

    /// <summary>Asks the Central Bank for a loan that ordinary lenders do not give.</summary>
    public sealed class AskReserveForFirm : FirmCommand
    {
        public AskReserveForFirm(int firm, Money amount) : base(firm) { Amount = amount; }
        public Money Amount { get; private set; }
        public override string Kind => "ask_reserve_for_firm";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Amount = s.Value("cents", Amount);
        }
    }

    /// <summary>Pays back part of the business's loan early.</summary>
    public sealed class RepayFirmLoan : FirmCommand
    {
        public RepayFirmLoan(int firm, Money amount) : base(firm)
        {
            Amount = amount;
        }

        public Money Amount { get; private set; }
        public override string Kind => "repay_firm_loan";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Amount = s.Value("cents", Amount);
        }
    }

    /// <summary>Fixes the price of a material for 6, 12 or 24 months.</summary>
    public sealed class SignContract : FirmCommand
    {
        public SignContract(int firm, string good, int months, Fix share) : base(firm)
        {
            Good = good;
            Months = months;
            Share = share;
        }

        public string Good { get; private set; }
        public int Months { get; private set; }
        public Fix Share { get; private set; }
        public override string Kind => "sign_contract";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Good = s.Value("good", Good);
            Months = s.Value("months", Months);
            Share = s.Value("share", Share);
        }
    }

    /// <summary>Buys some days of a material at today's price.</summary>
    public sealed class StockUp : FirmCommand
    {
        public StockUp(int firm, string good, int days) : base(firm)
        {
            Good = good;
            Days = days;
        }

        public string Good { get; private set; }
        public int Days { get; private set; }
        public override string Kind => "stock_up";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Good = s.Value("good", Good);
            Days = s.Value("days", Days);
        }
    }

    /// <summary>Buys some days of a material in another region or another country and has it brought.</summary>
    public sealed class OrderMaterials : FirmCommand
    {
        public OrderMaterials(int firm, string good, string from, string way, int days) : base(firm)
        {
            Good = good;
            From = from;
            Way = way;
            Days = days;
        }

        public string Good { get; private set; }
        public string From { get; private set; }
        public string Way { get; private set; }
        public int Days { get; private set; }
        public override string Kind => "order_materials";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Good = s.Value("good", Good);
            From = s.Value("from", From);
            Way = s.Value("way", Way);
            Days = s.Value("days", Days);
        }
    }

    /// <summary>Orders more places of work.</summary>
    public sealed class OpenFirmSites : FirmCommand
    {
        public OpenFirmSites(int firm, int count) : base(firm)
        {
            Count = count;
        }

        public int Count { get; private set; }
        public override string Kind => "open_firm_sites";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Count = s.Value("count", Count);
        }
    }

    /// <summary>Closes one place of work.</summary>
    public sealed class CloseFirmSite : FirmCommand
    {
        public CloseFirmSite(int firm) : base(firm) { }
        public override string Kind => "close_firm_site";
    }

    /// <summary>Puts a business up for sale at a lowest price, or takes it off the market with zero.</summary>
    public sealed class OfferFirm : FirmCommand
    {
        public OfferFirm(int firm, Money lowest) : base(firm)
        {
            Lowest = lowest;
        }

        public Money Lowest { get; private set; }
        public override string Kind => "offer_firm";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Lowest = s.Value("cents", Lowest);
        }
    }

    /// <summary>Sells a business today at a low price.</summary>
    public sealed class SellFirm : FirmCommand
    {
        public SellFirm(int firm) : base(firm) { }
        public override string Kind => "sell_firm";
    }

    /// <summary>Ends a business, sells its things and pays what it owes.</summary>
    public sealed class CloseFirm : FirmCommand
    {
        public CloseFirm(int firm) : base(firm) { }
        public override string Kind => "close_firm";
    }

    /// <summary>Gives a business a new name.</summary>
    public sealed class RenameFirm : FirmCommand
    {
        public RenameFirm(int firm, string name) : base(firm)
        {
            Name = name;
        }

        public string Name { get; private set; }
        public override string Kind => "rename_firm";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Name = s.Value("name", Name);
        }
    }

    /// <summary>Chooses how profit is taxed from January.</summary>
    public sealed class SetFirmTax : FirmCommand
    {
        public SetFirmTax(int firm, bool passesThrough) : base(firm)
        {
            PassesThrough = passesThrough;
        }

        public bool PassesThrough { get; private set; }
        public override string Kind => "set_firm_tax";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            PassesThrough = s.Value("passes_through", PassesThrough);
        }
    }

    /// <summary>Names a price for a building job. Zero takes it back.</summary>
    public sealed class BidForJob : FirmCommand
    {
        public BidForJob(int firm, int job, Money price) : base(firm)
        {
            Job = job;
            Price = price;
        }

        public int Job { get; private set; }
        public Money Price { get; private set; }
        public override string Kind => "bid_for_job";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Job = s.Value("job", Job);
            Price = s.Value("price", Price);
        }
    }

    /// <summary>What a builder's own bids add to its costs. Below zero it bids only when told to.</summary>
    public sealed class SetJobMargin : FirmCommand
    {
        public SetJobMargin(int firm, Fix margin) : base(firm)
        {
            Margin = margin;
        }

        public Fix Margin { get; private set; }
        public override string Kind => "set_job_margin";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Margin = s.Value("margin", Margin);
        }
    }
}
