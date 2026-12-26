using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.World
{
    public enum BorrowerKind
    {
        /// <summary>The borrower is a number on the exchange.</summary>
        Company = 1,

        /// <summary>The borrower is the number of a private business.</summary>
        Firm = 2,

        /// <summary>The borrower is a person, and the lot is what stands behind the loan.</summary>
        Person = 3,

        /// <summary>The borrower is the number of a bank.</summary>
        Bank = 4,
    }

    /// <summary>One loan from the Central Bank.</summary>
    public sealed class ReserveLoan
    {
        public int Number { get; internal set; }
        public BorrowerKind Kind { get; internal set; }

        /// <summary>A place on the exchange, the number of a private business, or a person.</summary>
        public long Borrower { get; internal set; }
        public string Name { get; internal set; } = "";
        public GameDate Began { get; internal set; }
        public Money Lent { get; internal set; }

        /// <summary>What is still owed.</summary>
        public Money Left { get; internal set; }
        public Fix Rate { get; internal set; }
        public int Months { get; internal set; }

        /// <summary>For a person: the loan's number on the credit file, and the lot behind it.</summary>
        public int Account { get; internal set; }
        public int Lot { get; internal set; } = -1;

        /// <summary>True when it was part of a rescue.</summary>
        public bool IsRescue { get; internal set; }

        internal static ReserveLoan Sync(StateSync s, ReserveLoan loan)
        {
            loan ??= new ReserveLoan();
            loan.Number = s.Value("number", loan.Number);
            loan.Kind = (BorrowerKind)s.Value("kind", (int)loan.Kind);
            loan.Borrower = s.Value("borrower", loan.Borrower);
            loan.Name = s.Value("name", loan.Name);
            loan.Began = s.Value("began", loan.Began);
            loan.Lent = s.Value("lent", loan.Lent);
            loan.Left = s.Value("left", loan.Left);
            loan.Rate = s.Value("rate", loan.Rate);
            loan.Months = s.Value("months", loan.Months);
            loan.Account = s.Value("account", loan.Account);
            loan.Lot = s.Value("lot", loan.Lot);
            loan.IsRescue = s.Value("is_rescue", loan.IsRescue);
            return loan;
        }
    }

    /// <summary>Shares the Central Bank got for a rescue and has not sold yet.</summary>
    public sealed class ReserveStake
    {
        public int Listing { get; internal set; }

        /// <summary>For a part of a bank that is not on the exchange: the bank's number. Otherwise 0.</summary>
        public int Bank { get; internal set; }

        /// <summary>What it paid for the shares it still has.</summary>
        public Money Cost { get; internal set; }
        public GameDate Since { get; internal set; }

        /// <summary>The next part is not sold before this day.</summary>
        public GameDate NextSale { get; internal set; }

        internal static ReserveStake Sync(StateSync s, ReserveStake stake)
        {
            stake ??= new ReserveStake();
            stake.Listing = s.Value("listing", stake.Listing);
            stake.Bank = s.Value("bank", stake.Bank);
            stake.Cost = s.Value("cost", stake.Cost);
            stake.Since = s.Value("since", stake.Since);
            stake.NextSale = s.Value("next_sale", stake.NextSale);
            return stake;
        }
    }

    /// <summary>Something the Central Bank told everybody.</summary>
    public readonly struct PublicNotice
    {
        public readonly GameDate Date;
        public readonly string Text;

        public PublicNotice(GameDate date, string text)
        {
            Date = date;
            Text = text;
        }

        internal static PublicNotice Sync(StateSync s, PublicNotice n) => new PublicNotice(s.Value("date", n.Date), s.Value("text", n.Text ?? ""));
    }

    /// <summary>
    /// The Central Bank's books. New money comes into being when it buys something or lends, and is gone when it is paid
    /// back. Nothing here can change a balance: the world moves the money and writes it down here.
    /// </summary>
    public sealed class Reserve
    {
        public const int NoticesKept = 60, CasesKept = 60;

        /// <summary>The account for interest it earns. Profit goes to the government every quarter.</summary>
        public AccountId Cash { get; internal set; }

        /// <summary>Its place among the traders on the exchange, or -1 while it never owned a share.</summary>
        public int Trader { get; internal set; } = -1;

        /// <summary>Government bonds it owns.</summary>
        public Money Bonds { get; internal set; }

        /// <summary>How many bonds beyond the usual it wants to hold, as a part of yearly output, and whether it decides that by rule.</summary>
        public Fix Goal { get; internal set; }
        public bool Automatic { get; internal set; } = true;

        /// <summary>Losses that later profit must make good before the government gets any.</summary>
        public Money Losses { get; internal set; }
        public Money PaidToGovernment { get; internal set; }

        /// <summary>True while companies need a yes before they may sell shares for the first time.</summary>
        public bool ApprovesLaunches { get; internal set; }

        /// <summary>True once anyone used the owner's tools in this game.</summary>
        public bool OwnerActed { get; internal set; }

        internal int LastLoan, LastCase;
        public List<ReserveLoan> Loans { get; } = new List<ReserveLoan>();
        public List<ReserveStake> Stakes { get; } = new List<ReserveStake>();
        public List<PublicNotice> Notices { get; } = new List<PublicNotice>();

        /// <summary>Bankruptcies and rescues, oldest first.</summary>
        public List<CourtCase> Cases { get; } = new List<CourtCase>();

        /// <summary>Launches that got a yes, by number.</summary>
        internal readonly List<long> Approved = new List<long>();

        public bool HasApproved(long launch) => Approved.Contains(launch);

        /// <summary>Who gets nothing from the Central Bank: the kind of borrower times a trillion, plus its number.</summary>
        internal readonly List<long> Refused = new List<long>();

        /// <summary>People whose accounts are frozen.</summary>
        internal readonly List<long> Frozen = new List<long>();

        internal static long KeyOf(BorrowerKind kind, long borrower) => (long)kind * 1_000_000_000_000 + borrower;
        public bool Refuses(BorrowerKind kind, long borrower) => Refused.Contains(KeyOf(kind, borrower));

        internal void Say(GameDate today, string text)
        {
            Notices.Add(new PublicNotice(today, text));
            if (Notices.Count > NoticesKept) Notices.RemoveAt(0);
        }

        public Money LoansLeft()
        {
            Money total = Money.Zero;
            foreach (ReserveLoan loan in Loans) total += loan.Left;
            return total;
        }

        public Money SharesCost()
        {
            Money total = Money.Zero;
            foreach (ReserveStake stake in Stakes) total += stake.Cost;
            return total;
        }

        internal void Sync(StateSync s)
        {
            Cash = new AccountId(s.Value("cash", Cash.Value));
            Trader = s.Value("trader", Trader);
            Bonds = s.Value("bonds", Bonds);
            Goal = s.Value("goal", Goal);
            Automatic = s.Value("automatic", Automatic);
            Losses = s.Value("losses", Losses);
            PaidToGovernment = s.Value("paid_to_government", PaidToGovernment);
            ApprovesLaunches = s.Value("approves_launches", ApprovesLaunches);
            OwnerActed = s.Value("owner_acted", OwnerActed);
            LastLoan = s.Value("last_loan", LastLoan);
            LastCase = s.Value("last_case", LastCase);
            s.List("loans", Loans, ReserveLoan.Sync);
            s.List("stakes", Stakes, ReserveStake.Sync);
            s.List("notices", Notices, PublicNotice.Sync);
            s.List("cases", Cases, CourtCase.Sync);
            s.Packed("approved", Approved);
            s.Packed("refused", Refused);
            s.Packed("frozen", Frozen);
        }
    }
}
