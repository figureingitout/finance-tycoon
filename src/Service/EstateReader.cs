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
            view.Coast = world.Estate.Map.Coast;
            foreach (City city in world.Estate.Map.Cities) view.Cities.Add(Quote(world, city));
            return view;
        }

        private static Money PerFoot(Fix dollars) => Money.FromCents(WideMath.MulDiv(dollars.Raw, 100, Fix.Scale));

        private static CityQuote Quote(GameWorld world, City city)
        {
            MapSettings map = world.Estate.Map;
            CityMarket market = world.Estate.Market;
            int index = map.Cities.IndexOf(city);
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
            var quote = new CityQuote
            {
                Index = index, Name = city.Name, Region = world.Goods.Settings.Regions[city.Region].Name, About = city.About, X = city.X, Y = city.Y, Size = city.Size,
                HomePrice = PerFoot(price), HomeYield = rent / price, HomeEmpty = empty, YearChange = prices.Count < 4 ? Fix.Zero : now / Fix.FromInt(Math.Max(1, prices[prices.Count - 4])) - Fix.One,
            };
            foreach (Holding holding in world.Estate.Holdings)
            {
                if (holding.Owner == world.Player && map.Neighborhoods[LotMaker.PlaceOf(holding.Lot)].City == index) quote.Mine++;
            }
            return quote;
        }

        public static CityView? City(GameWorld world, int index)
        {
            if (!world.HasEstate || index < 0 || index >= world.Estate.Map.Cities.Count) return null;
            City city = world.Estate.Map.Cities[index];
            var view = new CityView { Quote = Quote(world, city), Today = world.Today, Started = world.Started };
            for (int n = city.First; n < city.First + MapSettings.PerCity; n++) 
            {
                TownQuote town = Quote(world, n);
                foreach (Lot lot in world.Estate.Lots.In(n))
                {
                    int row = lot.Block / LotMaker.Side, column = lot.Block % LotMaker.Side;
                    if (row < 2 || row > 3 || column < 2 || column > 3) continue;
                    Holding holding = world.Estate.Of(lot);
                    town.Middle.Add(new LotQuote { Number = lot.Number, Block = lot.Block, Corner = lot.Corner, Size = lot.Size, Building = world.Estate.KindOf(holding)?.Id ?? "", Tall = holding.ExtraFloors > 0, Wide = Has(world, holding, "side_wing"), Pool = Has(world, holding, "pool"), Worn = IsWorn(world, holding), Works = world.JobOn(lot.Number) is Job { Work: JobWork.New } job && job.State >= JobState.Permit ? world.Firms.DoneOf(job) : -Fix.One });
                }
                view.Towns.Add(town);
            }
            CityState state = world.Estate.Market.Cities[index];
            foreach (long price in state.HomePrices) view.Prices.Add(price / 100.0);
            foreach (long rent in state.HomeRents) view.Rents.Add(rent / 100.0);
            view.Prices.Add((double)world.Estate.Market.Index(index, Homes, false).ToDecimal() * 100);
            view.Rents.Add((double)world.Estate.Market.Index(index, Homes, true).ToDecimal() * 100);
            return view;
        }

        private static TownQuote Quote(GameWorld world, int town)
        {
            MapSettings map = world.Estate.Map;
            Neighborhood place = map.Neighborhoods[town];
            Space homes = world.Estate.Market.Of(town, Homes);
            var quote = new TownQuote
            {
                Index = town, Name = place.Name, About = map.Characters[place.Character].About, City = place.City, CityName = map.Cities[place.City].Name, HomePrice = PerFoot(homes.Price), HomeYield = homes.RentYield, HomeEmpty = homes.Empty,
                IsPoor = map.LevelOf(place, Homes) < Fix.Ratio(80, 100), IsCountry = map.Characters[place.Character].IsCountry,
            };
            foreach (Holding holding in world.Estate.Holdings)
            {
                if (holding.Owner == world.Player && LotMaker.PlaceOf(holding.Lot) == town) quote.Mine++;
            }
            return quote;
        }

        /// <summary>A neighborhood with every lot in it, or null.</summary>
        public static TownView? Town(GameWorld world, int index)
        {
            if (!world.HasEstate || index < 0 || index >= world.Estate.Map.Neighborhoods.Count) return null;
            var view = new TownView { Quote = Quote(world, index), Today = world.Today };
            for (int u = 0; u < world.Estate.Map.Uses.Count; u++) view.Spaces.Add(Space(world, index, u));
            foreach (Lot lot in world.Estate.Lots.In(index)) view.Lots.Add(Quote(world, lot, world.Estate.Of(lot)));
            return view;
        }

        /// <summary>All lots on the grand streets and country roads that can be bought now, the cheapest first.</summary>
        public static IReadOnlyList<LotQuote> Grand(GameWorld world)
        {
            var found = new List<LotQuote>();
            if (!world.HasEstate) return found;
            Estate estate = world.Estate;
            for (int n = 0; n < estate.Map.Neighborhoods.Count; n++)
            {
                foreach (Lot lot in estate.Lots.In(n))
                {
                    if (!lot.IsGrand) continue;
                    Holding holding = estate.Of(lot);
                    if (holding.Owner != null || world.JobOn(lot.Number) is Job job && job.State >= JobState.Permit) continue;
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
                Number = lot.Number, Address = lot.Address, Town = town.Name, City = estate.Map.Cities[town.City].Name, Block = lot.Block, Corner = lot.Corner, Size = lot.Size, Building = kind?.Id ?? "", Kind = kind?.Name ?? "Empty land", Tall = holding.ExtraFloors > 0, Wide = Has(world, holding, "side_wing"), Pool = Has(world, holding, "pool"), Worn = IsWorn(world, holding),
                Mine = mine, IsHome = holding.IsHome && mine, Value = value, Condition = kind == null ? Fix.One : holding.Condition, PerFoot = value * Fix.Ratio(1, Math.Max(1, kind == null ? lot.Size * Estate.GroundPerQuarter : holding.Area)), Area = kind == null ? 0 : holding.Area, Ground = lot.Size * Estate.GroundPerQuarter,
                Yield = kind == null || value <= Money.Zero ? Fix.Zero : Part((holding.Tenant >= 0 ? estate.RentNow(holding) : estate.FullRent(holding)) * Twelve, value),
            };
            if (lot.IsGrand)
            {
                BuildingKind? plan = kind ?? (lot.Planned < 0 ? null : estate.Map.Buildings[lot.Planned]);
                quote.IsGrand = true;
                quote.IsLuxury = plan != null && plan.IsGrand;
                quote.IsCountry = plan != null && plan.IsCountry;
                quote.IsOneHome = lot.Planned >= 0 && estate.Map.Buildings[lot.Planned].Units == 1;
            }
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
            }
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
            if (world.JobOn(holding.Lot) is Job job) return job.State < JobState.Permit ? "Builders name their prices" : job.Work == JobWork.Renovation ? "Being renovated" : job.State == JobState.Permit && !FirmEngine.IsInside(job.Work) ? "Waiting for the permit" : job.Work == JobWork.Floors ? "Getting taller" : job.Work != JobWork.New ? "Being extended" : "Being built";
            if (kind == null) return "Empty land";
            if (holding.Repairing) return "Under repair";
            if (holding.Tenant >= 0) return "Leased to " + holding.TenantName;
            if (holding.UsedBy > 0) return world.Firms.Find(holding.UsedBy)?.Name ?? "Your business";
            if (holding.UsedBy < 0) return "Your storage";
            int units = world.Estate.UnitsOf(holding);
            string home = holding.IsHome ? "You live here" : "";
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

        private static LotQuote QuoteOf(GameWorld world, int lot)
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
                BuyingFee = map.BuyingFee, SellingFee = map.SellingFee, LoanFee = map.Mortgages.Fee, MoveCost = world.MoveCostNow, CanLive = kind != null && kind.Use == Homes, Comfort = kind != null && kind.Use == Homes ? world.ComfortOf(holding) : Fix.Zero,
            };
            view.LoanYears.AddRange(map.Mortgages.Years);
            for (int i = 0; i < map.Extras.Count; i++) if (Estate.HasExtra(holding, i)) view.Extras.Add(map.Extras[i].Name);
            if (estate.AuctionOf(number) is Auction auction)
            {
                view.Forced = auction.Forced;
                foreach (Bid bid in auction.Bids) if (bid.Person == world.Player) view.MyBid = bid.Most;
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
            if (world.JobOn(number) is Job job) view.Works = Works(world, job, null);
            if (holding.Owner == null)
            {
                view.PriceNow = estate.PriceNow(estate.ListingOf(holding));
                view.IsTalking = estate.IsTalking(number);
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
            view.QuickPrice = estate.QuickPrice(holding);
            view.Repairing = holding.Repairing;
            view.RepairedOn = holding.RepairedOn;
            view.RepairCost = estate.RepairCost(holding);
            view.UsedBy = holding.UsedBy;
            view.TearDown = world.TearDownCost(holding);
            if (kind != null)
            {
                string space = map.Uses[kind.Use].Id;
                view.CanStore = space == "industry";
                foreach (Firm firm in world.Firms.Firms)
                {
                    if (firm.Owner == world.Player && firm.Kind.Space == space && firm.Region == world.RegionOf(number)) view.Users.Add((firm.Number, firm.Name));
                }
            }
            view.WhyNoUpgrade = world.WhyNoUpgrade(holding);
            view.WhyNoFloors = world.WhyNoFloors(holding);
            if (kind != null) AddUpgrades(world, holding, view.Upgrades);
            view.IsLandWorthMore = view.Upgrades.Exists(item => item.Work == JobWork.Renovation && item.Gain <= Money.Zero);
            for (int i = 0; i < map.Buildings.Count; i++)
            {
                if (estate.MayBuild(lot, i)) view.Plans.Add(Plan(world, holding, lot, i));
            }
            return view;
        }

        private static string CompanyId(GameWorld world, int listing) => world.HasMarket ? world.Companies.At(listing)?.Settings.Id ?? "" : "";

        private static PlanView Plan(GameWorld world, Holding holding, Lot lot, int building)
        {
            BuildingKind kind = world.Estate.Map.Buildings[building];

            // What it would be worth new, on the same ground.
            var done = new Holding { Lot = lot.Number, Building = building, Area = kind.Area, Quality = Fix.One, Condition = Fix.One };
            return new PlanView
            {
                Building = building, Id = kind.Id, Name = kind.Name, Area = kind.Area, Units = kind.Units, Days = kind.BuildDays, Cost = world.BuildPrice(holding, building), Worth = world.Estate.ValueOf(done), Rent = world.Estate.FullRent(done),
            };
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
