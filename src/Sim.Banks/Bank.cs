using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Tycoon.Tests")]

namespace Tycoon.Sim.Banks
{
    /// <summary>What the Central Bank has done about a bank, from nothing to taking it over.</summary>
    public enum BankStage
    {
        Sound = 0,

        /// <summary>Below the buffer: nothing is paid out, and the owner gets no loans.</summary>
        Warned = 1,

        /// <summary>Below the lowest ratio: lending may not grow.</summary>
        Limited = 2,

        /// <summary>The owner must put money in by a certain day.</summary>
        MustRaise = 3,

        /// <summary>The Central Bank's people run it.</summary>
        Managed = 4,
    }

    /// <summary>The one choice that sets everything else about a bank.</summary>
    public enum BankStyle
    {
        /// <summary>The owner set the plan, or a family of the game's own has its own way.</summary>
        Own = 0,
        Careful = 1,
        Balanced = 2,
        Aggressive = 3,
    }

    /// <summary>How a bank is run. Rates are what is added to those of the market.</summary>
    public struct BankPlan
    {
        public Fix DepositExtra;
        public Fix MortgageExtra, PersonalExtra, BusinessExtra, MarginExtra;

        /// <summary>How new lending is split, in parts of 100.</summary>
        public int Mortgage, Personal, Business, Margin;

        /// <summary>The weakest band of credit score that still gets a loan, from 1 to 5.</summary>
        public int LowestBand;

        /// <summary>The part of all its money that it wants to lend, and the part of deposits kept in cash. The rest goes into government bonds.</summary>
        public Fix Lend;
        public Fix Cash;
        public int BondYears;

        /// <summary>Against the usual.</summary>
        public Fix Fees, Staff, Controls;

        /// <summary>The part of profit that goes to the owner.</summary>
        public Fix Payout;

        public static BankPlan Usual => new BankPlan
        {
            Mortgage = 45, Personal = 12, Business = 40, Margin = 3, LowestBand = 3, Lend = Fix.Ratio(68, 100), Cash = Fix.Ratio(10, 100), BondYears = 5,
            Fees = Fix.One, Staff = Fix.One, Controls = Fix.One, Payout = Fix.Ratio(40, 100),
        };

        public readonly Fix ExtraOf(LoanKind kind) => kind == LoanKind.Mortgage ? MortgageExtra : kind == LoanKind.Personal ? PersonalExtra : kind == LoanKind.Business ? BusinessExtra : MarginExtra;
        public readonly int ShareOf(LoanKind kind) => kind == LoanKind.Mortgage ? Mortgage : kind == LoanKind.Personal ? Personal : kind == LoanKind.Business ? Business : Margin;

        public void SetExtra(LoanKind kind, Fix value)
        {
            if (kind == LoanKind.Mortgage) MortgageExtra = value;
            else if (kind == LoanKind.Personal) PersonalExtra = value;
            else if (kind == LoanKind.Business) BusinessExtra = value;
            else MarginExtra = value;
        }

        public void SetShare(LoanKind kind, int value)
        {
            if (kind == LoanKind.Mortgage) Mortgage = value;
            else if (kind == LoanKind.Personal) Personal = value;
            else if (kind == LoanKind.Business) Business = value;
            else Margin = value;
        }

