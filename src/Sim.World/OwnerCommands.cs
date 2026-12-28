using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>Why somebody with more rights than a player stepped in. Every such action names one.</summary>
    public enum OwnerReason
    {
        /// <summary>To steady the economy.</summary>
        Stability = 1,

        /// <summary>To protect lenders, workers or shareholders.</summary>
        Protection = 2,

        /// <summary>Somebody broke the rules.</summary>
        RulesBroken = 3,

        /// <summary>Somebody gained from a fault in the game.</summary>
        Exploit = 4,

        /// <summary>To put an earlier mistake right.</summary>
        Correction = 5,

        /// <summary>To try something out.</summary>
        Test = 6,
    }

    /// <summary>
    /// Wraps an action of the game's owner, an admin or a moderator with the reason for it. The wrapped action goes
    /// through the same checks and the same log as a player's.
    /// </summary>
    public sealed class OwnerAction : Command
    {
        public OwnerAction(OwnerReason reason, Command? action)
        {
            Reason = reason;
            Action = action;
        }

        public OwnerReason Reason { get; private set; }
        public Command? Action { get; private set; }
        public override string Kind => "owner_action";

        public override void Sync(StateSync s)
        {
            Reason = (OwnerReason)s.Value("reason", (int)Reason);
            string action = s.Value("action", Action?.Kind ?? "");
            if (s.Loading) Action = action == Kind ? null : Create(action);
            if (Action != null) s.Group("what", Action.Sync);
        }
    }

    /// <summary>Something that only works inside an <see cref="OwnerAction"/>.</summary>
    public abstract class OwnerCommand : Command
    {
        /// <summary>True for steps that change much at once. Each kind can be used once in a game day.</summary>
        public virtual bool IsHeavy => false;
    }

    /// <summary>How many bonds the Central Bank holds beyond the usual, and whether it decides that itself.</summary>
    public sealed class SetBondGoal : OwnerCommand
    {
        public SetBondGoal(Fix goal, bool automatic)
        {
            Goal = goal;
            Automatic = automatic;
        }

        public Fix Goal { get; private set; }
        public bool Automatic { get; private set; }
        public override string Kind => "set_bond_goal";
        public override bool IsHeavy => true;

        public override void Sync(StateSync s)
        {
            Goal = s.Value("goal", Goal);
            Automatic = s.Value("automatic", Automatic);
        }
    }

    /// <summary>A loan from the Central Bank on terms picked by hand.</summary>
    public sealed class LendByHand : OwnerCommand
    {
        public LendByHand(BorrowerKind to, long borrower, Money amount, Fix rate, int lot = -1)
        {
            To = to;
            Borrower = borrower;
            Amount = amount;
            Rate = rate;
            Lot = lot;
        }

        public BorrowerKind To { get; private set; }
        public long Borrower { get; private set; }
        public Money Amount { get; private set; }
        public Fix Rate { get; private set; }

        /// <summary>For a person: the lot that stands behind the loan.</summary>
        public int Lot { get; private set; }
        public override string Kind => "lend_by_hand";
        public override bool IsHeavy => true;

        public override void Sync(StateSync s)
        {
            To = (BorrowerKind)s.Value("to", (int)To);
            Borrower = s.Value("borrower", Borrower);
            Amount = s.Value("amount", Amount);
            Rate = s.Value("rate", Rate);
            Lot = s.Value("lot", Lot);
        }
    }

    /// <summary>The Central Bank wants a loan back now.</summary>
    public sealed class CallLoan : OwnerCommand
    {
        public CallLoan(int loan) { Loan = loan; }
        public int Loan { get; private set; }
        public override string Kind => "call_loan";
        public override bool IsHeavy => true;
        public override void Sync(StateSync s) => Loan = s.Value("loan", Loan);
    }

    /// <summary>Whether somebody can borrow from the Central Bank at all.</summary>
    public sealed class SetCreditStop : OwnerCommand
    {
        public SetCreditStop(BorrowerKind to, long borrower, bool stopped)
        {
            To = to;
            Borrower = borrower;
            Stopped = stopped;
        }

        public BorrowerKind To { get; private set; }
        public long Borrower { get; private set; }
        public bool Stopped { get; private set; }
        public override string Kind => "set_credit_stop";

        public override void Sync(StateSync s)
        {
            To = (BorrowerKind)s.Value("to", (int)To);
            Borrower = s.Value("borrower", Borrower);
            Stopped = s.Value("stopped", Stopped);
        }
    }

    public enum CompanyStep
    {
        /// <summary>A loan and money for new shares, on the usual terms.</summary>
        Rescue = 1,

        /// <summary>A court cuts its debt and lenders get most of it.</summary>
        Reorganize = 2,

        /// <summary>Everything is sold and the company ends.</summary>
        Close = 3,

        /// <summary>Its shares leave the exchange and everyone is paid the last price.</summary>
        Delist = 4,
    }

    /// <summary>Puts a listed company through one of the processes that companies go through by themselves.</summary>
    public sealed class DecideCompany : OwnerCommand
    {
        public DecideCompany(string company, CompanyStep step)
        {
            Company = company;
            Step = step;
        }

        public string Company { get; private set; }
        public CompanyStep Step { get; private set; }
        public override string Kind => "decide_company";
        public override bool IsHeavy => true;

        public override void Sync(StateSync s)
        {
            Company = s.Value("company", Company);
            Step = (CompanyStep)s.Value("step", (int)Step);
        }
    }

    public sealed class RenameCompany : OwnerCommand
    {
        public const int LongestName = 40;

        public RenameCompany(string company, string name, string ticker)
        {
            Company = company;
            Name = name;
            Ticker = ticker;
        }

        public string Company { get; private set; }
        public string Name { get; private set; }
        public string Ticker { get; private set; }
        public override string Kind => "rename_company";

        public override void Sync(StateSync s)
        {
            Company = s.Value("company", Company);
            Name = s.Value("name", Name);
            Ticker = s.Value("ticker", Ticker);
        }
    }

    /// <summary>Whether companies need a yes before their first shares are sold.</summary>
    public sealed class SetLaunchApproval : OwnerCommand
    {
        public SetLaunchApproval(bool needed) { Needed = needed; }
        public bool Needed { get; private set; }
        public override string Kind => "set_launch_approval";
        public override void Sync(StateSync s) => Needed = s.Value("needed", Needed);
    }

    public sealed class DecideLaunch : OwnerCommand
    {
        public DecideLaunch(int launch, bool approved)
        {
            Launch = launch;
            Approved = approved;
        }

        public int Launch { get; private set; }
        public bool Approved { get; private set; }
        public override string Kind => "decide_launch";

        public override void Sync(StateSync s)
        {
            Launch = s.Value("launch", Launch);
            Approved = s.Value("approved", Approved);
        }
    }

    /// <summary>What someone's account can still do.</summary>
    public enum AccountState
    {
        Open = 0,

        /// <summary>No money can be moved.</summary>
        Frozen = 1,

        /// <summary>Nothing can be done at all.</summary>
        Suspended = 2,
    }

    /// <summary>The only owner's tool that moderators have too.</summary>
    public sealed class SetAccountState : OwnerCommand
    {
        public SetAccountState(ActorId person, AccountState state)
        {
            Person = person;
            State = state;
        }

        public ActorId Person { get; private set; }
        public AccountState State { get; private set; }
        public override string Kind => "set_account_state";

        public override void Sync(StateSync s)
        {
            Person = new ActorId(s.Value("person", Person.Value));
            State = (AccountState)s.Value("state", (int)State);
        }
    }

    /// <summary>Points added to someone's credit score, or taken off, until this is changed again.</summary>
    public sealed class CorrectScore : OwnerCommand
    {
        public const int Most = 300;

        public CorrectScore(ActorId person, int points)
        {
            Person = person;
            Points = points;
        }

        public ActorId Person { get; private set; }
        public int Points { get; private set; }
        public override string Kind => "correct_score";

        public override void Sync(StateSync s)
        {
            Person = new ActorId(s.Value("person", Person.Value));
            Points = s.Value("points", Points);
        }
    }

    /// <summary>Money that somebody should never have had goes from their bank account to the government.</summary>
    public sealed class TakeBack : OwnerCommand
    {
        public TakeBack(ActorId person, Money amount)
        {
            Person = person;
            Amount = amount;
        }

        public ActorId Person { get; private set; }
        public Money Amount { get; private set; }
        public override string Kind => "take_back";
        public override bool IsHeavy => true;

        public override void Sync(StateSync s)
        {
            Person = new ActorId(s.Value("person", Person.Value));
            Amount = s.Value("amount", Amount);
        }
    }

    /// <summary>New money from the Central Bank, as a gift. It never has to be paid back and is not taxed.</summary>
    public sealed class GiveMoney : OwnerCommand
    {
        public GiveMoney(ActorId person, Money amount)
        {
            Person = person;
            Amount = amount;
        }

        public ActorId Person { get; private set; }
        public Money Amount { get; private set; }
        public override string Kind => "give_money";
        public override bool IsHeavy => true;

        public override void Sync(StateSync s)
        {
            Person = new ActorId(s.Value("person", Person.Value));
            Amount = s.Value("amount", Amount);
        }
    }

    /// <summary>Makers of one good stand partly still in one region, as after a storm or a fire.</summary>
    public sealed class StopMakers : OwnerCommand
    {
        public StopMakers(string good, string region, Fix share, int days)
        {
            Good = good;
            Region = region;
            Share = share;
            Days = days;
        }

        public string Good { get; private set; }
        public string Region { get; private set; }
        public Fix Share { get; private set; }
        public int Days { get; private set; }
        public override string Kind => "stop_makers";
        public override bool IsHeavy => true;

        public override void Sync(StateSync s)
        {
            Good = s.Value("good", Good);
            Region = s.Value("region", Region);
            Share = s.Value("share", Share);
            Days = s.Value("days", Days);
        }
    }

    /// <summary>Starts a recession, a boom or any other event in the world.</summary>
    public sealed class StartEvent : OwnerCommand
    {
        public StartEvent(string what, string place, bool atOnce)
        {
            Event = what;
            Place = place;
            AtOnce = atOnce;
        }

        /// <summary>Which kind of event.</summary>
        public string Event { get; private set; }

        /// <summary>The city, or the number of the line of business. Empty leaves it to the dice.</summary>
        public string Place { get; private set; }

        /// <summary>True if it happens now, without any warning signs.</summary>
        public bool AtOnce { get; private set; }
        public override string Kind => "start_event";
        public override bool IsHeavy => true;

        public override void Sync(StateSync s)
        {
            Event = s.Value("event", Event);
            Place = s.Value("place", Place);
            AtOnce = s.Value("at_once", AtOnce);
        }
    }

    /// <summary>Only the owner can do this, and nobody can become a second owner.</summary>
    public sealed class GrantRole : OwnerCommand
    {
        public GrantRole(ActorId person, Role role)
        {
            Person = person;
            Role = role;
        }

        public ActorId Person { get; private set; }
        public Role Role { get; private set; }
        public override string Kind => "grant_role";
        public override bool IsHeavy => true;

        public override void Sync(StateSync s)
        {
            Person = new ActorId(s.Value("person", Person.Value));
            Role = (Role)s.Value("role", (int)Role);
        }
    }

    /// <summary>
    /// Written into the log right after an earlier copy of the world was opened, so that going back leaves a trace.
    /// It names every owner's action that was undone, because those are no longer in the log themselves.
    /// </summary>
    public sealed class NoteRollback : OwnerCommand
    {
        public NoteRollback(GameDate from, long actions, string lastSeal, string undone)
        {
            From = from;
            Actions = actions;
            LastSeal = lastSeal;
            Undone = undone;
        }

        /// <summary>The day the world had reached before it went back.</summary>
        public GameDate From { get; private set; }

        /// <summary>How many logged actions were undone, by anyone.</summary>
        public long Actions { get; private set; }

        /// <summary>The fingerprint of the last undone line, which stands for all lines before it.</summary>
        public string LastSeal { get; private set; }
        public string Undone { get; private set; }
        public override string Kind => "note_rollback";

        public override void Sync(StateSync s)
        {
            From = s.Value("from", From);
            Actions = s.Value("actions", Actions);
            LastSeal = s.Value("last_seal", LastSeal);
            Undone = s.Value("undone", Undone);
        }
    }

    /// <summary>What every bank must have in capital and cash, and up to what savings are insured. By itself the buffer moves with the economy.</summary>
    public sealed class SetBankRules : OwnerCommand
    {
        public SetBankRules(Fix lowest, Fix buffer, Fix reserves, Money insuredLimit, bool automatic)
        {
            Lowest = lowest;
            Buffer = buffer;
            Reserves = reserves;
            InsuredLimit = insuredLimit;
            Automatic = automatic;
        }

        public Fix Lowest { get; private set; }
        public Fix Buffer { get; private set; }
        public Fix Reserves { get; private set; }
        public Money InsuredLimit { get; private set; }
        public bool Automatic { get; private set; }
        public override string Kind => "set_bank_rules";
        public override bool IsHeavy => true;

        public override void Sync(StateSync s)
        {
            Lowest = s.Value("lowest", Lowest);
            Buffer = s.Value("buffer", Buffer);
            Reserves = s.Value("reserves", Reserves);
            InsuredLimit = s.Value("insured_limit", InsuredLimit);
            Automatic = s.Value("automatic", Automatic);
        }
    }

    public enum BankStep
    {
        Examine = 1,

        /// <summary>Its lending may not grow for some days. With 0 days it may again.</summary>
        StopLending = 2,

        /// <summary>The Central Bank's people run it until it is given back.</summary>
        TakeOver = 3,
        GiveBack = 4,

        /// <summary>New money for nine tenths of the bank.</summary>
        Rescue = 5,

        /// <summary>It loses its charter. A sound bank takes it over, or everything is sold.</summary>
        Close = 6,
    }

    /// <summary>Does something about one bank.</summary>
    public sealed class DecideBank : OwnerCommand
    {
        public DecideBank(int bank, BankStep step, int days = 0)
        {
            Bank = bank;
            Step = step;
            Days = days;
        }

        public int Bank { get; private set; }
        public BankStep Step { get; private set; }
        public int Days { get; private set; }
        public override string Kind => "decide_bank";
        public override bool IsHeavy => Step == BankStep.TakeOver || Step == BankStep.Rescue || Step == BankStep.Close;

        public override void Sync(StateSync s)
        {
            Bank = s.Value("bank", Bank);
            Step = (BankStep)s.Value("step", (int)Step);
            Days = s.Value("days", Days);
        }
    }

    /// <summary>Answers someone who wants a bank, before the usual day.</summary>
    public sealed class DecideBankApplication : OwnerCommand
    {
        public DecideBankApplication(int application, bool approved)
        {
            Application = application;
            Approved = approved;
        }

        public int Application { get; private set; }
        public bool Approved { get; private set; }
        public override string Kind => "decide_bank_application";

        public override void Sync(StateSync s)
        {
            Application = s.Value("application", Application);
            Approved = s.Value("approved", Approved);
        }
    }
}
