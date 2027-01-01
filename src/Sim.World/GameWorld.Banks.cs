using System;
using System.Collections.Generic;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Life;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Tax;

namespace Tycoon.Sim.World
{
    /// <summary>Banks: what they mean for their owners' money, time and tax, and for the Central Bank and the stock market.</summary>
    public sealed partial class GameWorld
    {
        private const int BankHour = 3;

        /// <summary>Loans at the emergency window have no end of their own. This is only what the books say.</summary>
        private const int WindowMonths = 12;
        public const int ShortestBankLoan = 6, LongestBankLoan = 120;
        private const int YearsBankruptcyCounts = 10;

        private BankEngine? _banks;

        /// <summary>For each owner loan, the interest that this hour adds. Only used within one hour, so it is never saved.</summary>
        private readonly List<Money> _interestDue = new List<Money>();

        public bool HasBanks => _banks != null;
        public BankEngine Banks => _banks ?? throw new InvalidOperationException("This world has no banks.");

        private void OpenBanks(BanksSettings settings)
        {
            _banks = new BankEngine(settings, Rng.ForStream(Seed, "banks"), _macro, _ledger, new BankWorld
            {
                Outside = OutsideAccount, Government = GovernmentCash, CentralBank = Reserve.Cash, ProfitTax = () => _taxes.Rules.Corporate, Register = name => _actors.Add(name, Role.Ai),
                Window = LendToBank, Rescue = RescueBank, IsNameTaken = word => HasMarket && IsNameTaken(word),
            })
            {
                PointsOf = person => BankPointsOf(_life.PersonOf(person)), AccountOf = person => _life.PersonOf(person).Cash, HasTime = person => HasHoursFor(_life.PersonOf(person), Bank.HoursNeeded, 0, out _),
            };
            _banks.OpenAll(Today, listed => HasMarket ? Companies.Find(listed.Company)?.Settings.Name ?? listed.Name : listed.Name);
            _banks.Events.Clear();
        }

        private void SyncBanks(StateSync s)
        {
            bool open = s.Value("open", HasBanks);
            if (!open)
            {
                // A game saved before there were banks. They open now, at today's prices.
                if (s.Loading && Settings.Banks != null) OpenBanks(Settings.Banks);
                return;
            }
            if (!HasBanks) throw new ArgumentException("This save has banks, but these settings have none.");
            if (s.Loading) Banks.UseCentralBank(Reserve.Cash);
            Banks.Sync(s);
        }

        // ---- What a bank is worth to a person ----------------------------------------------------------------

        /// <summary>What a person's parts of banks would bring at a fair price.</summary>
        public Money BankWorth(Person person)
        {
            Money total = Money.Zero;
            if (_banks == null) return total;
            foreach (Bank bank in _banks.Banks) if (bank.Owner == person.Actor) total += _banks.ValueOf(bank) * bank.OwnerPart;
            return total;
        }

        private Money QuickBankWorth(Person person)
        {
            Money total = Money.Zero;
            if (_banks == null) return total;
            foreach (Bank bank in _banks.Banks) if (bank.Owner == person.Actor && bank.Stage != BankStage.Managed) total += _banks.QuickPrice(bank);
            return total;
        }

        /// <summary>What in someone's past counts against them when they want a bank.</summary>
        public int BankPointsOf(Person person)
        {
            int points = _banks?.MarkPoints(person.Actor) ?? 0;
            foreach (BankruptcyReport report in person.Credit.Bankruptcies) if (Today.DayNumber - report.Date.DayNumber < YearsBankruptcyCounts * 365) points += 3;
            CreditBand band = _life.ScoreOf(person, Today).Band;
            return points + (band == CreditBand.Poor ? 2 : band == CreditBand.Fair ? 1 : 0);
        }

        private bool IsBankAccount(AccountId account)
        {
            if (_banks == null) return false;
            foreach (Bank bank in _banks.Banks) if (bank.Account.Equals(account)) return true;
            return false;
        }

        // ---- Each day ----------------------------------------------------------------------------------------

