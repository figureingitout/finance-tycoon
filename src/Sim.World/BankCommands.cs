using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>Something a player does with one bank, or to get one.</summary>
    public abstract class BankCommand : Command
    {
        protected BankCommand(int bank) { Bank = bank; }

        /// <summary>The number of the bank, or 0 if there is none yet.</summary>
        public int Bank { get; private set; }
        public override void Sync(StateSync s) => Bank = s.Value("bank", Bank);
    }

    /// <summary>Asks the Central Bank for a charter. The capital and the setup are paid when it says yes.</summary>
    public sealed class ApplyForBank : BankCommand
    {
        public ApplyForBank(string size, string region, string name, Money capital) : base(0)
        {
            Size = size;
            Region = region;
            Name = name;
            Capital = capital;
        }

        public string Size { get; private set; }
        public string Region { get; private set; }
        public string Name { get; private set; }
        public Money Capital { get; private set; }
        public override string Kind => "apply_for_bank";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Size = s.Value("size", Size);
            Region = s.Value("region", Region);
            Name = s.Value("name", Name);
            Capital = s.Value("cents", Capital);
        }
    }

    /// <summary>Agrees on a price with the owners of a bank and asks the Central Bank for its yes.</summary>
    public sealed class ApplyToBuyBank : BankCommand
    {
        public ApplyToBuyBank(int bank, Money offer) : base(bank)
        {
            Offer = offer;
        }

        public Money Offer { get; private set; }
        public override string Kind => "apply_to_buy_bank";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Offer = s.Value("cents", Offer);
        }
    }

    /// <summary>Asks to become a bank of the next size.</summary>
    public sealed class ApplyForBankSize : BankCommand
    {
        public ApplyForBankSize(int bank) : base(bank) { }
        public override string Kind => "apply_for_bank_size";
    }

    /// <summary>Ends the wait for an answer.</summary>
    public sealed class WithdrawBankApplication : BankCommand
    {
        public WithdrawBankApplication() : base(0) { }
        public override string Kind => "withdraw_bank_application";
    }

    /// <summary>Rates, lending and everything else, and whether managers may change it every quarter.</summary>
    public sealed class SetBankPlan : BankCommand
    {
        public SetBankPlan(int bank, BankPlan plan, bool automatic) : base(bank)
        {
            Plan = plan;
            Automatic = automatic;
        }

        public BankPlan Plan { get; private set; }
        public bool Automatic { get; private set; }
        public override string Kind => "set_bank_plan";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            s.Group("plan", x => Plan = BankPlan.SyncPlan(x, Plan));
            Automatic = s.Value("automatic", Automatic);
        }
    }

    /// <summary>Careful, balanced or aggressive. Everything else about the plan follows from it.</summary>
    public sealed class SetBankStyle : BankCommand
    {
        public SetBankStyle(int bank, BankStyle style) : base(bank) { Style = style; }
        public BankStyle Style { get; private set; }
        public override string Kind => "set_bank_style";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Style = (BankStyle)s.Value("style", (int)Style);
        }
    }

    /// <summary>Whether the plan is changed by the owner, by the manager, or by the manager after asking.</summary>
    public sealed class SetBankControl : BankCommand
    {
        public SetBankControl(int bank, PlanControl control) : base(bank) { Control = control; }
        public PlanControl Control { get; private set; }
        public override string Kind => "set_bank_control";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Control = (PlanControl)s.Value("control", (int)Control);
        }
    }

    /// <summary>The owner's yes or no to what the manager suggests.</summary>
    public sealed class AnswerBankIdea : BankCommand
    {
        public AnswerBankIdea(int bank, bool yes) : base(bank) { Yes = yes; }
        public bool Yes { get; private set; }
        public override string Kind => "answer_bank_idea";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Yes = s.Value("yes", Yes);
        }
    }

    /// <summary>Hires a manager of level 1 to 3, or takes over with level 0.</summary>
    public sealed class SetBankBoss : BankCommand
    {
        public SetBankBoss(int bank, int level) : base(bank)
        {
            Level = level;
        }

        public int Level { get; private set; }
        public override string Kind => "set_bank_boss";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Level = s.Value("level", Level);
        }
    }

    /// <summary>Moves money between the owner's own account and the bank's capital.</summary>
    public sealed class MoveBankMoney : BankCommand
    {
        public MoveBankMoney(int bank, Money amount, bool intoBank) : base(bank)
        {
            Amount = amount;
            IntoBank = intoBank;
        }

        public Money Amount { get; private set; }
        public bool IntoBank { get; private set; }
        public override string Kind => "move_bank_money";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Amount = s.Value("cents", Amount);
            IntoBank = s.Value("into_bank", IntoBank);
        }
    }

    /// <summary>Opens branches, or closes them with a number below zero.</summary>
    public sealed class ChangeBranches : BankCommand
    {
        public ChangeBranches(int bank, int count) : base(bank)
        {
            Count = count;
        }

        public int Count { get; private set; }
        public override string Kind => "change_branches";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Count = s.Value("count", Count);
        }
    }

    /// <summary>Sells some of the bank's bonds at today's price.</summary>
    public sealed class SellBankBonds : BankCommand
    {
        public SellBankBonds(int bank, Money amount) : base(bank)
        {
            Amount = amount;
        }

        public Money Amount { get; private set; }
        public override string Kind => "sell_bank_bonds";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Amount = s.Value("cents", Amount);
        }
    }

    /// <summary>A loan from the bank to its owner.</summary>
    public sealed class BorrowFromBank : BankCommand
    {
        public BorrowFromBank(int bank, Money amount, int months) : base(bank)
        {
            Amount = amount;
            Months = months;
        }

        public Money Amount { get; private set; }
        public int Months { get; private set; }
        public override string Kind => "borrow_from_bank";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Amount = s.Value("cents", Amount);
            Months = s.Value("months", Months);
        }
    }

    /// <summary>Puts a bank up for sale at a lowest price, or takes it off the market with zero.</summary>
    public sealed class OfferBank : BankCommand
    {
        public OfferBank(int bank, Money lowest) : base(bank)
        {
            Lowest = lowest;
        }

        public Money Lowest { get; private set; }
        public override string Kind => "offer_bank";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Lowest = s.Value("cents", Lowest);
        }
    }

    /// <summary>Sells a bank today at a low price.</summary>
    public sealed class SellBank : BankCommand
    {
        public SellBank(int bank) : base(bank) { }
        public override string Kind => "sell_bank";
    }

    /// <summary>Gives a bank a new name.</summary>
    public sealed class RenameBank : BankCommand
    {
        public RenameBank(int bank, string name) : base(bank)
        {
            Name = name;
        }

        public string Name { get; private set; }
        public override string Kind => "rename_bank";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Name = s.Value("name", Name);
        }
    }

    /// <summary>A loan from the Central Bank's emergency window.</summary>
    public sealed class AskReserveForBank : BankCommand
    {
        public AskReserveForBank(int bank, Money amount) : base(bank)
        {
            Amount = amount;
        }

        public Money Amount { get; private set; }
        public override string Kind => "ask_reserve_for_bank";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Amount = s.Value("cents", Amount);
        }
    }

    /// <summary>Pays back such a loan early.</summary>
    public sealed class RepayReserveForBank : BankCommand
    {
        public RepayReserveForBank(int bank, Money amount) : base(bank)
        {
            Amount = amount;
        }

        public Money Amount { get; private set; }
        public override string Kind => "repay_reserve_for_bank";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Amount = s.Value("cents", Amount);
        }
    }

    /// <summary>Buys the Central Bank's part of a rescued bank.</summary>
    public sealed class BuyBackBank : BankCommand
    {
        public BuyBackBank(int bank) : base(bank) { }
        public override string Kind => "buy_back_bank";
    }
}