        /// <summary>Why a plan cannot be used, or empty.</summary>
        public readonly string Problem()
        {
            Fix low = Fix.Ratio(-3, 100), high = Fix.Ratio(6, 100);
            foreach (Fix extra in new[] { MortgageExtra, PersonalExtra, BusinessExtra, MarginExtra })
                if (extra < low || extra > high) return "Loan rates can be from 3% below to 6% above the market.";
            if (DepositExtra < low || DepositExtra > Fix.Ratio(4, 100)) return "The deposit rate can be from 3% below to 4% above the market.";
            if (Mortgage < 0 || Personal < 0 || Business < 0 || Margin < 0 || Mortgage + Personal + Business + Margin != 100) return "The four kinds of loans must add up to 100%.";
            if (LowestBand < 1 || LowestBand > 5) return "Choose a credit score band.";
            if (Lend < Fix.Zero || Lend > Fix.Ratio(95, 100)) return "A bank can lend up to 95% of its money.";
            if (Cash < Fix.Zero || Cash > Fix.Ratio(60, 100)) return "Cash can be up to 60% of deposits.";
            if (BondYears < 1 || BondYears > 10) return "Bonds can run from 1 to 10 years.";
            if (Fees < Fix.Zero || Fees > Fix.FromInt(3)) return "Fees can be up to three times the usual.";
            if (Staff < Fix.Ratio(5, 10) || Staff > Fix.Ratio(15, 10)) return "Staff can be from 50% to 150% of the usual.";
            if (Controls < Fix.Ratio(3, 10) || Controls > Fix.FromInt(2)) return "Spending on controls can be from 30% to 200% of the usual.";
            return Payout < Fix.Zero || Payout > Fix.One ? "The payout can be from 0% to 100% of profit." : "";
        }

        public readonly bool Same(BankPlan o) => DepositExtra == o.DepositExtra && MortgageExtra == o.MortgageExtra && PersonalExtra == o.PersonalExtra && BusinessExtra == o.BusinessExtra && MarginExtra == o.MarginExtra
            && Mortgage == o.Mortgage && Personal == o.Personal && Business == o.Business && Margin == o.Margin && LowestBand == o.LowestBand && Lend == o.Lend && Cash == o.Cash && BondYears == o.BondYears
            && Fees == o.Fees && Staff == o.Staff && Controls == o.Controls && Payout == o.Payout;

        internal static BankPlan Sync(StateSync s, BankPlan p)
        {
            p.DepositExtra = s.Value("deposit_extra", p.DepositExtra);
            p.MortgageExtra = s.Value("mortgage_extra", p.MortgageExtra);
            p.PersonalExtra = s.Value("personal_extra", p.PersonalExtra);
            p.BusinessExtra = s.Value("business_extra", p.BusinessExtra);
            p.MarginExtra = s.Value("margin_extra", p.MarginExtra);
            p.Mortgage = s.Value("mortgage", p.Mortgage);
            p.Personal = s.Value("personal", p.Personal);
            p.Business = s.Value("business", p.Business);
            p.Margin = s.Value("margin", p.Margin);
            p.LowestBand = s.Value("lowest_band", p.LowestBand);
            p.Lend = s.Value("lend", p.Lend);
            p.Cash = s.Value("cash", p.Cash);
            p.BondYears = s.Value("bond_years", p.BondYears);
            p.Fees = s.Value("fees", p.Fees);
            p.Staff = s.Value("staff", p.Staff);
            p.Controls = s.Value("controls", p.Controls);
            p.Payout = s.Value("payout", p.Payout);
            return p;
        }

        /// <summary>For commands, which carry a plan.</summary>
        public static BankPlan SyncPlan(StateSync s, BankPlan plan) => Sync(s, plan);
    }

    /// <summary>All loans of one kind together.</summary>
    public sealed class LoanBook
    {
        public Money Balance { get; internal set; }

        /// <summary>The average yearly rate. For loans that follow the base rate, what is added to it.</summary>
        public Fix Rate { get; internal set; }

        /// <summary>The part that is lost in a normal year.</summary>
        public Fix Loss { get; internal set; }

        internal void Add(Money amount, Fix rate, Fix loss)
        {
            if (amount <= Money.Zero) return;
            Fix part = Fix.Ratio(amount.Cents, (Balance + amount).Cents);
            Rate += (rate - Rate) * part;
            Loss += (loss - Loss) * part;
            Balance += amount;
        }

        internal void Sync(StateSync s)
        {
            Balance = s.Value("balance", Balance);
            Rate = s.Value("rate", Rate);
            Loss = s.Value("loss", Loss);
        }
    }

    /// <summary>One quarter of a bank. Costs are positive numbers.</summary>
    public sealed class BankReport
    {
        public int Year, Quarter;
        public Money Interest, BondIncome, Fees;

