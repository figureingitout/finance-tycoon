using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Macro;

namespace Tycoon.Sim.Banks
{
    /// <summary>What the Central Bank asks of every bank. Its rule moves the buffer with the economy unless someone sets it by hand.</summary>
    public sealed class BankRules
    {
        /// <summary>The lowest capital, as a part of risk-weighted assets, and what must come on top of it.</summary>
        public Fix Lowest { get; internal set; }
        public Fix Buffer { get; internal set; }

        /// <summary>The part of deposits that must be there in cash.</summary>
        public Fix Reserves { get; internal set; }

        /// <summary>Deposits of one person are safe up to this.</summary>
        public Money InsuredLimit { get; internal set; }
        public bool Automatic { get; internal set; } = true;

        internal void Sync(StateSync s)
        {
            Lowest = s.Value("lowest", Lowest);
            Buffer = s.Value("buffer", Buffer);
            Reserves = s.Value("reserves", Reserves);
            InsuredLimit = s.Value("insured_limit", InsuredLimit);
            Automatic = s.Value("automatic", Automatic);
        }
    }

    /// <summary>What the bank engine needs from the world around it.</summary>
    public sealed class BankWorld
    {
        public AccountId Outside, Government, CentralBank;
        public Func<Fix> ProfitTax = () => Fix.Zero;
        public Func<string, ActorId> Register = _ => default;

        /// <summary>Makes new money for a loan at the emergency window. False if the Central Bank refuses this bank.</summary>
        public Func<Bank, Money, bool> Window = (bank, amount) => false;

        /// <summary>Makes new money for a rescue, for which the Central Bank gets shares.</summary>
        public Func<Bank, Money, bool> Rescue = (bank, amount) => false;
        public Func<string, bool> IsNameTaken = _ => false;
    }

    /// <summary>
    /// All banks. Depositors and borrowers are groups, not single people, and their side of each payment is the account of
    /// everyone else. So the ledger always adds up, and a bank's capital is always what its books say.
    /// </summary>
    public sealed partial class BankEngine
    {
        private static readonly Fix Twelfth = Fix.Ratio(1, 12), Half = Fix.Ratio(1, 2), BankWeight = Fix.Ratio(20, 100);

        /// <summary>Everything a bank owns counts for at least this much when capital is measured.</summary>
        public static readonly Fix LeastWeight = Fix.Ratio(40, 100);
        private static readonly Fix NoRisk = Fix.FromInt(10);

        private readonly BanksSettings _settings;
        private readonly Rng _rng;
        private readonly MacroEngine _macro;
        private readonly LedgerBook _ledger;
        private readonly BankWorld _world;
        private readonly List<Bank> _banks = new List<Bank>();
        private readonly List<BankToBank> _between = new List<BankToBank>();
        private int _lastNumber, _lastApplication;

        public BankEngine(BanksSettings settings, Rng rng, MacroEngine macro, LedgerBook ledger, BankWorld world)
        {
            _settings = settings;
            _rng = rng;
            _macro = macro;
            _ledger = ledger;
            _world = world;
            Rules.Lowest = settings.LowestCapital;
            Rules.Buffer = settings.Buffer;
            Rules.Reserves = settings.Reserves;
            Rules.InsuredLimit = settings.InsuredLimit;
        }

        /// <summary>After loading, the Central Bank's account may be another one.</summary>
        public void UseCentralBank(AccountId account) => _world.CentralBank = account;

        public BanksSettings Settings => _settings;
        public BankRules Rules { get; } = new BankRules();
        public IReadOnlyList<Bank> Banks => _banks;
        public IReadOnlyList<BankToBank> Overnight => _between;
        public List<OwnerLoan> OwnerLoans { get; } = new List<OwnerLoan>();
        public List<BankApplication> Applications { get; } = new List<BankApplication>();

        /// <summary>Banks that could not go on, oldest first.</summary>
        public List<BankFailure> Failures { get; } = new List<BankFailure>();
        public List<OwnerMark> Marks { get; } = new List<OwnerMark>();

        /// <summary>What happened since the world last looked. Never saved, because the world empties it at once.</summary>
        public List<BankEvent> Events { get; } = new List<BankEvent>();

