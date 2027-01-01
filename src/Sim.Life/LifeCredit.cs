using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Tax;

namespace Tycoon.Sim.Life
{
    public enum LandlordAnswer
    {
        Yes = 0,

        /// <summary>Yes, with two months' rent held until the person moves out.</summary>
        Deposit = 1,
        No = 2,
    }

    /// <summary>What a lender would do today. Looking at one leaves no trace on the credit file.</summary>
    public readonly struct CreditOffer
    {
        /// <summary>Why not, or empty when the answer is yes.</summary>
        public readonly string Refusal;

        /// <summary>The largest loan, or the card's limit.</summary>
        public readonly Money Most;

        /// <summary>The yearly rate. For a card it moves with the base rate.</summary>
        public readonly Fix Rate;

        public CreditOffer(string refusal, Money most, Fix rate)
        {
            Refusal = refusal;
            Most = most;
            Rate = rate;
        }

        public bool Approved => Refusal.Length == 0;
    }

    /// <summary>Loans and cards. A score changes what credit costs and how much there is, and nothing else.</summary>
    public sealed partial class LifeEngine
    {
        public const int DebtDay = 20;
        public const int CardStatementDay = 22;
        public const int CardDueDay = 12;
        public const int HousingIndex = 0;
        private const int RefusedBelow = 80;
        private const int DaysBeforeFirstPayment = 15;
        private const int GraduationScore = 640;
        private const int BrokerDebtMonths = 120;
        private static readonly Fix SkillDiscount = Fix.Ratio(5, 10_000);

        /// <summary>Everything someone owns less everything they owe. The world sets this, because it also knows their investments.</summary>
        public Func<Person, Money>? WealthOf { get; set; }

        /// <summary>What the town thinks of a person, in points that it adds to their reputation in the long run. The world knows it.</summary>
        public Func<Person, Fix>? TownAdds { get; set; }

        /// <summary>What a lender counts of the rent a person takes in during a year. The world sets this.</summary>
        public Func<Person, Money>? RentOf { get; set; }

        public CreditScore ScoreOf(Person person, GameDate today) => CreditScore.Of(person.Credit, today, person.Overdue.Count > 0);

        /// <summary>What lenders count as a year's income: pay, planned side work and a small part of what the person owns.</summary>
        public Money YearlyIncome(Person person)
        {
            Money total = person.YearlyPay;
            foreach (SideJob side in person.SideJobs)
            {
                SideWorkInfo work = _settings.FindSideWork(side.Id)!;
                total += SideHourlyPay(person, work, side.HoursWorked) * Fix.FromInt(side.WeeklyHours * 52L) * (Fix.One - work.CostShare);
            }
            if (RentOf != null) total += RentOf(person);
            if (WealthOf != null) total += Money.Max(Money.Zero, WealthOf(person)) * _settings.Credit.WealthAsIncome;
            return total;
        }

        public Fix RateOf(CreditAccount account) => account.IsCard ? _macro.BaseRate + account.Rate : account.Rate;

        /// <summary>What an account takes out of a month.</summary>
        public Money MonthlyPayment(CreditAccount account) => account.IsCard ? MinimumOf(account, account.Balance) : Money.Min(account.Payment, account.Balance);

        /// <summary>A small part of the debt plus a month of interest, so that paying only this still clears it in the end.</summary>
        private Money MinimumOf(CreditAccount card, Money balance) =>
            Money.Min(balance, Money.Max(_settings.Credit.LowestPayment * _macro.PriceLevel, balance * (_settings.Credit.MinimumPayment + RateOf(card) * Twelfth)));

        // ---- Asking for credit -----------------------------------------------------------------------------

        private string RefusalFor(Person person, GameDate today)
        {
            if (person.Credit.Filing) return "Your bankruptcy is being settled. Lenders wait until it is done.";
            if (person.IsMinor) return "Nobody lends to people under 18.";
            long since = person.Credit.DaysSinceBankruptcy(today);
            long wait = _settings.Credit.YearsSecuredOnly * 365L;
            if (since >= 0 && since < wait)
                return "After a bankruptcy, lenders offer only a secured card until " + today.AddDays(wait - since).Words + ".";
            foreach (OverdueBill bill in person.Overdue)
            {
                if (today.DayNumber - bill.Since.DayNumber >= 30) return bill.Name + " is more than 30 days late. Pay it first.";
            }
            return "";
        }

