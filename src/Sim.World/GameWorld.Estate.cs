using System;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;
using Tycoon.Sim.Tax;

namespace Tycoon.Sim.World
{
    /// <summary>Property: what people do with lots, and what that means for their money, tax, home and credit.</summary>
    public sealed partial class GameWorld
    {
        /// <summary>Days without a payment before the bank sells the lot, and before the auction is held.</summary>
        public const int DaysUntilForeclosure = 120;
        private const int DaysLivedForRelief = 730;
        private const int HomeLife = 27 * 12 + 6;
        private const int OtherLife = 39 * 12;
        private static readonly Money HomeRelief = Money.FromUnits(250_000);
        private static readonly Fix BuildingPart = Fix.Ratio(8, 10);
        private static readonly Fix MostTalk = Fix.Ratio(3, 10_000);
        private Estate? _estate;

        public bool HasEstate => _estate != null;
        public Estate Estate => _estate ?? throw new InvalidOperationException("This world has no map.");

        private void OpenEstate(MapSettings map)
        {
            _estate = new Estate(map, _macro, Seed, Settings.Start, Today, OutlookOf);
            _estate.RentFromOwn = RentFromOwn;
            _estate.TenantsStay = TenantsStay;
            _estate.GetsTaller = lot => AnyJob(lot, job => job.State == JobState.Building && job.Work == JobWork.Floors);
            SetUpPlaces();
            _estate.OwnerKnown = KnownOwnerOf;
            _estate.HandedOver = lot => _buyers?.Lose(lot);
            _estate.RivalBids = BidsOfRivals;
            _estate.CanPay = (actor, lot, most) => _ledger.Get(_life.PersonOf(actor).Cash).Balance >= most + most * map.BuyingFeeIn(_estate.CityOf(lot));
        }

        private void SyncEstate(StateSync s)
        {
            bool open = s.Value("open", HasEstate);
            if (!open)
            {
                // A game saved before there was a map. It opens now, at today's prices.
                if (!s.Loading || Settings.Map == null) return;
                OpenEstate(Settings.Map);
                FindHomes();
                return;
            }
            if (!HasEstate) throw new ArgumentException("This save has a map, but these settings have none.");
            Estate.Sync(s);
            if (!s.Loading) return;
            CheckEstate();
            FollowPropertyTax();
            FindHomes();
        }

        /// <summary>The Central Bank's property tax rate moves the rates of all states with it.</summary>
        private void FollowPropertyTax()
        {
            if (_estate != null && Settings.Tax.Property > Fix.Zero) _estate.Market.TaxTimes = _taxes.Rules.Property / Settings.Tax.Property;
        }

        private void CheckEstate()
        {
            foreach (Holding holding in Estate.Holdings)
            {
                if (holding.Owner is ActorId owner && !_life.IsPerson(owner)) throw new ArgumentException("This save has a lot with an owner who does not exist.");
            }
            foreach (Person person in _life.People)
            {
                if (person.OwnsHome && Estate.Find(person.HomeLot)?.Owner != person.Actor) throw new ArgumentException("This save has a home that its owner does not own.");
            }
        }

        private bool IsMine(Holding holding, Person person) => holding.Owner == person.Actor;

        /// <summary>What a person's lots would fetch, before mortgages.</summary>
        public Money EstateWorth(Person person)
        {
            Money total = Money.Zero;
            if (_estate == null) return total;
            foreach (Holding holding in _estate.Holdings)
            {
                if (IsMine(holding, person)) total += _estate.ValueOf(holding) + AnimalsWorth(holding);
            }
            return total;
        }

        private Money QuickEstateWorth(Person person)
        {
            Money total = Money.Zero;
            if (_estate == null) return total;
            foreach (Holding holding in _estate.Holdings)
            {
                if (IsMine(holding, person)) total += _estate.QuickPrice(holding) + AnimalsWorth(holding);
            }
            return total;
        }

        /// <summary>Three quarters of what a year of rent leaves after costs, the way lenders count it.</summary>
        private Money RentIncome(Person person)
        {
            Money total = Money.Zero;
            if (_estate == null) return total;
            foreach (Holding holding in _estate.Holdings)
            {
                if (IsMine(holding, person) && !holding.IsHome) total += holding.LastRent - holding.LastCosts;
            }
            return Money.Max(Money.Zero, total) * Fix.FromInt(9);
        }

