using System;
using System.Collections.Generic;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// Asset managers that people own. They make funds out of shares, gold and bonds, and take them public. Other people buy in
    /// when a fund did better than the market and costs little, and leave when it did not. The business gets a yearly fee from
    /// everything that lies in its funds.
    /// </summary>
    public sealed partial class GameWorld
    {
        public const int LongestEtfName = 30, MostInEtf = 50, DaysToProve = 3 * 365;
        private const int DaysBetweenManagers = 365, WorkdaysInMonth = 21, BuzzDays = 120, NewFundDays = 365;

        /// <summary>No fund begins with more units than this, so that there is always room for others to join.</summary>
        private const long MostFirstUnits = 100_000_000_000;

        // How much of other people's money joins in a month: a little always, more after a good year, above all one that was better
        // than the whole market, less for a high fee, and some just because the fund is new.
        private static readonly Fix AlwaysComes = Fix.Ratio(5, 1000), ForBetter = Fix.Ratio(12, 100), ForYear = Fix.Ratio(3, 100), Buzz = Fix.Ratio(5, 100);
        private static readonly Fix FeeMatters = Fix.FromInt(3), DearMatters = Fix.FromInt(6), FurthestYear = Fix.Ratio(50, 100), IdleStops = Fix.Ratio(20, 100);

        /// <summary>A fund without an owner ends when less than this is left in it, in the money of the first year.</summary>
        private static readonly Money TooSmall = Money.FromUnits(500_000);
        private static readonly Money[] EtfSizes = { Money.FromUnits(1_000_000), Money.FromUnits(10_000_000), Money.FromUnits(100_000_000), Money.FromUnits(1_000_000_000), Money.FromUnits(10_000_000_000), Money.FromUnits(100_000_000_000), Money.FromUnits(1_000_000_000_000) };

        private readonly List<AssetManager> _managers = new List<AssetManager>();
        private GameDate _lastManagerSold;

        public bool MayHaveManagers => Settings.Assets?.Makers != null && HasAssets;
        public MakerRules ManagerRules => Settings.Assets!.Makers!;
        public AssetManager? ManagerOf(ActorId person) => _managers.Find(manager => manager.Owner == person);
        public bool IsManagerAccount(AccountId account) => _managers.Exists(manager => manager.Till.Equals(account));

        private void SyncManagers(StateSync s)
        {
            _lastManagerSold = s.Value("last_sold", _lastManagerSold);
            s.List("managers", _managers, AssetManager.Sync);
        }

        /// <summary>The funds of a manager that are on the exchange, oldest first.</summary>
        public List<Fund> EtfsOf(AssetManager manager)
        {
            var found = new List<Fund>();
            foreach (Fund fund in Assets.Made) if (fund.IsListed && fund.Made!.Owner == manager.Owner) found.Add(fund);
            return found;
        }

        // ---- What it is worth ------------------------------------------------------------------------------

        public Money TillOf(AssetManager manager) => _ledger.Get(manager.Till).Balance;
        public Money ManagerSetup => ManagerRules.Setup * _macro.PriceLevel;
        public Money LaunchCost => ManagerRules.Launch * _macro.PriceLevel;

        /// <summary>What office and staff cost in a month.</summary>
        public Money ManagerCosts(AssetManager manager)
        {
            MakerRules rules = ManagerRules;
            List<Fund> etfs = EtfsOf(manager);
            Money all = Money.Zero;
            foreach (Fund etf in etfs) all += Assets.WorthOf(etf);
            return (rules.Staff + rules.StaffEach * Fix.FromInt(etfs.Count)) * _macro.PriceLevel + all * rules.StaffPart * Month;
        }

        /// <summary>What the funds bring in a year at today's size.</summary>
        public Money YearlyFees(AssetManager manager)
        {
            Money total = Money.Zero;
            foreach (Fund etf in EtfsOf(manager)) total += Assets.WorthOf(etf) * etf.Settings.Fee;
            return total;
        }

        /// <summary>
        /// What somebody would pay for the business, without the money in its account. Money of players does not count, because it
        /// can leave with them, nor does a fee above the usual one, because people leave a dear fund. A young business has shown
        /// little, so they pay less for it.
        /// </summary>
        public Money PriceOf(AssetManager manager)
        {
            long days = Math.Min(DaysToProve, Today.DayNumber - manager.Since.DayNumber);
            Money fees = Money.Zero;
            foreach (Fund etf in EtfsOf(manager)) fees += Assets.OthersIn(etf) * Fix.Min(etf.Settings.Fee, ManagerRules.UsualFee);
            return Money.Max(Money.Zero, fees - ManagerCosts(manager) * Fix.FromInt(12)) * ManagerRules.YearsPaid * Fix.Ratio(days, DaysToProve);
        }

        /// <summary>The business and the money in its account.</summary>
        public Money ManagerWorth(Person person) => MayHaveManagers && ManagerOf(person.Actor) is AssetManager manager ? TillOf(manager) + PriceOf(manager) : Money.Zero;

        // ---- What its owner can do -------------------------------------------------------------------------

        /// <summary>Why this person cannot start an asset manager, or empty.</summary>
        public string WhyNoManager(Person person)
        {
            if (!MayHaveManagers) return "There are no asset managers in this world.";
            if (ManagerOf(person.Actor) != null) return "You already have an asset manager.";
            if (person.IsMinor) return "You can do that when you are 18.";
            if (person.Credit.Filing) return "Not while you are going through bankruptcy.";
            if (_lastManagerSold.DayNumber > 0 && Today < _lastManagerSold.AddDays(DaysBetweenManagers)) return "When you sold your last one, you promised not to compete with it for a year. You can start another from " + _lastManagerSold.AddDays(DaysBetweenManagers).Words + ".";
            return "";
        }

        private CommandCode ApplyToManager(Person person, ManagerCommand command, out string message)
        {
            CommandCode code;
            if (command is StartManager start) code = Start(person, start, out message);
            else
            {
                AssetManager? manager = MayHaveManagers ? ManagerOf(person.Actor) : null;
                if (manager == null) return Deny("You do not have an asset manager.", out message);
                switch (command)
                {
                    case MoveManagerMoney c: code = Move(person, manager, c, out message); break;
                    case LaunchEtf c: code = TakePublic(person, manager, c, out message); break;
                    case SellManager _:
                        Money price = SellManagerOf(person, manager);
                        message = "You sold " + manager.Name + " and got " + price + ". Its ETFs go on under their new owner, and you keep the shares you have in them.";
                        code = CommandCode.Accepted;
                        break;
                    case EtfCommand c: code = ApplyToEtf(manager, c, out message); break;
                    default: return Deny("This version of the game does not know that action.", out message, CommandCode.UnknownCommand);
                }
            }
            HandleBrokerEvents();
            AnnounceCompanies();
            AnnounceNotices();
            return code;
        }

        private CommandCode Start(Person person, StartManager command, out string message)
        {
            message = WhyNoManager(person);
            if (message.Length > 0) return CommandCode.NotAvailable;
            string name = command.Name;
            if (name.Trim() != name || name.Length < 2 || name.Length > LongestFundName || !IsPlain(name)) return Deny("Choose a name of 2 to " + LongestFundName + " letters.", out message, CommandCode.OutOfRange);
            Money setup = ManagerSetup, cash = _ledger.Get(person.Cash).Balance;
            if (setup > cash) return Deny("Lawyers and licenses cost " + setup + ". You have " + cash + " in the bank.", out message, CommandCode.NotEnoughMoney);
            if (setup > Money.Zero) _ledger.Transfer(person.Cash, OutsideAccount, setup);
            _taxes.FileOf(person.Actor).Year.BusinessCosts += setup;
            ActorId actor = _actors.Add(name, Role.Ai);
            _managers.Add(new AssetManager { Owner = person.Actor, Actor = actor, Till = _ledger.Open(actor, AccountKind.Cash), Name = name, Since = Today });
            message = name + " is open. Now make your first ETF.";
            return CommandCode.Accepted;
        }

        private CommandCode Move(Person person, AssetManager manager, MoveManagerMoney command, out string message)
        {
            if (command.Amount <= Money.Zero) return Deny("Enter an amount above $0.00.", out message, CommandCode.InvalidAmount);
            Money most = command.Into ? _ledger.Get(person.Cash).Balance : TillOf(manager);
            if (command.Amount > most) return Deny(command.Into ? "You have " + most + " in the bank." : "Your asset manager has " + most + ".", out message, CommandCode.NotEnoughMoney);
            _ledger.Transfer(command.Into ? person.Cash : manager.Till, command.Into ? manager.Till : person.Cash, command.Amount);
            message = command.Into ? "You put " + command.Amount + " into " + manager.Name + "." : "You took " + command.Amount + " out of " + manager.Name + ".";
            return CommandCode.Accepted;
        }

        /// <summary>Why a fund with this inside cannot be, or empty.</summary>
        public string WhyNotMix(MixWay way, IReadOnlyList<long> listings, IReadOnlyList<long> parts)
        {
            if (way < MixWay.Equal || way > MixWay.Own) return "Choose how the money is shared out.";
            if (listings.Count == 0) return "Choose at least one thing to put inside.";
            if (listings.Count > MostInEtf) return "An ETF can hold at most " + MostInEtf + " different things.";
            for (int i = 0; i < listings.Count; i++)
            {
                long listing = listings[i];
                for (int j = 0; j < i; j++) if (listings[j] == listing) return "Something is in there twice.";
                if (!Assets.MayHold(listing)) return listing >= 0 && listing < Exchange.Listings.Count && Companies.At((int)listing) is Company company ? company.Settings.Name + " cannot be bought now. Take it out." : "Only shares, gold funds and bond funds can go into an ETF.";
            }
            if (way != MixWay.Own) return "";
            if (parts.Count != listings.Count) return "Say how much of each goes in.";
            long all = 0;
            foreach (long part in parts)
            {
                if (part <= 0 || part > Mix.Whole) return "Each part must be above 0% and at most 100%.";
                all += part;
            }
            return all == Mix.Whole ? "" : "The parts add up to " + Percent(Fix.BasisPoints(all)) + ". They must add up to 100%.";
        }

        private bool IsFeeFine(Fix fee, out string message)
        {
            message = fee >= Fix.Zero && fee <= ManagerRules.MostFee ? "" : "The fee can be from 0% to " + Percent(ManagerRules.MostFee) + " a year.";
            return message.Length == 0;
        }

        private bool IsListedName(string name)
        {
            foreach (Company company in Companies.Companies) if (company.Settings.Name == name) return true;
            foreach (Fund fund in Assets.All()) if (fund.Settings.Name == name) return true;
            return false;
        }

        private CommandCode TakePublic(Person person, AssetManager manager, LaunchEtf command, out string message)
        {
            MakerRules rules = ManagerRules;
            string name = command.Name;
            if (!FindAccount(person, out BrokerAccount account, out message)) return CommandCode.NotAvailable;
            if (EtfsOf(manager).Count >= rules.MostFunds) return Deny("An asset manager can run at most " + rules.MostFunds + " ETFs at once.", out message);
            if (Assets.Made.Count >= rules.MostEver) return Deny("The exchange takes no more new ETFs.", out message);
            if (name.Trim() != name || name.Length < 2 || name.Length > LongestEtfName || !IsPlain(name)) return Deny("Choose a name of 2 to " + LongestEtfName + " letters.", out message, CommandCode.OutOfRange);
            if (IsListedName(name)) return Deny("Something on the exchange already has that name.", out message);
            if (!IsTicker(command.Ticker)) return Deny("A ticker has 1 to 5 capital letters.", out message, CommandCode.OutOfRange);
            if (IsNameTaken(command.Ticker)) return Deny("That ticker is already taken.", out message);
            if (!IsFeeFine(command.Fee, out message)) return CommandCode.OutOfRange;
            message = WhyNotMix(command.Way, command.Listings, command.Parts);
            if (message.Length > 0) return CommandCode.OutOfRange;
            Money seed = command.Seed, cost = LaunchCost, cash = _ledger.Get(person.Cash).Balance;
            if (seed < rules.LeastSeed) return Deny("Put in at least " + rules.LeastSeed.Said + " of your own money.", out message, CommandCode.InvalidAmount);
            if (seed > cash - cost) return Deny("That needs " + (seed + cost) + " in the bank, with " + cost + " for the exchange and lawyers. You have " + cash + ".", out message, CommandCode.NotEnoughMoney);
            if (seed.Cents / (AssetEngine.FirstPrice / 100) > MostFirstUnits) return Deny("Nobody has ever started an ETF with that much. Begin with less.", out message, CommandCode.InvalidAmount);

            Fund etf = Assets.Make("etf_" + (Assets.Made.Count + 1), name, command.Ticker, "", command.Fee, person.Actor, manager.Name, Today, new Mix(command.Way, command.Listings, command.Parts), seed, out Fix lost);
            long units = WideMath.MulDiv((seed - seed * lost).Cents, 100, AssetEngine.FirstPrice);
            _ledger.Transfer(person.Cash, OutsideAccount, seed + cost);
            _taxes.FileOf(person.Actor).Year.BusinessCosts += cost;
            Exchange.Issue(etf.Listing, account.Trader, units);
            Exchange.SetNormalVolume(etf.Listing, AssetEngine.DailyUnits(etf.Settings, units));
            Broker.Receive(account, etf.Listing, units, seed, Today);
            GameDate opens = OpensNext();
            Exchange.Halt(etf.Listing, HaltKind.NotOpenYet, OpeningOn(opens));
            _companyNews.Add(new CompanyNews(etf.Listing, CompanyNewsKind.Launched, Fix.Zero, manager.Name + " takes a new ETF public, the " + name + " (" + command.Ticker + ")"));
            message = name + " is going public. It starts trading on " + opens.Words + " at 9:30 AM. You have " + Count(units, etf.Listing) + " of it.";
            return CommandCode.Accepted;
        }

        /// <summary>The day of the next opening bell.</summary>
        private GameDate OpensNext() => !Today.IsWeekend && Hour * 60 + Minute < MarketHours.OpenHour * 60 + MarketHours.OpenMinute ? Today : Today.AddDays(1).NextWorkday();

        private CommandCode ApplyToEtf(AssetManager manager, EtfCommand command, out string message)
        {
            Fund? etf = EtfsOf(manager).Find(item => item.Settings.Id == command.Etf);
            if (etf == null) return Deny("That is not one of your ETFs.", out message);
            string name = etf.Settings.Name;
            if (etf.Made!.IsClosing) return Deny("This ETF is closing. Everyone is paid out after the next close.", out message);
            switch (command)
            {
                case ChangeEtf c:
                    message = WhyNotMix(c.Way, c.Listings, c.Parts);
                    if (message.Length > 0) return CommandCode.OutOfRange;
                    Assets.Plan(etf, new Mix(c.Way, c.Listings, c.Parts));
                    message = etf.Made.Next == null ? name + " stays as it is." : name + " changes what is inside after the next close, at 4:00 PM.";
                    return CommandCode.Accepted;
                case SetEtfFee c:
                    if (!IsFeeFine(c.Fee, out message)) return CommandCode.OutOfRange;
                    Assets.SetFee(etf, c.Fee);
                    message = name + " now costs its owners " + Percent(c.Fee) + " a year.";
                    return CommandCode.Accepted;
                case CloseEtf _:
                    etf.Made.IsClosing = true;
                    message = name + " ends after the next close, at 4:00 PM. Everyone in it is paid out, and so are you.";
                    return CommandCode.Accepted;
                default: return Deny("This version of the game does not know that action.", out message, CommandCode.UnknownCommand);
            }
        }

        private Money SellManagerOf(Person person, AssetManager manager)
        {
            Money price = PriceOf(manager), till = TillOf(manager);
            if (price > Money.Zero) _ledger.Transfer(OutsideAccount, person.Cash, price);
            if (till > Money.Zero) _ledger.Transfer(manager.Till, person.Cash, till);
            _taxes.FileOf(person.Actor).Year.LongGains += price;
            Assets.HandOver(manager.Owner, "");
            _managers.Remove(manager);
            _lastManagerSold = Today;
            return price + till;
        }

        private void GiveUpManager(Person person)
        {
            if (MayHaveManagers && ManagerOf(person.Actor) is AssetManager manager) SellManagerOf(person, manager);
        }

        /// <summary>Whoever decides what is inside a fund may not bet on its fall, and may not use the money of their hedge fund's clients to pay themselves a fee.</summary>
        private bool IsOwnEtf(Person person, int listing, PlaceOrder order, out string message)
        {
            message = "";
            if (_assets?.FundAt(listing)?.Made is MadeFund made && made.Owner == person.Actor)
            {
                if (order.Side == TradeSide.Short) message = "You decide what is inside this ETF, so you may not bet against it.";
                else if (order.Side == TradeSide.Buy && order.Firm == FundNumber) message = "Your hedge fund may not buy an ETF that pays a fee to you.";
            }
            return message.Length > 0;
        }

        // ---- What happens by itself ------------------------------------------------------------------------

        /// <summary>At midnight. Fees come in and bills go out on the first of the month.</summary>
        private void StepManagers()
        {
            if (!MayHaveManagers || Today.Day != 1) return;
            foreach (AssetManager manager in _managers)
            {
                Money fees = Money.Zero;
                foreach (Fund etf in EtfsOf(manager)) fees += CollectFee(manager, etf);
                Money costs = PayStaff(manager);
                manager.MonthlyFees.Add(fees.Cents);
                manager.MonthlyCosts.Add(costs.Cents);
                if (manager.MonthlyFees.Count <= AssetManager.MonthsKept) continue;
                manager.MonthlyFees.RemoveAt(0);
                manager.MonthlyCosts.RemoveAt(0);
            }
            foreach (Fund etf in Assets.Made)
            {
                if (!etf.IsListed) continue;
                Assets.NoteMonth(etf);
                if (ManagerOf(etf.Made!.Owner) != null) continue;

                // Whoever bought the business keeps its funds going while anybody wants them.
                etf.Made.FeeDue = Money.Zero;
                if (Assets.OthersIn(etf) < TooSmall * _macro.PriceLevel && Exchange.HeldByPlayers(etf.Listing) == 0) etf.Made.IsClosing = true;
            }
        }

        private Money CollectFee(AssetManager manager, Fund etf)
        {
            Money fee = etf.Made!.FeeDue;
            if (fee <= Money.Zero) return Money.Zero;
            _ledger.Transfer(OutsideAccount, manager.Till, fee);
            _taxes.FileOf(manager.Owner).Year.BusinessIncome += fee;
            manager.Fees += fee;
            etf.Made.Fees += fee;
            etf.Made.FeeDue = Money.Zero;
            return fee;
        }

        /// <summary>What the business cannot pay itself is a bill for its owner.</summary>
        private Money PayStaff(AssetManager manager)
        {
            Money costs = ManagerCosts(manager), paid = Money.Min(costs, TillOf(manager));
            if (paid > Money.Zero) _ledger.Transfer(manager.Till, OutsideAccount, paid);
            if (costs > paid) _life.PayBill(_life.PersonOf(manager.Owner), "Office and staff of " + manager.Name, costs - paid, Today, _notices);
            _taxes.FileOf(manager.Owner).Year.BusinessCosts += costs;
            manager.Costs += costs;
            return costs;
        }

        /// <summary>After each close on a workday: people buy in and leave, and funds that are closing end.</summary>
        private void CloseManagers()
        {
            if (!MayHaveManagers) return;
            foreach (Fund etf in Assets.Made)
            {
                if (!etf.IsListed) continue;
                if (etf.Made!.IsClosing) EndEtf(etf);
                else if (!Exchange.Listings[etf.Listing].IsHalted) MoveBuyers(etf);
            }
        }

        /// <summary>The return of the last twelve months, or since the fund began, and that of the whole market in the same time.</summary>
        public (Fix Fund, Fix Market) YearOf(Fund etf)
        {
            MadeFund made = etf.Made!;
            int count = made.Months.Count;
            Fix before = count < 12 ? Fix.One : Fix.FromRaw(made.Months[count - 12]), marketBefore = count < 12 ? Fix.One : Fix.FromRaw(made.MarketMonths[count - 12]);
            return (made.Track.Grown / before - Fix.One, Assets.MarketGrown / made.MarketAtBirth / marketBefore - Fix.One);
        }

        /// <summary>How much of other people's money joins in a month, or leaves if it is below zero, as a part of what is there and of those who would look at it.</summary>
        public Fix PullOf(Fund etf)
        {
            MakerRules rules = ManagerRules;
            (Fix year, Fix market) = YearOf(etf);
            int days = (int)(Today.DayNumber - etf.Made!.Born.DayNumber);
            Fix pull = AlwaysComes + Fix.Clamp(year - market, -FurthestYear, FurthestYear) * ForBetter + Fix.Clamp(year, -FurthestYear, FurthestYear) * ForYear + (rules.UsualFee - etf.Settings.Fee) * (etf.Settings.Fee > rules.UsualFee ? DearMatters : FeeMatters);
            if (days < BuzzDays) pull += Buzz * Fix.Ratio(BuzzDays - days, BuzzDays);
            return Fix.Clamp(pull, -rules.MostGoes, rules.MostComes);
        }

        /// <summary>People who would look at a fund, even if nobody is in it yet: those who know its maker's name, and more when the maker has a lot in it.</summary>
        private Money LookersAt(Fund etf)
        {
            ActorId owner = etf.Made!.Owner;
            Fix name = _life.IsPerson(owner) ? _life.PersonOf(owner).Reputation * Fix.Ratio(1, 100) : Fix.Ratio(1, 2);
            int fresh = 0;
            foreach (Fund other in Assets.Made) if (other.IsListed && other.Made!.Owner == owner && Today < other.Made.Born.AddDays(NewFundDays)) fresh++;
            Money first = ManagerRules.FirstBuyers * _macro.PriceLevel * name * Fix.Ratio(1, Math.Max(1, fresh));
            return first + Money.Min(Assets.PlayersIn(etf) * Fix.Ratio(1, 4), first * Fix.FromInt(10));
        }

        /// <summary>How much of other people's money joins in a month if nothing changes, or leaves if it is below zero.</summary>
        public Money MonthAhead(Fund etf)
        {
            Money there = Assets.OthersIn(etf);
            Fix pull = PullOf(etf);
            if (pull <= Fix.Zero) return there * pull;

            // What could only lie around as cash is not worth a fee to anybody.
            if (etf.Made!.Idle > IdleStops) return Money.Zero;
            return (there + LookersAt(etf)) * (_funds == null ? pull : pull * _funds.RoomFor(Assets.WorthOf(etf)));
        }

        private void MoveBuyers(Fund etf)
        {
            MadeFund made = etf.Made!;
            long units = WideMath.MulDiv(MonthAhead(etf).Cents, 100, etf.Value) / WorkdaysInMonth;
            if (units < 0) units = -Math.Min(-units, Math.Min(Exchange.Traders[TraderCrowd.Public].SharesOf(etf.Listing), Exchange.Listings[etf.Listing].Shares - 1));
            else units = Math.Min(units, Markets.Exchange.MostShares - Exchange.Listings[etf.Listing].Shares);
            if (units == 0) return;
            Exchange.CancelAll(etf.Listing, TraderCrowd.Public);
            Exchange.Create(etf.Listing, TraderCrowd.Public, units);
            Money moved = Markets.Exchange.Cost(etf.Value, Math.Abs(units));
            if (units > 0) made.Came += moved;
            else made.Went += moved;
            TellOfSize(etf);
        }

        private void TellOfSize(Fund etf)
        {
            MadeFund made = etf.Made!;
            if (ManagerOf(made.Owner) == null) return;
            Money others = Assets.OthersIn(etf), reached = Money.Zero;
            foreach (Money step in EtfSizes) if (others >= step) reached = step;
            if (reached <= made.Told) return;
            made.Told = reached;
            _notices.Add(new Notice(made.Owner, NoticeKind.Income, "Other people now have " + reached.Said + " in " + etf.Settings.Name + ".", NoticeTopic.Etfs, Money.Zero, etf.Listing));
        }

        private void EndEtf(Fund etf)
        {
            int listing = etf.Listing;
            long perUnit = Assets.LastValueOf(etf);
            MadeFund made = etf.Made!;
            AssetManager? manager = ManagerOf(made.Owner);
            HandleBrokerEvents();
            Exchange.Redeem(listing, OutsideAccount, perUnit, (trader, held, amount) => Broker.RecordClosing(trader, listing, held, amount, true));
            Broker.DropOrders(listing);
            Exchange.ShortenHistory(listing);
            HandleBrokerEvents();
            if (manager != null)
            {
                CollectFee(manager, etf);
                _notices.Add(new Notice(made.Owner, NoticeKind.Info, etf.Settings.Name + " has ended. Everyone got " + Dollars(perUnit) + " a share.", NoticeTopic.Etfs, Money.Zero, listing));
            }
            made.FeeDue = Money.Zero;
            _watched.Remove(listing);
            Assets.Finish(etf);
        }

        /// <summary>A company leaves the exchange. Funds that hold it keep the money as cash until they are balanced again.</summary>
        private void DropFromFunds(int listing, string why)
        {
            if (_assets == null) return;
            foreach (Fund etf in _assets.Made)
            {
                if (etf.IsListed && etf.Members.Contains(listing) && ManagerOf(etf.Made!.Owner) != null)
                    _notices.Add(new Notice(etf.Made.Owner, NoticeKind.Info, NameOf(listing) + why + ", so it is no longer in " + etf.Settings.Name + ". The others share its part from the next quarter on.", NoticeTopic.Etfs, Money.Zero, etf.Listing));
            }
            _assets.DropCompany(listing);
        }
    }
}
