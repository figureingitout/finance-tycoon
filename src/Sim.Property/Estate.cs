using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;

namespace Tycoon.Sim.Property
{
    /// <summary>
    /// Single lots: what they are worth, who holds them, and how they are let, sold and auctioned. It never moves
    /// money itself. The world reads <see cref="Events"/> and does that.
    /// </summary>
    public sealed partial class Estate
    {
        /// <summary>Square feet of ground in a quarter of a block.</summary>
        public const int GroundPerQuarter = 12_500;
        public const int SquareFeetInAcre = 43_560;
        public const int RepairDays = 15;
        private const int Months = 12;
        private const int DrawOneByOne = 12;

        /// <summary>An agent's part of the rent.</summary>
        public static readonly Fix AgentFee = Fix.Ratio(8, 100);
        public static readonly Fix LowestRentLevel = Fix.Ratio(50, 100);
        public static readonly Fix HighestRentLevel = Fix.Ratio(150, 100);
        private static readonly Fix Twelfth = Fix.Ratio(1, Months);
        private static readonly Fix Half = Fix.Ratio(1, 2);
        private static readonly Fix WornShare = Fix.Ratio(30, 100);
        private static readonly Fix RepairShare = Fix.Ratio(35, 100);
        private static readonly Fix AfterRepair = Fix.Ratio(97, 100);

        private readonly MapSettings _map;
        private readonly MacroEngine _macro;
        private readonly Rng _rng, _abroad;
        private readonly ulong _seed;
        private readonly List<Holding> _holdings = new List<Holding>();
        private readonly List<Auction> _auctions = new List<Auction>();
        private readonly List<Refusal> _refusals = new List<Refusal>();
        private GameDate _today;

        /// <param name="outlookOf">What the economy of another country does today, by its place in the list of nations. Countries stand still without it.</param>
        public Estate(MapSettings map, MacroEngine macro, ulong seed, GameDate start, GameDate today, Func<int, Outlook>? outlookOf = null)
        {
            _map = map;
            _macro = macro;
            _seed = seed;
            _today = today;
            _rng = Rng.ForStream(seed, "estate");
            _abroad = Rng.ForStream(seed, "estate abroad");
            Market = new CityMarket(map, macro, Rng.ForStream(seed, "cities"), Rng.ForStream(seed, "cities abroad"), outlookOf ?? (nation => Outlook.Still));
            Lots = new LotMaker(map, seed, start.Year);
            DrawAuctions();
        }

        public CityMarket Market { get; }
        public LotMaker Lots { get; }
        public MapSettings Map => _map;

        /// <summary>Lots that somebody in the game owns or once owned, in the order of their numbers.</summary>
        public IReadOnlyList<Holding> Holdings => _holdings;
        public IReadOnlyList<Auction> Auctions => _auctions;
        public List<EstateEvent> Events { get; } = new List<EstateEvent>();

        // ---- Looking ---------------------------------------------------------------------------------------

        private int IndexOf(int lot)
        {
            int low = 0, high = _holdings.Count - 1;
            while (low <= high)
            {
                int middle = (low + high) / 2;
                if (_holdings[middle].Lot == lot) return middle;
                if (_holdings[middle].Lot < lot) low = middle + 1;
                else high = middle - 1;
            }
            return ~low;
        }

        /// <summary>A lot as it is today. Looking changes nothing.</summary>
        public Holding? Find(int lot)
        {
            int index = IndexOf(lot);
            if (index >= 0) return _holdings[index];
            Lot? made = Lots.Find(lot);
            return made == null ? null : Fresh(made);
        }

        public Holding Of(Lot lot)
        {
            int index = IndexOf(lot.Number);
            return index >= 0 ? _holdings[index] : Fresh(lot);
        }

        private Holding Fresh(Lot lot)
        {
            var holding = new Holding { Lot = lot.Number, OwnerName = lot.Owner, Building = lot.Building, Area = lot.Building < 0 ? 0 : lot.Area, Quality = lot.Quality, Condition = lot.Condition, YearBuilt = lot.YearBuilt };
            if (lot.Building >= 0) holding.Style = StyleFor(lot.Number, lot.Building);
            if (lot.Building >= 0 || lot.Grows < 0) return holding;
            Space space = Market.Of(lot.Neighborhood, _map.Buildings[lot.Grows].Use);
            if (space.Peak < lot.GrowsAt) return holding;

            // Somebody built here since the game began.
            holding.Building = lot.Grows;
            holding.Area = lot.Area;
            holding.Condition = Fix.Ratio(95, 100);
            holding.YearBuilt = 0;
            holding.Style = StyleFor(lot.Number, lot.Grows);
            return holding;
        }