        private void StepEstate()
        {
            if (_estate == null || Hour != GoodsHour) return;
            _estate.StepDay(Today);
            HandleEstateEvents();
            StepBuyers();
            foreach (Holding holding in _estate.Holdings)
            {
                if (holding.Owner is ActorId owner && holding.Loan != 0) WatchMortgage(holding, _life.PersonOf(owner));
            }
        }

        private void WatchMortgage(Holding holding, Person person)
        {
            if (LifeEngine.OwedOn(person, holding.Loan) <= Money.Zero)
            {
                holding.Loan = 0;
                if (Estate.AuctionOf(holding.Lot) is Auction paid && paid.Forced) Estate.CallOff(holding.Lot);
                return;
            }
            Auction? auction = Estate.AuctionOf(holding.Lot);
            long late = LifeEngine.DaysLate(person, holding.Loan, Today);
            if (auction != null && auction.Forced && late == 0)
            {
                Estate.CallOff(holding.Lot);
                TellAbout(holding, NoticeKind.Info, "You caught up with your mortgage. The auction of " + AddressOf(holding) + " is called off.");
            }
            else if (late >= DaysUntilForeclosure && (auction == null || !auction.Forced))
            {
                auction = Estate.PutUp(holding, true);
                TellAbout(holding, NoticeKind.Urgent, "Your mortgage on " + AddressOf(holding) + " has gone unpaid for " + late + " days. The bank will sell it at auction on " + auction.Day.Words + ". Pay what is overdue before then to keep it.");
            }
        }

        public string AddressOf(Holding holding) => Estate.GroundOf(holding).Address;

        public string CityOf(Holding holding) => Estate.Map.Cities[Estate.Map.Neighborhoods[LotMaker.PlaceOf(holding.Lot)].City].Name;

        private void TellAbout(Holding holding, NoticeKind kind, string text, Money amount = default) =>
            Tell(holding.Owner!.Value, kind, text, NoticeTopic.Property, amount, holding.Lot);

        private void HandleEstateEvents()
        {
            foreach (Person person in _life.People) CloseMonth(person);
            for (int i = 0; i < Estate.Events.Count; i++)
            {
                EstateEvent item = Estate.Events[i];
                Person person = _life.PersonOf(item.Person);
                string address = AddressOf(item.Lot);
                bool single = Estate.KindOf(item.Lot)?.Units == 1;
                switch (item.Kind)
                {
                    case EstateEventKind.TenantCame:
                        if (single) TellAbout(item.Lot, NoticeKind.Info, "A tenant moved into " + address + " for " + item.Amount + " a month.");
                        break;
                    case EstateEventKind.TenantLeft:
                        if (single) TellAbout(item.Lot, NoticeKind.Info, "The tenant left " + address + (item.Lot.Letting ? ". You are looking for a new one." : "."));
                        else if (item.Lot.Let == 0) TellAbout(item.Lot, NoticeKind.Info, "The last tenant left " + address + ".");
                        break;
                    case EstateEventKind.Repaired:
                        TellAbout(item.Lot, NoticeKind.Info, "The repairs at " + address + " are done.");
                        break;
                    case EstateEventKind.Painted:
                        TellAbout(item.Lot, NoticeKind.Info, "The painters are done. " + address + " has its new colors.");
                        break;
                    case EstateEventKind.OfferCame:
                        TellAbout(item.Lot, NoticeKind.Info, OfferFrom(item.Lot, item.Amount) + item.Amount + " for " + address + ". You ask " + item.Lot.Asking + ". The offer stands until " + item.Lot.OfferUntil.Words + ".", item.Amount);
                        break;
                    case EstateEventKind.SaleAgreed:
                        Sell(person, item.Lot, item.Amount, _macro, _buyers?.BuyerFor(item.Lot, item.Amount) ?? 0);
                        break;
                    case EstateEventKind.AuctionWon:
                        PayForLot(person, item.Lot, item.Amount);
                        TellAbout(item.Lot, NoticeKind.Info, "You won the auction of " + address + " in " + CityOf(item.Lot) + " for " + item.Amount + ".", item.Amount);
                        if (RivalOf(item.Rival) is Rival beaten) RivalAuction(beaten, item.Lot, false, item.Amount);
                        break;
                    case EstateEventKind.AuctionLost:
                        if (RivalOf(item.Rival) is Rival winner)
                        {
                            Tell(item.Person, NoticeKind.Info, winner.Name + " won the auction of " + address + ", for " + item.Amount + ".", NoticeTopic.Property, default, item.Lot.Lot);
                            RivalAuction(winner, item.Lot, true, item.Amount);
                            break;
                        }
                        Tell(item.Person, NoticeKind.Info, item.Amount > Money.Zero ? address + " went to " + WinnerOf(item.Lot, item.Amount) + " at the auction, for " + item.Amount + "." : address + " was not sold at the auction. No bid reached the starting price.", NoticeTopic.Property, default, item.Lot.Lot);
                        break;
                    case EstateEventKind.LeaseEnded:
                        LoseTenant(item);
                        break;
                    case EstateEventKind.AuctionFailed:
                        TellAbout(item.Lot, NoticeKind.Info, "Nobody bid enough for " + address + " at the auction. The highest bid was " + item.Amount + ". It is still yours.");
                        break;
                }
            }
            Estate.Events.Clear();
        }