        /// <summary>From 0 to 1: how much people worry about banks in general.</summary>
        public Fix Worry { get; private set; }

        /// <summary>Something outside the banks makes people look twice at all of them.</summary>
        public void Frighten(Fix worry) => Worry = Fix.Clamp(worry, Worry, Fix.One);

        /// <summary>Premiums that banks paid for deposit insurance, less what it paid out.</summary>
        public Money InsuranceFund { get; private set; }

        public Bank? Find(int number)
        {
            foreach (Bank bank in _banks) if (bank.Number == number) return bank;
            return null;
        }

        // ---- What a bank owns, owes and needs -----------------------------------------------------------------

        public Money CashOf(Bank bank) => _ledger.Get(bank.Account).Balance;

        public Money LentToBanks(Bank bank)
        {
            Money total = Money.Zero;
            foreach (BankToBank loan in _between) if (loan.Lender == bank.Number) total += loan.Amount;
            return total;
        }

        public Money OwedToBanks(Bank bank)
        {
            Money total = Money.Zero;
            foreach (BankToBank loan in _between) if (loan.Borrower == bank.Number) total += loan.Amount;
            return total;
        }

        public Money AssetsOf(Bank bank) => CashOf(bank) + bank.Lent + bank.OwnerLoans + bank.Bonds + bank.Property + LentToBanks(bank);
        public Money DebtsOf(Bank bank) => bank.Deposits + OwedToBanks(bank) + bank.Emergency;

        /// <summary>What would be left for the owner by the books.</summary>
        public Money CapitalOf(Bank bank) => AssetsOf(bank) - DebtsOf(bank);

        /// <summary>What a person owes to banks they own.</summary>
        public Money OwedToOwn(ActorId person)
        {
            Money total = Money.Zero;
            foreach (OwnerLoan loan in OwnerLoans) if (loan.Person == person) total += loan.Left;
            return total;
        }

        /// <summary>Capital that does not count, because the owner put it in while owing an own bank.</summary>
        public Money NotCounted(Bank bank) => bank.Owner is ActorId owner ? Money.Min(bank.PaidWhileOwing, OwedToOwn(owner)) : Money.Zero;
        public Money CountedCapital(Bank bank) => CapitalOf(bank) - NotCounted(bank);

        /// <summary>Assets, each counted by how risky it is.</summary>
        public Money RiskAssets(Bank bank) => Money.Max(Weighted(bank), AssetsOf(bank) * LeastWeight);

        /// <summary>The same without the floor under a bank that holds mostly safe things.</summary>
        private Money Weighted(Bank bank)
        {
            Money total = bank.OwnerLoans * _settings.OwnerWeight + bank.Property + LentToBanks(bank) * BankWeight;
            foreach (LoanTerms terms in _settings.Loans) total += bank.Of(terms.Kind).Balance * terms.Weight;
            return total;
        }

        /// <summary>A part of a whole, from -10 to 10. Without a whole it is 10.</summary>
        private static Fix Ratio(Money part, Money whole)
        {
            if (whole <= Money.Zero || part.Cents / whole.Cents >= 10) return NoRisk;
            return part.Cents / whole.Cents <= -10 ? -NoRisk : Fix.Ratio(part.Cents, whole.Cents);
        }

        /// <summary>Capital against risk-weighted assets. The number that the Central Bank looks at.</summary>
        public Fix RatioOf(Bank bank) => Ratio(CountedCapital(bank), RiskAssets(bank));
        public Fix NeededBy(Bank bank) => Rules.Lowest + Rules.Buffer + bank.ExtraBuffer;

        /// <summary>What must be there before the ratio is at the given level.</summary>
        public Money MissingFor(Bank bank, Fix ratio) => Money.Max(Money.Zero, RiskAssets(bank) * ratio - CountedCapital(bank));

        /// <summary>The rate on a government bond that runs this long.</summary>
        public Fix BondYield(Fix years)
        {
            Fix two = Fix.FromInt(2);
            return years <= two ? _macro.BaseRate + (_macro.Yield2Year - _macro.BaseRate) * years * Half : _macro.Yield2Year + (_macro.Yield10Year - _macro.Yield2Year) * (Fix.Min(years, Fix.FromInt(10)) - two) * Fix.Ratio(1, 8);
        }

