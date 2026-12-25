using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;

namespace Tycoon.Service
{
    public enum FactorState
    {
        Helping = 1,
        Middling = 2,
        Hurting = 3,
    }

    /// <summary>One of the five things a credit score is made of.</summary>
    public sealed class FactorView
    {
        public CreditFactor Factor;

        /// <summary>How much of the score it decides.</summary>
        public Fix Weight;
        public FactorState State;

        /// <summary>What is on file, in words.</summary>
        public string Text = "";

        /// <summary>What would raise it, in words. Empty if nothing would.</summary>
        public string Improve = "";
    }

    public sealed class CreditAccountView
    {
        public int Number;
        public CreditKind Kind;
        public string Product = "";
        public string Name = "";
        public GameDate Opened;
        public bool IsClosed;
        public GameDate Closed;
        public Money Balance;
        public Fix Rate;
        public Money MonthlyPayment;
        public Money Borrowed;
        public Money Limit;
        public Money Room;
        public Money Deposit;
        public CardUse Use;
        public bool PaysInFull;
        public Money StatementLeft;
        public bool Frozen;
        public int OnTime;
        public bool IsCard => Kind == CreditKind.Card || Kind == CreditKind.SecuredCard;
    }

    /// <summary>What a lender would lend over one number of months.</summary>
    public readonly struct LoanTerm
    {
        public readonly int Months;
        public readonly Money Most;
        public readonly Fix Rate;
        public readonly string Refusal;

        public LoanTerm(int months, Money most, Fix rate, string refusal)
        {
            Months = months;
            Most = most;
            Rate = rate;
            Refusal = refusal;
        }
    }

    public sealed class LoanOfferView
    {
        public string Id = "";
        public string Name = "";
        public string About = "";
        public Money Lowest;
        public List<LoanTerm> Terms { get; } = new List<LoanTerm>();

        /// <summary>Empty if at least one length is on offer.</summary>
        public string Refusal = "";
    }

    public sealed class CardOfferView
    {
        public string Id = "";
        public string Name = "";
        public string About = "";
        public bool Secured;

        /// <summary>The limit, or for a secured card the largest deposit.</summary>
        public Money Most;
        public Money LowestDeposit;
        public Fix Rate;
        public string Refusal = "";
    }

    /// <summary>The credit report and what lenders offer today.</summary>
    public sealed class CreditView
    {
        public int Score;
        public CreditBand Band;

        /// <summary>The score a month ago, or 0 in the first month.</summary>
        public int LastMonth;
        public List<ScorePoint> History { get; } = new List<ScorePoint>();
        public List<FactorView> Factors { get; } = new List<FactorView>();

        /// <summary>Open ones first, then closed ones that are still on file.</summary>
        public List<CreditAccountView> Accounts { get; } = new List<CreditAccountView>();
        public List<CreditMark> Marks { get; } = new List<CreditMark>();
        public List<CreditInquiry> Inquiries { get; } = new List<CreditInquiry>();
        public List<BankruptcyReport> Bankruptcies { get; } = new List<BankruptcyReport>();
        public List<LoanOfferView> Loans { get; } = new List<LoanOfferView>();
        public List<CardOfferView> Cards { get; } = new List<CardOfferView>();

        /// <summary>What lenders add to the base rate for a personal loan and for a broker loan in this band.</summary>
        public Fix LoanSpread;
        public Fix BrokerSpread;
        public Fix CashFee;

        /// <summary>Everything owed to anyone, and everything that could be used to pay it.</summary>
        public Money Owed;
        public Money CouldPay;
        public Money Protected;
        public bool CanFile;

        /// <summary>The first day on which another bankruptcy is possible. In the past for nearly everyone.</summary>
        public GameDate MayFileFrom;
        public bool Filing;

        /// <summary>Points that were added or taken off by hand, to put a mistake right.</summary>
        public int Correction;
    }
}