        /// <summary>All of a person's rent comes in, and then one bill for all costs goes out.</summary>
        private void CloseMonth(Person person)
        {
            Money rent = Money.Zero, costs = Money.Zero, tax = Money.Zero;
            foreach (EstateEvent item in Estate.Events)
            {
                if (item.Kind != EstateEventKind.MonthClosed || item.Person != person.Actor) continue;
                rent += item.Amount;
                costs += item.Costs + item.Tax + CountIncome(person, item);
                if (!Map.IsAbroad(Estate.CityOf(item.Lot.Lot))) tax += item.Tax;
                if (item.Lot.IsHome) person.HomeComfort = ComfortOf(item.Lot);
            }
            if (costs <= Money.Zero) return;
            _ledger.Transfer(OutsideAccount, person.Cash, rent);
            _life.PayBill(person, "Property costs", costs, Today, _notices);
            _ledger.Transfer(OutsideAccount, GovernmentCash, tax);
            Tell(person.Actor, NoticeKind.Quiet, rent > Money.Zero ? "Your property brought in " + rent + " of rent last month and cost " + costs + "." : "Property tax, insurance and upkeep for last month.", NoticeTopic.Property, rent - costs);
        }

        /// <summary>What a building leaves after costs, interest and wear is income for tax. Losses wait for later profits.</summary>
        /// <returns>What another country takes of it at once.</returns>
        private Money CountIncome(Person person, EstateEvent item)
        {
            Holding holding = item.Lot;
            BuildingKind? kind = Estate.KindOf(holding);
            bool earns = kind != null && (holding.Letting || item.Amount > Money.Zero);
            if (!earns) return Money.Zero;
            Fix part = holding.IsHome ? Fix.Ratio(Estate.UnitsIn(kind!, holding) - 1, Estate.UnitsIn(kind!, holding)) : Fix.One;
            Money interest = person.Credit.Find(holding.Loan) is CreditAccount loan ? loan.Balance * (loan.Rate * Fix.Ratio(1, 12)) : Money.Zero;
            Money wear = holding.Paid * (BuildingPart * Fix.Ratio(1, kind!.Use == 0 ? HomeLife : OtherLife));
            wear = Money.Max(Money.Zero, Money.Min(wear, holding.Paid * BuildingPart - holding.WrittenOff)) * part;
            holding.WrittenOff += wear;
            Money profit = item.Amount - (item.Costs + item.Tax + interest) * part - wear;
            if (profit <= Money.Zero)
            {
                holding.LossKept -= profit;
                return Money.Zero;
            }
            Money used = Money.Min(profit, holding.LossKept);
            holding.LossKept -= used;
            _taxes.FileOf(person.Actor).Year.PassedProfit += profit - used;
            return TaxRentAbroad(person, holding, profit - used);
        }

