using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Life;
using Tycoon.Sim.Tax;

namespace Tycoon.Sim.World
{
    /// <summary>Private businesses: what owners do with them, and what that means for the owner's time, tax and debts.</summary>
    public sealed partial class GameWorld
    {
        private const int DaysForLongGain = 365;
        private FirmEngine? _firms;

        public bool HasFirms => _firms != null;
        public FirmEngine Firms => _firms ?? throw new InvalidOperationException("This world has no private businesses.");

        private void OpenFirms(FirmsSettings settings)
        {
            _firms = new FirmEngine(settings, Rng.ForStream(Seed, "firms"), Rng.ForStream(Seed, "firms abroad"), Goods, _macro, _ledger, OutsideAccount, GovernmentCash, () => _taxes.Rules.Corporate,
                name => _actors.Add(name, Role.Ai), Today) { AskShares = SharesOf, CustomersIn = CustomersIn, StaffFeels = StaffFeels, BuildersAsk = BuildersAsk, CostsAbroad = BuildingAbroad, NamesAbroad = NamesAbroad, Trade = _trade, Around = AroundBusinesses, PeopleOf = PeopleIn };
            OpenStorage();
        }

        private void SyncFirms(StateSync s)
        {
            bool open = s.Value("open", HasFirms);
            if (!open)
            {
                // A game saved before there were private businesses. They open now, at today's prices.
                if (s.Loading && Settings.Firms != null && Settings.Goods != null) OpenFirms(Settings.Firms);
                return;
            }
            if (!HasFirms) throw new ArgumentException("This save has private businesses, but these settings have none.");
            Firms.Sync(s);
        }

        /// <summary>What the businesses that a person holds would bring at a fair price, each with all that it owns. Those in trusts are not theirs.</summary>
        public Money BusinessWorth(Person person)
        {
            Money total = Money.Zero;
            if (_firms == null) return total;
            foreach (Firm firm in _firms.Firms)
            {
                if (firm.Owner == person.Actor && firm.IsHeldDirectly) total += _firms.ValueOf(firm);
            }
            return total;
        }

        private Money QuickBusinessWorth(Person person)
        {
            Money total = Money.Zero;
            if (_firms == null) return total;
            foreach (Firm firm in _firms.Firms)
            {
                if (firm.Owner == person.Actor && firm.IsHeldDirectly) total += _firms.QuickPrice(firm);
            }
            return total;
        }

        private void StepFirms()
        {
            if (_firms == null || Hour != GoodsHour) return;
            foreach (Person person in _life.People) _firms.SetOwnerSkill(person.Actor, person.Skills.Management * Fix.Ratio(1, 100));
            _firms.StepDay(Today);
            HandleFirmEvents();
        }

