using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;

namespace Tycoon.Sim.Property
{
    /// <summary>One use of space in one neighborhood. Space is measured against what there was when the map opened.</summary>
    public sealed class Space
    {
        /// <summary>A year's rent for one square foot.</summary>
        public Fix Rent { get; internal set; }

        /// <summary>What one square foot sells for.</summary>
        public Fix Price { get; internal set; }
        public Fix Built { get; internal set; }

        /// <summary>The most there ever was. Empty land that was built on stays built on.</summary>
        public Fix Peak { get; internal set; }

        /// <summary>Space that builders are working on.</summary>
        public Fix Underway { get; internal set; }
        public Fix Taken { get; internal set; }

        /// <summary>How far prices moved over about the last year, before inflation.</summary>
        public Fix Trend { get; internal set; }

        /// <summary>The part that stands empty.</summary>
        public Fix Empty => Fix.Max(Fix.Zero, Fix.One - Taken / Built);

        /// <summary>Yearly rent of a full building as a part of its price.</summary>
        public Fix RentYield => Rent / Price;
    }

    /// <summary>How a city is doing apart from the country.</summary>
    public sealed class CityState
    {
        /// <summary>Jobs above (+) or below (-) the city's long run, as a part.</summary>
        public Fix Wave { get; internal set; }
        public Fix Push { get; internal set; }

        /// <summary>Growth beyond the country's since the map opened, as a power of e.</summary>
        public Fix Grown { get; internal set; }

        /// <summary>What events did to prices here, as a power of e. It fades over the years.</summary>
        public Fix Liked { get; internal set; }

        /// <summary>The price and rent of homes against the first day, one for each quarter, in ten-thousandths.</summary>
        public List<long> HomePrices { get; } = new List<long>();
        public List<long> HomeRents { get; } = new List<long>();

        internal static CityState Sync(StateSync s, CityState item)
        {
            item ??= new CityState();
            item.Wave = s.Value("wave", item.Wave);
            item.Push = s.Value("push", item.Push);
            item.Grown = s.Value("grown", item.Grown);
            item.Liked = s.Value("liked", item.Liked);
            s.Packed("home_prices", item.HomePrices);
            s.Packed("home_rents", item.HomeRents);
            return item;
        }
    }

    /// <summary>
    /// Rents, prices and empty space in every neighborhood, once a month. Demand follows the city's jobs, rent
    /// follows how much is empty, the price follows what the rent is worth at today's interest rates, and builders
    /// add space where it sells for more than it costs.
    /// </summary>
    public sealed class CityMarket
    {
        private const int Months = 12;
        private static readonly Fix Twelfth = Fix.Ratio(1, Months);
        private static readonly Fix Half = Fix.Ratio(1, 2);

        // How far each moves toward where it is headed, in a month.
        private static readonly Fix TakenSpeed = Fix.Ratio(9, 100);
        private static readonly Fix PriceSpeed = Fix.Ratio(9, 100);
        private static readonly Fix FinishSpeed = Fix.Ratio(1, 20);

        private static readonly Fix RentPull = Fix.Ratio(12, 10);
        private static readonly Fix MostRentMove = Fix.Ratio(12, 100);
        private static readonly Fix RentScares = Fix.Ratio(6, 10);
        private static readonly Fix TornDown = Fix.Ratio(5, 1_000);
        private static readonly Fix UsualBuilding = Fix.Ratio(13, 1_000);
        private static readonly Fix MostBuilding = Fix.Ratio(8, 100);
        private static readonly Fix GrowthShare = Fix.Ratio(55, 100);
        private static readonly Fix MostMood = Fix.Ratio(12, 100);

        /// <summary>How much of an event's move goes away in a year.</summary>
        private static readonly Fix LikedFade = Fix.Ratio(7, 100);

        private readonly MapSettings _map;
        private readonly MacroEngine _macro;
        private readonly Rng _rng;
        private readonly List<Space> _spaces = new List<Space>();
        private readonly List<CityState> _cities = new List<CityState>();
        private readonly Fix[] _firstPrice;

