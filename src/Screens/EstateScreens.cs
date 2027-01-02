using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>The map and everything about lots: looking, buying, letting, building and selling.</summary>
    internal sealed class EstateScreens
    {
        private const string Housing = "housing";
        private const int ShownFirst = 5;
        private const string Nowhere = "There is no such lot.";
        private static readonly Fix Twelve = Fix.FromInt(12);

        private readonly ScreenKit _kit;
        private readonly StateScreens _places;
        private readonly RanchScreens _ranches;

        // What the map shows, and what is picked on it.
        private MapLayer _layer;
        private int _picked = -1;
        private int _turn;

        // The walk: how the player sees the city, how often they set out, and how often they asked to go to a building.
        private WalkSight _sight;
        private int _visit;
        private int _goes;
        private string _drives = "";
        private int _inside = -1;

        /// <summary>The game the player stands at in a casino.</summary>
        private CasinoGame _table;

        private TownView? _town;
        private long _townStamp;

        // What is being typed or picked, and for which screen.
        private string _about = "";
        private string _amount = "";
        private string _borrow = "";
        private int _years = 30;
        private bool _live;
        private Fix _rent;
        private Care _care;
        private bool _letting;
        private bool _managed;
        private readonly WorldScreens _world;
        private bool _abroad;
        private string _filter = "sale";
        private string _sort = "";
        private string _lotSort = "";
        private string _ownSort = "";
        private string _grand = "homes";
        private string _shore = "";
        private string _kind = "";

        // Which photo of which lot is shown, and how much of which list.
        private int _photo;
        private int _photoOf = -1;
        private string _listed = "";
        private int _parts = 1;

        public EstateScreens(ScreenKit kit, StateScreens places, WorldScreens world, RanchScreens ranches)
        {
            _ranches = ranches;
            _kit = kit;
            _world = world;
            _places = places;
        }

        public void Reset()
        {
            _about = "";
            _filter = "sale";
            _abroad = false;
            _grand = "homes";
            _shore = "";
            _lotSort = _ownSort = _kind = _listed = "";
            _photoOf = -1;
            _picked = _inside = -1;
            _turn = 0;
            _sight = WalkSight.Behind;
            _visit++;
            _town = null;
        }

        private bool IsNew(string about)
        {
            if (_about == about) return false;
            _about = about;
            return true;
        }

        private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
        private static int Number(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : -1;

        /// <summary>The picture of where the player lives now.</summary>
        public static async Task<string> HomePictureAsync(ScreenKit kit)
        {
            foreach (LivingView kind in await kit.Game.GetLivingAsync())
            {
                if (kind.Id != Housing) continue;
                LivingOptionView home = kind.Options.Find(option => option.Chosen)!;
                if (!home.IsOwn) return "home-" + home.Id;
                LotQuote? lot = (await kit.Game.GetEstateAsync()).Mine.Find(item => item.IsHome);
                if (lot != null) return PictureOf(lot);
            }
            return "home-room";
        }

        private static string PictureOf(LotQuote lot) => "city/" + CityMap.PictureOf(lot);

        // ---- The property tab ------------------------------------------------------------------------------

        public async Task AddPropertyAsync(Page page)
        {
            page.Title = "Property";
            EstateView estate = await _kit.Game.GetEstateAsync();
            if (!estate.Exists)
            {
                await AddHomeAsync(page);
                return;
            }
            if (estate.Mine.Count > 0) AddOwned(page, estate);
            else page.Text("about", "Tap a state, pick a city and a neighborhood, and tap a building to see what it costs and what rent it brings.", Tone.Normal);

            CountryView country = await _kit.Game.GetCountryAsync();
            page.Heading("Look around", _kit.Go("All cities", "See all cities as a list", "cities"));
            _world.AddMap(page, country);
            TravelView travel = await _kit.Game.GetTravelAsync();
            page.Add("travel", new RowItem { Icon = "freight", Title = "Travel", Detail = travel.IsBound ? "On the way to " + travel.TripPlace : travel.IsThere ? "You are in " + travel.TripPlace + " until " + travel.Leaves.Words : travel.IsAway ? "On the way home" : "Visit other states and countries to bid and to bargain in person", Tap = _kit.Go("Open", "Open travel", "travel") });
            page.Add("offices", new RowItem { Icon = "companies", Title = "Your offices", Detail = travel.Offices.Count == 0 ? "People who work for you in other places" : string.Join(", ", travel.Offices.ConvertAll(office => office.StateName)), Value = travel.Offices.Count == 0 ? "" : Words.Number(travel.Offices.Count), Tap = _kit.Go("Open", "Open your offices", "offices") });
            int saved = (await _kit.Game.GetSavedLotsAsync()).Count;
            if (saved > 0) page.Add("saved", new RowItem { Icon = "heart", Title = "Saved places", Detail = "What you gave a heart", Value = Words.Number(saved), Tap = _kit.Go("Open", "Open your saved places", "savedlots") });
            page.Add("grand", new RowItem
            {
                Icon = "property", Title = "Luxury homes and buildings", Detail = "Mansions, grand hotels and skyscrapers that are for sale", Tap = _kit.Go("Open", "Open luxury homes and buildings", "grand"),
            });
            page.Add("ranches", new RowItem
            {
                Icon = "property", Title = "Ranches", Detail = "Land outside the cities for cattle, horses, sheep, goats and bison", Tap = _kit.Go("Open", "Open ranches", "ranches"),
            });
            page.Add("shore", new RowItem
            {
                Icon = "property", Title = "Oceanfront property", Detail = "Cottages, hotels and land along the beach", Tap = _kit.Go("Open", "Open oceanfront property", "shore"),
            });
            page.Add("auctions", new RowItem
            {
                Icon = "orders", Title = "Auctions", Detail = "Banks sell buildings whose owners stopped paying", Value = Words.Number(estate.Auctions.Count), Tap = _kit.Go("Open", "Open auctions", "auctions"),
            });
            page.Add("leasebacks", new RowItem
            {
                Icon = "companies", Title = "Companies that sell and stay", Detail = "Buy a building and the company rents it back for years", Value = Words.Number(estate.Leasebacks.Count), Tap = _kit.Go("Open", "Open companies that sell and stay", "leasebacks"),
            });
            await AddHomeRowAsync(page);
            AddGiants(page, country.Giants);
        }

        private void AddOwned(Page page, EstateView estate)
        {
            Money left = estate.LastRent - estate.LastCosts - estate.Payments;
            page.Add("worth", new HeroItem
            {
                Label = "Your property is worth", Value = Words.Money(estate.Worth), Change = Words.Money(Words.Size(left)) + (left < Money.Zero ? " more paid than earned last month" : " left over last month"), ChangeTone = Words.ToneOf(left),
                Note = estate.Owed > Money.Zero ? "You owe " + Words.Money(estate.Owed) + " on it" : "No mortgages",
            });
            int shown = 0;
            foreach (LotQuote lot in estate.Mine)
            {
                if (shown++ == ShownFirst) break;
                AddOwnRow(page, _kit, lot);
            }
            if (estate.Mine.Count > 1) page.Actions("all", _kit.Go(estate.Mine.Count > ShownFirst ? "See all " + Words.Number(estate.Mine.Count) + " and sort" : "Sort them", "See and sort all your property", "lots", ButtonStyle.Quiet));
        }

        /// <summary>A lot of the player, here and in the portfolio.</summary>
        /// <param name="more">What else to say, such as what the list is sorted by.</param>
        public static void AddOwnRow(Page page, ScreenKit kit, LotQuote lot, string more = "")
        {
            Money left = lot.LastRent - lot.LastCosts;
            page.Add("lot " + lot.Number, new RowItem
            {
                Icon = lot.Offer > Money.Zero ? "alert" : "", Title = lot.Address, Detail = lot.Kind + " in " + lot.City + (lot.Use.Length > 0 && lot.Use != lot.Kind ? "\n" + lot.Use : "") + (more.Length > 0 ? "\n" + more : "") + (lot.Offer > Money.Zero ? "\nSomebody offers " + Words.Money(lot.Offer) : ""), Value = Words.Money(lot.Value),
                Note = left == Money.Zero ? "" : Words.Money(Words.Size(left)) + (left < Money.Zero ? " cost" : " earned") + " last month", NoteTone = Words.ToneOf(left), Meter = lot.Works >= Fix.Zero ? (double)lot.Works.ToDecimal() : -1, Tap = Open(kit, lot),
            });
        }

        private PageButton Open(LotQuote lot) => Open(_kit, lot);
        private static PageButton Open(ScreenKit kit, LotQuote lot) => kit.Go("Open", "Open " + lot.Address, "lot:" + lot.Number);

        public async Task AddOwnListAsync(Page page)
        {
            page.Title = "Your property";
            EstateView estate = await _kit.Game.GetEstateAsync();
            LotSort sort = AddSorts(page, estate.Mine.Count, OwnSorts, _ownSort, id => _ownSort = id);
            foreach (LotQuote lot in sort.Of(estate.Mine)) AddOwnRow(page, _kit, lot, sort.Says(lot));
            if (estate.Mine.Count == 0) page.Text("none", "You do not own land or buildings yet.");
        }

        private async Task AddHomeRowAsync(Page page)
        {
            page.Heading("Where you live");
            foreach (LivingView kind in await _kit.Game.GetLivingAsync())
            {
                if (kind.Id != Housing) continue;
                LivingOptionView home = kind.Options.Find(option => option.Chosen)!;
                TravelView travel = await _kit.Game.GetTravelAsync();
                page.Add("home", new RowItem { Icon = "property", Title = home.Name, Detail = "In " + travel.HomePlace + "\n" + LifeScreens.Comfort(home.Comfort), Value = home.IsOwn ? "Yours" : home.MonthlyCost <= Money.Zero ? "Free" : Words.Money(home.MonthlyCost) + " a month", Tap = _kit.Go("Open", "Open where you live", "home") });
            }
        }

        /// <summary>The player's home, and others to rent.</summary>
        public async Task AddHomeAsync(Page page)
        {
            page.Title = page.Title.Length == 0 ? "Where you live" : page.Title;
            foreach (LivingView kind in await _kit.Game.GetLivingAsync())
            {
                if (kind.Id != Housing) continue;
                LivingOptionView home = kind.Options.Find(option => option.Chosen)!;
                page.Add("home", new PictureItem { Name = await HomePictureAsync(_kit), Shows = "Your home: " + home.Name });
                page.Heading(home.Name);
                page.Add("home-figures", new FiguresItem().Add("Rent", home.IsOwn ? "None, it is yours" : home.MonthlyCost <= Money.Zero ? "Free" : Words.Money(home.MonthlyCost) + " a month").Add("Comfort", Words.Whole(home.Comfort), _kit.Term("comfort")));
                LotQuote? own = (await _kit.Game.GetEstateAsync()).Mine.Find(item => item.IsHome);
                if (own != null) page.Add("own-home", new RowItem { Title = own.Address, Detail = own.Kind + " in " + own.City, Value = Words.Money(own.Value), Tap = Open(own) });
                TravelView travel = await _kit.Game.GetTravelAsync();
                if (travel.Exists) page.Add("city", new RowItem { Icon = "property", Title = travel.HomePlace, Detail = travel.FreeMove ? "You can move to another city once for free. Pick one on the map." : "Your home city. To move, open another city on the map.", Tap = _kit.Go("Open", "Open " + travel.HomePlace, "city:" + travel.Home) });
                page.Heading(travel.Exists ? "Places to rent in " + travel.HomePlace : "Places to rent");
                LifeScreens.AddOptions(page, _kit, kind, true);
                page.Text("buy", "To own a home, open the map on the Property tab, pick a house and choose to live there when you buy it.");
            }
        }

        // ---- Cities ----------------------------------------------------------------------------------------

        public async Task AddCitiesAsync(Page page)
        {
            page.Title = "All cities";
            CountryView country = await _kit.Game.GetCountryAsync();
            var chips = page.Add("sort", new ChipsItem());
            foreach ((string id, string label) in new[] { ("", "Largest"), ("price", "Cheapest"), ("yield", "Rent yield"), ("rise", "Rising") })
            {
                string target = id;
                PageButton chip = PageButton.Do(label, "Sort by " + label, () => { _sort = target; return ""; });
                chip.Selected = _sort == id;
                chips.Choices.Add(chip);
            }
            if (country.Abroad.Count > 0)
            {
                var where = page.Add("where", new ChipsItem());
                foreach (bool abroad in new[] { false, true })
                {
                    bool target = abroad;
                    PageButton chip = PageButton.Do(abroad ? "Other countries" : "United States", abroad ? "Show cities in other countries" : "Show cities in the United States", () => { _abroad = target; return ""; });
                    chip.Selected = _abroad == abroad;
                    where.Choices.Add(chip);
                }
            }
            List<CityQuote> cities = country.Cities.FindAll(city => city.IsAbroad == (_abroad && country.Abroad.Count > 0));
            cities.Sort((a, b) =>
            {
                int order = _sort == "price" ? a.HomePrice.CompareTo(b.HomePrice) : _sort == "yield" ? b.HomeYield.CompareTo(a.HomeYield) : _sort == "rise" ? b.YearChange.CompareTo(a.YearChange) : b.Size.CompareTo(a.Size);
                return order != 0 ? order : a.Index.CompareTo(b.Index);
            });
            foreach (CityQuote city in cities) StateScreens.AddCityRow(page, _kit, city);
        }

        public async Task AddCityAsync(Page page, string about)
        {
            CityView? found = await _kit.Game.GetCityAsync(Number(about));
            if (found == null)
            {
                page.Title = "City";
                page.Text("none", "There is no such city.");
                return;
            }
            CityView city = found;
            page.Title = city.Quote.Name;
            page.Subtitle = city.Quote.StateName + (city.Quote.Mine > 0 ? ", " + Words.Count(city.Quote.Mine, "lot") + " of yours" : "");
            page.Text("about", city.Quote.About + ".", Tone.Normal);
            page.Add("map", new MapItem { Scene = CityMap.City(city, await SkyAsync(city.Quote.Sky), town => _kit.Go("Open", "Open " + town.Name, "town:" + town.Index), own => _kit.Go("Open", "Open " + own.Name, "giant:" + own.Number)) });
            page.Add("figures", new FiguresItem().Add("A square foot of home", Words.Short(city.Quote.HomePrice)).Add("Rent yield", Words.Percent(city.Quote.HomeYield), _kit.Term("rent_yield"))
                .Add("Empty homes", Words.Percent(city.Quote.HomeEmpty), _kit.Term("vacancy")).Add("Prices in a year", Words.Move(city.Quote.YearChange), null, Words.ToneOf(city.Quote.YearChange)));
            page.Add("for-sale", new RowItem { Icon = "property", Title = "For sale in " + city.Quote.Name, Detail = "Homes, buildings and land with photos and prices", Tap = _kit.Go("Open", "See everything for sale in " + city.Quote.Name, "citylots:" + city.Quote.Index) });
            if (await _kit.Game.GetCitySalesAsync(city.Quote.Index) is CitySalesView sales)
                page.Add("sales", new RowItem { Icon = "investors", Title = "Who buys here", Detail = sales.Sales.Count == 0 ? "Investors and hedge funds that own homes and buildings here" : "The last sales, and the investors and hedge funds behind them", Tap = _kit.Go("Open", "See who buys in " + city.Quote.Name, "citysales:" + city.Quote.Index) });
            await _places.AddToCityAsync(page, city);
            var casinos = new List<LotQuote>();
            foreach (TownQuote town in city.Towns) casinos.AddRange(town.Casinos);
            List<LotQuote> stadiums = casinos.FindAll(lot => lot.Stadium.Length > 0);
            casinos.RemoveAll(lot => lot.Stadium.Length > 0);
            if (casinos.Count > 0)
            {
                bool gifts = casinos.Exists(lot => lot.IsGift), houses = casinos.Exists(lot => !lot.IsGift);
                page.Heading(!gifts ? "Casinos" : houses ? "Casinos and your gifts" : "Your gifts");
                AddCasinos(page, casinos);
            }
            if (stadiums.Count > 0)
            {
                page.Heading("Stadiums");
                AddCasinos(page, stadiums);
            }
            AddGiants(page, city.Giants.FindAll(own => own.Team == null));
            page.Heading("Neighborhoods");
            foreach (TownQuote town in city.Towns)
            {
                page.Add("town " + town.Index, new RowItem
                {
                    Title = town.Name, Detail = town.About + (town.HasBeach ? "\nHas a beach" : "") + (town.Mine > 0 ? "\n" + Words.Count(town.Mine, "lot") + " of yours" : ""), Value = Words.Short(town.HomePrice), Note = "a square foot", NoteTone = Tone.Quiet,
                    Tap = _kit.Go("Open", "Open " + town.Name, "town:" + town.Index),
                });
            }
            if (city.Outside is TownQuote outside && outside.Range is RangeView range)
            {
                page.Heading("Outside the city");
                page.Add("town " + outside.Index, new RowItem
                {
                    Title = outside.Name, Detail = outside.About + (outside.Mine > 0 ? "\n" + Words.Count(outside.Mine, "ranch").Replace("ranchs", "ranches") + " of yours" : ""), Value = Words.Money(range.Acre), Note = "an acre", NoteTone = Tone.Quiet,
                    Tap = _kit.Go("Open", "Open the ranch country", "town:" + outside.Index),
                });
            }
            if (city.Prices.Count < 3) return;
            page.Heading("Home prices and rents");
            page.Add("chart", new ChartItem { Draw = (width, height, text) => ChartScreens.Homes(city.Prices, city.Rents, city.Started, city.Today, width, height, text) });
        }

        // ---- A neighborhood --------------------------------------------------------------------------------

        /// <summary>A neighborhood is worked out again once a day and after everything the player does.</summary>
        private async Task<TownView?> FindTownAsync(string about)
        {
            int index = Number(about);
            long stamp = (await _kit.Game.GetClockAsync()).Date.DayNumber * 1_000_003 + _kit.Game.ActionCount;
            if (_town != null && _town.Quote.Index == index && _townStamp == stamp) return _town;
            _townStamp = stamp;
            return _town = await _kit.Game.GetTownAsync(index);
        }

        private static readonly (MapLayer Layer, string Name, string Means)[] Layers =
        {
            (MapLayer.RentYield, "Rent yield", "A year's rent as a part of the price. Higher pays you back sooner."),
            (MapLayer.Price, "Price", "What a square foot costs, from the cheapest to the dearest here."),
            (MapLayer.Condition, "Condition", "How well a building was looked after. Worn ones are cheaper, bring less rent and can be repaired."),
        };

        /// <summary>The light and the weather over a place right now, or a plain day for someone who wants to see everything well.</summary>
        private async Task<Sky> SkyAsync(SkyPlace place)
        {
            if (!_kit.Settings.LivingSky) return Sky.Plain;
            ClockView clock = await _kit.Game.GetClockAsync();
            return Sky.Over(place, clock.Date, clock.Hour, clock.Minute);
        }

        private PageButton ToMap(TownQuote town, string label) => _kit.Go(label, "See all of " + town.Name + " on the map", "townmap:" + town.Index);

        /// <summary>What is for sale in a neighborhood, under a view of it from above.</summary>
        public async Task AddTownAsync(Page page, string about)
        {
            TownView? found = await FindTownAsync(about);
            page.Title = found?.Quote.Name ?? "Neighborhood";
            if (found == null)
            {
                page.Text("none", "There is no such neighborhood.");
                return;
            }
            TownView town = found;
            page.Subtitle = town.Quote.CityName;
            page.Option = page.Pulled = ToMap(town.Quote, "Map");
            PageButton ToLot(LotQuote lot) => lot.IsLandmark ? ToCasinoDoor(_kit, lot) : _kit.Go("Open", lot.Address + ", " + lot.Kind, "lot:" + lot.Number);
            Sky sky = await SkyAsync(town.Quote.Sky);
            page.Add("map", new MapItem { Scene = town.Quote.Range != null ? RangeMap.Country(town, sky, -1, -1, true, ToLot) : CityMap.Town(town, sky, _layer, -1, _turn, true, ToLot, out _, out _), Height = StripHeight });
            page.Add("grip", new GripItem { Tap = ToMap(town.Quote, town.Quote.Range != null ? "All of the land" : "The whole neighborhood") });
            if (town.Quote.Range is RangeView range) _ranches.AddRange(page, range);
            AddCasinos(page, town.Casinos);
            var chips = page.Add("show", new ChipsItem());
            bool hasGrand = town.Lots.Exists(lot => lot.IsGrand);
            string filter = (_filter == "grand" && !hasGrand) || (_filter == "shore" && !town.Quote.HasBeach) ? "sale" : _filter;
            foreach ((string id, string label) in new[] { ("sale", "For sale"), ("land", "Empty land"), ("shore", "By the beach"), ("grand", town.Quote.IsCountry ? "Country road" : "Grand street"), ("all", "All") })
            {
                if ((id == "grand" && !hasGrand) || (id == "shore" && !town.Quote.HasBeach)) continue;
                string target = id;
                PageButton chip = PageButton.Do(label, "Show " + label, () => { _filter = target; return ""; });
                chip.Selected = filter == id;
                chips.Choices.Add(chip);
            }
            string shown = filter;
            var lots = town.Lots.FindAll(lot => shown == "all" || (shown == "grand" ? lot.IsGrand : shown == "shore" ? lot.IsShore : shown == "land" ? lot.Building.Length == 0 && lot.Works < Fix.Zero : IsOffered(lot)));
            string many = Words.Count(lots.Count, "place");
            LotSort sort = AddSorting(page, shown == "sale" ? many + " for sale" : shown == "land" ? Words.Count(lots.Count, "empty lot") : many, lots.Count, "town");
            AddCards(page, sort.Of(lots), false, sort, await SavedAsync());
            if (lots.Count == 0) page.Text("none", shown == "land" ? "There is no empty land here." : "Nothing has a sign outside right now. You can still make an offer for any lot on the map.");
            page.Actions("city", _kit.Go("Everything for sale in " + town.Quote.CityName, "See everything for sale in " + town.Quote.CityName, "citylots:" + town.Quote.City, ButtonStyle.Quiet));
            page.Text("about", town.Quote.About + "." + (town.Quote.HasBeach ? " " + town.Quote.Beach + "." : ""));
        }

        private const float StripHeight = 214;

        private static bool IsOffered(LotQuote lot) => !lot.Mine && (lot.ForSale || lot.HasAuction || lot.Leaseback.Length > 0);

        /// <summary>The neighborhood from above on the whole page.</summary>
        public async Task AddTownMapAsync(Page page, string about)
        {
            TownView? found = await FindTownAsync(about);
            page.Title = found?.Quote.Name ?? "Neighborhood";
            if (found == null)
            {
                page.Text("none", "There is no such neighborhood.");
                return;
            }
            TownView town = found;
            Sky sky = await SkyAsync(town.Quote.Sky);
            page.Subtitle = town.Quote.CityName + (_kit.Settings.LivingSky ? " \u00B7 " + sky.Words : "");
            if (town.Quote.Range != null)
            {
                page.Add("map", new MapItem { Scene = RangeMap.Country(town, sky, _picked, -1, false, Look), Fills = true, Walk = ToStreet("Walk here", "Walk through the ranch country of " + town.Quote.CityName, town.Quote.Index, -1) });
                await AddPickedAsync(page, town);
                return;
            }
            page.Option = _kit.Sheet(Layers[(int)_layer].Name, "The edges of the lots show " + Layers[(int)_layer].Name.ToLowerInvariant() + ". Change it or see a list", "layers:" + town.Quote.Index);
            PageButton Look(LotQuote lot) => lot.IsLandmark ? ToCasinoDoor(_kit, lot) : PageButton.Do("Look", lot.Address + ", " + lot.Kind, () => { _picked = _picked == lot.Number ? -1 : lot.Number; return ""; });
            (MapLayer layer, int looked) = (_layer, _picked);
            (string low, string high) = ("", "");
            MapScene From(int side)
            {
                MapScene one = CityMap.Town(town, sky, layer, looked, side, false, Look, out low, out high);
                one.Side = From;
                one.TurnedTo = to => PageButton.Do("Turn", "Turn the map", () => Turn(to - _turn + 4));
                one.TurnLeft = PageButton.Do("Turn", "Turn the map a quarter to the left", () => Turn(1));
                one.TurnRight = PageButton.Do("Turn", "Turn the map a quarter to the right, to see what stands behind tall buildings", () => Turn(3));
                return one;
            }
            MapScene scene = From(_turn);
            page.Add("legend", new LegendItem { Low = "Lot edge: " + low, High = high, Inks = new List<Ink> { Ink.EdgeLow, Ink.EdgeMiddle, Ink.EdgeHigh, Ink.EdgeTop } });
            page.Add("map", new MapItem { Scene = scene, Fills = true, Walk = ToStreet("Walk here", "Walk through " + town.Quote.Name, town.Quote.Index, -1) });
            await AddPickedAsync(page, town);
        }

        private async Task AddPickedAsync(Page page, TownView town)
        {
            LotQuote? picked = town.Lots.Find(lot => lot.Number == _picked);
            if (picked != null) page.Add("picked", await PanelAsync(picked));
            else page.Add("grip", new GripItem { IsDown = true, Tap = _kit.Go(Words.Count(town.Lots.FindAll(IsOffered).Count, "place") + " for sale", "See what is for sale in " + town.Quote.Name + " with photos", "town:" + town.Quote.Index) });
        }

        // ---- Walking ---------------------------------------------------------------------------------------

        /// <summary>Sets out for a walk.</summary>
        /// <param name="lot">Where it begins, or below zero for the lot that is picked or a corner in the middle.</param>
        private PageButton ToStreet(string label, string spoken, int town, int lot) => PageButton.Do(label, spoken, () =>
        {
            if (lot >= 0) _picked = lot;
            _visit++;
            _inside = -1;
            _drives = "";
            _kit.Nav.Go("walk:" + town);
            return "";
        });

        private static readonly (WalkSight Sight, string Label, string Spoken)[] Sights =
        {
            (WalkSight.Behind, "Behind you", "See yourself from behind"), (WalkSight.Eyes, "Your eyes", "See it with your own eyes"), (WalkSight.Above, "From above", "See yourself from above"),
        };

        /// <summary>The neighborhood from the street.</summary>
        public async Task AddWalkAsync(Page page, string about)
        {
            TownView? found = await FindTownAsync(about);
            page.Title = found?.Quote.Name ?? "Neighborhood";
            if (found == null)
            {
                page.Text("none", "There is no such neighborhood.");
                return;
            }
            TownView town = found;
            page.Subtitle = town.Quote.CityName;
            var sights = page.Add("sight", new ChipsItem());
            foreach ((WalkSight sight, string label, string spoken) in Sights)
            {
                WalkSight target = sight;
                PageButton chip = PageButton.Do(label, spoken, () => { _sight = target; return ""; });
                chip.Selected = _sight == sight;
                sights.Choices.Add(chip);
            }
            CasinosView? casinos = town.Casinos.Count > 0 ? await _kit.Game.GetCasinosAsync() : null;
            LotQuote? picked = null, inside = null;
            foreach (LotQuote lot in WalkTown.All(town))
            {
                if (lot.Number == _picked) picked = lot;
                if (lot.Number == _inside && (WalkHomePlan.Has(lot) || casinos?.Find(lot.Casino) != null)) inside = lot;
            }
            var scene = new WalkScene
            {
                Town = town, Visit = _visit, Start = picked, Picked = picked, Sight = _sight, Goes = _goes, Inside = inside,
                Tap = lot => PageButton.Do("Look", lot.Address + ", " + lot.Kind, () => { _picked = lot.Number; return ""; }), Leave = picked == null ? null : PageButton.Do("Close", "Put the card away", () => { _picked = -1; return ""; }),
            };
            foreach (LotQuote lot in town.Casinos)
            {
                if (!(casinos?.Find(lot.Casino) is CasinoView place)) continue;
                scene.Casinos[lot.Number] = new WalkHomePlan(WalkHome.HouseOf(place.Picture), place.Name, lot.Number);
            }
            scene.Stands = _table;
            scene.Tell = _kit.Usage.Walked;
            scene.At = game => PageButton.Do("Look", "Look at the table", () => { _table = game; return ""; });
            scene.Owned.AddRange(WalkOwned.Of(await _kit.Game.GetThingsAsync()));
            WalkOwned? driven = scene.Owned.Find(one => one.Id == _drives);
            scene.Drives = driven?.Id ?? "";
            scene.Take = one => PageButton.Do("Drive", "Drive your " + one.Name, () => { (_drives, _picked) = (one.Id, -1); return ""; });
            if (driven != null) scene.GetOut = PageButton.Do("Get out", "Get out of your " + driven.Name, () => { _drives = ""; return ""; });
            int signs = 0;
            foreach (LotQuote lot in WalkTown.All(town))
            {
                string words = CityMap.SignOf(lot, lot == picked);
                // The plate over a place that is not for sale says what its owner would ask, like the card under the street.
                if (lot == picked && words == Words.Short(lot.Value) && !lot.ForSale) words = Words.Short((await _kit.Game.GetLotAsync(lot.Number))!.PriceNow);
                if (words.Length > 0) scene.Signs.Add(new WalkSign(lot.Number, words, lot == picked));
                if (IsOffered(lot)) signs++;
            }
            scene.Words = (town.Quote.Range != null ? "A lane in " : "A street in ") + town.Quote.Name + ". " + Words.Count(signs, "place") + " for sale. The list of the neighborhood shows each of them.";
            page.Add("walk", new WalkItem { Scene = scene });
            if (inside != null && casinos?.Find(inside.Casino) is CasinoView house)
            {
                AddCasinoFloor(page, scene, casinos, house);
                return;
            }
            if (inside != null)
            {
                // The rooms need the whole page, so there is only a way out and one to the price.
                page.Subtitle = inside.Address;
                scene.Words = "Inside " + inside.Address + ".";
                PageButton more = inside.Dealer.Length > 0 ? _kit.Go("See what they sell", "See everything that " + inside.Address + " sells", "dealer:" + inside.Dealer, ButtonStyle.Main) : _kit.Go(inside.Mine ? "Manage it" : "Details", "See everything about " + inside.Address, "lot:" + inside.Number);
                page.Actions("inside", PageButton.Do("Go out", "Go back out to the street", () => { _inside = -1; return ""; }), more);
                return;
            }
            if (picked == null)
            {
                if (scene.GetOut != null) page.Actions("drive", scene.GetOut);
                return;
            }
            if (picked.Building.StartsWith("casino_", StringComparison.Ordinal))
            {
                var card = new PanelItem();
                card.About.Subject = "casino " + picked.Number;
                CasinoView? near = casinos?.Find(picked.Casino);
                card.About.Add("name", new RowItem { Title = picked.Address, Detail = CasinoState(picked) + (near == null ? "" : "\nBets from " + Words.Money(near.Lowest) + " to " + Words.Money(near.Highest)), Tap = ToCasinoDoor(_kit, picked) });
                card.Actions.Add(driven != null ? scene.GetOut! : PageButton.Do("Walk there", "Walk to " + picked.Address, () => { _goes++; return ""; }));
                if (near != null && driven == null) card.Actions.Add(new PageButton("Go in", "Go into " + near.Name, async () =>
                {
                    string refused = await VisitAsync(near);
                    if (refused.Length == 0) (_inside, _table) = (picked.Number, CasinoGame.None);
                    return refused;
                }, ButtonStyle.Main));
                page.Add("picked", card);
                return;
            }
            if (picked.Dealer.Length > 0)
            {
                var card = new PanelItem();
                card.About.Subject = "dealer " + picked.Number;
                card.About.Add("name", new RowItem { Title = picked.Address, Detail = picked.Kind, Tap = _kit.Go("Open", "Open " + picked.Address, "dealer:" + picked.Dealer) });
                card.Actions.Add(driven != null ? scene.GetOut! : PageButton.Do("Walk there", "Walk to " + picked.Address, () => { _goes++; return ""; }));
                if (driven == null) card.Actions.Add(PageButton.Do("Go in", "Go into " + picked.Address, () => { _inside = picked.Number; return ""; }, ButtonStyle.Main));
                page.Add("picked", card);
                return;
            }
            if (picked.IsLandmark)
            {
                // A stadium, or something that the player gave. Each has a page of its own.
                var card = new PanelItem();
                card.About.Subject = "landmark " + picked.Number;
                card.About.Add("name", new RowItem { Title = picked.Address, Detail = CasinoState(picked), Tap = ToCasinoDoor(_kit, picked) });
                card.Actions.Add(driven != null ? scene.GetOut! : PageButton.Do("Walk there", "Walk to " + picked.Address, () => { _goes++; return ""; }));
                page.Add("picked", card);
                return;
            }
            PanelItem panel = await PanelAsync(picked, true);
            panel.Actions.Insert(0, driven != null ? scene.GetOut! : PageButton.Do("Walk there", "Walk to " + picked.Address, () => { _goes++; return ""; }));
            if (panel.Actions.Count > 2) panel.Actions.RemoveAt(1); // A tap on the name shows the details too.
            if (driven == null && WalkHomePlan.Has(picked) && (picked.Mine || picked.IsHome || IsOffered(picked) || picked.Space == "shops")) // Everybody may look around in a shop.
                panel.Actions.Insert(1, PageButton.Do("Go inside", (picked.Space == "homes" ? "Look at the rooms of " : "Look around inside ") + picked.Address, () => { _inside = picked.Number; return ""; }));
            page.Add("picked", panel);
        }

        /// <summary>Makes the player a guest of a casino, and ends a visit to another one.</summary>
        /// <returns>Why the door stays shut, or empty.</returns>
        private async Task<string> VisitAsync(CasinoView place)
        {
            CasinosView all = await _kit.Game.GetCasinosAsync();
            if (all.Here?.Id == place.Id) return "";
            if (all.Here != null)
            {
                CommandResult left = await _kit.SubmitAsync(new LeaveCasino());
                if (!left.Accepted) return left.Message;
            }
            CommandResult result = await _kit.SubmitAsync(new VisitCasino(place.Firm > 0 ? "" : place.Id, place.Firm));
            return result.Accepted ? "" : result.Message;
        }

        private static readonly (CasinoGame Game, string Screen, string Name)[] Tables =
        {
            (CasinoGame.Blackjack, "blackjack", "blackjack"), (CasinoGame.Roulette, "roulette", "roulette"), (CasinoGame.Slots, "slots", "the slot machines"), (CasinoGame.Holdem, "holdem", "Texas hold 'em"),
        };

        /// <summary>To the sidewalk in front of a building.</summary>
        internal PageButton ToStreet(int number, string name) => PageButton.Do("Walk there", "Walk to " + name + " in the street", () =>
        {
            (_picked, _inside, _table, _drives) = (number, -1, CasinoGame.None, "");
            _visit++;
            _kit.Nav.Go("walk:" + LotMaker.PlaceOf(number));
            return "";
        });

        /// <summary>Straight through the door of a casino, from its own page.</summary>
        internal PageButton ToCasinoFloor(CasinoView place) => new PageButton("Walk in", "Walk around inside " + place.Name, async () =>
        {
            string refused = await VisitAsync(place);
            if (refused.Length > 0) return refused;
            (_picked, _inside, _table, _drives) = (place.Lot, place.Lot, CasinoGame.None, "");
            _visit++;
            _kit.Nav.Go("walk:" + LotMaker.PlaceOf(place.Lot));
            return "";
        });

        /// <summary>Inside a casino: a way out, and the game at the table the player stands at.</summary>
        private void AddCasinoFloor(Page page, WalkScene scene, CasinosView all, CasinoView place)
        {
            page.Title = place.Name;
            page.Subtitle = Words.Money(all.Cash) + " in the bank";
            scene.Words = "Inside " + place.Name + ".";
            var ways = new List<PageButton>
            {
                new PageButton("Go out", "Go back out to the street", async () =>
                {
                    if (all.Here?.Id == place.Id)
                    {
                        CommandResult result = await _kit.SubmitAsync(new LeaveCasino());
                        if (!result.Accepted) return result.Message; // A hand is waiting.
                    }
                    (_inside, _table) = (-1, CasinoGame.None);
                    return "";
                }),
            };
            foreach ((CasinoGame game, string screen, string name) in Tables)
            {
                if (game != _table || (game == CasinoGame.Holdem && all.Here?.Id == place.Id && all.Blinds.Count == 0)) continue;
                bool waits = all.IsPlaying && all.Game == game;
                ways.Add(new PageButton(waits ? "Play on" : "Play " + name, waits ? "Finish your hand" : "Play " + name + " at " + place.Name, async () =>
                {
                    string refused = await VisitAsync(place); // After many days the house has shown everybody out.
                    if (refused.Length == 0) _kit.Nav.Go(screen);
                    return refused;
                }, ButtonStyle.Main));
            }
            page.Actions("inside", ways.ToArray());
            if (ways.Count == 1) page.Text("how", all.IsPlaying ? "Your hand is waiting at the " + (all.Game == CasinoGame.Holdem ? "poker" : "blackjack") + " table." : "Walk up to a table or a machine to play.");
        }

        /// <summary>What a tap on a casino opens: its tables, or a page about the building while nobody can play there. A stadium has a page of its own.</summary>
        internal static PageButton ToCasinoDoor(ScreenKit kit, LotQuote lot) =>
            kit.Go("Open", "Open " + lot.Address + ", " + lot.Kind, lot.Stadium.Length > 0 ? "stadium:" + Text(lot.Number) : lot.IsGift ? "named:" + lot.GiftNumber : lot.Works >= Fix.Zero || !(lot.Mine || lot.Casino.Length > 0 && !lot.Casino.StartsWith("old-", StringComparison.Ordinal)) ? "casinolot:" + Text(lot.Number) : "casino:" + lot.Casino);

        internal PageButton ToCasino(int number, string name, string label) => PageButton.Do(label, "Show " + name + " and its neighborhood from above", () => { _picked = number; _kit.Nav.Go("townmap:" + LotMaker.PlaceOf(number)); return ""; });

        internal static string CasinoState(LotQuote lot) => lot.Stadium.Length > 0 ? lot.Kind + (lot.Mine ? ", yours" : "") + (lot.Works >= Fix.Zero ? ", " + Words.Percent(lot.Works, "0") + " done" : "") : lot.Works >= Fix.Zero ? "Being built, opens on " + lot.Ready.Words : lot.Kind + (lot.Mine ? ", yours" : "");

        private void AddCasinos(Page page, List<LotQuote> casinos)
        {
            foreach (LotQuote lot in casinos) page.Add("casino " + lot.Number, new RowItem { Icon = lot.Stadium.Length > 0 ? "giants" : lot.IsGift ? "giving" : "casino", Title = lot.Address, Detail = CasinoState(lot), Tap = ToCasinoDoor(_kit, lot) });
        }

        /// <summary>The player's giant projects in the country or a city.</summary>
        private void AddGiants(Page page, List<GiantView> giants)
        {
            if (giants.Count == 0) return;
            page.Heading("Your giant projects");
            foreach (GiantView own in giants) page.Add("giant " + own.Number, new RowItem { Icon = "giants", Title = own.Name, Detail = own.Place + "\n" + GiantScreens.StateOf(own), Value = Words.Short(own.Worth), Tap = _kit.Go("Open", "Open " + own.Name, "giant:" + own.Number) });
        }

        /// <summary>A stadium on the map, of the player's team or of one that was sold.</summary>
        public async Task AddStadiumAsync(Page page, string about)
        {
            int number = Number(about);
            LotQuote? lot = number < 0 ? null : (await _kit.Game.GetTownAsync(LotMaker.PlaceOf(number)))?.Casinos.Find(item => item.Number == number && item.Stadium.Length > 0);
            page.Title = lot?.Address ?? "Stadium";
            if (lot == null)
            {
                page.Text("none", "There is no stadium here any more.");
                return;
            }
            page.Subtitle = lot.Town + ", " + lot.City;
            page.Add("photo", new PhotoItem { Name = "city/" + CityMap.PictureOf(lot), Shows = "A picture of the building" });
            bool isBuilt = lot.Works < Fix.Zero;
            if (!isBuilt) page.Add("works", new FiguresItem().Add("Finished", Words.Percent(lot.Works, "0")));
            page.Text("about", !isBuilt ? "The stands are going up. Your team plays from the day they are finished." : (lot.Mine ? "Your team plays here." : "The team that plays here belongs to new owners now.") + (lot.HasGame ? " There is a game tonight, and the lights are on." : " The lights go on in the evening when there is a game."), Tone.Normal);
            page.Actions("map", ToCasino(lot.Number, lot.Address, "Show it on the map"));
            if (lot.Mine) page.Footer.Add(_kit.Go("See the project", "Open " + lot.Address, "giant:" + lot.Giant, ButtonStyle.Main));
        }

        /// <summary>A casino that is being built, or one whose owner sold it.</summary>
        public async Task AddCasinoLotAsync(Page page, string about)
        {
            int number = Number(about);
            LotQuote? lot = number < 0 ? null : (await _kit.Game.GetTownAsync(LotMaker.PlaceOf(number)))?.Casinos.Find(item => item.Number == number);
            page.Title = lot?.Address ?? "Casino";
            if (lot == null)
            {
                page.Text("none", "There is no casino here any more.");
                return;
            }
            page.Subtitle = lot.Town + ", " + lot.City;
            page.Add("photo", new PhotoItem { Name = "city/" + CityMap.PictureOf(lot), Shows = "A picture of the building" });
            bool isBuilt = lot.Works < Fix.Zero;
            if (!isBuilt)
            {
                page.Add("works", new FiguresItem().Add("Finished", Words.Percent(lot.Works, "0")).Add("Opens on", lot.Ready.Words));
                page.Text("about", (lot.Works < Fix.Ratio(35, 100) ? "The ground is being dug and the foundation is poured." : "The walls are going up.") + (lot.Mine ? " Nothing is earned here until the doors open." : ""), Tone.Normal);
            }
            else page.Text("about", lot.Mine ? "It is yours." : "It belongs to new owners now. Their tables are not open to you.", Tone.Normal);
            page.Actions("map", ToCasino(lot.Number, lot.Address, "Show it on the map"));
            if (lot.Mine) page.Footer.Add(_kit.Go("See the business", "Open " + lot.Address, "firm:" + lot.Casino.Substring(4), ButtonStyle.Main));
        }

        private string Turn(int quarters)
        {
            _turn = (_turn + quarters) % 4;
            return "";
        }

        /// <summary>Everything for sale in a city.</summary>
        public async Task AddCityLotsAsync(Page page, string about)
        {
            CityView? city = await _kit.Game.GetCityAsync(Number(about));
            page.Title = city == null ? "City" : "For sale in " + city.Quote.Name;
            if (city == null)
            {
                page.Text("none", "There is no such city.");
                return;
            }
            var lots = new List<LotQuote>(await _kit.Game.GetForSaleAsync(city.Quote.Index));
            var chips = page.Add("show", new ChipsItem());
            foreach ((string id, string label, _) in SaleKinds)
            {
                string target = id;
                PageButton chip = PageButton.Do(label, "Show " + label, () => { _kind = target; return ""; });
                chip.Selected = _kind == id;
                chips.Choices.Add(chip);
            }
            lots = lots.FindAll(Array.Find(SaleKinds, kind => kind.Id == _kind).Shows);
            LotSort sort = AddSorting(page, Words.Count(lots.Count, "place") + " for sale", lots.Count, "town");
            AddCards(page, sort.Of(lots), true, sort, await SavedAsync());
            if (lots.Count == 0) page.Text("none", "Nothing like that has a sign outside right now. New ones come up every few days.");
        }

        private static readonly (string Id, string Label, Predicate<LotQuote> Shows)[] SaleKinds =
        {
            ("", "All", lot => true),
            ("homes", "Homes", Listings.IsHouse),
            ("rentals", "Apartments", lot => lot.Space == "homes" && lot.Units > 1),
            ("business", "For business", lot => lot.Space.Length > 0 && lot.Space != "homes"),
            ("land", "Empty land", lot => lot.Building.Length == 0),
        };

        // ---- Saved homes -----------------------------------------------------------------------------------

        private async Task<HashSet<int>> SavedAsync() => new HashSet<int>(await _kit.Game.GetSavedLotsAsync());

        /// <summary>What the player gave a heart, the newest first.</summary>
        public async Task AddSavedAsync(Page page)
        {
            page.Title = "Saved places";
            var lots = new List<LotQuote>();
            foreach (int number in await _kit.Game.GetSavedLotsAsync()) if (await _kit.Game.GetLotAsync(number) is LotView lot) lots.Add(lot.Quote);
            if (lots.Count == 0) page.Text("none", "Tap the heart on a home or building to find it here again.");
            LotSort sort = AddSorting(page, Words.Count(lots.Count, "place"), lots.Count, "saved");
            AddCards(page, sort.Of(lots), true, sort, await SavedAsync());
        }

        private PageButton Heart(LotQuote lot, bool saved) => new PageButton("Save", saved ? "Saved. Take " + lot.Address + " off your list" : "Save " + lot.Address + " to look at again", async () =>
        {
            bool done = await _kit.Game.SaveLotAsync(lot.Number, !saved);
            return saved ? "" : done ? "Saved. You find it on the Property tab." : "Your list is full. Take something off it first.";
        }) { Selected = saved };

        /// <param name="isShort">Leaves the figures to the page of the lot, so that more of the street can be seen.</param>
        private async Task<PanelItem> PanelAsync(LotQuote lot, bool isShort = false)
        {
            LotView view = (await _kit.Game.GetLotAsync(lot.Number))!;
            var panel = new PanelItem();
            panel.About.Subject = "lot " + lot.Number;
            Money price = lot.Mine ? lot.Value : lot.HasAuction ? lot.AuctionStart : view.PriceNow;
            panel.About.Add("name", new RowItem
            {
                Title = lot.Address, Detail = lot.Kind + (view.Units > 1 ? ", " + UnitsOf(view, view.Units) : ""), Value = Words.Money(price), Note = lot.Mine ? "Yours" : lot.HasAuction ? "Auction on " + lot.AuctionDay.Words : lot.ForSale ? "For sale" : lot.Leaseback.Length > 0 ? lot.Leaseback + " stays" : "Not for sale, but ask",
                NoteTone = lot.Mine ? Tone.Accent : Tone.Quiet, Tap = Open(lot),
            });
            if (lot.Works >= Fix.Zero) panel.About.Text("works", "Builders are at work here.");
            else if (isShort)
            {
            }
            else if (lot.IsRange && view.Ranch is RanchView ranch)
                panel.About.Add("figures", new FiguresItem().Add("Land", Words.Acres(lot.Ground)).Add("Price an acre", Words.Short(Words.AnAcre(price, lot.Ground))).Add("Room for", Words.Whole(ranch.Room) + " cows"));
            else if (lot.Building.Length > 0)
                panel.About.Add("figures", new FiguresItem().Add("Rent a month", Words.Tight(view.LeaseRent > Money.Zero ? view.LeaseRent * Fix.Ratio(1, 12) : view.FullRent)).Add("Rent yield", Words.Percent(lot.Yield)).Add("Area vacancy", Words.Percent(view.Empty)));
            else panel.About.Add("figures", new FiguresItem().Add("Land", Words.Acres(lot.Ground)).Add("Price an acre", Words.Short(Words.AnAcre(price, lot.Ground))).Add("Tax", Words.Money(view.Tax) + "/mo"));
            if (lot.Mine) panel.Actions.Add(_kit.Go("Manage it", "Manage " + lot.Address, "lot:" + lot.Number, ButtonStyle.Main));
            else
            {
                panel.Actions.Add(_kit.Go("Details", "See everything about " + lot.Address, "lot:" + lot.Number));
                panel.Actions.Add(lot.HasAuction ? _kit.Sheet("Bid", "Bid for " + lot.Address, "bidlot:" + lot.Number, ButtonStyle.Main) : _kit.Sheet(isShort ? "Offer" : "Make an offer", "Make an offer for " + lot.Address, "buylot:" + lot.Number, ButtonStyle.Main));
            }
            return panel;
        }

        private static string UnitsOf(LotView lot, int count) => Words.Count(count, Listings.UnitOf(lot.Quote.Space));

        public async Task AddLayersAsync(Page page, string about)
        {
            page.Title = "What the edges show";
            foreach ((MapLayer layer, string name, string means) in Layers)
            {
                MapLayer target = layer;
                page.Add("layer " + name, new RowItem { Title = name, Detail = means, Chosen = _layer == layer, Tap = PageButton.Do("Choose", "Show " + name, () => { _layer = target; _kit.Nav.CloseAllSheets(); return ""; }) });
            }
            page.Text("white", "Your own lots and the one you tapped have a white edge.");
            TownView? town = await FindTownAsync(about);
            if (town == null) return;
            page.Heading("What the space here is worth");
            foreach (SpaceView space in town.Spaces)
            {
                page.Add("space " + space.Id, new RowItem
                {
                    Title = space.Name, Detail = "Rent " + Words.Money(space.Rent) + " a year \u00B7 " + Words.Percent(space.Empty, "0") + " empty, usually " + Words.Percent(space.UsualEmpty, "0"), Value = Words.Short(space.Price), Note = "a square foot", NoteTone = Tone.Quiet,
                });
            }
        }

        // ---- Sorting ---------------------------------------------------------------------------------------

        /// <summary>One way to put a list of lots in order.</summary>
        private sealed class LotSort
        {
            private readonly Comparison<LotQuote>? _order;

            /// <param name="order">Null to leave the list as it comes.</param>
            /// <param name="says">What a row has to add so that the order can be seen, or null.</param>
            public LotSort(string id, string label, Comparison<LotQuote>? order, Func<LotQuote, string>? says = null)
            {
                Id = id;
                Label = label;
                _order = order;
                Says = says ?? (lot => "");
            }

            public string Id { get; }
            public string Label { get; }
            public Func<LotQuote, string> Says { get; }

            public List<LotQuote> Of(List<LotQuote> lots)
            {
                var sorted = new List<LotQuote>(lots);
                if (_order == null) return sorted;
                sorted.Sort((a, b) =>
                {
                    int order = _order(a, b);
                    return order != 0 ? order : a.Number.CompareTo(b.Number);
                });
                return sorted;
            }
        }

        private static readonly LotSort Cheapest = new LotSort("", "Cheapest", (a, b) => PriceOf(a).CompareTo(PriceOf(b)));
        private static readonly LotSort Newest = new LotSort("", "Last saved", null);
        private static readonly LotSort Soonest = new LotSort("", "Soonest", null);
        private static readonly LotSort LowPrice = new LotSort("price", "Cheapest", (a, b) => PriceOf(a).CompareTo(PriceOf(b)));
        private static readonly LotSort Dearest = new LotSort("dearest", "Most expensive", (a, b) => PriceOf(b).CompareTo(PriceOf(a)));
        private static readonly LotSort HighYield = new LotSort("yield", "Best rent yield", (a, b) => b.Yield.CompareTo(a.Yield));
        private static readonly LotSort Largest = new LotSort("size", "Largest", (a, b) => LargeOf(a) != LargeOf(b) ? LargeOf(b).CompareTo(LargeOf(a)) : b.Ground.CompareTo(a.Ground));
        /// <summary>The floor space, or the land where it is what one buys a ranch for.</summary>
        private static long LargeOf(LotQuote lot) => lot.IsRange ? lot.Ground : lot.Area;
        private static readonly LotSort BestKept = new LotSort("condition", "Best condition", (a, b) => KeptOf(b).CompareTo(KeptOf(a)), ConditionOf);
        private static readonly LotSort ByCity = new LotSort("city", "City", (a, b) => string.CompareOrdinal(a.City, b.City));

        private static readonly LotSort[] TownSorts = { Cheapest, Dearest, HighYield, Largest, BestKept };
        private static readonly LotSort[] CountrySorts = { Cheapest, Dearest, HighYield, Largest, BestKept, ByCity };
        private static readonly LotSort[] SavedSorts = { Newest, LowPrice, Dearest, HighYield, Largest, BestKept, ByCity };
        private static readonly LotSort[] AuctionSorts = { Soonest, LowPrice, Dearest, HighYield, Largest, BestKept, ByCity };
        private static readonly LotSort[] OwnSorts =
        {
            new LotSort("", "Most valuable", null),
            new LotSort("earned", "Earns most", (a, b) => (b.LastRent - b.LastCosts).CompareTo(a.LastRent - a.LastCosts)),
            new LotSort("yield", "Rent yield", (a, b) => b.Yield.CompareTo(a.Yield), lot => lot.Yield > Fix.Zero ? "Rent yield " + Words.Percent(lot.Yield) : ""),
            new LotSort("size", "Largest", (a, b) => LargeOf(a) != LargeOf(b) ? LargeOf(b).CompareTo(LargeOf(a)) : b.Ground.CompareTo(a.Ground), SizeOf),
            new LotSort("worn", "Needs repair", (a, b) => a.Condition.CompareTo(b.Condition), ConditionOf),
            ByCity,
        };

        /// <summary>The choices above a list, if there is something to sort.</summary>
        private static LotSort AddSorts(Page page, int count, LotSort[] sorts, string chosen, Action<string> choose)
        {
            LotSort now = Array.Find(sorts, sort => sort.Id == chosen) ?? sorts[0];
            if (count < 2) return now;
            var chips = page.Add("sort", new ChipsItem { Title = "Sort by" });
            foreach (LotSort sort in sorts)
            {
                string id = sort.Id;
                PageButton chip = PageButton.Do(sort.Label, "Sort by " + sort.Label.ToLowerInvariant(), () => { choose(id); return ""; });
                chip.Selected = sort == now;
                chips.Choices.Add(chip);
            }
            return now;
        }

        /// <summary>The ways to sort a list of things for sale, by the name of the list.</summary>
        private static LotSort[] SortsOf(string list) => list == "town" ? TownSorts : list == "auctions" ? AuctionSorts : list == "saved" ? SavedSorts : CountrySorts;

        /// <summary>How many there are, and beside it how they are sorted, which a tap changes.</summary>
        private LotSort AddSorting(Page page, string title, int count, string list)
        {
            LotSort[] sorts = SortsOf(list);
            LotSort now = Array.Find(sorts, sort => sort.Id == _lotSort) ?? sorts[0];
            if (count > 0) page.Add("sort", new HeadingItem { Title = title, Link = count < 2 ? null : _kit.Sheet(now.Label + " first", "Sorted by " + now.Label.ToLowerInvariant() + ". Change it", "sortlots:" + list) });
            return now;
        }

        public void AddSortSheet(Page page, string list)
        {
            page.Title = "Sort by";
            LotSort[] sorts = SortsOf(list);
            LotSort now = Array.Find(sorts, sort => sort.Id == _lotSort) ?? sorts[0];
            foreach (LotSort sort in sorts)
            {
                string id = sort.Id;
                page.Add("sort " + id, new RowItem { Title = sort.Label, Chosen = sort == now, Tap = PageButton.Do("Choose", "Sort by " + sort.Label.ToLowerInvariant(), () => { _lotSort = id; _kit.Nav.CloseAllSheets(); return ""; }) });
            }
        }

        /// <summary>The amount that a row shows.</summary>
        private static Money PriceOf(LotQuote lot) => lot.Mine ? lot.Value : lot.HasAuction ? lot.AuctionStart : lot.Asking;

        /// <summary>Land has nothing to keep in shape, so it comes after the buildings.</summary>
        private static Fix KeptOf(LotQuote lot) => lot.Building.Length == 0 ? -Fix.One : lot.Condition;
        private static string ConditionOf(LotQuote lot) => lot.Building.Length == 0 ? "" : "Condition " + Words.Percent(lot.Condition, "0");
        private static string SizeOf(LotQuote lot) => lot.Building.Length == 0 ? Words.Acres(lot.Ground) : Words.Number(lot.Area) + " sq ft";

        private const int CardsAtOnce = 30;

        /// <summary>A card with a photo for everything that can be bought, and a short row for the rest. A long list comes in parts.</summary>
        private void AddCards(Page page, List<LotQuote> lots, bool withTown, LotSort sort, HashSet<int> saved)
        {
            if (_listed != page.Subject)
            {
                _listed = page.Subject;
                _parts = 1;
            }
            int shown = Math.Min(lots.Count, _parts * CardsAtOnce);
            for (int i = 0; i < shown; i++)
            {
                LotQuote lot = lots[i];
                string more = sort.Says(lot), place = lot.Address + ", " + (withTown ? lot.Town + ", " : "") + lot.City;
                if (!IsOffered(lot) && !saved.Contains(lot.Number))
                {
                    page.Add("lot " + lot.Number, new RowItem
                    {
                        Title = lot.Address, Detail = Listings.FactsOf(lot) + (withTown ? "\n" + lot.Town + ", " + lot.City : "") + (more.Length > 0 ? "\n" + more : ""), Value = Words.Money(PriceOf(lot)),
                        Note = lot.Mine ? "Yours" : "Not for sale", NoteTone = lot.Mine ? Tone.Accent : Tone.Quiet, Tap = Open(lot),
                    });
                    continue;
                }
                page.Add("lot " + lot.Number, new ListingItem
                {
                    Photo = Listings.PhotoOf(lot), Tag = Listings.TagOf(lot), Price = Words.Money(PriceOf(lot)), Facts = Listings.FactsOf(lot) + (lot.Yield > Fix.Zero ? "\nRent yield " + Words.Percent(lot.Yield) : "") + (more.Length > 0 ? (lot.Yield > Fix.Zero ? ", " : "\n") + more.ToLowerInvariant() : ""), Place = place,
                    Tap = Open(lot), Heart = Heart(lot, saved.Contains(lot.Number)),
                });
            }
            if (shown < lots.Count) page.Actions("more-lots", PageButton.Do("Show more", "Show " + Math.Min(CardsAtOnce, lots.Count - shown) + " more", () => { _parts++; return ""; }));
        }

        private static readonly (string Id, string Label, Predicate<LotQuote> Shows)[] GrandKinds =
        {
            ("homes", "Homes", lot => lot.IsOneHome && lot.Building.Length > 0),
            ("buildings", "Buildings", lot => !lot.IsOneHome && lot.Building.Length > 0),
            ("land", "Empty land", lot => lot.Building.Length == 0),
        };

        /// <summary>The best buildings of all cities on one page, because each neighborhood has only a few.</summary>
        public async Task AddGrandAsync(Page page)
        {
            page.Title = "Luxury homes and buildings";
            page.Text("about", "They stand on the grand streets of the best neighborhoods, at the back of the map. They cost far more to buy and to keep. A luxury home that is well kept gives more comfort than any other home.", Tone.Normal);
            var chips = page.Add("show", new ChipsItem());
            foreach ((string id, string label, _) in GrandKinds)
            {
                string target = id;
                PageButton chip = PageButton.Do(label, "Show " + label, () => { _grand = target; return ""; });
                chip.Selected = _grand == id;
                chips.Choices.Add(chip);
            }
            Predicate<LotQuote> shows = Array.Find(GrandKinds, kind => kind.Id == _grand).Shows;
            int shown = await AddSortedAsync(page, new List<LotQuote>(await _kit.Game.GetGrandAsync()).FindAll(lot => lot.IsLuxury && shows(lot)), "country");
            page.Text("more", shown == 0 ? "None of them has a sign outside right now. You can still make an offer for any lot on the map." : "Owners of the others may sell too, for more. Tap a building on the map and make an offer.");
        }

        /// <summary>Lots of several cities, with the choices to sort them.</summary>
        private async Task<int> AddSortedAsync(Page page, List<LotQuote> lots, string list)
        {
            LotSort sort = AddSorting(page, Words.Count(lots.Count, "place"), lots.Count, list);
            AddCards(page, sort.Of(lots), true, sort, await SavedAsync());
            return lots.Count;
        }

        public async Task AddRanchesAsync(Page page)
        {
            page.Title = "Ranches";
            page.Text("about", "The large ones lie in the ranch country outside each city, with room for a herd. Smaller ones stand along the country roads where a city ends. Lots that say empty land are meant for a ranch.", Tone.Normal);
            int shown = await AddSortedAsync(page, new List<LotQuote>(await _kit.Game.GetGrandAsync()).FindAll(lot => lot.IsCountry), "country");
            page.Text("more", shown == 0 ? "None of them has a sign outside right now. You can still make an offer for any lot on the map." : "Owners of the others may sell too, for more. Tap a ranch on the map and make an offer.");
        }

        /// <summary>Everything along the beaches of all cities.</summary>
        public async Task AddShoreAsync(Page page)
        {
            page.Title = "Oceanfront property";
            page.Text("about", "These lots lie between the city and the sea. They cost far more than the same building inland and bring more rent. Storms make their insurance dearer. Homes there are more comfortable to live in.", Tone.Normal);
            var chips = page.Add("show", new ChipsItem());
            foreach ((string id, string label, _) in ShoreKinds)
            {
                string target = id;
                PageButton chip = PageButton.Do(label, "Show " + label, () => { _shore = target; return ""; });
                chip.Selected = _shore == id;
                chips.Choices.Add(chip);
            }
            int shown = await AddSortedAsync(page, new List<LotQuote>(await _kit.Game.GetShoreAsync()).FindAll(Array.Find(ShoreKinds, kind => kind.Id == _shore).Shows), "country");
            page.Text("more", shown == 0 ? "Nothing like that has a sign outside right now. You can still make an offer for any lot on the map." : "Owners of the others may sell too, for more. Tap a building on the map and make an offer.");
        }

        private static readonly (string Id, string Label, Predicate<LotQuote> Shows)[] ShoreKinds =
        {
            ("", "All", lot => true),
            ("homes", "Homes", Listings.IsHouse),
            ("buildings", "Buildings", lot => lot.Building.Length > 0 && !Listings.IsHouse(lot)),
            ("land", "Empty land", lot => lot.Building.Length == 0),
        };

        public async Task AddAuctionsAsync(Page page)
        {
            page.Title = "Auctions";
            EstateView estate = await _kit.Game.GetEstateAsync();
            page.Text("about", "You name the most you would pay. The highest bidder gets the lot and pays a little more than the second. Prices often end below market value, but buildings can be worn, and the money must be in the bank that day.", Tone.Normal);
            page.Actions("means", _kit.Sheet("What a foreclosure is", "What foreclosure means", "term:foreclosure", ButtonStyle.Quiet));
            await AddSortedAsync(page, estate.Auctions, "auctions");
            if (estate.Auctions.Count == 0) page.Text("none", "No auctions are planned right now. New ones are named on the first of each month.");
        }

        public async Task AddLeasebacksAsync(Page page)
        {
            page.Title = "Companies that sell and stay";
            EstateView estate = await _kit.Game.GetEstateAsync();
            page.Text("about", "A listed company sells you the building it works in and rents all of it back for years. It pays the taxes and repairs too. If the company goes bankrupt, the building is empty.", Tone.Normal);
            await AddSortedAsync(page, estate.Leasebacks, "country");
            if (estate.Leasebacks.Count == 0) page.Text("none", "No company wants to do that right now. Offers come every few weeks.");
        }

        // ---- One lot ---------------------------------------------------------------------------------------

        private async Task<LotView?> FindAsync(Page page, string about, bool mustOwn)
        {
            LotView? lot = await _kit.Game.GetLotAsync(Number(about));
            if (lot != null && (!mustOwn || lot.Quote.Mine)) return lot;
            page.Title = "Lot";
            page.Text("none", lot == null ? Nowhere : "You do not own " + lot.Quote.Address + ".");
            return null;
        }

        /// <summary>What the sea does to a lot, in plain words.</summary>
        private static string SeaOf(LotView lot)
        {
            string text = (lot.Quote.IsOceanfront ? "It lies right on the beach. " : "It lies one lot from the beach. ") + "The sea adds " + Words.Percent(lot.SeaPrice, "0") + " to the price";
            if (lot.Quote.Building.Length == 0) return text + ", and " + Words.Percent(lot.SeaRent, "0") + " to the rent of what you build there. The plan for this lot allows: " + lot.SeaPlan + ".";
            text += " and " + Words.Percent(lot.SeaRent, "0") + " to the rent";
            if (lot.CanLive) text += ", and " + Words.Number(lot.SeaComfort) + " to the comfort of living there";
            return text + ". Because of storms, insurance costs " + Words.Money(lot.Insurance) + " a month. Inland it would be " + Words.Money(lot.InlandInsurance) + ".";
        }

        private static string Lasts(LotView lot) => lot.YearBuilt > 0 ? Text(lot.YearBuilt) : "New";

        public async Task AddLotAsync(Page page, string about)
        {
            LotView? found = await FindAsync(page, about, false);
            if (found == null) return;
            LotView lot = found;
            LotQuote quote = lot.Quote;
            page.Title = quote.Address;
            page.Subtitle = quote.Town + ", " + quote.City;
            AddPhoto(page, lot, quote.Mine ? null : Heart(quote, (await SavedAsync()).Contains(quote.Number)));
            if (quote.Mine)
            {
                TownView? around = quote.IsRange ? await FindTownAsync(Text(lot.TownIndex)) : null;
                _seen = await _kit.Game.GetGivingAsync();
                AddMine(page, lot, around == null ? null : RangeMap.Country(around, await SkyAsync(around.Quote.Sky), -1, quote.Number, true, item => FromAbove(lot, "See all of the land")));
            }
            else await AddOthersAsync(page, lot);

            page.Heading(quote.Building.Length == 0 ? "The land" : "The building");
            var facts = page.Add("facts", new FiguresItem().Add("Kind", quote.Kind).Add("Land", Words.Acres(quote.Ground)));
            if (quote.Building.Length == 0) facts.Add("Worth an acre", Words.Short(Words.AnAcre(quote.Value, quote.Ground)));
            if (quote.Building.Length > 0)
            {
                if (quote.StyleName.Length > 0) facts.Add("Style", quote.StyleName);
                facts.Add("Floor space", Words.Number(lot.Area) + " sq ft").Add("Built", Lasts(lot)).Add("Condition", Words.Percent(quote.Condition, "0"), _kit.Term("condition")).Add("Finish", Finishes[lot.Finish], _kit.Term("finish")).Add("Floors", Words.Number(lot.Floors)).Add(lot.CanLive ? "Homes" : "Units", Words.Number(lot.Units));
                if (lot.Extras.Count > 0) facts.Add("Added", string.Join(", ", lot.Extras));
                if (lot.CanLive) facts.Add("Comfort to live in", Words.Whole(lot.Comfort), _kit.Term("comfort"));
            }
            if (lot.Abroad != null)
            {
                page.Heading("In " + lot.Abroad.Name);
                WorldScreens.AddMoney(page, _kit, lot.Abroad);
                WorldScreens.AddTaxes(page, _kit, lot.Abroad, lot.PropertyTax);
            }
            if (quote.IsShore) page.Text("sea", SeaOf(lot), Tone.Normal);
            if (!quote.Mine) _ranches.AddOffer(page, lot);
            page.Text("town", lot.TownAbout + ".");
            page.Actions("map", FromAbove(lot, "Show it on the map"), ToStreet("Walk there", "Walk past " + quote.Address, lot.TownIndex, quote.Number));
        }

        private PageButton FromAbove(LotView lot, string label) => PageButton.Do(label, "Show " + lot.Quote.Address + " and its neighborhood from above", () => { _picked = lot.Quote.Number; _kit.Nav.Go("townmap:" + lot.TownIndex); return ""; });

        private void AddPhoto(Page page, LotView lot, PageButton? heart)
        {
            LotQuote quote = lot.Quote;
            if (_photoOf != quote.Number)
            {
                _photoOf = quote.Number;
                _photo = 0;
            }
            List<(string Name, string Where)> photos = Listings.PhotosOf(quote);
            if (_photo >= photos.Count) _photo = 0;
            (string name, string where) = photos[_photo];
            page.Add("picture", new PhotoItem
            {
                Name = name, Shows = quote.Kind + ". " + where, Count = photos.Count == 1 ? "" : where + ", " + (_photo + 1) + " of " + photos.Count, Next = photos.Count == 1 ? null : PageButton.Do("Next photo", "Show the next photo", () => { _photo = (_photo + 1) % photos.Count; return ""; }),
                Corner = PictureOf(quote), CornerTap = FromAbove(lot, "See from above"), Heart = heart,
            });
        }

        /// <summary>The name on the roof of an own building.</summary>
        private string _sign = "";
        private int _signOf = -1;

        private void AddSignRow(Page page, LotQuote quote)
        {
            if (!CityMap.TakesSign(quote)) return;
            page.Add("sign", new RowItem { Title = "Name on the roof", Detail = quote.Sign.Length == 0 ? "Gold letters that everyone sees on the map" : quote.Sign, Tap = _kit.Sheet(quote.Sign.Length == 0 ? "Put one up" : "Change", "Change the name on the roof of " + quote.Address, "sign:" + quote.Number) });
        }

        public async Task AddSignAsync(Page page, string about)
        {
            page.Title = "Name on the roof";
            LotView? lot = await _kit.Game.GetLotAsync(Number(about));
            if (lot == null || !CityMap.TakesSign(lot.Quote))
            {
                page.Text("none", "There is no roof of yours here that can carry a name.");
                return;
            }
            int number = lot.Quote.Number;
            if (_signOf != number)
            {
                _signOf = number;
                _sign = lot.Quote.Sign.Length > 0 ? lot.Quote.Sign : LastNameOf((await _kit.Game.GetPlayerAsync()).Name);
            }
            page.Subtitle = lot.Quote.Address;
            page.Add("name", new FieldItem { Label = "Name", Value = _sign, Hint = "Up to " + LocalGameService.LongestSign + " letters", MostLetters = LocalGameService.LongestSign, Typed = text => _sign = text });
            page.Text("about", "Gold letters on the edge of the roof, lit at night. They cost nothing and change nothing about the building. Short names are easier to read from far away.");
            page.Actions("put", new PageButton("Put it up", "Put this name on the roof", async () =>
            {
                string typed = _sign.Trim();
                if (LocalGameService.SignFrom(typed).Length == 0) return "Type a name with at least one letter or number.";
                string? stands = await _kit.Game.PutSignAsync(number, typed);
                if (stands == null) return "This building is not yours anymore.";
                _signOf = -1;
                _kit.Nav.Go("townmap:" + lot.TownIndex);
                _picked = number;
                return stands + " is on the roof now.";
            }, ButtonStyle.Main));
            if (lot.Quote.Sign.Length > 0) page.Actions("take", new PageButton("Take it down", "Take the name off the roof", async () =>
            {
                await _kit.Game.PutSignAsync(number, "");
                _signOf = -1;
                _kit.Nav.CloseAllSheets();
                return "The letters are gone.";
            }, ButtonStyle.Quiet));
        }

        private static string LastNameOf(string name)
        {
            string sign = LocalGameService.SignFrom(name.Substring(name.TrimEnd().LastIndexOf(' ') + 1));
            return sign.Length > 0 ? sign : LocalGameService.SignFrom(name);
        }

        /// <summary>What a price is in the money of the country, for a lot abroad.</summary>
        private static string Local(LotView lot, Money price) => lot.Abroad == null || WorldScreens.Local(lot.Abroad, price) is not string local || local.Length == 0 ? "" : "About " + local + " today";

        /// <summary>The light card under the photo.</summary>
        private void AddSummary(Page page, LotView lot, Money price)
        {
            LotQuote quote = lot.Quote;
            var card = page.Add("price", new SummaryItem
            {
                Value = Words.Money(price), Side = quote.HasAuction ? "First bid" : quote.Leaseback.Length > 0 ? "The company stays" : !quote.ForSale ? "Not for sale, but ask" : quote.DaysForSale == 0 ? "New today" : Words.Count(quote.DaysForSale, "day") + " for sale",
                Place = quote.Address + ", " + quote.City + (quote.PriceCut > Money.Zero ? "\nThe price came down by " + Words.Money(quote.PriceCut) : "") + (Local(lot, price) is string local && local.Length > 0 ? "\n" + local : ""),
            });
            if (quote.Building.Length == 0) card.Add(Words.Tight(Words.AnAcre(price, quote.Ground)), "an acre");
            else if (Listings.IsHouse(quote)) card.Add(Words.Number(Listings.BedroomsOf(quote)), "bedrooms");
            else card.Add(Words.Number(quote.Units), Listings.UnitOf(quote.Space) + (quote.Units == 1 ? "" : "s"));
            if (quote.Building.Length > 0) card.Add(Words.Number(quote.Area), "sq ft inside");
            string acres = Words.Acres(quote.Ground);
            card.Add(acres.Substring(0, acres.IndexOf(' ')), "acres of land");
            if (quote.Building.Length > 0) card.Add(Lasts(lot), "built").Add(Words.Percent(quote.Condition, "0"), "condition", _kit.Term("condition"));
            if (quote.IsRange && lot.Ranch is RanchView ranch) card.Add(Words.Number((long)ranch.Room.ToDecimal()), "cows it feeds");
            else card.Add(Listings.LevelWords(lot.TownLevel), "neighborhood");
        }

        /// <summary>What a month of owning it costs and brings, with a usual mortgage.</summary>
        private async Task AddMonthAsync(Page page, LotView lot, Money price)
        {
            LotQuote quote = lot.Quote;
            bool leased = lot.LeaseRent > Money.Zero, isLand = quote.Building.Length == 0;
            Money rent = isLand ? Money.Zero : leased ? lot.LeaseRent * Fix.Ratio(1, 12) : lot.FullRent, empty = leased ? Money.Zero : rent * lot.Empty, costs = leased ? Money.Zero : lot.Keep + lot.Tax;

            // An ordinary loan pays four fifths, or less where the bank gives no more. Auctions want cash, and a loan can come after.
            Money borrow = price * Fix.Ratio(4, 5);
            MortgageView? loan = LongestOf(await _kit.Game.GetMortgagesAsync(quote.Number, price, borrow, false));
            if (loan != null && loan.Refusal.Length == 0 && loan.Most > Money.Zero && loan.Most < borrow) loan = LongestOf(await _kit.Game.GetMortgagesAsync(quote.Number, price, borrow = loan.Most, false));
            bool hasLoan = loan != null && loan.Refusal.Length == 0 && loan.Most > Money.Zero;
            Money payment = hasLoan ? loan!.Payment : Money.Zero;

            page.Heading("What it would cost you each month", _kit.Term("mortgage"));
            if (hasLoan) page.Row("mortgage", "Mortgage, " + Words.Percent(Fix.One - Fix.FromRaw(WideMath.MulDiv(borrow.Cents, Fix.Scale, price.Cents)), "0") + " down, " + Words.Percent(loan!.Rate), "Over " + Words.Count(loan.Years, "year"), Words.Money(payment));
            else page.Row("mortgage", "Mortgage", "No bank would lend you money for it now, so you would pay all of it at once" + (loan == null || loan.Refusal.Length == 0 ? "" : ".\n" + loan.Refusal), "None");
            if (leased) page.Row("costs", "Tax, upkeep and insurance", "The company pays them", Words.Money(Money.Zero));
            else page.Row("costs", isLand ? "Property tax" : "Property tax, upkeep and insurance", "The tax is " + Words.Percent(lot.PropertyTax, "0.0#") + " of the value a year in " + StateOf(lot.Quote), Words.Money(costs));
            if (!isLand)
            {
                page.Add("rent", new RowItem { Title = leased ? "Rent from " + (quote.Leaseback.Length > 0 ? quote.Leaseback : quote.Use) : "Rent you could get", Detail = leased ? "" : "If all of it is let. Usually " + Words.Percent(lot.Empty) + " of similar space here is empty", Value = Words.Money(rent) });
                Money before = rent - empty - costs, left = before - payment;
                page.Add("left", new RowItem
                {
                    Title = left < Money.Zero ? "You would add" : "Left over", Detail = "After usual empty months" + (hasLoan ? " and the mortgage" : "") + ", before income tax", Value = Words.Money(Words.Size(left)),
                    Note = price <= Money.Zero ? "" : Words.Percent(Fix.FromRaw(WideMath.MulDiv((before * Twelve).Cents, Fix.Scale, price.Cents))) + " a year of the price" + (hasLoan ? ", without a loan" : ""), NoteTone = Tone.Quiet,
                });
            }
            page.Heading("What it is worth", isLand ? null : _kit.Term("rent_yield"));
            page.Row("worth", "Our estimate of its value", price > quote.Value ? "The price is above it" : price < quote.Value ? "The price is below it" : "", Words.Money(quote.Value));
            if (lot.SoldIn > 0) page.Row("sold", "Last sold", "", lot.SoldFor > Money.Zero ? Words.Money(lot.SoldFor) + " in " + Text(lot.SoldIn) : "In " + Text(lot.SoldIn));
            if (lot.KnownOwner is LotOwnerView known) page.Add("owner", new RowItem { Title = "Owner", Detail = known.About, Value = known.Name, Tap = ToOwner(known) });
            else if (quote.RivalNumber == 0) page.Row("owner", "Owner", "", lot.Owner);
            else page.Add("owner", new RowItem { Title = "Owner", Detail = "Your rival", Value = lot.Owner, Tap = _kit.Go("Open", "Open " + lot.Owner, "rival:" + quote.RivalNumber.ToString(System.Globalization.CultureInfo.InvariantCulture)) });
        }

        private PageButton? ToOwner(LotOwnerView owner) => owner.Number < 0 ? null : _kit.Go("Open", "Open " + owner.Name, (owner.Kind == LotOwnerKind.HedgeFund ? "hedgefund:" : "investor:") + Text(owner.Number));

        /// <summary>What a talk with the owner tells about why they sell.</summary>
        private static string ReasonOf(LotReason why)
        {
            switch (why)
            {
                case LotReason.Moves: return "The owner has had it for years and wants something new.";
                case LotReason.Gain: return "The owner has made a good profit and wants to take it.";
                case LotReason.Fear: return "Prices are falling here and the owner is afraid. They may take less.";
                case LotReason.Broke: return "The owner lost a lot of money on the stock market and has to sell. They may take less.";
                default: return "";
            }
        }

        // ---- Who buys in a city ----------------------------------------------------------------------------

        private const int SalesShown = 20;

        public async Task AddCitySalesAsync(Page page, string about)
        {
            CitySalesView? city = await _kit.Game.GetCitySalesAsync(Number(about));
            page.Title = "Who buys here";
            if (city == null)
            {
                page.Text("none", "Nothing is known about sales here.");
                return;
            }
            page.Subtitle = city.Name;
            page.Add("figures", new FiguresItem().Add("They own", Words.Number(city.Owned) + " of " + Words.Number(city.Lots)).Add("Want to sell", Words.Number(city.Selling)));
            page.Text("about", "The people and hedge funds you meet on the stock market buy homes and buildings too. They can outbid you, sell to you, and buy from you.", Tone.Normal);
            page.Heading("The last sales");
            if (city.Sales.Count == 0) page.Text("no-sales", "None of them bought or sold here lately.");
            for (int i = 0; i < city.Sales.Count && i < SalesShown; i++)
            {
                LotSaleView sale = city.Sales[i];
                page.Add("sale " + Text(i), new RowItem
                {
                    Title = sale.Address, Detail = sale.Kind + ", " + sale.Town + "\n" + WordsOf(sale), Value = Words.Money(sale.Price), Note = sale.Date.Words, NoteTone = Tone.Quiet, Tap = _kit.Go("Open", "Open " + sale.Address, "lot:" + Text(sale.Lot)),
                });
            }
            page.Heading("Who they are");
            foreach (LotBuyersView kind in city.Buyers)
            {
                page.Add("kind " + kind.Name, new RowItem
                {
                    Title = kind.Name, Detail = LooksFor(kind) + (kind.Here == 0 ? "" : " " + Words.Number(kind.Here) + " here."), Value = Words.Number(kind.Owned), Note = Words.Short(kind.Worth) + " in all", NoteTone = Tone.Quiet,
                });
            }
        }

        private static string WordsOf(LotSaleView sale) =>
            sale.Buyer.Kind == LotOwnerKind.Nobody ? "Sold by " + (sale.Seller.Kind == LotOwnerKind.You ? "you" : sale.Seller.Name)
            : "Bought by " + (sale.Buyer.Kind == LotOwnerKind.You ? "you" : sale.Buyer.Name) + (sale.Seller.Kind == LotOwnerKind.Nobody ? "" : ", from " + (sale.Seller.Kind == LotOwnerKind.You ? "you" : sale.Seller.Name));

        private static string LooksFor(LotBuyersView kind) =>
            kind.IsFunds ? "The largest buildings they can pay for, for the rent." : kind.Looks == LotLook.Home ? "A house to live in, where they are." : kind.Looks == LotLook.Hot ? "Goes where prices rise, and sells when they fall."
            : kind.Looks == LotLook.Rent ? "A lot of rent for the price." : "Large buildings in cities where prices are low.";

        private static MortgageView? LongestOf(IReadOnlyList<MortgageView> loans)
        {
            MortgageView? longest = null;
            foreach (MortgageView loan in loans) if (longest == null || (loan.Refusal.Length == 0 && longest.Refusal.Length > 0) || (loan.Refusal.Length == 0 == (longest.Refusal.Length == 0) && loan.Years > longest.Years)) longest = loan;
            return longest;
        }

        private async Task AddOthersAsync(Page page, LotView lot)
        {
            LotQuote quote = lot.Quote;
            string number = Text(quote.Number);
            bool isBusy = !quote.HasAuction && (quote.Works >= Fix.Zero || lot.Works != null);
            Money price = quote.HasAuction ? quote.AuctionStart : lot.PriceNow;
            AddSummary(page, lot, price);
            if (quote.HasAuction)
            {
                if (lot.MyBid > Money.Zero) page.Add("my-bid", new CardItem { Kind = CardKind.Step, Title = "Your bid is in", Detail = "You would pay at most " + Words.Money(lot.MyBid) + "." });
                page.Text("auction-day", "The auction is on " + quote.AuctionDay.Words + ".", Tone.Accent);
                AddBidders(page, lot);
            }
            else if (isBusy) page.Add("works", new CardItem { Title = "Builders are at work here", Detail = "The owner will not sell now.", Meter = Math.Max(0, (double)quote.Works.ToDecimal()) });
            else if (quote.Leaseback.Length > 0)
            {
                var card = page.Add("lease", new CardItem { Kind = CardKind.Step, Title = quote.Leaseback + " stays as your tenant", Detail = "For " + Words.Count(lot.LeaseYears, "year") + " at " + Words.Money(lot.LeaseRent) + " a year, 2% more every January. It pays all costs." });
                if (lot.TenantId.Length > 0) card.Actions.Add(_kit.Go("Look at the company", "Open " + quote.Leaseback, "company:" + lot.TenantId));
            }
            else if (lot.Called) page.Add("called", new CardItem { Kind = CardKind.Step, Title = "The owner called you first", Detail = "Because you deal fairly. Until " + lot.CalledUntil.Words + " nobody else hears that it is for sale." });
            else if (!lot.IsTalking) page.Text("answer", "The owner named this price in answer to your offer, and stands by it for a while.", Tone.Accent);
            else if (!quote.ForSale) page.Text("answer", "There is no sign outside, so the owner wants more than it is worth. You can still ask.");
            else if (lot.Why != LotReason.None) page.Text("reason", ReasonOf(lot.Why), quote.Hurries ? Tone.Accent : Tone.Normal);
            if (!isBusy) AddPresence(page, lot);
            if (quote.HasAuction) page.Footer.Add(_kit.Sheet(lot.MyBid > Money.Zero ? "Change your bid" : "Bid", "Bid for " + quote.Address, "bidlot:" + number, ButtonStyle.Main));
            else if (!isBusy) page.Footer.Add(_kit.Sheet("Make an offer", "Make an offer for " + quote.Address, "buylot:" + number, ButtonStyle.Main));
            await AddMonthAsync(page, lot, price);
        }

        /// <summary>The two letters of the state, or the country.</summary>
        private static string StateOf(LotQuote lot) => lot.City.Substring(lot.City.LastIndexOf(", ", StringComparison.Ordinal) is int comma && comma >= 0 ? comma + 2 : 0);

        /// <summary>What being there changes: who may bid, and what an owner takes off the price.</summary>
        private void AddPresence(Page page, LotView lot)
        {
            LotQuote quote = lot.Quote;
            PageButton trip = _kit.Sheet(quote.HasAuction ? "Travel there" : "Visit it", "Plan a trip to " + quote.City, "trip:" + lot.CityIndex), office = _kit.Go("Hire people there", "Open your office there", "office:" + quote.State);
            if (quote.HasAuction)
            {
                if (lot.CanBid) return;
                CardItem card = page.Add("away", new CardItem { Kind = CardKind.Alert, Title = "You are not in " + StateOf(quote), Detail = "Only people who are there can bid. Go there, or have a deal maker in an office there who bids for you." });
                page.Footer.Add(trip);
                card.Actions.Add(office);
            }
            else if (quote.Leaseback.Length > 0 || lot.Called) return;
            else if (lot.VisitGets > Fix.Zero) page.Text("near", (lot.IsNear && lot.VisitGets == GameWorld.VisitDiscount ? "You are in " + StateOf(quote) + " and can sit down with the owner" : "Your deal maker in " + StateOf(quote) + " sits down with the owner") + ". The price is already " + Words.Percent(lot.VisitGets, "0.#") + " lower for it.", Tone.Accent);
            else
            {
                CardItem card = page.Add("away", new CardItem { Title = Words.Percent(GameWorld.VisitDiscount, "0") + " less if you come by", Detail = "Owners in " + StateOf(quote) + " take less from someone who sits down with them." });
                page.Footer.Add(trip);
                card.Actions.Add(office);
            }
        }

        // ---- An own lot ------------------------------------------------------------------------------------

        /// <summary>What people thought of the player when the page was opened.</summary>
        private GivingView? _seen;

        /// <param name="pasture">The land of a ranch from above, or null.</param>
        private void AddMine(Page page, LotView lot, MapScene? pasture)
        {
            LotQuote quote = lot.Quote;
            string number = Text(quote.Number);
            Money gain = quote.Value - lot.Paid;
            page.Add("worth", new HeroItem
            {
                Label = "It is worth about", Value = Words.Money(quote.Value), Change = gain == Money.Zero ? "" : Words.Money(Words.Size(gain)) + (gain < Money.Zero ? " less than you paid" : " more than you paid"), ChangeTone = Words.ToneOf(gain),
                Note = (Local(lot, quote.Value) is string local && local.Length > 0 ? local + "\n" : "") + "You paid " + Words.Money(lot.Paid) + " so far" + (quote.Owed > Money.Zero ? "\nYou owe " + Words.Money(quote.Owed) + " on it" : "") + (quote.Animals > Money.Zero ? "\nThe animals are worth " + Words.Money(quote.Animals) + " more" : ""),
            });
            AddNeeds(page, lot, number);
            foreach (WorksView works in lot.Jobs) AddWorks(page, works, quote.Number);

            _ranches.AddOwn(page, lot, pasture);
            bool leased = lot.TenantId.Length > 0 || lot.LeaseRent > Money.Zero;
            page.Heading("Last month");
            page.Add("month", new FiguresItem().Add("Rent", Words.Money(quote.LastRent)).Add("Upkeep, insurance and tax", Words.Money(quote.LastCosts), _kit.Term("property_tax"))
                .Add("Mortgage payment", lot.Payment == Money.Zero ? "None" : Words.Money(lot.Payment), _kit.Term("mortgage")).Add("Since you bought it", Words.Money(lot.AllRent - lot.AllCosts), null, Words.ToneOf(lot.AllRent - lot.AllCosts)));

            page.Heading("Decide");
            if (leased)
                page.Add("tenant", new RowItem { Title = "Leased to a company", Detail = "Until " + lot.LeaseUntil.Words + ", " + Words.Money(lot.LeaseRent) + " a year. It pays all costs.", Tap = lot.TenantId.Length == 0 ? null : _kit.Go("Open", "Open the tenant", "company:" + lot.TenantId) });
            else if (quote.Building.Length > 0)
            {
                Row(page, "rentout", number, "Rent it out", lot.UsedBy != 0 ? "You use it yourself" : lot.CanLet == 0 ? "You live here" : lot.Let + " of " + UnitsOf(lot, lot.CanLet) + " let" + (lot.Letting ? ", looking for more" : ""));
                Row(page, "uselot", number, "Use it yourself", quote.IsHome ? "You live here" : lot.UsedBy != 0 ? quote.Use : lot.Abroad != null ? "Only for your office there" : lot.CanLive ? "Live here" : lot.CanStore ? "For your business or your goods" : "For your business");
                if (lot.Repairing) page.Row("repair", "Repairs", "Done on " + lot.RepairedOn.Words);
                else if (lot.RepairCost > Money.Zero)
                    page.Add("repair", new RowItem { Title = "Repair it", Detail = "Now at " + Words.Percent(quote.Condition, "0") + ". Takes 45 days and brings more rent and a better price.", Value = Words.Money(lot.RepairCost), Tap = _kit.Risky("repair_lot", "Repair", "Repair it for " + Words.Money(lot.RepairCost), new RepairLot(quote.Number)) });
            }
            if (quote.Building.Length > 0 && !leased && !lot.Jobs.Exists(job => job.Work == JobWork.New) && lot.Upgrades.Exists(item => !item.Blocked))
                Row(page, "upgrade", number, lot.Works == null ? "Upgrade it" : "Upgrade more", lot.Works != null ? "Several things can be done at the same time" : "Make it nicer" + (lot.Upgrades.Exists(item => item.Work == JobWork.Floors) ? ", taller" : "") + (lot.Upgrades.Exists(item => item.Name.Length > 0) ? " or add on to it" : ""));
            AddSignRow(page, quote);
            if (lot.Paint is PaintView paint && !lot.Jobs.Exists(job => job.Work == JobWork.New && job.State >= JobState.Permit))
            {
                if (paint.IsPainting) page.Row("paint", "New paint", "Done on " + paint.DoneOn.Words);
                else Row(page, "paint", number, "Paint it", "Choose colors for the walls, the roof and the front door");
            }
            Row(page, "mortgage", number, "Mortgage", lot.Loan == 0 ? "None. Borrow on it" : Words.Money(quote.Owed) + " at " + Words.Percent(lot.Rate) + ", change it");
            if (lot.Works == null) Row(page, "build", number, quote.Building.Length == 0 ? "Build something" : "Tear down and build new", Words.Count(lot.Plans.Count, "kind") + " of building may stand here");
            Row(page, "selllot", number, "Sell it", quote.ForSale ? "For sale at " + Words.Money(quote.Asking) : "About " + Words.Money(quote.Value));
        }

        private void AddNeeds(Page page, LotView lot, string number)
        {
            LotQuote quote = lot.Quote;
            if (quote.Offer > Money.Zero)
            {
                var card = page.Add("offer", new CardItem { Kind = CardKind.Alert, Title = (lot.OfferFrom.Length > 0 ? lot.OfferFrom : "Somebody") + " offers " + Words.Money(quote.Offer), Detail = "The offer stands until " + lot.OfferUntil.Words + ". You ask " + Words.Money(quote.Asking) + "." });
                card.Actions.Add(_kit.Risky("sell_lot", "Take it", "Sell for " + Words.Money(quote.Offer), new CloseSale(quote.Number, QuickSale.TakeOffer), ButtonStyle.Main));
                card.Actions.Add(_kit.Sheet("Change the price", "Change the price you ask", "selllot:" + number));
            }
            if (lot.DaysLate > 0)
            {
                var card = page.Add("late", new CardItem { Kind = CardKind.Alert, Title = "The mortgage is " + Words.Count(lot.DaysLate, "day") + " late", Detail = quote.HasAuction ? "The bank sells it on " + quote.AuctionDay.Words + " unless you pay what is overdue." : "After " + GameWorld.DaysUntilForeclosure + " days the bank sells it at auction." });
                card.Actions.Add(_kit.Go("Pay it", "Open savings and debts", "debts", ButtonStyle.Main));
            }
            else if (quote.HasAuction) page.Add("auction", new CardItem { Kind = CardKind.Step, Title = "It goes to auction on " + quote.AuctionDay.Words, Detail = "The bidding starts at " + Words.Money(quote.AuctionStart) + "." });
        }

        private void Row(Page page, string screen, string number, string title, string detail) =>
            page.Add(screen, new RowItem { Title = title, Detail = detail, Tap = _kit.Sheet("Open", title, screen + ":" + number) });

        private void AddWorks(Page page, WorksView works, int lot)
        {
            string id = " " + Text(works.Number);
            page.Heading(works.Name);
            if (works.State == JobState.Bidding)
            {
                if (works.Resumed) page.Add("works-broke" + id, new CardItem { Kind = CardKind.Alert, Title = "The first builder went bankrupt", Detail = works.Work != JobWork.New && works.Work != JobWork.Renovation ? "Choose somebody to finish the rest, or what was begun is taken down." : "What it did stays yours. Choose somebody to finish the rest, or half of it is lost.", Meter = (double)works.Done.ToDecimal() }).Actions.Add(_kit.Term("bankrupt_builder"));
                page.Text("works-wait" + id, "Builders name their prices until " + works.Next.Words + ". Expect about " + Words.Money(works.UsualPrice) + ".", Tone.Normal);
                page.Actions("works-stop" + id, _kit.Act("Call it off", "Call off the " + works.Name, new ChooseBuilder(lot, -1, works.Number), ButtonStyle.Quiet));
                return;
            }
            if (works.State == JobState.Choosing)
            {
                page.Text("works-choose" + id, "Choose a builder by " + works.Next.Words + ". " + (works.Work == JobWork.Floors ? "A better name is more often on time. The city's fee for building higher is due when you choose." : works.Work == JobWork.Addition ? "A better name is more often on time. If the city wants a fee, it is due when you choose." : "A better name does better work and is more often on time."), Tone.Normal);
                if (_seen != null && !works.Resumed) GivingScreens.AddWord(page, _seen, TrustGroup.Builders);
                foreach (BidView bid in works.Bids)
                {
                    page.Add("bid" + id + "-" + bid.Index, new RowItem
                    {
                        Title = bid.Name + (bid.Mine ? " (yours)" : ""), Detail = Words.Count(bid.Days, "day") + " \u00B7 Quality and name " + Words.Percent(bid.Standing, "0") + " of usual", Value = Words.Money(bid.Price),
                        Tap = _kit.Risky("choose_builder", "Choose", "Give the job to " + bid.Name + " for " + Words.Money(bid.Price), new ChooseBuilder(lot, bid.Index, works.Number)),
                    });
                }
                page.Actions("works-stop" + id, _kit.Act("Call it off", "Call off the " + works.Name, new ChooseBuilder(lot, -1, works.Number), ButtonStyle.Quiet));
                return;
            }
            CardItem card = AddProgress(page, "works" + id, works, works.Builder + (works.Work == JobWork.Renovation ? " renovates it" : works.Work == JobWork.New ? " builds it" : " does the work"));
            if (works.Faster.Count > 0 && !works.Unpaid) card.Actions.Add(_kit.Sheet("Go faster", "Pay for faster work on the " + works.Name, "rushjob:" + Text(lot) + "-" + Text(works.Number)));
        }

        private static CardItem AddProgress(Page page, string key, WorksView works, string title)
        {
            string stage = works.State == JobState.Permit ? (works.Work == JobWork.Renovation || works.Work == JobWork.Fitting ? "The crew comes around " : "Waiting for the city's permit until about ") + works.Next.Words : works.Unpaid ? "The work stands still, because a stage is not paid" : "Now: " + works.Stage.ToLowerInvariant();
            return page.Add(key, new CardItem
            {
                Kind = works.Unpaid ? CardKind.Alert : CardKind.Step, Title = title, Detail = stage + "." + (works.Pace == JobPace.Usual ? "" : works.Pace == JobPace.Overtime ? " The crews work overtime." : " Crews work day and night.") + "\n" + Words.Money(works.Paid) + " of " + Words.Money(works.Price) + " paid. Due " + works.Due.Words + ".", Meter = (double)works.Done.ToDecimal(),
            });
        }

        private static readonly string[] PaceNames = { "Usual hours", "Overtime", "Day and night" };
        private static readonly string[] PaceTimes = { "", "One and a half times", "Three times" };
        private static readonly string[] PaceMeans = { "", "Evenings and weekends too", "Several crews take turns" };

        /// <summary>Paying a builder more to be done sooner.</summary>
        public async Task AddRushAsync(Page page, string about)
        {
            string[] parts = about.Split('-');
            LotView? lot = await FindAsync(page, parts[0], true);
            if (lot == null) return;
            page.Title = "Go faster";
            WorksView? works = lot.Jobs.Find(job => job.Number == (parts.Length > 1 ? Number(parts[1]) : -1));
            if (works == null || works.State < JobState.Permit)
            {
                page.Text("none", "This work is done, or nobody has begun it yet.");
                return;
            }
            page.Subtitle = works.Name;
            page.Add("now", new FiguresItem().Add("Now", PaceNames[(int)works.Pace]).Add("Due", works.Due.Words).Add("Still to pay", Words.Money(works.Price - works.Paid)));
            if (works.Faster.Count == 0)
            {
                page.Text("most", "Nobody can build faster than this.");
                return;
            }
            bool own = works.Faster.TrueForAll(item => item.Extra == Money.Zero);
            page.Text("how", own ? "Your own company does this job and asks for nothing extra. It only gets faster if it has crews without other work." :
                works.Unpaid ? "The builder wants to be paid for the last stage first." : "The extra money is paid with the stages that are left. The sooner you decide, the more time you save. You cannot go back to the usual hours.", Tone.Normal);
            foreach (RushView item in works.Faster)
            {
                string name = PaceNames[(int)item.Pace], extra = own ? "nothing extra" : Words.Money(item.Extra) + " more";
                page.Add("pace " + (int)item.Pace, new RowItem
                {
                    Title = name, Detail = PaceMeans[(int)item.Pace] + ". " + PaceTimes[(int)item.Pace] + " as fast\nDone around " + item.Due.Words, Value = own ? "Free" : "+" + Words.Money(item.Extra),
                    Tap = works.Unpaid ? null : _kit.Risky("rush_job", "Choose", name + " for " + extra, new RushJob(lot.Quote.Number, works.Number, item.Pace)),
                });
            }
        }

        // ---- Buying ----------------------------------------------------------------------------------------

        private void AddAmount(Page page, string key, string label, string value, Action<string> typed) =>
            page.Add(key, new FieldItem { Label = label, Value = value, Hint = "0", Numeric = true, MostLetters = 16, Typed = typed, Refreshes = true });

        private static void AddChips(Page page, string key, string now, Action<string> set, params (string Label, Money Amount)[] choices)
        {
            var chips = page.Add(key, new ChipsItem());
            foreach ((string label, Money amount) in choices)
            {
                string typed = Words.Typed(amount);
                PageButton chip = PageButton.Do(label, "Choose " + label, () => { set(typed); return ""; });
                chip.Selected = now == typed;
                chips.Choices.Add(chip);
            }
        }

        private static Money Whole(Money amount) => Money.FromCents(amount.Cents / 100 * 100);
        private static bool TryNone(string text, out Money amount) => Words.TryMoney(text, out amount) || text.Trim().Trim('0', '.').Length == 0;

        private void AddYears(Page page, IReadOnlyList<MortgageView> loans)
        {
            var chips = page.Add("years", new ChipsItem());
            foreach (MortgageView loan in loans)
            {
                int years = loan.Years;
                PageButton chip = PageButton.Do(years + " years", "Pay it back over " + years + " years", () => { _years = years; return ""; });
                chip.Selected = _years == years;
                chips.Choices.Add(chip);
            }
        }

        public async Task AddBuyAsync(Page page, string about)
        {
            LotView? found = await FindAsync(page, about, false);
            if (found == null) return;
            LotView lot = found;
            LotQuote quote = lot.Quote;
            page.Title = quote.Mine ? quote.Address : "Make an offer";
            if (quote.Mine)
            {
                page.Text("mine", "It is yours now.", Tone.Normal);
                page.Actions("open", _kit.Go("Manage it", "Manage " + quote.Address, "lot:" + about, ButtonStyle.Main));
                return;
            }
            page.Subtitle = quote.Address + ", " + quote.City;
            if (IsNew("buylot:" + about))
            {
                _amount = Words.Typed(lot.PriceNow);
                _borrow = "0";
                _live = false;
            }
            page.Add("price", new FiguresItem().Add(lot.IsTalking ? "The owner asks" : "The owner would take", Words.Money(lot.PriceNow)).Add("Worth about", Words.Money(quote.Value)));
            AddAmount(page, "amount", "Your offer in dollars", _amount, text => _amount = text);
            if (lot.IsTalking && quote.Leaseback.Length == 0 && !lot.Called)
                AddChips(page, "amounts", _amount, text => _amount = text, ("Asking price", lot.PriceNow), ("3% less", Whole(lot.PriceNow * Fix.Ratio(97, 100))), ("6% less", Whole(lot.PriceNow * Fix.Ratio(94, 100))), ("10% less", Whole(lot.PriceNow * Fix.Ratio(90, 100))));
            else if (lot.Called) page.Text("fixed", "The owner called you first and named a fair price, so there is nothing to bargain about.");
            else page.Text("fixed", quote.Leaseback.Length > 0 ? "The company does not bargain." : "The owner named this price and will not talk about less for a while.");
            if (quote.Leaseback.Length == 0 && !lot.Called && lot.IsTalking)
            {
                GivingScreens.AddWord(page, await _kit.Game.GetGivingAsync(), TrustGroup.Sellers);
                if (Words.TryMoney(_amount, out Money low) && low < lot.PriceNow * GameWorld.FairOffer) page.Text("insult", "An offer this low insults the owner, and other owners hear about it.", Tone.Warning);
            }
            if (lot.CanLive && lot.Abroad == null)
                page.Add("live", new ToggleItem { Title = "Live there", Detail = "You move in. Banks lend more and charge less for a home of your own.", On = _live, Tap = PageButton.Do("Live there", _live ? "Rent it out instead" : "Live there yourself", () => { _live = !_live; return ""; }) });

            bool good = Words.TryMoney(_amount, out Money offer);
            bool goodLoan = TryNone(_borrow, out Money borrow);
            IReadOnlyList<MortgageView> loans = await _kit.Game.GetMortgagesAsync(quote.Number, good ? offer : lot.PriceNow, borrow, _live);
            MortgageView loan = Pick(loans);
            page.Heading("Mortgage", _kit.Term("mortgage"));
            if (loan.Refusal.Length > 0) page.Text("refused", loan.Refusal, Tone.Normal);
            else
            {
                Money most = Money.Min(loan.Most, good ? offer : loan.Most);
                AddAmount(page, "borrow", "Borrow, up to " + Words.Money(most), _borrow, text => _borrow = text);
                AddChips(page, "borrows", _borrow, text => _borrow = text, ("Nothing", Money.Zero), ("Half", Whole(most * Fix.Ratio(1, 2))), ("The most", most));
                AddYears(page, loans);
                if (borrow > most) page.Text("too-much", "The bank lends up to " + Words.Money(most) + " on this lot.", Tone.Warning);
            }
            Money now = offer - borrow + offer * lot.BuyingFee + borrow * lot.LoanFee + (_live ? lot.MoveCost : Money.Zero);
            var sums = page.Add("sums", new FiguresItem().Add("You pay now", good && goodLoan ? Words.Money(now) : "\u2013").Add("In your bank account", Words.Money(lot.Cash)));
            if (borrow > Money.Zero) sums.Add("Interest", Words.Percent(loan.Rate, "0.00") + " a year", _kit.Term("interest_rate")).Add("Payment", Words.Money(loan.Payment) + " a month");
            if (lot.Abroad != null) page.Text("loan-abroad", "Banks lend less on a building in another country and want more interest. You owe them dollars, whatever happens to the money there.");
            page.Text("fees", "Lawyers, agents and the land office cost " + Words.Percent(lot.BuyingFee, "0.#") + " of the price. A mortgage costs " + Words.Percent(lot.LoanFee, "0.#") + " to take out." + (_live ? " Moving costs " + Words.Money(lot.MoveCost) + (lot.IsOtherCity ? ", and your home city becomes " + quote.City : "") + "." : ""));
            if (good && now > lot.Cash) page.Text("cash", "You need " + Words.Money(now - lot.Cash) + " more in your bank account.", Tone.Warning);
            page.Footer.Add(new PageButton(good ? "Offer " + Words.Money(offer) : "Make the offer", "Make the offer for " + quote.Address, async () =>
            {
                if (!Words.TryMoney(_amount, out Money pay) || !TryNone(_borrow, out Money part)) return Words.BadMoney;
                return await _kit.AskAsync("buy_lot", async () =>
                {
                    CommandResult result = await _kit.SubmitAsync(new BuyLot(quote.Number, pay, part, _years, _live));
                    if ((await _kit.Game.GetLotAsync(quote.Number))!.Quote.Mine) _kit.Nav.Go("lot:" + about);
                    else _about = result.Accepted ? "" : _about; // A new price from the owner starts the sheet again.
                    return result.Message;
                });
            }, ButtonStyle.Main));
        }

        private MortgageView Pick(IReadOnlyList<MortgageView> loans)
        {
            foreach (MortgageView loan in loans)
            {
                if (loan.Years == _years) return loan;
            }
            _years = loans[loans.Count - 1].Years;
            return loans[loans.Count - 1];
        }

        /// <summary>Who else goes there because the player does.</summary>
        private static void AddBidders(Page page, LotView lot)
        {
            if (lot.Bidders.Count > 0) page.Add("bidders", new CardItem { Kind = CardKind.Step, Title = string.Join(" and ", lot.Bidders) + (lot.Bidders.Count == 1 ? " is" : " are") + " bidding too", Detail = "They saw your bid. You can raise it until " + lot.Quote.AuctionDay.Words + "." });
        }

        public async Task AddBidAsync(Page page, string about)
        {
            LotView? lot = await FindAsync(page, about, false);
            if (lot == null) return;
            page.Title = "Bid at the auction";
            page.Subtitle = lot.Quote.Address + ", " + lot.Quote.City;
            if (!lot.Quote.HasAuction)
            {
                page.Text("none", "This auction is over.");
                return;
            }
            if (!lot.CanBid) AddPresence(page, lot);
            AddBidders(page, lot);
            Money start = lot.Quote.AuctionStart;
            if (IsNew("bidlot:" + about)) _amount = Words.Typed(lot.MyBid > Money.Zero ? lot.MyBid : start);
            page.Add("figures", new FiguresItem().Add("Starts at", Words.Money(start)).Add("Worth about", Words.Money(lot.Quote.Value)).Add("Auction", lot.Quote.AuctionDay.Words).Add("In your bank account", Words.Money(lot.Cash)));
            AddAmount(page, "amount", "The most you would pay", _amount, text => _amount = text);
            AddChips(page, "amounts", _amount, text => _amount = text, ("The start", start), ("80% of value", Whole(lot.Quote.Value * Fix.Ratio(80, 100))), ("90% of value", Whole(lot.Quote.Value * Fix.Ratio(90, 100))), ("Full value", Whole(lot.Quote.Value)));
            page.Text("how", "If you win, you pay a little more than the second highest bidder, plus " + Words.Percent(lot.BuyingFee, "0.#") + " in fees. The whole amount must be in your bank account on that day. You can take out a mortgage afterwards.");
            if (lot.MyBid > Money.Zero) page.Footer.Add(_kit.Act("Take it back", "Take back your bid", new BidAtAuction(lot.Quote.Number, Money.Zero)));
            if (lot.CanBid) page.Footer.Add(new PageButton("Place the bid", "Place the bid for " + lot.Quote.Address, async () =>
                Words.TryMoney(_amount, out Money most) ? (await _kit.SubmitAsync(new BidAtAuction(lot.Quote.Number, most))).Message : Words.BadMoney, ButtonStyle.Main));
        }

        // ---- Owning ----------------------------------------------------------------------------------------

        public async Task AddMortgageAsync(Page page, string about)
        {
            LotView? lot = await FindAsync(page, about, true);
            if (lot == null) return;
            page.Title = "Mortgage";
            page.Subtitle = lot.Quote.Address;
            if (IsNew("mortgage:" + about)) _borrow = "";
            bool good = TryNone(_borrow, out Money borrow);
            IReadOnlyList<MortgageView> loans = await _kit.Game.GetMortgagesAsync(lot.Quote.Number, lot.Quote.Value, borrow, lot.Quote.IsHome);
            MortgageView loan = Pick(loans);
            if (lot.Loan != 0)
            {
                page.Add("now", new FiguresItem().Add("Still owed", Words.Money(lot.Quote.Owed)).Add("Interest", Words.Percent(lot.Rate, "0.00") + " a year", _kit.Term("interest_rate")).Add("Payment", Words.Money(lot.Payment) + " a month").Add("Worth", Words.Money(lot.Quote.Value)));
                page.Actions("pay", _kit.Go("Pay it back faster", "Open savings and debts", "debts", ButtonStyle.Quiet));
                page.Heading("Replace it with a new one", _kit.Term("mortgage"));
            }
            else page.Text("about", "Borrow against what the lot is worth. If you stop paying, the bank sells it.", Tone.Normal);
            if (lot.Loan == 0) page.Add("reserve", new RowItem { Title = "Ask the Central Bank", Detail = "A last resort when banks lend too little", Tap = _kit.Sheet("Ask", "Ask the Central Bank for a loan on this lot", "askreserve:lot:" + lot.Quote.Number) });
            if (loan.Refusal.Length > 0)
            {
                page.Text("refused", loan.Refusal, Tone.Normal);
                return;
            }
            AddAmount(page, "borrow", "Borrow, up to " + Words.Money(loan.Most), _borrow, text => _borrow = text);
            AddChips(page, "borrows", _borrow, text => _borrow = text, ("Half", Whole(loan.Most * Fix.Ratio(1, 2))), ("The most", loan.Most));
            AddYears(page, loans);
            if (borrow > Money.Zero)
            {
                page.Add("sums", new FiguresItem().Add("Interest", Words.Percent(loan.Rate, "0.00") + " a year").Add("Payment", Words.Money(loan.Payment) + " a month").Add("Fee", Words.Money(loan.Fee)).Add("You get", Words.Money(borrow - loan.Fee - lot.Quote.Owed)));
                if (borrow > loan.Most) page.Text("too-much", "The bank lends up to " + Words.Money(loan.Most) + " on this lot.", Tone.Warning);
            }
            page.Footer.Add(new PageButton("Take the mortgage", "Take a mortgage on " + lot.Quote.Address, async () =>
                Words.TryMoney(_borrow, out Money amount) ? await _kit.AskAsync("mortgage", async () => (await _kit.SubmitAsync(new TakeMortgage(lot.Quote.Number, amount, _years))).Message) : Words.BadMoney, ButtonStyle.Main));
        }

        private static readonly (Care Care, string Name, string Means)[] Cares =
        {
            (Care.Full, "Full care", "The building keeps its condition."),
            (Care.Basic, "Only what is needed", "Costs about half. It wears out slowly."),
            (Care.None, "Nothing", "Costs almost nothing. It wears out fast and brings less rent."),
        };

        public async Task AddRentOutAsync(Page page, string about)
        {
            LotView? lot = await FindAsync(page, about, true);
            if (lot == null) return;
            page.Title = "Rent it out";
            page.Subtitle = lot.Quote.Address;
            if (lot.Quote.Building.Length == 0 || lot.LeaseRent > Money.Zero)
            {
                page.Text("none", lot.LeaseRent > Money.Zero ? "A company leases all of it until " + lot.LeaseUntil.Words + "." : "There is no building to rent out.");
                return;
            }
            if (IsNew("rentout:" + about))
            {
                _rent = lot.RentLevel;
                _care = lot.Care;
                _managed = lot.Managed;
                _letting = lot.Letting || lot.Let == 0;
            }
            page.Add("letting", new ToggleItem { Title = "Look for tenants", Detail = _letting ? (lot.GetsTaller ? "Empty units are offered once the new floors are done." : "Empty units are offered.") : "Nobody new moves in. Tenants who are there may stay.", On = _letting, Tap = PageButton.Do("Look for tenants", _letting ? "Stop looking for tenants" : "Look for tenants", () => { _letting = !_letting; return ""; }) });
            Fix usual = lot.Empty, dear = FixMath.Exp((_rent - Fix.One) * Fix.FromInt(10)), empty = Fix.Clamp(usual * dear, Fix.Ratio(1, 100), Fix.Ratio(95, 100));
            FirmScreens.Step(page, "rent", "Rent", "Against similar space nearby. Lower fills up sooner, higher earns more from each.", _rent, 50, 150, value => _rent = value);
            page.Add("figures", new FiguresItem().Add("A full month's rent", Words.Money(lot.FullRent * _rent)).Add("Expect empty", Words.Percent(empty), _kit.Term("vacancy")).Add("Let now", lot.Let + " of " + lot.CanLet).Add("Rent now", Words.Money(lot.RentNow) + " a month"));
            if (lot.GetsTaller && lot.Let > 0) page.Text("taller", "Your tenants pay a quarter less while builders put floors on top.");
            page.Add("managed", new ToggleItem { Title = "An agent does the work", Detail = lot.ByOffice ? "Your own property managers do it, so no agent takes a part of the rent." : "Costs 8% of the rent. Without one, tenants take about half an hour of your week for each unit.", On = _managed, Tap = PageButton.Do("An agent does the work", _managed ? "Do the work yourself" : "Let an agent do the work", () => { _managed = !_managed; return ""; }) });
            page.Heading("Upkeep", _kit.Term("condition"));
            foreach ((Care care, string name, string means) in Cares)
            {
                Care target = care;
                page.Add("care " + (int)care, new RowItem { Title = name, Detail = means, Chosen = _care == care, Tap = PageButton.Do("Choose", "Choose " + name, () => { _care = target; return ""; }) });
            }
            page.Footer.Add(new PageButton("Save", "Save how it is rented out", async () => (await _kit.SubmitAsync(new SetLetting(lot.Quote.Number, _letting, _rent, _care, _managed))).Message, ButtonStyle.Main));
        }

        public async Task AddUseAsync(Page page, string about)
        {
            LotView? lot = await FindAsync(page, about, true);
            if (lot == null) return;
            int number = lot.Quote.Number;
            page.Title = "Use it yourself";
            page.Subtitle = lot.Quote.Address;
            if (lot.Quote.Building.Length == 0)
            {
                page.Text("none", "There is no building here yet.");
                return;
            }
            if (lot.Abroad != null) page.Text("abroad", "You live at home, so a building in another country can be let, hold your office there or be used by a business of yours in the same country.", Tone.Normal);
            else if (lot.CanLive)
            {
                if (lot.Quote.IsHome) page.Text("home", "You live here. To move out, pick another home on the Property tab.", Tone.Normal);
                else page.Add("live", new RowItem { Icon = "property", Title = "Live here", Detail = lot.Units == 1 ? "It must be empty" : "One home must be empty", Value = Words.Money(lot.MoveCost), Tap = _kit.Act("Move in", "Move in for " + Words.Money(lot.MoveCost), new MoveInto(number)) });
            }
            if (lot.HasOffice) page.Text("office", "Your office is in this building.", Tone.Normal);
            else if (lot.CanHoldOffice) page.Add("office", new RowItem { Icon = "companies", Title = "Your office", Detail = "Hire people who bid, bargain and look after buildings there", Tap = _kit.Go("Open", "Open your office there", "office:" + lot.Quote.State) });
            if (lot.CanStore)
                page.Add("store", new RowItem { Icon = "goods", Title = "Store your goods here", Detail = "Room for " + Words.Count((long)lot.Area * Estate.KilogramsPerFoot / 1_000, "ton") + " without a storage fee", Chosen = lot.UsedBy < 0, Tap = _kit.Act("Use", "Store your goods here", new UseLot(number, Estate.ForStorage)) });
            foreach ((int firm, string name) in lot.Users)
                page.Add("firm " + firm, new RowItem { Icon = "companies", Title = name, Detail = "It moves in and pays its rent to you", Chosen = lot.UsedBy == firm, Tap = _kit.Act("Use", "Move " + name + " in", new UseLot(number, firm)) });
            if (lot.Abroad == null && !lot.CanLive && !lot.CanStore && lot.Users.Count == 0 && !lot.HasOffice && !lot.CanHoldOffice) page.Text("nobody", "None of your businesses in this region can work in this kind of building.", Tone.Normal);
            if (lot.UsedBy != 0) page.Actions("clear", _kit.Act("Clear it out", "Clear the building out", new UseLot(number, 0)));
            if (lot.Let > 0 && lot.UsedBy == 0) page.Text("tenants", "There are tenants now. Stop looking for new ones and wait until they leave.", Tone.Warning);
        }

        public async Task AddSellAsync(Page page, string about)
        {
            LotView? lot = await FindAsync(page, about, true);
            if (lot == null) return;
            int number = lot.Quote.Number;
            page.Title = "Sell it";
            page.Subtitle = lot.Quote.Address;
            if (IsNew("selllot:" + about)) _amount = Words.Typed(Whole(lot.Quote.ForSale ? lot.Quote.Asking : lot.Quote.Value));
            page.Add("figures", new FiguresItem().Add("Worth about", Words.Money(lot.Quote.Value)).Add("Still owed", Words.Money(lot.Quote.Owed)));
            AddAmount(page, "amount", "The price you ask", _amount, text => _amount = text);
            AddChips(page, "amounts", _amount, text => _amount = text, ("5% below", Whole(lot.Quote.Value * Fix.Ratio(95, 100))), ("Its value", Whole(lot.Quote.Value)), ("5% above", Whole(lot.Quote.Value * Fix.Ratio(105, 100))));
            bool good = Words.TryMoney(_amount, out Money asking);
            if (good) page.Text("after", "At that price you would keep about " + Words.Money(asking - asking * lot.SellingFee - lot.Quote.Owed) + " after the " + Words.Percent(lot.SellingFee, "0.#") + " for agents" + (lot.Quote.Owed > Money.Zero ? " and the mortgage" : "") + (lot.Abroad == null || lot.Abroad.GainTax == Fix.Zero ? ", before tax on a gain." : ". " + lot.Abroad.Name + " also takes " + Words.Percent(lot.Abroad.GainTax, "0.#") + " of what you gained, and that counts against your tax at home.") + " Buyers look every week, and some will offer less.");
            page.Actions("list", new PageButton(lot.Quote.ForSale ? "Change the price" : "Put it up for sale", "Ask this price", async () => Words.TryMoney(_amount, out Money ask) ? (await _kit.SubmitAsync(new SellLot(number, ask))).Message : Words.BadMoney, ButtonStyle.Main));
            if (lot.Quote.ForSale) page.Actions("unlist", _kit.Act("Take it off the market", "Take it off the market", new SellLot(number, Money.Zero)));
            page.Heading("Faster ways");
            page.Add("quick", new RowItem { Title = "Sell at once", Detail = "To a dealer who pays 85% of its value", Value = Words.Money(lot.QuickPrice), Tap = _kit.Risky("sell_lot", "Sell", "Sell at once for " + Words.Money(lot.QuickPrice), new CloseSale(number, QuickSale.Now)) });
            page.Add("auction", new RowItem { Title = "Auction in a month", Detail = "The highest bidder gets it. It is not sold for less than 80% of its value.", Tap = _kit.Act("Auction", "Put it up for auction", new CloseSale(number, QuickSale.Auction)) });
        }

        // ---- Building --------------------------------------------------------------------------------------

        public async Task AddBuildAsync(Page page, string about)
        {
            LotView? lot = await FindAsync(page, about, true);
            if (lot == null) return;
            page.Title = "Build something";
            page.Subtitle = lot.Quote.Address;
            if (lot.Works != null)
            {
                page.Text("busy", "Builders already have work on this lot. Wait until it is done.");
                return;
            }
            page.Text("how", "Builders name their prices within a week. After you choose one, the city looks at the plans, and then you pay after each stage." + (lot.TearDown > Money.Zero ? " Tearing down what is there costs " + Words.Money(lot.TearDown) + "." : ""), Tone.Normal);
            foreach (PlanView plan in lot.Plans)
            {
                Money gain = plan.Worth - plan.Cost - lot.TearDown - lot.Quote.Value;
                page.Add("plan " + plan.Id, new RowItem
                {
                    Title = plan.Name, Detail = Words.Number(plan.Area) + " sq ft, " + UnitsOf(lot, plan) + "\nAbout " + Words.Money(plan.Cost) + " and " + Words.Count((plan.Days + 29) / 30, "month") + "\nRent up to " + Words.Money(plan.Rent) + " a month",
                    Value = Words.Money(plan.Worth), Note = Words.Money(Words.Size(gain)) + (gain < Money.Zero ? " less than all costs" : " more than all costs"), NoteTone = Words.ToneOf(gain),
                    Tap = plan.Styles.Count > 0 ? _kit.Sheet("Choose a style", "Choose a style for the " + plan.Name, "style:" + Text(lot.Quote.Number) + "-" + Text(plan.Building))
                        : _kit.Risky("order_building", "Ask builders", "Ask builders for prices: " + plan.Name, new OrderBuilding(lot.Quote.Number, plan.Building)),
                });
            }
            if (lot.Plans.Count == 0) page.Text("none", "The city allows nothing new on this lot.");
            page.Text("means", "The figure on the right is what the finished lot would be worth at today's prices. All costs count the building, what the lot is worth now and any tearing down.");
        }

        /// <summary>The ways a villa, mansion or estate can look, before builders are asked.</summary>
        /// <param name="about">The number of the lot and of the building, such as "812-17".</param>
        public async Task AddStyleAsync(Page page, string about)
        {
            string[] parts = about.Split('-');
            LotView? lot = await FindAsync(page, parts[0], true);
            if (lot == null) return;
            page.Title = "Choose a style";
            page.Subtitle = lot.Quote.Address;
            PlanView? plan = lot.Works != null || parts.Length < 2 ? null : lot.Plans.Find(item => item.Building == Number(parts[1]));
            if (plan == null)
            {
                page.Text("none", "Nothing new can be built here now.");
                return;
            }
            page.Text("how", "Every style has " + Words.Number(plan.Area) + " sq ft, the same comfort, and costs about " + Words.Money(plan.Cost) + ". Later you can paint the walls, the roof and the front door in other colors.", Tone.Normal);
            void Add(int number, string id, string name, string means)
            {
                string kind = plan.Id + (id.Length > 0 ? "_" + id : "");
                page.Add("style " + number, new ListingItem
                {
                    Photo = "city/" + CitySprites.Pick(kind, lot.Quote.Number / 3), Price = name, Facts = means, Place = "Finished in about " + Words.Count((plan.Days + 29) / 30, "month"),
                    Tap = _kit.Risky("order_building", "Ask builders", "Ask builders for prices: " + name, new OrderBuilding(lot.Quote.Number, plan.Building, number)),
                });
            }
            Add(0, "", "Classic " + plan.Name.ToLowerInvariant(), "The usual look around here");
            for (int i = 0; i < plan.Styles.Count; i++) Add(i + 1, plan.Styles[i].Id, plan.Styles[i].Name, plan.Styles[i].About);
        }

        private HomePaint _paint;

        public async Task AddPaintAsync(Page page, string about)
        {
            LotView? lot = await FindAsync(page, about, true);
            if (lot == null) return;
            page.Title = "Paint it";
            page.Subtitle = lot.Quote.Address;
            if (!(lot.Paint is PaintView paint))
            {
                page.Text("none", "Painters only work on houses.");
                return;
            }
            string picture = PictureOf(lot.Quote);
            if (paint.IsPainting)
            {
                page.Text("busy", "Painters are at work until " + paint.DoneOn.Words + ".", Tone.Normal);
                return;
            }
            if (IsNew("paint:" + about)) _paint = paint.Now;
            string ColorOf(List<PaintColor> colors, int number) => number == 0 ? "" : colors[number - 1].Color;
            page.Add("picture", new PictureItem { Name = HomeColors.Paint(picture, ColorOf(paint.Walls, _paint.Walls), ColorOf(paint.Roofs, _paint.Roof), ColorOf(paint.Doors, _paint.Door)), Shows = "Your house in these colors" });
            void Add(string key, string title, int part, List<PaintColor> colors, int chosen, Func<int, HomePaint> choose)
            {
                string original = HomeColors.Original(picture, part);
                if (original.Length == 0) return;
                var item = new SwatchesItem { Title = title };
                void Choice(int number, string name, string color) => item.Choices.Add((new PageButton(name, title + ": " + name, () => { _paint = choose(number); return Task.FromResult(""); }) { Selected = number == chosen }, color));
                Choice(0, "Original", original);
                for (int i = 0; i < colors.Count; i++) Choice(i + 1, colors[i].Name, colors[i].Color);
                page.Add(key, item);
            }
            Add("walls", "Walls", 0, paint.Walls, _paint.Walls, number => new HomePaint(number, _paint.Roof, _paint.Door));
            Add("roof", "Roof", 1, paint.Roofs, _paint.Roof, number => new HomePaint(_paint.Walls, number, _paint.Door));
            Add("door", "Front door", 2, paint.Doors, _paint.Door, number => new HomePaint(_paint.Walls, _paint.Roof, number));

            Money cost = (_paint.Walls == paint.Now.Walls ? Money.Zero : paint.WallCost) + (_paint.Roof == paint.Now.Roof ? Money.Zero : paint.RoofCost) + (_paint.Door == paint.Now.Door ? Money.Zero : paint.DoorCost);
            if (_paint.Equals(paint.Now))
            {
                page.Text("means", "Pick a color to see it on your house. Paint does not change what the house is worth.");
                return;
            }
            page.Text("means", "Takes " + Words.Count(paint.Days, "day") + ". Paint does not change what the house is worth.");
            page.Actions("order", _kit.Act("Paint it for " + Words.Money(cost), "Have the house painted for " + Words.Money(cost), new PaintLot(lot.Quote.Number, _paint), ButtonStyle.Main));
        }

        private static string UnitsOf(LotView lot, PlanView plan) => plan.Units == 1 ? "for one tenant" : Words.Number(plan.Units) + (plan.Id == "hotel" ? " rooms" : " units");

        // ---- Upgrading ------------------------------------------------------------------------------------

        private static readonly string[] Finishes = { "Basic", "Standard", "Good", "High-end", "Finest" };
        private static readonly string[] FinishMeans =
        {
            "", "Sound floors and pipes", "Better light and entrances", "Stone and wood throughout", "The best there is",
        };

        public async Task AddUpgradeAsync(Page page, string about)
        {
            LotView? lot = await FindAsync(page, about, true);
            if (lot == null) return;
            page.Title = "Upgrade it";
            page.Subtitle = lot.Quote.Address;
            if (lot.WhyNoUpgrade.Length > 0)
            {
                page.Text("none", lot.WhyNoUpgrade, Tone.Normal);
                return;
            }
            page.Text("how", "Order as many of these as you like, they can be done at the same time. Builders name their prices within a week. The figure on the right is what the work adds to the value today. Good neighborhoods pay it back, and cheap ones often do not.", Tone.Normal);

            // People who own a house think of another story first. A landlord thinks of nicer flats.
            if (IsHouse(lot)) AddFloors(page, lot);
            else AddFinishes(page, lot);
            AddExtras(page, lot);
            if (IsHouse(lot)) AddFinishes(page, lot);
            else AddFloors(page, lot);
        }

        private static bool IsHouse(LotView lot) => lot.CanLive && lot.Units == 1;

        private void AddFinishes(Page page, LotView lot)
        {
            page.Heading("Make it nicer", _kit.Term("finish"));
            page.Row("finish-now", "Now", "Condition " + Words.Percent(lot.Quote.Condition, "0"), Finishes[lot.Finish]);
            foreach (UpgradeView plan in lot.Upgrades)
            {
                if (plan.Work == JobWork.Renovation) AddUpgrade(page, lot, plan, "finish " + plan.Goal, Finishes[plan.Goal], FinishMeans[plan.Goal] + "\n", "Renovate it to " + Finishes[plan.Goal].ToLowerInvariant(), true);
            }
            if (lot.IsLandWorthMore) page.Text("land-first", "The land here is worth more than the building, so buyers pay little for nicer rooms. Tenants do pay for them.", Tone.Normal);
            if (lot.Jobs.Exists(job => job.Work == JobWork.Renovation)) page.Text("renovating", "Wait until the renovation is done before you plan the next one.");
            page.Text("stay", lot.Finish + 1 == Finishes.Length ? "It cannot get nicer than this." : "Repairs are part of the work. Tenants stay, but nobody new moves in until it is done.");
        }

        private void AddExtras(Page page, LotView lot)
        {
            if (!lot.Upgrades.Exists(item => item.Name.Length > 0)) return;
            page.Heading("Add on to it", _kit.Term("add_ons"));
            foreach (UpgradeView plan in lot.Upgrades)
            {
                if (plan.Name.Length > 0) AddUpgrade(page, lot, plan, "extra " + plan.Goal, plan.Name, plan.About + "\n", plan.Name, true);
            }
            page.Text("extras-stay", (lot.Quote.IsHome ? "You can live there while they work, but it is loud" : "Tenants stay while they work") + ". Each can be added once." + (IsHouse(lot) ? " For more rooms the city wants a fee, which is part of the cost." : ""));
        }

        private void AddFloors(Page page, LotView lot)
        {
            bool house = IsHouse(lot);
            page.Heading(house ? "Add a story" : "Make it taller", _kit.Term("extra_floors"));
            if (!lot.Upgrades.Exists(item => item.Work == JobWork.Floors))
            {
                page.Text("no-floors", "The city allows no more floors here.");
                return;
            }
            if (lot.Jobs.Exists(job => job.Work == JobWork.Floors)) page.Text("growing", "Wait until the floors that are planned are done.");
            foreach (UpgradeView plan in lot.Upgrades)
            {
                if (plan.Work != JobWork.Floors) continue;
                string size = "Then " + (plan.Units > lot.Units ? Words.Number(plan.Units) + (lot.CanLive ? " homes, " : " units, ") : "") + Words.Number(plan.Area) + " sq ft\n", name = house && plan.Goal == 1 ? "Another story" : Words.Count(plan.Goal, "more floor");
                AddUpgrade(page, lot, plan, "floors " + plan.Goal, name, size, name, true);
            }
            page.Text("fee", (lot.Quote.IsHome ? "You can live there while they build, but it is loud. " : "") + (lot.Let > 0 ? "Tenants stay while they build, but pay a quarter less. Some may leave, and nobody new moves in until it is done. " : "") + "The cost counts what the city asks for the right to build higher, which you pay when you choose a builder.");
        }

        private void AddUpgrade(Page page, LotView lot, UpgradeView plan, string key, string title, string means, string says, bool can)
        {
            Money left = plan.Gain - plan.Cost;
            string brings = plan.Rent >= Money.FromUnits(1) ? "\n+" + Words.Short(plan.Rent) + " rent a month" : plan.Keep < Money.Zero ? "\nSaves " + Words.Short(-plan.Keep) + " a month" : "";
            if ((IsHouse(lot) || lot.Quote.IsHome) && plan.Comfort >= Fix.One) brings += "\n+" + Words.Whole(plan.Comfort) + " comfort";
            page.Add(key, new RowItem
            {
                Icon = plan.Planned ? "check" : "", Title = title, Detail = (plan.Planned ? "On its way\n" : means) + "About " + Words.Short(plan.Cost) + ", " + Words.Count((plan.Days + 29) / 30, "month") + brings, Value = "+" + Words.Money(plan.Gain),
                Note = Words.Money(Words.Size(left)) + (left < Money.Zero ? " less than it costs" : " more than it costs"), NoteTone = Words.ToneOf(left),
                Tap = can && !plan.Blocked ? _kit.Risky("upgrade_lot", "Ask builders", "Ask builders for prices: " + says, new UpgradeLot(lot.Quote.Number, plan.Work, plan.Goal)) : null,
            });
        }

        // ---- A building business ----------------------------------------------------------------------------

        public async Task AddJobsAsync(Page page, string about)
        {
            page.Title = "Building jobs";
            JobsView? jobs = await _kit.Game.GetBuildingJobsAsync(Number(about));
            if (jobs == null || !jobs.Builds)
            {
                page.Text("none", "This business does not build.");
                return;
            }
            int firm = Number(about);
            page.Heading("Being built", _kit.Term("job_stage"));
            foreach (WorksView job in jobs.Under) AddProgress(page, "job " + job.Number, job, job.Name);
            if (jobs.Under.Count == 0)
            {
                page.Text("no-jobs", "No jobs right now. Without one it only earns from small repairs.");
                if (jobs.Open.Count > 0 && jobs.Open.TrueForAll(job => !job.CanCarry))
                    page.Text("short", "It has too little money in its account for the jobs below. Wages and materials come long before the first payment, so pay in some of your own.", Tone.Warning);
            }

            page.Heading("Who names the prices");
            bool automatic = jobs.Margin >= Fix.Zero;
            page.Add("automatic", new ToggleItem
            {
                Title = "Bid by itself", Detail = automatic ? "It bids for every job it can carry." : "It only bids when you tell it to.", On = automatic,
                Tap = _kit.Act("Bid by itself", automatic ? "Name every price yourself" : "Let it bid by itself", new SetJobMargin(firm, automatic ? -Fix.One : Fix.Ratio(8, 100))),
            });
            if (automatic)
            {
                PageButton To(string label, int step) => _kit.Act(label, label + " profit on each job", new SetJobMargin(firm, Fix.Clamp(jobs.Margin + Fix.Ratio(step, 100), Fix.Zero, Fix.Ratio(60, 100))));
                page.Add("margin", new StepperItem { Holds = false, Title = "Profit on each job", Detail = "Added to its costs. Lower wins more jobs.", Value = Words.Percent(jobs.Margin, "0"), Less = To("Less", -1), More = To("More", 1) });
            }
            page.Heading("Clients looking for a builder");
            foreach (WorksView job in jobs.Open)
            {
                page.Add("open " + job.Number, new RowItem
                {
                    Icon = job.MyBid > Money.Zero ? "check" : "", Title = job.Name, Detail = Words.Number(job.Area) + " sq ft \u00B7 Bids until " + job.Next.Words + (job.MyBid > Money.Zero ? "\nYour price: " + Words.Money(job.MyBid) : ""), Value = Words.Money(job.UsualPrice), Note = "usual price", NoteTone = Tone.Quiet,
                    Tap = _kit.Sheet("Bid", "Bid for " + job.Name, "bidjob:" + firm + "-" + job.Number),
                });
            }
            if (jobs.Open.Count == 0) page.Text("no-open", "Nobody is looking right now. New jobs come every week.");
        }

        public async Task AddBidJobAsync(Page page, string about)
        {
            page.Title = "Name your price";
            string[] parts = about.Split('-');
            int firm = Number(parts[0]), number = parts.Length > 1 ? Number(parts[1]) : -1;
            WorksView? job = (await _kit.Game.GetBuildingJobsAsync(firm))?.Open.Find(item => item.Number == number);
            if (job == null)
            {
                page.Text("none", "Bids for this job are closed.");
                return;
            }
            page.Subtitle = job.Name;
            if (IsNew("bidjob:" + about)) _amount = Words.Typed(Whole(job.MyBid > Money.Zero ? job.MyBid : job.UsualPrice));
            page.Add("figures", new FiguresItem().Add("Usual price", Words.Money(job.UsualPrice)).Add("Size", Words.Number(job.Area) + " sq ft").Add("Usual time", Words.Count((job.UsualDays + 29) / 30, "month")).Add("Bids until", job.Next.Words));
            AddAmount(page, "amount", "Your price in dollars", _amount, text => _amount = text);
            AddChips(page, "amounts", _amount, text => _amount = text, ("10% below", Whole(job.UsualPrice * Fix.Ratio(90, 100))), ("5% below", Whole(job.UsualPrice * Fix.Ratio(95, 100))), ("Usual", Whole(job.UsualPrice)), ("5% above", Whole(job.UsualPrice * Fix.Ratio(105, 100))));
            if (!job.CanCarry) page.Text("carry", "Careful: wages and materials come before the first payment, and the business may run out of money.", Tone.Warning);
            page.Text("how", "The client looks at the price and at how good your name is. You are paid after each stage. Being late costs you a part of the price.");
            if (job.MyBid > Money.Zero) page.Footer.Add(_kit.Act("Take it back", "Take back your price", new BidForJob(firm, number, Money.Zero)));
            page.Footer.Add(new PageButton("Name this price", "Name this price for " + job.Name, async () => Words.TryMoney(_amount, out Money price) ? (await _kit.SubmitAsync(new BidForJob(firm, number, price))).Message : Words.BadMoney, ButtonStyle.Main));
        }
    }
}
