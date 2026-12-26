using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Banks
{
    /// <summary>What the Central Bank does about banks: rules, exams, orders, and what happens to a bank that cannot go on.</summary>
    public sealed partial class BankEngine
    {
        public const int DaysToRaise = 60, YearsManaged = 2, YearsRemembered = 10, DaysShort = 10;
        private const int FailuresKept = 60;
        public const int LowControls = 58;
        private static readonly Fix Hundredth = Fix.Ratio(1, 100);
        public static readonly Fix StressPass = Fix.Ratio(45, 1000);
        private static readonly Fix StressJobs = Fix.Ratio(5, 100), StressRates = Fix.Ratio(2, 100);

        /// <summary>A bank this large, against a year's output, matters to everybody.</summary>
        private static readonly Fix Important = Fix.Ratio(8, 1000);

        // ---- Rules ---------------------------------------------------------------------------------------------

        /// <summary>In good years the buffer grows, and in a recession part of it may be used.</summary>
        private void SetBuffer(GameDate today)
        {
            if (!Rules.Automatic || today.Month % 3 != 1) return;
            Fix goal = _macro.InRecession || Worry > Fix.Ratio(25, 100) ? Hundredth : _macro.PublicGap > Hundredth ? _settings.Buffer + Hundredth : _settings.Buffer;
            Fix step = Fix.Ratio(5, 1000);
            if (goal == Rules.Buffer) return;

            // Letting banks use the buffer helps at once. Asking for more must give them time.
            Rules.Buffer = goal < Rules.Buffer ? goal : Fix.Min(goal, Rules.Buffer + step);
            Declare(null, "Banks now need capital of " + Percent(Rules.Lowest + Rules.Buffer) + " of their risk-weighted assets.");
        }

        public string? SetRules(Fix lowest, Fix buffer, Fix reserves, Money insuredLimit, bool automatic)
        {
            if (lowest < Fix.Ratio(2, 100) || lowest > Fix.Ratio(30, 100)) return "The lowest capital can be from 2% to 30%.";
            if (buffer < Fix.Zero || buffer > Fix.Ratio(10, 100)) return "The buffer can be from 0% to 10%.";
            if (reserves < Fix.Zero || reserves > Fix.Ratio(30, 100)) return "Reserves can be from 0% to 30% of deposits.";
            if (insuredLimit < Money.FromUnits(1_000) || insuredLimit > Money.FromUnits(1_000_000_000)) return "The insured limit can be from $1,000 to $1 billion.";
            Rules.Lowest = lowest;
            Rules.Buffer = buffer;
            Rules.Reserves = reserves;
            Rules.InsuredLimit = insuredLimit;
            Rules.Automatic = automatic;
            return null;
        }

        // ---- Measures ------------------------------------------------------------------------------------------

        /// <summary>What the ratio alone calls for.</summary>
        public BankStage StageFor(Fix ratio, Fix needed)
        {
            if (ratio < Rules.Lowest * Half) return BankStage.Managed;
            if (ratio < Rules.Lowest * Fix.Ratio(75, 100)) return BankStage.MustRaise;
            return ratio < Rules.Lowest ? BankStage.Limited : ratio < needed ? BankStage.Warned : BankStage.Sound;
        }

        private void Supervise(Bank bank, GameDate today)
        {
            Fix ratio = RatioOf(bank), needed = NeededBy(bank);
            if (bank.IsListed && ratio < Rules.Lowest)
            {
                RepairListed(bank, today);
                return;
            }
            if (ratio < Rules.Lowest * Fix.Ratio(1, 4) || CapitalOf(bank) <= Money.Zero)
            {
                Resolve(bank, today, "its losses had used up its capital");
                return;
            }
            BankStage stage = StageFor(ratio, needed), was = bank.Stage;
            if (stage < BankStage.Limited && bank.ShortDays >= DaysShort) stage = BankStage.Limited;
            if (was == BankStage.MustRaise && stage < BankStage.Managed) stage = ratio >= needed ? BankStage.Sound : today >= bank.RaiseBy ? BankStage.Managed : BankStage.MustRaise;
            else if (was == BankStage.Managed) stage = ratio >= needed && !bank.HeldByHand ? BankStage.Sound : BankStage.Managed;
            else if (stage < was && ratio < (stage == BankStage.Sound ? needed : Rules.Lowest) + Fix.Ratio(2, 1000)) stage = was; // So that it does not go back and forth every day.
            if (stage != was) Move(bank, stage, today);
            if (bank.Stage == BankStage.Managed && !bank.HeldByHand && today >= bank.RaiseBy) Resolve(bank, today, "nobody put new money in");
            else if ((bank.Stage != BankStage.Sound || bank.WasRunning) && bank.Owner == null) MaybeRaise(bank, today);
        }

        private void Move(Bank bank, BankStage stage, GameDate today)
        {
            BankStage was = bank.Stage;
            bank.Stage = stage;
            string name = bank.Name, ratio = Percent(RatioOf(bank)), needed = Percent(NeededBy(bank));
            switch (stage)
            {
                case BankStage.Sound:
                    bank.Note(today, was == BankStage.Managed ? "The Central Bank gave the bank back to its owner." : "The bank has enough capital again.");
                    Tell(bank, name + " has enough capital again." + (was == BankStage.Managed ? " You run it again." : ""));
                    break;
                case BankStage.Warned:
                    bank.Note(today, "Warning: capital was " + ratio + ", and " + needed + " is needed.");
                    Warn(bank, "The capital of " + name + " is " + ratio + " and should be " + needed + ". Until then it pays nothing out and lends you nothing.");
                    break;
                case BankStage.Limited:
                    bank.Note(today, bank.ShortDays >= DaysShort ? "Lending may not grow, because cash was too low for " + DaysShort + " days." : "Lending may not grow. Capital was " + ratio + ".");
                    Warn(bank, "The Central Bank stopped " + name + " from lending more, because it has too little " + (bank.ShortDays >= DaysShort ? "cash" : "capital") + ".");
                    break;
                case BankStage.MustRaise:
                    bank.RaiseBy = today.AddDays(DaysToRaise);
                    Money missing = MissingFor(bank, NeededBy(bank));
                    bank.Note(today, "Order to put in " + missing + " by " + bank.RaiseBy.Words + ".");
                    Warn(bank, "The Central Bank orders you to put " + missing + " into " + name + " by " + bank.RaiseBy.Words + ". After that it takes over.", missing);
                    Declare(bank, name + " must find new capital, says the Central Bank.");
                    break;
                case BankStage.Managed:
                    bank.RaiseBy = today.AddDays(YearsManaged * 365);
                    bank.Note(today, "The Central Bank removed the management.");
                    Warn(bank, "The Central Bank now runs " + name + ". You get it back once its capital is at " + needed + " again. If that does not happen by " + bank.RaiseBy.Words + ", it is sold.");
                    Declare(bank, "The Central Bank takes over the management of " + name + ".");
                    Remember(bank, today, 2, "The Central Bank removed the management of " + name + ".");
                    break;
            }
        }

        private void Remember(Bank bank, GameDate today, int points, string text)
        {
            if (bank.Owner is ActorId owner) Marks.Add(new OwnerMark(owner, today, points, text));
        }

        public int MarkPoints(ActorId person)
        {
            int points = 0;
            foreach (OwnerMark mark in Marks) if (mark.Person == person) points += mark.Points;
            return points;
        }

        /// <summary>Families look for investors when their bank is in trouble. The worse it looks, the harder that is.</summary>
        private void MaybeRaise(Bank bank, GameDate today)
        {
            if (!_rng.Chance(Fix.Ratio(3, 100) * bank.Trust)) return;
            Money missing = MissingFor(bank, NeededBy(bank) + Fix.Ratio(15, 1000));
            if (missing <= Money.Zero) return;
            Take(bank, missing);
            bank.Current.PaidIn += missing;
            bank.Note(today, "Investors put in " + missing + ".");
            Announce(bank, bank.Name + " got " + missing.Said + " of new capital from investors.");
        }

        /// <summary>The listed company behind a bank must fill the hole. For its shareholders that is a loss.</summary>
        private void RepairListed(Bank bank, GameDate today)
        {
            Money missing = MissingFor(bank, NeededBy(bank) + Hundredth);
            Take(bank, missing);
            bank.Current.PaidIn += missing;
            bank.Note(today, "The company behind the bank had to put in " + missing + ".");
            Events.Add(new BankEvent(BankEventKind.CompanyLoss, bank, "had to put " + missing.Said + " into its bank after losses", missing));
        }

        // ---- Exams ---------------------------------------------------------------------------------------------

        /// <summary>What the ratio would be after two very bad years: many more people without work, higher rates and depositors who leave.</summary>
        public Fix StressTest(Bank bank)
        {
            Money lost = bank.OwnerLoans * Fix.Ratio(35, 100);
            foreach (LoanTerms terms in _settings.Loans)
            {
                LoanBook book = bank.Of(terms.Kind);
                lost += book.Balance * Fix.Min(Fix.Ratio(60, 100), book.Loss * CycleAt(terms.Kind, _macro.NaturalUnemployment + StressJobs) * Fix.FromInt(2));
            }

            // Bonds that must be sold to pay large depositors bring less than the books say.
            Money leave = bank.Uninsured * Fix.Ratio(40, 100) + bank.Insured * Fix.Ratio(5, 100), sold = Money.Min(bank.Bonds, Money.Max(Money.Zero, leave - (CashOf(bank) - ReservesNeeded(bank))));
            lost += sold * Fix.Max(Fix.Zero, Fix.One - PriceAt(bank, StressRates));
            Money earns = Money.Max(Money.Zero, bank.LastYear(report => report.BeforeTax + report.Losses + report.Fines));
            if (bank.Reports.Count > 0 && bank.Reports.Count < 4) earns = earns * Fix.Ratio(4, bank.Reports.Count);
            return Ratio(CountedCapital(bank) - Money.Max(Money.Zero, lost - earns), RiskAssets(bank));
        }

        private void Examine(Bank bank, GameDate today)
        {
            bank.NextExam = today.AddDays(365);
            bank.StressRatio = StressTest(bank);
            bank.HasStress = true;
            bool passed = bank.StressRatio >= StressPass;
            Fix extra = passed ? Fix.Zero : Fix.Clamp((StressPass - bank.StressRatio).RoundTo(Fix.Ratio(1, 1000)), Fix.Ratio(5, 1000), Fix.Ratio(4, 100));
            string found = "Yearly exam. In a deep crisis capital would be " + Percent(bank.StressRatio) + ", so the stress test was " + (passed ? "passed." : "failed. The bank must keep " + Percent(extra) + " more capital until the next one.");
            if (extra > bank.ExtraBuffer) Warn(bank, bank.Name + " failed its stress test. It must keep " + Percent(extra) + " more capital until the next exam.");
            else if (passed && bank.ControlScore >= Fix.FromInt(LowControls)) Tell(bank, bank.Name + " passed its yearly exam.");
            bank.ExtraBuffer = extra;
            if (bank.ControlScore < Fix.FromInt(LowControls))
            {
                Fix weak = (Fix.FromInt(LowControls) - bank.ControlScore) * Fix.Ratio(1, 10);
                Money fine = Money.Min(Money.Max(AssetsOf(bank) * (Fix.Ratio(5, 10_000) * (Fix.One + weak)), Money.FromUnits(20_000) * _macro.PriceLevel), CashOf(bank));
                _ledger.Transfer(bank.Account, _world.Government, fine);
                bank.Current.Fines += fine;
                found += " Controls were too weak. Fine: " + fine + ".";
                Warn(bank, "The Central Bank fined " + bank.Name + " " + fine + " for weak controls.", fine);
                Remember(bank, today, 1, "The Central Bank fined " + bank.Name + " for weak controls.");
            }
            bank.Note(today, found);
        }

        // ---- By hand -------------------------------------------------------------------------------------------

        public void ExamineNow(Bank bank, GameDate today) => Examine(bank, today);

        public void StopLending(Bank bank, int days, GameDate today)
        {
            bank.StoppedUntil = today.AddDays(days);
            if (days <= 0) return;
            bank.Note(today, "Lending may not grow until " + bank.StoppedUntil.Words + ".");
            Warn(bank, "The Central Bank stopped " + bank.Name + " from lending more until " + bank.StoppedUntil.Words + ".");
        }

        public void Hold(Bank bank, bool held, GameDate today)
        {
            if (held && bank.Stage != BankStage.Managed) Move(bank, BankStage.Managed, today);
            bank.HeldByHand = held;
        }

        public void CloseByHand(Bank bank, GameDate today) => Resolve(bank, today, "the Central Bank took away its charter", false);
        public bool RescueByHand(Bank bank, GameDate today) => Rescue(bank, today, "the Central Bank decided to save it", bank.Name);

        // ---- The end -------------------------------------------------------------------------------------------

        /// <summary>What loans of a kind would bring if they had to be sold now.</summary>
        private Fix SalePart(Bank bank, LoanKind kind) => Fix.Clamp(Fix.Ratio(97, 100) - bank.Of(kind).Loss * Cycle(kind) * Fix.Ratio(3, 2), Fix.Ratio(35, 100), Fix.Ratio(97, 100));
        private static readonly Fix PropertyPart = Fix.Ratio(60, 100), OwnerPartOfLoan = Fix.Ratio(70, 100);

        /// <summary>
        /// A bank that cannot go on. One that matters to everybody may be rescued. Otherwise a sound bank takes it over, and
        /// if there is none, everything is sold and paid out in order: Central Bank, insured savers, others, owner.
        /// </summary>
        private void Resolve(Bank bank, GameDate today, string why, bool mayRescue = true)
        {
            if (bank.IsListed)
            {
                RepairListed(bank, today);
                if (bank.Trust < RunBelow) bank.Trust = RunBelow + Fix.Ratio(10, 100);
                return;
            }
            Money assets = AssetsOf(bank);
            bool large = assets >= _macro.AnnualGdp * Important;
            if (mayRescue && large && bank.OwnerPart == Fix.One && _rng.Chance(_macro.InRecession || Worry > Fix.Ratio(15, 100) ? Fix.Ratio(85, 100) : Fix.Ratio(50, 100)) && Rescue(bank, today, why, bank.Name)) return;

            // The owner's loans are worth less without a bank that waits. The owner still owes all of it.
            Take(bank, bank.OwnerLoans * OwnerPartOfLoan);
            bank.OwnerLoans = Money.Zero;
            OwnerLoans.RemoveAll(loan => loan.Lender == bank.Number);

            Fix[] parts = { SalePart(bank, LoanKind.Mortgage), SalePart(bank, LoanKind.Personal), SalePart(bank, LoanKind.Business), SalePart(bank, LoanKind.Margin) };
            Money fair = CashOf(bank) + bank.Bonds * BondPrice(bank) + bank.Property * PropertyPart + LentToBanks(bank);
            for (int i = 0; i < parts.Length; i++) fair += bank.Loans[i].Balance * parts[i];
            Bank? buyer = BuyerFor(bank);
            var report = new BankFailure { Bank = bank.Number, Name = bank.Name, Date = today, Why = why, Assets = assets, Deposits = bank.Deposits };
            if (buyer != null) SellWhole(bank, buyer, parts, fair, report);
            else CloseDown(bank, parts, report);
            End(bank, today, report);
        }

        private Bank? BuyerFor(Bank bank)
        {
            Bank? best = null;
            Fix highest = Fix.Zero;
            Money more = RiskAssets(bank);
            foreach (Bank other in _banks)
            {
                if (other == bank || other.Owner != null || other.Stage != BankStage.Sound || other.Trust < Fix.Ratio(75, 100) || other.OwnerPart < Fix.One || other.IsListed) continue;
                if (other.Size.OneRegion && other.Region != bank.Region) continue;
                if (other.Branches + bank.Branches > other.Size.MostBranches || CapitalOf(other) < CapitalOf(bank)) continue;
                Fix after = Ratio(CountedCapital(other), RiskAssets(other) + more);
                if (after < NeededBy(other) || after <= highest) continue;
                highest = after;
                best = other;
            }
            return best;
        }

        /// <summary>A sound bank takes everything over. Deposit insurance fills the hole, so no depositor loses anything.</summary>
        private void SellWhole(Bank bank, Bank buyer, Fix[] parts, Money fair, BankFailure report)
        {
            Money debts = DebtsOf(bank), hole = debts - fair;
            report.End = BankEnd.Sold;
            report.Buyer = buyer.Name;
            if (hole > Money.Zero)
            {
                Take(bank, hole);
                InsuranceFund -= hole;
                report.FromInsurance = hole;
            }
            Money cash = CashOf(bank), surplus = Money.Max(Money.Zero, -hole);
            _ledger.Transfer(bank.Account, buyer.Account, cash);
            for (int i = 0; i < parts.Length; i++) buyer.Loans[i].Add(bank.Loans[i].Balance * parts[i], bank.Loans[i].Rate, bank.Loans[i].Loss);
            Money bonds = bank.Bonds * BondPrice(bank);
            if (bonds > Money.Zero)
            {
                Fix part = Fix.Ratio(bonds.Cents, (buyer.Bonds + bonds).Cents);
                buyer.BondRate += (BondYield(bank.BondYears) - buyer.BondRate) * part;
                buyer.BondYears += (bank.BondYears - buyer.BondYears) * part;
                buyer.Bonds += bonds;
            }
            buyer.Property += bank.Property * PropertyPart;
            buyer.Known = Fix.Min(Fix.One, (buyer.Known * Fix.FromInt(buyer.Branches) + bank.Known * Fix.FromInt(bank.Branches)) / Fix.FromInt(buyer.Branches + bank.Branches));
            buyer.Branches += bank.Branches;
            buyer.Insured += bank.Insured;
            buyer.Uninsured += bank.Uninsured + bank.Emergency; // Large savers lend what the Central Bank gets back.
            foreach (BankToBank loan in _between.ToArray())
            {
                if (loan.Lender == bank.Number) loan.Lender = buyer.Number;
                if (loan.Borrower == bank.Number) loan.Borrower = buyer.Number;
                BankToBank? same = _between.Find(item => item != loan && item.Lender == loan.Lender && item.Borrower == loan.Borrower);
                if (same != null) same.Amount += loan.Amount;
                if (same != null || loan.Lender == loan.Borrower) _between.Remove(loan);
            }
            SettleWindow(bank, bank.Emergency);
            surplus = Money.Min(surplus * Fix.Ratio(90, 100), MostOut(buyer));
            _ledger.Transfer(buyer.Account, _world.Outside, surplus);
            report.OwnerGot = surplus;
        }

        private void CloseDown(Bank bank, Fix[] parts, BankFailure report)
        {
            report.End = BankEnd.Closed;
            Money sold = bank.Bonds * BondPrice(bank) + bank.Property * PropertyPart;
            for (int i = 0; i < parts.Length; i++) sold += bank.Loans[i].Balance * parts[i];

            // Someone else takes over what other banks still owe it.
            foreach (BankToBank loan in _between.ToArray())
            {
                if (loan.Lender != bank.Number) continue;
                Find(loan.Borrower)!.Uninsured += loan.Amount;
                sold += loan.Amount;
                _between.Remove(loan);
            }
            Take(bank, sold);
            Money pot = CashOf(bank) * Fix.Ratio(98, 100); // The rest pays lawyers and the people who wind it up.
            Give(bank, CashOf(bank) - pot);
            Money first = Money.Min(pot, bank.Emergency);
            pot -= first;
            Give(bank, first);
            report.CentralBankLost = bank.Emergency - first;
            SettleWindow(bank, first);

            Money safe = Money.Min(pot, bank.Insured);
            pot -= safe;
            Give(bank, safe);
            report.FromInsurance = bank.Insured - safe;
            InsuranceFund -= report.FromInsurance;

            Money others = bank.Uninsured + OwedToBanks(bank), paid = Money.Min(pot, others);
            Fix part = others > Money.Zero ? Fix.Ratio(paid.Cents, others.Cents) : Fix.One;
            Money savers = Money.Min(pot, bank.Uninsured * part);
            pot -= savers;
            Give(bank, savers);
            report.SaversLost = bank.Uninsured - savers;
            foreach (BankToBank loan in _between.ToArray())
            {
                if (loan.Borrower != bank.Number) continue;
                Bank lender = Find(loan.Lender)!;
                Money back = Money.Min(pot, loan.Amount * part);
                pot -= back;
                _ledger.Transfer(bank.Account, lender.Account, back);
                lender.Current.Losses += loan.Amount - back;
                report.BanksLost += loan.Amount - back;
                if (loan.Amount > back) Warn(lender, lender.Name + " had lent " + loan.Amount + " to " + bank.Name + " and lost " + (loan.Amount - back) + " of it.", loan.Amount - back);
                _between.Remove(loan);
            }
            pot = paid < others ? Money.Zero : CashOf(bank);
            report.OwnerGot = pot;
            Give(bank, CashOf(bank));
        }

        private void SettleWindow(Bank bank, Money got)
        {
            if (bank.Emergency <= Money.Zero) return;
            Events.Add(new BankEvent(BankEventKind.WindowSettled, bank, "", got, bank.Emergency));
            bank.Emergency = Money.Zero;
        }

        private void End(Bank bank, GameDate today, BankFailure report)
        {
            Keep(report);
            Money share = report.OwnerGot * bank.OwnerPart;
            string lost = report.SaversLost > Money.Zero ? " Large depositors lose " + report.SaversLost.Said + "." : " No depositor loses money.";
            Declare(bank, report.End == BankEnd.Sold ? bank.Name + " has failed. " + report.Buyer + " takes over its branches and all deposits." : bank.Name + " has failed and is closed." + lost);
            if (bank.Owner != null) _ledger.Transfer(_world.Outside, bank.OwnerAccount, share);
            if (bank.OwnerPart < Fix.One)
            {
                _ledger.Transfer(_world.Outside, _world.CentralBank, report.OwnerGot - share);
                Events.Add(new BankEvent(BankEventKind.StakeSold, bank, "", report.OwnerGot - share));
            }
            Remember(bank, today, 3, bank.Name + " failed.");
            Fix size = Ratio(report.Deposits, _macro.AnnualGdp * _settings.Market);
            Upset(bank, report, report.End == BankEnd.Sold ? Fix.FromInt(4) : Fix.FromInt(8), size, report.End == BankEnd.Sold ? Fix.Ratio(15, 100) : Fix.Ratio(50, 100));
            Remove(bank, bank.Name + " has failed, because " + report.Why + ". " + (report.End == BankEnd.Sold ? report.Buyer + " takes it over." : "It is closed.") + (share > Money.Zero ? " You got " + share + "." : " Nothing was left for you."), share);
        }

        private void Keep(BankFailure report)
        {
            Failures.Add(report);
            if (Failures.Count > FailuresKept) Failures.RemoveAt(0);
        }

        /// <summary>A failure makes people look twice at every other bank. A large one also slows spending.</summary>
        private void Upset(Bank bank, BankFailure report, Fix weight, Fix size, Fix push)
        {
            Worry = Fix.Min(Fix.One, Worry + Fix.Clamp(size * weight, Fix.Ratio(5, 1000), Fix.Ratio(50, 100)));
            Fix part = Ratio(report.Assets, _macro.AnnualGdp);
            if (part > Fix.Ratio(2, 1000)) Events.Add(new BankEvent(BankEventKind.Shock, bank, "", default, default, -Fix.Min(Fix.Ratio(4, 100), part * push)));
        }

        private void Remove(Bank bank, string text, Money got)
        {
            _banks.Remove(bank);
            foreach (BankApplication item in Applications.FindAll(item => item.Bank == bank.Number)) Drop(item, bank.Name + " no longer exists, so your application has ended.");
            if (bank.Owner != null) Events.Add(new BankEvent(BankEventKind.Gone, bank, text, got, got - bank.Basis));
        }

        // ---- Rescue --------------------------------------------------------------------------------------------

        /// <summary>The Central Bank puts new money in for nine tenths of the bank. Its people run it until it is sound again.</summary>
        private bool Rescue(Bank bank, GameDate today, string why, string name)
        {
            if (bank.IsListed || bank.OwnerPart < Fix.One) return false;
            Money amount = Money.Max(MissingFor(bank, NeededBy(bank) + Fix.Ratio(2, 100)), ReservesNeeded(bank) * Fix.FromInt(2) - CashOf(bank));
            if (amount <= Money.Zero || !_world.Rescue(bank, amount)) return false;
            Money assets = AssetsOf(bank);
            Take(bank, amount);
            bank.Current.PaidIn += amount;
            bank.OwnerPart = Fix.Ratio(10, 100);
            bank.RescuedOn = today;
            bank.Trust = Fix.Max(bank.Trust, Fix.Ratio(70, 100));
            bank.Leaving = Fix.Zero;
            var report = new BankFailure { Bank = bank.Number, Name = name, Date = today, End = BankEnd.Rescued, Why = why, Assets = assets, Deposits = bank.Deposits, FromCentralBank = amount };
            Keep(report);
            bank.Note(today, "Rescue: the Central Bank put in " + amount.Said + " and got nine tenths of the bank.");
            Declare(bank, "The Central Bank rescues " + name + " with " + amount.Said + " and gets nine tenths of it. The old owner keeps a tenth.");
            if (bank.Stage != BankStage.Managed) Move(bank, BankStage.Managed, today);
            Upset(bank, report, Fix.FromInt(2), Ratio(bank.Deposits, _macro.AnnualGdp * _settings.Market), Fix.Ratio(5, 100));
            Warn(bank, "The Central Bank rescued " + name + ". You keep a tenth of it, and can buy back the rest once it is sound.");
            return true;
        }

        /// <summary>From three years after a rescue the Central Bank sells its part of a sound bank to new owners.</summary>
        private void SellStakes(GameDate today)
        {
            foreach (Bank bank in new List<Bank>(_banks))
            {
                if (bank.OwnerPart == Fix.One || bank.Stage != BankStage.Sound || today.DayNumber - bank.RescuedOn.DayNumber < 3 * 365) continue;
                Money value = ValueOf(bank), theirs = value * (Fix.One - bank.OwnerPart), mine = value - theirs;
                _ledger.Transfer(_world.Outside, _world.CentralBank, theirs);
                Events.Add(new BankEvent(BankEventKind.StakeSold, bank, "", theirs));
                Declare(bank, "The Central Bank sold its part of " + bank.Name + " for " + theirs.Said + ".");
                if (bank.Owner != null) LeaveOwner(bank, today, mine, "The Central Bank sold " + bank.Name + " to new owners. You got " + mine + " for your tenth.");
                bank.OwnerPart = Fix.One;
            }
        }
    }
}