        /// <summary>For the ranch land outside each city: the neighborhood whose prices, rents and wages it follows.</summary>
        private readonly int[] _nearest;
        private Fix _firstSize, _firstLevel, _firstYield;

        /// <summary>Property tax compared with the first day, because the owner of the game can change it. The world keeps it up to date.</summary>
        public Fix TaxTimes { get; set; } = Fix.One;

        /// <summary>Property tax a year in a city's state, as a part of the value.</summary>
        public Fix PropertyTaxIn(int city) => _map.StateOf(city).PropertyTax * TaxTimes;

        public CityMarket(MapSettings map, MacroEngine macro, Rng rng)
        {
            _map = map;
            _macro = macro;
            _rng = rng;
            _firstSize = macro.Size / macro.PriceLevel;
            _firstLevel = macro.PriceLevel;
            _firstYield = macro.Yield10Year;
            _firstPrice = new Fix[map.CityPlaces * map.Uses.Count];
            _nearest = new int[map.Country == null ? 0 : map.Cities.Count];
            for (int c = 0; c < _nearest.Length; c++) _nearest[c] = NearestTo(map, map.Cities[c]);
            foreach (City city in map.Cities)
            {
                // Cities are at different points of their cycles on the first day.
                var state = new CityState { Wave = rng.NextNormal() * Fix.Ratio(3, 100) * city.Swing, Push = rng.NextNormal() * Fix.Ratio(3, 1_000) * city.Swing };
                _cities.Add(state);
            }
            for (int n = 0; n < map.CityPlaces; n++)
            {
                Neighborhood place = map.Neighborhoods[n];
                for (int u = 0; u < map.Uses.Count; u++)
                {
                    SpaceUse use = map.Uses[u];
                    Fix rent = Dollars(use.Rent) * map.LevelOf(place, u) * macro.PriceLevel, wave = _cities[place.City].Wave * use.FollowsJobs;
                    var space = new Space { Rent = rent, Built = Fix.One, Peak = Fix.One, Underway = UsualBuilding / FinishSpeed * Twelfth, Taken = (Fix.One - use.Empty) * (Fix.One + wave * Half) };
                    space.Price = Worth(space, place, u);
                    _firstPrice[_spaces.Count] = space.Price;
                    _spaces.Add(space);
                }
            }
            Remember();
        }

        public MapSettings Map => _map;
        public IReadOnlyList<CityState> Cities => _cities;
        /// <summary>What a square foot cost on the first day.</summary>
        public Fix FirstPriceOf(int neighborhood, int use) => _firstPrice[InCity(neighborhood) * _map.Uses.Count + use];

        public Space Of(int neighborhood, int use) => _spaces[InCity(neighborhood) * _map.Uses.Count + use];

        private int InCity(int neighborhood) => neighborhood < _map.CityPlaces ? neighborhood : _nearest[neighborhood - _map.CityPlaces];

        /// <summary>The neighborhood where the city ends, or the one with the cheapest homes.</summary>
        private static int NearestTo(MapSettings map, City city)
        {
            int best = city.First;
            for (int n = city.First; n < city.First + MapSettings.PerCity; n++)
            {
                if (map.Characters[map.Neighborhoods[n].Character].IsCountry) return n;
                if (map.LevelOf(map.Neighborhoods[n], 0) < map.LevelOf(map.Neighborhoods[best], 0)) best = n;
            }
            return best;
        }

        /// <summary>How homes to rent in a city changed against other prices since the map opened. Tenants feel only a part of a sudden jump.</summary>
        public Fix HomeRentIn(int city)
        {
            Fix sum = Fix.Zero;
            for (int i = _map.Cities[city].First; i < _map.Cities[city].First + MapSettings.PerCity; i++) sum += Of(i, 0).Rent / _map.LevelOf(_map.Neighborhoods[i], 0);
            Fix rent = sum / (Fix.FromInt(MapSettings.PerCity) * Dollars(_map.Uses[0].Rent) * _macro.PriceLevel);
            return Fix.Clamp(rent, Fix.Ratio(7, 10), Fix.Ratio(16, 10));
        }