        /// <summary>From about 8 for a small worn flat to 40 for the best ordinary house, and more in a luxury home that is well kept.</summary>
        public Fix ComfortOf(Holding holding)
        {
            BuildingKind kind = Estate.KindOf(holding)!;
            Fix level = Estate.Map.LevelOf(Estate.Map.Neighborhoods[LotMaker.PlaceOf(holding.Lot)], kind.Use);
            Fix size = Fix.Ratio(holding.Area, Estate.UnitsIn(kind, holding) * 1_000L);
            Fix added = Fix.FromInt(Estate.ComfortOfExtras(holding) + 2 * holding.ExtraFloors + (Estate.SeaOf(holding.Lot)?.Comfort ?? 0));

            // Builders are loud, and most of all when they open the roof or dig up the garden.
            if (holding.IsHome) added -= Fix.FromInt(NoiseAt(holding.Lot));
            if (kind.IsGrand) return Fix.FromInt(kind.MostComfort) - (Fix.One - holding.Condition) * Fix.FromInt(20) + added;
            return added + Fix.Clamp(Fix.FromInt(8) + size * Fix.FromInt(6) + (Estate.GradeOf(holding) - Fix.One) * Fix.FromInt(10) + FixMath.Ln(level) * Fix.FromInt(6), Fix.FromInt(6), Fix.FromInt(BuildingKind.OrdinaryComfort));
        }

        private void PayForLot(Person person, Holding holding, Money price)
        {
            StopWorks(holding);
            Money fee = price * Map.BuyingFeeIn(Estate.CityOf(holding.Lot));
            _ledger.Transfer(person.Cash, OutsideAccount, price + fee);
            _buyers?.Sold(holding.Lot, price, person.Actor == Player ? HomeBuyers.You : 0, 0, Today);
            holding = Estate.HandOver(holding, person.Actor, price + fee);
            RivalSold(person, holding);
        }

        /// <summary>A person's lot changes hands to a buyer outside the books. The mortgage is paid first.</summary>
        /// <param name="buyer">A buyer known by name, or 0.</param>
        private void Sell(Person person, Holding holding, Money price, Macro.MacroEngine macro, int buyer = 0)
        {
            string address = AddressOf(holding);
            StopWorks(holding);
            SellAllAnimals(person, holding);
            Money fee = price * Estate.Map.SellingFee, gain = price - fee - (holding.Paid - holding.WrittenOff) - holding.LossKept;
            if (holding.DaysLived >= DaysLivedForRelief && gain > Money.Zero) gain -= Money.Min(gain, HomeRelief * macro.PriceLevel);
            TaxYear year = _taxes.FileOf(person.Actor).Year;
            bool isLong = Today.DayNumber - holding.Since.DayNumber > DaysForLongGain;
            if (isLong) year.LongGains += gain;
            else year.ShortGains += gain;
            Money abroad = TaxGainAbroad(year, holding, gain, isLong);
            _ledger.Transfer(OutsideAccount, person.Cash, price - fee - abroad);

            Money owed = LifeEngine.OwedOn(person, holding.Loan), debt = holding.Loan == 0 ? Money.Zero : _life.ClearMortgage(person, holding.Loan, Today);
            if (person.HomeLot == holding.Lot) _life.LeaveOwnHome(person);
            Tell(person.Actor, debt > Money.Zero ? NoticeKind.Urgent : NoticeKind.Income, address + " was sold " + (buyer == 0 ? "" : "to " + NameOfBuyer(buyer) + " ") + "for " + price + ". The agent took " + fee + (abroad > Money.Zero ? ", " + Map.StateOf(Estate.CityOf(holding.Lot)).Name + " took " + abroad + " of tax on the gain" : "") + (owed > Money.Zero ? " and the bank got " + (owed - debt) + " for the mortgage" : "")
                + (debt > Money.Zero ? ". You still owe " + debt + ", which is now a debt paid off each month." : "."), NoticeTopic.Property, price - fee - abroad, holding.Lot);
            Estate.HandOver(holding, null, Money.Zero);
            _buyers?.Sold(holding.Lot, price, buyer, person.Actor == Player ? HomeBuyers.You : 0, Today);
        }

        private void GiveUpEstate(Person person)
        {
            GiveUpOffices(person);
            if (_estate == null) return;
            for (int i = 0; i < _estate.Holdings.Count; i++)
            {
                Holding holding = _estate.Holdings[i];
                if (IsMine(holding, person)) Sell(person, holding, _estate.QuickPrice(holding), _macro);
            }
        }

        // ---- What people can do ----------------------------------------------------------------------------

