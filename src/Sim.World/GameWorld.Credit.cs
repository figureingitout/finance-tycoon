using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.World
{
    /// <summary>Where a person's credit meets their investments: the price of broker loans, and bankruptcy.</summary>
    public sealed partial class GameWorld
    {
        private const string StillFiling = "Your bankruptcy is being settled. You can do this again when it is done.";

        private void SetSpread(BrokerAccount account)
        {
            if (!_life.IsPerson(account.Actor)) return;
            Person person = _life.PersonOf(account.Actor);
            Broker.SetSpread(account, _life.Settings.Credit.Of(_life.ScoreOf(person, Today).Band).BrokerSpread);
        }

        private static bool MovesMoney(Command command) =>
            (command is FamilyCommand family && family.MovesMoney) || (command is PlaceCommand place && place.MovesMoney) || command is ChooseLiving || command is StartCourse || command is SetRetirementShare || command is WithdrawRetirement || command is PayDebt
            || command is PayTaxes || command is TakeLoan || command is OpenCard || command is CloseCard || command is TakeCardCash || command is FileBankruptcy
            || command is OpenBrokerage || command is PlaceOrder || command is RollFuture || command is TradeOptions || command is UseOptions || command is MoveBrokerageCash || command is SetMargin || command is FirmCommand || command is StorageCommand || command is BankCommand || command is EstateCommand || command is ThingCommand || command is GiantCommand || command is GivingCommand || command is FundCommand || command is ManagerCommand || (command is CasinoCommand && !(command is LeaveCasino));

        /// <summary>What could be used to pay debts: everything except retirement savings and a home deposit. Businesses count at the price of a quick sale.</summary>
        public Money CanPayWith(Person person)
        {
            Money total = _ledger.Get(person.Cash).Balance + _ledger.Get(person.TaxSavings).Balance + person.Credit.Deposits();
            total += QuickBusinessWorth(person) + QuickBankWorth(person) + GoodsWorth(person) + QuickEstateWorth(person) + QuickThingsWorth(person) + QuickGiantsWorth(person) + FundStake(person) + ManagerWorth(person);
            BrokerAccount? account = _broker?.AccountOf(person.Actor);
            if (account != null) return total + Broker.Equity(account) + Broker.WalletValue(account);
            return person.HasBrokerage ? total + _ledger.Get(person.Brokerage).Balance : total;
        }

        /// <summary>The first day on which this person may go bankrupt again. In the past for nearly everyone.</summary>
        public GameDate MayFileFrom(Person person)
        {
            int count = person.Credit.Bankruptcies.Count;
            return count == 0 ? Today : person.Credit.Bankruptcies[count - 1].Date.AddDays(_life.Settings.Credit.YearsBetween * 365);
        }

        /// <summary>Only someone who owes more than they could pay may file, and only once every few years.</summary>
        public bool CanFile(Person person) => !person.Credit.Filing && Today >= MayFileFrom(person) && _life.AllOwed(person, Today) > CanPayWith(person);

        private CommandCode ApplyBankruptcy(Person person, out string message)
        {
            if (!CanFile(person))
            {
                message = Today < MayFileFrom(person) ? "Your last bankruptcy was not long ago. You can file again from " + MayFileFrom(person).Words + "."
                    : "Bankruptcy is only for people who owe more than they own. You could pay everything you owe.";
                return CommandCode.NotAvailable;
            }
            person.Credit.Filing = true;
            GiveUpBusinesses(person);
            GiveUpBanks(person);
            GiveUpEstate(person);
            GiveUpThings(person);
            GiveUpGiants(person);
            GiveUpPledges(person);
            GiveUpFund(person);
            GiveUpManager(person);
            BrokerAccount? account = _broker?.AccountOf(person.Actor);
            DropBids(person.Actor);
            bool sells = account != null && Broker.CloseEverything(account);
            HandleBrokerEvents();
            message = sells ? "You filed for bankruptcy. Your investments are being sold first. This can take a few trading days." : "You filed for bankruptcy, and it is settled.";
            FinishBankruptcies();
            AnnounceNotices();
            return CommandCode.Accepted;
        }

        private void FinishBankruptcies()
        {
            foreach (Person person in _life.People)
            {
                if (!person.Credit.Filing || GiveUpBusinesses(person) || GiveUpFund(person)) continue;
                BrokerAccount? account = _broker?.AccountOf(person.Actor);
                if (account != null && (account.State == MarginState.Selling || !Broker.IsEmpty(account))) continue;
                _life.SettleBankruptcy(person, Today, _notices);
            }
        }
    }
}