        /// <summary>What a lender adds to the base rate. Good negotiators get a few percent off that part.</summary>
        private Fix SpreadFor(Person person, Fix spread) => spread * (Fix.One - person.Skills.Negotiation * SkillDiscount);

        /// <summary>What lenders add for a person's credit score, after talking.</summary>
        public Fix LoanSpreadOf(Person person, GameDate today) => SpreadFor(person, _settings.Credit.Of(ScoreOf(person, today).Band).LoanSpread);

        public CreditOffer OfferFor(Person person, LoanProduct product, int months, GameDate today)
        {
            CreditScore score = ScoreOf(person, today);
            BandTerms terms = _settings.Credit.Of(score.Band);
            Fix rate = _macro.BaseRate + SpreadFor(person, product.Starter ? Fix.Min(product.StarterSpread, terms.LoanSpread) : terms.LoanSpread);
            string refusal = RefusalFor(person, today);
            if (refusal.Length > 0) return new CreditOffer(refusal, Money.Zero, rate);
            if (product.Starter && person.Credit.Accounts.Exists(item => item.Product == product.Id && !item.IsClosed))
                return new CreditOffer("You already have one. Pay it off before taking another.", Money.Zero, rate);

            Money income = YearlyIncome(person), lowest = LowestLoan(product);
            if (income <= lowest) return new CreditOffer("You need a job or planned side work, so that you can pay it back.", Money.Zero, rate);
            Money monthly = income * (_settings.Credit.MostOfMonth * Twelfth), unsecured = Money.Zero;
            foreach (CreditAccount account in person.Credit.Accounts)
            {
                if (account.IsClosed) continue;
                monthly -= MonthlyPayment(account);
                if (account.Kind != CreditKind.StudentLoan && account.Kind != CreditKind.Mortgage) unsecured += account.Balance;
            }
            if (monthly <= Money.Zero) return new CreditOffer("Your loan payments already take up too much of your income.", Money.Zero, rate);

            Money most = Money.Min(monthly * PaymentsWorth(rate, months), income * terms.MostOfIncome - unsecured);
            if (product.Highest > Money.Zero) most = product.Starter ? Money.Min(monthly * PaymentsWorth(rate, months), product.Highest * _macro.PriceLevel) : Money.Min(most, product.Highest * _macro.PriceLevel);
            most = WholeTens(most);
            if (most < lowest)
                return new CreditOffer("With a score of " + score.Value + " and what you earn and owe now, the most this lender could give is less than its smallest loan of " + lowest + ".", Money.Zero, rate);
            return new CreditOffer("", most, rate);
        }

        public Money LowestLoan(LoanProduct product) => WholeTens(product.Lowest * _macro.PriceLevel);
        private static Money WholeTens(Money amount) => Money.FromCents(amount.Cents / 1_000 * 1_000);

        /// <summary>What one dollar a month for this many months is worth today.</summary>
        private static Fix PaymentsWorth(Fix yearlyRate, int months)
        {
            Fix step = Fix.One / (Fix.One + yearlyRate * Twelfth), each = Fix.One, total = Fix.Zero;
            for (int i = 0; i < months; i++)
            {
                each *= step;
                total += each;
            }
            return total;
        }

        public static Money PaymentFor(Money amount, Fix yearlyRate, int months) =>
            Money.FromCents(WideMath.MulDiv(amount.Cents, Fix.Scale, PaymentsWorth(yearlyRate, months).Raw) + 1);

