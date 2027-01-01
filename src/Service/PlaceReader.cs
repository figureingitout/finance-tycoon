using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>The map as it is on the first day, for picking a home before a run starts.</summary>
    public static class FirstDay
    {
        public static CountryView Country(MapSettings map, int home)
        {
            var view = new CountryView { Exists = true, Home = home, Now = home };
            for (int i = 0; i < map.HomeCities; i++)
            {
                City city = map.Cities[i];
                State state = map.States[city.State];
                view.Cities.Add(new CityQuote { Index = i, Id = city.Id, Name = city.Name, State = city.State, StateId = state.Id, StateName = state.Name, About = city.About, X = city.X, Y = city.Y, Size = city.Size, Rent = city.Rent, Prices = city.Prices, Pay = city.Pay });
            }
            for (int i = 0; i < map.HomeStates; i++)
            {
                State state = map.States[i];
                view.States.Add(new StateView { Index = i, Id = state.Id, Name = state.Name, IncomeTax = state.IncomeTax, PropertyTax = state.PropertyTax, ByRoad = state.ByRoad, Land = state.Land, Cities = state.Cities });
            }
            return view;
        }
    }

    /// <summary>Builds what screens show about states, moving, trips and offices. Never changes the world.</summary>
    internal static class PlaceReader
    {
        public static StateView State(GameWorld world, int index, List<CityQuote> cities)
        {
            State state = world.Estate.Map.States[index];
            var view = new StateView
            {
                Index = index, Id = state.Id, Name = state.Name, Abroad = NationReader.Of(world, state), ByRoad = state.ByRoad, Land = state.Land, Cities = state.Cities, HasOffice = world.OfficeIn(world.PlayerPerson, index) != null,
                IncomeTax = world.IncomeTaxIn(state.Cities[0]), PropertyTax = world.Estate.Market.PropertyTaxIn(state.Cities[0]),
            };
            foreach (int city in state.Cities) view.Mine += cities[city].Mine;
            if (view.Abroad != null && world.HasFirms)
                foreach (Firm firm in world.Firms.Firms)
                    if (firm.IsAbroad && firm.Owner == world.Player && world.NationOfTrade(firm.Country).State == index) view.Firms++;
            return view;
        }

        // ---- Living there -----------------------------------------------------------------------------------

        public static CityLifeView LifeIn(GameWorld world, int city)
        {
            Person person = world.PlayerPerson;
            CityLife there = world.Life.LifeIn(city), home = world.Life.LifeIn(person.City);
            var view = new CityLifeView
            {
                IsHome = person.City == city, IsNow = world.CityNow(person) == city, PayHome = person.Job.Length == 0 ? Money.Zero : person.YearlyPay, PayThere = person.Job.Length == 0 ? Money.Zero : person.YearlyPay * (there.Pay / home.Pay),
                IncomeTaxThere = world.IncomeTaxIn(city), IncomeTaxHome = world.IncomeTaxIn(person.City), PropertyTaxThere = world.Estate.Market.PropertyTaxIn(city), PropertyTaxHome = world.Estate.Market.PropertyTaxIn(person.City),
                MoveCost = world.MoveCostTo(person, city), LeavesOwnHome = person.OwnsHome, HomePlace = world.Estate.Map.PlaceName(person.City),
            };
            for (int i = 0; i < world.Life.Settings.Living.Count; i++)
            {
                LivingKind kind = world.Life.Settings.Living[i];
                LivingOption option = world.Life.LivingChoice(person, i);
                if (i != LifeEngine.HousingIndex)
                {
                    view.OtherThere += world.Life.MonthlyCost(there, kind, option);
                    view.OtherHome += world.Life.MonthlyCost(home, kind, option);
                    continue;
                }
                if (person.OwnsHome || option.MonthlyCost <= Money.Zero) option = kind.Options[kind.Options.Count / 2];
                view.Renting = option.Name;
                view.RentThere = world.Life.MonthlyCost(there, kind, option);
                view.RentHome = world.Life.MonthlyCost(home, kind, option);
            }
            return view;
        }

        // ---- Trips ------------------------------------------------------------------------------------------

        private static GameDate DayOf(GameWorld world, long tick) => world.Today.AddDays((int)((tick - world.CurrentTick + world.Hour) / GameClock.TicksPerDay));

        public static TravelView Travel(GameWorld world)
        {
            var view = new TravelView { Exists = world.HasEstate };
            if (!world.HasEstate) return view;
            Person person = world.PlayerPerson;
            MapSettings map = world.Estate.Map;
            view.Home = person.City;
            view.HomePlace = map.PlaceName(person.City);
            view.FreeMove = person.FreeMove;
            view.Now = world.CityNow(person);
            view.NowPlace = view.Now < 0 ? "" : map.PlaceName(view.Now);
            Trip trip = person.Trip;
            if (trip.IsOn)
            {
                view.IsAway = true;
                view.TripCity = trip.City;
                view.TripPlace = map.PlaceName(trip.City);
                view.Way = trip.Way;
                view.IsBound = trip.IsBound(world.CurrentTick);
                view.IsThere = trip.IsThere(world.CurrentTick);
                view.Arrives = DayOf(world, trip.Arrives);
                view.Leaves = DayOf(world, trip.TurnsBack);
                view.BackHome = DayOf(world, trip.Home);
            }
            foreach (Office office in world.Offices)
            {
                if (office.Owner == world.Player) view.Offices.Add(Summary(world, office.State, office));
            }
            view.Offices.Sort((a, b) => string.CompareOrdinal(a.StateName, b.StateName));
            return view;
        }

        /// <summary>What a trip would take and cost, or null if there is no such city or the player is on the way somewhere or already there.</summary>
        public static TripPlanView? Trip(GameWorld world, int city, int nights)
        {
            if (!world.HasEstate || city < 0 || city >= world.Estate.Map.Cities.Count || nights < 1 || nights > GameWorld.MostNights) return null;
            Person person = world.PlayerPerson;
            MapSettings map = world.Estate.Map;
            int from = world.CityNow(person);
            if (from < 0 || from == city) return null;
            Money night = world.NightIn(person, city);
            var view = new TripPlanView
            {
                City = city, CityId = map.Cities[city].Id, Place = map.PlaceName(city), StateName = map.StateOf(city).Name, From = map.PlaceName(from), Miles = map.MilesBetween(from, city), Nights = nights, Night = night, HasBed = night == Money.Zero, Cash = world.GetAccount(person.Cash).Balance,
            };
            for (TripWay way = TripWay.Drive; way <= TripWay.Own; way++)
            {
                if (way == TripWay.Own && !world.HasAircraft(person)) continue;
                Journey there = world.JourneyBy(person, way, from, city), back = world.JourneyBy(person, way, city, person.City);
                long arrives = world.CurrentTick + there.Hours, home = arrives + nights * GameClock.TicksPerDay + back.Hours;
                var item = new JourneyView
                {
                    Way = way, IsPossible = there.IsPossible && back.IsPossible, Hours = there.Hours, Cost = world.TripCost(person, city, way, nights), Arrives = DayOf(world, arrives), Home = DayOf(world, home),
                };
                if (person.Job.Length > 0)
                {
                    for (GameDate day = world.Today; day < item.Home; day = day.AddDays(1)) if (day.Weekday >= 1 && day.Weekday <= 5) item.Workdays++;
                    item.LostPay = person.YearlyPay * Fix.Ratio(item.Workdays, 260);
                }
                view.Ways.Add(item);
            }
            return view;
        }

        // ---- Offices ----------------------------------------------------------------------------------------

        private static OfficeView Summary(GameWorld world, int state, Office? office)
        {
            MapSettings map = world.Estate.Map;
            var view = new OfficeView { State = state, StateId = map.States[state].Id, StateName = map.States[state].Name };
            if (office == null) return view;
            view.IsOpen = true;
            view.City = office.City;
            view.Place = map.PlaceName(office.City);
            view.Lot = office.Lot;
            view.Address = office.Lot < 0 ? "" : world.AddressOf(world.Estate.Find(office.Lot)!);
            view.Since = office.Since;
            view.Monthly = world.OfficeCost(office);
            view.Rooms = world.OfficeRent(office.City, office.Lot >= 0);
            view.DealMaker = office.DealMaker;
            view.Scout = office.Scout;
            view.DealMakerName = office.DealMakerName;
            view.ScoutName = office.ScoutName;
            view.Managers = office.Managers;
            view.MostManagers = office.Lot < 0 ? Office.ManagersInRooms : Office.MostManagers;
            return view;
        }

        public static OfficeView? OfficeIn(GameWorld world, int state)
        {
            if (!world.HasEstate || state < 0 || state >= world.Estate.Map.States.Count) return null;
            Person person = world.PlayerPerson;
            Estate estate = world.Estate;
            Office? office = world.OfficeIn(person, state);
            OfficeView view = Summary(world, state, office);
            view.Cash = world.GetAccount(person.Cash).Balance;
            view.Tenants = world.TenantsIn(person, state);
            foreach (int city in estate.Map.States[state].Cities)
            {
                view.Sites.Add(new OfficeSiteView
                {
                    City = city, CityId = estate.Map.Cities[city].Id, Place = estate.Map.PlaceName(city), SetUp = world.OfficeSetUpCost(false), Monthly = world.OfficeRent(city, false), Current = office != null && office.Lot < 0 && office.City == city,
                });
            }
            foreach (Holding holding in estate.Holdings)
            {
                if (holding.Owner != world.Player) continue;
                int city = estate.CityOf(holding.Lot);
                if (estate.Map.Cities[city].State != state) continue;
                if (holding.Managed && holding.Tenant < 0 && holding.UsedBy == 0 && holding.Building >= 0)
                {
                    Money fee = estate.RentNow(holding) * Estate.AgentFee;
                    if (holding.ByOffice) { view.Covered += holding.Let; view.Saved += fee; }
                    else view.AgentFees += fee;
                }
                if (holding.HasOffice || world.NoOfficeAt(person, holding) == null)
                {
                    view.Sites.Add(new OfficeSiteView
                    {
                        City = city, CityId = estate.Map.Cities[city].Id, Place = estate.Map.PlaceName(city), Lot = holding.Lot, Address = world.AddressOf(holding), SetUp = world.OfficeSetUpCost(true), Monthly = world.OfficeRent(city, true), Current = holding.HasOffice,
                    });
                }
            }
            int place = office?.City ?? estate.Map.States[state].Cities[0];
            view.ManagerPay = world.OfficePay(OfficeJob.Manager, 1, place);
            for (int level = 0; level <= Office.BestLevel; level++)
            {
                view.DealMakers.Add(new StaffChoiceView { Level = level, MonthlyPay = world.OfficePay(OfficeJob.DealMaker, level, place), GetsOff = Office.DiscountOf(level), Chosen = view.IsOpen && view.DealMaker == level });
                view.Scouts.Add(new StaffChoiceView { Level = level, MonthlyPay = world.OfficePay(OfficeJob.Scout, level, place), Finds = Office.FindsOf(level), Chosen = view.IsOpen && view.Scout == level });
            }
            if (office == null) return view;
            foreach (ScoutFind find in world.FindsOf(office)) view.Finds.Add(new FindView { Lot = EstateReader.QuoteOf(world, find.Lot.Lot), Value = find.Value, Try = find.Try });
            return view;
        }
    }
}
