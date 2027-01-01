using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;

namespace Tycoon.Sim.Property
{
    /// <summary>One use of space in one neighborhood. Space is measured against what there was when the map opened.</summary>
    public sealed class Space
    {
        private readonly Economy _economy;

        internal Space(Economy economy) { _economy = economy; }

        /// <summary>A year's rent for one square foot, in dollars.</summary>
        public Fix Rent => OwnRent * _economy.Rate;

        /// <summary>What one square foot sells for, in dollars.</summary>
        public Fix Price => OwnPrice * _economy.Rate;

        /// <summary>The same in the money of the country, where one was worth a dollar on the first day.</summary>
        internal Fix OwnRent, OwnPrice;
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
        public Fix RentYield => OwnRent / OwnPrice;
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
        private readonly Rng _rng, _abroad;
        private readonly Economy _home = new Economy(null);
        private readonly List<Economy> _economies = new List<Economy>();
        private readonly List<Space> _spaces = new List<Space>();
        private readonly List<CityState> _cities = new List<CityState>();
        private readonly Fix[] _firstPrice;

        /// <summary>For the ranch land outside each city: the neighborhood whose prices, rents and wages it follows.</summary>
        private readonly int[] _nearest;
        private Fix _firstSize, _firstLevel, _firstYield;

        /// <summary>Property tax compared with the first day, because the owner of the game can change it. The world keeps it up to date.</summary>
        public Fix TaxTimes { get; set; } = Fix.One;

        /// <summary>Property tax a year in a city's state, as a part of the value.</summary>
        public Fix PropertyTaxIn(int city) => _map.IsAbroad(city) ? _map.StateOf(city).PropertyTax : _map.StateOf(city).PropertyTax * TaxTimes;

        /// <param name="rng">For the cities at home. Those abroad have random numbers of their own.</param>
        /// <param name="outlookOf">What the economy of another country does today, by its place in the list of nations.</param>
        public CityMarket(MapSettings map, MacroEngine macro, Rng rng, Rng abroad, Func<int, Outlook> outlookOf)
        {
            _map = map;
            _macro = macro;
            _rng = rng;
            _abroad = abroad;
            _outlookOf = outlookOf;
            foreach (Nation nation in map.Nations)
            {
                var economy = new Economy(nation);
                economy.Open(outlookOf(nation.Index));
                _economies.Add(economy);
            }
            _firstSize = macro.Size / macro.PriceLevel;
            _firstLevel = macro.PriceLevel;
            _firstYield = macro.Yield10Year;
            _firstPrice = new Fix[map.Cities.Count * MapSettings.PerCity * map.Uses.Count];
            _nearest = new int[map.Ranges];
            for (int c = 0; c < _nearest.Length; c++) _nearest[c] = NearestTo(map, map.Cities[c]);
            foreach (City city in map.Cities)
            {
                // Cities are at different points of their cycles on the first day.
                Rng own = _cities.Count < map.HomeCities ? rng : abroad;
                var state = new CityState { Wave = own.NextNormal() * Fix.Ratio(3, 100) * city.Swing, Push = own.NextNormal() * Fix.Ratio(3, 1_000) * city.Swing };
                _cities.Add(state);
            }
            foreach (Neighborhood place in map.Neighborhoods)
            {
                if (map.IsRange(place.Index)) continue;
                for (int u = 0; u < map.Uses.Count; u++)
                {
                    var space = new Space(EconomyOf(place.City));
                    Begin(space, place, u);
                    _firstPrice[_spaces.Count] = space.OwnPrice;
                    _spaces.Add(space);
                }
            }
            Remember();
        }

        private readonly Func<int, Outlook> _outlookOf;

        /// <summary>The economy a city belongs to.</summary>
        public Economy EconomyOf(int city) => _map.NationOf(city) is Nation nation ? _economies[nation.Index] : _home;

        /// <summary>The price level where a city lies, in its own money.</summary>
        private Fix LevelIn(int city) => _map.IsAbroad(city) ? EconomyOf(city).Level : _macro.PriceLevel;

        /// <summary>A market as it is in an ordinary year, at today's prices.</summary>
        private void Begin(Space space, Neighborhood place, int u)
        {
            SpaceUse use = _map.Uses[u];
            space.OwnRent = Dollars(use.Rent) * _map.LevelOf(place, u) * LevelIn(place.City);
            space.Built = space.Peak = Fix.One;
            space.Underway = UsualBuilding / FinishSpeed * Twelfth;
            space.Taken = (Fix.One - use.Empty) * (Fix.One + _cities[place.City].Wave * use.FollowsJobs * Half);
            space.OwnPrice = Worth(space, place, u);
        }