        private static Fix Dollars(Money amount) => Fix.Ratio(amount.Cents, 100);

        /// <summary>What keeping one square foot in shape costs in a year here, at today's prices.</summary>
        public Fix UpkeepOf(int neighborhood, int use) =>
            Dollars(_map.Uses[use].Upkeep) * (Half + _map.LevelOf(_map.Neighborhoods[InCity(neighborhood)], use) * Half) * _macro.PriceLevel;

        /// <summary>What building one square foot costs today, before a builder's own margin.</summary>
        public Fix BuildCostOf(BuildingKind kind) => Dollars(kind.BuildCost) * _macro.PriceLevel;

        /// <summary>The yearly return that buyers of this use want today, before growth.</summary>
        public Fix WantedYield(int use)
        {
            // Buyers look through part of a rate change, because they own for many years.
            Fix yield = _macro.Yield10Year * Half + _firstYield * Half;
            Fix worry = Fix.Max(Fix.Zero, _macro.CreditSpread - _macro.NormalCreditSpread) * Half;
            return Fix.Max(Fix.Ratio(25, 1_000), yield + _map.Uses[use].ExtraYield + worry);
        }

        /// <summary>What a square foot is worth for the rent it brings.</summary>
        private Fix Worth(Space space, Neighborhood place, int use)
        {
            Fix empty = space.Empty * Half + _map.Uses[use].Empty * Half;
            Fix left = space.Rent * (Fix.One - empty) - UpkeepOf(place.Index, use);
            return Fix.Max(space.Rent * Fix.FromInt(3), left / (WantedYield(use) + PropertyTaxIn(place.City) + _map.Insurance));
        }

        /// <summary>News changes at once what buyers pay in a city.</summary>
        /// <param name="move">As a power of e.</param>
        internal void MovePrices(int city, Fix move)
        {
            Fix times = FixMath.Exp(move);
            _cities[city].Liked += move;
            for (int i = _map.Cities[city].First * _map.Uses.Count; i < (_map.Cities[city].First + MapSettings.PerCity) * _map.Uses.Count; i++) _spaces[i].Price *= times;
        }

        /// <summary>Many buyers, or many sellers, move what a city's buildings cost a little.</summary>
        public void Pull(int city, Fix move) => MovePrices(city, move);

        /// <summary>Jobs begin to come to a city, or to leave it below zero.</summary>
        public void MoveJobs(int city, Fix push) => _cities[city].Push += push;

        /// <summary>Runs on the first of every month.</summary>
        public void StepMonth(GameDate today)
        {
            Fix gap = _macro.PublicGap, size = _macro.Size / _macro.PriceLevel / _firstSize;
            Fix country = Fix.One + (size - Fix.One) * GrowthShare, inflation = _macro.Inflation * Twelfth;
            for (int c = 0; c < _cities.Count; c++)
            {
                City city = _map.Cities[c];
                CityState state = _cities[c];
                state.Push += -state.Push * Fix.Ratio(6, 100) - state.Wave * Fix.Ratio(4, 1_000) + _rng.NextNormal() * Fix.Ratio(12, 10_000) * city.Swing;
                state.Wave = Fix.Clamp(state.Wave + state.Push, Fix.Ratio(-30, 100), Fix.Ratio(35, 100));

                // Nothing grows faster than the country for ever.
                state.Liked -= state.Liked * LikedFade * Twelfth;
                state.Grown += (city.Growth - state.Grown * Fix.Ratio(2, 100)) * Twelfth;
                Fix jobs = state.Wave + gap * Fix.Ratio(6, 10) * city.Swing, grown = country * (Fix.One + state.Grown), liked = FixMath.Exp(state.Liked);
                for (int n = city.First; n < city.First + MapSettings.PerCity; n++)
                {
                    for (int u = 0; u < _map.Uses.Count; u++) Step(_map.Neighborhoods[n], u, jobs, grown, inflation, liked);
                }
            }
            if (today.Month % 3 == 1) Remember();
        }

