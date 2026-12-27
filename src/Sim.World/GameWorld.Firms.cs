using System;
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
            _firms = new FirmEngine(settings, Rng.ForStream(Seed, "firms"), Goods, _macro, _ledger, OutsideAccount, GovernmentCash, () => _taxes.Rules.Corporate,
                name => _actors.Add(name, Role.Ai), Today);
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

        /// <summary>What a person's businesses would bring at a fair price.</summary>
        public Money BusinessWorth(Person person)
        {
            Money total = Money.Zero;
            if (_firms == null) return total;
            foreach (Firm firm in _firms.Firms)
            {
                if (firm.Owner == person.Actor) total += _firms.ValueOf(firm);
            }
            return total;
        }

        private Money QuickBusinessWorth(Person person)
        {
            Money total = Money.Zero;
            if (_firms == null) return total;
            foreach (Firm firm in _firms.Firms)
            {
                if (firm.Owner == person.Actor) total += _firms.QuickPrice(firm);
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
                TaxYear year = _taxes.FileOf(owner).Year;
                switch (item.Kind)
                {
                    case FirmEventKind.PaidOut:
                        year.Dividends += item.Taxed;
                        TellOwner(firm, NoticeKind.Income, firm.Name + " paid you " + item.Amount + ".", item.Amount);
                        break;
                    case FirmEventKind.PassedOn:
                        year.PassedProfit += item.Taxed;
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
                        TellOwner(firm, NoticeKind.Income, "You sold " + firm.Name + " for " + item.Amount + ".", item.Amount);
                        break;
                    case FirmEventKind.Failed:
                        CountGain(firm, year, item.Taxed);
                        if (item.Amount < Money.Zero)
                        {
                            _life.AddBusinessDebt(person, -item.Amount, _macro.BaseRate + Fix.Ratio(6, 100), Today);
                            TellOwner(firm, NoticeKind.Urgent, firm.Name + " is closed. You guaranteed its loan, so the last " + -item.Amount + " is now your own debt, paid off each month.", item.Amount);
                        }
                        else TellOwner(firm, NoticeKind.Urgent, firm.Name + " is closed. " + (item.Amount > Money.Zero ? "After its debts were paid, you got " + item.Amount + "." : "Nothing was left after its debts were paid."), item.Amount);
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

        private void CountGain(Firm firm, TaxYear year, Money gain)
        {
            if (Today.DayNumber - firm.OwnedSince.DayNumber > DaysForLongGain) year.LongGains += gain;
            else year.ShortGains += gain;
        }

        private void TellOwner(Firm firm, NoticeKind kind, string text, Money amount = default) =>
            Tell(firm.Owner!.Value, kind, text, NoticeTopic.OwnBusiness, amount, firm.Number);

        /// <summary>In a bankruptcy stored goods and every business is sold or closed at once.</summary>
        private void GiveUpBusinesses(Person person)
        {
            if (_storage != null)
            {
                _storage.SellEverything(person.Actor);
                HandleStorageEvents();
            }
            if (_firms == null) return;
            for (int i = _firms.Firms.Count - 1; i >= 0; i--)
            {
                Firm firm = _firms.Firms[i];
                if (firm.Owner != person.Actor) continue;
                if (_firms.SellNow(firm, out _) != FirmOutcome.Done) _firms.CloseDown(firm, Today, out _);
            }
            HandleFirmEvents();
        }

        private CommandCode ApplyToFirm(Person person, FirmCommand command, out string message)
        {
            if (command is FoundFirm start && _firms != null)
            {
                CommandCode started = CodeOf(Found(person, start, out message));
                HandleFirmEvents();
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
            AnnounceNotices();
            return code;
        }

        private FirmOutcome Found(Person person, FoundFirm command, out string message)
        {
            FirmKind? kind = Firms.Settings.Find(command.Type);
            int region = Goods.Settings.FindRegion(command.Region);
            if (kind == null || region < 0)
            {
                message = "Choose a kind of business and a region.";
                return FirmOutcome.NotAvailable;
            }
            if (!HasHoursFor(person, command.WeeklyHours, 0, out message)) return FirmOutcome.OutOfRange;
            return Firms.Found(kind, region, command.Name, command.Money, command.WeeklyHours, person.Actor, person.Cash, person.Skills.Management * Fix.Ratio(1, 100), Today, out message);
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
                case BuyFirm c: return Firms.Buy(firm, person.Actor, person.Cash, c.Offer, person.Skills.Negotiation * Fix.Ratio(1, 100), Today, out message);
                case SetFirmPlan c: return Firms.SetPlan(firm, c.Plan, c.Automatic, out message);
                case SetFirmControl c: return Firms.SetControl(firm, c.Control, out message);
                case AnswerFirmIdea c: return Firms.Answer(firm, c.Yes, Today, out message);
                case SetFirmBoss c:
                    if (c.Level == 0 && c.WeeklyHours > firm.OwnerHours && !HasHoursFor(person, c.WeeklyHours, firm.OwnerHours, out message)) return FirmOutcome.OutOfRange;
                    FirmOutcome done = Firms.SetBoss(firm, c.Level, c.WeeklyHours, out message);
                    Firms.SetOwnerSkill(person.Actor, person.Skills.Management * Fix.Ratio(1, 100));
                    return done;
                case MoveFirmMoney c: return c.IntoFirm ? Firms.PutMoneyIn(firm, c.Amount, Today, out message) : Firms.TakeMoneyOut(firm, c.Amount, out message);
                case BorrowForFirm c:
                    if (c.Guaranteed && !CanGuarantee(person))
                    {
                        message = "Your credit score is too low for your promise to count.";
                        return FirmOutcome.NotAvailable;
                    }
                    return Firms.Borrow(firm, c.Amount, c.Guaranteed, out message);
                case AskReserveForFirm c: return BorrowFromReserve(firm, c.Amount, out message);
                case RepayFirmLoan c: return Firms.Repay(firm, c.Amount, out message);
                case SignContract c: return Firms.Sign(firm, Goods.Settings.Find(c.Good), c.Months, c.Share, Today, out message);
                case StockUp c: return Firms.StockUp(firm, Goods.Settings.Find(c.Good), c.Days, out message);
                case OrderMaterials c: return Firms.Order(firm, Goods.Settings.Find(c.Good), Goods.Settings.FindRegion(c.From), Goods.Settings.Freight.Find(c.Way), c.Days, Today, out message);
                case OpenFirmSites c: return Firms.OpenSites(firm, c.Count, Today, out message);
                case CloseFirmSite _: return Firms.CloseSite(firm, out message);
                case OfferFirm c: return Firms.Offer(firm, c.Lowest, out message);
                case SellFirm _: return Firms.SellNow(firm, out message);
                case CloseFirm _: return Firms.CloseDown(firm, Today, out message);
                case RenameFirm c: return Firms.Rename(firm, c.Name, out message);
                case BidForJob c: return Firms.Bid(firm, c.Job, c.Price, out message);
                case SetJobMargin c: return Firms.SetJobMargin(firm, c.Margin, out message);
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
            for (int i = 0; i < _firms.Firms.Count; i++) if (_firms.Firms[i].Account.Equals(account)) return true;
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