        private CommandCode ApplyToEstate(Person person, EstateCommand command, out string message)
        {
            Holding? holding = _estate?.Find(command.Lot);
            if (holding == null)
            {
                message = "That lot is not on the map.";
                return CommandCode.NotAvailable;
            }
            LifeOutcome outcome;
            if (command is BuyLot buy) outcome = Buy(person, holding, buy, out message);
            else if (command is BidAtAuction bid) outcome = BidOn(person, holding, bid.Most, out message);
            else if (!IsMine(holding, person)) outcome = No("You do not own that lot.", out message);
            else outcome = DoToLot(person, holding, command, out message);
            HandleEstateEvents();
            if (LeaveSoldBuildings() || _offices.Count > 0) AssignManagers();
            CountHours(person);
            AnnounceNotices();
            return CodeOf(outcome);
        }

        private static LifeOutcome No(string why, out string message)
        {
            message = why;
            return LifeOutcome.NotAvailable;
        }

        private LifeOutcome TooPoor(Person person, Money needed, out string message)
        {
            message = "You need " + needed + ", and you have " + _ledger.Get(person.Cash).Balance + " in the bank.";
            return LifeOutcome.NotEnoughMoney;
        }

        /// <summary>What a bank would lend on a lot at a price.</summary>
        public CreditOffer MortgageFor(Person person, Holding holding, Money price, int years, bool live)
        {
            MortgageTerms terms = Estate.Map.Mortgages;
            BuildingKind? kind = Estate.KindOf(holding);
            bool isHome = live && kind != null && kind.Use == 0 && kind.Units == 1;
            Fix empty = kind == null ? Fix.One : Estate.EmptyAt(holding, Fix.One);
            Money costs = Estate.MonthlyKeep(holding) + Estate.MonthlyTax(holding), left = Estate.FullRent(holding) * (Fix.One - empty - Estate.AgentFee) - costs;
            Nation? abroad = Map.NationOf(Estate.CityOf(holding.Lot));
            Fix extra = abroad == null ? Fix.Zero : LoanExtraAbroad + Fix.Max(Fix.Zero, abroad.ExtraYield) * RiskInLoans;
            if (holding.Tenant >= 0) left = Estate.RentNow(holding);
            else if (Estate.LeasebackOf(holding.Lot) is Leaseback lease) left = lease.Rent * Fix.Ratio(1, 12);
            return _life.OfferFor(person, new MortgageAsk
            {
                Worth = Money.Min(price, Estate.ValueOf(holding)), IsHome = isHome, IsLand = kind == null, Costs = costs, RentLeft = left, Years = years,
                Shares = isHome ? terms.HomeShare : abroad != null ? SharesAbroad(terms) : terms.LetShare, Spread = isHome ? terms.Spread : terms.Spread + terms.LetExtra + extra, ScoreShare = terms.ScoreShare, MostOfIncome = terms.MostOfIncome, RentCover = terms.RentCover,
                Replaces = IsMine(holding, person) ? holding.Loan : 0,
            }, Today);
        }