        private void Step(Neighborhood place, int u, Fix jobs, Fix grown, Fix inflation, Fix liked)
        {
            SpaceUse use = _map.Uses[u];
            Space space = Of(place.Index, u);
            Fix real = _macro.PriceLevel / _firstLevel;

            // How much space people and businesses want at this rent.
            Fix rentRise = space.Rent / (Dollars(use.Rent) * _map.LevelOf(place, u) * _macro.PriceLevel);
            Fix scared = FixMath.Exp(-(FixMath.Ln(rentRise) * RentScares));
            Fix wanted = (Fix.One - use.Empty) * grown * scared * Fix.Max(Fix.Ratio(4, 10), Fix.One + jobs * use.FollowsJobs);
            space.Taken = Fix.Min(space.Built * Fix.Ratio(995, 1_000), space.Taken + (wanted - space.Taken) * TakenSpeed);

            // Rent.
            Fix move = Fix.Clamp((use.Empty - space.Empty) * RentPull, -MostRentMove, MostRentMove) * Twelfth;
            space.Rent = Fix.Max(Fix.Ratio(1, 100), space.Rent * (Fix.One + inflation + move));

            // Price. Buyers expect some of last year's move to go on.
            Fix mood = Fix.Clamp(space.Trend * Fix.Ratio(6, 10), -MostMood, MostMood);
            Fix before = space.Price, target = Worth(space, place, u) * (Fix.One + mood) * liked;
            space.Price = Fix.Max(Fix.Ratio(1, 10), space.Price + (target - space.Price) * PriceSpeed);
            space.Trend += (space.Price / before - Fix.One - inflation) - space.Trend * Twelfth;

            // Builders.
            Fix dear = space.Price / (_firstPrice[place.Index * _map.Uses.Count + u] * real);
            Fix starts = space.Built * Fix.Clamp((UsualBuilding + (dear - Fix.One) * Fix.Ratio(7, 100)) * _map.Characters[place.Character].RoomToBuild, Fix.Zero, MostBuilding) * Twelfth;
            Fix done = space.Underway * FinishSpeed;
            space.Underway += starts - done;
            space.Built = Fix.Max(Fix.Ratio(1, 10), space.Built + done - space.Built * TornDown * Twelfth);
            space.Peak = Fix.Max(space.Peak, space.Built);
        }

        /// <summary>The average of a city's neighborhoods for one use, against the first day.</summary>
        public Fix Index(int city, int use, bool rent)
        {
            Fix sum = Fix.Zero;
            for (int n = _map.Cities[city].First; n < _map.Cities[city].First + MapSettings.PerCity; n++)
            {
                Fix first = rent ? Dollars(_map.Uses[use].Rent) * _map.LevelOf(_map.Neighborhoods[n], use) * _firstLevel : _firstPrice[n * _map.Uses.Count + use];
                sum += (rent ? Of(n, use).Rent : Of(n, use).Price) / first;
            }
            return sum * Fix.Ratio(1, MapSettings.PerCity);
        }