        /// <summary>Income that is no reason to pay more for the bank: what its own owner paid above the base rate, and what money beyond its needs earned.</summary>
        public Money Aside;
        public Money PaidToSavers, OtherInterest, Losses, Costs, Insurance;

        /// <summary>Won or lost by selling bonds before they ended.</summary>
        public Money BondSales;
        public Money Fines, Tax;
        public Money PaidIn, PaidOut;

        // At the end of the quarter.
        public Money Cash, Loans, Bonds, Deposits, Capital;
        public Fix Ratio, Trust;

        public Money BeforeTax => Interest + BondIncome + Fees + BondSales - PaidToSavers - OtherInterest - Losses - Costs - Insurance - Fines;
        public Money Profit => BeforeTax - Tax;

        internal static BankReport Sync(StateSync s, BankReport r)
        {
            r ??= new BankReport();
            r.Year = s.Value("year", r.Year);
            r.Quarter = s.Value("quarter", r.Quarter);
            r.Interest = s.Value("interest", r.Interest);
            r.Aside = s.Value("aside", r.Aside);
            r.BondIncome = s.Value("bond_income", r.BondIncome);
            r.Fees = s.Value("fees", r.Fees);
            r.PaidToSavers = s.Value("paid_to_savers", r.PaidToSavers);
            r.OtherInterest = s.Value("other_interest", r.OtherInterest);
            r.Losses = s.Value("losses", r.Losses);
            r.Costs = s.Value("costs", r.Costs);
            r.Insurance = s.Value("insurance", r.Insurance);
            r.BondSales = s.Value("bond_sales", r.BondSales);
            r.Fines = s.Value("fines", r.Fines);
            r.Tax = s.Value("tax", r.Tax);
            r.PaidIn = s.Value("paid_in", r.PaidIn);
            r.PaidOut = s.Value("paid_out", r.PaidOut);
            r.Cash = s.Value("cash", r.Cash);
            r.Loans = s.Value("loans", r.Loans);
            r.Bonds = s.Value("bonds", r.Bonds);
            r.Deposits = s.Value("deposits", r.Deposits);
            r.Capital = s.Value("capital", r.Capital);
            r.Ratio = s.Value("ratio", r.Ratio);
            r.Trust = s.Value("trust", r.Trust);
            return r;
        }
    }

    /// <summary>Something that the Central Bank did or found at one bank.</summary>
    public readonly struct BankNote
    {
        public readonly GameDate Date;
        public readonly string Text;

        public BankNote(GameDate date, string text)
        {
            Date = date;
            Text = text;
        }

        internal static BankNote Sync(StateSync s, BankNote n) => new BankNote(s.Value("date", n.Date), s.Value("text", n.Text ?? ""));
    }

    /// <summary>A bank with all it owns and owes. Its capital is never stored: it is what is left when debts are taken from assets.</summary>
    public sealed class Bank
    {
        public const int ReportsKept = 12, NotesKept = 24;

        public int Number { get; internal set; }
        public string Name { get; internal set; } = "";
        public BankSize Size { get; internal set; } = null!;

        /// <summary>The region of its branches, or -1 for the whole country.</summary>
        public int Region { get; internal set; }

        /// <summary>The person who owns it, or null.</summary>
        public ActorId? Owner { get; internal set; }
        public AccountId OwnerAccount { get; internal set; }

        /// <summary>For banks without a person: whose bank it is.</summary>
        public string Family { get; internal set; } = "";

        /// <summary>The ID of the listed company it belongs to, or empty.</summary>
        public string Company { get; internal set; } = "";
        public ActorId Actor { get; internal set; }
        public AccountId Account { get; internal set; }
        public GameDate Since { get; internal set; }

        /// <summary>What the owner paid for it and put in, less what was given back.</summary>
        public Money Basis { get; internal set; }

        /// <summary>The owner's part. The Central Bank has the rest after a rescue.</summary>
        public Fix OwnerPart { get; internal set; } = Fix.One;
        public GameDate RescuedOn { get; internal set; }

