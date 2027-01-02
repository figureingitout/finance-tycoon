using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.Tax
{
    public enum TaxBillKind
    {
        /// <summary>Paid during the year on income nobody withholds tax from.</summary>
        Quarterly = 1,

        /// <summary>What is left once the year is over.</summary>
        YearEnd = 2,
    }

    public sealed class TaxBill
    {
        public TaxBillKind Kind;
        public int Year;
        public GameDate Due;
        public Money Amount;

        /// <summary>Late fees and interest added so far.</summary>
        public Money Late;
        public Money Paid;

        public Money Owed => Amount + Late - Paid;

        public void Sync(StateSync s)
        {
            Kind = (TaxBillKind)s.Value("kind", (int)Kind);
            Year = s.Value("year", Year);
            Due = s.Value("due", Due);
            Amount = s.Value("amount", Amount);
            Late = s.Value("late", Late);
            Paid = s.Value("paid", Paid);
        }
    }

    /// <summary>One finished year, kept for good.</summary>
    public readonly struct TaxReport
    {
        public readonly int Year;
        public readonly Money Income;
        public readonly Money Federal;
        public readonly Money Local;
        public readonly Money Payroll;
        public readonly Money SalesTax;

        /// <summary>Withheld from pay, asked for in quarterly payments, or cleared by a bankruptcy.</summary>
        public readonly Money AlreadyPaid;

        public TaxReport(int year, Money income, Money federal, Money local, Money payroll, Money salesTax, Money alreadyPaid)
        {
            Year = year;
            Income = income;
            Federal = federal;
            Local = local;
            Payroll = payroll;
            SalesTax = salesTax;
            AlreadyPaid = alreadyPaid;
        }

        public Money Total => Federal + Local + Payroll;

        /// <summary>Above zero if more was due, below zero if a refund was.</summary>
        public Money Balance => Total - AlreadyPaid;

        public static TaxReport Sync(StateSync s, TaxReport r) => new TaxReport(s.Value("year", r.Year), s.Value("income", r.Income),
            s.Value("federal", r.Federal), s.Value("local", r.Local), s.Value("payroll", r.Payroll), s.Value("sales_tax", r.SalesTax),
            s.Value("already_paid", r.AlreadyPaid));
    }

    /// <summary>Everything the tax office knows about one person.</summary>
    public sealed class TaxFile
    {
        public ActorId Actor;
        public AccountId Cash;
        public AccountId Savings;

        /// <summary>True when money is set aside every week and bills are paid on time without asking.</summary>
        public bool SetAside;
        public Money Refund;

        /// <summary>State income tax where the person lives now, compared with the country's average.</summary>
        public Fix LocalShare = Fix.One;
        public TaxYear Year = new TaxYear();
        public List<TaxBill> Bills { get; } = new List<TaxBill>();
        public List<TaxReport> Reports { get; } = new List<TaxReport>();

        public Money Owed()
        {
            Money total = Money.Zero;
            foreach (TaxBill bill in Bills) total += bill.Owed;
            return total;
        }

        public void Sync(StateSync s)
        {
            Actor = new ActorId(s.Value("actor", Actor.Value));
            Cash = new AccountId(s.Value("cash", Cash.Value));
            Savings = new AccountId(s.Value("savings", Savings.Value));
            SetAside = s.Value("set_aside", SetAside);
            Refund = s.Value("refund", Refund);
            LocalShare = s.Value("local_share", LocalShare);
            s.Group("year", Year.Sync);
            s.List("bills", Bills, (x, bill) =>
            {
                bill ??= new TaxBill();
                bill.Sync(x);
                return bill;
            });
            s.List("reports", Reports, TaxReport.Sync);
        }
    }

    /// <summary>
    /// Keeps everyone's tax file, sends bills and takes payments. There are no audits, and nothing here can cost
    /// more than the tax itself plus a late fee and interest.
    /// </summary>
    public sealed class TaxOffice
    {
        public const int DueDay = 15;
        private const int ShortestEstimate = 30;
        private const int DaysInYear = 365;

        private readonly LedgerBook _ledger;
        private readonly AccountId _government;
        private readonly List<TaxFile> _files = new List<TaxFile>();
        private TaxRules _rules;
        private TaxRules _current;
        private Fix _priceLevel = Fix.One;
        private int _year;

        public TaxOffice(TaxRules rules, LedgerBook ledger, AccountId government, int year)
        {
            _rules = rules.Copy();
            _current = _rules.At(_priceLevel);
            _ledger = ledger;
            _government = government;
            _year = year;
        }

        /// <summary>This year's rules, with limits already moved with prices.</summary>
        public TaxRules Rules => _current;
        public AccountId Government => _government;

        public TaxFile Register(ActorId actor, AccountId cash, AccountId savings)
        {
            var file = new TaxFile { Actor = actor, Cash = cash, Savings = savings };
            file.Year.Year = _year;
            _files.Add(file);
            return file;
        }

        public bool Has(ActorId actor) => _files.Exists(file => file.Actor == actor);

        public TaxFile FileOf(ActorId actor)
        {
            foreach (TaxFile file in _files)
            {
                if (file.Actor == actor) return file;
            }
            throw new ArgumentOutOfRangeException(nameof(actor), "That person has no tax file.");
        }

        /// <summary>The person lives in another state from today. This year's income is taxed by the days in each.</summary>
        /// <param name="atStart">True if they never lived anywhere else.</param>
        public void Move(TaxFile file, Fix share, GameDate today, bool atStart)
        {
            if (atStart) file.Year.LocalShare = share;
            else file.Year.LocalShare += (share - file.LocalShare) * Fix.Ratio(Math.Max(0, DaysInYear - DayOfYear(today)), DaysInYear);
            file.LocalShare = share;
        }

        /// <summary>Changes a rate from now on. Income already earned this year is taxed at the new rate too.</summary>
        public bool TrySetRate(TaxRateKind kind, int bracket, Fix rate)
        {
            TaxRules changed = _rules.Copy();
            changed.SetRate(kind, bracket, rate);
            if (rate < Fix.Zero || rate > TaxRules.HighestRate || changed.CombinedTopRate() > TaxRules.HighestCombinedRate) return false;
            _rules = changed;
            _current = _rules.At(_priceLevel);
            return true;
        }

        /// <summary>Works out what to take from one paycheck, and records it.</summary>
        /// <param name="paysPerYear">How many paychecks this size make a year.</param>
        public Money Withhold(TaxFile file, Money gross, Money retirement, int paysPerYear)
        {
            var steady = new TaxYear { Wages = gross * Fix.FromInt(paysPerYear), RetirementPaidIn = retirement * Fix.FromInt(paysPerYear), LocalShare = file.LocalShare };
            TaxResult wholeYear = TaxMath.Work(_current, steady);
            Money tax = (wholeYear.Federal + wholeYear.Local) * Fix.Ratio(1, paysPerYear);

            Money before = file.Year.Wages, after = before + gross;
            tax += TaxMath.PayrollOnWages(_current, after) - TaxMath.PayrollOnWages(_current, before)
                + TaxMath.ExtraMedicare(_current, after) - TaxMath.ExtraMedicare(_current, before);
            tax = Money.Min(tax, gross - retirement);
            file.Year.Wages = after;
            file.Year.RetirementPaidIn += retirement;
            file.Year.Withheld += tax;
            return tax;
        }

        /// <summary>What the person would owe today for this year's income so far, beyond what is withheld or billed.</summary>
        public Money OwedSoFar(TaxFile file, GameDate today)
        {
            Fix passed = Fix.Ratio(Math.Max(ShortestEstimate, Math.Min(DaysInYear, DayOfYear(today))), DaysInYear);
            return OwedAfter(file, passed);
        }

        private Money OwedAfter(TaxFile file, Fix passed)
        {
            // Regular income is assumed to keep coming. One-off gains are counted once.
            Fix grow = Fix.One / passed;
            TaxYear year = file.Year.Copy();
            Money shortGains = year.ShortGains, longGains = year.LongGains, takenOut = year.RetirementTakenOut, carried = year.LossCarriedIn, winnings = year.Winnings, gifts = year.Gifts;
            Money[] giftsCarried = year.GiftsCarriedIn;
            year.Gifts = Money.Zero;
            year.GiftsCarriedIn = new Money[TaxYear.YearsToCarry];
            year.Wages *= grow;
            year.RetirementPaidIn *= grow;
            year.BusinessIncome *= grow;
            year.BusinessCosts *= grow;
            year.PassedProfit *= grow;
            year.AbroadProfit *= grow;
            year.AbroadProfitTax *= grow;
            Money shortAbroad = year.AbroadShortGains, longAbroad = year.AbroadLongGains, gainsTax = year.AbroadGainsTax;
            year.AbroadShortGains = year.AbroadLongGains = year.AbroadGainsTax = Money.Zero;
            year.Interest *= grow;
            year.Dividends *= grow;
            year.ShortGains = year.LongGains = year.RetirementTakenOut = year.LossCarriedIn = year.Winnings = Money.Zero;
            Money regular = TaxMath.Work(_current, year).Total;
            year.ShortGains = shortGains;
            year.LongGains = longGains;
            year.AbroadShortGains = shortAbroad;
            year.AbroadLongGains = longAbroad;
            year.AbroadGainsTax = gainsTax;
            year.RetirementTakenOut = takenOut;
            year.LossCarriedIn = carried;
            year.Winnings = winnings;
            year.Gifts = gifts;
            year.GiftsCarriedIn = giftsCarried;
            Money everything = TaxMath.Work(_current, year).Total;
            return LessCleared(file.Year, regular * passed + (everything - regular) - file.Year.Withheld - file.Year.Billed);
        }

        /// <summary>Tax cleared by a bankruptcy is not asked for again, but it is never paid back either.</summary>
        private static Money LessCleared(TaxYear year, Money owed) => owed <= Money.Zero ? owed : Money.Max(Money.Zero, owed - year.Cleared);

        /// <summary>Run once a day, before anyone is paid.</summary>
        public void StepDay(GameDate today, Fix baseRate, Fix priceLevel, List<Notice> notices)
        {
            if (today.Year != _year)
            {
                foreach (TaxFile file in _files) CloseYear(file, today, notices);
                _year = today.Year;
                _priceLevel = priceLevel;
                _current = _rules.At(_priceLevel);
            }
            foreach (TaxFile file in _files)
            {
                if (today.Day == 1)
                {
                    AddLateCharges(file, today, baseRate);
                    if (today.Month == 4 || today.Month == 6 || today.Month == 9) BillQuarter(file, today, notices);
                }
                if (today.Weekday == 1 && file.SetAside) TopUpSavings(file, today);
                PayRefund(file, today, notices);
                CollectBills(file, today, notices);
            }
        }

        /// <summary>Pays as much of every open bill as the person can afford. Returns what was paid.</summary>
        public Money PayAll(TaxFile file)
        {
            Money paid = Money.Zero;
            foreach (TaxBill bill in file.Bills) paid += Pay(file, bill);
            file.Bills.RemoveAll(bill => bill.Owed <= Money.Zero);
            return paid;
        }

        /// <summary>For a bankruptcy: pays what it can of all tax owed, including this year's so far, and clears the rest. Returns what was paid.</summary>
        public Money Settle(TaxFile file, Money available, GameDate today)
        {
            Money soFar = Money.Max(Money.Zero, OwedSoFar(file, today));
            Money older = file.Owed(), pay = Money.Min(available, older + soFar);
            if (pay > Money.Zero) _ledger.Transfer(file.Cash, _government, pay);
            file.Bills.Clear();

            // The part that was paid counts as a payment. The rest is remembered as cleared, so nobody asks for it again.
            Money paidSoFar = Money.Max(Money.Zero, pay - older);
            file.Year.Billed += paidSoFar;
            file.Year.Cleared += soFar - paidSoFar;
            return pay;
        }

        private void CloseYear(TaxFile file, GameDate today, List<Notice> notices)
        {
            TaxYear year = file.Year;
            TaxResult result = TaxMath.Work(_current, year);
            Money settled = year.Withheld + year.Billed;
            settled = result.Total - LessCleared(year, result.Total - settled);
            var report = new TaxReport(year.Year, result.Income, result.Federal, result.Local, result.Payroll, year.SalesTax, settled);
            file.Reports.Add(report);
            file.Year = new TaxYear { Year = today.Year, LossCarriedIn = result.LossCarriedOut, GiftsCarriedIn = result.GiftsCarriedOut, LocalShare = file.LocalShare };

            if (report.Balance > Money.Zero)
            {
                // Larger amounts are the fourth quarterly payment. Small ones wait for the April return.
                int month = report.Balance >= _current.QuarterlyFrom ? 1 : 4;
                AddBill(file, TaxBillKind.YearEnd, year.Year, GameDate.Of(today.Year, month, DueDay), report.Balance, notices);
            }
            else if (report.Balance < Money.Zero)
            {
                // A quarterly bill still unpaid may turn out to be too high. Lower it before sending money back.
                Money back = -report.Balance;
                foreach (TaxBill bill in file.Bills)
                {
                    if (bill.Year != year.Year) continue;
                    Money cut = Money.Min(back, Money.Max(Money.Zero, bill.Amount - bill.Paid));
                    bill.Amount -= cut;
                    back -= cut;
                }
                file.Bills.RemoveAll(bill => bill.Owed <= Money.Zero);
                file.Refund += back;
                if (back > Money.Zero)
                    notices.Add(new Notice(file.Actor, NoticeKind.Info, "Your " + year.Year + " tax return is done. A refund of " + back + " arrives on February 15.", NoticeTopic.Taxes));
            }
        }

        private void BillQuarter(TaxFile file, GameDate today, List<Notice> notices)
        {
            Fix passed = Fix.Ratio(DayOfYear(today), DaysInYear);
            Money owed = OwedAfter(file, passed);
            if (owed <= Money.Zero || owed < _current.QuarterlyFrom * passed) return;
            file.Year.Billed += owed;
            AddBill(file, TaxBillKind.Quarterly, today.Year, GameDate.Of(today.Year, today.Month, DueDay), owed, notices);
        }

        private static void AddBill(TaxFile file, TaxBillKind kind, int year, GameDate due, Money amount, List<Notice> notices)
        {
            file.Bills.Add(new TaxBill { Kind = kind, Year = year, Due = due, Amount = amount });
            string what = kind == TaxBillKind.Quarterly ? "Estimated tax of " : "Tax for " + year + " of ";
            notices.Add(new Notice(file.Actor, NoticeKind.Payment, what + amount + " is due on " + due.Words + ".", NoticeTopic.Taxes));
        }

        private void AddLateCharges(TaxFile file, GameDate today, Fix baseRate)
        {
            Fix monthly = _rules.LateFeePerMonth + (baseRate + _rules.LateInterestSpread) * Fix.Ratio(1, 12);
            foreach (TaxBill bill in file.Bills)
            {
                if (today > bill.Due) bill.Late += bill.Owed * monthly;
            }
        }

        private void TopUpSavings(TaxFile file, GameDate today)
        {
            Money wanted = Money.Max(Money.Zero, OwedSoFar(file, today)) + file.Owed() - _ledger.Get(file.Savings).Balance;
            Money move = Money.Min(wanted, _ledger.Get(file.Cash).Balance);
            if (move > Money.Zero) _ledger.Transfer(file.Cash, file.Savings, move);
        }

        private void PayRefund(TaxFile file, GameDate today, List<Notice> notices)
        {
            if (file.Refund <= Money.Zero || today.Month != 2 || today.Day != DueDay) return;
            if (_ledger.Transfer(_government, file.Cash, file.Refund) != TransferOutcome.Done) return;
            notices.Add(new Notice(file.Actor, NoticeKind.Income, "Your tax refund of " + file.Refund + " arrived.", NoticeTopic.Taxes, file.Refund));
            file.Refund = Money.Zero;
        }

        private void CollectBills(TaxFile file, GameDate today, List<Notice> notices)
        {
            foreach (TaxBill bill in file.Bills)
            {
                if (file.SetAside && today >= bill.Due)
                {
                    Money paid = Pay(file, bill);
                    if (paid > Money.Zero) notices.Add(new Notice(file.Actor, NoticeKind.Payment, "Paid " + paid + " of tax.", NoticeTopic.Taxes, paid));
                }
                if (bill.Owed <= Money.Zero) continue;
                if (today == bill.Due.AddDays(-1))
                    notices.Add(new Notice(file.Actor, NoticeKind.Urgent, "Tax of " + bill.Owed + " is due tomorrow.", NoticeTopic.Taxes));
                else if (today == bill.Due.AddDays(1))
                    notices.Add(new Notice(file.Actor, NoticeKind.Urgent, "Tax of " + bill.Owed + " is late. A fee and interest are added each month until it is paid.", NoticeTopic.Taxes));
            }
            file.Bills.RemoveAll(bill => bill.Owed <= Money.Zero);
        }

        private Money Pay(TaxFile file, TaxBill bill)
        {
            Money before = bill.Paid;
            PayFrom(file.Savings, bill);
            PayFrom(file.Cash, bill);
            return bill.Paid - before;
        }

        private void PayFrom(AccountId account, TaxBill bill)
        {
            Money amount = Money.Min(bill.Owed, _ledger.Get(account).Balance);
            if (amount > Money.Zero && _ledger.Transfer(account, _government, amount) == TransferOutcome.Done) bill.Paid += amount;
        }

        private static int DayOfYear(GameDate today) => (int)(today.DayNumber - GameDate.Of(today.Year, 1, 1).DayNumber) + 1;

        public void Sync(StateSync s)
        {
            s.Group("rules", _rules.Sync);
            _priceLevel = s.Value("price_level", _priceLevel);
            _year = s.Value("year", _year);
            if (s.Loading) _current = _rules.At(_priceLevel);
            s.List("files", _files, (x, file) =>
            {
                file ??= new TaxFile();
                file.Sync(x);
                return file;
            });
        }
    }
}
