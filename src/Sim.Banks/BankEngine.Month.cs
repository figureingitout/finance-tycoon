using System;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Banks
{
    /// <summary>Every month: interest, defaults, costs and new loans. Every quarter: tax, the owner's part and the report.</summary>
    public sealed partial class BankEngine
    {
        private static readonly Fix FeeIncome = Fix.Ratio(35, 10_000), ControlCost = Fix.Ratio(12, 10_000), Speed = Fix.Ratio(4, 100);

        /// <summary>How often a large borrower fails in a normal month, for a bank that likes a little risk.</summary>
        private static readonly Fix LargeLoss = Fix.Ratio(6, 1000);

        /// <summary>Capital that a bank keeps above what is needed before it lends more.</summary>
        private static readonly Fix Room = Fix.Ratio(1, 100);

        /// <summary>How many people want a loan when the bank is as strict as this, against a bank that takes good scores.</summary>
        private static readonly int[] Access = { 150, 125, 100, 70, 40 };

        /// <summary>How much of the usual losses happen. Good people find better borrowers.</summary>
        private static Fix CareOf(Bank bank) => Fix.Ratio(115, 100) - bank.Skill * Fix.Ratio(30, 100);

        private void StepMonth(Bank bank, GameDate today)
        {
            BankPlan plan = PlanOf(bank);
            BankReport now = bank.Current;
            Money cashIn = Money.Zero, costs = Money.Zero;
            Fix care = CareOf(bank);
            foreach (LoanTerms terms in _settings.Loans)
            {
                LoanBook book = bank.Of(terms.Kind);
                if (book.Balance <= Money.Zero) continue;
                Money lost = Money.Min(book.Balance, book.Balance * (Fix.Min(Fix.One, book.Loss * Cycle(terms.Kind) * bank.Luck * care) * Twelfth));
                costs += book.Balance * (terms.Care * Twelfth);
                book.Balance -= lost;
                Money interest = book.Balance * (RateOf(bank, terms.Kind) * Twelfth), back = Money.FromCents(book.Balance.Cents / terms.Months);
                book.Balance -= back;
                cashIn += interest + back;
                now.Interest += interest;
                now.Losses += lost;
            }
            LoseLargeBorrower(bank, today);
            StepFamilyLoans(bank, ref cashIn);

            Money coupons = bank.Bonds * (bank.BondRate * Twelfth), ended = bank.Bonds > Money.Zero ? bank.Bonds * (Fix.One / (Fix.FromInt(12) * Fix.Max(Fix.One, bank.BondYears))) : Money.Zero;
            bank.Bonds -= ended;
            now.BondIncome += coupons;
            Money fees = bank.Deposits * (FeeIncome * plan.Fees * Twelfth);
            now.Fees += fees;
            Take(bank, cashIn + coupons + ended + fees);

            Money savers = bank.Deposits * (DepositRateOf(bank) * Twelfth), window = bank.Emergency * (bank.EmergencyRate * Twelfth);
            costs += YearlyCosts(bank, plan) * Twelfth;
            Fix risk = bank.Stage != BankStage.Sound ? Fix.FromInt(4) : RatioOf(bank) < NeededBy(bank) + Room ? Fix.FromInt(2) : Fix.One;
            Money insurance = bank.Insured * (_settings.Premium * risk * Twelfth);
            now.PaidToSavers += savers;
            now.OtherInterest += window;
            now.Costs += costs;
            now.Insurance += insurance;
            InsuranceFund += insurance;
            if (!Pay(bank, savers + window + costs + insurance) || !PayBanks(bank))
            {
                Resolve(bank, today, "it could not pay its bills");
                return;
            }
            StepControls(bank, plan);
            Lend(bank, plan, today);
        }

        /// <summary>What borrowers pay for a year on the loans that are out.</summary>
        public Fix RateOf(Bank bank, LoanKind kind) => _settings.Of(kind).IsFixed ? bank.Of(kind).Rate : Fix.Max(Fix.Zero, _macro.BaseRate + bank.Of(kind).Rate);

        /// <summary>Offices, staff, systems, controls and the manager, for a year.</summary>
        public Money YearlyCosts(Bank bank, BankPlan plan) =>
            (bank.Size.HeadOffice + bank.Size.BranchCost * Fix.FromInt(bank.Branches)) * Scale * (Fix.Ratio(35, 100) + plan.Staff * Fix.Ratio(65, 100)) + AssetsOf(bank) * (ControlCost * plan.Controls) + ManagerPay(bank);

        private bool PayBanks(Bank bank)
        {
            Fix rate = (_macro.BaseRate + Fix.Ratio(1, 1000)) * Twelfth;
            foreach (BankToBank loan in _between.ToArray())
            {
                if (loan.Borrower != bank.Number) continue;
                Bank lender = Find(loan.Lender)!;
                Money interest = loan.Amount * rate;
                if (interest <= Money.Zero) continue;
                if (CashOf(bank) < interest) FindCash(bank, interest - CashOf(bank));
                if (CashOf(bank) < interest) return false;
                _ledger.Transfer(bank.Account, lender.Account, interest);
                bank.Current.OtherInterest += interest;
                lender.Current.Interest += interest;
            }
            return true;
        }

        /// <summary>Now and then a large business fails and takes a part of the loans with it.</summary>
        private void LoseLargeBorrower(Bank bank, GameDate today)
        {
            LoanBook book = bank.Of(LoanKind.Business);
            bool happens = _rng.Chance(LargeLoss * Cycle(LoanKind.Business) * (Half + bank.Appetite));
            Fix part = Fix.Ratio(2 + _rng.NextBelow(6), 100); // 4.5% on average.
            if (!happens || book.Balance <= Money.Zero) return;
            Money lost = book.Balance * part;
            book.Balance -= lost;
            bank.Current.Losses += lost;
            bank.Note(today, "A large borrower failed. The bank lost " + lost + ".");
            Warn(bank, "A large business that borrowed from " + bank.Name + " has failed. The bank lost " + lost + ".", lost);
        }

        private void StepControls(Bank bank, BankPlan plan)
        {
            Fix target = Fix.Clamp(Fix.FromInt(25) + plan.Controls * Fix.FromInt(42) + (bank.Skill - Half) * Fix.FromInt(25) + (plan.Staff - Fix.One) * Fix.FromInt(20), Fix.Zero, Fix.FromInt(100));
            bank.ControlScore += (target - bank.ControlScore) * Fix.Ratio(12, 100);
        }

        // ---- New loans -----------------------------------------------------------------------------------------

        /// <summary>How much of one kind people would borrow from this bank, whatever money it has.</summary>
        public Money LoansWanted(Bank bank, BankPlan plan, LoanKind kind) => LoansWanted(bank, plan, kind, bank.Known);
        private Money LoansWanted(Bank bank, BankPlan plan, LoanKind kind, Fix known)
        {
            Fix price = Fix.Clamp(FixMath.Exp(plan.ExtraOf(kind) * Fix.FromInt(-35)), Fix.Ratio(5, 100), Fix.FromInt(2));
            Fix mood = Fix.Clamp(Fix.One + _macro.OutputGap * Fix.FromInt(2), Half, Fix.Ratio(12, 10));
            return Reach(bank) * (_settings.Of(kind).Demand * price * Fix.Ratio(Access[plan.LowestBand - 1], 100)) * (mood * (Fix.Ratio(3, 10) + known * Fix.Ratio(7, 10)));
        }

        /// <summary>What the plan would have out in loans.</summary>
        public Money MoneyToLend(Bank bank, BankPlan plan) => Money.Max(Money.Zero, (bank.Deposits + CountedCapital(bank) - bank.Property - bank.OwnerLoans) * plan.Lend);

        private void Lend(Bank bank, BankPlan plan, GameDate today)
        {
            Money least = Money.Max(ReservesNeeded(bank) * Fix.Ratio(11, 10), bank.Deposits * plan.Cash);
            Money money = MoneyToLend(bank, plan), room = LoanRoom(bank);
            bool stopped = bank.Stage >= BankStage.Limited || today < bank.StoppedUntil;
            var wanted = new Money[_settings.Loans.Count];
            Money total = Money.Zero, weighted = Money.Zero;
            foreach (LoanTerms terms in _settings.Loans)
            {
                Money goal = Money.Min(money * Fix.Ratio(plan.ShareOf(terms.Kind), 100), LoansWanted(bank, plan, terms.Kind)), balance = bank.Of(terms.Kind).Balance;
                Money more = Money.Max(Money.Zero, goal - balance);

                // When lending may not grow, half of what was paid back can go out again.
                if (stopped) more = Money.Min(more, Money.FromCents(balance.Cents / terms.Months / 2));
                wanted[(int)terms.Kind] = more;
                total += more;
                weighted += more * terms.Weight;
            }
            Money quick = Reach(bank) * (Speed * plan.Staff), cash = Money.Max(Money.Zero, CashOf(bank) - least);
            if (cash < Money.Min(total, quick) && BondPrice(bank) > Fix.Ratio(97, 100)) cash += SellBonds(bank, Money.Min(Money.Min(total, quick) - cash, bank.Bonds * Fix.Ratio(8, 100)));
            cash = Money.Min(cash, Money.Max(Money.Zero, CashOf(bank) - ReservesNeeded(bank)));
            Fix part = Fix.One;
            if (total > quick) part = Fix.Min(part, Ratio(quick, total));
            if (total > cash) part = Fix.Min(part, Ratio(cash, total));
            if (weighted > room) part = Fix.Min(part, Ratio(room, weighted));
            Money fees = Money.Zero;
            if (part > Fix.Zero)
            {
                foreach (LoanTerms terms in _settings.Loans)
                {
                    Money more = wanted[(int)terms.Kind] * part;
                    if (more <= Money.Zero) continue;
                    more = Money.Min(more, CashOf(bank));
                    Give(bank, more);
                    bank.Of(terms.Kind).Add(more, NewRate(plan, terms.Kind) - (terms.IsFixed ? Fix.Zero : _macro.BaseRate), NewLoss(plan, terms.Kind));
                    fees += more * (terms.Fee * plan.Fees);
                }
            }
            Take(bank, fees);
            bank.Current.Fees += fees;
            Money spare = CashOf(bank) - least;
            if (spare > Money.Zero && bank.Emergency == Money.Zero && OwedToBanks(bank) == Money.Zero) BuyBonds(bank, spare, plan.BondYears);
        }

        /// <summary>How many more risk-weighted assets the capital could carry.</summary>
        private Money LoanRoom(Bank bank)
        {
            Money carries = CountedCapital(bank) * (Fix.One / (NeededBy(bank) + Room));
            return carries < RiskAssets(bank) ? Money.Zero : carries - Weighted(bank);
        }

        // ---- Every quarter ---------------------------------------------------------------------------------------

        private void CloseQuarter(Bank bank, GameDate today)
        {
            GameDate end = today.AddDays(-1);
            BankReport now = bank.Current;
            Money profit = now.BeforeTax + now.Fines; // Fines are not a cost that lowers tax.
            if (profit < Money.Zero) bank.OldLosses -= profit;
            else
            {
                Money used = Money.Min(profit, bank.OldLosses);
                bank.OldLosses -= used;
                now.Tax = Money.Min((profit - used) * _world.ProfitTax(), CashOf(bank));
                _ledger.Transfer(bank.Account, _world.Government, now.Tax);
            }
            if (bank.Stage == BankStage.Sound && now.Profit > Money.Zero) PayOut(bank, now.Profit * PlanOf(bank).Payout, now);
            now.Aside += SpareOf(bank) * (_macro.BaseRate * Fix.Ratio(1, 4));
            now.Year = end.Year;
            now.Quarter = end.Quarter;
            now.Cash = CashOf(bank);
            now.Loans = bank.Lent + bank.OwnerLoans;
            now.Bonds = bank.Bonds;
            now.Deposits = bank.Deposits;
            now.Capital = CapitalOf(bank);
            now.Ratio = RatioOf(bank);
            now.Trust = bank.Trust;
            bank.Reports.Add(now);
            while (bank.Reports.Count > Bank.ReportsKept) bank.Reports.RemoveAt(0); // Saves of 0.11.0 can hold more.
            bank.Current = new BankReport();
            bank.Luck = FixMath.Exp(_rng.NextNormal() * (_settings.PlaceOf(bank.Size) == 0 ? Fix.Ratio(35, 100) : Fix.Ratio(20, 100)));
            if (now.Profit != Money.Zero) Tell(bank, bank.Name + (now.Profit < Money.Zero ? " lost " + -now.Profit : " made a profit of " + now.Profit) + " last quarter.", now.Profit);
            if (bank.Control == PlanControl.Manager || bank.Owner == null) Adjust(bank, today);
            else if (bank.Control == PlanControl.Asks && bank.Stage != BankStage.Managed) Suggest(bank, today);
        }

        /// <summary>The largest amount that could leave now without the capital or the cash getting too thin.</summary>
        public Money MostOut(Bank bank)
        {
            if (bank.Stage != BankStage.Sound || bank.Emergency > Money.Zero) return Money.Zero;
            Money spare = CountedCapital(bank) - RiskAssets(bank) * (NeededBy(bank) + Room / Fix.FromInt(2));
            return Money.Max(Money.Zero, Money.Min(spare, CashOf(bank) - ReservesNeeded(bank)));
        }

        private void PayOut(Bank bank, Money amount, BankReport now)
        {
            amount = Money.Min(amount, MostOut(bank));
            if (amount <= Money.Zero) return;
            Money mine = amount * bank.OwnerPart;
            if (bank.Owner == null) Give(bank, mine);
            else
            {
                _ledger.Transfer(bank.Account, bank.OwnerAccount, mine);
                Events.Add(new BankEvent(BankEventKind.PaidOut, bank, bank.Name + " paid you " + mine + ".", mine, mine));
            }
            _ledger.Transfer(bank.Account, _world.CentralBank, amount - mine);
            now.PaidOut += amount;
        }
    }
}