        /// <summary>Turns what happened in private businesses into tax records, debts and messages for their owners.</summary>
        private void HandleFirmEvents()
        {
            Firm? asks = null;
            int asking = 0;
            foreach (FirmEvent item in Firms.Events)
            {
                Firm firm = item.Firm;
                if (!(firm.Owner is ActorId owner)) continue;
                Person person = _life.PersonOf(owner);

                // Inside a group the books of the business above keep count, and it pays the tax.
                TaxYear? year = firm.Parent != 0 ? null : _taxes.FileOf(firm.Trust >= 0 ? new ActorId(firm.Trust) : owner).Year;
                string holder = HolderOf(firm);
                NoteFirm(owner, firm, item.Kind);
                switch (item.Kind)
                {
                    case FirmEventKind.PaidOut:
                        if (year != null) year.Dividends += item.Taxed;
                        TellOwner(firm, firm.IsHeldDirectly ? NoticeKind.Income : NoticeKind.Quiet, firm.Name + " paid " + holder + " " + item.Amount + ".", item.Amount);
                        break;
                    case FirmEventKind.HandedOver:
                        if (year != null) year.Dividends += item.Taxed;
                        break;
                    case FirmEventKind.PassedOn:
                        if (year != null) year.PassedProfit += item.Taxed;
                        break;
                    case FirmEventKind.SiteOpened:
                        TellOwner(firm, NoticeKind.Info, firm.Name + " opened a new " + firm.Kind.Site + ". It now runs " + firm.Sites + ".");
                        break;
                    case FirmEventKind.Strike:
                        TellOwner(firm, NoticeKind.Urgent, "Staff at " + firm.Name + " are on strike until " + firm.StoppedUntil.Words + ". Better pay and enough staff keep people content.");
                        break;
                    case FirmEventKind.BillsUnpaid:
                        TellOwner(firm, NoticeKind.Urgent, firm.Name + " cannot pay its bills. Put money in, borrow or sell. After " + FirmEngine.DaysUntilClosed + " days it is closed.", item.Amount);
                        break;
                    case FirmEventKind.BigWinner:
                        TellOwner(firm, NoticeKind.Info, "A guest had a very lucky night at " + firm.Name + ". The house lost " + item.Amount + " more than on a usual day.", -item.Amount);
                        break;
                    case FirmEventKind.ContractEnded:
                        TellOwner(firm, NoticeKind.Info, "A supply contract of " + firm.Name + " has ended. It buys at market prices again.");
                        break;
                    case FirmEventKind.LoadArrived:
                        TellOwner(firm, NoticeKind.Info, firm.Name + " received its " + Goods.Settings.Goods[item.Good].Name.ToLowerInvariant() + ".");
                        break;
                    case FirmEventKind.QuarterClosed:
                        TellOwner(firm, NoticeKind.Info, firm.Name + (item.Amount < Money.Zero ? " lost " + -item.Amount : " made a profit of " + item.Amount) + " last quarter.", item.Amount);
                        break;
                    case FirmEventKind.Suggests:
                        if (firm.Owner != Player)
                        {
                            TellOwner(firm, NoticeKind.Info, SuggestionOf(firm));
                            break;
                        }
                        asks = firm;
                        asking++;
                        break;
                    case FirmEventKind.OfferRefused:
                        TellOwner(firm, NoticeKind.Info, "A buyer offered " + item.Amount + " for " + firm.Name + ". That is below your lowest price of " + firm.Asking + ".", item.Amount);
                        break;
                    case FirmEventKind.Sold:
                        CountGain(firm, year, item.Taxed);
                        TellOwner(firm, NoticeKind.Income, (firm.IsHeldDirectly ? "You" : Capital(holder)) + " sold " + firm.Name + " for " + item.Amount + ".", item.Amount);
                        break;
                    case FirmEventKind.Failed:
                        ClearGrounds(firm);
                        CountGain(firm, year, item.Taxed);
                        if (item.Amount < Money.Zero && firm.Parent != 0) TellOwner(firm, NoticeKind.Urgent, firm.Name + " is closed. " + holder + " stands behind its loan, so it now owes the last " + -item.Amount + ".", item.Amount);
                        else if (item.Amount < Money.Zero)
                        {
                            _life.AddBusinessDebt(person, -item.Amount, _macro.BaseRate + Fix.Ratio(6, 100), Today);
                            TellOwner(firm, NoticeKind.Urgent, firm.Name + " is closed. You guaranteed its loan, so the last " + -item.Amount + " is now your own debt, paid off each month.", item.Amount);
                        }
                        else TellOwner(firm, NoticeKind.Urgent, firm.Name + " is closed. " + (item.Amount > Money.Zero ? "After its debts were paid, " + holder + " got " + item.Amount + "." : "Nothing was left after its debts were paid."), item.Amount);
                        break;
                }
            }
            Firms.Events.Clear();

            // Someone with twenty businesses gets one message, not twenty.
            if (asks != null) TellOwner(asks, NoticeKind.Info, asking == 1 ? SuggestionOf(asks) : asking + " of your businesses want to change their plan. Nothing changes without your yes.");
            foreach ((int number, Money paid) in Firms.Settled) SettleWithReserve(BorrowerKind.Firm, number, OutsideAccount, paid);
            Firms.Settled.Clear();
            foreach (Person person in _life.People) CountHours(person);
        }

        private static string SuggestionOf(Firm firm) => (firm.RunByOwner ? "Your staff want" : firm.Manager + " wants") + " to change the plan of " + firm.Name + ". Nothing changes without your yes.";

        private void CountGain(Firm firm, TaxYear? year, Money gain)
        {
            if (year == null) return;
            if (Today.DayNumber - firm.OwnedSince.DayNumber > DaysForLongGain) year.LongGains += gain;
            else year.ShortGains += gain;
        }

        private void TellOwner(Firm firm, NoticeKind kind, string text, Money amount = default) =>
            Tell(firm.Owner!.Value, kind, text, NoticeTopic.OwnBusiness, amount, firm.Number);