        private void StepBanks()
        {
            if (_banks == null || Hour != BankHour) return;
            FollowListedBanks();
            foreach (Person person in _life.People) _banks.SetOwnerSkill(person.Actor, person.Skills.Management * Fix.Ratio(1, 100));
            _banks.StepDay(Today);
            HandleBankEvents();
        }

        /// <summary>A listed bank carries the name of its company. When the company is gone, the bank goes to a family.</summary>
        private void FollowListedBanks()
        {
            if (!HasMarket) return;
            foreach (Bank bank in Banks.Banks)
            {
                if (!bank.IsListed) continue;
                Company? company = Companies.Find(bank.Company);
                if (company == null || company.State != CompanyState.Listed) Banks.LeaveCompany(bank, Today);
                else Banks.NameAfter(bank, company.Settings.Name);
            }
        }

        private void TellBank(Bank bank, NoticeKind kind, string text, Money amount = default)
        {
            if (bank.Owner is ActorId owner) Tell(owner, kind, text, NoticeTopic.Bank, amount, bank.Number);
        }

        private void HandleBankEvents()
        {
            foreach (BankEvent item in Banks.Events)
            {
                ActorId? owner = item.Owner ?? (item.Bank == 0 && (item.Kind == BankEventKind.Told || item.Kind == BankEventKind.Warned) ? Banks.TakeAddressee() : null);
                switch (item.Kind)
                {
                    case BankEventKind.Told:
                        if (owner != null) Tell(owner.Value, NoticeKind.Info, item.Text, NoticeTopic.Bank, item.Amount, item.Bank);
                        break;
                    case BankEventKind.Warned:
                        if (owner != null) Tell(owner.Value, NoticeKind.Urgent, item.Text, NoticeTopic.Bank, item.Amount, item.Bank);
                        break;
                    case BankEventKind.News:
                        if (item.Size > Fix.Zero) Reserve.Say(Today, item.Text);
                        _events.Add(new GameEvent(_clock.Tick, Today, GameEventKind.BankNews, default, -1, item.Text));
                        break;
                    case BankEventKind.PaidOut:
                        _taxes.FileOf(owner!.Value).Year.Dividends += item.Gain;
                        Tell(owner.Value, NoticeKind.Income, item.Text, NoticeTopic.Bank, item.Amount, item.Bank);
                        break;
                    case BankEventKind.Gone:
                        TaxYear year = _taxes.FileOf(owner!.Value).Year;
                        if (Today.DayNumber - item.OwnedSince.DayNumber > DaysForLongGain) year.LongGains += item.Gain;
                        else year.ShortGains += item.Gain;
                        if (item.Amount <= Money.Zero) Remember(owner.Value, DeedKind.LostABank, "Your bank failed, and people were afraid for their savings.");
                        Tell(owner.Value, item.Amount > Money.Zero ? NoticeKind.Income : NoticeKind.Urgent, item.Text, NoticeTopic.Bank, item.Amount);
                        break;
                    case BankEventKind.Shock:
                        _macro.AddShock(MacroShockKind.Demand, item.Size);
                        break;
                    case BankEventKind.CompanyLoss:
                        Company? company = HasMarket ? Companies.Find(Banks.Find(item.Bank)!.Company) : null;
                        if (company != null) Companies.Hurt(company, item.Amount, item.Text, Today, _companyNews);
                        break;
                    case BankEventKind.WindowSettled:
                        // What it had paid back since this morning is not lost.
                        if (LoanOf(BorrowerKind.Bank, item.Bank) is ReserveLoan loan) SettleWithReserve(BorrowerKind.Bank, item.Bank, OutsideAccount, item.Amount + loan.Left - Money.Min(loan.Left, item.Gain));
                        break;
                    case BankEventKind.StakeSold:
                        ReserveStake? stake = Reserve.Stakes.Find(other => other.Bank == item.Bank);
                        if (stake == null) break;
                        WriteOff(stake, stake.Cost);
                        Reserve.Stakes.Remove(stake);
                        break;
                }
            }
            Banks.Events.Clear();
            if (HasMarket) AnnounceCompanies();
            foreach (Person person in _life.People) CountHours(person);
        }

