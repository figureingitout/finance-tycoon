using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Everything the Central Bank makes public: its rates, its books and what it said.</summary>
    public sealed class ReserveView
    {
        public Fix BaseRate;
        public Fix LendsAt;

        /// <summary>All money it has made and not taken back, which is always the same as what it owns and what it lost.</summary>
        public Money Made;
        public Money Bonds;

        /// <summary>The bonds as a part of a year's output, and how many beyond the usual it wants.</summary>
        public Fix BondsPart;
        public Fix Goal;
        public Money Lent;
        public Money SharesCost;
        public Money Losses;
        public Money ToGovernment;
        public List<ReserveLoanView> Loans { get; } = new List<ReserveLoanView>();
        public List<ReserveStakeView> Stakes { get; } = new List<ReserveStakeView>();

        /// <summary>Newest first.</summary>
        public List<PublicNotice> Notices { get; } = new List<PublicNotice>();

        /// <summary>Bankruptcies and rescues of listed companies, newest first.</summary>
        public List<CaseView> Cases { get; } = new List<CaseView>();
    }

    public sealed class ReserveLoanView
    {
        public int Number;
        public BorrowerKind Kind;
        public long Borrower;
        public string Name = "";
        public GameDate Began;
        public Money Lent;
        public Money Left;
        public Fix Rate;
        public bool IsRescue;
        public bool Mine;

        /// <summary>For a company: its ID.</summary>
        public string CompanyId = "";
        public int Lot = -1;
    }

    public sealed class ReserveStakeView
    {
        /// <summary>The number of a rescued bank, or 0 for a listed company.</summary>
        public int Bank;
        public string CompanyId = "";
        public string Name = "";
        public Fix Part;
        public Money Cost;
        public Money Worth;
        public GameDate Since;
    }

    /// <summary>What happened to a listed company that could not pay.</summary>
    public sealed class CaseView
    {
        public string CompanyId = "";
        public string Name = "";

        /// <summary>The newest report about this company, which has everything in it.</summary>
        public CourtCase Case = null!;

        /// <summary>How many shares the player has now.</summary>
        public long MyShares;
    }

    /// <summary>What the Central Bank would lend the player on a business or a lot.</summary>
    public sealed class ReserveOfferView
    {
        public string Name = "";

        /// <summary>Why it would not, or empty.</summary>
        public string Refusal = "";
        public Money Most;
        public Fix Rate;
        public int Months;

        /// <summary>What a business already owes it, and pays each month.</summary>
        public Money Owed;
        public Money Payment;
    }
}