        /// <summary>Puts a lot on the list of those that are saved.</summary>
        private Holding Keep(Holding holding)
        {
            int index = IndexOf(holding.Lot);
            if (index >= 0) return _holdings[index];
            _holdings.Insert(~index, holding);
            return holding;
        }

        public BuildingKind? KindOf(Holding holding) => holding.Building < 0 ? null : _map.Buildings[holding.Building];
        public Lot GroundOf(Holding holding) => Lots.Find(holding.Lot)!;

        /// <summary>How much more than an ordinary building of its kind it is worth and brings.</summary>
        public static Fix GradeOf(Holding holding) => holding.Quality * (Fix.One - WornShare + holding.Condition * WornShare);

        /// <summary>What the sea does to a lot, or null away from it. Almost every lot is, so that costs no search.</summary>
        public SeaView? SeaOf(int lot) => lot % LotMaker.NumbersPerPlace / 4 < LotMaker.AllBlocks ? null : Lots.Find(lot) is Lot ground ? _map.SeaOf(ground) : null;

        /// <summary>What a square foot of an ordinary building of this kind is worth on this lot.</summary>
        private Fix PriceOn(int lot, BuildingKind kind)
        {
            Fix price = FootPrice(LotMaker.PlaceOf(lot), kind);
            return SeaOf(lot) is SeaView sea ? price * sea.Price : price;
        }

        /// <summary>A price for one square foot, times many square feet.</summary>
        private static Money Total(Fix perFoot, long area) => Money.FromCents(WideMath.MulDiv(perFoot.Raw, area * 100, Fix.Scale));

        /// <summary>What the lot would fetch from a willing buyer today.</summary>
        public Money ValueOf(Holding holding)
        {
            Lot ground = GroundOf(holding);
            if (IsRange(ground)) return RangeWorth(holding, ground);
            Money land = LandValue(ground);
            BuildingKind? kind = KindOf(holding);
            if (kind == null) return land + holding.Works * Fix.Ratio(9, 10);
            Space space = Market.Of(ground.Neighborhood, kind.Use);
            Money value = Total(PriceOn(holding.Lot, kind), holding.Area) * GradeOf(holding);
            if (holding.Extras != 0) value *= WorthOfExtras(holding);

            if (holding.Tenant >= 0) return LeasedValue(holding, value, kind);

            // Buyers of a building that is let pay less when it stands emptier than its neighbors.
            if (holding.Owner != null && kind.Units > 1)
            {
                Fix missing = Fix.One - space.Empty - Fix.Ratio(holding.Let, UnitsIn(kind, holding));
                if (missing > Fix.Zero) value -= value * (missing * Fix.Ratio(1, 4));
            }
            Money least = land * Fix.Ratio(9, 10);
            if (value >= least && holding.ExtraFloors == 0 && holding.Extras == 0) return value;

            // Where the ground is worth more than an old house, buyers still pay for what was added to it.
            Money plain = value * PlainPart(holding, kind);
            return plain >= least ? value : least + value - plain;
        }

        /// <summary>What a building is worth for its size, its place and its shape. Quick, and close enough for people who only look around.</summary>
        public Money RoughValueOf(Holding holding) =>
            _map.IsRange(LotMaker.PlaceOf(holding.Lot)) ? ValueOf(holding) : KindOf(holding) is BuildingKind kind ? Total(PriceOn(holding.Lot, kind), holding.Area) * GradeOf(holding) : Money.Zero;

        /// <summary>
        /// How much ground belongs to a lot. In a street that follows from the block. Behind a country road the land goes on: a
        /// ranch has 40 to 400 acres, more where land is cheap. The lot number decides, so it is the same in every game and stays
        /// with the lot whatever is built there later.
        /// </summary>
        public long SquareFeetOf(Lot lot)
        {
            Neighborhood place = _map.Neighborhoods[lot.Neighborhood];
            if (IsRange(lot)) return (long)lot.Acres * SquareFeetInAcre;
            if (!lot.IsGrand || !_map.Characters[place.Character].IsCountry) return lot.Size * GroundPerQuarter;
            Fix dear = Fix.Clamp((_map.Cities[place.City].Level - Fix.Ratio(6, 10)) / Fix.Ratio(12, 10), Fix.Zero, Fix.One);
            Fix most = Fix.FromInt(400) - Fix.FromInt(320) * dear;
            Fix luck = Fix.Ratio(lot.Number * 2_654_435_761L % 1_000, 1_000);
            long acres = (Fix.FromInt(40) + (most - Fix.FromInt(40)) * luck).Raw / Fix.Scale;
            bool small = lot.Planned >= 0 && _map.Buildings[lot.Planned].IsCountry && lot.Size < 4;
            return acres * SquareFeetInAcre / (small ? 16 : 1);
        }

