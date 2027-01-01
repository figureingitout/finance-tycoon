using System;
using System.Collections.Generic;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Life;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// What the game's owner, admins and moderators can do. They use the same processes that the game uses by itself, so
    /// money always moves from one account to another and every step is in the log.
    /// </summary>
    public sealed partial class GameWorld
    {
        private const string NeedsReason = "Give a reason for that.";
        private static readonly Fix HighestLoanRate = Fix.Ratio(30, 100);
        private bool _byOwner;

        /// <summary>Whether a frozen or suspended account stands in the way.</summary>
        private bool IsStopped(ActorId actor, bool movesMoney, out string message)
        {
            AccountState state = StateOf(actor);
            bool stopped = state == AccountState.Suspended || (state == AccountState.Frozen && movesMoney);
            message = !stopped ? "" : state == AccountState.Suspended ? "Your account is suspended." : "Your account is frozen, so money cannot be moved.";
            return stopped;
        }

        public AccountState StateOf(ActorId actor)
        {
            foreach (long entry in Reserve.Frozen) if (entry / 4 == actor.Value) return (AccountState)(entry % 4);
            return AccountState.Open;
        }

        /// <summary>The most that can be given or lent to a person at once.</summary>
        public static readonly Money MostByHand = Money.FromUnits(100_000_000_000_000);

        /// <summary>The Central Bank gives and lends nothing beyond this fortune. Money is counted in whole cents, which ends at nine times as much, and a fortune must have room to grow.</summary>
        public static readonly Money MostToOwn = Money.FromUnits(10_000_000_000_000_000);
        private const int MonthsOnTrust = 120;

        /// <summary>True for steps that change much at once. Each kind can be used once in a game day.</summary>
        public static bool IsHeavy(Command action) =>
            action is SetBaseRate || action is SetTaxRate || action is TriggerMacroShock || (action is OwnerCommand own && own.IsHeavy);

        private CommandCode ApplyOwner(ActorId actor, OwnerAction command, out string message)
        {
            Role role = _actors.RoleOf(actor);
            Command? action = command.Action;
            bool allowed = role == Role.Owner || (role == Role.Admin && !(action is GrantRole)) || (role == Role.Moderator && action is SetAccountState);
            if (!allowed)
            {
                message = role == Role.Admin ? "Only the owner can hand out rights." : "Only the game's owner can do that.";
                return CommandCode.NotAllowed;
            }
            if (command.Reason < OwnerReason.Stability || command.Reason > OwnerReason.Test)
            {
                message = NeedsReason;
                return CommandCode.OutOfRange;
            }
            if (action == null)
            {
                message = "This version of the game does not know that action.";
                return CommandCode.UnknownCommand;
            }
            if (IsHeavy(action) && UsedToday(action.Kind))
            {
                message = "This was already used in the last game day. Wait until a day has passed.";
                return CommandCode.NotAvailable;
            }
            CommandCode code;
            _byOwner = true;
            try
            {
                code = Apply(action, out message);
            }
            finally
            {
                _byOwner = false;
            }
            if (code != CommandCode.Accepted) return code;
            Reserve.OwnerActed = true;
            if (HasMarket) AnnounceCompanies();
            return code;
        }

        private bool UsedToday(string kind)
        {
            for (int i = _log.Count - 1; i >= 0 && _clock.Tick - _log[i].Tick < GameClock.TicksPerDay; i--)
            {
                if (_log[i].Code == CommandCode.Accepted && _log[i].Command is OwnerAction last && last.Action!.Kind == kind && IsHeavy(last.Action)) return true;
            }
            return false;
        }

        private CommandCode Apply(Command action, out string message)
        {
            switch (action)
            {
                case SetBaseRate c: return Say(ApplyBaseRate(GameOwner, c, out message), "The Central Bank sets the base rate to " + Percent(c.Rate) + ".");
                case SetRatePolicy c: return ApplyPolicy(GameOwner, c, out message);
                case TriggerMacroShock c: return ApplyShock(GameOwner, c, out message);
                case SetTaxRate c: return Say(ApplyTaxRate(GameOwner, c, out message), "The government changes a tax: " + TaxName(c.Tax, c.Bracket) + " is now " + Percent(c.Rate) + ".");
                case SetBondGoal c: return ApplyBondGoal(c, out message);
                case LendByHand c: return ApplyLoan(c, out message);
                case CallLoan c: return ApplyCall(c, out message);
                case SetBankRules c: return ApplyBankRules(c, out message);
                case DecideBank c: return ApplyBankDecision(c, out message);
                case DecideBankApplication c: return ApplyBankAnswer(c, out message);
                case SetCreditStop c: return ApplyCreditStop(c, out message);
                case DecideCompany c: return ApplyDecision(c, out message);
                case RenameCompany c: return ApplyRename(c, out message);
                case SetLaunchApproval c:
                    Reserve.ApprovesLaunches = c.Needed;
                    if (!c.Needed) Reserve.Approved.Clear();
                    message = c.Needed ? "New companies now need your yes. Without it they keep taking bids and do not start to trade." : "New companies join the stock market by themselves again.";
                    return CommandCode.Accepted;
                case DecideLaunch c: return ApplyLaunchDecision(c, out message);
                case StopMakers c: return ApplyStop(c, out message);
                case StartEvent c: return ApplyStartEvent(c, out message);
                case NoteRollback c:
                    message = "The world went back from " + c.From.Words + " to " + Today.Words + ".";
                    return CommandCode.Accepted;
                case SetAccountState c: return FindPerson(c.Person, out Person person, out message) ? ApplyState(person, c, out message) : CommandCode.UnknownActor;
                case CorrectScore c: return FindPerson(c.Person, out person, out message) ? ApplyCorrection(person, c, out message) : CommandCode.UnknownActor;
                case GiveMoney c: return FindPerson(c.Person, out person, out message) ? ApplyGift(person, c, out message) : CommandCode.UnknownActor;
                case TakeBack c: return FindPerson(c.Person, out person, out message) ? ApplyTakeBack(person, c, out message) : CommandCode.UnknownActor;
                case AgeFamily c: return FindPerson(c.Person, out person, out message) ? ApplyAging(person, c, out message) : CommandCode.UnknownActor;
                case GrantRole c: return FindPerson(c.Person, out person, out message) ? ApplyRole(person, c, out message) : CommandCode.UnknownActor;
                default:
                    message = "That is not one of the owner's tools.";
                    return CommandCode.UnknownCommand;
            }
        }

        private CommandCode Say(CommandCode code, string notice)
        {
            if (code == CommandCode.Accepted) Reserve.Say(Today, notice);
            return code;
        }

        public static string TaxName(Tax.TaxRateKind tax, int bracket)
        {
            switch (tax)
            {
                case Tax.TaxRateKind.Income: return "income tax bracket " + (bracket + 1);
                case Tax.TaxRateKind.LongTermGains: return "tax on long-held gains, bracket " + (bracket + 1) + ",";
                case Tax.TaxRateKind.LocalIncome: return "local income tax";
                case Tax.TaxRateKind.SocialSecurity: return "social security tax";
                case Tax.TaxRateKind.Medicare: return "health insurance tax";
                case Tax.TaxRateKind.ExtraMedicare: return "extra health insurance tax on high pay";
                case Tax.TaxRateKind.Sales: return "sales tax";
                case Tax.TaxRateKind.Corporate: return "tax on company profit";
                case Tax.TaxRateKind.Estate: return "estate and gift tax";
                default: return "property tax";
            }
        }

        private bool FindPerson(ActorId actor, out Person person, out string message)
        {
            bool found = _actors.Exists(actor) && _life.IsPerson(actor);
            person = found ? _life.PersonOf(actor) : null!;
            message = found ? "" : "That person does not exist.";
            return found;
        }

        private bool FindCompany(string id, out Company company, out string message)
        {
            Company? found = HasMarket ? Companies.Find(id) : null;
            company = found!;
            message = found == null ? "That company is not on the stock market." : "";
            return found != null;
        }

        // ---- Central Bank ----------------------------------------------------------------------------------

        private CommandCode ApplyBondGoal(SetBondGoal command, out string message)
        {
            if (command.Goal < Fix.Zero || command.Goal > MostExtraBonds)
            {
                message = "The Central Bank can hold up to " + Percent(MostExtraBonds) + " of a year's output in bonds beyond the usual.";
                return CommandCode.OutOfRange;
            }
            Reserve.Automatic = command.Automatic;
            if (command.Automatic)
            {
                message = "The Central Bank decides about bonds and loans in hard times by itself again.";
                return CommandCode.Accepted;
            }
            Reserve.Goal = command.Goal;
            _macro.SetExtraBonds(ExtraBonds, Reserve.Goal);
            Reserve.Say(Today, command.Goal > Fix.Zero ? "The Central Bank buys bonds with new money, up to " + Percent(command.Goal) + " of a year's output." : "The Central Bank stops buying bonds. The extra ones it holds are paid back over the next years.");
            message = "The goal is set. The Central Bank moves toward it a little each month, and no longer changes it by itself.";
            return CommandCode.Accepted;
        }

        private CommandCode ApplyLoan(LendByHand command, out string message)
        {
            if (command.Rate < Fix.Zero || command.Rate > HighestLoanRate)
            {
                message = "The interest rate must be between 0% and " + Percent(HighestLoanRate) + ".";
                return CommandCode.OutOfRange;
            }
            switch (command.To)
            {
                case BorrowerKind.Company:
                    Company? company = HasMarket && command.Borrower >= 0 && command.Borrower <= int.MaxValue ? Companies.At((int)command.Borrower) : null;
                    if (company == null || company.State != CompanyState.Listed || company.InCourt) return Deny("That company cannot get a loan now.", out message);
                    if (company.Debt <= Money.Zero) return Deny("It has no debt that the loan could pay off.", out message);
                    if (command.Amount <= Money.Zero || command.Amount > company.Debt) return Most(company.Debt, out message);
                    Lend(company, command.Amount, command.Rate);
                    message = "The Central Bank lent " + company.Settings.Name + " " + command.Amount.Said + ".";
                    return CommandCode.Accepted;

                case BorrowerKind.Firm:
                    Firm? firm = _firms == null || command.Borrower <= 0 || command.Borrower > int.MaxValue ? null : Firms.Find((int)command.Borrower);
                    if (firm == null || firm.Owner == null) return Deny("That business has no owner to lend to.", out message);
                    Money most = Firms.EmergencyOffer(firm).Most;
                    if (most <= Money.Zero) return Deny("It has nothing left that could stand behind a loan.", out message);
                    if (command.Amount <= Money.Zero || command.Amount > most) return Most(most, out message);
                    message = Lend(firm, command.Amount, command.Rate);
                    TellOwner(firm, NoticeKind.Info, message, command.Amount);
                    return CommandCode.Accepted;

                case BorrowerKind.Person:
                    if (!FindPerson(new ActorId(command.Borrower), out Person person, out message)) return CommandCode.UnknownActor;
                    if (command.Lot < 0) return LendOnTrust(person, command.Amount, command.Rate, out message);
                    Holding? holding = HasEstate ? Estate.Find(command.Lot) : null;
                    if (holding == null || holding.Owner != person.Actor) return Deny("That person does not own that lot.", out message);
                    if (holding.Loan != 0 || Estate.AuctionOf(holding.Lot) != null || JobOn(holding.Lot) != null || person.Credit.Filing) return Deny("There is already a loan on that lot, or its future is being settled.", out message);
                    most = MostOnLot(holding);
                    if (command.Amount <= Money.Zero || command.Amount > most) return Most(most, out message);
                    message = Lend(person, holding, command.Amount, command.Rate, AddressOf(holding));
                    TellAbout(holding, NoticeKind.Income, message);
                    return CommandCode.Accepted;

                case BorrowerKind.Bank:
                    if (!FindBank(command.Borrower, out Bank bank, out message)) return CommandCode.NotAvailable;
                    most = Banks.WindowRoom(bank);
                    if (most <= Money.Zero) return Deny("It has nothing left that could stand behind a loan.", out message);
                    if (command.Amount <= Money.Zero || command.Amount > most) return Most(most, out message);
                    _ledger.Transfer(MoneyIssuer, OutsideAccount, command.Amount);
                    AddLoan(BorrowerKind.Bank, bank.Number, bank.Name, command.Amount, command.Rate, WindowMonths, false);
                    Banks.TakeWindowLoan(bank, command.Amount, command.Rate);
                    message = "The Central Bank lent " + bank.Name + " " + command.Amount.Said + " at " + Percent(command.Rate) + ".";
                    Reserve.Say(Today, message);
                    TellBank(bank, NoticeKind.Info, message, command.Amount);
                    return CommandCode.Accepted;

                default: return Deny("Choose who gets the loan.", out message);
            }
        }

        /// <summary>A loan to a person with nothing behind it. It is paid back each month like any other.</summary>
        private CommandCode LendOnTrust(Person person, Money amount, Fix rate, out string message)
        {
            if (person.Credit.Filing) return Deny("A court is settling this person's debts.", out message);
            if (amount < Money.FromUnits(1) || amount > MostByHand) return Most(MostByHand, out message);
            if (TooRichFor(person, amount, out message)) return CommandCode.OutOfRange;
            _ledger.Transfer(MoneyIssuer, OutsideAccount, amount);
            int account = _life.OpenBankLoan(person, "Loan from the Central Bank", amount, rate, MonthsOnTrust, Today);
            AddLoan(BorrowerKind.Person, person.Actor.Value, _actors.NameOf(person.Actor), amount, rate, MonthsOnTrust, false, account);
            message = "The Central Bank lent " + _actors.NameOf(person.Actor) + " " + amount.Said + " at " + Percent(rate) + ", paid back over " + MonthsOnTrust / 12 + " years.";
            Tell(person.Actor, NoticeKind.Income, "The Central Bank lent you " + amount + " at " + Percent(rate) + ". You pay it back over " + MonthsOnTrust / 12 + " years.", NoticeTopic.Debts, amount);
            return CommandCode.Accepted;
        }

        /// <summary>Counts what is owned without what is owed, so that loans cannot go around it.</summary>
        private bool TooRichFor(Person person, Money amount, out string message)
        {
            Money has = NetWorthOf(person) + _life.AllOwed(person, Today);
            bool tooRich = has > MostToOwn - amount;
            message = tooRich ? "The Central Bank stops at a fortune of " + MostToOwn.Said + ". Beyond that the game could no longer count every cent." : "";
            return tooRich;
        }

        private CommandCode ApplyGift(Person person, GiveMoney command, out string message)
        {
            if (command.Amount < Money.FromUnits(1) || command.Amount > MostByHand) return Most(MostByHand, out message);
            if (TooRichFor(person, command.Amount, out message)) return CommandCode.OutOfRange;
            _ledger.Transfer(MoneyIssuer, person.Cash, command.Amount);
            Tell(person.Actor, NoticeKind.Income, "The Central Bank gave you " + command.Amount + ".", NoticeTopic.Other, command.Amount);
            message = "Gave " + command.Amount.Said + " to " + _actors.NameOf(person.Actor) + ".";
            return CommandCode.Accepted;
        }

        private static CommandCode Deny(string why, out string message, CommandCode code = CommandCode.NotAvailable)
        {
            message = why;
            return code;
        }

        private static CommandCode Most(Money most, out string message) => Deny("Enter an amount up to " + most + ".", out message, CommandCode.OutOfRange);

        private CommandCode ApplyCall(CallLoan command, out string message)
        {
            ReserveLoan? loan = Reserve.Loans.Find(item => item.Number == command.Loan);
            if (loan == null) return Deny("That loan is already paid back.", out message);
            switch (loan.Kind)
            {
                case BorrowerKind.Company:
                    Company? company = Companies.At((int)loan.Borrower);
                    if (company == null || company.InCourt || company.State != CompanyState.Listed) return Deny("Its future is being settled.", out message);
                    Companies.RepayNow(company);
                    message = loan.Name + " pays back " + loan.Left.Said + " with money from ordinary lenders.";
                    Reserve.Say(Today, "The Central Bank wants its money back from " + loan.Name + ".");
                    return CommandCode.Accepted;

                case BorrowerKind.Firm:
                    Firm firm = Firms.Find((int)loan.Borrower)!;
                    Firms.CallEmergency(firm, Today);
                    message = loan.Name + " must pay back " + loan.Left + " now.";
                    TellOwner(firm, NoticeKind.Urgent, "The Central Bank wants its " + loan.Left + " back from " + firm.Name + " now. What the business cannot pay is an unpaid bill.");
                    HandleFirmEvents();
                    return CommandCode.Accepted;

                case BorrowerKind.Bank:
                    if (!FindBank(loan.Borrower, out Bank bank, out message)) return CommandCode.NotAvailable;
                    Money got = Banks.CallWindow(bank);
                    message = loan.Name + " paid back " + got.Said + (bank.Emergency > Money.Zero ? " and still owes " + bank.Emergency.Said + ", because it has no more cash or bonds to spare." : ".");
                    TellBank(bank, NoticeKind.Urgent, "The Central Bank wanted its money back. " + message);
                    return CommandCode.Accepted;

                default:
                    Person person = _life.PersonOf(new ActorId(loan.Borrower));
                    Credit.CreditAccount? account = person.Credit.Find(loan.Account);
                    if (account == null) return Deny("That loan is already paid back.", out message);

                    // Nobody can pay a whole loan at once. A third each month is a hard call that can still be met.
                    account.Payment = Money.Max(account.Payment, Money.FromCents(account.Balance.Cents / 3 + 1));
                    message = loan.Name + " must pay back " + loan.Left + " within about three months.";
                    Tell(person.Actor, NoticeKind.Urgent, "The Central Bank wants its loan back. You now pay " + account.Payment + " a month until it is gone.", NoticeTopic.Debts);
                    return CommandCode.Accepted;
            }
        }

        private CommandCode ApplyCreditStop(SetCreditStop command, out string message)
        {
            string? name = NameOf(command.To, command.Borrower);
            if (name == null) return Deny("That borrower does not exist.", out message);
            long key = Reserve.KeyOf(command.To, command.Borrower);
            Reserve.Refused.Remove(key);
            if (command.Stopped) Reserve.Refused.Add(key);
            message = command.Stopped ? "The Central Bank no longer lends to " + name + "." : "The Central Bank lends to " + name + " again.";
            return CommandCode.Accepted;
        }

        private string? NameOf(BorrowerKind kind, long borrower)
        {
            if (borrower < 0 || borrower > int.MaxValue) return null;
            switch (kind)
            {
                case BorrowerKind.Company: return HasMarket ? Companies.At((int)borrower)?.Settings.Name : null;
                case BorrowerKind.Firm: return _firms?.Find((int)borrower)?.Name;
                case BorrowerKind.Bank: return _banks?.Find((int)borrower)?.Name;
                case BorrowerKind.Person: return FindPerson(new ActorId(borrower), out _, out _) ? _actors.NameOf(new ActorId(borrower)) : null;
                default: return null;
            }
        }

        // ---- Companies -------------------------------------------------------------------------------------

        private CommandCode ApplyDecision(DecideCompany command, out string message)
        {
            if (!FindCompany(command.Company, out Company company, out message)) return CommandCode.NotAvailable;
            string name = company.Settings.Name;
            if (company.State != CompanyState.Listed || company.InCourt) return Deny("The future of " + name + " is already being settled.", out message);
            switch (command.Step)
            {
                case CompanyStep.Rescue:
                    if (company.Rating < CreditRating.B) return Deny(name + " can pay its debts, so it needs no rescue.", out message);
                    BeginRescue(company);
                    message = "The rescue of " + name + " is announced and takes effect on " + company.CourtUntil.Words + ".";
                    return CommandCode.Accepted;

                case CompanyStep.Reorganize:
                    if (company.Debt <= Money.Zero) return Deny(name + " has no debt that a court could cut.", out message);
                    BeginReorganization(company);
                    message = name + " is in bankruptcy court until " + company.CourtUntil.Words + ".";
                    return CommandCode.Accepted;

                case CompanyStep.Close:
                    if (HasBonds(company)) return Deny("People trade the bonds of " + name + ", so it can go to court or be rescued but not be closed.", out message);
                    BeginClosing(company);
                    message = name + " is being closed. Its shares trade until " + company.Ends.Words + ".";
                    return CommandCode.Accepted;

                case CompanyStep.Delist:
                    if (HasBonds(company)) return Deny("People trade the bonds of " + name + ", so it cannot leave the exchange.", out message);
                    if (OfferFor(company.Listing) is TakeoverOffer offer) End(offer, company, name + " leaves the exchange, so your offer has ended.");
                    if (company.Emergency > Money.Zero) Companies.RepayNow(company);
                    long price = Markets.Exchange.RoundPrice(Exchange.Listings[company.Listing].Last);
                    GameDate ends = Today.AddDays(DaysToPay).NextWorkday();
                    Companies.BeginToBeBought(company, null, price, ends, Today);
                    _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.Decision, Fix.Zero, name + " must leave the exchange. Its shareholders get " + Dollars(price) + " for each share on " + ends.Words));
                    Reserve.Say(Today, name + " must leave the exchange. Its shareholders get the last price.");
                    if (PlayerHolds(company.Listing)) Tell(Player, NoticeKind.Info, name + " leaves the exchange. You get " + Dollars(price) + " for each share on " + ends.Words + ".", NoticeTopic.Orders, Money.Zero, company.Listing);
                    message = name + " leaves the exchange on " + ends.Words + ".";
                    return CommandCode.Accepted;

                default: return Deny("Choose what happens to " + name + ".", out message);
            }
        }

        private CommandCode ApplyRename(RenameCompany command, out string message)
        {
            if (!FindCompany(command.Company, out Company company, out message)) return CommandCode.NotAvailable;
            if (command.Name.Trim() != command.Name || command.Name.Length < 2 || command.Name.Length > RenameCompany.LongestName || !IsPlain(command.Name))
                return Deny("A name has 2 to " + RenameCompany.LongestName + " letters, numbers, spaces or simple signs.", out message, CommandCode.OutOfRange);
            if (!IsTicker(command.Ticker)) return Deny("A ticker has 1 to 5 capital letters.", out message, CommandCode.OutOfRange);
            if (command.Ticker != company.Settings.Ticker && IsNameTaken(command.Ticker)) return Deny("Another company already uses the ticker " + command.Ticker + ".", out message);
            string old = company.Settings.Name;
            Companies.Rename(company, command.Name, command.Ticker);
            foreach (ReserveLoan loan in Reserve.Loans) if (loan.Kind == BorrowerKind.Company && loan.Borrower == company.Listing) loan.Name = command.Name;
            _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.Decision, Fix.Zero, old + " is now called " + command.Name));
            message = old + " is now called " + command.Name + ".";
            return CommandCode.Accepted;
        }

        private static bool IsPlain(string text)
        {
            foreach (char letter in text) if (letter < ' ' || (letter > '~' && !char.IsLetter(letter)) || letter == '<' || letter == '>') return false;
            return true;
        }

        private CommandCode ApplyLaunchDecision(DecideLaunch command, out string message)
        {
            Launch? launch = _launches.Find(item => item.Number == command.Launch);
            if (launch == null) return Deny("That company is not taking bids.", out message);
            string name = launch.Settings.Name;
            Reserve.Approved.Remove(launch.Number);
            if (command.Approved)
            {
                Reserve.Approved.Add(launch.Number);
                message = name + " may join the stock market.";
                return CommandCode.Accepted;
            }
            _launches.Remove(launch);
            CallOff(launch, ". It was not allowed to join the exchange");
            Firm? firm = launch.Firm == 0 ? null : _firms?.Find(launch.Firm);
            if (firm?.Owner != null) TellOwner(firm, NoticeKind.Urgent, name + " was not allowed to join the exchange, so it stays private.");
            message = name + " does not join the stock market.";
            return CommandCode.Accepted;
        }

        private CommandCode ApplyStop(StopMakers command, out string message)
        {
            int good = _goods == null ? -1 : Goods.Settings.Find(command.Good);
            int region = _goods == null ? -1 : Goods.Settings.Regions.FindIndex(item => item.Id == command.Region);
            if (good < 0 || region < 0) return Deny("That good or region does not exist.", out message);
            if (command.Share < Fix.Zero || command.Share > Fix.Ratio(90, 100) || command.Days < 1 || command.Days > 180)
                return Deny("Stop up to 90% of the makers for 1 to 180 days.", out message, CommandCode.OutOfRange);
            GoodsNews news = Goods.StopMakers(good, region, command.Share, Today.AddDays(command.Days));
            if (command.Share > Fix.Zero) _events.Add(new GameEvent(_clock.Tick, Today, GameEventKind.GoodsNews, default, -1, "", default, default, news));
            string what = Goods.Settings.Goods[good].Name.ToLowerInvariant() + " in the " + Goods.Settings.Regions[region].Name;
            message = command.Share > Fix.Zero ? Percent(command.Share) + " of the makers of " + what + " stand still for " + command.Days + " days." : "The makers of " + what + " work again.";
            return CommandCode.Accepted;
        }

        // ---- People ----------------------------------------------------------------------------------------

        private CommandCode ApplyState(Person person, SetAccountState command, out string message)
        {
            if (command.State < AccountState.Open || command.State > AccountState.Suspended) return Deny("Choose what the account can still do.", out message, CommandCode.OutOfRange);
            Reserve.Frozen.RemoveAll(entry => entry / 4 == person.Actor.Value);
            if (command.State != AccountState.Open) Reserve.Frozen.Add(person.Actor.Value * 4 + (long)command.State);
            string what = command.State == AccountState.Open ? "open again" : command.State == AccountState.Frozen ? "frozen, so money cannot be moved" : "suspended";
            Tell(person.Actor, command.State == AccountState.Open ? NoticeKind.Info : NoticeKind.Urgent, "Your account is " + what + ".", NoticeTopic.Other);
            message = "The account of " + _actors.NameOf(person.Actor) + " is " + what + ".";
            return CommandCode.Accepted;
        }

        private CommandCode ApplyCorrection(Person person, CorrectScore command, out string message)
        {
            if (command.Points < -CorrectScore.Most || command.Points > CorrectScore.Most) return Deny("Add or take off up to " + CorrectScore.Most + " points.", out message, CommandCode.OutOfRange);
            int before = _life.ScoreOf(person, Today).Value;
            person.Credit.Correction = command.Points;
            int now = _life.ScoreOf(person, Today).Value;
            message = "The credit score of " + _actors.NameOf(person.Actor) + " goes from " + before + " to " + now + ".";
            if (now != before) Tell(person.Actor, NoticeKind.Info, "Your credit score was corrected from " + before + " to " + now + ".", NoticeTopic.Debts);
            return CommandCode.Accepted;
        }

        private CommandCode ApplyTakeBack(Person person, TakeBack command, out string message)
        {
            Money has = _ledger.Get(person.Cash).Balance;
            if (command.Amount <= Money.Zero || command.Amount > has) return Deny("There is " + has + " in that bank account.", out message, CommandCode.OutOfRange);
            _ledger.Transfer(person.Cash, GovernmentCash, command.Amount);
            Tell(person.Actor, NoticeKind.Urgent, command.Amount + " was taken from your bank account, because it should never have been there.", NoticeTopic.Other, -command.Amount);
            message = "Took " + command.Amount + " from " + _actors.NameOf(person.Actor) + ".";
            return CommandCode.Accepted;
        }

        private CommandCode ApplyRole(Person person, GrantRole command, out string message)
        {
            if (command.Role != Role.Player && command.Role != Role.Moderator && command.Role != Role.Admin) return Deny("Choose player, moderator or admin.", out message, CommandCode.OutOfRange);
            _actors.SetRole(person.Actor, command.Role);
            message = _actors.NameOf(person.Actor) + " is now " + (command.Role == Role.Player ? "a player" : command.Role == Role.Moderator ? "a moderator" : "an admin") + ".";
            return CommandCode.Accepted;
        }
    }
}