        // What it owns, besides the cash on its account.
        public List<LoanBook> Loans { get; } = new List<LoanBook> { new LoanBook(), new LoanBook(), new LoanBook(), new LoanBook() };
        public Money OwnerLoans { get; internal set; }

        /// <summary>What a family owner pays for its loans. Loans to people have their own rates.</summary>
        public Fix OwnerRate { get; internal set; }
        public Money Bonds { get; internal set; }
        public Fix BondRate { get; internal set; }
        public Fix BondYears { get; internal set; }
        public Money Property { get; internal set; }
        public int Branches { get; internal set; }

        // What it owes.
        public Money Insured { get; internal set; }
        public Money Uninsured { get; internal set; }
        public Money Emergency { get; internal set; }
        public Fix EmergencyRate { get; internal set; }

        /// <summary>Money its owner put in while owing an own bank. It does not count as capital up to what is still owed.</summary>
        public Money PaidWhileOwing { get; internal set; }

        // How it is run.
        public BankPlan Plan { get; internal set; }

        /// <summary>What the owner chose. The plan then follows it every quarter.</summary>
        public BankStyle Style { get; internal set; }

        /// <summary>Who changes the plan.</summary>
        public PlanControl Control { get; internal set; } = PlanControl.Asks;

        /// <summary>True while a suggestion waits for the owner's answer. A new quarter brings a new one.</summary>
        public bool HasIdea { get; internal set; }
        public BankPlan Idea { get; internal set; }

        /// <summary>How many new branches the suggestion includes.</summary>
        public int IdeaBranches { get; internal set; }
        public string Manager { get; internal set; } = "";
        public int ManagerLevel { get; internal set; }
        public Fix Skill { get; internal set; }

        /// <summary>From 0 to 1: how much risk its people like.</summary>
        public Fix Appetite { get; internal set; }

        // How it is seen.
        public Fix Trust { get; internal set; } = Fix.One;

        /// <summary>How well people around the branches know it, up to 1.</summary>
        public Fix Known { get; internal set; }

        /// <summary>How well its controls work, from 0 to 100.</summary>
        public Fix ControlScore { get; internal set; }

        /// <summary>The part of deposits that left in the last days. It fades.</summary>
        public Fix Leaving { get; internal set; }
        internal Fix Luck = Fix.One;
        internal Money OldLosses;

        // Supervision.
        public BankStage Stage { get; internal set; }
        public Fix ExtraBuffer { get; internal set; }
        public GameDate RaiseBy { get; internal set; }
        public GameDate NextExam { get; internal set; }
        public GameDate StoppedUntil { get; internal set; }

        /// <summary>True when someone took the bank away from its managers by hand. It stays so until they give it back.</summary>
        public bool HeldByHand { get; internal set; }

        /// <summary>What the ratio would be after the last imagined crisis.</summary>
        public Fix StressRatio { get; internal set; }
        public bool HasStress { get; internal set; }
        internal int ShortDays;
        internal bool WasRunning;

        /// <summary>The lowest price at which the owner would sell, or zero.</summary>
        public Money Asking { get; internal set; }
        public GameDate TalksFrom { get; internal set; }

        public BankReport Current { get; internal set; } = new BankReport();

        /// <summary>Newest last.</summary>
        public List<BankReport> Reports { get; } = new List<BankReport>();
        public List<BankNote> Notes { get; } = new List<BankNote>();

        public Money Deposits => Insured + Uninsured;
        public bool IsListed => Company.Length > 0;
        public bool RunByOwner => Owner != null && ManagerLevel == 0;
        public const int HoursNeeded = 30;
        public int OwnerHours => RunByOwner && Stage != BankStage.Managed ? HoursNeeded : 0;
        public LoanBook Of(LoanKind kind) => Loans[(int)kind];

        public Money Lent
        {
            get
            {
                Money total = Money.Zero;
                foreach (LoanBook book in Loans) total += book.Balance;
                return total;
            }
        }