        public CreditOffer OfferFor(Person person, CardProduct product, GameDate today)
        {
            CreditScore score = ScoreOf(person, today);
            Fix spread = SpreadFor(person, product.Secured ? product.Spread : product.Spread + _settings.Credit.Of(score.Band).LoanSpread);
            Fix rate = _macro.BaseRate + spread;
            Money highest = WholeTens(product.HighestLimit * _macro.PriceLevel);
            if (person.Credit.Filing) return new CreditOffer(RefusalFor(person, today), Money.Zero, rate);
            if (person.Credit.Accounts.Exists(item => item.Product == product.Id && !item.IsClosed)) return new CreditOffer("You already have this card.", Money.Zero, rate);
            if (product.Secured) return new CreditOffer("", highest, rate);

            string refusal = RefusalFor(person, today);
            if (refusal.Length > 0) return new CreditOffer(refusal, Money.Zero, rate);
            if (score.Value < product.LowestScore)
                return new CreditOffer("This card needs a score of " + product.LowestScore + ". Yours is " + score.Value + ".", Money.Zero, rate);
            Money limit = CardLimit(person, product);
            return limit <= Money.Zero ? new CreditOffer("You need a job, planned side work or savings, so that you can pay it back.", Money.Zero, rate) : new CreditOffer("", limit, rate);
        }

        private Money CardLimit(Person person, CardProduct product)
        {
            Money limit = YearlyIncome(person) * product.LimitOfIncome;
            if (limit <= Money.Zero) return Money.Zero;
            limit = Money.Max(limit, product.LowestLimit * _macro.PriceLevel);
            if (product.HighestLimit > Money.Zero) limit = Money.Min(limit, product.HighestLimit * _macro.PriceLevel);
            return Money.FromCents(limit.Cents / 10_000 * 10_000);
        }

        public LifeOutcome Borrow(Person person, string productId, Money amount, int months, GameDate today, out string message)
        {
            LoanProduct? product = _settings.Credit.FindLoan(productId);
            if (product == null || !product.Months.Contains(months)) return Refuse("That loan does not exist.", out message);
            CreditOffer offer = OfferFor(person, product, months, today);
            if (!offer.Approved) return Refuse(offer.Refusal, out message);
            if (amount < LowestLoan(product) || amount > offer.Most)
            {
                message = "Choose from " + LowestLoan(product) + " to " + offer.Most + ".";
                return LifeOutcome.OutOfRange;
            }
            Money payment = PaymentFor(amount, offer.Rate, months);
            person.Credit.Add(new CreditAccount
            {
                Kind = CreditKind.Loan, Product = product.Id, Name = product.Name, Opened = today, Balance = amount, Borrowed = amount, Rate = offer.Rate, Payment = payment,
            });
            person.Credit.Inquiries.Add(new CreditInquiry(today, product.Name));
            _ledger.Transfer(_outside, person.Cash, amount);
            return Accept("You borrowed " + amount + ". You pay " + payment + " a month for " + months + " months.", out message);
        }

        /// <param name="deposit">For a secured card: the deposit, which is also its limit. Not used for other cards.</param>
        public LifeOutcome OpenCard(Person person, string productId, Money deposit, GameDate today, out string message)
        {
            CardProduct? product = _settings.Credit.FindCard(productId);
            if (product == null) return Refuse("That card does not exist.", out message);
            CreditOffer offer = OfferFor(person, product, today);
            if (!offer.Approved) return Refuse(offer.Refusal, out message);
            Money limit = offer.Most;
            if (product.Secured)
            {
                if (deposit < LowestDeposit(product) || deposit > offer.Most)
                {
                    message = "The deposit can be from " + LowestDeposit(product) + " to " + offer.Most + ".";
                    return LifeOutcome.OutOfRange;
                }
                if (!Spend(person, deposit, Money.Zero)) return TooPoor(person, deposit, out message);
                limit = deposit;
            }
            person.Credit.Add(new CreditAccount
            {
                Kind = product.Secured ? CreditKind.SecuredCard : CreditKind.Card, Product = product.Id, Name = product.Name, Opened = today,
                Rate = offer.Rate - _macro.BaseRate, Limit = limit, Deposit = product.Secured ? deposit : Money.Zero, Use = CardUse.EverydayBills, PaysInFull = true,
            });
            person.Credit.Inquiries.Add(new CreditInquiry(today, product.Name));
            return Accept("Your " + product.Name.ToLowerInvariant() + " is open with a limit of " + limit + ". It pays your everyday bills, and is paid in full each month.", out message);
        }

