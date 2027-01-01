using System;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Life;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// Listed companies that cannot pay. Each goes one of three ways: the Central Bank rescues it, a court cuts its debt
    /// and lenders become its owners, or it is closed and sold. In every case the money goes round in the same order:
    /// the court, the workers, the Central Bank, lenders with property behind their loans, suppliers and other lenders
    /// side by side, and the shareholders last.
    /// </summary>
    public sealed partial class GameWorld
    {
        private const int DaysInCourt = 30, DaysToRescue = 14, YearsBetweenRescues = 10, DaysOwedToFirms = 20;

        /// <summary>Only a company that sells more than this part of the economy's yearly output is large enough to rescue.</summary>
        private static readonly Fix ImportantFrom = Fix.Ratio(1, 1000);
        private static readonly Fix CourtTakes = Fix.Ratio(4, 100), SecuredPart = Fix.Ratio(1, 2);
        private static readonly Fix KeptInCourt = Fix.Ratio(8, 100), KeptInRescue = Fix.Ratio(20, 100);
        private static readonly Fix MostOfPriceInCourt = Fix.Ratio(25, 100), MostOfPriceInRescue = Fix.Ratio(35, 100);
        private static readonly Fix JobsLostInCourt = Fix.Ratio(10, 100);

        /// <summary>Lenders with nothing behind their loans get between these parts of their money when a company goes on.</summary>
        private static readonly Fix LeastForBonds = Fix.Ratio(20, 100), MostForBonds = Fix.Ratio(60, 100);

        /// <summary>The case that is open for a company, or its last one, or null.</summary>
        public CourtCase? CaseOf(int listing)
        {
            for (int i = Reserve.Cases.Count - 1; i >= 0; i--)
            {
                if (Reserve.Cases[i].Listing == listing) return Reserve.Cases[i];
            }
            return null;
        }

        public bool IsImportant(Company company) => company.YearRevenue() > _macro.AnnualGdp * ImportantFrom;

        /// <summary>Why the Central Bank would not rescue a company, or nothing if it could.</summary>
        public string NoRescueBecause(Company company)
        {
            if (Reserve.Refuses(BorrowerKind.Company, company.Listing)) return "The Central Bank does not lend to it.";
            if (company.LastRescue.DayNumber != 0 && Today.DayNumber - company.LastRescue.DayNumber < YearsBetweenRescues * 365) return "It was rescued less than ten years ago.";
            if (!IsImportant(company)) return "It is too small for its end to hurt the economy.";
            if (CompanyEngine.EarnsBeforeWear(company) <= Money.Zero) return "Its business loses money even before interest.";
            return "";
        }

        /// <summary>Decides which way a company goes that cannot pay its lenders.</summary>
        private void CannotPay(Company company)
        {
            if (NoRescueBecause(company).Length == 0)
            {
                // The worse the times, the less the economy can bear another failure.
                Fix chance = _macro.InRecession ? Fix.Ratio(85, 100) : Fix.Ratio(50, 100);
                if (Rng.ForStream(Seed, "rescue of " + company.Settings.Id + " " + Today.DayNumber).Chance(chance))
                {
                    BeginRescue(company);
                    return;
                }
            }
            bool closes = !HasBonds(company) && (Companies.IsSmall(company) || CompanyEngine.EarnsBeforeWear(company) <= Money.Zero);
            if (closes) BeginClosing(company);
            else BeginReorganization(company);
        }

        /// <summary>Bonds that people trade are always renewed by the same company, so it goes on whatever happens.</summary>
        private bool HasBonds(Company company) => _assets?.HasBonds(company.Listing) ?? false;

        private CourtCase OpenCase(Company company, CaseKind kind, int days)
        {
            var made = new CourtCase
            {
                Number = ++Reserve.LastCase, Listing = company.Listing, Kind = kind, Began = Today, Ends = Today.AddDays(days).NextWorkday(), DebtBefore = company.AllDebt, Workers = Companies.StaffOf(company),
            };
            Reserve.Cases.Add(made);
            if (Reserve.Cases.Count > Reserve.CasesKept) Reserve.Cases.RemoveAt(0);
            if (OfferFor(company.Listing) is TakeoverOffer offer) End(offer, company, company.Settings.Name + " cannot pay its debts, so your offer has ended.");
            return made;
        }

        // ---- Closing ---------------------------------------------------------------------------------------

        /// <summary>Everything is sold. Its shares trade for a last week.</summary>
        private void BeginClosing(Company company)
        {
            CourtCase made = OpenCase(company, CaseKind.Closing, DaysToEnd);
            Money left = made.Worth = Companies.QuickSale(company);
            Money Take(Creditor who, Money owed)
            {
                Money got = Money.Min(left, owed);
                left -= got;
                if (owed > Money.Zero) made.Lines.Add(new CaseLine(who, owed, got));
                return got;
            }
            Take(Creditor.Court, made.Worth * CourtTakes);
            Take(Creditor.Workers, Companies.YearlyWages(company) * Fix.Ratio(1, 13));
            Take(Creditor.CentralBank, company.Emergency);
            Money secured = company.Debt * SecuredPart, bills = Companies.YearlyMaterials(company) * Fix.Ratio(1, 12), open = company.Debt - secured;
            Take(Creditor.Secured, secured);

            // Suppliers and lenders without security share what is left by what they are owed.
            Money both = bills + open, shared = Money.Min(left, both);
            Money toSuppliers = both > Money.Zero ? Money.FromCents(WideMath.MulDiv(bills.Cents, shared.Cents, both.Cents)) : Money.Zero;
            if (bills > Money.Zero) made.Lines.Add(new CaseLine(Creditor.Suppliers, bills, toSuppliers));
            if (open > Money.Zero) made.Lines.Add(new CaseLine(Creditor.Lenders, open, shared - toSuppliers));
            left -= shared;
            made.PerShare = left.Cents / company.Shares * Markets.Exchange.Tick;
            made.Lines.Add(new CaseLine(Creditor.Shareholders, Money.Zero, Markets.Exchange.Cost(made.PerShare, company.Shares)));

            Companies.BeginToFail(company, made.Ends, made.PerShare);
            DropFromFunds(company.Listing, " is bankrupt");
            _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.Failing, -Fix.One));
            if (PlayerHolds(company.Listing))
                Tell(Player, NoticeKind.Urgent, company.Settings.Name + " is bankrupt. Its shares can be sold until " + made.Ends.Words + ". After that they are worth " + (made.PerShare == 0 ? "nothing." : Dollars(made.PerShare) + " each, which you are paid."), NoticeTopic.Orders, Money.Zero, company.Listing);
            LoseCustomer(company, bills > Money.Zero ? Fix.Ratio(toSuppliers.Cents, bills.Cents) : Fix.Zero);
        }

        /// <summary>After the last trading day everyone is paid in turn and the company is gone.</summary>
        private void CloseCompany(Company company)
        {
            CourtCase? made = CaseOf(company.Listing);
            long perShare = 0;
            if (made != null && !made.IsOver)
            {
                Money cash = _ledger.Get(company.Account).Balance, sold = made.Worth - cash, paid = Money.Zero;
                if (sold > Money.Zero) _ledger.Transfer(OutsideAccount, company.Account, sold);
                foreach (CaseLine line in made.Lines)
                {
                    if (line.Who == Creditor.CentralBank) SettleWithReserve(BorrowerKind.Company, company.Listing, company.Account, line.Got);
                    else if (line.Who != Creditor.Shareholders) paid += line.Got;
                }
                if (paid > Money.Zero) _ledger.Transfer(company.Account, OutsideAccount, paid);
                perShare = made.PerShare;
                made.WorkersLeft = made.Workers;
                made.IsOver = true;
            }
            EndShares(company, CompanyState.Failed, perShare, company.Account);
        }

        // ---- Going on with less debt -----------------------------------------------------------------------

        /// <summary>A court protects the company while its lenders give up part of their money for most of its shares.</summary>
        private void BeginReorganization(Company company)
        {
            CourtCase made = OpenCase(company, CaseKind.Reorganization, DaysInCourt);
            Money carries = Money.Max(Money.Zero, Companies.CanCarry(company) - company.Emergency);
            made.DebtAfter = Money.Max(company.Debt * Fix.Ratio(10, 100), Money.Min(company.Debt * Fix.Ratio(60, 100), carries));
            Money after = Companies.WorthOwing(company, made.DebtAfter, company.Emergency, company.EmergencyRate, Today);
            made.PerShare = PerShareAfter(company, after, KeptInCourt, MostOfPriceInCourt);

            // The court is careful: it counts the new shares at no more than four fifths of what lenders give up for them.
            made.Kept = after > Money.Zero ? Fix.Min(Fix.One, Fix.Ratio(Markets.Exchange.Cost(made.PerShare, company.Shares).Cents, after.Cents)) : Fix.Zero;
            Money givenUp = company.Debt - made.DebtAfter, shares = Money.Min(after * (Fix.One - made.Kept), givenUp * Fix.Ratio(80, 100));
            made.Worth = made.DebtAfter + company.Emergency + shares + Markets.Exchange.Cost(made.PerShare, company.Shares);

            Money pot = made.DebtAfter + shares, secured = company.Debt * SecuredPart, open = company.Debt - secured;
            Money toOpen = Money.Max(open * LeastForBonds, Money.Min(open * MostForBonds, pot - secured)), toSecured = Money.Min(secured, pot - toOpen);
            made.Lines.Add(new CaseLine(Creditor.Workers, Companies.YearlyWages(company) * Fix.Ratio(1, 26), Companies.YearlyWages(company) * Fix.Ratio(1, 26)));
            if (company.Emergency > Money.Zero) made.Lines.Add(new CaseLine(Creditor.CentralBank, company.Emergency, company.Emergency));
            made.Lines.Add(new CaseLine(Creditor.Secured, secured, toSecured));
            Money bills = Companies.YearlyMaterials(company) * Fix.Ratio(1, 12);
            if (bills > Money.Zero) made.Lines.Add(new CaseLine(Creditor.Suppliers, bills, bills));
            made.Lines.Add(new CaseLine(Creditor.Lenders, open, toOpen));
            made.Lines.Add(new CaseLine(Creditor.Shareholders, Money.Zero, Markets.Exchange.Cost(made.PerShare, company.Shares)));

            SettleBonds(company, open > Money.Zero ? Fix.Ratio(toOpen.Cents, open.Cents) : Tycoon.Sim.Assets.AssetEngine.PaidInDefault);
            Companies.GoToCourt(company, made.Ends, made.PerShare, false, Today);
            _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.InCourt, made.Kept - Fix.One));
            if (PlayerHolds(company.Listing))
                Tell(Player, NoticeKind.Urgent, company.Settings.Name + " cannot pay its lenders and is in bankruptcy court. It goes on, but on " + made.Ends.Words + " lenders get most of the company. Your shares will then be about " + PartKept(made) + " of what they were as a part of it.", NoticeTopic.Orders, Money.Zero, company.Listing);
        }

        private static string PartKept(CourtCase made) => Percent(made.Kept.RoundTo(Fix.Ratio(1, 1000)));

        /// <summary>
        /// What an old share is worth when it is over. It is always well below the last price, so nobody can gain by buying
        /// a company just before it fails.
        /// </summary>
        private long PerShareAfter(Company company, Money worth, Fix kept, Fix mostOfPrice)
        {
            long part = WideMath.MulDiv((worth * kept).Cents, 100, company.Shares), price = Math.Min(Exchange.Listings[company.Listing].Last, Companies.WorthAlone(company, Today));
            return Markets.Exchange.RoundPrice(Math.Min(part, WideMath.MulDiv(price, mostOfPrice.Raw, Fix.Scale)));
        }

        // ---- Rescue ----------------------------------------------------------------------------------------

        /// <summary>The Central Bank pays off the debt that is too much, a third as a loan and the rest for new shares.</summary>
        private void BeginRescue(Company company)
        {
            CourtCase made = OpenCase(company, CaseKind.Rescue, DaysToRescue);
            made.DebtAfter = Money.Max(company.Debt * Fix.Ratio(20, 100), Money.Min(company.Debt * Fix.Ratio(70, 100), Companies.CanCarry(company)));
            Money help = company.Debt - made.DebtAfter;
            made.Loan = help * Fix.Ratio(1, 3);
            made.ForShares = help - made.Loan;
            Money after = Companies.WorthOwing(company, made.DebtAfter, made.Loan + company.Emergency, RescueRate, Today);
            made.PerShare = PerShareAfter(company, after, KeptInRescue, MostOfPriceInRescue);
            made.Kept = after > Money.Zero ? Fix.Min(Fix.One, Fix.Ratio(Markets.Exchange.Cost(made.PerShare, company.Shares).Cents, after.Cents)) : Fix.Zero;
            made.Worth = made.DebtAfter + made.Loan + after;
            made.Lines.Add(new CaseLine(Creditor.Secured, company.Debt, company.Debt));
            made.Lines.Add(new CaseLine(Creditor.CentralBank, help, made.Loan + Money.Min(made.ForShares, after * (Fix.One - made.Kept))));
            made.Lines.Add(new CaseLine(Creditor.Shareholders, Money.Zero, Markets.Exchange.Cost(made.PerShare, company.Shares)));

            Companies.GoToCourt(company, made.Ends, made.PerShare, true, Today);
            _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.Rescued, made.Kept - Fix.One));
            Reserve.Say(Today, "The Central Bank rescues " + company.Settings.Name + " with " + help.Said + ": a loan of " + made.Loan.Said + " at " + Percent(RescueRate) + " and " + made.ForShares.Said + " for new shares. It pays no dividends and buys back no shares until the loan is repaid.");
            if (PlayerHolds(company.Listing))
                Tell(Player, NoticeKind.Urgent, "The Central Bank rescues " + company.Settings.Name + ". It gets new shares on " + made.Ends.Words + ", so your part of the company shrinks to about " + PartKept(made) + " of what it was. There are no dividends until its loan is repaid.", NoticeTopic.Orders, Money.Zero, company.Listing);
        }

        /// <summary>What a rescued company pays for its loan.</summary>
        private Fix RescueRate => _macro.BaseRate + Fix.Ratio(5, 100);

        // ---- Each day --------------------------------------------------------------------------------------

        /// <summary>In the morning: plans whose day has come take effect.</summary>
        private void StepCourt()
        {
            foreach (Company company in Companies.Companies)
            {
                if (!company.InCourt || company.State != CompanyState.Listed || Today < company.CourtUntil) continue;
                CourtCase? made = CaseOf(company.Listing);
                if (made == null || made.IsOver) continue;
                bool rescue = made.Kind == CaseKind.Rescue;
                Money emergency = company.Emergency + made.Loan;
                if (rescue)
                {
                    // New money goes to the company, and through it to the lenders.
                    Money help = made.Loan + made.ForShares;
                    _ledger.Transfer(MoneyIssuer, company.Account, help);
                    _ledger.Transfer(company.Account, OutsideAccount, help);
                    AddLoan(BorrowerKind.Company, company.Listing, company.Settings.Name, made.Loan, RescueRate, 36, true);
                }

                // Debt moved a little since the case began. The same part of it is left.
                Money debt = rescue ? Money.Max(Money.Zero, company.Debt - made.Loan - made.ForShares) : company.Debt * Fix.Ratio(made.DebtAfter.Cents, Math.Max(1, made.DebtBefore.Cents - company.Emergency.Cents));
                long shares = Companies.LeaveCourt(company, debt, emergency, rescue || company.Emergency == Money.Zero ? RescueRate : company.EmergencyRate, rescue ? Fix.Zero : JobsLostInCourt, Today);
                if (shares > 0)
                {
                    if (rescue) GiveToReserve(company, shares, made.ForShares);
                    else _crowd!.HandOut(company.Listing, shares);
                }
                made.WorkersLeft = rescue ? 0 : WideMath.MulDiv(made.Workers, JobsLostInCourt.Raw, Fix.Scale);
                made.Kept = Fix.Ratio(company.Shares - shares, company.Shares);
                made.IsOver = true;
                _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.OutOfCourt, Fix.Zero));
                if (PlayerHolds(company.Listing))
                    Tell(Player, NoticeKind.Info, company.Settings.Name + (rescue ? " is rescued" : " is out of bankruptcy") + ". There are " + Count(shares, company.Listing) + " more now, and the old ones are " + PartKept(made) + " of the company.", NoticeTopic.Orders, Money.Zero, company.Listing);
            }
        }

        // ---- What it means for others ----------------------------------------------------------------------

        /// <summary>A person's business that makes something the company bought may have bills out that are now paid only in part.</summary>
        private void LoseCustomer(Company company, Fix paid)
        {
            if (_firms == null) return;
            Rng rng = Rng.ForStream(Seed, "bills of " + company.Settings.Id + " " + Today.DayNumber);
            for (int i = 0; i < Firms.Firms.Count; i++)
            {
                Firm firm = Firms.Firms[i];
                if (firm.Owner == null || firm.Kind.Good < 0 || !Uses(company.Settings, firm.Kind.Good)) continue;
                if (!rng.Chance(Fix.Ratio(1, 3))) continue;
                Money owed = FirmEngine.DailySales(firm) * Fix.FromInt(DaysOwedToFirms) * Fix.Ratio(20 + rng.NextBelow(61), 100);
                Money lost = owed - owed * paid;
                if (lost <= Money.Zero) continue;
                Firms.LoseBill(firm, lost, Today);
                TellOwner(firm, NoticeKind.Urgent, company.Settings.Name + " is bankrupt and owed " + firm.Name + " " + owed + ". The court pays " + Percent(paid.RoundTo(Fix.Ratio(1, 100))) + " of its suppliers' bills, so " + lost + " is lost.", -lost);
            }
            HandleFirmEvents();
        }

        private static bool Uses(CompanySettings settings, int good)
        {
            foreach (GoodUse use in settings.Uses) if (use.Good == good) return true;
            return false;
        }
    }
}
