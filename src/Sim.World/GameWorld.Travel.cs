using System;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>What one way of getting to a city takes and costs, one way.</summary>
    public readonly struct Journey
    {
        public readonly TripWay Way;
        public readonly bool IsPossible;
        public readonly int Hours;
        public readonly Money Cost;

        public Journey(TripWay way, bool isPossible, int hours, Money cost)
        {
            Way = way;
            IsPossible = isPossible;
            Hours = hours;
            Cost = cost;
        }
    }

    /// <summary>Home cities, moving and trips.</summary>
    public sealed partial class GameWorld
    {
        public const int MostNights = 30;

        /// <summary>What an owner takes off the price for someone who comes to see them.</summary>
        public static readonly Fix VisitDiscount = Fix.Ratio(4, 100);

        private const int DrivingDay = 11, MilesPerHour = 55, FlyingMiles = 500;
        private static readonly Fix RoadsBend = Fix.Ratio(12, 10);
        private static readonly Fix PerMileDriven = Fix.Ratio(45, 100), PerMileFlown = Fix.Ratio(11, 100), PerMileChartered = Fix.FromInt(11), PerMileMoved = Fix.Ratio(25, 10);
        private static readonly Fix Ticket = Fix.FromInt(95), Charter = Fix.FromInt(3_500), Hotel = Fix.FromInt(150), Motel = Fix.FromInt(110), Movers = Fix.FromInt(1_500);

        private MapSettings Map => Estate.Map;

        private void SetUpPlaces() => _life.LifeOf = city =>
        {
            City place = Map.Cities[city];
            Fix times = CostsAgainstHome(city);
            return new CityLife(place.Rent * Estate.Market.HomeRentIn(city) * times, place.Prices * times, place.Pay * times);
        };

        /// <summary>A new person begins at home. The first year is taxed as if they had always lived there.</summary>
        private void SettleIn(Person person, int city)
        {
            person.City = city;
            PayTaxWhere(person, true);
        }

        /// <summary>State income tax compared with the country's average.</summary>
        public Fix TaxShareOf(int city) => Settings.Tax.LocalIncome == Fix.Zero ? Fix.One : Map.StateOf(city).IncomeTax / Settings.Tax.LocalIncome;

        /// <summary>State income tax on a dollar earned in a city today.</summary>
        public Fix IncomeTaxIn(int city) => _taxes.Rules.LocalRate(TaxShareOf(city));

        private void PayTaxWhere(Person person, bool atStart)
        {
            Fix share = TaxShareOf(person.City);
            _taxes.Move(_taxes.FileOf(person.Actor), share, Today, atStart);
            foreach (Family family in _families)
            {
                if (family.Actor == person.Actor) foreach (Trust trust in family.Trusts) _taxes.Move(_taxes.FileOf(trust.Actor), share, Today, atStart);
            }
        }

        /// <summary>For a game saved before people had home cities: they live where their own home stands, or in the map's ordinary city.</summary>
        private void FindHomes()
        {
            foreach (Person person in _life.People)
            {
                if (person.City >= 0) continue;
                SettleIn(person, person.OwnsHome ? Estate.CityOf(person.HomeLot) : Map.HomeCity);
                person.FreeMove = !person.OwnsHome;
            }
        }

        private void CheckPlaces()
        {
            int cities = Map.Cities.Count;
            foreach (Person person in _life.People)
            {
                if (person.City < 0 || person.City >= Map.HomeCities || person.Trip.City >= cities) throw new ArgumentException("This save has a person in a city that is not on the map.");
            }
            foreach (Office office in _offices)
            {
                if (office.City < 0 || office.City >= cities || Map.Cities[office.City].State != office.State || !_life.IsPerson(office.Owner)) throw new ArgumentException("This save has an office that is not on the map.");
            }
        }

        // ---- Where somebody is -----------------------------------------------------------------------------

        /// <summary>The city a person is in now, or -1 while they are on the way.</summary>
        public int CityNow(Person person) => !person.Trip.IsOn ? person.City : person.Trip.IsThere(_clock.Tick) ? person.Trip.City : -1;

        /// <summary>True if the person is in the state of this city.</summary>
        public bool IsInStateOf(Person person, int city)
        {
            int now = CityNow(person);
            return now >= 0 && Map.Cities[now].State == Map.Cities[city].State;
        }

        /// <summary>What sitting down with the owner gets off a price here: the person's own visit, or the deal maker's.</summary>
        public Fix VisitGets(Person person, int city)
        {
            Fix sent = Office.DiscountOf(OfficeIn(person, Map.Cities[city].State)?.DealMaker ?? 0);
            return IsInStateOf(person, city) ? Fix.Max(VisitDiscount, sent) : sent;
        }

        /// <summary>What a mile with that aircraft costs today.</summary>
        public Money MileCost(ThingKind kind) => AtPrices(kind.PerMile);

        /// <summary>One way of getting from one city to another at today's prices.</summary>
        public Journey JourneyBy(Person person, TripWay way, int from, int to)
        {
            long miles = Map.MilesBetween(from, to);
            if (way == TripWay.Own)
            {
                // No airport, no line, no waiting: the crew is ready whenever the owner is.
                ThingKind? own = AircraftFor(person, miles);
                return new Journey(way, own != null, 1, own == null ? Money.Zero : AtPrices(Fix.FromInt(miles) * own.PerMile));
            }
            if (way == TripWay.Drive)
            {
                long road = (Fix.FromInt(miles) * RoadsBend).Raw / Fix.Scale;
                int driving = 1 + (int)(road / MilesPerHour), stops = (driving - 1) / DrivingDay;
                return new Journey(way, Map.StateOf(from).ByRoad && Map.StateOf(to).ByRoad, driving + stops * (24 - DrivingDay), AtPrices(Fix.FromInt(road) * PerMileDriven + Motel * Fix.FromInt(stops)));
            }
            int flying = 1 + (int)(miles / FlyingMiles);
            return way == TripWay.Charter ? new Journey(way, true, flying + 1, AtPrices(Charter + Fix.FromInt(miles) * PerMileChartered)) : new Journey(way, true, flying + 3, AtPrices(Ticket + Fix.FromInt(miles) * PerMileFlown));
        }

        private Money AtPrices(Fix dollars) => Money.FromCents(WideMath.MulDiv(dollars.Raw, 100, Fix.Scale)) * _macro.PriceLevel;

        /// <summary>What a night in a city costs this person: nothing where they own an empty home.</summary>
        public Money NightIn(Person person, int city) => HasBedIn(person, city) ? Money.Zero : AtPrices(Hotel) * (Map.Cities[city].Prices * CostsAgainstHome(city));

        private bool HasBedIn(Person person, int city)
        {
            if (person.City == city) return true;
            foreach (Holding holding in Estate.Holdings)
            {
                if (IsMine(holding, person) && CanLiveIn(holding) && Estate.CityOf(holding.Lot) == city && holding.Let < Estate.UnitsOf(holding) && !holding.Renovating && holding.Tenant < 0) return true;
            }
            return false;
        }

        /// <summary>What a whole trip costs: there, the nights, and home.</summary>
        public Money TripCost(Person person, int city, TripWay way, int nights)
        {
            int from = CityNow(person);
            return from < 0 ? Money.Zero : JourneyBy(person, way, from, city).Cost + NightIn(person, city) * Fix.FromInt(nights) + JourneyBy(person, way, city, person.City).Cost;
        }

        /// <summary>What movers take to bring everything to a home in a city.</summary>
        public Money MoveCostTo(Person person, int city) =>
            person.FreeMove && city != person.City ? Money.Zero : AtPrices(Movers + (city == person.City ? Fix.Zero : Fix.FromInt(Map.MilesBetween(person.City, city)) * PerMileMoved));

        // ---- Every hour ------------------------------------------------------------------------------------

        private void StepTrips()
        {
            if (_estate == null) return;
            long now = _clock.Tick;
            foreach (Person person in _life.People)
            {
                Trip trip = person.Trip;
                if (!trip.IsOn) continue;
                if (now == trip.Arrives && trip.Arrives < trip.TurnsBack)
                    TellTrip(person, "You are in " + Map.PlaceName(trip.City) + " until " + DayOf(trip.TurnsBack).Words + ". You can bid at auctions and meet owners all over " + Map.StateOf(trip.City).Name + ".");
                if (now < trip.Home) continue;
                trip.End();
                TellTrip(person, "You are back home in " + Map.PlaceName(person.City) + ".");
            }
        }

        private GameDate DayOf(long tick) => Today.AddDays((int)((tick - _clock.Tick + Hour) / GameClock.TicksPerDay));
        private void TellTrip(Person person, string text) => Tell(person.Actor, NoticeKind.Info, text, NoticeTopic.Travel);

        // ---- What people can do ----------------------------------------------------------------------------

        private CommandCode ApplyToPlace(Person person, PlaceCommand command, out string message)
        {
            if (_estate == null) return Deny("This world has no map.", out message);
            LifeOutcome outcome;
            if (command is GoHome) outcome = TurnBack(person, out message);
            else if (command is StaffOffice || command is CloseOffice)
            {
                Office? office = OfficeIn(person, Map.States.FindIndex(state => state.Id == command.Place));
                outcome = office == null ? No("You have no office there.", out message) : command is StaffOffice staff ? Staff(person, office, staff.Job, staff.Level, out message) : Shut(office, out message);
            }
            else
            {
                int city = Map.FindCity(command.Place);
                outcome = city < 0 ? No("That city is not on the map.", out message)
                    : command is MoveToCity ? Move(person, city, out message)
                    : command is TakeTrip trip ? Travel(person, city, trip.Way, trip.Nights, out message)
                    : command is OpenOffice open ? Open(person, city, open.Lot, out message)
                    : No("This version of the game does not know that action.", out message);
            }
            AnnounceNotices();
            return CodeOf(outcome);
        }

        private LifeOutcome Move(Person person, int city, out string message)
        {
            if (city == person.City) return No("You already live there.", out message);
            if (Map.IsAbroad(city)) return No(HomeOnly, out message);
            Money cost = MoveCostTo(person, city);
            if (_ledger.Get(person.Cash).Balance < cost) return TooPoor(person, cost, out message);
            bool owned = person.OwnsHome;
            _ledger.Transfer(person.Cash, OutsideAccount, cost);
            if (owned)
            {
                Estate.Find(person.HomeLot)!.IsHome = false;
                _life.LeaveOwnHome(person);
            }
            Relocate(person, city);
            message = "You live in " + Map.PlaceName(city) + " now." + (cost > Money.Zero ? " The move cost " + cost + "." : "") + (person.Job.Length > 0 ? " Your job there pays " + person.YearlyPay + " a year." : "")
                + (owned ? " You sleep on a friend's couch until you choose a home." : "");
            return LifeOutcome.Done;
        }

        /// <summary>Everything that follows a person to a new city. They go straight there, also from a trip.</summary>
        private void Relocate(Person person, int city)
        {
            person.Trip.End();
            if (person.City == city) return;
            person.FreeMove = false;
            _life.LiveIn(person, city);
            PayTaxWhere(person, false);
        }

        private LifeOutcome Travel(Person person, int city, TripWay way, int nights, out string message)
        {
            int from = CityNow(person);
            if (from < 0) return No("You are on the way. Wait until you are there.", out message);
            if (from == city) return No("You are already there.", out message);
            if (city == person.City) return TurnBack(person, out message);
            if (way < TripWay.Drive || way > TripWay.Own || nights < 1 || nights > MostNights)
            {
                message = "Stay from 1 to " + MostNights + " nights.";
                return LifeOutcome.OutOfRange;
            }
            Journey there = JourneyBy(person, way, from, city), back = JourneyBy(person, way, city, person.City);
            if (!there.IsPossible || !back.IsPossible) return No(way == TripWay.Own ? "You own nothing that flies that far." : "There is no road there. Take a plane.", out message);
            Money cost = TripCost(person, city, way, nights);
            if (_ledger.Get(person.Cash).Balance < cost) return TooPoor(person, cost, out message);
            _ledger.Transfer(person.Cash, OutsideAccount, cost);
            Trip trip = person.Trip;
            trip.City = city;
            trip.Way = way;
            trip.Left = _clock.Tick;
            trip.Arrives = trip.Left + there.Hours;
            trip.TurnsBack = trip.Arrives + nights * GameClock.TicksPerDay;
            trip.Home = trip.TurnsBack + back.Hours;
            message = "You are on your way to " + Map.PlaceName(city) + ". The trip cost " + cost + ", and you are back home on " + DayOf(trip.Home).Words + ".";
            return LifeOutcome.Done;
        }

        private LifeOutcome TurnBack(Person person, out string message)
        {
            Trip trip = person.Trip;
            long now = _clock.Tick, back = trip.Home - trip.TurnsBack;
            if (!trip.IsOn) return No("You are at home.", out message);
            if (now >= trip.TurnsBack) return No("You are already on your way home.", out message);
            if (trip.IsBound(now)) back = Math.Max(1, now - trip.Left);
            trip.Arrives = Math.Min(trip.Arrives, now);
            trip.TurnsBack = now;
            trip.Home = now + back;
            message = "You are on your way home, and there on " + DayOf(trip.Home).Words + ".";
            return LifeOutcome.Done;
        }
    }
}