        public Money LowestDeposit(CardProduct product) => WholeTens(product.LowestLimit * _macro.PriceLevel);

        // ---- Using it --------------------------------------------------------------------------------------

        public LifeOutcome SetCard(Person person, int number, CardUse use, bool paysInFull, out string message)
        {
            if (!FindCard(person, number, out CreditAccount card, out message)) return LifeOutcome.NotAvailable;
            if (use < CardUse.Nothing || use > CardUse.EverydayBills) return Refuse("That choice does not exist.", out message);
            card.Use = use;
            card.PaysInFull = paysInFull;
            string uses = use == CardUse.EverydayBills ? "It pays your everyday bills" : use == CardUse.WhenShort ? "It pays everyday bills only when your cash runs short" : "It pays no bills by itself";
            return Accept(uses + ", and " + (paysInFull ? "is paid in full each month." : "only the minimum is paid each month. The rest costs interest."), out message);
        }

        /// <summary>Borrows cash from a card. It costs a fee, and interest from the next statement.</summary>
        public LifeOutcome TakeCardCash(Person person, int number, Money amount, out string message)
        {
            if (!FindCard(person, number, out CreditAccount card, out message)) return LifeOutcome.NotAvailable;
            if (person.Credit.Filing || card.Frozen) return Refuse("This card takes no new spending.", out message);
            if (amount <= Money.Zero)
            {
                message = "Enter an amount above $0.00.";
                return LifeOutcome.OutOfRange;
            }
            Money fee = amount * _settings.Credit.CashFee;
            if (amount > card.Room || amount + fee > card.Room)
            {
                message = "The card has " + card.Room + " left, and the fee is " + Percent(_settings.Credit.CashFee) + ".";
                return LifeOutcome.OutOfRange;
            }
            card.Balance += amount + fee;
            card.Carries = true;
            _ledger.Transfer(_outside, person.Cash, amount);
            return Accept("You took " + amount + " from your " + card.Name.ToLowerInvariant() + ". The fee was " + fee + ".", out message);
        }

        public LifeOutcome CloseCard(Person person, int number, GameDate today, out string message)
        {
            if (!FindCard(person, number, out CreditAccount card, out message)) return LifeOutcome.NotAvailable;
            if (card.Balance > Money.Zero) return Refuse("Pay the " + card.Balance + " you owe on it first.", out message);
            Money deposit = card.Deposit;
            Close(person, card, today);
            return Accept("Your " + card.Name.ToLowerInvariant() + " is closed." + (deposit > Money.Zero ? " Your deposit of " + deposit + " is back." : ""), out message);
        }

        /// <summary>Pays extra on a loan or card. Asking to pay more than is owed clears it.</summary>
        public LifeOutcome PayDebt(Person person, int number, Money amount, GameDate today, out string message)
        {
            CreditAccount? account = person.Credit.Find(number);
            if (account == null) return Refuse("That debt does not exist.", out message);
            if (account.Balance <= Money.Zero) return Refuse("You owe nothing on it.", out message);
            if (amount <= Money.Zero)
            {
                message = "Enter an amount above $0.00.";
                return LifeOutcome.OutOfRange;
            }
            Money pay = Money.Min(amount, account.Balance);
            if (!Spend(person, pay, Money.Zero)) return TooPoor(person, pay, out message);
            account.Balance -= pay;
            account.StatementLeft = Money.Max(Money.Zero, account.StatementLeft - pay);
            if (account.Balance > Money.Zero) return Accept("You paid " + pay + ". " + account.Balance + " is left on " + account.Name + ".", out message);
            account.Carries = false;
            if (!account.IsCard) Close(person, account, today);
            return Accept(account.Name + " is paid off.", out message);
        }