        // ---- The Central Bank's side ----------------------------------------------------------------------------

        private bool LendToBank(Bank bank, Money amount)
        {
            if (Reserve.Refuses(BorrowerKind.Bank, bank.Number)) return false;
            if (_ledger.Transfer(MoneyIssuer, OutsideAccount, amount) != TransferOutcome.Done) return false;
            AddLoan(BorrowerKind.Bank, bank.Number, bank.Name, amount, _macro.BaseRate + Banks.Settings.WindowSpread, WindowMonths, false);
            return true;
        }

        private bool RescueBank(Bank bank, Money amount)
        {
            if (Reserve.Refuses(BorrowerKind.Bank, bank.Number)) return false;
            if (_ledger.Transfer(MoneyIssuer, OutsideAccount, amount) != TransferOutcome.Done) return false;
            Reserve.Stakes.Add(new ReserveStake { Listing = -1, Bank = bank.Number, Cost = amount, Since = Today, NextSale = Today.AddDays(3 * 365) });
            return true;
        }

        // ---- Loans to owners ------------------------------------------------------------------------------------

        /// <summary>What an owner pays their own bank: the same as anyone with their credit score would.</summary>
        public Fix OwnerLoanRate(Person person) => _macro.BaseRate + _life.LoanSpreadOf(person, Today);

        /// <summary>Why a person's own bank may not lend to them now, or null.</summary>
        public string? WhyNoBankLoan(Person person, Bank bank)
        {
            if (person.Credit.Filing) return "Your bankruptcy is being settled.";
            foreach (OwnerLoan loan in Banks.OwnerLoans)
                if (loan.Person == person.Actor && LifeEngine.DaysLate(person, loan.Account, Today) > 0) return "First pay what is overdue on your loan.";
            return Banks.WhyNoOwnerLoan(bank);
        }

        private BankOutcome BorrowFromBank(Person person, Bank bank, Money amount, int months, out string message)
        {
            message = WhyNoBankLoan(person, bank) ?? "";
            if (message.Length > 0) return BankOutcome.NotAvailable;
            if (months < ShortestBankLoan || months > LongestBankLoan)
            {
                message = "A loan can run from " + ShortestBankLoan + " to " + LongestBankLoan + " months.";
                return BankOutcome.OutOfRange;
            }
            Money most = Banks.MostToOwner(bank);
            if (amount < Money.FromUnits(1) || amount > most)
            {
                message = most > Money.Zero ? "The bank's capital and cash allow up to " + most + " now." : "The bank has no spare capital or cash for this now.";
                return BankOutcome.OutOfRange;
            }
            Fix rate = OwnerLoanRate(person);
            int account = _life.OpenBankLoan(person, "Loan from " + bank.Name, amount, rate, months, Today);
            Banks.LendToOwner(bank, account, amount, rate, Today);
            message = bank.Name + " lent you " + amount + " at " + Percent(rate.RoundTo(Fix.Ratio(1, 10_000))) + " for " + months + " months. It must keep " + Banks.CapitalBehind(bank, amount) + " of capital behind it.";
            return BankOutcome.Done;
        }

        /// <summary>Just before people pay their loans, writes down the interest that will be added.</summary>
        private void NoteOwnerLoans()
        {
            if (_banks == null || Hour != LifeEngine.StepHour) return;
            _interestDue.Clear();
            foreach (OwnerLoan loan in _banks.OwnerLoans) _interestDue.Add(LifeEngine.InterestDue(_life.PersonOf(loan.Person), loan.Account, Today));
        }

        /// <summary>Just after, passes on what they paid.</summary>
        private void FollowOwnerLoans()
        {
            if (_banks == null || Hour != LifeEngine.StepHour || _banks.OwnerLoans.Count == 0) return;
            var loans = new List<OwnerLoan>(_banks.OwnerLoans);
            for (int i = 0; i < loans.Count; i++)
            {
                Person person = _life.PersonOf(loans[i].Person);
                bool overdue = Today.Day == 1 && LifeEngine.DaysLate(person, loans[i].Account, Today) >= 90;
                _banks.FollowOwnerLoan(loans[i], LifeEngine.OwedOn(person, loans[i].Account), _interestDue[i], overdue);
            }
            _banks.RecountPaidIn();
        }