        private void Remember()
        {
            for (int c = 0; c < _cities.Count; c++)
            {
                _cities[c].HomePrices.Add((Index(c, 0, false) * Fix.FromInt(10_000)).Raw / Fix.Scale);
                _cities[c].HomeRents.Add((Index(c, 0, true) * Fix.FromInt(10_000)).Raw / Fix.Scale);
            }
        }

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            _firstSize = s.Value("first_size", _firstSize);
            _firstLevel = s.Value("first_level", _firstLevel);
            _firstYield = s.Value("first_yield", _firstYield);
            s.List("cities", _cities, CityState.Sync);
            int known = _cities.Count;
            Column(s, "rent", space => space.Rent, (space, value) => space.Rent = value);
            Column(s, "price", space => space.Price, (space, value) => space.Price = value);
            Column(s, "built", space => space.Built, (space, value) => space.Built = value);
            Column(s, "peak", space => space.Peak, (space, value) => space.Peak = value);
            Column(s, "underway", space => space.Underway, (space, value) => space.Underway = value);
            Column(s, "taken", space => space.Taken, (space, value) => space.Taken = value);
            Column(s, "trend", space => space.Trend, (space, value) => space.Trend = value);
            var first = new List<long>();
            foreach (Fix price in _firstPrice) first.Add(price.Raw);
            s.Packed("first_price", first);
            if (known == 0 || known > _map.Cities.Count || first.Count != known * MapSettings.PerCity * _map.Uses.Count) throw new ArgumentException(OtherMap);
            for (int i = 0; i < first.Count; i++) _firstPrice[i] = Fix.FromRaw(first[i]);
            if (known < _map.Cities.Count) OpenCities(known);
        }

        /// <summary>
        /// Cities that were added to the map after a game was saved. Their markets did what those of the others did on
        /// average, so nothing about them stands out on the day they open.
        /// </summary>
        private void OpenCities(int known)
        {
            int uses = _map.Uses.Count, places = known * MapSettings.PerCity;
            for (int u = 0; u < uses; u++)
            {
                Fix rent = Fix.Zero, price = Fix.Zero, built = Fix.Zero, peak = Fix.Zero, underway = Fix.Zero, taken = Fix.Zero, trend = Fix.Zero, share = Fix.Ratio(1, places);
                for (int n = 0; n < places; n++)
                {
                    Space space = Of(n, u);
                    rent += space.Rent / (Dollars(_map.Uses[u].Rent) * _map.LevelOf(_map.Neighborhoods[n], u) * _firstLevel) * share;
                    price += space.Price / _firstPrice[n * uses + u] * share;
                    built += space.Built * share;
                    peak += space.Peak * share;
                    underway += space.Underway * share;
                    taken += space.Taken * share;
                    trend += space.Trend * share;
                }
                for (int n = places; n < _map.CityPlaces; n++)
                {
                    Space space = Of(n, u);
                    space.Rent = Dollars(_map.Uses[u].Rent) * _map.LevelOf(_map.Neighborhoods[n], u) * _firstLevel * rent;
                    space.Built = built;
                    space.Peak = peak;
                    space.Underway = underway;
                    space.Taken = taken;
                    space.Trend = trend;
                    space.Price = Worth(space, _map.Neighborhoods[n], u);
                    _firstPrice[n * uses + u] = space.Price / price;
                }
            }
            for (int c = known; c < _map.Cities.Count; c++)
            {
                var state = new CityState();
                for (int i = 0; i < _cities[0].HomePrices.Count; i++) state.HomePrices.Add(Average(i, city => city.HomePrices));
                for (int i = 0; i < _cities[0].HomeRents.Count; i++) state.HomeRents.Add(Average(i, city => city.HomeRents));
                _cities.Add(state);
            }

            long Average(int at, Func<CityState, List<long>> list)
            {
                long sum = 0;
                for (int c = 0; c < known; c++) sum += list(_cities[c])[at];
                return sum / known;
            }
        }

        private const string OtherMap = "This save has another map than this version of the game.";

        /// <summary>One number of every neighborhood and use, written together to keep saves small.</summary>
        private void Column(StateSync s, string name, Func<Space, Fix> get, Action<Space, Fix> set)
        {
            var values = new List<long>();
            foreach (Space space in _spaces) values.Add(get(space).Raw);
            s.Packed(name, values);
            if (values.Count > _spaces.Count) throw new ArgumentException(OtherMap);
            for (int i = 0; i < values.Count; i++) set(_spaces[i], Fix.FromRaw(values[i]));
        }
    }
}