        /// <summary>What empty ground is worth: most of what is left after building the best thing that may stand there.</summary>
        public Money LandValue(Lot lot)
        {
            if (IsRange(lot)) return RangeValue(lot);
            Money best = Money.Zero;
            int city = _map.Neighborhoods[lot.Neighborhood].City;
            for (int i = 0; i < _map.Buildings.Count; i++)
            {
                BuildingKind kind = _map.Buildings[i];
                if (!MayBuild(lot, i)) continue;
                Fix price = PriceOn(lot.Number, kind), left = price - Market.BuildCostOf(kind, city) * Fix.Ratio(119, 100);
                Fix part = left / price;
                
                // The cities abroad are the largest of their countries. Ground is scarce there, and its owners keep more of what a new building would bring.
                Fix share = left <= Fix.Zero ? Fix.Zero : _map.IsAbroad(city) ? Fix.Min(Fix.Ratio(88, 100), Fix.Ratio(35, 100) + part * Fix.Ratio(7, 10)) : Fix.Min(Fix.Ratio(75, 100), Fix.Ratio(35, 100) + part * Fix.Ratio(4, 10));
                Money worth = Total(Fix.Max(price * Fix.Ratio(6, 100), left * share), kind.Area);
                best = Money.Max(best, worth);
            }
            return best;
        }

        /// <summary>True if the plan of the neighborhood allows this kind of building on this lot.</summary>
        public bool MayBuild(Lot lot, int kind)
        {
            if (kind < 0 || kind >= _map.Buildings.Count || _map.Buildings[kind].Size > lot.Size) return false;
            Neighborhood place = _map.Neighborhoods[lot.Neighborhood];
            Character character = _map.Characters[place.Character];
            if (!lot.IsGrand && !lot.IsShore) return character.Mix[kind] > 0;
            List<int> mix = lot.IsShore ? _map.Shores[place.Shore].Mix : character.Grand;

            // A grand street and a beach keep their plan: no skyscraper on the ground of a villa, or that ground would cost what an office tower can pay.
            // Where an ordinary building was planned, it may be built again.
            if (mix[kind] == 0 && kind != lot.Planned || lot.Planned < 0 || _map.Cities[place.City].Size < _map.Buildings[kind].LeastCity) return false;
            BuildingKind planned = _map.Buildings[lot.Planned], wanted = _map.Buildings[kind];
            return planned.Use == wanted.Use && planned.Units == 1 == (wanted.Units == 1);
        }

        /// <summary>A year's rent for one square foot of this building in today's market, before the owner's own choice.</summary>
        public Fix MarketRent(Holding holding) =>
            KindOf(holding) is BuildingKind kind ? Market.Of(LotMaker.PlaceOf(holding.Lot), kind.Use).Rent * kind.Luxury * PartOfCity(LotMaker.PlaceOf(holding.Lot), kind) * GradeOf(holding) * RentOfExtras(holding) * (SeaOf(holding.Lot)?.Rent ?? Fix.One) : Fix.Zero;

        /// <summary>A month's rent if every unit were let at the market's rent.</summary>
        public Money FullRent(Holding holding) => Total(MarketRent(holding) * Twelfth, holding.Area);

        /// <summary>Units that may be let. A person who lives there, or has an office there, needs one.</summary>
        public int UnitsOf(Holding holding) => KindOf(holding) is BuildingKind kind ? UnitsIn(kind, holding) - (holding.IsHome || holding.HasOffice ? 1 : 0) : 0;

        /// <summary>What the money of the country where a lot lies costs in dollars, against the first day. Tenants pay in it, so what they agreed to pay is kept in it.</summary>
        public Fix RateAt(Holding holding) => Market.EconomyOf(CityOf(holding.Lot)).Rate;