        /// <summary>What one dollar of a bank's bonds would bring today. Below one when rates went up since they were bought.</summary>
        public Fix BondPrice(Bank bank) => PriceAt(bank, Fix.Zero);
        private Fix PriceAt(Bank bank, Fix rise) => Fix.Clamp(Fix.One - (BondYield(bank.BondYears) + rise - bank.BondRate) * bank.BondYears * Fix.Ratio(85, 100), Fix.Ratio(4, 10), Fix.Ratio(14, 10));

        /// <summary>What the bonds are worth above what the books say. Below zero after rates went up.</summary>
        public Money BondGain(Bank bank) => bank.Bonds * (BondPrice(bank) - Fix.One);

        /// <summary>What a rise of all rates would do: to the bonds at once, and to a year's interest.</summary>
        public (Money bonds, Money interest) IfRatesRise(Bank bank, Fix rise)
        {
            Money interest = CashIn(bank, rise) - (bank.Deposits * (rise * _settings.DepositShare) + (OwedToBanks(bank) + bank.Emergency) * rise);
            return (bank.Bonds * (PriceAt(bank, rise) - BondPrice(bank)), interest);
        }

        private Money CashIn(Bank bank, Fix rise)
        {
            Money total = LentToBanks(bank) * rise;
            foreach (LoanTerms terms in _settings.Loans) if (!terms.IsFixed) total += bank.Of(terms.Kind).Balance * rise;
            return total;
        }

        public Money ReservesNeeded(Bank bank) => bank.Deposits * Rules.Reserves;

        /// <summary>Cash and bonds at today's price: what could be paid out within days.</summary>
        public Money Liquid(Bank bank) => CashOf(bank) + bank.Bonds * BondPrice(bank);

        public Fix MarketDepositRate => _macro.BaseRate * _settings.DepositShare;
        public Fix DepositRateOf(Bank bank) => Fix.Max(Fix.Zero, MarketDepositRate + PlanOf(bank).DepositExtra);

        /// <summary>What a new loan of a kind costs a borrower, for this plan.</summary>
        public Fix NewRate(BankPlan plan, LoanKind kind)
        {
            LoanTerms terms = _settings.Of(kind);
            return Fix.Max(Fix.Ratio(1, 1000), (terms.IsLong ? _macro.Yield10Year : _macro.BaseRate) + Mixed(terms.Spreads, plan.LowestBand) + plan.ExtraOf(kind));
        }

        /// <summary>What such loans lose in a normal year. Someone who must pay far more than elsewhere usually has a reason to accept it.</summary>
        public Fix NewLoss(BankPlan plan, LoanKind kind) => Mixed(_settings.Of(kind).Losses, plan.LowestBand) * (Fix.One + Fix.Max(Fix.Zero, plan.ExtraOf(kind)) * Fix.FromInt(12));

        /// <summary>How many people belong to each band, in parts of 100.</summary>
        private static readonly int[] People = { 12, 18, 25, 25, 20 };

        private static Fix Mixed(List<Fix> bands, int lowest)
        {
            Fix total = Fix.Zero;
            int people = 0;
            for (int i = lowest - 1; i < People.Length; i++)
            {
                total += bands[i] * Fix.FromInt(People[i]);
                people += People[i];
            }
            return total / Fix.FromInt(people);
        }

        /// <summary>How much faster loans of a kind go bad now than in a normal year.</summary>
        public Fix Cycle(LoanKind kind) => CycleAt(kind, _macro.Unemployment);
        private Fix CycleAt(LoanKind kind, Fix unemployment) =>
            Fix.Clamp(Fix.One + (unemployment - _macro.NaturalUnemployment) * Fix.FromInt(_settings.Of(kind).Cyclicality), Fix.Ratio(6, 10), Fix.FromInt(10));

        /// <summary>The economy's size against the era's first year, in money of the day. Deposits, pay and rents grow with it.</summary>
        private Fix Scale => _macro.Size;

        /// <summary>What people near the branches would keep in a bank that everybody knows and trusts.</summary>
        public Money ReachOf(BankSize size) => size.BranchDeposits * Scale;
        public Money Reach(Bank bank) => bank.Size.BranchDeposits * Scale * Fix.FromInt(bank.Branches);