        /// <summary>In a bankruptcy stored goods and every business is sold or closed at once. Those that hold shares follow when these are sold. True while any are left.</summary>
        private bool GiveUpBusinesses(Person person)
        {
            if (_storage != null)
            {
                _storage.SellEverything(person.Actor);
                HandleStorageEvents();
            }
            if (_firms == null) return false;
            bool left = false;
            foreach (Firm firm in _firms.OwnersFirms(person.Actor))
            {
                if (!firm.IsHeldDirectly) continue;
                if (_firms.GroupHasShares(firm))
                {
                    SellShares(firm);
                    left |= _firms.GroupHasShares(firm);
                    if (_firms.GroupHasShares(firm)) continue;
                }
                if (_firms.SellNow(firm, Today, out _) != FirmOutcome.Done) _firms.CloseDown(firm, Today, out _);
            }
            HandleFirmEvents();
            return left;
        }

        private CommandCode ApplyToFirm(Person person, FirmCommand command, out string message)
        {
            if (command is FoundFirm start && _firms != null)
            {
                CommandCode started = CodeOf(Found(person, start, out message));
                HandleFirmEvents();
                PlaceCasinos();
                return started;
            }
            Firm? firm = _firms?.Find(command.Firm);
            if (firm == null || (command is BuyFirm ? firm.Owner != null : firm.Owner != person.Actor))
            {
                message = command is BuyFirm ? "That business is no longer for sale." : "You do not own that business.";
                return CommandCode.NotAvailable;
            }
            CommandCode code = CodeOf(DoToFirm(person, firm, command, out message));
            HandleFirmEvents();
            PlaceCasinos();
            AnnounceNotices();
            return code;
        }

        private FirmOutcome Found(Person person, FoundFirm command, out string message)
        {
            FirmKind? kind = Firms.Settings.Find(command.Type);
            int region = Goods.Settings.FindRegion(command.Region), country = region < 0 && _trade != null ? _trade.Settings.Find(command.Region) : -1;
            if (kind == null || (region < 0 && country < 0))
            {
                message = "Choose a kind of business and a region.";
                return FirmOutcome.NotAvailable;
            }
            int city = command.City.Length == 0 || !HasEstate ? -1 : Map.Cities.FindIndex(item => item.Id == command.City);
            if (command.City.Length > 0 && (city < 0 || Map.IsAbroad(city) || Map.Cities[city].Region != region))
            {
                message = "Choose a city in that region.";
                return FirmOutcome.NotAvailable;
            }
            if (country < 0 && !HasHoursFor(person, command.WeeklyHours, 0, out message)) return FirmOutcome.OutOfRange;
            if (!FindParent(person, command.Parent, out Firm? parent, out message)) return FirmOutcome.NotAvailable;
            FirmOutcome done = Firms.Found(kind, region, command.Name, command.Money, country < 0 ? command.WeeklyHours : 0, person.Actor, parent?.Account ?? person.Cash, person.Skills.Management * Fix.Ratio(1, 100), Today, out message, parent, country);
            if (done == FirmOutcome.Done && city >= 0 && kind.IsCasino && HasCasinos) Break(Firms.Firms[Firms.Firms.Count - 1], new List<CasinoGround>(), city);
            return done;
        }

        private bool HasHoursFor(Person person, int hours, int already, out string message)
        {
            int free = LifeEngine.MostWeeklyHours - _life.PlannedHours(person) - person.ShiftHours + already;
            message = "You have " + Math.Max(0, free) + " free hours a week for this. Cut something else first.";
            return hours <= free;
        }