        /// <summary>Adds up something over the last four finished quarters.</summary>
        public Money LastYear(Func<BankReport, Money> what)
        {
            Money total = Money.Zero;
            for (int i = Math.Max(0, Reports.Count - 4); i < Reports.Count; i++) total += what(Reports[i]);
            return total;
        }

        internal void Note(GameDate today, string text)
        {
            Notes.Add(new BankNote(today, text));
            if (Notes.Count > NotesKept) Notes.RemoveAt(0);
        }

        internal void Sync(StateSync s)
        {
            Number = s.Value("number", Number);
            Name = s.Value("name", Name);
            Region = s.Value("region", Region);
            long owner = s.Value("owner", Owner?.Value ?? 0L);
            Owner = owner == 0 ? (ActorId?)null : new ActorId(owner);
            OwnerAccount = new AccountId(s.Value("owner_account", OwnerAccount.Value));
            Family = s.Value("family", Family);
            Company = s.Value("company", Company);
            Actor = new ActorId(s.Value("actor", Actor.Value));
            Account = new AccountId(s.Value("account", Account.Value));
            Since = s.Value("since", Since);
            Basis = s.Value("basis", Basis);
            OwnerPart = s.Value("owner_part", OwnerPart);
            RescuedOn = s.Value("rescued_on", RescuedOn);
            foreach (LoanTermsName name in Names) s.Group(name.Text, Loans[name.At].Sync);
            OwnerLoans = s.Value("owner_loans", OwnerLoans);
            OwnerRate = s.Value("owner_rate", OwnerRate);
            Bonds = s.Value("bonds", Bonds);
            BondRate = s.Value("bond_rate", BondRate);
            BondYears = s.Value("bond_years", BondYears);
            Property = s.Value("property", Property);
            Branches = s.Value("branches", Branches);
            Insured = s.Value("insured", Insured);
            Uninsured = s.Value("uninsured", Uninsured);
            Emergency = s.Value("emergency", Emergency);
            EmergencyRate = s.Value("emergency_rate", EmergencyRate);
            PaidWhileOwing = s.Value("paid_while_owing", PaidWhileOwing);
            s.Group("plan", x => Plan = BankPlan.Sync(x, Plan));
            Style = (BankStyle)s.Value("style", (int)Style);
            Control = (PlanControl)s.Value("control", (int)Control);
            HasIdea = s.Value("has_idea", HasIdea);
            s.Group("idea", x => Idea = BankPlan.Sync(x, Idea));
            IdeaBranches = s.Value("idea_branches", IdeaBranches);
            Manager = s.Value("manager", Manager);
            ManagerLevel = s.Value("manager_level", ManagerLevel);
            Skill = s.Value("skill", Skill);
            Appetite = s.Value("appetite", Appetite);
            Trust = s.Value("trust", Trust);
            Known = s.Value("known", Known);
            ControlScore = s.Value("control_score", ControlScore);
            Leaving = s.Value("leaving", Leaving);
            Luck = s.Value("luck", Luck);
            OldLosses = s.Value("old_losses", OldLosses);
            Stage = (BankStage)s.Value("stage", (int)Stage);
            ExtraBuffer = s.Value("extra_buffer", ExtraBuffer);
            RaiseBy = s.Value("raise_by", RaiseBy);
            NextExam = s.Value("next_exam", NextExam);
            StoppedUntil = s.Value("stopped_until", StoppedUntil);
            HeldByHand = s.Value("held_by_hand", HeldByHand);
            StressRatio = s.Value("stress_ratio", StressRatio);
            HasStress = s.Value("has_stress", HasStress);
            ShortDays = s.Value("short_days", ShortDays);
            WasRunning = s.Value("was_running", WasRunning);
            Asking = s.Value("asking", Asking);
            TalksFrom = s.Value("talks_from", TalksFrom);
            s.Group("current", x => Current = BankReport.Sync(x, Current));
            s.List("reports", Reports, BankReport.Sync);
            s.List("notes", Notes, BankNote.Sync);
        }