        private LifeOutcome Buy(Person person, Holding holding, BuyLot command, out string message)
        {
            MortgageTerms terms = Estate.Map.Mortgages;
            if (holding.Owner != null) return No(IsMine(holding, person) ? "You already own this lot." : "This lot is not for sale.", out message);
            if (Estate.AuctionOf(holding.Lot) is Auction auction) return No("This lot is sold at auction on " + auction.Day.Words + ". You can bid until then.", out message);
            if (JobOn(holding.Lot) != null) return No("Somebody is building there. The owner will not sell now.", out message);
            if (command.Offer <= Money.Zero || command.Borrow < Money.Zero || command.Borrow > command.Offer)
            {
                message = "Enter a price above $0.00, and borrow no more than that.";
                return LifeOutcome.OutOfRange;
            }
            if (command.Live && !CanLiveIn(holding)) return No("Nobody can live there.", out message);
            if (command.Live && Map.IsAbroad(Estate.CityOf(holding.Lot))) return No(HomeOnly, out message);
            Listing listing = Estate.ListingOf(holding);
            Money price = Money.Min(command.Offer, listing.Asking), borrow = Money.Min(command.Borrow, price);
            CreditOffer loan = default;
            if (borrow > Money.Zero)
            {
                if (!terms.Years.Contains(command.Years)) return No("Banks do not lend for that long.", out message);
                loan = MortgageFor(person, holding, price, command.Years, command.Live);
                if (!loan.Approved) return No(loan.Refusal, out message);
                if (borrow > loan.Most)
                {
                    message = "The bank lends up to " + loan.Most + " on this lot.";
                    return LifeOutcome.OutOfRange;
                }
            }
            int city = Estate.CityOf(holding.Lot);
            Money moving = command.Live ? MoveCostTo(person, city) : Money.Zero;
            Money needed = price - borrow + price * Map.BuyingFeeIn(city) + borrow * terms.Fee + moving;
            if (_ledger.Get(person.Cash).Balance < needed) return TooPoor(person, needed, out message);

            Money asked = Estate.PriceNow(Estate.ListingOf(holding), VisitGets(person, city));
            OfferAnswer answer = Estate.Ask(holding, price, person.Skills.Negotiation * MostTalk + SellersGive(person), VisitGets(person, city), out Money wants);
            if (answer != OfferAnswer.Accepted)
            {
                if (answer == OfferAnswer.Refused) NoteOffer(person, price, asked, AddressOf(holding));
                if (answer == OfferAnswer.Counter && person.Actor == Player && !Map.IsAbroad(city))
                {
                    if (RivalsRace) WantLot(holding.Lot);
                    _buyers?.Want(holding.Lot, Today);
                }
                message = answer == OfferAnswer.Counter ? "The owner says no to " + price + ", and would take " + wants + "."
                    : answer == OfferAnswer.NotTalking ? "The owner already gave an answer. The price is " + wants + "." : "The owner says no. The price is " + wants + ".";
                return LifeOutcome.Done;
            }
            int number = 0;
            string address = AddressOf(holding);
            if (borrow > Money.Zero)
            {
                BuildingKind? kind = Estate.KindOf(holding);
                number = _life.OpenMortgage(person, "Mortgage on " + address, borrow, loan.Rate, command.Years, command.Live && kind!.Units == 1, Today);
                _ledger.Transfer(person.Cash, OutsideAccount, borrow * terms.Fee);
            }
            Leaseback? deal = Estate.LeasebackOf(holding.Lot);
            PayForLot(person, holding, price);
            holding = Estate.Find(holding.Lot)!;
            holding.Loan = number;
            NoteDeal(person, price, asked, address);
            message = "You bought " + address + " in " + CityOf(holding) + " for " + price + ".";
            if (deal != null) message += " " + BeginLease(holding, deal);
            if (command.Live) MoveIn(person, holding);
            return LifeOutcome.Done;
        }

        private CommandCode ApplyLiving(Person person, ChooseLiving command, out string message)
        {
            int home = person.HomeLot;
            CommandCode code = CodeOf(_life.ChooseLiving(person, command.Living, command.Option, Today, out message));

            // Someone who rents again leaves their own home empty.
            if (home >= 0 && !person.OwnsHome) Estate.Find(home)!.IsHome = false;
            return code;
        }

        private bool CanLiveIn(Holding holding) => Estate.KindOf(holding) is BuildingKind kind && kind.Use == 0;

        private void MoveIn(Person person, Holding holding)
        {
            if (person.OwnsHome) Estate.Find(person.HomeLot)!.IsHome = false;
            holding.IsHome = true;
            if (Estate.KindOf(holding)!.Units == 1) holding.Letting = false;
            holding.Let = Math.Min(holding.Let, Estate.UnitsOf(holding));
            int city = Estate.CityOf(holding.Lot);
            _ledger.Transfer(person.Cash, OutsideAccount, MoveCostTo(person, city));
            _life.MoveIntoOwnHome(person, holding.Lot, ComfortOf(holding));
            Relocate(person, city);
        }

        private LifeOutcome BidOn(Person person, Holding holding, Money most, out string message)
        {
            Auction? auction = Estate.AuctionOf(holding.Lot);
            if (auction == null) return No("There is no auction for this lot.", out message);
            if (IsMine(holding, person)) return No("You cannot bid for your own lot.", out message);
            if (most <= Money.Zero)
            {
                Estate.PlaceBid(auction, person.Actor, Money.Zero);
                message = "You took back your bid.";
                return LifeOutcome.Done;
            }
            if (most < auction.Start)
            {
                message = "The auction starts at " + auction.Start + ".";
                return LifeOutcome.OutOfRange;
            }
            int city = Estate.CityOf(holding.Lot);
            if (!CanBidIn(person, city)) return No("You have to be in " + Map.StateOf(city).Name + " to bid there. Travel there, or open an office with a deal maker.", out message);
            Money needed = most + most * Map.BuyingFeeIn(city);
            if (_ledger.Get(person.Cash).Balance < needed) return TooPoor(person, needed, out message);
            Estate.PlaceBid(auction, person.Actor, most);
            message = "Your bid is in. You will pay at most " + most + " and a fee of " + (needed - most) + ". The auction is on " + auction.Day.Words + ", and the money must be in the bank that day.";
            return LifeOutcome.Done;
        }

