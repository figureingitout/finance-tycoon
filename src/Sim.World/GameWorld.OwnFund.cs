using System;
using System.Collections.Generic;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// Hedge funds that people start themselves. The founder decides about every order. Clients come after good months and
    /// leave after bad ones. The founder earns a fee on the clients' money and a part of what they gain.
    /// </summary>
    public sealed partial class GameWorld
    {
        /// <summary>In orders this number stands for the hedge fund, where a business has its own number.</summary>
        public const int FundNumber = -1;
        private const int LongestFundName = 30, MonthsUntilClients = 3, DaysToPayOut = 14, DaysUntilAllGoes = 45, DaysBetweenFunds = 365;
        private static readonly Fix ClientsLeaveFrom = Fix.Ratio(15, 100), Month = Fix.Ratio(1, 12);
        private static readonly Money HardlyAnything = Money.FromUnits(100);

        private readonly List<OwnFund> _ownFunds = new List<OwnFund>();
        private GameDate _lastFundEnded;

        public bool MayHaveFunds => Settings.Investors != null && HasMarket;
        public OwnFundSettings FundRules => Settings.Investors!.Own;
        public OwnFund? FundOf(ActorId person) => _ownFunds.Find(fund => fund.Owner == person);
        private OwnFund? FundBehind(ActorId actor) => _ownFunds.Find(fund => fund.Actor == actor);

        private void SyncOwnFunds(StateSync s)
        {
            _lastFundEnded = s.Value("last_ended", _lastFundEnded);
            s.List("funds", _ownFunds, OwnFund.Sync);
        }

        // ---- What it is worth ------------------------------------------------------------------------------

        /// <summary>What the fund would have if it closed everything now. Never below zero, because nobody in it owes more than they put in.</summary>
        public Money WorthOf(OwnFund fund) => Money.Max(Money.Zero, Broker.Equity(Broker.AccountOf(fund.Actor)!));

        /// <summary>The founder's own part.</summary>
        public Money StakeIn(OwnFund fund) => PartOfFund(fund, fund.Mine);
        public Money ClientsMoney(OwnFund fund) => PartOfFund(fund, fund.Units - fund.Mine);

        private Money PartOfFund(OwnFund fund, long units) => fund.Units <= 0 ? Money.Zero : Money.FromCents(WideMath.MulDiv(WorthOf(fund).Cents, units, fund.Units));
        private Fix FounderPart(OwnFund fund) => fund.Units <= 0 ? Fix.One : Fix.Ratio(fund.Mine, fund.Units);
        private Money FundStake(Person person) => FundOf(person.Actor) is OwnFund fund ? StakeIn(fund) : Money.Zero;

        /// <summary>What office, staff and data cost in a month.</summary>
        public Money FundCosts(OwnFund fund) => FundRules.Staff * _macro.PriceLevel + WorthOf(fund) * FundRules.StaffPart * Month;

        /// <summary>The founder must leave this much in the fund while others have money in it.</summary>
        public Money FounderKeeps(OwnFund fund) => fund.Units > fund.Mine ? FundRules.LeastMoney : Money.Zero;

        // ---- What the founder can do -----------------------------------------------------------------------

        /// <summary>Why this person cannot start a hedge fund, or empty.</summary>
        public string WhyNoFund(Person person)
        {
            if (!MayHaveFunds) return "There are no hedge funds in this world.";
            if (FundOf(person.Actor) != null) return "You already have a hedge fund.";
            if (person.IsMinor) return "You can do that when you are 18.";
            if (person.Credit.Filing) return "Not while you are going through bankruptcy.";
            if (_lastFundEnded.DayNumber > 0 && Today < _lastFundEnded.AddDays(DaysBetweenFunds)) return "Your last fund ended not long ago. You can start another one from " + _lastFundEnded.AddDays(DaysBetweenFunds).Words + ".";
            if (NetWorthOf(person) < FundRules.LeastWorth) return "You need a net worth of " + FundRules.LeastWorth.Said + ". Clients want a founder who has made money before.";
            return "";
        }

        /// <summary>Until then the founder may choose what to sell for clients who want out. After that the broker does.</summary>
        public GameDate PayClientsBy(OwnFund fund) => fund.AskedOn.AddDays(DaysToPayOut);

        public Money FundSetup => FundRules.Setup * _macro.PriceLevel;

        private CommandCode ApplyToFund(Person person, FundCommand command, out string message)
        {
            CommandCode code;
            if (command is StartFund start) code = Start(person, start, out message);
            else
            {
                OwnFund? fund = FundOf(person.Actor);
                if (fund == null) return Deny("You do not have a hedge fund.", out message);
                if (fund.IsClosing) return Deny(fund.Name + " is closing. Its shares are being sold.", out message);
                switch (command)
                {
                    case MoveFundMoney move: code = Move(person, fund, move, out message); break;
                    case SetFundClients set:
                        fund.TakesClients = set.Welcome;
                        message = set.Welcome ? "New clients are welcome again." : "Nobody new can put money in. Clients who are there may stay.";
                        code = CommandCode.Accepted;
                        break;
                    case CloseFund _:
                        BeginToClose(fund);
                        message = FundOf(person.Actor) == null ? fund.Name + " is closed." : fund.Name + " is closing. Everything is being sold, and then everyone gets their part. This can take a few trading days.";
                        code = CommandCode.Accepted;
                        break;
                    default: return Deny("This version of the game does not know that action.", out message, CommandCode.UnknownCommand);
                }
            }
            HandleBrokerEvents();
            AnnounceNotices();
            return code;
        }

        private CommandCode Start(Person person, StartFund command, out string message)
        {
            message = WhyNoFund(person);
            if (message.Length > 0) return CommandCode.NotAvailable;
            string name = command.Name;
            if (name.Trim() != name || name.Length < 2 || name.Length > LongestFundName || !IsPlain(name)) return Deny("Choose a name of 2 to " + LongestFundName + " letters.", out message, CommandCode.OutOfRange);
            if (Settings.Investors!.Funds.Exists(fund => fund.Name == name)) return Deny("There is a hedge fund with that name.", out message);
            if (command.Amount < FundRules.LeastMoney) return Deny("Put in at least " + FundRules.LeastMoney.Said + " of your own money.", out message, CommandCode.InvalidAmount);
            Money setup = FundSetup, cash = _ledger.Get(person.Cash).Balance;
            if (command.Amount > cash - setup) return Deny("That needs " + (command.Amount + setup) + " in the bank, with " + setup + " for lawyers. You have " + cash + ".", out message, CommandCode.NotEnoughMoney);
            _ledger.Transfer(person.Cash, OutsideAccount, setup);
            _taxes.FileOf(person.Actor).Year.BusinessCosts += setup;
            ActorId actor = _actors.Add(name, Role.Ai);
            AccountId account = _ledger.Open(actor, AccountKind.Brokerage);
            _ledger.Transfer(person.Cash, account, command.Amount);
            Broker.SetMargin(_broker!.Open(actor, account), true);
            _ownFunds.Add(new OwnFund { Owner = person.Actor, Actor = actor, Account = account, Name = name, Since = Today, Units = command.Amount.Cents, Mine = command.Amount.Cents });
            message = name + " is open with " + command.Amount + ". Pick it on the order page to trade for it.";
            return CommandCode.Accepted;
        }

        private CommandCode Move(Person person, OwnFund fund, MoveFundMoney command, out string message)
        {
            if (command.Amount <= Money.Zero) return Deny("Enter an amount above $0.00.", out message, CommandCode.InvalidAmount);
            BrokerAccount account = Broker.AccountOf(fund.Actor)!;
            if (command.Into)
            {
                Money cash = _ledger.Get(person.Cash).Balance;
                if (command.Amount > cash) return Deny("You have " + cash + " in the bank.", out message, CommandCode.NotEnoughMoney);
                long units = UnitsFor(fund, command.Amount);
                if (units <= 0) return Deny("The fund has nothing left.", out message);
                _ledger.Transfer(person.Cash, fund.Account, command.Amount);
                fund.Units = checked(fund.Units + units);
                fund.Mine += units;
                Broker.CashMoved(account);
                message = "You put " + command.Amount + " into " + fund.Name + ".";
                return CommandCode.Accepted;
            }
            Money stake = StakeIn(fund), keep = FounderKeeps(fund), free = Broker.FreeCash(account);
            if (command.Amount > stake - keep) return Deny(keep > Money.Zero ? "Your part is " + stake + ". Leave at least " + keep + " in while clients are there." : "Your part is " + stake + ".", out message, CommandCode.NotEnoughMoney);
            if (command.Amount > free - fund.Asked) return Deny("The fund has " + Money.Max(Money.Zero, free - fund.Asked) + " free. Sell something first.", out message, CommandCode.NotEnoughMoney);
            fund.Mine -= TakeUnits(fund, command.Amount, fund.Mine);
            _ledger.Transfer(fund.Account, person.Cash, command.Amount);
            Broker.CashMoved(account);
            message = "You took " + command.Amount + " out of " + fund.Name + ".";
            return CommandCode.Accepted;
        }

        private long UnitsFor(OwnFund fund, Money amount)
        {
            Money worth = WorthOf(fund);
            return worth <= Money.Zero || fund.Units <= 0 ? 0 : WideMath.MulDiv(amount.Cents, fund.Units, worth.Cents);
        }

        /// <summary>Takes the units for an amount out of the fund, but no more than somebody has. The caller takes them from whoever it is.</summary>
        private long TakeUnits(OwnFund fund, Money amount, long most)
        {
            long units = Math.Min(most, UnitsFor(fund, amount));
            fund.Units -= units;
            return units;
        }

        // ---- What happens by itself ------------------------------------------------------------------------

        /// <summary>Once a day, before trading starts.</summary>
        private void StepOwnFunds()
        {
            for (int i = _ownFunds.Count - 1; i >= 0; i--)
            {
                OwnFund fund = _ownFunds[i];
                BrokerAccount account = Broker.AccountOf(fund.Actor)!;
                CountDollar(fund);
                if (fund.IsClosing)
                {
                    if (account.State != MarginState.Selling && !Broker.IsEmpty(account)) Broker.CloseEverything(account);
                    if (Broker.IsEmpty(account) && account.State != MarginState.Selling) End(fund);
                    continue;
                }
                if (account.State != MarginState.Selling && Broker.IsEmpty(account) && WorthOf(fund) < HardlyAnything)
                {
                    TellFounder(fund, NoticeKind.Urgent, fund.Name + " has lost everything and is closed. You owe nothing for it.");
                    End(fund);
                    continue;
                }
                if (Today.Day == 1) MonthOf(fund, account);
                PayClients(fund, account);
            }
        }

        private void CountDollar(OwnFund fund) => fund.Dollar = fund.Units <= 0 ? Fix.Zero : Fix.Ratio(WorthOf(fund).Cents, fund.Units);

        private void MonthOf(OwnFund fund, BrokerAccount account)
        {
            Person founder = _life.PersonOf(fund.Owner);
            Tax.TaxYear year = _taxes.FileOf(fund.Owner).Year;

            // The fee for a month. Without free money it stays in the fund, as part of what the founder has in it.
            Money fee = ClientsMoney(fund) * FundRules.Fee * Month;
            if (fee > Money.Zero)
            {
                long units = Math.Min(fund.Units - fund.Mine, UnitsFor(fund, fee));
                if (Broker.FreeCash(account) - fund.Asked >= fee)
                {
                    fund.Units -= units;
                    _ledger.Transfer(fund.Account, founder.Cash, fee);
                    Broker.CashMoved(account);
                }
                else fund.Mine += units;
                year.BusinessIncome += fee;
                fund.Fees += fee;
            }
            Money costs = FundCosts(fund);
            _life.PayBill(founder, "Office and staff of " + fund.Name, costs, Today, _notices);
            year.BusinessCosts += costs;
            fund.Costs += costs;
            if (Today.Month == 1) TakeCut(fund, year);
            fund.Months.Add(fund.Dollar.Raw);
            if (fund.Months.Count > OwnFund.MonthsKept) fund.Months.RemoveAt(0);
            MoveClients(fund, founder, account);
        }

        /// <summary>On New Year's Day the founder gets a part of what clients gained above the best there ever was.</summary>
        private void TakeCut(OwnFund fund, Tax.TaxYear year)
        {
            if (fund.Dollar <= fund.Best) return;
            Money cut = ClientsMoney(fund) * (Fix.One - fund.Best / fund.Dollar) * FundRules.Cut;
            fund.Best = fund.Dollar;
            if (cut <= Money.Zero) return;
            fund.Mine += Math.Min(fund.Units - fund.Mine, UnitsFor(fund, cut));
            year.LongGains += cut;
            fund.Cuts += cut;
            TellFounder(fund, NoticeKind.Income, "Your clients gained in " + (Today.Year - 1) + ", and your cut is " + cut + ". It was added to your own part of " + fund.Name + ".", cut);
        }

        /// <summary>The return of the last twelve months, or since the fund began.</summary>
        public Fix YearOf(OwnFund fund)
        {
            int count = fund.Months.Count;
            Fix before = count == 0 ? Fix.One : count < 12 ? Fix.One : Fix.FromRaw(fund.Months[count - 12]);
            return before <= Fix.Zero ? Fix.Zero : fund.Dollar / before - Fix.One;
        }

        /// <summary>How far a dollar in the fund is below the most it was ever worth on the first of a month.</summary>
        public Fix FallOf(OwnFund fund)
        {
            Fix most = Fix.Max(Fix.One, fund.Best);
            foreach (long month in fund.Months) if (month > most.Raw) most = Fix.FromRaw(month);
            return Fix.Max(Fix.Zero, Fix.One - fund.Dollar / most);
        }

        private void MoveClients(OwnFund fund, Person founder, BrokerAccount account)
        {
            fund.Came = fund.Went = Money.Zero;
            Fix year = YearOf(fund), fall = FallOf(fund);
            Money there = ClientsMoney(fund);
            if (fall > ClientsLeaveFrom || year < Fix.Zero)
            {
                Fix part = fall > ClientsLeaveFrom ? Fix.Min(FundRules.MostGoes, (fall - Fix.Ratio(10, 100)) * Fix.Ratio(1, 3)) : Fix.Min(Fix.Ratio(2, 100), -year * Fix.Ratio(1, 8));
                Money wanted = Money.Min(there * part, there - fund.Asked);
                if (there < FundRules.Staff) wanted = there - fund.Asked;
                if (wanted <= Money.Zero) return;
                if (fund.Asked == Money.Zero) fund.AskedOn = Today;
                fund.Asked += wanted;
                fund.Went = wanted;
                Money free = Broker.FreeCash(account);
                TellFounder(fund, fund.Asked > free ? NoticeKind.Urgent : NoticeKind.Info, "Clients of " + fund.Name + " want " + wanted + " back after its losses."
                    + (fund.Asked > free ? " It has " + free + " free. Sell something by " + fund.AskedOn.AddDays(DaysToPayOut).Words + ", or your broker does." : ""), -wanted);
                return;
            }
            if (!fund.TakesClients || fund.Months.Count < MonthsUntilClients || year <= Fix.Zero || account.State >= MarginState.Called) return;

            // Word gets around: more after a good year, for a founder people respect, and for a fund that is not too large to be nimble.
            Fix grows = Fix.Min(FundRules.MostComes, year * Fix.Ratio(1, 5)) * HedgeFunds.RoomFor(WorthOf(fund));
            Money came = (WorthOf(fund) + FundRules.FirstClients * _macro.PriceLevel * (founder.Reputation * Fix.Ratio(1, 100))) * grows;
            long units = UnitsFor(fund, came);
            if (came < Money.FromUnits(1_000) || units <= 0) return;
            _ledger.Transfer(OutsideAccount, fund.Account, came);
            fund.Units = checked(fund.Units + units);
            fund.Came = came;
            Broker.CashMoved(account);
            TellFounder(fund, NoticeKind.Info, "Clients brought " + came + " to " + fund.Name + ".", came);
        }

        /// <summary>Clients who want out get what is free. After two weeks the broker sells for them, and after six weeks everything.</summary>
        private void PayClients(OwnFund fund, BrokerAccount account)
        {
            if (fund.Asked <= Money.Zero) return;
            fund.Asked = Money.Min(fund.Asked, ClientsMoney(fund));
            Money pays = Money.Min(fund.Asked, Broker.FreeCash(account));
            if (pays > Money.Zero)
            {
                TakeUnits(fund, pays, fund.Units - fund.Mine);
                _ledger.Transfer(fund.Account, OutsideAccount, pays);
                fund.Asked -= pays;
                Broker.CashMoved(account);
            }
            int late = (int)(Today.DayNumber - fund.AskedOn.DayNumber);
            if (fund.Asked <= Money.Zero || late < DaysToPayOut || account.State == MarginState.Selling) return;
            if (late >= DaysUntilAllGoes) Broker.CloseEverything(account);
        }

        /// <summary>In trading hours, while clients have waited for too long.</summary>
        private void SellForClients()
        {
            foreach (OwnFund fund in _ownFunds)
            {
                BrokerAccount account = Broker.AccountOf(fund.Actor)!;
                if (fund.IsClosing || fund.Asked <= Money.Zero || account.State == MarginState.Selling || Today.DayNumber - fund.AskedOn.DayNumber < DaysToPayOut) continue;

                // The broker's own loan comes first. Until it is paid back nothing may leave the account.
                SellSome(account, fund.Asked - Broker.FreeCash(account) + account.Loan);
            }
        }

        private void BeginToClose(OwnFund fund)
        {
            fund.IsClosing = true;
            BrokerAccount account = Broker.AccountOf(fund.Actor)!;
            DropOffers(fund.Actor);
            Broker.CloseEverything(account);
            if (Broker.IsEmpty(account) && account.State != MarginState.Selling) End(fund);
        }

        /// <summary>Everyone gets their part of what is left.</summary>
        private void End(OwnFund fund)
        {
            Person founder = _life.PersonOf(fund.Owner);
            Money left = Money.Max(Money.Zero, _ledger.Get(fund.Account).Balance), mine = fund.Units <= 0 ? left : Money.FromCents(WideMath.MulDiv(left.Cents, fund.Mine, fund.Units));
            if (mine > Money.Zero) _ledger.Transfer(fund.Account, founder.Cash, mine);
            if (left > mine) _ledger.Transfer(fund.Account, OutsideAccount, left - mine);
            _ownFunds.Remove(fund);
            _lastFundEnded = Today;
            if (left > Money.Zero) TellFounder(fund, NoticeKind.Info, fund.Name + " is closed. Your part was " + mine + (left > mine ? ", and clients got " + (left - mine) : "") + ".", mine);
        }

        private bool GiveUpFund(Person person)
        {
            OwnFund? fund = FundOf(person.Actor);
            if (fund != null && !fund.IsClosing) BeginToClose(fund);
            return FundOf(person.Actor) != null;
        }

        private void TellFounder(OwnFund fund, NoticeKind kind, string text, Money amount = default) => _notices.Add(new Notice(fund.Owner, kind, text, NoticeTopic.Fund, amount));
    }
}