        private readonly struct LoanTermsName
        {
            public readonly int At;
            public readonly string Text;

            public LoanTermsName(LoanKind kind, string text)
            {
                At = (int)kind;
                Text = text;
            }
        }

        private static readonly LoanTermsName[] Names =
        {
            new LoanTermsName(LoanKind.Mortgage, "mortgages"), new LoanTermsName(LoanKind.Personal, "personal"), new LoanTermsName(LoanKind.Business, "business"), new LoanTermsName(LoanKind.Margin, "margin"),
        };
    }

    /// <summary>Money that one bank lent another overnight. It is renewed until the borrower can pay.</summary>
    public sealed class BankToBank
    {
        public int Lender { get; internal set; }
        public int Borrower { get; internal set; }
        public Money Amount { get; internal set; }

        internal static BankToBank Sync(StateSync s, BankToBank loan)
        {
            loan ??= new BankToBank();
            loan.Lender = s.Value("lender", loan.Lender);
            loan.Borrower = s.Value("borrower", loan.Borrower);
            loan.Amount = s.Value("amount", loan.Amount);
            return loan;
        }
    }

    /// <summary>A bank's loan to the person who owns it. When the bank changes hands or fails, someone else takes over the loan.</summary>
    public sealed class OwnerLoan
    {
        public int Lender { get; internal set; }
        public ActorId Person { get; internal set; }

        /// <summary>The loan's number on the person's credit file.</summary>
        public int Account { get; internal set; }
        /// <summary>What the person still owes.</summary>
        public Money Left { get; internal set; }

        /// <summary>What the bank still counts on. Less than what is owed when payments are long overdue.</summary>
        public Money Booked { get; internal set; }
        public Fix Rate { get; internal set; }
        public GameDate Began { get; internal set; }

        internal static OwnerLoan Sync(StateSync s, OwnerLoan loan)
        {
            loan ??= new OwnerLoan();
            loan.Lender = s.Value("lender", loan.Lender);
            loan.Person = new ActorId(s.Value("person", loan.Person.Value));
            loan.Account = s.Value("account", loan.Account);
            loan.Left = s.Value("left", loan.Left);
            loan.Booked = s.Value("booked", loan.Booked);
            loan.Rate = s.Value("rate", loan.Rate);
            loan.Began = s.Value("began", loan.Began);
            return loan;
        }
    }

    public enum BankAsk
    {
        Open = 1,
        Buy = 2,

        /// <summary>To become a bank of the next size.</summary>
        Grow = 3,
    }

    /// <summary>Someone waits for the Central Bank's answer.</summary>
    public sealed class BankApplication
    {
        public int Number { get; internal set; }
        public BankAsk Ask { get; internal set; }
        public ActorId Person { get; internal set; }
        public string Size { get; internal set; } = "";
        public int Region { get; internal set; }
        public string Name { get; internal set; } = "";

        /// <summary>The bank it is about, or 0 for a new one.</summary>
        public int Bank { get; internal set; }

        /// <summary>The capital for a new bank, or the price of an old one.</summary>
        public Money Money { get; internal set; }
        public GameDate Answer { get; internal set; }

        /// <summary>True once the answer was yes and only the money is missing.</summary>
        public bool WaitsForMoney { get; internal set; }

        internal static BankApplication Sync(StateSync s, BankApplication a)
        {
            a ??= new BankApplication();
            a.Number = s.Value("number", a.Number);
            a.Ask = (BankAsk)s.Value("ask", (int)a.Ask);
            a.Person = new ActorId(s.Value("person", a.Person.Value));
            a.Size = s.Value("size", a.Size);
            a.Region = s.Value("region", a.Region);
            a.Name = s.Value("name", a.Name);
            a.Bank = s.Value("bank", a.Bank);
            a.Money = s.Value("money", a.Money);
            a.Answer = s.Value("answer", a.Answer);
            a.WaitsForMoney = s.Value("waits_for_money", a.WaitsForMoney);
            return a;
        }
    }

    public enum BankEnd
    {
        Sold = 1,
        Closed = 2,
        Rescued = 3,
    }

