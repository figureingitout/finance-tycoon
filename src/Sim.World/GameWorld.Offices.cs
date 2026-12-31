using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>A place that a scout found, with a price the owner should take.</summary>
    public readonly struct ScoutFind
    {
        public readonly Holding Lot;
        public readonly Money Asking;
        public readonly Money Value;
        public readonly Money Try;

        public ScoutFind(Holding lot, Money asking, Money value, Money @try)
        {
            Lot = lot;
            Asking = asking;
            Value = value;
            Try = @try;
        }
    }

    /// <summary>Offices in other states, and the people who do there what the player would have to travel for.</summary>
    public sealed partial class GameWorld
    {
        private static readonly Fix OfficeRooms = Fix.FromInt(3_200), OfficeOther = Fix.FromInt(600), OfficeSetUp = Fix.FromInt(9_000), OwnSetUp = Fix.FromInt(4_000);
        private readonly List<Office> _offices = new List<Office>();

        public IReadOnlyList<Office> Offices => _offices;

        public Office? OfficeIn(Person person, int state) => _offices.Find(item => item.Owner == person.Actor && item.State == state);

        private void SyncOffices(StateSync s)
        {
            s.List("offices", _offices, Office.Sync);
            if (s.Loading && HasEstate) CheckPlaces();
        }

        // ---- What it costs ---------------------------------------------------------------------------------

        /// <summary>A month's pay for somebody in an office, at the city's pay today.</summary>
        public Money OfficePay(OfficeJob job, int level, int city) => level <= 0 ? Money.Zero : Office.YearlyPay(job, level) * (_life.WageLevel * Map.Cities[city].Pay * CostsAgainstHome(city) * Fix.Ratio(1, 12));

        /// <summary>A month of rented rooms, or of running costs only in an own building.</summary>
        public Money OfficeRent(int city, bool own) => AtPrices(own ? OfficeOther : OfficeOther + OfficeRooms * _life.LifeIn(city).Rent);
        public Money OfficeSetUpCost(bool own) => AtPrices(own ? OwnSetUp : OfficeSetUp);

        /// <summary>What an office costs a month with everyone who works there.</summary>
        public Money OfficeCost(Office office) =>
            OfficeRent(office.City, office.Lot >= 0) + OfficePay(OfficeJob.DealMaker, office.DealMaker, office.City) + OfficePay(OfficeJob.Scout, office.Scout, office.City) + OfficePay(OfficeJob.Manager, 1, office.City) * Fix.FromInt(office.Managers);

        /// <summary>The part of this month that is still to come. The first of a month brings a new bill for all of it.</summary>
        private Fix RestOfMonth()
        {
            int days = GameDate.DaysInMonth(Today.Year, Today.Month);
            return Fix.Ratio(days - Today.Day + 1, days);
        }

        // ---- Property managers -----------------------------------------------------------------------------

        /// <summary>Tenants of a person in one state that somebody has to look after.</summary>
        public int TenantsIn(Person person, int state)
        {
            int count = 0;
            foreach (Holding holding in Estate.Holdings)
            {
                if (NeedsCare(holding, person) && Map.Cities[Estate.CityOf(holding.Lot)].State == state) count += Math.Max(1, holding.Let);
            }
            return count;
        }

        private bool NeedsCare(Holding holding, Person person) => IsMine(holding, person) && holding.Managed && holding.Tenant < 0 && holding.UsedBy == 0 && holding.Building >= 0;

        /// <summary>The buildings that bring the most rent come first. What is left over stays with agents.</summary>
        private void AssignManagers()
        {
            foreach (Holding holding in Estate.Holdings) holding.ByOffice = false;
            foreach (Office office in _offices)
            {
                int room = office.Settled * Office.TenantsEach;
                if (room == 0) continue;
                Person person = _life.PersonOf(office.Owner);
                var mine = new List<(Holding Lot, Money Rent)>();
                foreach (Holding holding in Estate.Holdings)
                {
                    if (NeedsCare(holding, person) && holding.Let > 0 && Map.Cities[Estate.CityOf(holding.Lot)].State == office.State) mine.Add((holding, Estate.RentNow(holding) * Fix.Ratio(1, holding.Let)));
                }
                mine.Sort((a, b) => a.Rent == b.Rent ? a.Lot.Lot.CompareTo(b.Lot.Lot) : b.Rent.CompareTo(a.Rent));
                foreach ((Holding holding, _) in mine)
                {
                    if (holding.Let > room) continue;
                    room -= holding.Let;
                    holding.ByOffice = true;
                }
            }
        }

        // ---- Scouts ----------------------------------------------------------------------------------------

        /// <summary>Places for sale in the office's state that cost less than they are worth, the best first.</summary>
        public List<ScoutFind> FindsOf(Office office)
        {
            var found = new List<(ScoutFind Find, Fix Part)>();
            int most = Office.FindsOf(office.Scout);
            if (most == 0) return new List<ScoutFind>();
            Person person = _life.PersonOf(office.Owner);
            foreach (int city in Map.States[office.State].Cities)
            {
                Fix off = person.Skills.Negotiation * MostTalk + VisitGets(person, city);
                for (int place = Map.Cities[city].First; place < Map.Cities[city].First + MapSettings.PerCity; place++)
                {
                    foreach (Lot lot in Estate.Lots.In(place))
                    {
                        Holding holding = Estate.Of(lot);
                        if (holding.Owner != null || Estate.AuctionOf(holding.Lot) != null) continue;
                        Listing listing = Estate.ListingOf(holding);
                        if (!listing.ForSale) continue;
                        Money value = Estate.ValueOf(holding), offer = Estate.LikelyPrice(listing, off, Office.GuessOf(office.Scout));
                        Fix part = Fix.Ratio(offer.Cents, Math.Max(1, value.Cents));
                        if (part < Fix.Ratio(98, 100) && JobOn(holding.Lot) == null) found.Add((new ScoutFind(holding, listing.Asking, value, offer), part));
                    }
                }
            }
            found.Sort((a, b) => a.Part == b.Part ? a.Find.Lot.Lot.CompareTo(b.Find.Lot.Lot) : a.Part.CompareTo(b.Part));
            var best = new List<ScoutFind>();
            for (int i = 0; i < found.Count && i < most; i++) best.Add(found[i].Find);
            return best;
        }

        // ---- Every month -----------------------------------------------------------------------------------

        /// <summary>Right after rents came in. An office is paid for a month ahead.</summary>
        private void StepOffices()
        {
            if (_estate == null || Hour != GoodsHour || _offices.Count == 0) return;
            bool changed = LeaveSoldBuildings();
            if (Today.Day == 1)
            {
                changed = true;
                for (int i = 0; i < _offices.Count; i++)
                {
                    Office office = _offices[i];
                    Person person = _life.PersonOf(office.Owner);
                    string state = Map.States[office.State].Name;
                    if (person.IsGone)
                    {
                        CloseDown(office);
                        i--;
                        continue;
                    }
                    Money cost = OfficeCost(office);
                    if (_ledger.Get(person.Cash).Balance < cost)
                    {
                        Tell(person.Actor, NoticeKind.Urgent, "You could not pay " + cost + " for your office in " + state + ". It is closed, and the people there have left.", NoticeTopic.Offices, default, office.State);
                        CloseDown(office);
                        i--;
                        continue;
                    }
                    _ledger.Transfer(person.Cash, OutsideAccount, cost);
                    office.LastCost = cost;
                    office.Settled = office.Managers;
                    office.Unused += cost;
                    LowerProfit(person, office);
                    Tell(person.Actor, NoticeKind.Quiet, "Your office in " + state + " for this month: pay, rent and running costs.", NoticeTopic.Offices, cost, office.State);
                    int finds = office.Scout == 0 ? 0 : FindsOf(office).Count;
                    if (finds > 0) Tell(person.Actor, NoticeKind.Info, office.ScoutName + ", your scout in " + state + ", found " + finds + (finds == 1 ? " place" : " places") + " priced below what they are worth.", NoticeTopic.Offices, default, office.State);
                }
            }
            if (changed) AssignManagers();
        }

        /// <summary>What an office costs lowers the taxed profit from rent, this month or later.</summary>
        private void LowerProfit(Person person, Office office)
        {
            Tax.TaxYear year = _taxes.FileOf(person.Actor).Year;
            Money used = Money.Min(office.Unused, Money.Max(Money.Zero, year.PassedProfit));
            year.PassedProfit -= used;
            office.Unused -= used;
        }

        /// <summary>An office cannot stay in a building that was sold or let as a whole. It moves into rented rooms.</summary>
        private bool LeaveSoldBuildings()
        {
            bool changed = false;
            foreach (Office office in _offices)
            {
                if (office.Lot < 0) continue;
                Holding? holding = Estate.Find(office.Lot);
                if (holding != null && holding.Owner == office.Owner && holding.HasOffice) continue;
                office.Lot = -1;
                changed = true;
                Tell(office.Owner, NoticeKind.Info, "Your office in " + Map.States[office.State].Name + " moved into rented rooms, because its building is no longer yours.", NoticeTopic.Offices, default, office.State);
            }
            return changed;
        }

        private void CloseDown(Office office)
        {
            if (office.Lot >= 0 && Estate.Find(office.Lot) is Holding holding && holding.Owner == office.Owner) holding.HasOffice = false;
            _offices.Remove(office);
            AssignManagers();
        }

        private void GiveUpOffices(Person person)
        {
            for (int i = _offices.Count - 1; i >= 0; i--) if (_offices[i].Owner == person.Actor) CloseDown(_offices[i]);
        }

        // ---- What people can do ----------------------------------------------------------------------------

        /// <summary>Why a building of the person cannot hold an office, or null if it can.</summary>
        public string? NoOfficeAt(Person person, Holding holding)
        {
            BuildingKind? kind = Estate.KindOf(holding);
            if (!IsMine(holding, person)) return "You do not own that building.";
            if (kind == null || Map.Uses[kind.Use].Id != "offices") return "Only an office building can hold your office.";
            if (holding.HasOffice) return "Your office is already there.";
            if (holding.Tenant >= 0) return holding.TenantName + " leases the whole building until " + holding.LeaseUntil.Words + ".";
            if (holding.UsedBy != 0) return "One of your businesses uses the whole building.";
            if (MustStayEmpty(holding.Lot)) return "Builders are at work there.";
            return holding.Let >= Estate.UnitsOf(holding) ? "Every office there is let. Stop looking for tenants and wait until one leaves." : null;
        }

        private LifeOutcome Open(Person person, int city, int lot, out string message)
        {
            int state = Map.Cities[city].State;
            Office? office = OfficeIn(person, state);
            Holding? building = lot < 0 ? null : Estate.Find(lot);
            if (lot >= 0)
            {
                if (building == null || Estate.CityOf(lot) != city) return No("That building is not in this city.", out message);
                if (NoOfficeAt(person, building) is string problem) return No(problem, out message);
            }
            else if (office != null && office.Lot < 0 && office.City == city) return No("You already have rooms there.", out message);
            if (building == null && office != null && office.Managers > Office.ManagersInRooms) return No("Rented rooms hold " + Office.ManagersInRooms + " property managers, and you have " + office.Managers + ".", out message);
            bool own = building != null;
            Money cost = OfficeSetUpCost(own) + (office == null || (office.Lot >= 0 && !own) ? OfficeRent(city, own) * RestOfMonth() : Money.Zero);
            if (_ledger.Get(person.Cash).Balance < cost) return TooPoor(person, cost, out message);
            _ledger.Transfer(person.Cash, OutsideAccount, cost);
            bool isNew = office == null;
            if (office == null)
            {
                office = new Office { Owner = person.Actor, State = state, Since = Today };
                _offices.Add(office);
            }
            else if (office.Lot >= 0) Estate.Find(office.Lot)!.HasOffice = false;
            office.City = city;
            office.Lot = lot < 0 ? -1 : lot;
            office.Unused += cost;
            if (building != null) building.HasOffice = true;
            message = (isNew ? "Your office in " + Map.PlaceName(city) + " is open" : "Your office moved to " + Map.PlaceName(city)) + (building != null ? ", at " + AddressOf(building) : "") + ". It cost " + cost + "." + (isNew ? " Now hire people for it." : "");
            return LifeOutcome.Done;
        }

        private LifeOutcome Staff(Person person, Office office, OfficeJob job, int level, out string message)
        {
            int most = job == OfficeJob.Manager ? (office.Lot >= 0 ? Office.MostManagers : Office.ManagersInRooms) : Office.BestLevel, before = office.LevelOf(job);
            if (job < OfficeJob.DealMaker || job > OfficeJob.Manager) return No("There is no such work in an office.", out message);
            if (level < 0 || level > most)
            {
                message = job == OfficeJob.Manager && office.Lot < 0 ? "Rented rooms hold " + most + " property managers. An office building of your own holds more." : "Choose from 0 to " + most + ".";
                return LifeOutcome.OutOfRange;
            }
            if (level == before) return No("Nothing changes.", out message);
            Money pay = job == OfficeJob.Manager ? OfficePay(job, 1, office.City) * Fix.FromInt(Math.Max(0, level - before)) : level > before ? OfficePay(job, level, office.City) - OfficePay(job, before, office.City) : Money.Zero;
            pay *= RestOfMonth();
            if (_ledger.Get(person.Cash).Balance < pay) return TooPoor(person, pay, out message);
            _ledger.Transfer(person.Cash, OutsideAccount, pay);
            office.Unused += pay;
            string state = Map.States[office.State].Name, paid = pay > Money.Zero ? " The rest of this month costs " + pay + "." : "";
            if (job == OfficeJob.Manager)
            {
                office.Managers = level;
                office.Settled = Math.Min(office.Settled, level);
                AssignManagers();
                message = (level == 0 ? "Nobody looks after your buildings in " + state + " now. Agents do it for a part of the rent." : (level == 1 ? "One property manager works" : level + " property managers work") + " in " + state + " now." + (level > before ? " New ones take over on the first of the month." : "")) + paid;
                return LifeOutcome.Done;
            }
            string name = level == 0 ? "" : NewName(office, job, level);
            string who = job == OfficeJob.DealMaker ? "deal maker" : "scout";
            message = level == 0 ? (job == OfficeJob.DealMaker ? office.DealMakerName : office.ScoutName) + " does not work for you anymore." : name + " is your " + who + " in " + state + " now." + paid;
            if (job == OfficeJob.DealMaker)
            {
                office.DealMaker = level;
                office.DealMakerName = name;
            }
            else
            {
                office.Scout = level;
                office.ScoutName = name;
            }
            return LifeOutcome.Done;
        }

        private LifeOutcome Shut(Office office, out string message)
        {
            message = "Your office in " + Map.States[office.State].Name + " is closed.";
            CloseDown(office);
            return LifeOutcome.Done;
        }

        private string NewName(Office office, OfficeJob job, int level)
        {
            Rng rng = Rng.ForStream(Seed, "office:" + office.State + ":" + (int)job + ":" + level + ":" + Today.DayNumber);
            Nation? abroad = Map.States[office.State].Abroad;
            List<string> families = abroad?.Owners ?? Map.Owners;
            string last = families[(int)rng.NextBelow(families.Count)];
            if (abroad != null) return abroad.FirstNames[(int)rng.NextBelow(abroad.FirstNames.Count)] + " " + last;
            if (Settings.Family == null) return last;
            List<string> names = Settings.Family.NamesOf(rng.NextBelow(2) == 0 ? Gender.Man : Gender.Woman);
            return names[(int)rng.NextBelow(names.Count)] + " " + last;
        }
    }
}
