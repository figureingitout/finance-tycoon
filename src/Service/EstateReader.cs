using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Builds what screens show about cities, lots and building jobs. Never changes the world.</summary>
    internal static class EstateReader
    {
        private const int Homes = 0;
        private static readonly Fix Twelve = Fix.FromInt(12);

        // ---- Places ----------------------------------------------------------------------------------------

        public static CountryView Country(GameWorld world)
        {
            var view = new CountryView { Exists = world.HasEstate };
            if (!world.HasEstate) return view;
            MapSettings map = world.Estate.Map;
            int[] mine = CountMine(world, map.Cities.Count, world.Estate.CityOf);
            for (int i = 0; i < map.Cities.Count; i++) view.Cities.Add(CityQuoteOf(world, i, mine[i]));
            for (int i = 0; i < map.States.Count; i++) view.States.Add(PlaceReader.State(world, i, view.Cities));
            if (map.World != null) (view.HomeLand, view.PlainLand) = (map.World.HomeLand, map.World.PlainLand);
            Person person = world.PlayerPerson;
            view.Home = person.City;
            view.Now = world.CityNow(person);
            if (world.HasGiants) foreach (Giant giant in world.Giants) if (giant.Owner == world.Player) view.Giants.Add(GiantReader.Read(world, giant));
            return view;
        }

        /// <summary>The player's lots in each place.</summary>
        private static int[] CountMine(GameWorld world, int places, Func<int, int> placeOf)
        {
            var mine = new int[places];
            foreach (Holding holding in world.Estate.Holdings) if (holding.Owner == world.Player) mine[placeOf(holding.Lot)]++;
            return mine;
        }

        private static Money PerFoot(Fix dollars) => Money.FromCents(WideMath.MulDiv(dollars.Raw, 100, Fix.Scale));

        private static CityQuote CityQuoteOf(GameWorld world, int index, int mine)
        {
            MapSettings map = world.Estate.Map;
            City city = map.Cities[index];
            State state = map.States[city.State];
            CityMarket market = world.Estate.Market;
            Fix price = Fix.Zero, rent = Fix.Zero, empty = Fix.Zero, part = Fix.Ratio(1, MapSettings.PerCity);
            for (int n = city.First; n < city.First + MapSettings.PerCity; n++)
            {
                Space space = market.Of(n, Homes);
                price += space.Price * part;
                rent += space.Rent * part;
                empty += space.Empty * part;
            }
            List<long> prices = market.Cities[index].HomePrices;
            Fix now = market.Index(index, Homes, false) * Fix.FromInt(10_000);
            CityLife life = world.Life.LifeIn(index);
            return new CityQuote
            {
                Index = index, Id = city.Id, Name = city.Name, State = city.State, StateId = state.Id, StateName = state.Name, Rent = life.Rent, Prices = life.Prices, Pay = life.Pay, Mine = mine, Sky = SkyOver(world, index), Region = city.Region < 0 ? "" : world.Goods.Settings.Regions[city.Region].Name, IsAbroad = map.IsAbroad(index), About = city.About, X = city.X, Y = city.Y, WorldX = city.WorldX, WorldY = city.WorldY, Size = city.Size,
                HomePrice = PerFoot(price), HomeYield = rent / price, HomeEmpty = empty, YearChange = prices.Count < 4 ? Fix.Zero : now / Fix.FromInt(Math.Max(1, prices[prices.Count - 4])) - Fix.One,
            };
        }

        public static CityView? City(GameWorld world, int index)
        {
            if (!world.HasEstate || index < 0 || index >= world.Estate.Map.Cities.Count) return null;
            City city = world.Estate.Map.Cities[index];
            int[] mine = CountMine(world, world.Estate.Map.Neighborhoods.Count, LotMaker.PlaceOf);
            int all = 0;
            for (int n = city.First; n < city.First + MapSettings.PerCity; n++) all += mine[n];
            if (world.Estate.Map.RangeOf(index) is int range && range >= 0) all += mine[range];
            var view = new CityView { Quote = CityQuoteOf(world, index, all), Life = PlaceReader.LifeIn(world, index), Abroad = NationReader.Of(world, world.Estate.Map.StateOf(index)), Today = world.Today, Started = world.Started };
            for (int n = city.First; n < city.First + MapSettings.PerCity; n++) 
            {
                TownQuote town = TownQuoteOf(world, n, mine[n]);
                GroundReader.AddTo(world, n, town.Casinos);
                if ((town.Casinos.Find(lot => lot.Mine) ?? (town.Casinos.Count > 0 ? town.Casinos[0] : null)) is LotQuote shown) (town.Row, town.Column) = (Math.Max(0, shown.Block / LotMaker.Side - 1), Math.Min(LotMaker.Side - 2, shown.Block % LotMaker.Side));
                foreach (Lot lot in world.Estate.Lots.In(n))
                {
                    int row = lot.Block / LotMaker.Side, column = lot.Block % LotMaker.Side;
                    if (row < town.Row || row > town.Row + 1 || column < town.Column || column > town.Column + 1) continue;
                    Holding holding = world.Estate.Of(lot);
                    town.Middle.Add(new LotQuote { Number = lot.Number, Block = lot.Block, Corner = lot.Corner, Size = lot.Size, Building = world.Estate.KindOf(holding)?.Id ?? "", Tall = holding.ExtraFloors > 0, Wide = Has(world, holding, "side_wing"), Pool = Has(world, holding, "pool"), Worn = IsWorn(world, holding), Works = world.JobOn(lot.Number) is Job { Work: JobWork.New } job && job.State >= JobState.Permit ? world.Firms.DoneOf(job) : -Fix.One });
                }
                view.Towns.Add(town);
            }
            if (world.Estate.Map.RangeOf(index) >= 0)
            {
                int outside = world.Estate.Map.RangeOf(index);
                view.Outside = TownQuoteOf(world, outside, mine[outside]);
                foreach (Lot lot in world.Estate.Lots.In(outside)) view.Outside.Middle.Add(Quote(world, lot, world.Estate.Of(lot)));
            }
            view.Giants.AddRange(GiantReader.In(world, index));
            CityState state = world.Estate.Market.Cities[index];
            foreach (long price in state.HomePrices) view.Prices.Add(price / 100.0);
            foreach (long rent in state.HomeRents) view.Rents.Add(rent / 100.0);
            view.Prices.Add((double)world.Estate.Market.Index(index, Homes, false).ToDecimal() * 100);
            view.Rents.Add((double)world.Estate.Market.Index(index, Homes, true).ToDecimal() * 100);
            return view;
        }

        private static SkyPlace SkyOver(GameWorld world, int city) =>
            new SkyPlace { State = world.Estate.Map.IsAbroad(city) ? world.Estate.Map.Cities[city].Id : world.Estate.Map.StateOf(city).Id, City = city, North = world.Estate.Map.Cities[city].North, Seed = world.Seed };

        private static TownQuote TownQuoteOf(GameWorld world, int town, int mine)
        {
            MapSettings map = world.Estate.Map;
            Neighborhood place = map.Neighborhoods[town];
            Space homes = world.Estate.Market.Of(town, Homes);
            return new TownQuote
            {
                Mine = mine, Index = town, Name = place.Name, About = map.Characters[place.Character].About, City = place.City, CityName = map.PlaceName(place.City), Sky = SkyOver(world, place.City), HomePrice = PerFoot(homes.Price), HomeYield = homes.RentYield, HomeEmpty = homes.Empty,
                IsPoor = !map.IsRange(town) && map.LevelOf(place, Homes) < Fix.Ratio(80, 100), Range = RanchReader.Range(world, town), IsCountry = map.Characters[place.Character].IsCountry, HasBeach = place.Shore >= 0, Beach = place.Shore < 0 ? "" : map.Shores[place.Shore].About,
            };
        }

        /// <summary>A neighborhood with every lot in it, or null.</summary>
        public static TownView? Town(GameWorld world, int index)
        {
            if (!world.HasEstate || index < 0 || index >= world.Estate.Map.Neighborhoods.Count) return null;
            var view = new TownView { Quote = TownQuoteOf(world, index, CountMine(world, world.Estate.Map.Neighborhoods.Count, LotMaker.PlaceOf)[index]), Today = world.Today };
            for (int u = 0; u < world.Estate.Map.Uses.Count; u++) view.Spaces.Add(Space(world, index, u));
            foreach (Lot lot in world.Estate.Lots.In(index)) view.Lots.Add(Quote(world, lot, world.Estate.Of(lot)));
            GroundReader.AddTo(world, index, view.Casinos);
            GroundReader.AddDealers(world, index, view.Dealers);
            return view;
        }

        /// <summary>All lots on the grand streets and country roads at home that can be bought now, the cheapest first.</summary>
        public static IReadOnlyList<LotQuote> Grand(GameWorld world) => Offered(world, lot => lot.IsGrand || world.Estate.IsRange(lot));

        /// <summary>All lots along the beaches at home that can be bought now, the cheapest first.</summary>
        public static IReadOnlyList<LotQuote> Shore(GameWorld world) => Offered(world, lot => lot.IsShore);

        /// <summary>All lots of a city that can be bought now, the cheapest first.</summary>
        public static IReadOnlyList<LotQuote> ForSale(GameWorld world, int city) =>
            !world.HasEstate || city < 0 || city >= world.Estate.Map.Cities.Count ? new List<LotQuote>() : Offered(world, lot => true, world.Estate.Map.Cities[city].First, MapSettings.PerCity);

        private static List<LotQuote> Offered(GameWorld world, Predicate<Lot> such, int first = 0, int places = int.MaxValue)
        {
            var found = new List<LotQuote>();
            if (!world.HasEstate) return found;
            Estate estate = world.Estate;
            int end = places == int.MaxValue ? estate.Map.FirstAbroad : first + places;
            for (int n = first; n < end; n++)
            {
                foreach (Lot lot in estate.Lots.In(n))
                {
                    if (!such(lot)) continue;
                    Holding holding = estate.Of(lot);
                    if (holding.Owner != null || world.IsWorkedOn(lot.Number)) continue;
                    if (estate.AuctionOf(lot.Number) != null || estate.LeasebackOf(lot.Number) != null || estate.ListingOf(holding).ForSale) found.Add(Quote(world, lot, holding));
                }
            }
            found.Sort((a, b) => PriceOf(a) != PriceOf(b) ? PriceOf(a).CompareTo(PriceOf(b)) : a.Number.CompareTo(b.Number));
            return found;
        }

        private static Money PriceOf(LotQuote lot) => lot.HasAuction ? lot.AuctionStart : lot.Asking;

        private static SpaceView Space(GameWorld world, int town, int use)
        {
            SpaceUse settings = world.Estate.Map.Uses[use];
            Space space = world.Estate.Market.Of(town, use);
            return new SpaceView { Id = settings.Id, Name = settings.Name, Rent = PerFoot(space.Rent), Price = PerFoot(space.Price), Yield = space.RentYield, Empty = space.Empty, UsualEmpty = settings.Empty, Trend = space.Trend };
        }

        // ---- Lots ------------------------------------------------------------------------------------------

        /// <summary>
        /// Whether the picture shows a building that nobody took care of. In a dear neighborhood people fix the small
        /// things first, so the same condition looks better there.
        /// </summary>
        private static bool IsWorn(GameWorld world, Holding holding)
        {
            if (holding.Building < 0) return false;
            MapSettings map = world.Estate.Map;
            Fix level = map.LevelOf(map.Neighborhoods[LotMaker.PlaceOf(holding.Lot)], Homes);
            return holding.Condition < Fix.Clamp(Fix.Ratio(78, 100) - level * Fix.Ratio(9, 100), Fix.Ratio(50, 100), Fix.Ratio(74, 100));
        }

        private static LotQuote Quote(GameWorld world, Lot lot, Holding holding)
        {
            Estate estate = world.Estate;
            Neighborhood town = estate.Map.Neighborhoods[lot.Neighborhood];
            BuildingKind? kind = estate.KindOf(holding);
            Money value = estate.ValueOf(holding);
            bool mine = holding.Owner == world.Player;
            var quote = new LotQuote
            {
                Number = lot.Number, Address = lot.Address, Town = town.Name, City = estate.Map.PlaceName(town.City), CityIndex = town.City, State = estate.Map.Cities[town.City].State, Block = lot.Block, Corner = lot.Corner, Size = lot.Size, Building = kind?.Id ?? "", Kind = kind?.Name ?? "Empty land", Tall = holding.ExtraFloors > 0, Wide = Has(world, holding, "side_wing"), Pool = Has(world, holding, "pool"), Worn = IsWorn(world, holding),
                Mine = mine, IsHome = holding.IsHome && mine, Value = value, Condition = kind == null ? Fix.One : holding.Condition, PerFoot = value * Fix.Ratio(1, Math.Max(1, kind == null ? world.Estate.SquareFeetOf(lot) : holding.Area)), Space = kind == null ? "" : estate.Map.Uses[kind.Use].Id, Units = kind == null ? 0 : Estate.UnitsIn(kind, holding), Area = kind == null ? 0 : holding.Area, Ground = world.Estate.SquareFeetOf(lot),
                Yield = kind == null || value <= Money.Zero ? Fix.Zero : Part((holding.Tenant >= 0 ? estate.RentNow(holding) : estate.FullRent(holding)) * Twelve, value),
            };
            if (kind != null)
            {
                PaintShop paints = estate.Map.Paints;
                string Color(List<PaintColor> colors, int number) => number > 0 && number <= colors.Count ? colors[number - 1].Color : "";
                if (kind.StyleAt(holding.Style) is HomeStyle style) (quote.Style, quote.StyleName) = (style.Id, style.Name);
                (quote.WallColor, quote.RoofColor, quote.DoorColor) = (Color(paints.Walls, holding.Paint.Walls), Color(paints.Roofs, holding.Paint.Roof), Color(paints.Doors, holding.Paint.Door));
            }
            (quote.IsShore, quote.IsOceanfront) = (lot.IsShore, lot.IsOceanfront);
            if (lot.IsGrand)
            {
                BuildingKind? plan = kind ?? (lot.Planned < 0 ? null : estate.Map.Buildings[lot.Planned]);
                quote.IsGrand = true;
                quote.IsLuxury = plan != null && plan.IsGrand;
                quote.IsCountry = plan != null && plan.IsCountry;
                quote.IsOneHome = lot.Planned >= 0 && estate.Map.Buildings[lot.Planned].Units == 1;
            }
            if (estate.IsRange(lot)) (quote.FieldsWide, quote.FieldsDeep, quote.IsCountry, quote.IsOneHome) = (lot.Wide, lot.Deep, true, true);
            int city = estate.Map.Neighborhoods[lot.Neighborhood].City;
            if (quote.IsCountry && quote.Building.Length == 0 && estate.Map.Country != null && !estate.Map.IsAbroad(city)) quote.Pasture = estate.Map.LandOf(city).Look.ToString().ToLowerInvariant();
            RanchReader.AddGrazing(world, lot, holding, quote.Grazing);
            if (mine && world.HasAnimals) quote.Animals = world.AnimalsWorth(holding);
            if (estate.AuctionOf(lot.Number) is Auction auction)
            {
                quote.HasAuction = true;
                quote.AuctionDay = auction.Day;
                quote.AuctionStart = auction.Start;
            }
            if (estate.LeasebackOf(lot.Number) is Leaseback lease) quote.Leaseback = lease.Name;
            if (world.JobOn(lot.Number) is Job { Work: JobWork.New } job && job.State >= JobState.Permit) quote.Works = world.Firms.DoneOf(job);
            if (holding.Owner == null)
            {
                Listing listing = estate.ListingOf(holding);
                quote.ForSale = listing.ForSale && !quote.HasAuction && quote.Works < Fix.Zero;
                quote.Asking = listing.Asking;
                if (quote.ForSale && quote.Leaseback.Length == 0)
                {
                    quote.DaysForSale = listing.Days;
                    quote.PriceCut = listing.Cut;
                    quote.Hurries = world.HasBuyers && world.Buyers.Known(lot.Number)?.Hurries == true;
                }
            }
            if (holding.Owner == null && world.RivalsRace && world.RivalAt(lot.Number) is Rival rival) (quote.Rival, quote.RivalNumber) = (rival.Name, rival.Number);
            if (!mine) return quote;
            quote.ForSale = holding.Asking > Money.Zero;
            quote.Asking = holding.Asking;
            quote.Offer = holding.Offer;
            quote.LastRent = holding.LastRent;
            quote.LastCosts = holding.LastCosts;
            quote.Owed = LifeEngine.OwedOn(world.PlayerPerson, holding.Loan);
            quote.Use = UseOf(world, holding, kind);
            return quote;
        }

        private static bool Has(GameWorld world, Holding holding, string id) => holding.Extras != 0 && world.Estate.Map.Extras.FindIndex(extra => extra.Id == id) is int extra && extra >= 0 && Estate.HasExtra(holding, extra);

        private static Fix Part(Money part, Money whole) => Fix.FromRaw(WideMath.MulDiv(part.Cents, Fix.Scale, whole.Cents));

        private static string UseOf(GameWorld world, Holding holding, BuildingKind? kind)
        {
            List<Job> jobs = world.JobsOn(holding.Lot);
            if (jobs.Count > 1) return jobs.Exists(item => item.State >= JobState.Permit) ? jobs.Count + " building jobs" : "Builders name their prices";
            if (jobs.Count == 1 && jobs[0] is Job job) return job.State < JobState.Permit ? "Builders name their prices" : job.Work == JobWork.Renovation ? "Being renovated" : job.State == JobState.Permit && !FirmEngine.IsInside(job.Work) ? "Waiting for the permit" : job.Work == JobWork.Floors ? "Getting taller" : job.Work != JobWork.New ? "Being extended" : "Being built";
            if (kind == null) return "Empty land";
            if (holding.Repairing) return "Under repair";
            if (holding.Tenant >= 0) return "Leased to " + holding.TenantName;
            if (holding.UsedBy > 0) return world.Firms.Find(holding.UsedBy)?.Name ?? "Your business";
            if (holding.UsedBy < 0) return "Your storage";
            int units = world.Estate.UnitsOf(holding);
            string home = holding.IsHome ? "You live here" : holding.HasOffice ? "Your office" : "";
            if (units == 0) return home;
            string let = kind.Units == 1 ? holding.Let > 0 ? "Let" : holding.Letting ? "Looking for a tenant" : "Empty" : holding.Let + " of " + units + " let";
            return home.Length > 0 ? home + ", " + let : let;
        }

        public static EstateView All(GameWorld world)
        {
            var view = new EstateView { Exists = world.HasEstate, Today = world.Today };
            if (!world.HasEstate) return view;
            Person person = world.PlayerPerson;
            view.Worth = world.EstateWorth(person);
            foreach (Holding holding in world.Estate.Holdings)
            {
                if (holding.Owner != world.Player) continue;
                LotQuote quote = Quote(world, world.Estate.GroundOf(holding), holding);
                view.Mine.Add(quote);
                view.Owed += quote.Owed;
                view.LastRent += quote.LastRent;
                view.LastCosts += quote.LastCosts;
                if (holding.Loan != 0 && person.Credit.Find(holding.Loan) is CreditAccount loan) view.Payments += world.Life.MonthlyPayment(loan);
            }
            view.Mine.Sort((a, b) => a.Value != b.Value ? b.Value.CompareTo(a.Value) : a.Number.CompareTo(b.Number));
            foreach (Auction auction in world.Estate.Auctions) view.Auctions.Add(QuoteOf(world, auction.Lot));
            view.Auctions.Sort((a, b) => a.AuctionDay != b.AuctionDay ? a.AuctionDay.CompareTo(b.AuctionDay) : a.Number.CompareTo(b.Number));
            foreach (Leaseback lease in world.Estate.Leasebacks) view.Leasebacks.Add(QuoteOf(world, lease.Lot));
            return view;
        }

        public static LotQuote QuoteOf(GameWorld world, int lot)
        {
            Holding holding = world.Estate.Find(lot)!;
            return Quote(world, world.Estate.GroundOf(holding), holding);
        }

        public static LotView? One(GameWorld world, int number)
        {
            Holding? found = world.HasEstate ? world.Estate.Find(number) : null;
            if (found == null) return null;
            Holding holding = found;
            Estate estate = world.Estate;
            Lot lot = estate.GroundOf(holding);
            BuildingKind? kind = estate.KindOf(holding);
            Person person = world.PlayerPerson;
            MapSettings map = estate.Map;
            var view = new LotView
            {
                Quote = Quote(world, lot, holding), Today = world.Today, Cash = world.GetAccount(world.PlayerCash).Balance, TownIndex = lot.Neighborhood, TownAbout = map.Characters[map.Neighborhoods[lot.Neighborhood].Character].About, Owner = holding.OwnerName,
                Area = holding.Area, Units = kind == null ? 0 : Estate.UnitsIn(kind, holding), Floors = kind == null ? 0 : kind.Floors + holding.ExtraFloors, Finish = Estate.FinishOf(holding), YearBuilt = holding.YearBuilt, Quality = holding.Quality,
                FullRent = estate.FullRent(holding), Empty = estate.EmptyAt(holding, Fix.One), Keep = estate.MonthlyKeep(holding), Tax = estate.MonthlyTax(holding),
                BuyingFee = map.BuyingFeeIn(estate.CityOf(number)), Abroad = NationReader.Of(world, map.StateOf(estate.CityOf(number))), SellingFee = map.SellingFee, LoanFee = map.Mortgages.Fee, MoveCost = world.MoveCostTo(person, estate.CityOf(number)), CityIndex = estate.CityOf(number), IsOtherCity = estate.CityOf(number) != person.City, CanBid = world.IsInStateOf(person, estate.CityOf(number)) || (world.OfficeIn(person, map.Cities[estate.CityOf(number)].State)?.DealMaker ?? 0) > 0, IsNear = world.IsInStateOf(person, estate.CityOf(number)), PropertyTax = estate.Market.PropertyTaxIn(estate.CityOf(number)), CanLive = kind != null && kind.Use == Homes, Comfort = kind != null && kind.Use == Homes ? world.ComfortOf(holding) : Fix.Zero,
            };
            if (map.SeaOf(lot) is SeaView sea) (view.SeaPrice, view.SeaRent, view.SeaComfort, view.Insurance, view.InlandInsurance) = (sea.Price - Fix.One, sea.Rent - Fix.One, sea.Comfort, estate.ValueOf(holding) * (estate.InsuranceOn(number) * Fix.Ratio(1, 12)), estate.ValueOf(holding) * (map.Insurance * Fix.Ratio(1, 12)));
            if (lot.IsShore && kind == null) view.SeaPlan = string.Join(", ", map.Buildings.FindAll(one => estate.MayBuild(lot, map.Buildings.IndexOf(one))).ConvertAll(one => one.Name.ToLowerInvariant()));
            view.TownLevel = map.Characters[map.Neighborhoods[lot.Neighborhood].Character].Levels[Homes];
            if (view.Quote.Rival.Length > 0) view.Owner = view.Quote.Rival;
            else if (holding.Owner == null && BuyersReader.OwnerOf(world, number) is LotOwnerView owner)
            {
                view.KnownOwner = owner;
                view.Owner = owner.Name;
                if (view.Quote.ForSale) view.Why = world.Buyers.Find(number)!.Value.Why;
            }
            (view.SoldIn, view.SoldFor) = estate.LastSaleOf(holding);
            view.LoanYears.AddRange(map.Mortgages.Years);
            view.Ranch = RanchReader.One(world, lot, holding);
            for (int i = 0; i < map.Extras.Count; i++) if (Estate.HasExtra(holding, i)) view.Extras.Add(map.Extras[i].Name);
            if (estate.AuctionOf(number) is Auction auction)
            {
                view.Forced = auction.Forced;
                foreach (Bid bid in auction.Bids) if (bid.Person == world.Player) view.MyBid = bid.Most;
                RivalReader.AddBidders(world, auction, view.Bidders);
            }
            if (estate.LeasebackOf(number) is Leaseback lease)
            {
                view.LeaseRent = lease.Rent;
                view.LeaseYears = lease.Years;
                view.TenantId = CompanyId(world, lease.Tenant);
            }
            if (holding.Tenant >= 0)
            {
                view.LeaseRent = holding.LeaseRent;
                view.LeaseUntil = holding.LeaseUntil;
                view.TenantId = CompanyId(world, holding.Tenant);
            }
            foreach (Job job in world.JobsOn(number)) view.Jobs.Add(Works(world, job, null));
            if (holding.Owner == null)
            {
                view.VisitGets = world.VisitGets(person, view.CityIndex);
                view.PriceNow = estate.PriceNow(estate.ListingOf(holding), view.VisitGets);
                view.IsTalking = estate.IsTalking(number);
                if (estate.CallOf(number) is OwnersCall call) (view.Called, view.CalledUntil) = (true, call.Until);
                return view;
            }
            if (!view.Quote.Mine) return view;

            view.Letting = holding.Letting;
            view.RentLevel = holding.RentLevel;
            view.Care = holding.Care;
            view.Managed = holding.Managed;
            view.Let = holding.Let;
            view.CanLet = estate.UnitsOf(holding);
            view.RentNow = estate.RentNow(holding);
            view.AllRent = holding.AllRent;
            view.AllCosts = holding.AllCosts;
            view.Paid = holding.Paid;
            view.Loan = holding.Loan;
            if (holding.Loan != 0 && person.Credit.Find(holding.Loan) is CreditAccount loan)
            {
                view.Payment = world.Life.MonthlyPayment(loan);
                view.Rate = loan.Rate;
                view.DaysLate = LifeEngine.DaysLate(person, holding.Loan, world.Today);
            }
            view.OfferUntil = holding.OfferUntil;
            if (holding.Offer > Money.Zero && holding.OfferBy != 0) view.OfferFrom = world.NameOfBuyer(holding.OfferBy);
            view.QuickPrice = estate.QuickPrice(holding);
            view.Repairing = holding.Repairing;
            view.RepairedOn = holding.RepairedOn;
            view.RepairCost = estate.RepairCost(holding);
            if (kind?.TakesPaint == true) view.Paint = PaintOf(estate, holding);
            view.UsedBy = holding.UsedBy;
            view.TearDown = world.TearDownCost(holding);
            if (kind != null)
            {
                string space = map.Uses[kind.Use].Id;
                view.CanStore = space == "industry" && view.Abroad == null;
                foreach (Firm firm in world.Firms.Firms)
                {
                    if (firm.Owner == world.Player && firm.Kind.Space == space && world.IsNear(firm, number)) view.Users.Add((firm.Number, firm.Name));
                }
            }
            view.HasOffice = holding.HasOffice;
            view.ByOffice = holding.ByOffice;
            view.CanHoldOffice = !holding.HasOffice && world.NoOfficeAt(person, holding) == null;
            view.WhyNoUpgrade = world.WhyNoUpgrade(holding);
            view.GetsTaller = world.Estate.GetsTaller(holding.Lot);
            if (kind != null) AddUpgrades(world, holding, view.Upgrades);
            view.IsLandWorthMore = view.Upgrades.Exists(item => item.Work == JobWork.Renovation && item.Gain <= Money.Zero);
            for (int i = 0; i < map.Buildings.Count; i++)
            {
                if (estate.MayBuild(lot, i)) view.Plans.Add(Plan(world, holding, lot, i));
            }
            return view;
        }

        private static PaintView PaintOf(Estate estate, Holding holding)
        {
            // The price of each part follows from a coat of any other color.
            PaintShop shop = estate.Map.Paints;
            HomePaint now = holding.Paint;
            var view = new PaintView
            {
                Now = now, Next = holding.NextPaint, IsPainting = holding.Painting, DoneOn = holding.PaintedOn, Days = shop.Days,
                WallCost = estate.PaintPrice(holding, new HomePaint(now.Walls == 0 ? 1 : 0, now.Roof, now.Door)), RoofCost = estate.PaintPrice(holding, new HomePaint(now.Walls, now.Roof == 0 ? 1 : 0, now.Door)),
                DoorCost = estate.PaintPrice(holding, new HomePaint(now.Walls, now.Roof, now.Door == 0 ? 1 : 0)),
            };
            view.Walls.AddRange(shop.Walls);
            view.Roofs.AddRange(shop.Roofs);
            view.Doors.AddRange(shop.Doors);
            return view;
        }

        private static string CompanyId(GameWorld world, int listing) => world.HasMarket ? world.Companies.At(listing)?.Settings.Id ?? "" : "";

        private static PlanView Plan(GameWorld world, Holding holding, Lot lot, int building)
        {
            BuildingKind kind = world.Estate.Map.Buildings[building];

            // What it would be worth new, on the same ground.
            var done = new Holding { Lot = lot.Number, Building = building, Area = kind.Area, Quality = Fix.One, Condition = Fix.One };
            var plan = new PlanView
            {
                Building = building, Id = kind.Id, Name = kind.Name, Area = kind.Area, Units = kind.Units, Days = kind.BuildDays, Cost = world.BuildPrice(holding, building), Worth = world.Estate.ValueOf(done), Rent = world.Estate.FullRent(done),
            };
            foreach (HomeStyle style in kind.Styles) plan.Styles.Add(new StyleView { Id = style.Id, Name = style.Name, About = style.About });
            return plan;
        }

        private static void AddUpgrades(GameWorld world, Holding holding, List<UpgradeView> upgrades)
        {
            Estate estate = world.Estate;

            // Compared as two buildings without tenants, so that empty units and running leases do not blur what the work itself is worth.
            Holding now = Estate.Plain(holding);
            Money value = estate.ValueOf(now), rent = estate.FullRent(now), keep = estate.MonthlyKeep(now);
            Fix comfort = world.ComfortOf(now);
            void Add(JobWork work, int goal, Money cost, Money fee, int days, Holding then) => upgrades.Add(new UpgradeView
            {
                Work = work, Goal = goal, Cost = cost + fee, Fee = fee, Days = days, Gain = estate.ValueOf(then) - value, Rent = estate.FullRent(then) - rent, Keep = estate.MonthlyKeep(then) - keep, Comfort = world.ComfortOf(then) - comfort, Area = then.Area, Units = Estate.UnitsIn(estate.KindOf(then)!, then),
            });
            for (int finish = Estate.FinishOf(holding) + 1; finish < Estate.Finishes; finish++)
            {
                Holding then = Estate.Plain(holding);
                estate.Improve(then, finish, Fix.One, Fix.One);
                Add(JobWork.Renovation, finish, world.RenovationPrice(holding, finish), Money.Zero, Estate.FinishDays(holding, finish), then);
            }
            int most = estate.FloorsLeft(holding);
            for (int floors = 1; floors <= most; floors++)
            {
                // One floor, half of what is allowed, and all of it.
                if (floors != 1 && floors != (most + 1) / 2 && floors != most) continue;
                Holding then = Estate.Plain(holding);
                estate.RaiseHigher(then, floors);
                Add(JobWork.Floors, floors, world.FloorPrice(holding, floors), world.FloorFee(holding, floors), estate.FloorDays(holding, floors), then);
            }
            for (int i = 0; i < estate.Map.Extras.Count; i++)
            {
                if (!estate.CanAdd(holding, i)) continue;
                Extra extra = estate.Map.Extras[i];
                Holding then = Estate.Plain(holding);
                estate.Attach(then, i);
                Add(extra.Outside ? JobWork.Addition : JobWork.Fitting, i, world.ExtraPrice(holding, i), world.ExtraFee(holding, i), extra.Days, then);
                upgrades[upgrades.Count - 1].Name = extra.Name;
                upgrades[upgrades.Count - 1].About = extra.About;
            }
            List<Job> jobs = world.JobsOn(holding.Lot);
            foreach (UpgradeView item in upgrades)
            {
                item.Planned = jobs.Exists(job => job.Work == item.Work && job.Goal == item.Goal);
                item.Blocked = world.IsPlanned(holding, item.Work, item.Goal);
            }
        }

        /// <summary>What a bank would lend on a lot for each length of loan.</summary>
        /// <param name="price">What is paid for it. For an own lot its value counts.</param>
        public static List<MortgageView> Mortgages(GameWorld world, int number, Money price, Money borrow, bool live)
        {
            var views = new List<MortgageView>();
            Holding? holding = world.HasEstate ? world.Estate.Find(number) : null;
            if (holding == null) return views;
            if (holding.Owner == world.Player) price = world.Estate.ValueOf(holding);
            MortgageTerms terms = world.Estate.Map.Mortgages;
            foreach (int years in terms.Years)
            {
                CreditOffer offer = world.MortgageFor(world.PlayerPerson, holding, price, years, live);
                views.Add(new MortgageView
                {
                    Years = years, Refusal = offer.Refusal, Most = offer.Most, Rate = offer.Rate, Payment = borrow <= Money.Zero ? Money.Zero : LifeEngine.PaymentFor(borrow, offer.Rate, years * 12), Fee = borrow * terms.Fee,
                });
            }
            return views;
        }

        // ---- Building jobs ---------------------------------------------------------------------------------

        private static WorksView Works(GameWorld world, Job job, Firm? builder)
        {
            FirmEngine firms = world.Firms;
            var view = new WorksView
            {
                Number = job.Number, Lot = job.Lot, Name = job.Name, State = job.State, Next = job.Next, Area = job.Area, UsualPrice = firms.UsualPrice(job), UsualDays = (int)WideMath.MulDiv(job.UsualDays, firms.WorkFrom(job.First).Raw, Fix.Scale), Builder = job.Builder, Price = job.Price, Paid = job.Paid, Due = job.Due,
                Stage = job.State == JobState.Building && job.Stage < firms.Settings.Stages.Count ? firms.Settings.Stages[job.Stage].Name : "", Done = firms.DoneOf(job), Unpaid = job.Unpaid, Work = job.Work, Resumed = job.IsResumed,
            };

            // While bids can still come in, only the player's own are open to them.
            for (int i = 0; i < job.Bids.Count; i++)
            {
                JobBid bid = job.Bids[i];
                bool mine = bid.Firm != 0 && firms.Find(bid.Firm)?.Owner == world.Player;
                if (builder != null && bid.Firm == builder.Number) view.MyBid = bid.Price;
                if (job.State == JobState.Choosing && job.Client == world.Player) view.Bids.Add(new BidView { Index = i, Name = bid.Name, Price = bid.Price, Days = bid.Days, Standing = bid.Standing, Mine = mine });
            }
            view.Pace = job.Pace;
            if (builder == null && job.State >= JobState.Permit)
                for (JobPace pace = job.Pace + 1; pace <= JobPace.DayAndNight; pace++)
                    view.Faster.Add(new RushView { Pace = pace, Speed = FirmEngine.SpeedOf(pace), Extra = firms.RushPrice(job, pace), Due = FirmEngine.DueAt(job, pace, world.Today) });
            if (builder != null) view.CanCarry = firms.CanCarry(builder, job, view.MyBid > Money.Zero ? view.MyBid : view.UsualPrice);
            return view;
        }

        public static JobsView? Jobs(GameWorld world, int number)
        {
            Firm? firm = world.HasFirms ? world.Firms.Find(number) : null;
            if (firm == null || firm.Owner != world.Player) return null;
            var view = new JobsView { Builds = firm.Kind.Builds, Margin = firm.JobMargin };
            if (!view.Builds) return view;
            foreach (Job job in world.Firms.Jobs)
            {
                if (job.State >= JobState.Permit && job.Firm == number) view.Under.Add(Works(world, job, firm));
                else if (job.State == JobState.Bidding && job.Region == firm.Region && FirmEngine.Suits(firm.Kind, job.Area)) view.Open.Add(Works(world, job, firm));
            }
            view.Open.Sort((a, b) => a.Next != b.Next ? a.Next.CompareTo(b.Next) : a.Number.CompareTo(b.Number));
            return view;
        }
    }
}