        /// <summary>Early every morning: other countries' prices, interest rates and money.</summary>
        public void Follow()
        {
            foreach (Economy economy in _economies) economy.Follow(_outlookOf(economy.Nation!.Index));
        }

        public MapSettings Map => _map;
        public IReadOnlyList<CityState> Cities => _cities;
        /// <summary>What a square foot cost on the first day, in dollars. For a country that joined later: what it would have cost then.</summary>
        public Fix FirstPriceOf(int neighborhood, int use)
        {
            Fix price = _firstPrice[RowOf(neighborhood) * _map.Uses.Count + use];
            int city = _map.Neighborhoods[neighborhood].City;
            return _map.IsAbroad(city) ? price / EconomyOf(city).FirstLevel : price;
        }

        public Space Of(int neighborhood, int use) => _spaces[RowOf(neighborhood) * _map.Uses.Count + use];

        /// <summary>The neighborhood itself, or for ranch land the one it follows.</summary>
        private int InCity(int neighborhood) => _map.IsRange(neighborhood) ? _nearest[neighborhood - _map.HomeNeighborhoods] : neighborhood;

        /// <summary>Where the markets of a neighborhood stand in the lists. Ranch land has none of its own.</summary>
        private int RowOf(int neighborhood)
        {
            int inCity = InCity(neighborhood);
            return inCity < _map.HomeNeighborhoods ? inCity : inCity - _map.Ranges;
        }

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
            if (_map.IsAbroad(city)) return Fix.One;
            Fix sum = Fix.Zero;
            for (int i = _map.Cities[city].First; i < _map.Cities[city].First + MapSettings.PerCity; i++) sum += Of(i, 0).OwnRent / _map.LevelOf(_map.Neighborhoods[i], 0);
            Fix rent = sum / (Fix.FromInt(MapSettings.PerCity) * Dollars(_map.Uses[0].Rent) * _macro.PriceLevel);
            return Fix.Clamp(rent, Fix.Ratio(7, 10), Fix.Ratio(16, 10));
        }

        private static Fix Dollars(Money amount) => Fix.Ratio(amount.Cents, 100);

        /// <summary>What keeping one square foot in shape costs in a year here, at today's prices.</summary>
        public Fix UpkeepOf(int neighborhood, int use) => OwnUpkeepOf(neighborhood, use) * EconomyOf(_map.Neighborhoods[neighborhood].City).Rate;

        private Fix OwnUpkeepOf(int neighborhood, int use)
        {
            Neighborhood place = _map.Neighborhoods[InCity(neighborhood)];
            return Dollars(_map.Uses[use].Upkeep) * (Half * EconomyOf(place.City).Costs + _map.LevelOf(place, use) * Half) * LevelIn(place.City);
        }

        /// <summary>What building one square foot in a city costs today, before a builder's own margin.</summary>
        public Fix BuildCostOf(BuildingKind kind, int city) => Dollars(kind.BuildCost) * WorkLevelIn(city);

        /// <summary>What local work costs in a city today in dollars, against the player's country on the first day.</summary>
        public Fix WorkLevelIn(int city) => _map.IsAbroad(city) ? EconomyOf(city).CostNow : _macro.PriceLevel;

        /// <summary>The yearly return that buyers of this use want in a city today, before growth.</summary>
        public Fix WantedYield(int use, int city)
        {
            if (_map.IsAbroad(city)) return Fix.Max(Fix.Ratio(25, 1_000), EconomyOf(city).Yield + _map.Uses[use].ExtraYield);
            // Buyers look through part of a rate change, because they own for many years.
            Fix yield = _macro.Yield10Year * Half + _firstYield * Half;
            Fix worry = Fix.Max(Fix.Zero, _macro.CreditSpread - _macro.NormalCreditSpread) * Half;
            return Fix.Max(Fix.Ratio(25, 1_000), yield + _map.Uses[use].ExtraYield + worry);
        }

        /// <summary>What a square foot is worth for the rent it brings, in the country's own money.</summary>
        private Fix Worth(Space space, Neighborhood place, int use)
        {
            Fix empty = space.Empty * Half + _map.Uses[use].Empty * Half;
            Fix left = space.OwnRent * (Fix.One - empty) - OwnUpkeepOf(place.Index, use);
            return Fix.Max(space.OwnRent * Fix.FromInt(3), left / (WantedYield(use, place.City) + PropertyTaxIn(place.City) + _map.Insurance));
        }