        private FirmOutcome DoToFirm(Person person, Firm firm, FirmCommand command, out string message)
        {
            switch (command)
            {
                case BuyFirm c:
                    if (!FindParent(person, c.Parent, out Firm? parent, out message)) return FirmOutcome.NotAvailable;
                    Money asked = firm.Asking;
                    bool talked = Today >= firm.TalksFrom;
                    FirmOutcome bought = Firms.Buy(firm, person.Actor, parent?.Account ?? person.Cash, c.Offer, person.Skills.Negotiation * Fix.Ratio(1, 100), Today, out message, parent, BusinessOwnersGive(person));
                    if (bought == FirmOutcome.Done) NoteDeal(person, c.Offer, asked, firm.Name);
                    else if (talked && Today < firm.TalksFrom) NoteOffer(person, c.Offer, asked, firm.Name);
                    return bought;
                case MoveFirm c: return Move(person, firm, c.To, out message);
                case SetFirmPlan c: return Firms.SetPlan(firm, c.Plan, c.Automatic, out message);
                case SetFirmControl c: return Firms.SetControl(firm, c.Control, out message);
                case AnswerFirmIdea c: return Firms.Answer(firm, c.Yes, Today, out message);
                case SetFirmBoss c:
                    if (c.Level == 0 && c.WeeklyHours > firm.OwnerHours && !HasHoursFor(person, c.WeeklyHours, firm.OwnerHours, out message)) return FirmOutcome.OutOfRange;
                    FirmOutcome done = Firms.SetBoss(firm, c.Level, c.WeeklyHours, out message);
                    Firms.SetOwnerSkill(person.Actor, person.Skills.Management * Fix.Ratio(1, 100));
                    return done;
                case MoveFirmMoney c:
                    if (c.IntoFirm && WhyTrustKeeps(person, firm, c.Amount) is string kept)
                    {
                        message = kept;
                        return FirmOutcome.NotEnoughMoney;
                    }
                    return c.IntoFirm ? Firms.PutMoneyIn(firm, c.Amount, Today, out message) : Firms.TakeMoneyOut(firm, c.Amount, out message);
                case BorrowForFirm c:
                    if (c.Guaranteed && WhyNoPromise(person, firm, c.Amount) is string why)
                    {
                        message = why;
                        return FirmOutcome.NotAvailable;
                    }
                    return Firms.Borrow(firm, c.Amount, c.Guaranteed, out message);
                case AskReserveForFirm c: return BorrowFromReserve(firm, c.Amount, out message);
                case RepayFirmLoan c: return Firms.Repay(firm, c.Amount, out message);
                case SignContract c: return Firms.Sign(firm, Goods.Settings.Find(c.Good), c.Months, c.Share, Today, out message);
                case StockUp c: return Firms.StockUp(firm, Goods.Settings.Find(c.Good), c.Days, out message);
                case OrderMaterials c when _trade != null && _trade.Settings.Find(c.From) is int country && country >= 0:
                    return Firms.OrderAbroad(firm, Goods.Settings.Find(c.Good), country, _trade.Settings.FindWay(c.Way), c.Days, Today, out message);
                case OrderMaterials c: return Firms.Order(firm, Goods.Settings.Find(c.Good), Goods.Settings.FindRegion(c.From), Goods.Settings.Freight.Find(c.Way), c.Days, Today, out message);
                case OpenFirmSites c: return Firms.OpenSites(firm, c.Count, Today, out message);
                case CloseFirmSite _:
                    FirmOutcome closed = Firms.CloseSite(firm, out message);
                    if (closed == FirmOutcome.Done) Remember(person, DeedKind.ClosedAPlace, firm.Name + " closed a " + firm.Kind.Site + ", and people lost their jobs.");
                    return closed;
                case OfferFirm c: return Firms.Offer(firm, c.Lowest, out message);
                case SellFirm _: return Firms.SellNow(firm, Today, out message);
                case CloseFirm _: return Firms.CloseDown(firm, Today, out message);
                case RenameFirm c: return Firms.Rename(firm, c.Name, out message);
                case BidForJob c: return Firms.Bid(firm, c.Job, c.Price, out message);
                case SetJobMargin c: return Firms.SetJobMargin(firm, c.Margin, out message);
                case SetTableLimits c: return Firms.SetTables(firm, c.Limits, out message);
                case SetFirmTax c: return Firms.SetTax(firm, c.PassesThrough, out message);
                default:
                    message = "This version of the game does not know that action.";
                    return FirmOutcome.NotAvailable;
            }
        }

        /// <summary>Lenders only count the promise of someone who pays their own debts.</summary>
        public bool CanGuarantee(Person person) => _life.ScoreOf(person, Today).Band >= CreditBand.Fair;

        private bool IsFirmAccount(AccountId account)
        {
            if (_firms == null) return false;
            for (int i = 0; i < _firms.Firms.Count; i++) if (_firms.Firms[i].Account.Equals(account) || _firms.Firms[i].Brokerage.Equals(account)) return true;
            return false;
        }

        private static CommandCode CodeOf(FirmOutcome outcome)
        {
            switch (outcome)
            {
                case FirmOutcome.Done: return CommandCode.Accepted;
                case FirmOutcome.NotEnoughMoney: return CommandCode.NotEnoughMoney;
                case FirmOutcome.OutOfRange: return CommandCode.OutOfRange;
                default: return CommandCode.NotAvailable;
            }
        }
    }
}