        /// <summary>True for someone in the state of this city, or with a deal maker there.</summary>
        public bool CanBidIn(Person person, int city) => IsInStateOf(person, city) || (OfficeIn(person, Map.Cities[city].State)?.DealMaker ?? 0) > 0;

        private LifeOutcome DoToLot(Person person, Holding holding, EstateCommand command, out string message)
        {
            string address = AddressOf(holding);
            Auction? auction = Estate.AuctionOf(holding.Lot);
            if ((command is RepairLot && IsWorkedOn(holding.Lot)) || ((command is SetLetting || command is MoveInto || (command is UseLot && holding.Building >= 0)) && MustStayEmpty(holding.Lot))) return No("Builders are at work there.", out message);
            switch (command)
            {
                case UpgradeLot upgrade: return Upgrade(person, holding, upgrade, address, out message);
                case OrderBuilding order: return Order(person, holding, order.Building, order.Style, address, out message);
                case ChooseBuilder choose: return Choose(person, holding, choose, out message);
                case RushJob rush: return Rush(person, holding, rush, out message);
                case SellLot sell:
                    if (sell.Asking < Money.Zero) return No("Enter a price above $0.00.", out message);
                    if (auction != null) return No("This lot is already going to auction.", out message);
                    holding.Asking = sell.Asking;
                    holding.Offer = Money.Zero;
                    message = sell.Asking > Money.Zero ? address + " is for sale for " + sell.Asking + ". Buyers look at it every week." : address + " is no longer for sale.";
                    return LifeOutcome.Done;
                case CloseSale close: return Close(person, holding, close.Way, auction, address, out message);
                case UseLot use: return Use(person, holding, use.Use, address, out message);
                case SetLetting let: return Let(person, holding, let, out message);
                case HerdCommand herd: return DoToHerd(person, holding, herd, address, out message);
                case PaintLot paint: return Paint(person, holding, paint, address, out message);
                case RepairLot _: return Repair(person, holding, address, out message);
                case MoveInto _:
                    if (!CanLiveIn(holding)) return No("Nobody can live there.", out message);
                    if (Map.IsAbroad(Estate.CityOf(holding.Lot))) return No(HomeOnly, out message);
                    if (holding.IsHome) return No("You already live there.", out message);
                    if (holding.Let >= Estate.UnitsIn(Estate.KindOf(holding)!, holding)) return No("Every home there is let. Stop looking for tenants and wait until one leaves.", out message);
                    Money moving = MoveCostTo(person, Estate.CityOf(holding.Lot));
                    if (_ledger.Get(person.Cash).Balance < moving) return TooPoor(person, moving, out message);
                    MoveIn(person, holding);
                    message = "You now live at " + address + " in " + Map.PlaceName(person.City) + ".";
                    return LifeOutcome.Done;
                case AskReserveForLot loan: return BorrowFromReserve(person, holding, loan.Amount, address, out message);
                case TakeMortgage loan: return Remortgage(person, holding, loan, address, out message);
                default: return No("This version of the game does not know that action.", out message);
            }
        }

        private LifeOutcome Close(Person person, Holding holding, QuickSale way, Auction? auction, string address, out string message)
        {
            message = "";
            switch (way)
            {
                case QuickSale.TakeOffer:
                    if (auction != null && auction.Forced) return No("The bank is selling this lot at auction.", out message);
                    if (holding.Offer <= Money.Zero || Today > holding.OfferUntil) return No("There is no offer for this lot now.", out message);
                    Sell(person, holding, holding.Offer, _macro, holding.OfferBy);
                    break;
                case QuickSale.Now:
                    Sell(person, holding, Estate.QuickPrice(holding), _macro);
                    break;
                case QuickSale.Auction:
                    if (auction != null) return No("This lot is already going to auction.", out message);
                    holding.Asking = holding.Offer = Money.Zero;
                    auction = Estate.PutUp(holding, false);
                    message = address + " goes to auction on " + auction.Day.Words + ". The bidding starts at " + auction.Start + ".";
                    return LifeOutcome.Done;
                default: return No("That choice does not exist.", out message);
            }
            message = "You sold " + address + ".";
            return LifeOutcome.Done;
        }