        private static bool FindCard(Person person, int number, out CreditAccount card, out string message)
        {
            card = person.Credit.Find(number)!;
            message = "";
            if (card != null && card.IsCard) return true;
            message = "You do not have that card.";
            return false;
        }

        private void Close(Person person, CreditAccount account, GameDate today)
        {
            _ledger.Transfer(_outside, person.Cash, account.Deposit);
            account.Deposit = account.Limit = account.Statement = account.StatementLeft = Money.Zero;
            account.IsClosed = true;
            account.Closed = today;
        }

        private static string Percent(Fix rate) => (rate * Hundred).RoundTo(Fix.Ratio(1, 10)) + "%";

        // ---- Every month -----------------------------------------------------------------------------------

        private void AddStartingLoan(Person person, StartInfo start, GameDate today)
        {
            person.Credit.MonthsOnTime = 6;
            person.Credit.Add(new CreditAccount
            {
                Kind = CreditKind.StudentLoan, Name = start.DebtName, Opened = today.AddDays(-365L * start.DebtYearsOpen), Balance = start.Debt, Borrowed = start.Debt,
                Rate = start.DebtRate, Payment = start.DebtPayment, OnTime = 6,
            });
        }

        /// <summary>What a broker loan left behind. It is paid back over about ten years.</summary>
        public void AddBrokerDebt(Person person, Money amount, Fix rate, GameDate today) => AddDebt(person, CreditKind.BrokerDebt, "Broker debt", amount, rate, today);

        /// <summary>A guaranteed loan that a failed business left behind. It is paid back over about ten years.</summary>
        public void AddBusinessDebt(Person person, Money amount, Fix rate, GameDate today) => AddDebt(person, CreditKind.BusinessDebt, "Business debt", amount, rate, today);

        private static void AddDebt(Person person, CreditKind kind, string name, Money amount, Fix rate, GameDate today)
        {
            if (amount <= Money.Zero) return;
            CreditAccount? same = person.Credit.Accounts.Find(item => item.Kind == kind && !item.IsClosed);
            if (same == null) same = person.Credit.Add(new CreditAccount { Kind = kind, Name = name, Opened = today });
            same.Balance += amount;
            same.Borrowed += amount;
            same.Rate = rate;
            same.Payment = Money.Max(Money.FromUnits(25), PaymentFor(same.Balance, rate, BrokerDebtMonths));
            person.Credit.Mark(0, MarkKind.Shortfall, today, name);
        }

        private bool PutOnCard(Person person, Money cost, Money salesTax)
        {
            Money total = cost + salesTax;
            bool shortOfCash = _ledger.Get(person.Cash).Balance < total;
            foreach (CreditAccount card in person.Credit.Accounts)
            {
                if (!card.IsCard || card.Room < total || card.Use == CardUse.Nothing || (card.Use == CardUse.WhenShort && !shortOfCash)) continue;

                // A card for everyday bills takes one a month, and more while that does not hurt the score.
                if (!shortOfCash && card.Balance > Money.Zero && card.Balance + total > card.Limit * CreditScore.FreeUse) continue;
                card.Balance += total;
                _ledger.Transfer(_outside, _taxes.Government, salesTax);
                _taxes.FileOf(person.Actor).Year.SalesTax += salesTax;
                return true;
            }
            return false;
        }

        private void PayCredit(Person person, GameDate today, List<Notice> notices)
        {
            if (person.Credit.Filing) return;
            foreach (CreditAccount account in person.Credit.Accounts)
            {
                if (account.IsClosed) continue;
                if (!account.IsCard && today.Day == DebtDay) PayLoan(person, account, today, notices);
                else if (account.IsCard && today.Day == CardStatementDay) SendStatement(person, account, today, notices);
                else if (account.IsCard && today.Day == CardDueDay) PayCard(person, account, today, notices);
            }
        }

