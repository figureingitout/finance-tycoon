using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    public enum CaseKind
    {
        /// <summary>The Central Bank lends and takes new shares, and the company goes on.</summary>
        Rescue = 1,

        /// <summary>A court cuts the debt, lenders get part of the company, and it goes on.</summary>
        Reorganization = 2,

        /// <summary>Everything is sold and the company is gone.</summary>
        Closing = 3,
    }

    public enum Creditor
    {
        Court = 1,
        Workers = 2,
        CentralBank = 3,

        /// <summary>Lenders whose loans have property behind them.</summary>
        Secured = 4,

        /// <summary>Suppliers with unpaid bills.</summary>
        Suppliers = 5,

        /// <summary>Bondholders and lenders with nothing behind their loans. They stand level with suppliers.</summary>
        Lenders = 6,
        Shareholders = 7,
    }

    /// <summary>What one group was owed and what it got, in cash, new loans and new shares together.</summary>
    public readonly struct CaseLine
    {
        public readonly Creditor Who;
        public readonly Money Owed;
        public readonly Money Got;

        public CaseLine(Creditor who, Money owed, Money got)
        {
            Who = who;
            Owed = owed;
            Got = got;
        }

        internal static CaseLine Sync(StateSync s, CaseLine line) => new CaseLine((Creditor)s.Value("who", (int)line.Who), s.Value("owed", line.Owed), s.Value("got", line.Got));
    }

    /// <summary>The report on one company that could not pay, from the first day to the last.</summary>
    public sealed class CourtCase
    {
        public int Number { get; internal set; }
        public int Listing { get; internal set; }
        public CaseKind Kind { get; internal set; }
        public GameDate Began { get; internal set; }

        /// <summary>The day the plan takes effect, or the last day its shares trade.</summary>
        public GameDate Ends { get; internal set; }
        public bool IsOver { get; internal set; }
        public long Workers { get; internal set; }
        public long WorkersLeft { get; internal set; }

        /// <summary>What everything was worth, and the debt before and after.</summary>
        public Money Worth { get; internal set; }
        public Money DebtBefore { get; internal set; }
        public Money DebtAfter { get; internal set; }

        /// <summary>The part of the company that the old shareholders keep.</summary>
        public Fix Kept { get; internal set; }

        /// <summary>What one share is worth once it is settled, in ten-thousandths of a dollar.</summary>
        public long PerShare { get; internal set; }

        /// <summary>For a rescue: what the Central Bank lends and what it pays for new shares.</summary>
        public Money Loan { get; internal set; }
        public Money ForShares { get; internal set; }
        public List<CaseLine> Lines { get; } = new List<CaseLine>();

        internal static CourtCase Sync(StateSync s, CourtCase c)
        {
            c ??= new CourtCase();
            c.Number = s.Value("number", c.Number);
            c.Listing = s.Value("listing", c.Listing);
            c.Kind = (CaseKind)s.Value("kind", (int)c.Kind);
            c.Began = s.Value("began", c.Began);
            c.Ends = s.Value("ends", c.Ends);
            c.IsOver = s.Value("is_over", c.IsOver);
            c.Workers = s.Value("workers", c.Workers);
            c.WorkersLeft = s.Value("workers_left", c.WorkersLeft);
            c.Worth = s.Value("worth", c.Worth);
            c.DebtBefore = s.Value("debt_before", c.DebtBefore);
            c.DebtAfter = s.Value("debt_after", c.DebtAfter);
            c.Kept = s.Value("kept", c.Kept);
            c.PerShare = s.Value("per_share", c.PerShare);
            c.Loan = s.Value("loan", c.Loan);
            c.ForShares = s.Value("for_shares", c.ForShares);
            s.List("lines", c.Lines, CaseLine.Sync);
            return c;
        }
    }
}