        // ---- Commands -------------------------------------------------------------------------------------------

        private void GiveUpBanks(Person person)
        {
            if (_banks == null) return;
            _banks.TakeBack(person.Actor, out _);
            foreach (Bank bank in new List<Bank>(_banks.Banks)) if (bank.Owner == person.Actor) _banks.GiveUp(bank, Today);
            HandleBankEvents();
        }

        private CommandCode ApplyToBank(Person person, BankCommand command, out string message)
        {
            if (_banks == null)
            {
                message = "This game has no banks.";
                return CommandCode.NotAvailable;
            }
            BankOutcome outcome;
            if (command is ApplyForBank open)
                outcome = _banks.ApplyToOpen(person.Actor, person.Cash, open.Size, _banks.Settings.RegionIds.IndexOf(open.Region), open.Name, open.Capital, BankPointsOf(person), Today, out message);
            else if (command is WithdrawBankApplication) outcome = _banks.TakeBack(person.Actor, out message);
            else
            {
                Bank? bank = _banks.Find(command.Bank);
                bool buys = command is ApplyToBuyBank;
                if (bank == null || (!buys && bank.Owner != person.Actor) || (buys && bank.Owner == person.Actor))
                {
                    message = buys ? "That bank is not for sale." : "You do not own that bank.";
                    return CommandCode.NotAvailable;
                }
                outcome = DoToBank(person, bank, command, out message);
            }
            HandleBankEvents();
            AnnounceNotices();
            return CodeOf(outcome);
        }

        private BankOutcome DoToBank(Person person, Bank bank, BankCommand command, out string message)
        {
            switch (command)
            {
                case ApplyToBuyBank c: return Banks.ApplyToBuy(bank, person.Actor, person.Cash, c.Offer, person.Skills.Negotiation * Fix.Ratio(1, 100), BankPointsOf(person), Today, out message);
                case ApplyForBankSize _: return Banks.ApplyToGrow(bank, BankPointsOf(person), Today, out message);
                case SetBankPlan c: return Banks.SetPlan(bank, c.Plan, c.Automatic, out message);
                case SetBankStyle c: return Banks.SetStyle(bank, c.Style, out message);
                case SetBankControl c: return Banks.SetControl(bank, c.Control, out message);
                case AnswerBankIdea c: return Banks.Answer(bank, c.Yes, out message);
                case SetBankBoss c:
                    if (c.Level == 0 && !bank.RunByOwner && !HasHoursFor(person, Bank.HoursNeeded, 0, out message)) return BankOutcome.OutOfRange;
                    BankOutcome done = Banks.SetBoss(bank, c.Level, out message);
                    Banks.SetOwnerSkill(person.Actor, person.Skills.Management * Fix.Ratio(1, 100));
                    return done;
                case MoveBankMoney c: return c.IntoBank ? Banks.PutMoneyIn(bank, c.Amount, out message) : Banks.TakeMoneyOut(bank, c.Amount, out message);
                case ChangeBranches c: return c.Count >= 0 ? Banks.OpenBranches(bank, c.Count, out message) : Banks.CloseBranches(bank, c.Count == int.MinValue ? int.MaxValue : -c.Count, out message);
                case SellBankBonds c: return Banks.SellSomeBonds(bank, c.Amount, out message);
                case BorrowFromBank c: return BorrowFromBank(person, bank, c.Amount, c.Months, out message);
                case OfferBank c: return Banks.Offer(bank, c.Lowest, out message);
                case SellBank _: return Banks.SellNow(bank, Today, out message);
                case RenameBank c: return Banks.Rename(bank, c.Name, out message);
                case AskReserveForBank c: return Banks.AskWindow(bank, c.Amount, out message);
                case RepayReserveForBank c: return Banks.RepayWindow(bank, c.Amount, out message);
                case BuyBackBank _: return Banks.BuyBack(bank, out message);
                default:
                    message = "This version of the game does not know that action.";
                    return BankOutcome.NotAvailable;
            }
        }