        /// <summary>A month's rent from the tenants there are.</summary>
        public Money RentNow(Holding holding)
        {
            if (holding.Tenant >= 0) return holding.LeaseRent * Twelfth;
            if (holding.UsedBy != 0) return Money.Zero;
            BuildingKind? kind = KindOf(holding);
            if (kind == null || holding.Let == 0) return Money.Zero;
            Money rent = Total(holding.LetRent * RateAt(holding) * Twelfth, holding.Area) * Fix.Ratio(holding.Let, UnitsIn(kind, holding));
            return GetsTaller(holding.Lot) ? rent * RentUnderCrane : rent;
        }

        /// <summary>A month of property tax. Ranch land counts for what it earns, which is far less than what it sells for.</summary>
        public Money MonthlyTax(Holding holding)
        {
            Money value = ValueOf(holding);
            if (_map.IsRange(LotMaker.PlaceOf(holding.Lot))) value -= LandValue(GroundOf(holding)) * (Fix.One - _map.Country!.TaxedPart);
            return value * (Market.PropertyTaxIn(CityOf(holding.Lot)) * Twelfth);
        }

        /// <summary>A part of the value each year. Storms make it dearer at the sea.</summary>
        public Fix InsuranceOn(int lot) => SeaOf(lot) is SeaView sea ? _map.Insurance * sea.Insurance : _map.Insurance;

        /// <summary>A month of upkeep and insurance at the owner's chosen level of care.</summary>
        public Money MonthlyKeep(Holding holding)
        {
            BuildingKind? kind = KindOf(holding);
            if (kind == null) return Money.Zero;
            Fix part = holding.Care == Care.Full ? Fix.One : holding.Care == Care.Basic ? Fix.Ratio(55, 100) : Fix.Ratio(10, 100);
            int place = LotMaker.PlaceOf(holding.Lot);
            Money insured = _map.IsRange(place) ? ValueOf(holding) - LandValue(GroundOf(holding)) : ValueOf(holding);
            return Total(Market.UpkeepOf(place, kind.Use) * kind.Luxury * PartOfCity(place, kind) * part * KeepOfExtras(holding) * Twelfth, holding.Area) + insured * (InsuranceOn(holding.Lot) * Twelfth);
        }

        /// <summary>What bringing the building back in shape costs.</summary>
        public Money RepairCost(Holding holding)
        {
            BuildingKind? kind = KindOf(holding);
            if (kind == null || holding.Condition >= AfterRepair) return Money.Zero;
            return Total(Market.BuildCostOf(kind, CityOf(holding.Lot)) * ((AfterRepair - holding.Condition) * RepairShare), holding.Area);
        }

        /// <summary>Hours a week the owner spends on tenants without an agent.</summary>
        public int HoursOf(ActorId owner)
        {
            int units = 0;
            foreach (Holding holding in _holdings)
            {
                if (holding.Owner == owner && !holding.Managed && holding.Letting && holding.Tenant < 0 && holding.UsedBy == 0) units += Math.Max(1, holding.Let);
            }
            return (units + 1) / 2;
        }

        // ---- Every day -------------------------------------------------------------------------------------

        public void StepDay(GameDate today)
        {
            _today = today;
            Market.Follow();
            if (today.Day == 1)
            {
                Market.StepMonth(today);
                _refusals.RemoveAll(item => item.Until <= today);
                foreach (Holding holding in _holdings)
                {
                    if (holding.Owner is ActorId owner) StepMonth(holding, owner);
                }
                DrawAuctions();
            }
            foreach (Holding holding in _holdings)
            {
                if (!(holding.Owner is ActorId owner)) continue;
                if (holding.IsHome) holding.DaysLived++;
                if (holding.Repairing && today >= holding.RepairedOn)
                {
                    holding.Repairing = false;
                    holding.Condition = Fix.Max(holding.Condition, AfterRepair);
                    Events.Add(new EstateEvent(EstateEventKind.Repaired, holding, owner, Money.Zero));
                }
                if (holding.Painting && today >= holding.PaintedOn)
                {
                    holding.Painting = false;
                    holding.Paint = holding.NextPaint;
                    Events.Add(new EstateEvent(EstateEventKind.Painted, holding, owner, Money.Zero));
                }
                if (today.Weekday == 1 && holding.Asking > Money.Zero) LookForBuyer(holding, owner);
            }
            HoldAuctions();
        }

