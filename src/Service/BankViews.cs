using System.Collections.Generic;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;

namespace Tycoon.Service
{
    /// <summary>All banks, the rules they live by, and what the player has to do with them.</summary>
    public sealed class BanksView
    {
        /// <summary>False in worlds without banks. Then everything else is empty.</summary>
        public bool Exists;
        public GameDate Today;
        public List<BankQuote> Mine { get; } = new List<BankQuote>();

        /// <summary>All others, the largest first.</summary>
        public List<BankQuote> Others { get; } = new List<BankQuote>();

        /// <summary>What the player waits for, or null.</summary>
        public BankApplicationView? Waiting;

        // The rules.
        public Fix Lowest, Buffer, Reserves;
        public Money InsuredLimit;

        /// <summary>How much more a loan to the owner counts than a normal business loan.</summary>
        public Fix OwnerWeight;

        // How banks are doing.
        public Fix Worry;
        public Money InsuranceFund;
        public Money AllDeposits;
        public Fix DepositRate;

        /// <summary>Newest first.</summary>
        public List<BankFailure> Failures { get; } = new List<BankFailure>();
    }

    /// <summary>One bank in a list.</summary>
    public sealed class BankQuote
    {
        public int Number;
        public string Name = "";
        public string Size = "";

        /// <summary>The region, or "whole country".</summary>
        public string Region = "";

        /// <summary>A family, a listed company, or "You".</summary>
        public string Owner = "";

        /// <summary>For a bank of a listed company: its ID.</summary>
        public string CompanyId = "";
        public bool Mine;

        /// <summary>What the owners want for it, or zero if it cannot be bought.</summary>
        public Money Wanted;
        public Money Worth;
        public Money Deposits;
        public int Branches;
        public Fix Ratio, Needed;
        public BankStage Stage;
        public Fix Trust;

        /// <summary>True while depositors are taking their money out.</summary>
        public bool IsRun;

        /// <summary>True while its manager waits for an answer.</summary>
        public bool Asks;
        public Money LastProfit;
        public Money YearProfit;
    }

    public sealed class BankApplicationView
    {
        public BankAsk Ask;
        public string Name = "";
        public string Size = "";
        public Money Needed;
        public GameDate Answer;
        public bool WaitsForMoney;
    }

    /// <summary>What it takes to open a bank.</summary>
    public sealed class OpenBankView
    {
        public List<BankSizeView> Sizes { get; } = new List<BankSizeView>();

        /// <summary>IDs and names, in the same order.</summary>
        public List<string> RegionIds { get; } = new List<string>();
        public List<string> Regions { get; } = new List<string>();
        public Money Cash;

        /// <summary>What the Central Bank holds against the player, one sentence each. It asks for more capital then.</summary>
        public List<string> Against { get; } = new List<string>();

        /// <summary>A name nobody uses.</summary>
        public string Name = "";

        /// <summary>Why the player cannot apply now, or empty.</summary>
        public string Refusal = "";
    }

    public sealed class BankSizeView
    {
        public string Id = "";
        public string Name = "";
        public string About = "";
        public Money Capital, Fee, Setup, BranchPrice, BranchDeposits;
        public int ReviewDays, MostBranches;
        public bool OneRegion;
    }

    /// <summary>One kind of loan of one bank.</summary>
    public sealed class BankLoansView
    {
        public LoanKind Kind;
        public string Name = "";
        public string About = "";
        public Money Balance;

        /// <summary>What borrowers pay on average, and what is lost in a year as things are now.</summary>
        public Fix Rate, Loss;
        public Fix Weight;
    }

    /// <summary>One bank with everything the player may know about it.</summary>
    public sealed class BankView
    {
        public BankQuote Quote = new BankQuote();
        public GameDate Today;

        // The books.
        public Money Cash, Bonds, Property, OwnerLoans, LentToBanks, Assets;
        public Money Insured, Uninsured, OwedToBanks, Emergency, Capital;

        /// <summary>Money the owner put in while owing own banks. It does not count.</summary>
        public Money NotCounted;
        public List<BankLoansView> Loans { get; } = new List<BankLoansView>();