        private void PayLoan(Person person, CreditAccount loan, GameDate today, List<Notice> notices)
        {
            if (today.DayNumber - loan.Opened.DayNumber < DaysBeforeFirstPayment) return;
            loan.Balance += loan.Balance * (loan.Rate * Twelfth);
            Money due = Money.Min(loan.Payment, loan.Balance);
            loan.Balance -= due;
            if (Charge(person, loan.Name, "", due, Money.Zero, today, notices, loan.Number)) PaidOnTime(person, loan);
            if (loan.Balance > Money.Zero) return;
            Close(person, loan, today);
            notices.Add(new Notice(person.Actor, NoticeKind.Info, "You made the last payment on your " + loan.Name.ToLowerInvariant() + ".", NoticeTopic.Debts));
        }

        private static void PaidOnTime(Person person, CreditAccount account)
        {
            account.OnTime++;
            person.Credit.PaidThisMonth = true;
        }

        private void SendStatement(Person person, CreditAccount card, GameDate today, List<Notice> notices)
        {
            if (card.Carries) card.Balance += card.Balance * (RateOf(card) * Twelfth);
            card.Statement = card.StatementLeft = card.Balance;

            // Once a year the card company looks again.
            if (today.Month != card.Opened.Month || today.Year == card.Opened.Year || card.Frozen || person.Overdue.Count > 0 || card.OnTime < 6) return;
            CardProduct product = _settings.Credit.FindCard(card.Product)!;
            if (RefusalFor(person, today).Length > 0) return;
            if (card.Kind == CreditKind.SecuredCard)
            {
                if (ScoreOf(person, today).Value < GraduationScore) return;
                Money deposit = card.Deposit;
                _ledger.Transfer(_outside, person.Cash, deposit);
                card.Deposit = Money.Zero;
                card.Kind = CreditKind.Card;
                card.Name = "Basic card";
                notices.Add(new Notice(person.Actor, NoticeKind.Income, "Your card company trusts you now. Your secured card became a basic card, and your deposit of " + deposit + " is back.", NoticeTopic.Debts, deposit));
                return;
            }
            Money limit = CardLimit(person, product);
            if (limit <= card.Limit * Fix.Ratio(11, 10)) return;
            card.Limit = limit;
            notices.Add(new Notice(person.Actor, NoticeKind.Info, "The limit on your " + card.Name.ToLowerInvariant() + " went up to " + limit + ".", NoticeTopic.Debts));
        }

        private void PayCard(Person person, CreditAccount card, GameDate today, List<Notice> notices)
        {
            if (card.Statement <= Money.Zero) return;
            if (card.StatementLeft <= Money.Zero)
            {
                // Already paid by hand.
                PaidOnTime(person, card);
                card.Carries = false;
                return;
            }
            Money least = Money.Min(card.StatementLeft, MinimumOf(card, card.Statement)), cash = _ledger.Get(person.Cash).Balance;
            Money pay = !card.PaysInFull ? least : card.StatementLeft <= cash ? card.StatementLeft : Money.Max(least, cash * Fix.Ratio(1, 2));
            card.Balance -= pay;
            card.StatementLeft -= pay;
            if (Charge(person, card.Name, "", pay, Money.Zero, today, notices, card.Number))
            {
                PaidOnTime(person, card);
                if (card.PaysInFull && card.StatementLeft > Money.Zero)
                    notices.Add(new Notice(person.Actor, NoticeKind.Info, "You could not pay your " + card.Name.ToLowerInvariant() + " in full. The " + card.StatementLeft + " that is left costs interest.", NoticeTopic.Debts));
            }
            card.Carries = card.StatementLeft > Money.Zero;
        }

        /// <summary>A bill that stays unpaid gets on the credit file after 30 days, and hurts more after 60 and 90.</summary>
        private static void MarkLateBills(Person person, GameDate today, List<Notice> notices)
        {
            foreach (OverdueBill bill in person.Overdue)
            {
                long days = today.DayNumber - bill.Since.DayNumber;
                if (days != 30 && days != 60 && days != 90) continue;
                person.Credit.Mark(bill.Number, days == 30 ? MarkKind.Late30 : days == 60 ? MarkKind.Late60 : MarkKind.Default, today, bill.Name);
                CreditAccount? account = person.Credit.Find(bill.Account);
                if (days == 90 && account != null) account.Frozen = true;
                notices.Add(new Notice(person.Actor, NoticeKind.Urgent, bill.Name + " is " + days + " days late. Your credit score went down.", NoticeTopic.Debts));
            }
        }