        private void StepMonth(Holding holding, ActorId owner)
        {
            BuildingKind? kind = KindOf(holding);
            Money rent = Money.Zero, keep = MonthlyKeep(holding), tax = MonthlyTax(holding);
            if (kind != null)
            {
                // Tenants pay for the month that ended, and then come and go.
                rent = holding.UsedBy > 0 ? RentFromOwn(holding) : RentNow(holding);
                if (holding.Tenant >= 0) keep = tax = Money.Zero;
                else if (holding.UsedBy == 0)
                {
                    if (holding.Managed && !holding.ByOffice) keep += rent * AgentFee;
                    StepTenants(holding, owner, kind);
                }
                Fix wear = holding.Care == Care.Full || holding.Tenant >= 0 ? Fix.Zero : holding.Care == Care.Basic ? Fix.Ratio(3, 100) : Fix.Ratio(7, 100);
                holding.Condition = Fix.Max(Fix.Ratio(20, 100), holding.Condition - wear * Twelfth);
            }
            holding.LastRent = rent;
            holding.LastCosts = keep + tax;
            holding.AllRent += rent;
            holding.AllCosts += keep + tax;
            Events.Add(new EstateEvent(EstateEventKind.MonthClosed, holding, owner, rent, keep, tax));
            if (holding.Tenant >= 0) StepLease(holding, owner);
        }

        /// <summary>How many months a tenant stays.</summary>
        private int MonthsOfStay(int use) => _map.Uses[use].Stay;

        /// <summary>The part of units that would stand empty in the long run at the rent asked.</summary>
        public Fix EmptyAt(Holding holding, Fix rentLevel)
        {
            BuildingKind? kind = KindOf(holding);
            if (kind == null) return Fix.One;
            Fix usual = Market.Of(LotMaker.PlaceOf(holding.Lot), kind.Use).Empty;
            Fix dear = FixMath.Exp((rentLevel - Fix.One) * Fix.FromInt(10));
            if (holding.Owner is ActorId owner) dear *= TenantsStay(owner);
            return Fix.Clamp(usual * dear, Fix.Ratio(1, 100), Fix.Ratio(95, 100));
        }

        private void StepTenants(Holding holding, ActorId owner, BuildingKind kind)
        {
            int units = UnitsOf(holding), before = holding.Let;
            Fix leave = Fix.Ratio(1, MonthsOfStay(kind.Use)), ask = MarketRent(holding) / RateAt(holding) * holding.RentLevel;
            bool taller = GetsTaller(holding.Lot);
            int left = Count(before, taller ? leave * LeaveUnderCrane : leave), stay = before - left, came = 0;
            if (holding.Letting && !holding.Repairing && !holding.Renovating && !taller)
            {
                Fix empty = EmptyAt(holding, holding.RentLevel);
                came = Count(Math.Max(0, units - stay), Fix.Min(Fix.Ratio(9, 10), leave * (Fix.One - empty) / empty));
            }

            // Tenants who stay get part of the way to the new rent each month, as their leases are renewed.
            if (stay > 0) holding.LetRent += (ask - holding.LetRent) * Fix.Min(Fix.One, leave * Fix.FromInt(2));
            if (stay + came > 0) holding.LetRent = (holding.LetRent * Fix.FromInt(stay) + ask * Fix.FromInt(came)) * Fix.Ratio(1, stay + came);
            holding.Let = stay + came;
            if (left > came) Events.Add(new EstateEvent(EstateEventKind.TenantLeft, holding, owner, Money.FromCents(holding.Let)));
            else if (came > left) Events.Add(new EstateEvent(EstateEventKind.TenantCame, holding, owner, RentNow(holding)));
        }

        /// <summary>How many of a number of units something happens to this month.</summary>
        private int Count(int units, Fix chance)
        {
            if (units == 0) return 0;
            int count = 0;
            if (units <= DrawOneByOne)
            {
                for (int i = 0; i < units; i++) count += _rng.Chance(chance) ? 1 : 0;
                return count;
            }
            Fix expected = chance * Fix.FromInt(units);
            Fix drawn = expected + FixMath.Sqrt(expected * (Fix.One - chance)) * _rng.NextNormal() + Half;
            return (int)Math.Max(0, Math.Min(units, drawn.Raw / Fix.Scale));
        }

        // ---- What an owner does ----------------------------------------------------------------------------