        /// <summary>News changes at once what buyers pay in a city.</summary>
        /// <param name="move">As a power of e.</param>
        internal void MovePrices(int city, Fix move)
        {
            Fix times = FixMath.Exp(move);
            _cities[city].Liked += move;
            int first = RowOf(_map.Cities[city].First) * _map.Uses.Count;
            for (int i = first; i < first + MapSettings.PerCity * _map.Uses.Count; i++) _spaces[i].OwnPrice *= times;
        }

        /// <summary>Many buyers, or many sellers, move what a city's buildings cost a little.</summary>
        public void Pull(int city, Fix move) => MovePrices(city, move);

        /// <summary>Jobs begin to come to a city, or to leave it below zero.</summary>
        public void MoveJobs(int city, Fix push) => _cities[city].Push += push;

        /// <summary>Runs on the first of every month.</summary>
        public void StepMonth(GameDate today)
        {
            Fix homeSize = _macro.Size / _macro.PriceLevel / _firstSize;
            foreach (Economy economy in _economies) economy.StepMonth(Twelfth);
            for (int c = 0; c < _cities.Count; c++)
            {
                City city = _map.Cities[c];
                CityState state = _cities[c];
                bool abroad = _map.IsAbroad(c);
                Economy around = EconomyOf(c);
                Rng rng = abroad ? _abroad : _rng;
                Fix gap = abroad ? around.Gap : _macro.PublicGap, size = abroad ? around.Size : homeSize, inflation = (abroad ? around.Inflation : _macro.Inflation) * Twelfth;
                Fix country = Fix.One + (size - Fix.One) * GrowthShare;
                state.Push += -state.Push * Fix.Ratio(6, 100) - state.Wave * Fix.Ratio(4, 1_000) + rng.NextNormal() * Fix.Ratio(12, 10_000) * city.Swing;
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
            Fix level = LevelIn(place.City), real = level / (_map.IsAbroad(place.City) ? EconomyOf(place.City).FirstLevel : _firstLevel);

            // How much space people and businesses want at this rent.
            Fix rentRise = space.OwnRent / (Dollars(use.Rent) * _map.LevelOf(place, u) * level);
            Fix scared = FixMath.Exp(-(FixMath.Ln(rentRise) * RentScares));
            Fix wanted = (Fix.One - use.Empty) * grown * scared * Fix.Max(Fix.Ratio(4, 10), Fix.One + jobs * use.FollowsJobs);
            space.Taken = Fix.Min(space.Built * Fix.Ratio(995, 1_000), space.Taken + (wanted - space.Taken) * TakenSpeed);

            // Rent.
            Fix move = Fix.Clamp((use.Empty - space.Empty) * RentPull, -MostRentMove, MostRentMove) * Twelfth;
            space.OwnRent = Fix.Max(Fix.Ratio(1, 100), space.OwnRent * (Fix.One + inflation + move));

            // Price. Buyers expect some of last year's move to go on.
            Fix mood = Fix.Clamp(space.Trend * Fix.Ratio(6, 10), -MostMood, MostMood);
            Fix before = space.OwnPrice, target = Worth(space, place, u) * (Fix.One + mood) * liked;
            space.OwnPrice = Fix.Max(Fix.Ratio(1, 10), space.OwnPrice + (target - space.OwnPrice) * PriceSpeed);
            space.Trend += (space.OwnPrice / before - Fix.One - inflation) - space.Trend * Twelfth;

            // Builders.
            Fix dear = space.OwnPrice / (_firstPrice[RowOf(place.Index) * _map.Uses.Count + u] * real);
            Fix starts = space.Built * Fix.Clamp((UsualBuilding + (dear - Fix.One) * Fix.Ratio(7, 100)) * _map.Characters[place.Character].RoomToBuild, Fix.Zero, MostBuilding) * Twelfth;
            Fix done = space.Underway * FinishSpeed;
            space.Underway += starts - done;
            space.Built = Fix.Max(Fix.Ratio(1, 10), space.Built + done - space.Built * TornDown * Twelfth);
            space.Peak = Fix.Max(space.Peak, space.Built);
        }

        /// <summary>The average of a city's neighborhoods for one use in dollars, against the first day.</summary>
        public Fix Index(int city, int use, bool rent)
        {
            Fix sum = Fix.Zero, rate = EconomyOf(city).FirstRate;
            for (int n = _map.Cities[city].First; n < _map.Cities[city].First + MapSettings.PerCity; n++)
            {
                Fix first = rent ? Dollars(_map.Uses[use].Rent) * _map.LevelOf(_map.Neighborhoods[n], use) * FirstLevelIn(city) : _firstPrice[RowOf(n) * _map.Uses.Count + use];
                sum += (rent ? Of(n, use).Rent : Of(n, use).Price) / first;
            }
            return sum * Fix.Ratio(1, MapSettings.PerCity) / rate;
        }

        private Fix FirstLevelIn(int city) => _map.IsAbroad(city) ? EconomyOf(city).FirstLevel : _firstLevel;

        private void Remember()
        {
            for (int c = 0; c < _cities.Count; c++) Remember(c);
        }

        private void Remember(int c)
        {
            _cities[c].HomePrices.Add((Index(c, 0, false) * Fix.FromInt(10_000)).Raw / Fix.Scale);
            _cities[c].HomeRents.Add((Index(c, 0, true) * Fix.FromInt(10_000)).Raw / Fix.Scale);
        }

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            s.Group("random_abroad", _abroad.Sync);
            SyncEconomies(s);
            _firstSize = s.Value("first_size", _firstSize);
            _firstLevel = s.Value("first_level", _firstLevel);
            _firstYield = s.Value("first_yield", _firstYield);
            s.List("cities", _cities, CityState.Sync);
            int known = _cities.Count;
            Column(s, "rent", space => space.OwnRent, (space, value) => space.OwnRent = value);
            Column(s, "price", space => space.OwnPrice, (space, value) => space.OwnPrice = value);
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

        /// <summary>Countries that joined the game after it was saved open today.</summary>
        private void SyncEconomies(StateSync s)
        {
            int at = 0, count = _economies.Count;
            var all = new List<Economy>(_economies);
            s.List("economies", _economies, (x, economy) =>
            {
                if (x.Loading)
                {
                    if (at >= count) throw new ArgumentException(OtherMap);
                    economy = all[at++];
                }
                economy.Sync(x);
                return economy;
            });
            for (int i = _economies.Count; i < count; i++)
            {
                all[i].Open(_outlookOf(i));
                _economies.Add(all[i]);
            }
        }

        /// <summary>
        /// Cities that were added to the map after a game was saved. Their markets did what those of the others did on
        /// average, so nothing about them stands out on the day they open.
        /// </summary>
        private void OpenCities(int known)
        {
            int uses = _map.Uses.Count, home = Math.Min(known, _map.HomeCities), places = home * MapSettings.PerCity;
            for (int u = 0; u < uses; u++)
            {
                Fix rent = Fix.Zero, price = Fix.Zero, built = Fix.Zero, peak = Fix.Zero, underway = Fix.Zero, taken = Fix.Zero, trend = Fix.Zero, share = Fix.Ratio(1, places);
                for (int n = 0; n < places; n++)
                {
                    Space space = Of(n, u);
                    rent += space.OwnRent / (Dollars(_map.Uses[u].Rent) * _map.LevelOf(_map.Neighborhoods[n], u) * _firstLevel) * share;
                    price += space.OwnPrice / _firstPrice[RowOf(n) * uses + u] * share;
                    built += space.Built * share;
                    peak += space.Peak * share;
                    underway += space.Underway * share;
                    taken += space.Taken * share;
                    trend += space.Trend * share;
                }
                for (int n = places; n < _map.HomeNeighborhoods; n++)
                {
                    Space space = Of(n, u);
                    space.OwnRent = Dollars(_map.Uses[u].Rent) * _map.LevelOf(_map.Neighborhoods[n], u) * _firstLevel * rent;
                    space.Built = built;
                    space.Peak = peak;
                    space.Underway = underway;
                    space.Taken = taken;
                    space.Trend = trend;
                    space.OwnPrice = Worth(space, _map.Neighborhoods[n], u);
                    _firstPrice[RowOf(n) * uses + u] = space.OwnPrice / price;
                }
            }
            for (int c = known; c < _map.Cities.Count; c++)
            {
                var state = new CityState();
                if (_map.IsAbroad(c))
                {
                    // Another country opens in an ordinary year, and its history begins today.
                    _cities.Add(state);
                    for (int n = _map.Cities[c].First; n < _map.Cities[c].First + MapSettings.PerCity; n++)
                    {
                        for (int u = 0; u < uses; u++)
                        {
                            Begin(Of(n, u), _map.Neighborhoods[n], u);
                            _firstPrice[RowOf(n) * uses + u] = Of(n, u).OwnPrice;
                        }
                    }
                    Remember(c);
                    continue;
                }
                for (int i = 0; i < _cities[0].HomePrices.Count; i++) state.HomePrices.Add(Average(i, city => city.HomePrices));
                for (int i = 0; i < _cities[0].HomeRents.Count; i++) state.HomeRents.Add(Average(i, city => city.HomeRents));
                _cities.Add(state);
            }

            long Average(int at, Func<CityState, List<long>> list)
            {
                long sum = 0;
                for (int c = 0; c < home; c++) sum += list(_cities[c])[at];
                return sum / home;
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