        // ---- Landlords -------------------------------------------------------------------------------------

        public LandlordAnswer AskLandlord(Person person, LivingOption option, GameDate today)
        {
            int score = ScoreOf(person, today).Value;
            return score >= option.LowestScore ? LandlordAnswer.Yes : score >= option.LowestScore - RefusedBelow ? LandlordAnswer.Deposit : LandlordAnswer.No;
        }

        public Money DepositFor(Person person, LivingOption option) => MonthlyCost(person, _settings.Living[HousingIndex], option) * Fix.FromInt(2);

        private void ReturnRentDeposit(Person person)
        {
            _ledger.Transfer(_outside, person.Cash, person.RentDeposit);
            person.RentDeposit = Money.Zero;
        }

        // ---- Bankruptcy ------------------------------------------------------------------------------------

        /// <summary>What a person keeps, besides retirement savings and a home deposit.</summary>
        public Money ProtectedCash => _settings.Credit.Protected * _macro.PriceLevel;

        /// <summary>Loans, cards, unpaid bills and tax, including tax on this year's income so far.</summary>
        public Money AllOwed(Person person, GameDate today)
        {
            Money total = person.Credit.Owed();
            foreach (OverdueBill bill in person.Overdue) total += bill.Owed;
            TaxFile file = _taxes.FileOf(person.Actor);
            return total + file.Owed() + Money.Max(Money.Zero, _taxes.OwedSoFar(file, today));
        }

        /// <summary>
        /// Settles everything once all investments are cash. Tax is paid first, then unpaid bills, then debts in
        /// proportion to their size. Whatever is left is cleared.
        /// </summary>
        public void SettleBankruptcy(Person person, GameDate today, List<Notice> notices)
        {
            foreach (CreditAccount account in person.Credit.Accounts)
            {
                _ledger.Transfer(_outside, person.Cash, account.Deposit);
                account.Deposit = Money.Zero;
            }
            _ledger.Transfer(person.TaxSavings, person.Cash, _ledger.Get(person.TaxSavings).Balance);
            if (person.HasBrokerage) _ledger.Transfer(person.Brokerage, person.Cash, _ledger.Get(person.Brokerage).Balance);

            Money owed = AllOwed(person, today), start = _ledger.Get(person.Cash).Balance;
            Money left = Money.Max(Money.Zero, start - ProtectedCash);
            left -= _taxes.Settle(_taxes.FileOf(person.Actor), left, today);
            foreach (OverdueBill bill in person.Overdue)
            {
                Money pay = Money.Min(bill.Owed, left), tax = Money.Min(pay, bill.SalesTax);
                Spend(person, pay - tax, tax);
                left -= pay;
            }
            person.Overdue.Clear();

            Money debts = person.Credit.Owed(), pot = Money.Min(left, debts);
            foreach (CreditAccount account in person.Credit.Accounts)
            {
                if (account.IsClosed) continue;
                if (account.Balance > Money.Zero) Spend(person, Money.FromCents(WideMath.MulDiv(pot.Cents, account.Balance.Cents, debts.Cents)), Money.Zero);
                account.Balance = Money.Zero;
                Close(person, account, today);
            }
            person.Credit.Filing = false;
            Money kept = _ledger.Get(person.Cash).Balance;
            var report = new BankruptcyReport(today, owed, start - kept, kept);
            person.Credit.Bankruptcies.Add(report);
            person.Credit.Mark(0, MarkKind.Bankruptcy, today, "Bankruptcy");
            notices.Add(new Notice(person.Actor, NoticeKind.Urgent, "Your bankruptcy is settled. You owe nothing, and you keep " + kept + ". " + report.Cleared
                + " of debt was cleared. A secured card and bills paid on time rebuild your score.", NoticeTopic.Debts));
        }
    }
}