        private static CommandCode CodeOf(BankOutcome outcome)
        {
            switch (outcome)
            {
                case BankOutcome.Done: return CommandCode.Accepted;
                case BankOutcome.NotEnoughMoney: return CommandCode.NotEnoughMoney;
                case BankOutcome.OutOfRange: return CommandCode.OutOfRange;
                default: return CommandCode.NotAvailable;
            }
        }

        // ---- The owner's tools -----------------------------------------------------------------------------------

        private bool FindBank(long number, out Bank bank, out string message)
        {
            Bank? found = _banks == null || number <= 0 || number > int.MaxValue ? null : _banks.Find((int)number);
            bank = found!;
            message = found == null ? "That bank does not exist." : "";
            return found != null;
        }

        private CommandCode ApplyBankRules(SetBankRules command, out string message)
        {
            if (_banks == null) return Deny("This game has no banks.", out message);
            string? problem = _banks.SetRules(command.Lowest, command.Buffer, command.Reserves, command.InsuredLimit, command.Automatic);
            if (problem != null) return Deny(problem, out message, CommandCode.OutOfRange);
            message = "Banks now need capital of " + Percent(command.Lowest + command.Buffer) + " of their risk-weighted assets and " + Percent(command.Reserves) + " of deposits in cash. Savings are insured up to " + command.InsuredLimit.Said + ".";
            Reserve.Say(Today, message);
            return CommandCode.Accepted;
        }

        private CommandCode ApplyBankDecision(DecideBank command, out string message)
        {
            if (!FindBank(command.Bank, out Bank bank, out message)) return CommandCode.NotAvailable;
            string name = bank.Name;
            bool own = command.Step == BankStep.TakeOver || command.Step == BankStep.Rescue || command.Step == BankStep.Close;
            if (own && bank.IsListed) return Deny(name + " belongs to a company on the stock market. Use the tools for companies.", out message);
            switch (command.Step)
            {
                case BankStep.Examine:
                    Banks.ExamineNow(bank, Today);
                    message = bank.Notes[bank.Notes.Count - 1].Text;
                    break;
                case BankStep.StopLending:
                    if (command.Days < 0 || command.Days > 3650) return Deny("Choose up to 3,650 days.", out message, CommandCode.OutOfRange);
                    Banks.StopLending(bank, command.Days, Today);
                    message = command.Days == 0 ? name + " may lend more again." : name + " may not lend more until " + bank.StoppedUntil.Words + ".";
                    break;
                case BankStep.TakeOver:
                    Banks.Hold(bank, true, Today);
                    message = "The Central Bank runs " + name + " until you give it back.";
                    break;
                case BankStep.GiveBack:
                    if (!bank.HeldByHand) return Deny("You did not take over " + name + ".", out message);
                    Banks.Hold(bank, false, Today);
                    message = name + " goes back to its managers as soon as it has enough capital.";
                    break;
                case BankStep.Rescue:
                    if (!Banks.RescueByHand(bank, Today)) return Deny(name + " needs no rescue, or was already rescued.", out message);
                    message = "The Central Bank rescued " + name + ".";
                    break;
                case BankStep.Close:
                    Banks.CloseByHand(bank, Today);
                    message = name + " lost its charter.";
                    break;
                default: return Deny("Choose what happens to " + name + ".", out message);
            }
            HandleBankEvents();
            return CommandCode.Accepted;
        }

        private CommandCode ApplyBankAnswer(DecideBankApplication command, out string message)
        {
            BankApplication? item = _banks?.Applications.Find(other => other.Number == command.Application);
            if (item == null) return Deny("That application has ended.", out message);
            if (command.Approved) Banks.Answer(item, Today);
            else Banks.Refuse(item);
            HandleBankEvents();
            message = command.Approved ? item.WaitsForMoney ? "Yes. It now waits for the money." : "The application for " + item.Name + " is answered." : "No to " + item.Name + ".";
            return CommandCode.Accepted;
        }
    }
}