    /// <summary>What happened to a bank that could not go on, and who lost what.</summary>
    public sealed class BankFailure
    {
        public int Bank;
        public string Name = "";
        public GameDate Date;
        public BankEnd End;
        public string Why = "";

        /// <summary>The bank that took it over, or empty.</summary>
        public string Buyer = "";
        public Money Assets, Deposits;

        /// <summary>What deposit insurance had to add, and what large depositors, other banks and the Central Bank lost.</summary>
        public Money FromInsurance, SaversLost, BanksLost, CentralBankLost;

        /// <summary>What was left for the owner. For a rescue, what the Central Bank put in is in <see cref="FromCentralBank"/>.</summary>
        public Money OwnerGot, FromCentralBank;

        internal static BankFailure Sync(StateSync s, BankFailure f)
        {
            f ??= new BankFailure();
            f.Bank = s.Value("bank", f.Bank);
            f.Name = s.Value("name", f.Name);
            f.Date = s.Value("date", f.Date);
            f.End = (BankEnd)s.Value("end", (int)f.End);
            f.Why = s.Value("why", f.Why);
            f.Buyer = s.Value("buyer", f.Buyer);
            f.Assets = s.Value("assets", f.Assets);
            f.Deposits = s.Value("deposits", f.Deposits);
            f.FromInsurance = s.Value("from_insurance", f.FromInsurance);
            f.SaversLost = s.Value("savers_lost", f.SaversLost);
            f.BanksLost = s.Value("banks_lost", f.BanksLost);
            f.CentralBankLost = s.Value("central_bank_lost", f.CentralBankLost);
            f.OwnerGot = s.Value("owner_got", f.OwnerGot);
            f.FromCentralBank = s.Value("from_central_bank", f.FromCentralBank);
            return f;
        }
    }

    /// <summary>Something in a person's past that counts when they want a bank: a fine, a removal or a failed bank.</summary>
    public readonly struct OwnerMark
    {
        public readonly ActorId Person;
        public readonly GameDate Date;
        public readonly int Points;
        public readonly string Text;

        public OwnerMark(ActorId person, GameDate date, int points, string text)
        {
            Person = person;
            Date = date;
            Points = points;
            Text = text;
        }

        internal static OwnerMark Sync(StateSync s, OwnerMark m) => new OwnerMark(new ActorId(s.Value("person", m.Person.Value)), s.Value("date", m.Date), s.Value("points", m.Points), s.Value("text", m.Text ?? ""));
    }

    public enum BankEventKind
    {
        /// <summary>For the owner only.</summary>
        Told = 1,

        /// <summary>The owner should look at it soon.</summary>
        Warned = 2,

        /// <summary>For everybody. A size of one means that the Central Bank says it.</summary>
        News = 3,

        /// <summary>The owner got a part of the profit.</summary>
        PaidOut = 4,

        /// <summary>The bank has a new owner, or is gone. The gain is what the old owner made on it.</summary>
        Gone = 5,

        /// <summary>A failure hurts the whole economy. The gain is the push to spending.</summary>
        Shock = 6,

        /// <summary>A listed company must make good a loss at its bank.</summary>
        CompanyLoss = 7,

        /// <summary>The Central Bank got the amount back. The gain is what the bank still owed it.</summary>
        WindowSettled = 8,

        /// <summary>The Central Bank's part of a rescued bank was sold.</summary>
        StakeSold = 9,
    }

    public readonly struct BankEvent
    {
        public readonly BankEventKind Kind;
        public readonly int Bank;
        public readonly ActorId? Owner;
        public readonly string Text;
        public readonly Money Amount, Gain;
        public readonly Fix Size;
        public readonly GameDate OwnedSince;

        public BankEvent(BankEventKind kind, Bank? bank, string text, Money amount = default, Money gain = default, Fix size = default)
        {
            Kind = kind;
            Bank = bank?.Number ?? 0;
            Owner = bank?.Owner;
            Text = text;
            Amount = amount;
            Gain = gain;
            Size = size;
            OwnedSince = bank?.Since ?? default;
        }
    }
}
