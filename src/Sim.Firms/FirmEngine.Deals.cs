using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.Firms
{
    public enum FirmOutcome
    {
        Done = 0,
        NotEnoughMoney = 1,
        OutOfRange = 2,
        NotAvailable = 3,
    }

    /// <summary>Someone who could run a business for its owner.</summary>
    public readonly struct ManagerOffer
    {
        public readonly int Level;
        public readonly string Words;
        public readonly Fix Skill;
        public readonly Money YearlyPay;

        public ManagerOffer(int level, string words, Fix skill, Money yearlyPay)
        {
            Level = level;
            Words = words;
            Skill = skill;
            YearlyPay = yearlyPay;
        }
    }

    /// <summary>What a lender would do for a business today.</summary>
    public readonly struct FirmLoanOffer
    {
        public readonly Money Most;
        public readonly Fix Rate;

        public FirmLoanOffer(Money most, Fix rate)
        {
            Most = most;
            Rate = rate;
        }
    }

    /// <summary>How a business that someone inherits was doing a year ago, before it got worse. Debt and cash are shares of a year's usual sales, and 1 is usual for the rest, except for skill, which goes from 0 to 1.</summary>
    public readonly struct FirmCondition
    {
        public readonly int Sites;
        public readonly Fix Quality, Reputation, Morale, Skill, Price, Staff, Debt, Rate, Cash;

        public FirmCondition(int sites, Fix quality, Fix reputation, Fix morale, Fix skill, Fix price, Fix staff, Fix debt, Fix rate, Fix cash)
        {
            Sites = sites;
            Quality = quality;
            Reputation = reputation;
            Morale = morale;
            Skill = skill;
            Price = price;
            Staff = staff;
            Debt = debt;
            Rate = rate;
            Cash = cash;
        }
    }

    /// <summary>Buying, selling, borrowing and everything else an owner can do at once, and the businesses that others put up for sale.</summary>
    public sealed partial class FirmEngine
    {
        public const int MostOwned = 40;
        public const int LoanMonths = 84;

        /// <summary>How many offers there always are that someone with modest savings could take.</summary>
        private const int SmallOffers = 3;
        private const int TalksPause = 5;
        private static readonly Money StartPapers = Money.FromUnits(600);
        private static readonly Fix BuyersFee = Fix.Ratio(2, 100);
        private static readonly Fix QuickSaleShare = Fix.Ratio(75, 100);
        private static readonly string[] ManagerWords = { "New to the job", "Experienced", "Among the best" };
        private static readonly int[] ManagerSkills = { 35, 60, 85 };

        private long _laidOff;

        /// <summary>People that players' businesses hired since the last call, less those they let go.</summary>
        public long TakeHired()
        {
            long hired = -_laidOff;
            _laidOff = 0;
            foreach (Firm firm in _firms)
            {
                if (firm.Owner == null || firm.IsAbroad) continue;
                if (firm.StaffCounted >= 0) hired += firm.Staff - firm.StaffCounted;
                firm.StaffCounted = firm.Staff;
            }
            return hired;
        }

        // ---- What a business is worth ----------------------------------------------------------------------

        /// <summary>What it would bring at a fair price, with everything it owns and owes.</summary>
        public Money ValueOf(Firm firm) => PriceOf(firm, Fix.One);

        /// <summary>
        /// A price for it if a buyer pays this part of what the business itself is worth. Cash, shares and debts always count
        /// in full, so that nobody gains by parking money in a business that is for sale.
        /// </summary>
        private Money PriceOf(Firm firm, Fix part) => Money.Max(Money.Zero, NetOf(firm, part));

        /// <summary>
        /// The most that the owner can take out now. What a business needs for its debts belongs to its lenders: without this
        /// limit an owner could borrow, take the money and leave an empty business behind.
        /// </summary>
        public Money MostOut(Firm firm) => firm.Bills > Money.Zero || firm.Emergency > Money.Zero ? Money.Zero : Money.Max(Money.Zero, Money.Min(CashOf(firm), NetOf(firm, Fix.One)));

        /// <summary>Below zero if it owes more than it has and is worth.</summary>
        private Money NetOf(Firm firm, Fix part)
        {
            Money total = Rounded(Going(firm) * part) + CashOf(firm) + SharesOf(firm).Worth - firm.Debt - firm.Emergency - firm.Bills;
            if (firm.Owner != null)
            {
                if (!firm.PassesThrough) total -= TaxOn(firm, Taxable(firm, firm.Current).Income);
                foreach (Firm other in _firms) if (other.Parent == firm.Number) total += PriceOf(other, part);
            }
            return total;
        }

        /// <summary>
        /// What a careful buyer would pay for the business itself: a few years of profit after paying a manager, or what its
        /// things would bring if that is more. Bigger businesses are safer, so they sell for more years of profit.
        /// </summary>
        private Money Going(Firm firm)
        {
            Money things = firm.StockValue * Fix.Ratio(7, 10) + firm.Property * Fix.Ratio(6, 10);

            // Luck at the tables is no reason to pay more or less for a casino.
            Money profit = firm.LastYear(q => q.OperatingProfit) - firm.Tables.LastYear;
            if (firm.Reports.Count > 0 && firm.Reports.Count < 4) profit = profit * Fix.Ratio(4, firm.Reports.Count);
            profit -= UnpaidManager(firm);
            if (profit <= Money.Zero) return things;

            // A growing name is worth a little more, and one that was squeezed for quick profit less.
            Fix health = Fix.Clamp((firm.Quality + firm.Reputation) * Half, Fix.Ratio(7, 10), Fix.Ratio(12, 10));
            Fix money = Fix.Clamp(Fix.One - (_macro.Yield10Year - Fix.Ratio(4, 100)) * Fix.FromInt(4), Fix.Ratio(6, 10), Fix.Ratio(12, 10));
            return Money.Max(things, profit * (YearsPaid(profit, WorkLevel(firm.Kind, firm.Country)) * health * money));
        }

        /// <summary>
        /// What a manager would have cost a year for the time in which the owner did that work for nothing. Whoever buys the
        /// business, or already has a manager in place, must count with it.
        /// </summary>
        public Money UnpaidManager(Firm firm)
        {
            int count = Math.Min(4, firm.Reports.Count);
            if (count == 0) return firm.RunByOwner ? ManagerPay(firm, Half) : Money.Zero;
            Money least = ManagerPay(firm, Fix.Ratio(ManagerSkills[0], 100)) * Fix.Ratio(count, 4), paid = firm.LastYear(q => q.Manager);
            return paid >= least ? Money.Zero : ManagerPay(firm, Half) * (Fix.One - Fix.Ratio(paid.Cents, least.Cents));
        }

        /// <summary>From 2.5 years of profit for a corner shop to 7 for a business earning tens of millions.</summary>
        private static Fix YearsPaid(Money profit, Fix level)
        {
            Fix years = Fix.Ratio(25, 10);
            Money step = Money.FromUnits(50_000) * level;
            for (int i = 0; i < 9 && profit > step; i++)
            {
                years += Half;
                step += step;
            }
            return years;
        }

        // ---- Businesses that others own --------------------------------------------------------------------

        /// <param name="country">-1 at home.</param>
        private Firm Create(GameDate today, bool small = false, int country = -1)
        {
            Rng dice = DiceOf(country);
            bool abroad = country >= 0;
            FirmKind kind = PickKind(small, abroad, dice);
            Fix level = WorkLevel(kind, country);
            int sites = 1;
            if (!small)
            {
                // Small ones are far more common than large ones.
                long roll = dice.NextBelow(1_000);
                sites = 1 + (int)((kind.MostSites - 1) * roll * roll * roll / 1_000_000_000);
            }
            var firm = new Firm
            {
                Number = ++_lastNumber, Kind = kind, Region = abroad ? -1 : PickRegion(), Country = country, Hands = HandsIn(kind, country), Sites = sites, Rehearsing = true, OwnedSince = today, StoppedUntil = today, TalksFrom = today, ListedUntil = today, BillsSince = today,
                Quality = Between(85, 118, dice), Reputation = Between(85, 118, dice), Morale = Between(90, 106, dice), Skill = Between(35, 70, dice), Manager = sites == 1 && kind.SiteSales < Money.FromUnits(700_000) ? "" : NewManager(country),
                Property = SiteCostNow(kind, country) * Fix.FromInt(sites) * Between(45, 85, dice), Control = PlanControl.Manager, Luck = dice.NextNormal() * Fix.Ratio(7, 100),
            };
            firm.Name = NewName(kind, country);
            for (int i = 0; i < kind.Inputs.Count; i++) firm.Stocks.Add(new FirmStock { Good = kind.Inputs[i].Good });
            var plan = FirmPlan.Usual;
            plan.Price = Between(95, 106, dice);
            plan.Research = Fix.Ratio(5 + dice.NextBelow(12), 1_000);
            plan.Marketing = Fix.Ratio(12 + dice.NextBelow(16), 1_000);
            firm.Plan = firm.NextPlan = plan;
            Money yearly = kind.SiteSales * level * Fix.FromInt(sites);
            if (dice.Chance(Fix.Ratio(4, 10))) SetDebt(firm, yearly * Between(3, 15, dice), _macro.Yield10Year + Fix.Ratio(5, 100));

            Rehearse(firm, yearly * Fix.Ratio(8, 100), today);
            return firm;
        }

        /// <summary>
        /// Hands someone a business that has been losing money: poor goods, a poor name, tired staff and a loan. They paid nothing for
        /// it. Whoever ran it stays, and is not very good at it.
        /// </summary>
        public Firm Inherit(FirmKind kind, int region, FirmCondition state, ActorId owner, AccountId account, GameDate today)
        {
            var firm = new Firm
            {
                Number = ++_lastNumber, Kind = kind, Region = region, Sites = state.Sites, Rehearsing = true, OwnedSince = today, StoppedUntil = today, TalksFrom = today, ListedUntil = today, BillsSince = today,
                Quality = state.Quality, Reputation = state.Reputation, Morale = state.Morale, Skill = state.Skill, Manager = Pick(_settings.ManagerNames), Property = SiteCostNow(kind) * Fix.FromInt(state.Sites) * Half, Control = PlanControl.Asks,
            };
            firm.Name = NewName(kind);
            for (int i = 0; i < kind.Inputs.Count; i++) firm.Stocks.Add(new FirmStock { Good = kind.Inputs[i].Good });
            FirmPlan plan = FirmPlan.Usual;
            plan.Price = state.Price;
            plan.Staff = state.Staff;

            // Next to nothing goes into better goods and into being known, so both get worse month by month.
            plan.Marketing = Fix.Ratio(5, 1_000);
            plan.Research = Fix.Ratio(4, 1_000);
            plan.Payout = Fix.Zero;
            firm.Plan = firm.NextPlan = plan;
            Money yearly = kind.SiteSales * _macro.PriceLevel * Fix.FromInt(state.Sites);
            SetDebt(firm, yearly * state.Debt, state.Rate);
            Rehearse(firm, yearly * state.Cash, today);
            firm.Owner = owner;
            Hold(firm, account, null);
            StepUp(firm);
            return firm;
        }

        /// <param name="keeps">What is in the till at the end of each quarter.</param>
        private void Rehearse(Firm firm, Money keeps, GameDate today)
        {
            // It works through the last four quarters at today's prices, so that a buyer has a record to look at.
            firm.RehearsalCash = keeps;
            var ends = new GameDate[4];
            ends[3] = GameDate.Of(today.Year, (today.Quarter - 1) * 3 + 1, 1).AddDays(-1);
            for (int i = 2; i >= 0; i--) ends[i] = GameDate.Of(ends[i + 1].Year, (ends[i + 1].Quarter - 1) * 3 + 1, 1).AddDays(-1);

            // Nothing is made while a strike lasts, so in the past there must be none that ends today.
            firm.StoppedUntil = ends[0].AddDays(-DaysInYear);
            foreach (GameDate end in ends)
            {
                for (int day = 90; day >= 0; day--) Work(firm, end.AddDays(-day), Fix.Zero);
                firm.StoppedUntil = end;
                firm.RehearsalKeeps = keeps;
                CloseQuarter(firm, end);
            }
            firm.Rehearsing = false;
            firm.StoppedUntil = today;
            Events.RemoveAll(item => item.Firm == firm);
            firm.Actor = _register(firm.Name);
            firm.Account = _ledger.Open(firm.Actor, AccountKind.Cash);
            _ledger.Transfer(_outside, firm.Account, firm.RehearsalCash);
            _firms.Add(firm);
        }

        private Fix Between(int low, int high, Rng? dice = null) => Fix.Ratio(low + (dice ?? _rng).NextBelow(high - low + 1), 100);
        private string Pick(IReadOnlyList<string> list, Rng? dice = null) => list[(int)(dice ?? _rng).NextBelow(list.Count)];

        private FirmKind PickKind(bool small, bool abroad, Rng dice)
        {
            int total = 0;
            foreach (FirmKind kind in _settings.Kinds) total += Counts(kind, small, abroad) ? kind.Weight : 0;
            long roll = dice.NextBelow(total);
            foreach (FirmKind kind in _settings.Kinds)
            {
                if (!Counts(kind, small, abroad)) continue;
                roll -= kind.Weight;
                if (roll < 0) return kind;
            }
            return _settings.Kinds[0];
        }

        /// <summary>The kinds that someone with modest savings could buy.</summary>
        private static bool Counts(FirmKind kind, bool small, bool abroad = false) => (!abroad || CanGoAbroad(kind)) && (!small || kind.SiteCost <= Money.FromUnits(SmallSite));
        public const int SmallSite = 60_000;

        private int PickRegion()
        {
            long roll = _rng.NextBelow(Fix.Scale);
            for (int r = 0; r < _goods.Settings.Regions.Count; r++)
            {
                roll -= _goods.Settings.Regions[r].Buyers.Raw;
                if (roll < 0) return r;
            }
            return 0;
        }

        private string NewName(FirmKind kind, int country = -1)
        {
            string name = "";
            for (int i = 0; i < 50; i++)
            {
                name = Pick(country < 0 ? _settings.NameStarts : PeopleOf!(country).Families, DiceOf(country)) + " " + Pick(kind.NameEndings, DiceOf(country));
                if (!_firms.Exists(firm => firm.Name == name)) return name;
            }
            return name + " " + _lastNumber;
        }

        private void PutUpForSale(Firm firm, GameDate today)
        {
            Money value = ValueOf(firm);
            Rng dice = DiceOf(firm.Country);
            firm.Asking = Rounded(Money.Max(value * Between(LeastAsked, MostAsked, dice), Money.FromUnits(2_000) * _macro.PriceLevel));
            firm.Patience = Fix.Ratio(dice.NextBelow(13), 100);
            firm.ListedUntil = today.AddDays(90 + dice.NextBelow(180));
        }

        /// <summary>What an owner asks, in hundredths of what the business is worth.</summary>
        private const int LeastAsked = 98, MostAsked = 118;

        /// <summary>An owner who sells looks at the till and the accounts every week, and changes a price that no longer fits them.</summary>
        private void AskAnew(Firm firm)
        {
            if (firm.Owner != null || !firm.IsForSale) return;
            Money value = ValueOf(firm), least = Money.FromUnits(2_000) * _macro.PriceLevel;
            Money low = Money.Max(value * Fix.Ratio(LeastAsked, 100), least), high = Money.Max(value * Fix.Ratio(MostAsked, 100), least);
            if (firm.Asking < low) firm.Asking = Rounded(low);
            else if (firm.Asking > high) firm.Asking = Rounded(high);
        }

        /// <summary>Three leading digits, as people quote prices.</summary>
        private static Money Rounded(Money amount)
        {
            long step = 100;
            while (amount.Cents / step >= 1_000) step *= 10;
            return Money.FromCents(amount.Cents / step * step);
        }

        /// <summary>New offers appear, old ones end, and buyers look at what players sell.</summary>
        private void StepSales(GameDate today)
        {
            StepOffersAbroad(today);
            int others = 0, listed = 0, small = 0;
            var meeting = new List<Firm>();
            for (int i = _firms.Count - 1; i >= 0; i--)
            {
                Firm firm = _firms[i];
                if (firm.Owner != null)
                {
                    if (firm.IsForSale && today.Weekday == 3 && !GroupHasShares(firm)) meeting.Add(firm);
                    continue;
                }
                if (firm.IsAbroad) continue;
                if (firm.IsForSale && today >= firm.ListedUntil)
                {
                    // Someone else bought it, or the owner changed their mind.
                    firm.Asking = Money.Zero;
                    if (_rng.Chance(Fix.Ratio(6, 10)))
                    {
                        _ledger.Transfer(firm.Account, _outside, CashOf(firm));
                        _firms.RemoveAt(i);
                        continue;
                    }
                }
                others++;
                if (!firm.IsForSale) continue;
                listed++;
                if (Counts(firm.Kind, true) && firm.Sites == 1) small++;
            }
            if (small < SmallOffers) PutUpForSale(Create(today, true), today);
            else if (listed < _settings.ForSale && (listed < _settings.ForSale / 2 || _rng.Chance(Fix.Ratio(1, 10))))
                OfferAnother(today);
            if (others < _settings.Others) Create(today);
            foreach (Firm firm in meeting) if (_firms.Contains(firm)) MeetBuyer(firm, today);
        }

        private void OfferAnother(GameDate today)
        {
            List<Firm> quiet = _firms.FindAll(firm => firm.Owner == null && !firm.IsAbroad && !firm.IsForSale && firm.Bills == Money.Zero);
            if (quiet.Count > 0) PutUpForSale(quiet[(int)_rng.NextBelow(quiet.Count)], today);
        }

        private void MeetBuyer(Firm firm, GameDate today)
        {
            Rng dice = DiceOf(firm.Country);
            if (!dice.Chance(Fix.Ratio(4, 10))) return;
            Money offer = Rounded(PriceOf(firm, Between(82, 104, dice)));
            if (offer <= Money.Zero) return;
            if (offer >= firm.Asking) HandOver(firm, offer, today);
            else Events.Add(new FirmEvent(firm, FirmEventKind.OfferRefused, offer));
        }

        /// <summary>A player's business gets a new owner outside the game's own list.</summary>
        private void HandOver(Firm firm, Money price, GameDate today)
        {
            GoAlong(firm, today);
            _ledger.Transfer(_outside, firm.OwnerAccount, price);
            if (ParentOf(firm) is Firm parent) CountSale(firm, parent, price);
            Events.Add(new FirmEvent(firm, FirmEventKind.Sold, price, price - Basis(firm)));
            Remove(firm);
        }

        // ---- What an owner can do --------------------------------------------------------------------------

        public int OwnedBy(ActorId owner)
        {
            int count = 0;
            foreach (Firm firm in _firms) count += firm.Owner == owner ? 1 : 0;
            return count;
        }

        public static Money FeeOn(Money price) => price * BuyersFee;

        /// <param name="talks">The buyer's negotiation skill, from 0 to 1.</param>
        public FirmOutcome Buy(Firm firm, ActorId buyer, AccountId account, Money offer, Fix talks, GameDate today, out string message, Firm? parent = null, Fix trust = default)
        {
            if (parent != null && !MayInvest(parent, 1, out message)) return FirmOutcome.NotAvailable;
            if (firm.Owner != null || !firm.IsForSale)
            {
                message = firm.Name + " is not for sale.";
                return FirmOutcome.NotAvailable;
            }
            if (today < firm.TalksFrom)
            {
                message = "The owner turned down your last offer and will talk again on " + firm.TalksFrom.Words + ".";
                return FirmOutcome.NotAvailable;
            }
            if (OwnedBy(buyer) >= MostOwned)
            {
                message = "You can own at most " + MostOwned + " businesses.";
                return FirmOutcome.OutOfRange;
            }
            if (offer <= Money.Zero || offer > firm.Asking)
            {
                message = "Offer up to the asking price of " + firm.Asking + ".";
                return FirmOutcome.OutOfRange;
            }
            Money total = offer + FeeOn(offer), cash = _ledger.Get(account).Balance;
            if (cash < total)
            {
                message = "With the 2% fee you need " + (total - cash) + " more.";
                return FirmOutcome.NotEnoughMoney;
            }
            Money lowest = firm.Asking * (Fix.One - firm.Patience - talks * Fix.Ratio(6, 100) - trust);
            if (offer < lowest)
            {
                firm.TalksFrom = today.AddDays(TalksPause);
                message = "The owner said no. They hinted that about " + Rounded(lowest * Fix.Ratio(102, 100)) + " would do, and will talk again in " + TalksPause + " days.";
                return FirmOutcome.NotAvailable;
            }
            _ledger.Transfer(account, _outside, total);
            firm.Owner = buyer;
            Hold(firm, account, parent);
            if (parent != null) parent.Current.AddedInvestments += total;
            firm.OwnedSince = today;
            firm.Asking = Money.Zero;
            firm.Bought = total;
            firm.PutIn = firm.TaxedProfit = Money.Zero;
            firm.OwnerHours = 0;
            firm.Control = PlanControl.Asks;
            bool leaves = firm.RunByOwner;
            if (leaves)
            {
                firm.Manager = NewManager(firm.Country);
                firm.Skill = Fix.Ratio(ManagerSkills[0], 100);
            }
            message = "You bought " + firm.Name + " for " + offer + ". " + (leaves ? "The old owner ran it alone, so " + firm.Manager + ", who is new to the job, looks after it for now." : firm.Manager + " keeps running it for now.");
            return FirmOutcome.Done;
        }

        /// <summary>What starting a business of a kind takes today: the first place of work, the papers, and money to get through the first weeks.</summary>
        public (Money Site, Money Papers, Money Reserve) StartCosts(FirmKind kind, int country = -1)
        {
            // Two months of sales for wages and rent while customers are few, and what fills the store for a month.
            Money sales = kind.SiteSales * WorkLevel(kind, country);
            Fix materials = kind.OtherMaterials;
            foreach (GoodShare input in kind.Inputs) materials += input.Share;
            Money reserve = sales * (Fix.Ratio(16, 100) + materials * Fix.Ratio(1, 12));
            if (country < 0) return (SiteCostNow(kind), StartPapers * _macro.PriceLevel, Rounded(reserve));

            // Nobody can stand behind a counter in another country, so a manager is paid from the first day.
            return (SiteCostNow(kind, country), StartPapers * (PayLevel(country) * PapersAbroad), Rounded(reserve + ManagerPay(kind, country, 1, FirstManager) * Fix.Ratio(DaysToOpen(kind, true) + 90, DaysInYear)));
        }

        private static Fix FirstManager => Fix.Ratio(ManagerSkills[0], 100);

        /// <summary>Starts a new business with one place of work, which opens after the kind's usual time. Nobody knows it yet.</summary>
        public FirmOutcome Found(FirmKind kind, int region, string name, Money money, int hours, ActorId owner, AccountId account, Fix skill, GameDate today, out string message, Firm? parent = null, int country = -1)
        {
            if (parent != null && !MayInvest(parent, 1, out message)) return FirmOutcome.NotAvailable;
            if (country >= 0 && (!WorksAbroad || !CanGoAbroad(kind)))
            {
                message = "A " + kind.Name.ToLowerInvariant() + " can only be opened at home.";
                return FirmOutcome.NotAvailable;
            }
            if (OwnedBy(owner) >= MostOwned)
            {
                message = "You can own at most " + MostOwned + " businesses.";
                return FirmOutcome.OutOfRange;
            }
            if (hours < 0 || hours > 60) return SetBossProblem(out message);
            (Money site, Money papers, _) = StartCosts(kind, country);
            if (money < site)
            {
                message = "The first " + kind.Site + " costs " + site + ". Put in at least that.";
                return FirmOutcome.OutOfRange;
            }
            Money cash = _ledger.Get(account).Balance;
            if (cash < money + papers)
            {
                message = "With " + papers + " for the papers you need " + (money + papers - cash) + " more.";
                return FirmOutcome.NotEnoughMoney;
            }
            var firm = new Firm
            {
                Kind = kind, Region = country < 0 ? region : -1, Country = country, Hands = HandsIn(kind, country), OwnedSince = today, StoppedUntil = today, TalksFrom = today, ListedUntil = today, BillsSince = today, Owner = owner, OwnerAccount = account,
                StaffCounted = 0, Reputation = NewSiteReputation, Skill = skill, OwnerHours = hours, Bought = papers, PutIn = money,
            };
            if (country >= 0)
            {
                firm.Manager = NewManager(country);
                firm.Skill = FirstManager;
                firm.OwnerHours = 0;
            }
            FirmPlan plan = FirmPlan.Usual;
            plan.Staff = Fix.Ratio(75, 100);
            plan.Marketing = Fix.Ratio(4, 100);
            plan.Payout = Fix.Zero;
            firm.Plan = firm.NextPlan = plan;
            FirmOutcome named = Rename(firm, name, out message);
            if (named != FirmOutcome.Done) return named;
            firm.Number = ++_lastNumber;
            foreach (GoodShare input in kind.Inputs) firm.Stocks.Add(new FirmStock { Good = input.Good });
            firm.Actor = _register(firm.Name);
            firm.Account = _ledger.Open(firm.Actor, AccountKind.Cash);
            _ledger.Transfer(account, _outside, papers);
            _ledger.Transfer(account, firm.Account, money);
            firm.Current.PaidIn += money;
            Hold(firm, account, parent);
            if (parent != null) parent.Current.AddedInvestments += money + papers;
            _firms.Add(firm);
            OrderSite(firm, today);
            firm.NewUntil = firm.Opening[0].AddDays(365);
            message = "You started " + firm.Name + ". Its first " + kind.Site + " opens on " + firm.Opening[0].Words + "." + (country < 0 ? "" : " " + firm.Manager + ", who is new to the job, runs it for you.");
            return FirmOutcome.Done;
        }

        private static FirmOutcome SetBossProblem(out string message)
        {
            message = "Choose one of the managers, or from 0 to 60 hours a week of your own.";
            return FirmOutcome.OutOfRange;
        }

        public FirmOutcome SetPlan(Firm firm, FirmPlan plan, bool automatic, out string message)
        {
            string? problem = plan.Problem();
            if (problem != null)
            {
                message = problem;
                return FirmOutcome.OutOfRange;
            }
            firm.NextPlan = plan;
            firm.HasIdea = false;

            // An owner who picks a plan of their own no longer wants it changed without a word.
            if (automatic) firm.Control = PlanControl.Manager;
            else if (firm.Control == PlanControl.Manager) firm.Control = PlanControl.Asks;
            message = automatic ? (firm.RunByOwner ? "Your staff now adjust" : firm.Manager + " now adjusts") + " the plan every quarter." : "The new plan starts next quarter.";
            return FirmOutcome.Done;
        }

        public FirmOutcome SetControl(Firm firm, PlanControl control, out string message)
        {
            if (control != PlanControl.Owner && control != PlanControl.Asks && control != PlanControl.Manager)
            {
                message = "Choose who decides.";
                return FirmOutcome.OutOfRange;
            }
            firm.Control = control;
            if (control != PlanControl.Asks) firm.HasIdea = false;
            string boss = firm.RunByOwner ? "Your staff" : firm.Manager;
            message = control == PlanControl.Owner ? "From now on only you change the plan." : control == PlanControl.Asks ? boss + " will ask you before anything changes." : boss + (firm.RunByOwner ? " now adjust" : " now adjusts") + " the plan every quarter.";
            return FirmOutcome.Done;
        }

        /// <summary>The owner answers a suggestion. With a yes it starts right away, as the manager wanted it for this quarter.</summary>
        public FirmOutcome Answer(Firm firm, bool yes, GameDate today, out string message)
        {
            if (!firm.HasIdea)
            {
                message = "Nothing is waiting for your answer.";
                return FirmOutcome.NotAvailable;
            }
            firm.HasIdea = false;
            message = "Everything stays as it is.";
            if (!yes) return FirmOutcome.Done;
            firm.Plan = firm.NextPlan = firm.Idea;
            message = "Done. The new plan starts today.";
            if (firm.IdeaSite) message += OpenSites(firm, 1, today, out string about) == FirmOutcome.Done ? " A new " + firm.Kind.Site + " is ordered." : " But no new " + firm.Kind.Site + ": " + about;
            return FirmOutcome.Done;
        }

        public ManagerOffer[] Managers(Firm firm)
        {
            var offers = new ManagerOffer[ManagerSkills.Length];
            for (int i = 0; i < offers.Length; i++)
            {
                Fix skill = Fix.Ratio(ManagerSkills[i], 100);
                offers[i] = new ManagerOffer(i + 1, ManagerWords[i], skill, ManagerPay(firm, skill));
            }
            return offers;
        }

        /// <param name="level">1 to 3 for a manager, or 0 when the owner takes over.</param>
        public FirmOutcome SetBoss(Firm firm, int level, int ownerHours, out string message)
        {
            if (level < 0 || level > ManagerSkills.Length || ownerHours < 0 || ownerHours > 60)
                return SetBossProblem(out message);
            if (level == 0 && firm.IsAbroad)
            {
                message = "You live at home, so " + firm.Name + " needs a manager there.";
                return FirmOutcome.NotAvailable;
            }
            firm.HasIdea = false;
            if (level == 0)
            {
                firm.Manager = "";
                firm.OwnerHours = ownerHours;
                message = "You run " + firm.Name + " yourself, " + ownerHours + " hours a week.";
                return FirmOutcome.Done;
            }
            firm.OwnerHours = 0;
            firm.Skill = Fix.Ratio(ManagerSkills[level - 1], 100);
            firm.Manager = NewManager(firm.Country);
            message = firm.Manager + " now runs " + firm.Name + " for " + ManagerPay(firm, firm.Skill) + " a year.";
            return FirmOutcome.Done;
        }

        /// <summary>The world keeps this in step with the owner's own management skill.</summary>
        public void SetOwnerSkill(ActorId owner, Fix skill)
        {
            foreach (Firm firm in _firms)
            {
                if (firm.RunByOwner && firm.Owner == owner) firm.Skill = skill;
            }
        }

        public FirmOutcome PutMoneyIn(Firm firm, Money amount, GameDate today, out string message)
        {
            Money cash = _ledger.Get(firm.OwnerAccount).Balance;
            if (amount <= Money.Zero) return BadAmount(out message);
            if (amount > cash)
            {
                message = "Needs " + (amount - cash) + " more.";
                return FirmOutcome.NotEnoughMoney;
            }
            _ledger.Transfer(firm.OwnerAccount, firm.Account, amount);
            firm.PutIn += amount;
            firm.Current.PaidIn += amount;
            if (ParentOf(firm) is Firm parent) parent.Current.AddedInvestments += amount;
            PayBills(firm, today);
            message = "Moved " + amount + " into " + firm.Name + ".";
            return FirmOutcome.Done;
        }

        public FirmOutcome TakeMoneyOut(Firm firm, Money amount, out string message)
        {
            if (amount <= Money.Zero) return BadAmount(out message);
            if (firm.Bills > Money.Zero)
            {
                message = "The business has unpaid bills. They come first.";
                return FirmOutcome.NotAvailable;
            }
            if (firm.Emergency > Money.Zero)
            {
                message = "Nothing can be taken out until the loan from the Central Bank is repaid. " + firm.Emergency + " is left.";
                return FirmOutcome.NotAvailable;
            }
            if (amount > CashOf(firm))
            {
                message = "The business has " + CashOf(firm) + ".";
                return FirmOutcome.NotEnoughMoney;
            }
            if (amount > MostOut(firm))
            {
                Money most = MostOut(firm);
                message = "What " + firm.Name + " owes must stay covered. " + (most > Money.Zero ? "You can take out up to " + most + "." : "It owes more than it is worth, so nothing can be taken out.");
                return FirmOutcome.NotAvailable;
            }
            PayOwner(firm, amount);
            message = "Took " + amount + " out of " + firm.Name + ".";
            return FirmOutcome.Done;
        }

        private static FirmOutcome BadAmount(out string message)
        {
            message = "Enter an amount above $0.00.";
            return FirmOutcome.OutOfRange;
        }

        // ---- Loans -----------------------------------------------------------------------------------------

        public CreditRating RatingOf(Firm firm, Money extraDebt = default)
        {
            Money debt = firm.Debt + firm.Emergency + extraDebt;
            return RatingMath.For(RatingMath.Points(firm.LastYear(q => q.OperatingProfit), firm.LastYear(q => q.Wear), firm.LastYear(q => q.Sales), debt, CashOf(firm) + extraDebt, _macro.Yield10Year + Fix.Ratio(5, 100)));
        }

        /// <summary>Lenders go by yearly profit before wear and by what could be sold. The owner's own promise adds to both.</summary>
        public FirmLoanOffer LoanFor(Firm firm, bool guaranteed)
        {
            Money earns = Money.Max(Money.Zero, firm.LastYear(q => q.OperatingProfit) - firm.Tables.LastYear + firm.LastYear(q => q.Wear));
            Money most = earns * Fix.Ratio(6, 10) + (firm.Property + firm.StockValue) * Fix.Ratio(25, 100);
            if (guaranteed) most *= Fix.Ratio(13, 10);
            most = Rounded(Money.Max(Money.Zero, most - firm.Debt - firm.Emergency - firm.Bills));
            if (firm.IsAbroad) most = Rounded(most * LentAbroad);
            if (firm.Bills > Money.Zero) most = Money.Zero;
            Fix rate = _macro.Yield10Year + RatingMath.SpreadOf(RatingOf(firm, most * Half)) * (_macro.CreditSpread / _macro.NormalCreditSpread) + Fix.Ratio(2, 100);
            if (guaranteed) rate -= Fix.Ratio(15, 1_000);
            if (firm.IsAbroad) rate += LoanExtraAbroad;
            return new FirmLoanOffer(most, rate.RoundTo(Fix.Ratio(1, 1_000)));
        }

        private static void SetDebt(Firm firm, Money debt, Fix rate)
        {
            firm.Debt = debt;
            firm.DebtRate = rate;
            firm.Payment = Money.FromCents(debt.Cents / LoanMonths + 1);
        }

        public FirmOutcome Borrow(Firm firm, Money amount, bool guaranteed, out string message)
        {
            FirmLoanOffer offer = LoanFor(firm, guaranteed);
            if (amount <= Money.Zero) return BadAmount(out message);
            if (amount > offer.Most)
            {
                message = offer.Most > Money.Zero ? "Lenders would give " + firm.Name + " up to " + offer.Most + "." : "No lender would give " + firm.Name + " a loan right now.";
                return FirmOutcome.OutOfRange;
            }
            Fix rate = firm.DebtRate + (offer.Rate - firm.DebtRate) * Fix.Ratio(amount.Cents, (amount + firm.Debt).Cents);
            SetDebt(firm, firm.Debt + amount, rate);
            firm.Guaranteed |= guaranteed;
            firm.Current.Borrowed += amount;
            _ledger.Transfer(_outside, firm.Account, amount);
            message = firm.Name + " borrowed " + amount + ". It pays back " + firm.Payment + " a month plus interest.";
            return FirmOutcome.Done;
        }

        public FirmOutcome Repay(Firm firm, Money amount, out string message)
        {
            if (amount <= Money.Zero) return BadAmount(out message);
            if (firm.Emergency > Money.Zero) return RepayEmergency(firm, amount, out message);
            amount = Money.Min(amount, firm.Debt);
            if (amount > CashOf(firm))
            {
                message = "The business has " + CashOf(firm) + ".";
                return FirmOutcome.NotEnoughMoney;
            }
            if (amount == Money.Zero)
            {
                message = firm.Name + " has no loan.";
                return FirmOutcome.NotAvailable;
            }
            _ledger.Transfer(firm.Account, _outside, amount);
            firm.Debt -= amount;
            firm.Current.Borrowed -= amount;
            if (firm.Debt == Money.Zero) firm.Guaranteed = false;
            message = "Paid back " + amount + (firm.Debt == Money.Zero ? ". The loan is gone." : ". " + firm.Debt + " is left.");
            return FirmOutcome.Done;
        }

        // ---- Materials -------------------------------------------------------------------------------------

        /// <summary>The fixed price a supplier asks for, a little above today's for each half year.</summary>
        public Money ContractPrice(Firm firm, int good, int months) =>
            MaterialPrice(firm, good) * (Fix.One + Fix.Ratio(2, 100) + Fix.Ratio(months, 600));

        private int InputOf(Firm firm, int good)
        {
            for (int i = 0; i < firm.Kind.Inputs.Count; i++)
            {
                if (firm.Kind.Inputs[i].Good == good) return i;
            }
            return -1;
        }

        public FirmOutcome Sign(Firm firm, int good, int months, Fix share, GameDate today, out string message)
        {
            int input = InputOf(firm, good);
            if (input < 0)
            {
                message = firm.Name + " does not use that.";
                return FirmOutcome.NotAvailable;
            }
            if ((months != 6 && months != 12 && months != 24) || share < Fix.Ratio(1, 10) || share > Fix.One)
            {
                message = "A contract lasts 6, 12 or 24 months and covers from 10% to 100% of the usual need.";
                return FirmOutcome.OutOfRange;
            }
            if (firm.Contracts.Exists(item => item.Good == good))
            {
                message = "There is already a contract for that.";
                return FirmOutcome.NotAvailable;
            }
            var contract = new FirmContract
            {
                Good = good, Daily = Math.Max(1, WideMath.MulDiv(DailyNeed(firm, input), share.Raw, Fix.Scale)), UnitPrice = ContractPrice(firm, good, months), Until = today.AddDays(months * 365 / 12),
            };
            firm.Contracts.Add(contract);
            message = "Signed. " + firm.Name + " pays " + contract.UnitPrice + " a " + _goods.Settings.Goods[good].Unit + " until " + contract.Until.Words + ".";
            return FirmOutcome.Done;
        }

        /// <summary>Fills the store now, for this many days on top of what is there.</summary>
        public FirmOutcome StockUp(Firm firm, int good, int days, out string message)
        {
            int input = InputOf(firm, good);
            if (input < 0 || days < 1 || days > 365)
            {
                message = "Choose something the business uses, for 1 to 365 days.";
                return FirmOutcome.OutOfRange;
            }
            FirmStock stock = firm.Stocks[input];
            long amount = checked(DailyNeed(firm, input) * days);
            if (stock.Amount / 1_000 + amount > DailyNeed(firm, input) * 400)
            {
                message = "There is no room for more than about a year of materials.";
                return FirmOutcome.OutOfRange;
            }
            Money cost = MaterialCost(firm, good, amount);
            if (cost > CashOf(firm))
            {
                message = "That costs " + cost + ", and the business has " + CashOf(firm) + ".";
                return FirmOutcome.NotEnoughMoney;
            }
            TakeIn(firm, stock, amount, cost);
            _ledger.Transfer(firm.Account, _outside, cost);
            firm.Current.AddedStock += cost;
            message = "Bought " + days + " days of " + _goods.Settings.Goods[good].Name.ToLowerInvariant() + " for " + cost + ".";
            return FirmOutcome.Done;
        }

        /// <summary>Buys some days of a material in another region and has it brought here.</summary>
        public FirmOutcome Order(Firm firm, int good, int from, int way, int days, GameDate today, out string message)
        {
            if (firm.IsAbroad) return HomeOnly(firm, "Ordering from elsewhere", out message);
            int input = InputOf(firm, good);
            if (input < 0 || days < 1 || days > 365)
            {
                message = "Choose something the business uses, for 1 to 365 days.";
                return FirmOutcome.OutOfRange;
            }
            Route? route = from < 0 || way < 0 ? null : _goods.FindRoute(way, from, firm.Region);
            GoodSettings item = _goods.Settings.Goods[good];
            if (route == null || item.Moves != GoodMoves.Loads)
            {
                message = route == null ? "There is no such route." : item.Name + " cannot be sent.";
                return FirmOutcome.NotAvailable;
            }
            FirmStock stock = firm.Stocks[input];
            long amount = checked(DailyNeed(firm, input) * days);
            if ((stock.Amount + stock.Coming) / 1_000 + amount > DailyNeed(firm, input) * 400)
            {
                message = "There is no room for more than about a year of materials.";
                return FirmOutcome.OutOfRange;
            }
            if (!_goods.Fits(route, good, amount))
            {
                message = "That is more than the route can still take today. Order less, or go another way.";
                return FirmOutcome.OutOfRange;
            }
            Money trip = _goods.CostToSend(good, route, amount), cost = _goods.CostOf(good, from, amount) + trip;
            if (cost > CashOf(firm))
            {
                message = "That costs " + cost + ", and the business has " + CashOf(firm) + ".";
                return FirmOutcome.NotEnoughMoney;
            }
            _goods.Buy(good, from, amount);
            _ledger.Transfer(firm.Account, _outside, cost);
            firm.Current.AddedStock += cost;
            firm.OnTheWay += cost;
            stock.Coming += amount * 1_000;
            Shipment load = _goods.Send(good, route, from, amount, firm.Owner!.Value, firm.OwnerAccount.Value, firm.Number, Book(firm.Owner.Value, way, from, firm.Region, trip), cost, today);
            message = "Ordered " + days + " days of " + item.Name.ToLowerInvariant() + " for " + cost + ". Arrives " + load.Arrives.Words + ".";
            return FirmOutcome.Done;
        }

        /// <summary>A load for a business has arrived.</summary>
        internal void Receive(int number, int good, long amount, Money cost)
        {
            Firm? firm = Find(number);
            if (firm == null) return;
            FirmStock stock = firm.Stocks[InputOf(firm, good)];
            stock.Coming -= amount * 1_000;
            stock.Amount += amount * 1_000;
            stock.Value += cost;
            firm.OnTheWay -= cost;
            Events.Add(new FirmEvent(firm, FirmEventKind.LoadArrived, cost, default, good));
        }

        /// <summary>What a load of materials from another country costs a business: goods, customs and trip.</summary>
        public Money CostFromAbroad(Firm firm, int good, int country, int way, long amount)
        {
            Money goods = Trade!.CostOf(country, good, amount);
            return goods + Trade.DutyOn(good, goods) + Trade.TripOf(country, firm.Region, way, good, amount);
        }

        /// <summary>Buys some days of a material in another country and has it brought.</summary>
        public FirmOutcome OrderAbroad(Firm firm, int good, int country, int way, int days, GameDate today, out string message)
        {
            if (firm.IsAbroad) return HomeOnly(firm, "Ordering from elsewhere", out message);
            int input = InputOf(firm, good);
            if (input < 0 || days < 1 || days > 365)
            {
                message = "Choose something the business uses, for 1 to 365 days.";
                return FirmOutcome.OutOfRange;
            }
            GoodSettings item = _goods.Settings.Goods[good];
            if (Trade == null || !Trade.Goes(country, way) || !Trade.Moves(good))
            {
                message = item.Moves != GoodMoves.Loads ? item.Name + " cannot be sent." : "There is no such trip.";
                return FirmOutcome.NotAvailable;
            }
            FirmStock stock = firm.Stocks[input];
            long amount = checked(DailyNeed(firm, input) * days);
            if ((stock.Amount + stock.Coming) / 1_000 + amount > DailyNeed(firm, input) * 400)
            {
                message = "There is no room for more than about a year of materials.";
                return FirmOutcome.OutOfRange;
            }
            if (amount > Trade.LeftToBuy(country, good))
            {
                message = "That is more than sellers there can do today.";
                return FirmOutcome.OutOfRange;
            }
            Money cost = CostFromAbroad(firm, good, country, way, amount);
            if (cost > CashOf(firm))
            {
                message = "That costs " + cost + ", and the business has " + CashOf(firm) + ".";
                return FirmOutcome.NotEnoughMoney;
            }
            Trade.Bought(country, good, amount);
            _goods.BringIn(good, amount, false);
            _ledger.Transfer(firm.Account, _outside, cost);
            firm.Current.AddedStock += cost;
            firm.OnTheWay += cost;
            stock.Coming += amount * 1_000;
            TradeLoad load = Trade.Send(good, amount, country, firm.Region, way, false, firm.Owner!.Value, firm.OwnerAccount.Value, firm.Number, cost, today);
            message = "Ordered " + days + " days of " + item.Name.ToLowerInvariant() + " from " + Trade.Settings.Countries[country].Called + " for " + cost + ". Arrives " + load.Arrives.Words + ".";
            return FirmOutcome.Done;
        }

        /// <summary>Gives a load to one of the owner's own carriers, at the going price. Returns its number, or zero when there is none.</summary>
        internal int Book(ActorId owner, int way, int from, int to, Money price)
        {
            foreach (Firm firm in _firms)
            {
                if (firm.Owner != owner || firm.Kind.Way != way || (firm.Region != from && firm.Region != to)) continue;
                Money unit = firm.Kind.Price * UsualPrice(firm.Kind, firm.Region);
                firm.Booked += WideMath.MulDiv(price.Cents, 1_000, Math.Max(1, unit.Cents));
                return firm.Number;
            }
            return 0;
        }

        // ---- Sites and endings -----------------------------------------------------------------------------

        public FirmOutcome OpenSites(Firm firm, int count, GameDate today, out string message)
        {
            if (count < 1 || firm.Opening.Count + count > Math.Max(2, firm.Sites) || firm.Sites + firm.Opening.Count + count > MostSites)
            {
                message = "A business can have as many sites under way as it already runs, or two if that is more.";
                return FirmOutcome.OutOfRange;
            }
            Money cost = SiteCostNow(firm) * Fix.FromInt(count), cash = CashOf(firm);
            if (cost > cash)
            {
                message = "That costs " + cost + ", and the business has " + cash + ".";
                return FirmOutcome.NotEnoughMoney;
            }
            for (int i = 0; i < count; i++) OrderSite(firm, today);
            message = "Ordered for " + cost + ". Opens on " + today.AddDays(DaysToOpen(firm.Kind, firm.IsAbroad)).Words + ".";
            return FirmOutcome.Done;
        }

        public FirmOutcome CloseSite(Firm firm, out string message)
        {
            if (firm.Sites < 2)
            {
                message = "This is the last site. Sell or close the business instead.";
                return FirmOutcome.NotAvailable;
            }
            Money book = firm.Property * Fix.Ratio(1, firm.Sites + firm.Opening.Count), back = book * Half;
            firm.Sites--;
            firm.Property -= book;
            firm.Current.Invested -= back;
            firm.Current.OneTime += book - back;
            Receive(firm, back);
            message = "Closed one site. Its machines brought " + back + ".";
            return FirmOutcome.Done;
        }

        /// <param name="lowest">The lowest price the owner takes, or zero to stop selling.</param>
        public FirmOutcome Offer(Firm firm, Money lowest, out string message)
        {
            if (lowest < Money.Zero) return BadAmount(out message);
            if (lowest > Money.Zero && GroupHasShares(firm)) return SharesFirst(firm, out message);
            firm.Asking = lowest;
            message = lowest == Money.Zero ? firm.Name + " is no longer for sale." : firm.Name + " is for sale. The first buyer who offers at least " + lowest + " gets it.";
            return FirmOutcome.Done;
        }

        /// <summary>The business goes on as a listed company, which takes its money over.</summary>
        public void Leave(Firm firm)
        {
            Money cash = CashOf(firm);
            if (cash > Money.Zero) _ledger.Transfer(firm.Account, _outside, cash);
            Remove(firm);
        }

        public Money QuickPrice(Firm firm) => PriceOf(firm, QuickSaleShare);

        public FirmOutcome SellNow(Firm firm, GameDate today, out string message)
        {
            if (GroupHasShares(firm)) return SharesFirst(firm, out message);
            Money price = QuickPrice(firm);
            if (price <= Money.Zero)
            {
                message = "Nobody would pay anything for it right now.";
                return FirmOutcome.NotAvailable;
            }
            HandOver(firm, price, today);
            message = "Sold " + firm.Name + " for " + price + ".";
            return FirmOutcome.Done;
        }

        /// <summary>Ends a business in good order. Its things bring more than in a forced sale.</summary>
        public FirmOutcome CloseDown(Firm firm, GameDate today, out string message)
        {
            if (GroupHasShares(firm)) return SharesFirst(firm, out message);
            Close(firm, today, Fix.Ratio(70, 100), Fix.Ratio(50, 100), FirmEventKind.Failed);
            message = firm.Name + " is closed.";
            return FirmOutcome.Done;
        }

        public FirmOutcome Rename(Firm firm, string name, out string message)
        {
            name = name.Trim();
            if (name.Length < 2 || name.Length > 32)
            {
                message = "A name has from 2 to 32 characters.";
                return FirmOutcome.OutOfRange;
            }
            foreach (char letter in name)
            {
                if (char.IsLetterOrDigit(letter) || letter == ' ' || letter == '&' || letter == '\'' || letter == '-' || letter == '.') continue;
                message = "Use letters, numbers, spaces and & ' - . only.";
                return FirmOutcome.OutOfRange;
            }
            if (_firms.Exists(other => other != firm && other.Name == name))
            {
                message = "Another business already has that name.";
                return FirmOutcome.NotAvailable;
            }
            firm.Name = name;
            message = "It is now called " + name + ".";
            return FirmOutcome.Done;
        }

        public FirmOutcome SetTax(Firm firm, bool passesThrough, out string message)
        {
            if (firm.IsAbroad)
            {
                message = "A business abroad always pays the tax of its country.";
                return FirmOutcome.NotAvailable;
            }
            if (!firm.IsHeldDirectly)
            {
                message = "A business that belongs to " + (firm.Trust >= 0 ? "a trust" : "another business") + " always pays its own tax.";
                return FirmOutcome.NotAvailable;
            }
            firm.PassesNextYear = passesThrough;
            message = firm.PassesThrough == passesThrough ? "Nothing changes next year."
                : passesThrough ? "From January its profit is taxed as your own income, and what you take out is not taxed again." : "From January it pays tax on its own profit, and you pay tax on what you take out.";
            return FirmOutcome.Done;
        }
    }
}