        /// <summary>Gives the lot to a new owner. The world has already moved the money.</summary>
        public Holding HandOver(Holding holding, ActorId? to, Money paid)
        {
            holding = Keep(holding);
            bool wasAnybodys = holding.Owner == null;
            _calls.RemoveAll(item => item.Lot == holding.Lot);
            BuildingKind? kind = KindOf(holding);
            if (wasAnybodys && to != null && kind != null)
            {
                // A building that was let comes with its tenants. A single home or hall comes empty.
                Space space = Market.Of(LotMaker.PlaceOf(holding.Lot), kind.Use);
                int units = UnitsIn(kind, holding);
                holding.Let = units == 1 ? 0 : Math.Min(units, Count(units, Fix.One - space.Empty));
                holding.LetRent = MarketRent(holding) / RateAt(holding);
            }
            holding.Owner = to;
            holding.Since = _today;
            holding.Letting = kind != null && kind.Units > 1;
            holding.RentLevel = Fix.One;
            holding.Care = Care.Full;
            holding.Managed = true;
            holding.LastRent = holding.LastCosts = holding.AllRent = holding.AllCosts = Money.Zero;
            holding.Paid = paid;
            holding.Works = holding.WrittenOff = holding.LossKept = holding.Asking = holding.Offer = Money.Zero;
            holding.Loan = 0;
            holding.IsHome = holding.Repairing = holding.Painting = holding.Renovating = holding.HasOffice = holding.ByOffice = false;
            ClearUse(holding);
            holding.Herds.Clear();
            holding.HerdEarned = holding.HerdCosts = holding.HerdLoss = Money.Zero;
            holding.DaysLived = 0;
            if (to == null)
            {
                List<string> owners = _map.NationOf(CityOf(holding.Lot))?.Owners ?? _map.Owners;
                holding.OwnerName = owners[(int)_rng.NextBelow(owners.Count)] + " Partners";
                holding.Let = 0;
            }
            holding.OfferBy = 0;
            _auctions.RemoveAll(item => item.Lot == holding.Lot);
            HandedOver?.Invoke(holding.Lot);
            return holding;
        }

        /// <summary>Hears of every lot that somebody in the books got or gave away. The world sets this.</summary>
        public Action<int>? HandedOver { get; set; }

        public void StartRepairs(Holding holding, Money cost)
        {
            holding.Repairing = true;
            holding.RepairedOn = _today.AddDays(RepairDays);
            holding.Paid += cost;
        }

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            s.Group("random_abroad", _abroad.Sync);
            _today = s.Value("today", _today);
            s.Group("market", Market.Sync);
            s.List("holdings", _holdings, Holding.Sync);
            s.List("auctions", _auctions, Auction.Sync);
            s.List("leasebacks", _leasebacks, Leaseback.Sync);
            s.List("calls", _calls, OwnersCall.Sync);
            s.List("refusals", _refusals, (x, item) => new Refusal(x.Value("lot", item.Lot), x.Value("until", item.Until), x.Value("wants", item.Wants)));
            if (!s.Loading) return;
            int last = -1;
            foreach (Holding holding in _holdings)
            {
                if (holding.Lot <= last || Lots.Find(holding.Lot) == null || holding.Building < -1 || holding.Building >= _map.Buildings.Count || holding.Area < 0 || holding.ExtraFloors < 0 || holding.Extras < 0 || holding.Extras >> _map.Extras.Count != 0) throw new ArgumentException("This save has a lot that is not on the map.");
                foreach (Herd herd in holding.Herds)
                {
                    if (_map.Country == null || _map.Country.Find(herd.Kind) < 0) throw new ArgumentException("This save uses \"" + herd.Kind + "\", which this version of the game does not have.");
                    if (herd.Grown < 0 || herd.Young < 0) throw new ArgumentException("This save has a herd with fewer than no animals.");
                }
                last = holding.Lot;
            }
            foreach (Auction auction in _auctions)
            {
                if (Lots.Find(auction.Lot) == null) throw new ArgumentException("This save has an auction for a lot that is not on the map.");
            }
        }
    }

    /// <summary>An owner who turned an offer down and will not talk for a while.</summary>
    internal readonly struct Refusal
    {
        public readonly int Lot;
        public readonly GameDate Until;

        /// <summary>The price that would still do.</summary>
        public readonly Money Wants;

        public Refusal(int lot, GameDate until, Money wants)
        {
            Wants = wants;
            Lot = lot;
            Until = until;
        }
    }
}