        /// <summary>All deposits where the bank has its branches.</summary>
        public Money MarketOf(Bank bank)
        {
            Money all = _macro.AnnualGdp * _settings.Market;
            return bank.Region < 0 ? all : all * _settings.RegionShares[bank.Region];
        }

        /// <summary>What the owner's plan is, or the Central Bank's while its people run the bank.</summary>
        public BankPlan PlanOf(Bank bank)
        {
            if (bank.Stage != BankStage.Managed) return bank.Plan;
            BankPlan plan = BankPlan.Usual;
            plan.Lend = Half;
            plan.LowestBand = 4;
            plan.Cash = Fix.Ratio(15, 100);
            plan.BondYears = 2;
            plan.DepositExtra = Fix.Ratio(3, 1000);
            plan.Payout = Fix.Zero;
            plan.Controls = Fix.Ratio(13, 10);
            return plan;
        }

        // ---- Money ---------------------------------------------------------------------------------------------

        private void Take(Bank bank, Money amount) => _ledger.Transfer(_world.Outside, bank.Account, amount);
        private void Give(Bank bank, Money amount) => _ledger.Transfer(bank.Account, _world.Outside, amount);

        private void Tell(Bank bank, string text, Money amount = default) => Events.Add(new BankEvent(BankEventKind.Told, bank, text, amount));
        private void Warn(Bank bank, string text, Money amount = default) => Events.Add(new BankEvent(BankEventKind.Warned, bank, text, amount));
        private void Announce(Bank bank, string text) => Events.Add(new BankEvent(BankEventKind.News, bank, text));

        /// <summary>News that comes from the Central Bank itself.</summary>
        private void Declare(Bank? bank, string text) => Events.Add(new BankEvent(BankEventKind.News, bank, text, default, default, Fix.One));

        private static string Percent(Fix rate) => (rate * Fix.FromInt(100)).RoundTo(Fix.Ratio(1, 10)) + "%";

        // ---- Time ----------------------------------------------------------------------------------------------

        public void StepDay(GameDate today)
        {
            Worry *= Fix.Ratio(985, 1000);
            var all = new List<Bank>(_banks);
            foreach (Bank bank in all)
            {
                if (!_banks.Contains(bank)) continue; // Another bank's failure took it along.
                StepDeposits(bank, today);
                if (_banks.Contains(bank)) StepCash(bank, today);
            }
            if (today.Day == 1)
            {
                foreach (Bank bank in all) if (_banks.Contains(bank)) StepMonth(bank, today);
                if (today.Month % 3 == 1) foreach (Bank bank in all) if (_banks.Contains(bank)) CloseQuarter(bank, today);
                SetBuffer(today);
            }
            foreach (Bank bank in all)
            {
                if (!_banks.Contains(bank)) continue;
                if (today >= bank.NextExam) Examine(bank, today);
                Supervise(bank, today);
            }
            if (today.Day == 1) OpenNew(today);
            StepApplications(today);
            StepSales(today);
            Marks.RemoveAll(mark => today.DayNumber - mark.Date.DayNumber > YearsRemembered * 365);
        }

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            s.Group("rules", Rules.Sync);
            _lastNumber = s.Value("last_number", _lastNumber);
            _lastApplication = s.Value("last_application", _lastApplication);
            Worry = s.Value("worry", Worry);
            InsuranceFund = s.Value("insurance_fund", InsuranceFund);
            s.List("banks", _banks, (x, bank) =>
            {
                string size = x.Value("size", bank == null ? "" : bank.Size.Id);
                bank ??= new Bank();
                bank.Size = _settings.FindSize(size) ?? throw new ArgumentException("This save has a bank of the size \"" + size + "\", which this version of the game does not have.");
                bank.Sync(x);
                return bank;
            });
            s.List("between", _between, BankToBank.Sync);
            s.List("owner_loans", OwnerLoans, OwnerLoan.Sync);
            s.List("applications", Applications, BankApplication.Sync);
            s.List("failures", Failures, BankFailure.Sync);
            s.List("marks", Marks, OwnerMark.Sync);
        }
    }
}
