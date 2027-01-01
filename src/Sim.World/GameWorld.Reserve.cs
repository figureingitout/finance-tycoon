using System;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// The Central Bank's daily work: the bonds it holds, the loans it gives and what comes back. At any moment the money
    /// it has made is the same as its bonds, its loans, what it paid for shares and its losses together.
    /// </summary>
    public sealed partial class GameWorld
    {
        private const int ReserveHour = 6;

        /// <summary>The bonds it holds in normal times, as a part of yearly output, and the most it adds in a crisis.</summary>
        private static readonly Fix UsualBonds = Fix.Ratio(20, 100), MostExtraBonds = Fix.Ratio(30, 100);
        private static readonly Fix BoughtEachMonth = Fix.Ratio(1, 100), GivenBackEachMonth = Fix.Ratio(3, 1000);
        private static readonly Fix NearZero = Fix.Ratio(25, 10_000), SafeRate = Fix.Ratio(1, 100), CrisisRate = Fix.Ratio(-5, 1000);
        private static readonly Fix ReserveShareOfLot = Fix.Ratio(50, 100), ReserveShareOfLand = Fix.Ratio(30, 100);
        private static readonly Fix ReserveLotSpread = Fix.Ratio(3, 100);
        private const int DaysBeforeSelling = 365;

        /// <summary>How long people have to pay back a loan on a lot.</summary>
        public const int ReserveYears = 5;
        private static readonly Fix SaleShare = Fix.Ratio(97, 100);

        public Reserve Reserve { get; private set; } = new Reserve();

        /// <summary>The person who runs the game. Never a player: this account has no money and cannot trade.</summary>
        public ActorId GameOwner { get; private set; }

        private void OpenReserve()
        {
            Reserve = new Reserve { Cash = _ledger.Open(CentralBank, AccountKind.Cash) };
            GameOwner = _actors.Add("Game owner", Role.Owner);
            _ledger.Transfer(MoneyIssuer, OutsideAccount, _macro.AnnualGdp * UsualBonds);
            Reserve.Bonds = -_ledger.Get(MoneyIssuer).Balance;
        }

        private void SyncReserve(StateSync s)
        {
            if (!s.Value("open", true))
            {
                // A game saved before the Central Bank kept books. It buys its bonds now.
                OpenReserve();
                return;
            }
            GameOwner = new ActorId(s.Value("owner", GameOwner.Value));
            Reserve.Sync(s);
            if (_moved > 0 && Reserve.Trader >= 0) Reserve.Trader += _moved;
            _moved = 0;
            if (HasMarket) Exchange.Keeper = Reserve.Trader;
        }

        /// <summary>All money the Central Bank has made and not taken back.</summary>
        public Money MoneySupply => -_ledger.Get(MoneyIssuer).Balance;

        /// <summary>Its bonds beyond the usual, as a part of yearly output.</summary>
        public Fix ExtraBonds => Fix.Max(Fix.Zero, Fix.Ratio(Reserve.Bonds.Cents / 100, _macro.AnnualGdp.Cents / 100) - UsualBonds - Fix.Ratio(5, 1000));

        private void StepReserve()
        {
            if (Hour == GameClock.MarketCloseHour + 1 && !Today.IsWeekend && Reserve.Stakes.Count > 0)
            {
                SellStakes();
                AnnounceCompanies();
            }
            if (Hour != ReserveHour) return;
            CollectLoans();
            if (Today.Day != 1) return;
            EarnInterest();
            if (Reserve.Automatic) SetGoal();
            MoveBonds();
            if (Reserve.Automatic && Today.Month % 3 == 1) LendInHardTimes();
            if (Today.Month % 3 == 1) PayGovernment();
        }

        // ---- Bonds -----------------------------------------------------------------------------------------

        /// <summary>When the rate cannot go lower and the economy needs more, it buys bonds. When rates are up again it lets them run off.</summary>
        private void SetGoal()
        {
            if (Reserve.Goal > Fix.Zero)
            {
                if (_macro.BaseRate <= SafeRate) return;
                Reserve.Goal = Fix.Zero;
                Reserve.Say(Today, "The Central Bank stops buying bonds. The extra ones it holds are paid back over the next years.");
                return;
            }
            if (_macro.BaseRate > NearZero || _macro.WantedRate >= CrisisRate) return;
            Reserve.Goal = Fix.Clamp((-_macro.WantedRate * Fix.FromInt(5)).RoundTo(Fix.Ratio(1, 100)), Fix.Ratio(5, 100), MostExtraBonds);
            Reserve.Say(Today, "The base rate cannot go much lower, so the Central Bank buys bonds with new money, up to " + Percent(Reserve.Goal) + " of a year's output.");
        }

        private void MoveBonds()
        {
            Money year = _macro.AnnualGdp, wanted = year * (UsualBonds + Reserve.Goal), gap = wanted - Reserve.Bonds;
            if (gap > Money.Zero)
            {
                gap = Money.Min(gap, year * BoughtEachMonth);
                _ledger.Transfer(MoneyIssuer, OutsideAccount, gap);
            }
            else
            {
                gap = Money.Max(gap, -(year * GivenBackEachMonth));
                _ledger.Transfer(OutsideAccount, MoneyIssuer, -gap);
            }
            Reserve.Bonds += gap;
            _macro.SetExtraBonds(ExtraBonds, Reserve.Goal);
        }

        private void EarnInterest()
        {
            Money earned = Reserve.Bonds * (_macro.Yield10Year * Fix.Ratio(1, 12));
            foreach (ReserveLoan loan in Reserve.Loans) earned += loan.Left * (loan.Rate * Fix.Ratio(1, 12));
            _ledger.Transfer(OutsideAccount, Reserve.Cash, earned);
        }

        /// <summary>Profit first makes good what was lost. The rest belongs to the government.</summary>
        private void PayGovernment()
        {
            Money cash = _ledger.Get(Reserve.Cash).Balance, back = Money.Min(cash, Reserve.Losses);
            _ledger.Transfer(Reserve.Cash, MoneyIssuer, back);
            Reserve.Losses -= back;
            if (_ledger.Transfer(Reserve.Cash, GovernmentCash, cash - back) == TransferOutcome.Done) Reserve.PaidToGovernment += cash - back;
        }

        // ---- Loans -----------------------------------------------------------------------------------------

        /// <summary>Writes down a loan. The caller has moved the money.</summary>
        private void AddLoan(BorrowerKind kind, long borrower, string name, Money amount, Fix rate, int months, bool rescue, int account = 0, int lot = -1)
        {
            // A company or business has one loan that grows. Each loan on a lot stands by itself.
            ReserveLoan? open = account != 0 ? null : LoanOf(kind, borrower);
            if (open == null)
            {
                Reserve.Loans.Add(new ReserveLoan { Number = ++Reserve.LastLoan, Kind = kind, Borrower = borrower, Name = name, Began = Today, Lent = amount, Left = amount, Rate = rate, Months = months, Account = account, Lot = lot, IsRescue = rescue });
                return;
            }
            open.Lent += amount;
            open.Left += amount;
            open.Rate = rate;
            open.Months = months;
            open.IsRescue |= rescue;
        }

        /// <summary>What a company or business still owes the Central Bank, or null.</summary>
        public ReserveLoan? LoanOf(BorrowerKind kind, long borrower) => Reserve.Loans.Find(loan => loan.Kind == kind && loan.Borrower == borrower);

        private Money LeftOf(ReserveLoan loan)
        {
            switch (loan.Kind)
            {
                case BorrowerKind.Company: return Companies.At((int)loan.Borrower)?.Emergency ?? Money.Zero;
                case BorrowerKind.Firm: return _firms?.Find((int)loan.Borrower)?.Emergency ?? Money.Zero;
                case BorrowerKind.Bank: return _banks?.Find((int)loan.Borrower)?.Emergency ?? Money.Zero;
                default: return LifeEngine.OwedOn(_life.PersonOf(new ActorId(loan.Borrower)), loan.Account);
            }
        }

        /// <summary>Money that borrowers paid back since yesterday stops existing.</summary>
        private void CollectLoans()
        {
            for (int i = Reserve.Loans.Count - 1; i >= 0; i--)
            {
                ReserveLoan loan = Reserve.Loans[i];
                Money left = LeftOf(loan);
                if (left >= loan.Left) continue;
                _ledger.Transfer(OutsideAccount, MoneyIssuer, loan.Left - left);
                loan.Left = left;
                if (left > Money.Zero) continue;
                Reserve.Loans.RemoveAt(i);
                Company? company = loan.Kind == BorrowerKind.Company ? Companies.At((int)loan.Borrower) : null;
                if (company != null && company.State == CompanyState.Listed) _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.RescueRepaid, Fix.Ratio(1, 10)));
            }
        }

        /// <summary>A borrower is gone. The Central Bank gets this much, and the rest is its loss.</summary>
        private void SettleWithReserve(BorrowerKind kind, long borrower, AccountId from, Money got)
        {
            ReserveLoan? loan = LoanOf(kind, borrower);
            if (loan == null) return;
            got = Money.Min(got, loan.Left);
            _ledger.Transfer(from, MoneyIssuer, got);
            Reserve.Losses += loan.Left - got;
            Reserve.Loans.Remove(loan);
        }

        /// <summary>In a recession it lends to large companies that ordinary lenders no longer trust, while their business still earns money.</summary>
        private void LendInHardTimes()
        {
            if (!HasMarket || !_macro.InRecession) return;
            foreach (Company company in Companies.Companies)
            {
                if (company.Rating != CreditRating.CCC || company.Emergency > Money.Zero || WhyNoLoan(company).Length > 0 || !IsImportant(company)) continue;
                Lend(company, company.Debt * Fix.Ratio(20, 100), CompanyLoanRate);
            }
        }

        /// <summary>Why the Central Bank would not lend to a listed company, or nothing if it would.</summary>
        public string WhyNoLoan(Company company)
        {
            if (company.State != CompanyState.Listed || company.InCourt) return "Its future is being settled.";
            if (Reserve.Refuses(BorrowerKind.Company, company.Listing)) return "The Central Bank does not lend to it.";
            if (company.Debt <= Money.Zero) return "It has no debt to replace.";
            return CompanyEngine.EarnsBeforeWear(company) <= Money.Zero ? "Its business loses money even before interest." : "";
        }

        public Fix CompanyLoanRate => _macro.BaseRate + Fix.Ratio(35, 1000);

        /// <summary>A loan for three years that pays off dearer debt. There are no dividends or buybacks until it is repaid.</summary>
        private void Lend(Company company, Money amount, Fix rate)
        {
            _ledger.Transfer(MoneyIssuer, OutsideAccount, amount);
            Companies.Refinance(company, amount, rate);
            AddLoan(BorrowerKind.Company, company.Listing, company.Settings.Name, amount, rate, 36, false);
            string text = "The Central Bank lends " + company.Settings.Name + " " + amount.Said + " at " + Percent(rate) + " for three years. It pays no dividends until the loan is repaid";
            Reserve.Say(Today, text + ".");
            _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.Decision, Fix.Zero, text));
        }

        // ---- Loans to people and private businesses ---------------------------------------------------------

        private const string ReserveSaysNo = "The Central Bank does not lend to you.";

        /// <summary>What the Central Bank would lend a private business that ordinary lenders turn away.</summary>
        public CreditOffer ReserveOfferFor(Firm firm)
        {
            FirmLoanOffer offer = Firms.EmergencyOffer(firm);
            if (Reserve.Refuses(BorrowerKind.Firm, firm.Number) || (firm.Owner is ActorId owner && Reserve.Refuses(BorrowerKind.Person, owner.Value))) return new CreditOffer(ReserveSaysNo, Money.Zero, offer.Rate);
            if (firm.IsAbroad) return new CreditOffer("The Central Bank only lends to businesses at home.", Money.Zero, offer.Rate);
            Money others = Firms.LoanFor(firm, false).Most;
            if (offer.Most > Money.Zero && others * Fix.FromInt(4) >= offer.Most) return new CreditOffer("Ordinary lenders would still give " + others + ". The Central Bank only steps in when they do not.", Money.Zero, offer.Rate);
            return offer.Most > Money.Zero ? new CreditOffer("", offer.Most, offer.Rate)
                : new CreditOffer(firm.Emergency > Money.Zero ? "It already owes the Central Bank as much as it could get." : "It owes more than it is worth, or has too little that could stand behind a loan.", Money.Zero, offer.Rate);
        }

        private FirmOutcome BorrowFromReserve(Firm firm, Money amount, out string message)
        {
            CreditOffer offer = ReserveOfferFor(firm);
            if (!offer.Approved)
            {
                message = offer.Refusal;
                return FirmOutcome.NotAvailable;
            }
            if (amount <= Money.Zero || amount > offer.Most)
            {
                message = "The Central Bank would lend " + firm.Name + " up to " + offer.Most + ".";
                return FirmOutcome.OutOfRange;
            }
            message = Lend(firm, amount, offer.Rate);
            return FirmOutcome.Done;
        }

        private string Lend(Firm firm, Money amount, Fix rate)
        {
            _ledger.Transfer(MoneyIssuer, OutsideAccount, amount);
            Firms.TakeEmergencyLoan(firm, amount, rate, Today);
            AddLoan(BorrowerKind.Firm, firm.Number, firm.Name, amount, rate, FirmEngine.EmergencyMonths, false);
            return "The Central Bank lent " + firm.Name + " " + amount + " at " + Percent(rate) + ". It pays back " + firm.EmergencyPayment + " a month. Until it is repaid you cannot take money out.";
        }

        /// <summary>What the Central Bank would lend on a lot that ordinary banks do not lend enough on.</summary>
        public CreditOffer ReserveOfferFor(Person person, Holding holding)
        {
            Fix rate = _macro.BaseRate + ReserveLotSpread + _life.LoanSpreadOf(person, Today);
            if (Reserve.Refuses(BorrowerKind.Person, person.Actor.Value)) return new CreditOffer(ReserveSaysNo, Money.Zero, rate);
            if (person.Credit.Filing) return new CreditOffer("Your bankruptcy is being settled.", Money.Zero, rate);
            if (holding.Loan != 0) return new CreditOffer("There is already a loan on this lot.", Money.Zero, rate);
            if (Estate.AuctionOf(holding.Lot) != null || JobOn(holding.Lot) != null) return new CreditOffer("Not while the lot is being built on or auctioned.", Money.Zero, rate);
            Money most = MostOnLot(holding);
            if (most <= Money.Zero) return new CreditOffer("The lot is worth too little.", Money.Zero, rate);
            CreditOffer bank = MortgageFor(person, holding, Estate.ValueOf(holding), Estate.Map.Mortgages.Years[0], holding.IsHome);
            return bank.Approved && bank.Most >= most ? new CreditOffer("Ordinary banks would lend you at least as much. The Central Bank only steps in when they do not.", Money.Zero, rate) : new CreditOffer("", most, rate);
        }

        /// <summary>The most it lends on a lot, whoever owns it.</summary>
        public Money MostOnLot(Holding holding) =>
            Money.FromCents((Estate.ValueOf(holding) * (Estate.KindOf(holding) == null ? ReserveShareOfLand : ReserveShareOfLot)).Cents / 100_000 * 100_000);

        private LifeOutcome BorrowFromReserve(Person person, Holding holding, Money amount, string address, out string message)
        {
            CreditOffer offer = ReserveOfferFor(person, holding);
            if (!offer.Approved) return No(offer.Refusal, out message);
            if (amount <= Money.Zero || amount > offer.Most)
            {
                message = "The Central Bank would lend up to " + offer.Most + " on this lot.";
                return LifeOutcome.OutOfRange;
            }
            message = Lend(person, holding, amount, offer.Rate, address);
            return LifeOutcome.Done;
        }

        private string Lend(Person person, Holding holding, Money amount, Fix rate, string address)
        {
            _ledger.Transfer(MoneyIssuer, OutsideAccount, amount);
            holding.Loan = _life.OpenMortgage(person, "Central Bank loan on " + address, amount, rate, ReserveYears, false, Today);
            AddLoan(BorrowerKind.Person, person.Actor.Value, _actors.NameOf(person.Actor), amount, rate, ReserveYears * 12, false, holding.Loan, holding.Lot);
            return "The Central Bank lent you " + amount + " on " + address + " at " + Percent(rate) + ", paid back over " + ReserveYears + " years. If you miss payments for long, the lot is sold.";
        }

        // ---- Shares from rescues ---------------------------------------------------------------------------

        private void GiveToReserve(Company company, long shares, Money cost)
        {
            if (Reserve.Trader < 0) Reserve.Trader = Exchange.Keeper = Exchange.AddTrader(CentralBank, Reserve.Cash, false);
            Exchange.Issue(company.Listing, Reserve.Trader, shares);
            Reserve.Stakes.Add(new ReserveStake { Listing = company.Listing, Cost = cost, Since = Today, NextSale = Today.AddDays(DaysBeforeSelling).NextWorkday() });
        }

        /// <summary>The part of a company that the Central Bank owns.</summary>
        public Fix ReservePartOf(Company company) =>
            Reserve.Trader < 0 || company.Shares == 0 ? Fix.Zero : Fix.Ratio(Exchange.Traders[Reserve.Trader].SharesOf(company.Listing), company.Shares);

        /// <summary>
        /// From a year after a rescue, once the loan is repaid and the company stands on its own, a fifth of the shares is
        /// sold to investors every quarter, a little below the price of the day.
        /// </summary>
        private void SellStakes()
        {
            for (int i = Reserve.Stakes.Count - 1; i >= 0; i--)
            {
                ReserveStake stake = Reserve.Stakes[i];
                if (stake.Bank != 0) continue; // The banks decide when a part of one can be sold.
                Company? company = Companies.At(stake.Listing);
                long held = Exchange.Traders[Reserve.Trader].SharesOf(stake.Listing);
                if (held > 0 && company != null)
                {
                    if (Today < stake.NextSale || company.State != CompanyState.Listed || company.PaysNothingOut || company.Rating > CreditRating.BB || OfferFor(company.Listing) != null) continue;
                    long part = held <= company.Shares / 50 ? held : WideMath.MulDiv(held, 1, 5) + 1;
                    Money raised = Markets.Exchange.Cost(Exchange.Listings[stake.Listing].Last, part) * SaleShare;
                    Exchange.TakeBack(stake.Listing, Reserve.Trader, part);
                    _crowd!.HandOut(stake.Listing, part);
                    _ledger.Transfer(OutsideAccount, Reserve.Cash, raised);
                    WriteOff(stake, Money.FromCents(WideMath.MulDiv(stake.Cost.Cents, part, held)));
                    stake.NextSale = Today.AddDays(91).NextWorkday();
                    string text = part == held ? "The Central Bank sold its last shares of " + company.Settings.Name + " for " + raised.Said : "The Central Bank sold a fifth of its shares of " + company.Settings.Name + " for " + raised.Said + " and still owns " + Percent(ReservePartOf(company).RoundTo(Fix.Ratio(1, 1000)));
                    Reserve.Say(Today, text + ".");
                    _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.Decision, Fix.Zero, text));
                    if (part < held) continue;
                }
                WriteOff(stake, stake.Cost);
                Reserve.Stakes.RemoveAt(i);
            }
        }

        /// <summary>Shares are gone that cost this much. What they brought is in the bank's own account.</summary>
        private void WriteOff(ReserveStake stake, Money cost)
        {
            Money paid = Money.Min(cost, _ledger.Get(Reserve.Cash).Balance);
            _ledger.Transfer(Reserve.Cash, MoneyIssuer, paid);
            stake.Cost -= cost;
            Reserve.Losses += cost - paid;
        }
    }
}