        // Safety.
        public Fix Lowest, ExtraBuffer, StressRatio, StressPass;
        public bool HasStress;

        /// <summary>What the bonds would win or lose if they were sold now.</summary>
        public Money BondGain;
        public Fix BondRate, BondYears;

        /// <summary>If all interest rates rose by two points: on bonds at once, and on a year's interest.</summary>
        public Money BondsIfRise, InterestIfRise;
        public Money ReservesNeeded, Missing;
        public GameDate RaiseBy, NextExam, StoppedUntil;
        public bool IsStopped;
        public Fix Controls, LeastControls, Known;
        public Fix DepositRate, MarketRate;

        /// <summary>What it could lose before the Central Bank steps in.</summary>
        public Money CanLose;

        /// <summary>What the capital ratio would be if a deep crisis came today, and what could be paid out within days.</summary>
        public Fix CrisisRatio;
        public Money PaysWithinDays;

        // For the owner.
        /// <summary>The one choice that sets the plan, what each choice would lead to, and what the plan of today leads to.</summary>
        public BankStyle Style;
        public List<BankStyleView> Styles { get; } = new List<BankStyleView>();
        public BankOutlook Outlook;

        /// <summary>What its owner got out of it over the last four quarters.</summary>
        public Money YearPaid;
        public BankPlan Plan;
        public PlanControl Control;

        /// <summary>A suggestion that waits for an answer.</summary>
        public bool HasIdea;
        public BankPlan Idea;
        public int IdeaBranches;
        public string Manager = "";
        public int ManagerLevel;
        public Money ManagerPay;
        public Fix Skill;
        public int HoursNeeded;
        public List<BankManagerOffer> Managers { get; } = new List<BankManagerOffer>();
        public Money Basis, Asking, QuickPrice, BuyBackPrice, OwedByOwner;
        public Fix OwnerPart;
        public Money MostOut;
        public Money BranchPrice;
        public int MostBranches;

        /// <summary>The next size, or null for the largest.</summary>
        public BankSizeView? Next;

        /// <summary>What the Central Bank would lend at its emergency window, and its rate.</summary>
        public Money WindowRoom;
        public Fix WindowRate;

        // For a buyer.
        public GameDate TalksFrom;
        public Money Cushion;
        public Money BuyFee;

        /// <summary>Newest first.</summary>
        public List<BankReport> Reports { get; } = new List<BankReport>();
        public BankReport Current = new BankReport();
        public List<BankNote> Notes { get; } = new List<BankNote>();
    }

    /// <summary>One way of running a bank, and a year's profit with it in normal times and in a deep crisis.</summary>
    public sealed class BankStyleView
    {
        public BankStyle Style;
        public BankOutlook Outlook;
    }

    /// <summary>What a plan would lead to, as far as anyone can tell today.</summary>
    public sealed class BankPlanView
    {
        /// <summary>Why the plan cannot be used, or empty.</summary>
        public string Problem = "";
        public Fix DepositRate;

        /// <summary>What people would keep in the bank after a while, and what they keep now.</summary>
        public Money DepositsWanted, Deposits;
        public Money YearlyCosts;
        public List<BankPlanLoansView> Loans { get; } = new List<BankPlanLoansView>();
    }

    public sealed class BankPlanLoansView
    {
        public LoanKind Kind;
        public string Name = "";

        /// <summary>For new loans: what borrowers pay, and what is lost in a normal year.</summary>
        public Fix Rate, Loss;

        /// <summary>What people would borrow, and what the bank would like to lend.</summary>
        public Money Wanted, Goal;
    }

    /// <summary>What the player's own bank would lend them.</summary>
    public sealed class OwnerLoanView
    {
        public string Name = "";

        /// <summary>Why it may not lend now, or empty.</summary>
        public string Refusal = "";
        public Money Most;
        public Fix Rate;
        public int Shortest, Longest;

        /// <summary>For each dollar lent, the capital that must stand behind it.</summary>
        public Fix Behind;
        public Money Owed;
        public Fix Ratio, Needed;
    }
}
