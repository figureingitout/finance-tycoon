using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Banks
{
    /// <summary>Every day: whether people trust a bank, how much they bring or take, and where the cash for it comes from.</summary>
    public sealed partial class BankEngine
    {
        /// <summary>Below this much trust people take their money out.</summary>
        public static readonly Fix RunBelow = Fix.Ratio(60, 100);
        private static readonly Fix MostADay = Fix.Ratio(30, 100), WindowShare = Fix.Ratio(65, 100);

        /// <summary>What people would think of a bank if they had time to look closely.</summary>
        public Fix TrustTarget(Bank bank)
        {
            Money capital = CountedCapital(bank);
            Fix trust = Fix.One, needed = Rules.Lowest + Rules.Buffer, seen = Ratio(capital + Money.Min(Money.Zero, BondGain(bank)) * Fix.Ratio(40, 100), RiskAssets(bank));
            if (seen < needed) trust -= (needed - Fix.Max(Fix.Zero, seen)) / needed * Fix.Ratio(75, 100);
            Money lost = -bank.LastYear(report => report.Profit) - bank.Current.BeforeTax;
            if (lost > Money.Zero && capital > Money.Zero) trust -= Fix.Min(Fix.Ratio(25, 100), Ratio(lost, capital));
            if (bank.Uninsured > Money.Zero)
            {
                Fix cover = Ratio(Liquid(bank), bank.Uninsured);
                if (cover < Half) trust -= (Half - Fix.Max(Fix.Zero, cover)) * Half;
            }

            // Worry about banks in general hits the weaker ones harder.
            trust -= Worry * (Fix.Ratio(25, 100) + (Fix.One - Fix.Max(Fix.Zero, trust)));
            trust -= bank.Stage == BankStage.Sound ? Fix.Zero : Fix.Ratio(3 + 4 * (int)bank.Stage, 100);
            trust -= Fix.Min(Fix.Ratio(20, 100), bank.Leaving);
            return Fix.Clamp(trust, Fix.Zero, Fix.One);
        }

        /// <summary>What people would keep in the bank with this plan once word has spread.</summary>
        public Money DepositsWanted(Bank bank, BankPlan plan) => DepositsWanted(bank, plan, bank.Known, bank.Trust);
        private Money DepositsWanted(Bank bank, BankPlan plan, Fix known, Fix trust)
        {
            Fix extra = Fix.Max(Fix.Zero, MarketDepositRate + plan.DepositExtra) - MarketDepositRate;
            Fix pull = Fix.Clamp(FixMath.Exp(extra * Fix.FromInt(40)), Fix.Ratio(3, 10), Fix.FromInt(3));
            Fix fees = Fix.One - (plan.Fees - Fix.One) * Fix.Ratio(30, 100), staff = Fix.One + (Fix.Min(plan.Staff, Fix.Ratio(12, 10)) - Fix.One) * Half;
            Fix share = Fix.Min(Fix.One, Ratio(bank.Deposits, MarketOf(bank))), crowd = (Fix.One - share) * (Fix.One - share);
            return Reach(bank) * (pull * fees * staff * crowd) * (known * (Fix.Ratio(4, 10) + trust * Fix.Ratio(6, 10)));
        }

        /// <summary>The part of deposits that is above the insured limit. A high rate draws large sums that also leave first.</summary>
        private Fix UninsuredPart(Bank bank, BankPlan plan)
        {
            Fix limit = Ratio(_settings.InsuredLimit * _macro.PriceLevel, Rules.InsuredLimit);
            return Fix.Clamp((bank.Size.Uninsured + Fix.Max(Fix.Zero, plan.DepositExtra) * Fix.FromInt(8)) * Fix.Clamp(limit, Fix.Ratio(3, 10), Fix.Ratio(16, 10)), Fix.Ratio(5, 100), Fix.Ratio(80, 100));
        }

        private void StepDeposits(Bank bank, GameDate today)
        {
            Fix target = TrustTarget(bank);
            bank.Trust += (target - bank.Trust) * (target < bank.Trust ? Fix.Ratio(35, 100) : Fix.Ratio(3, 100));
            bank.Known += (Fix.One - bank.Known) * Fix.Ratio(2, 1000);
            bank.Leaving *= Fix.Ratio(85, 100);

            BankPlan plan = PlanOf(bank);
            Money wanted = DepositsWanted(bank, plan), before = bank.Deposits;
            Fix part = UninsuredPart(bank, plan);
            Money insured = Drift(bank.Insured, wanted * (Fix.One - part)), uninsured = Drift(bank.Uninsured, wanted * part);
            if (bank.Trust < RunBelow)
            {
                Fix fear = (RunBelow - bank.Trust) / RunBelow, speed = fear * fear * MostADay;
                insured = Money.Min(insured, -(bank.Insured * (speed * Fix.Ratio(1, 30))));
                uninsured = Money.Min(uninsured, -(bank.Uninsured * speed));
            }
            bank.Insured += insured;
            bank.Uninsured += uninsured;
            Money change = insured + uninsured;
            NoticeRun(bank, today);
            if (change >= Money.Zero)
            {
                Take(bank, change);
                return;
            }
            if (before > Money.Zero) bank.Leaving += Ratio(-change, before);
            if (!Pay(bank, -change)) Resolve(bank, today, "it could not pay its depositors");
        }

        private static Money Drift(Money now, Money wanted) => (wanted - now) * (wanted > now ? Fix.Ratio(6, 1000) : Fix.Ratio(4, 1000));

        private void NoticeRun(Bank bank, GameDate today)
        {
            bool runs = bank.Trust < RunBelow;
            if (!runs && bank.WasRunning && bank.Trust > RunBelow + Fix.Ratio(5, 100))
            {
                bank.WasRunning = false;
                Tell(bank, "People trust " + bank.Name + " again, and the run is over.");
            }
            if (!runs || bank.WasRunning || bank.Deposits <= Money.Zero) return;
            bank.WasRunning = true;
            bank.Note(today, "People lost trust and began to take their money out.");
            Warn(bank, "People are taking their money out of " + bank.Name + ". Money that you put in brings back trust.");
            Announce(bank, "People line up at " + bank.Name + " to take their money out.");
        }

        // ---- Finding cash --------------------------------------------------------------------------------------

        /// <summary>Pays something, and finds the cash for it if it is not there. False if there is none to be found.</summary>
        private bool Pay(Bank bank, Money amount)
        {
            if (amount <= Money.Zero) return true;
            Money cash = CashOf(bank);
            if (cash < amount) FindCash(bank, amount - cash);
            if (CashOf(bank) < amount) return false;
            Give(bank, amount);
            return true;
        }

        /// <summary>First other banks, then bonds at whatever they bring, then the Central Bank.</summary>
        private void FindCash(Bank bank, Money missing)
        {
            missing -= BorrowFromBanks(bank, missing);
            if (missing <= Money.Zero) return;
            missing -= SellBonds(bank, missing);
            if (missing <= Money.Zero) return;
            missing = Money.Min(missing, WindowRoom(bank));
            if (missing <= Money.Zero || !_world.Window(bank, missing)) return;
            bank.Emergency += missing;
            bank.EmergencyRate = _macro.BaseRate + _settings.WindowSpread;
            Take(bank, missing);
        }

        /// <summary>What the Central Bank would still lend against good loans.</summary>
        public Money WindowRoom(Bank bank) => CapitalOf(bank) <= Money.Zero ? Money.Zero : Money.Max(Money.Zero, (bank.Lent - bank.Of(LoanKind.Margin).Balance) * WindowShare - bank.Emergency);

        private Money BorrowFromBanks(Bank bank, Money wanted)
        {
            Money got = Money.Zero;
            if (bank.Trust < RunBelow || bank.Stage >= BankStage.MustRaise) return got;
            foreach (Bank lender in _banks)
            {
                if (got >= wanted) break;
                if (lender == bank || lender.Stage != BankStage.Sound || lender.Emergency > Money.Zero) continue;
                Money spare = Money.Min(CashOf(lender) - lender.Deposits * Fix.Max(Rules.Reserves, PlanOf(lender).Cash * Fix.Ratio(7, 10)), CapitalOf(lender) * Fix.Ratio(15, 100) - OwedBetween(lender, bank));
                spare = Money.Min(spare, wanted - got);
                if (spare <= Money.Zero) continue;
                _ledger.Transfer(lender.Account, bank.Account, spare);
                BankToBank? open = _between.Find(loan => loan.Lender == lender.Number && loan.Borrower == bank.Number);
                if (open == null) _between.Add(new BankToBank { Lender = lender.Number, Borrower = bank.Number, Amount = spare });
                else open.Amount += spare;
                got += spare;
            }
            return got;
        }

        private Money OwedBetween(Bank lender, Bank borrower)
        {
            foreach (BankToBank loan in _between) if (loan.Lender == lender.Number && loan.Borrower == borrower.Number) return loan.Amount;
            return Money.Zero;
        }

        /// <summary>Sells bonds until they bring this much. What they bring above or below the books is a gain or a loss.</summary>
        internal Money SellBonds(Bank bank, Money wanted)
        {
            if (bank.Bonds <= Money.Zero || wanted <= Money.Zero) return Money.Zero;
            Fix price = BondPrice(bank);
            Money sold = Money.Min(bank.Bonds, Money.FromCents(WideMath.MulDiv(wanted.Cents, Fix.Scale, price.Raw) + 1)), brings = sold * price;
            bank.Bonds -= sold;
            bank.Current.BondSales += brings - sold;
            Take(bank, brings);
            return brings;
        }

        private void BuyBonds(Bank bank, Money amount, int years)
        {
            if (amount <= Money.Zero) return;
            Fix part = Fix.Ratio(amount.Cents, (bank.Bonds + amount).Cents), length = Fix.FromInt(years);
            bank.BondRate += (BondYield(length) - bank.BondRate) * part;
            bank.BondYears += (length - bank.BondYears) * part;
            bank.Bonds += amount;
            Give(bank, amount);
        }

        /// <summary>Keeps the reserves that the rules ask for, and pays back what was borrowed in a pinch.</summary>
        private void StepCash(Bank bank, GameDate today)
        {
            Money least = ReservesNeeded(bank), cash = CashOf(bank);
            if (cash < least)
            {
                FindCash(bank, least - cash);
                cash = CashOf(bank);
            }
            bank.ShortDays = cash < least ? bank.ShortDays + 1 : 0;
            Money spare = cash - Money.Max(least, bank.Deposits * PlanOf(bank).Cash * Fix.Ratio(8, 10));
            if (spare <= Money.Zero) return;
            if (bank.Emergency > Money.Zero) spare -= RepayWindow(bank, spare);
            for (int i = _between.Count - 1; i >= 0 && spare > Money.Zero; i--)
            {
                BankToBank loan = _between[i];
                if (loan.Borrower != bank.Number) continue;
                Money back = Money.Min(spare, loan.Amount);
                _ledger.Transfer(bank.Account, Find(loan.Lender)!.Account, back);
                loan.Amount -= back;
                spare -= back;
                if (loan.Amount == Money.Zero) _between.RemoveAt(i);
            }
        }

        private Money RepayWindow(Bank bank, Money most)
        {
            Money back = Money.Min(Money.Min(most, bank.Emergency), CashOf(bank));
            Give(bank, back);
            bank.Emergency -= back;
            return back;
        }
    }
}