        private LifeOutcome Let(Person person, Holding holding, SetLetting command, out string message)
        {
            BuildingKind? kind = Estate.KindOf(holding);
            if (kind == null) return No("There is no building to let.", out message);
            if (command.RentLevel < Estate.LowestRentLevel || command.RentLevel > Estate.HighestRentLevel || command.Care < Care.Full || command.Care > Care.None)
            {
                message = "The rent can be from half to one and a half times what neighbors ask.";
                return LifeOutcome.OutOfRange;
            }
            if (holding.Tenant >= 0) return No(holding.TenantName + " leases the whole building until " + holding.LeaseUntil.Words + ".", out message);
            if (holding.UsedBy != 0 && command.Letting) Estate.UseFor(holding, 0);
            if (command.Letting && Estate.UnitsOf(holding) == 0) return No("You live there, so there is nothing to let.", out message);
            holding.Letting = command.Letting;
            holding.RentLevel = command.RentLevel;
            holding.Care = command.Care;
            holding.Managed = command.Managed;
            CountHours(person);
            message = command.Letting ? "Saved. Empty units look for tenants at " + command.RentLevel * Fix.FromInt(100) + "% of the usual rent." : "Saved. No new tenants will move in.";
            return LifeOutcome.Done;
        }

        private LifeOutcome Repair(Person person, Holding holding, string address, out string message)
        {
            Money cost = Estate.RepairCost(holding);
            if (holding.Repairing) return No("Repairs are already under way until " + holding.RepairedOn.Words + ".", out message);
            if (cost <= Money.Zero) return No("There is nothing to repair.", out message);
            if (_ledger.Get(person.Cash).Balance < cost) return TooPoor(person, cost, out message);
            _ledger.Transfer(person.Cash, OutsideAccount, cost);
            Estate.StartRepairs(holding, cost);
            message = "Repairs at " + address + " cost " + cost + " and are done on " + holding.RepairedOn.Words + ".";
            return LifeOutcome.Done;
        }

        private LifeOutcome Remortgage(Person person, Holding holding, TakeMortgage command, string address, out string message)
        {
            MortgageTerms terms = Estate.Map.Mortgages;
            if (!terms.Years.Contains(command.Years)) return No("Banks do not lend for that long.", out message);
            if (Estate.AuctionOf(holding.Lot) != null) return No("This lot is going to auction.", out message);
            CreditOffer offer = MortgageFor(person, holding, Estate.ValueOf(holding), command.Years, holding.IsHome);
            if (!offer.Approved) return No(offer.Refusal, out message);
            Money owed = LifeEngine.OwedOn(person, holding.Loan), fee = command.Amount * terms.Fee;
            if (command.Amount > offer.Most || command.Amount <= Money.Zero)
            {
                message = "The bank lends up to " + offer.Most + " on this lot.";
                return LifeOutcome.OutOfRange;
            }
            if (_ledger.Get(person.Cash).Balance + command.Amount < owed + fee) return TooPoor(person, owed + fee - command.Amount, out message);
            int old = holding.Loan;
            holding.Loan = _life.OpenMortgage(person, "Mortgage on " + address, command.Amount, offer.Rate, command.Years, holding.IsHome && Estate.KindOf(holding)!.Units == 1, Today);
            if (old != 0) _life.ClearMortgage(person, old, Today);
            _ledger.Transfer(person.Cash, OutsideAccount, fee);
            message = "You borrowed " + command.Amount + " on " + address + (owed > Money.Zero ? " and paid off the old mortgage of " + owed : "") + ".";
            return LifeOutcome.Done;
        }

        /// <summary>Hours a week that businesses and tenants take.</summary>
        private void CountHours(Person person)
        {
            int hours = _estate?.HoursOf(person.Actor) ?? 0;
            if (_firms != null)
            {
                foreach (Firms.Firm firm in _firms.Firms) hours += firm.Owner == person.Actor ? firm.OwnerHours : 0;
            }
            if (_banks != null)
            {
                foreach (Banks.Bank bank in _banks.Banks) hours += bank.Owner == person.Actor ? bank.OwnerHours : 0;
            }
            person.BusinessHours = hours;
        }
    }
}
