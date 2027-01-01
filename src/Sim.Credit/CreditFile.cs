using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Credit
{
    public enum CreditKind
    {
        /// <summary>A loan the person began the game with.</summary>
        StudentLoan = 1,

        /// <summary>A loan with nothing behind it but the promise to pay.</summary>
        Loan = 2,
        Card = 3,

        /// <summary>A card whose limit is covered by the person's own deposit.</summary>
        SecuredCard = 4,

        /// <summary>What a broker loan left behind after everything was sold.</summary>
        BrokerDebt = 5,

        /// <summary>A failed business's loan that the person had guaranteed.</summary>
        BusinessDebt = 6,

        /// <summary>A loan with a building or land behind it.</summary>
        Mortgage = 7,

        /// <summary>What a mortgage left behind after the lot was sold.</summary>
        PropertyDebt = 8,

        /// <summary>A loan from a bank that belonged to the person when it was made.</summary>
        BankLoan = 9,

        /// <summary>Estate tax and court costs that are paid off over years.</summary>
        EstatePlan = 10,

        /// <summary>The debt that a challenge begins with.</summary>
        OldDebt = 11,
    }

    /// <summary>What a card is used for without asking.</summary>
    public enum CardUse
    {
        Nothing = 0,

        /// <summary>Only everyday bills that cash cannot cover.</summary>
        WhenShort = 1,
        EverydayBills = 2,
    }

    /// <summary>A loan or a card, from the day it opens. Closed ones stay on file for a while.</summary>
    public sealed class CreditAccount
    {
        /// <summary>Never used twice, so that a repeated tap cannot hit another account.</summary>
        public int Number;
        public CreditKind Kind;

        /// <summary>The product in the era pack, or empty.</summary>
        public string Product = "";
        public string Name = "";
        public GameDate Opened;
        public bool IsClosed;
        public GameDate Closed;
        public Money Balance;

        /// <summary>The yearly rate. A card's follows the base rate, so this is what is added to it.</summary>
        public Fix Rate;

        /// <summary>For loans: how much was borrowed, and what is paid each month.</summary>
        public Money Borrowed;
        public Money Payment;

        /// <summary>For cards.</summary>
        public Money Limit;
        public Money Deposit;
        public CardUse Use;
        public bool PaysInFull;

        /// <summary>What the last monthly statement asked for in full, and how much of it is still unpaid.</summary>
        public Money Statement;
        public Money StatementLeft;

        /// <summary>True while an unpaid balance is costing interest.</summary>
        public bool Carries;

        /// <summary>True after a payment was missed for 90 days. A frozen card takes no new spending.</summary>
        public bool Frozen;

        /// <summary>Months paid on time.</summary>
        public int OnTime;

        public bool IsCard => Kind == CreditKind.Card || Kind == CreditKind.SecuredCard;
        public Money Room => IsClosed || Frozen ? Money.Zero : Money.Max(Money.Zero, Limit - Balance);

        internal static CreditAccount Sync(StateSync s, CreditAccount a)
        {
            a ??= new CreditAccount();
            a.Number = s.Value("number", a.Number);
            a.Kind = (CreditKind)s.Value("kind", (int)a.Kind);
            a.Product = s.Value("product", a.Product);
            a.Name = s.Value("name", a.Name);
            a.Opened = s.Value("opened", a.Opened);
            a.IsClosed = s.Value("is_closed", a.IsClosed);
            a.Closed = s.Value("closed", a.Closed);
            a.Balance = s.Value("balance", a.Balance);
            a.Rate = s.Value("rate", a.Rate);
            a.Borrowed = s.Value("borrowed", a.Borrowed);
            a.Payment = s.Value("payment", a.Payment);
            a.Limit = s.Value("limit", a.Limit);
            a.Deposit = s.Value("deposit", a.Deposit);
            a.Use = (CardUse)s.Value("use", (int)a.Use);
            a.PaysInFull = s.Value("pays_in_full", a.PaysInFull);
            a.Statement = s.Value("statement", a.Statement);
            a.StatementLeft = s.Value("statement_left", a.StatementLeft);
            a.Carries = s.Value("carries", a.Carries);
            a.Frozen = s.Value("frozen", a.Frozen);
            a.OnTime = s.Value("on_time", a.OnTime);
            return a;
        }
    }

    public enum MarkKind
    {
        Late30 = 1,
        Late60 = 2,

        /// <summary>90 days late. The lender has given up on being paid on time.</summary>
        Default = 3,

        /// <summary>Selling everything did not cover a broker loan.</summary>
        Shortfall = 4,
        Bankruptcy = 5,
    }

    /// <summary>Something that hurts a score for years, less each day.</summary>
    public readonly struct CreditMark
    {
        /// <summary>The unpaid bill it is about, or 0. The mark for one bill gets worse instead of being added again.</summary>
        public readonly int Bill;
        public readonly MarkKind Kind;
        public readonly GameDate Date;
        public readonly string About;

        public CreditMark(int bill, MarkKind kind, GameDate date, string about)
        {
            Bill = bill;
            Kind = kind;
            Date = date;
            About = about;
        }

        internal static CreditMark Sync(StateSync s, CreditMark m) => new CreditMark(s.Value("bill", m.Bill), (MarkKind)s.Value("kind", (int)m.Kind),
            s.Value("date", m.Date), s.Value("about", m.About ?? ""));
    }

    /// <summary>A lender looked at the file because the person applied for something.</summary>
    public readonly struct CreditInquiry
    {
        public readonly GameDate Date;
        public readonly string About;

        public CreditInquiry(GameDate date, string about)
        {
            Date = date;
            About = about;
        }

        internal static CreditInquiry Sync(StateSync s, CreditInquiry i) =>
            new CreditInquiry(s.Value("date", i.Date), s.Value("about", i.About ?? ""));
    }

    /// <summary>The score at the end of one month.</summary>
    public readonly struct ScorePoint
    {
        public readonly GameDate Date;
        public readonly int Score;

        public ScorePoint(GameDate date, int score)
        {
            Date = date;
            Score = score;
        }
    }

    /// <summary>What one finished bankruptcy did, for the screen that explains it.</summary>
    public readonly struct BankruptcyReport
    {
        public readonly GameDate Date;
        public readonly Money Owed;
        public readonly Money Paid;
        public readonly Money Kept;

        public BankruptcyReport(GameDate date, Money owed, Money paid, Money kept)
        {
            Date = date;
            Owed = owed;
            Paid = paid;
            Kept = kept;
        }

        public Money Cleared => Owed - Paid;

        internal static BankruptcyReport Sync(StateSync s, BankruptcyReport r) =>
            new BankruptcyReport(s.Value("date", r.Date), s.Value("owed", r.Owed), s.Value("paid", r.Paid), s.Value("kept", r.Kept));
    }

    /// <summary>Everything lenders know about one person. The player's and an AI person's are the same kind of file.</summary>
    public sealed class CreditFile
    {
        public const int YearsKept = 10;
        private const int InquiryDays = 730;
        private const int ScoresKept = 1_200;

        public List<CreditAccount> Accounts { get; } = new List<CreditAccount>();
        public List<CreditMark> Marks { get; } = new List<CreditMark>();
        public List<CreditInquiry> Inquiries { get; } = new List<CreditInquiry>();
        public List<BankruptcyReport> Bankruptcies { get; } = new List<BankruptcyReport>();

        /// <summary>One for each finished month, oldest first.</summary>
        public List<ScorePoint> Scores { get; } = new List<ScorePoint>();

        /// <summary>Months in which something was paid on time and nothing was late.</summary>
        public int MonthsOnTime;

        /// <summary>True once something was paid on time this month.</summary>
        public bool PaidThisMonth;

        /// <summary>True from asking for bankruptcy until everything is sold.</summary>
        public bool Filing;

        /// <summary>Points added to the score by hand, or taken off. Zero unless the game's owner put something right.</summary>
        public int Correction;
        private int _lastNumber;

        public CreditAccount Add(CreditAccount account)
        {
            account.Number = ++_lastNumber;
            Accounts.Add(account);
            return account;
        }

        /// <summary>The same loans under a new name: everything lenders knew about the person before is gone.</summary>
        public void PassOn(GameDate today)
        {
            Marks.Clear();
            Inquiries.Clear();
            Bankruptcies.Clear();
            Scores.Clear();
            MonthsOnTime = Correction = 0;
            PaidThisMonth = false;
            Accounts.RemoveAll(account => account.IsClosed);
            foreach (CreditAccount account in Accounts)
            {
                account.Opened = today;
                account.OnTime = 0;
            }
        }

        /// <summary>A number for something on file that is not an account, such as an unpaid bill.</summary>
        public int NextNumber() => ++_lastNumber;

        public CreditAccount? Find(int number)
        {
            foreach (CreditAccount account in Accounts)
            {
                if (account.Number == number && !account.IsClosed) return account;
            }
            return null;
        }

        public void Mark(int bill, MarkKind kind, GameDate today, string about)
        {
            if (bill != 0) Marks.RemoveAll(mark => mark.Bill == bill);
            Marks.Add(new CreditMark(bill, kind, today, about));
        }

        /// <summary>Everything still owed on loans and cards.</summary>
        public Money Owed()
        {
            Money total = Money.Zero;
            foreach (CreditAccount account in Accounts) total += account.Balance;
            return total;
        }

        /// <summary>Money left with card companies as security.</summary>
        public Money Deposits()
        {
            Money total = Money.Zero;
            foreach (CreditAccount account in Accounts) total += account.Deposit;
            return total;
        }

        /// <summary>Days since the last bankruptcy, or -1 if there was none.</summary>
        public long DaysSinceBankruptcy(GameDate today) =>
            Bankruptcies.Count == 0 ? -1 : today.DayNumber - Bankruptcies[Bankruptcies.Count - 1].Date.DayNumber;

        /// <summary>On the first of each month: counts the month before and forgets what is too old to matter.</summary>
        public void StepMonth(GameDate today, bool nothingLate, int score)
        {
            if (PaidThisMonth && nothingLate && MonthsOnTime < 1_200) MonthsOnTime++;
            PaidThisMonth = false;
            Scores.Add(new ScorePoint(today, score));
            if (Scores.Count > ScoresKept) Scores.RemoveAt(0);
            Accounts.RemoveAll(account => account.IsClosed && today.DayNumber - account.Closed.DayNumber > YearsKept * 365);
            Marks.RemoveAll(mark => CreditScore.WeightOf(mark, today) <= Fix.Zero);
            Inquiries.RemoveAll(inquiry => today.DayNumber - inquiry.Date.DayNumber > InquiryDays);
        }

        public void Sync(StateSync s)
        {
            _lastNumber = s.Value("last_number", _lastNumber);
            MonthsOnTime = s.Value("months_on_time", MonthsOnTime);
            PaidThisMonth = s.Value("paid_this_month", PaidThisMonth);
            Filing = s.Value("filing", Filing);
            Correction = s.Value("correction", Correction);
            s.List("accounts", Accounts, CreditAccount.Sync);
            s.List("marks", Marks, CreditMark.Sync);
            s.List("inquiries", Inquiries, CreditInquiry.Sync);
            s.List("bankruptcies", Bankruptcies, BankruptcyReport.Sync);

            var scores = new List<long>(Scores.Count * 2);
            foreach (ScorePoint point in Scores)
            {
                scores.Add(point.Date.DayNumber);
                scores.Add(point.Score);
            }
            s.Packed("scores", scores);
            if (!s.Loading) return;
            Scores.Clear();
            for (int i = 0; i + 1 < scores.Count; i += 2) Scores.Add(new ScorePoint(GameDate.FromDayNumber(scores[i]), (int)scores[i + 1]));
        }
    }
}
