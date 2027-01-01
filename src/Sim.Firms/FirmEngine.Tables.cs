using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.Firms
{
    /// <summary>How high guests of a casino may bet. High bets bring richer guests, and days on which the house loses.</summary>
    public enum TableLimits
    {
        Usual = 0,
        Low = 1,
        High = 2,
        NoLimit = 3,
    }

    /// <summary>What the tables of one casino won and lost beyond what they win on average.</summary>
    public sealed class TableBook
    {
        /// <summary>The number of the business.</summary>
        public int Firm { get; internal set; }
        public TableLimits Limits { get; internal set; }

        /// <summary>Good or bad luck of the house in this quarter so far. It is a part of the sales.</summary>
        public Money Luck { get; internal set; }

        /// <summary>The same for the last four quarters, oldest first.</summary>
        public List<Money> Past { get; } = new List<Money>();

        internal Money LastYear
        {
            get
            {
                Money total = Money.Zero;
                foreach (Money luck in Past) total += luck;
                return total;
            }
        }

        internal static TableBook Sync(StateSync s, TableBook book)
        {
            book ??= new TableBook();
            book.Firm = s.Value("firm", book.Firm);
            book.Limits = (TableLimits)s.Value("limits", (int)book.Limits);
            book.Luck = s.Value("luck", book.Luck);
            s.List("past", book.Past, (x, luck) => x.Value("luck", luck));
            return book;
        }
    }

    /// <summary>Casinos: the money on the tables, which comes and goes, and guests who are players of this game.</summary>
    public sealed partial class FirmEngine
    {
        // By limits: what richer guests add to what the tables win on average, what they cost in free rooms and meals, and how far a usual day is off.
        private static readonly Fix[] TableMore = { Fix.Zero, Fix.Ratio(-6, 100), Fix.Ratio(5, 100), Fix.Ratio(9, 100) };
        private static readonly Fix[] TableCosts = { Fix.Zero, Fix.Ratio(-4, 100), Fix.Ratio(25, 1_000), Fix.Ratio(45, 1_000) };
        private static readonly Fix[] TableSwing = { Fix.Ratio(20, 100), Fix.Ratio(10, 100), Fix.Ratio(60, 100), Fix.One };

        /// <summary>A day this far on the wrong side is one that the owner hears about.</summary>
        private static readonly Fix BigWinner = Fix.Ratio(-25, 10);

        /// <summary>What a usual bad day is off by, as a part of what the tables win in a day.</summary>
        public static Fix SwingOf(TableLimits limits) => TableSwing[(int)limits];

        /// <summary>What other limits do to the profit of an average year, as a part of what the tables win.</summary>
        public static Fix GainOf(TableLimits limits) => TableMore[(int)limits] - TableCosts[(int)limits];

        /// <summary>What the tables win in a year at the usual pace.</summary>
        public Money TablesWin(Firm firm) => firm.Kind.SiteSales * _macro.PriceLevel * Fix.FromInt(firm.Sites) * firm.Kind.Gambling;

        /// <summary>One day at the tables. Returns what richer guests cost.</summary>
        private Money PlayTables(Firm firm, Money sales, GameDate today)
        {
            Money usual = sales * firm.Kind.Gambling;
            int limits = (int)firm.Tables.Limits;
            Fix normal = _rng.NextNormal();
            Money luck = usual * (TableSwing[limits] * normal), change = usual * TableMore[limits] + luck;
            firm.Tables.Luck += luck;
            firm.Current.Sales += change;
            if (change > Money.Zero) Receive(firm, change);
            else Pay(firm, -change, today);
            if (firm.Owner != null && firm.Tables.Limits >= TableLimits.High && normal < BigWinner && usual > Money.Zero) Events.Add(new FirmEvent(firm, FirmEventKind.BigWinner, -luck));
            return usual * TableCosts[limits];
        }

        private void CloseTables(Firm firm)
        {
            if (!firm.Kind.IsCasino) return;
            firm.Tables.Past.Add(firm.Tables.Luck);
            if (firm.Tables.Past.Count > 4) firm.Tables.Past.RemoveAt(0);
            firm.Tables.Luck = Money.Zero;
        }

        public FirmOutcome SetTables(Firm firm, TableLimits limits, out string message)
        {
            message = "This business has no tables.";
            if (!firm.Kind.IsCasino) return FirmOutcome.NotAvailable;
            message = "Choose how high guests may bet.";
            if (limits < TableLimits.Usual || limits > TableLimits.NoLimit) return FirmOutcome.OutOfRange;
            firm.Tables.Limits = limits;
            message = firm.Name + (limits == TableLimits.NoLimit ? " takes any bet from today." : " has " + limits.ToString().ToLowerInvariant() + " limits at its tables from today.");
            return FirmOutcome.Done;
        }

        /// <summary>A player of this game bets at the tables of a casino.</summary>
        public void TakeBet(Firm firm, AccountId from, Money stake)
        {
            _ledger.Transfer(from, firm.Account, stake);
            firm.Current.Sales += stake;
            firm.Tables.Luck += stake;
        }

        /// <summary>The part of a pot at a poker table that stays with the casino. The pot itself belongs to the people at the table.</summary>
        public void TakeRake(Firm firm, Money rake)
        {
            _ledger.Transfer(_outside, firm.Account, rake);
            firm.Current.Sales += rake;
        }

        /// <summary>Pays a guest at once. What is missing in the till is owed like any other bill.</summary>
        public void PayWinner(Firm firm, AccountId to, Money paid, GameDate today)
        {
            Money there = Money.Min(paid, _ledger.Get(firm.Account).Balance), missing = paid - there;
            if (there > Money.Zero) _ledger.Transfer(firm.Account, to, there);
            if (missing > Money.Zero)
            {
                _ledger.Transfer(_outside, to, missing);
                if (firm.Bills == Money.Zero) firm.BillsSince = today;
                firm.Bills += missing;
                firm.Current.AddedBills += missing;
            }
            firm.Current.Sales -= paid;
            firm.Tables.Luck -= paid;
        }

        /// <summary>The books of the tables are kept beside those of the businesses, so that older saves of businesses can still be read.</summary>
        /// <param name="isOpen">False for a save without casinos.</param>
        public void SyncTables(StateSync s, bool isOpen)
        {
            var books = new List<TableBook>();
            foreach (Firm firm in _firms)
            {
                if (!firm.Kind.IsCasino) continue;
                firm.Tables.Firm = firm.Number;
                books.Add(firm.Tables);
            }
            int casinos = books.Count;
            s.List("tables", books, TableBook.Sync);
            if (!s.Loading) return;
            if (isOpen && books.Count != casinos) throw new ArgumentException("This save has a casino without its tables.");
            foreach (TableBook book in books)
            {
                if (!(Find(book.Firm) is Firm firm) || !firm.Kind.IsCasino || book.Limits < TableLimits.Usual || book.Limits > TableLimits.NoLimit) throw new ArgumentException("This save has tables without their casino.");
                firm.Tables = book;
            }
        }
    }
}
