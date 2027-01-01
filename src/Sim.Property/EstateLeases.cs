using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Property
{
    /// <summary>A listed company wants to sell the building it works in and rent it from the buyer.</summary>
    public sealed class Leaseback
    {
        public int Lot;
        public int Tenant;
        public string Name = "";
        public Money Price;

        /// <summary>The first year's rent. It rises every January.</summary>
        public Money Rent;
        public int Years;
        public GameDate Until;

        internal static Leaseback Sync(StateSync s, Leaseback item)
        {
            item ??= new Leaseback();
            item.Lot = s.Value("lot", item.Lot);
            item.Tenant = s.Value("tenant", item.Tenant);
            item.Name = s.Value("name", item.Name);
            item.Price = s.Value("price", item.Price);
            item.Rent = s.Value("rent", item.Rent);
            item.Years = s.Value("years", item.Years);
            item.Until = s.Value("until", item.Until);
            return item;
        }
    }

    /// <summary>Buildings that the owner's business or a listed company fills.</summary>
    public sealed partial class Estate
    {
        public const int ForStorage = -1;
        private const int LeasebackDays = 45;
        private const int MostLeasebacks = 6;

        /// <summary>A leased building's rent rises this much every January.</summary>
        public static readonly Fix LeaseStep = Fix.Ratio(2, 100);

        /// <summary>Kilograms that one square foot of a hall holds in high racks.</summary>
        public const int KilogramsPerFoot = 250;
        private static readonly Fix YearsThatCount = Fix.Ratio(1, 12);
        private readonly List<Leaseback> _leasebacks = new List<Leaseback>();

        public IReadOnlyList<Leaseback> Leasebacks => _leasebacks;
        public Leaseback? LeasebackOf(int lot) => _leasebacks.Find(item => item.Lot == lot);

        /// <summary>What a business pays its own landlord for this building in a month. The world knows the business.</summary>
        public Func<Holding, Money> RentFromOwn { get; set; } = holding => Money.Zero;

        /// <summary>Buyers of a leased building pay for the rent that is sure to come, and for the building when the lease ends.</summary>
        private Money LeasedValue(Holding holding, Money empty, BuildingKind kind)
        {
            Fix part = Fix.Clamp(Fix.FromInt(Math.Max(0, holding.LeaseUntil.DayNumber - _today.DayNumber)) * Fix.Ratio(1, 365) * YearsThatCount, Fix.Zero, Fix.One);
            Money lasting = holding.LeaseRent * (Fix.One / (Market.WantedYield(kind.Use, CityOf(holding.Lot)) + Fix.Ratio(5, 1_000)));
            return lasting * part + empty * (Fix.One - part);
        }

        private void StepLease(Holding holding, ActorId owner)
        {
            if (_today >= holding.LeaseUntil)
            {
                Events.Add(new EstateEvent(EstateEventKind.LeaseEnded, holding, owner, holding.LeaseRent, holding.Paid, Money.FromCents(holding.Tenant)));
                ClearUse(holding);
                holding.Let = 0;
            }
            else if (_today.Month == 1) holding.LeaseRent += holding.LeaseRent * LeaseStep;
        }

        private static void ClearUse(Holding holding)
        {
            holding.UsedBy = 0;
            holding.Tenant = -1;
            holding.TenantName = "";
            holding.LeaseRent = Money.Zero;
        }

        /// <summary>Gives a building to the owner's own business or goods, or back to tenants with 0.</summary>
        public void UseFor(Holding holding, int use)
        {
            holding.UsedBy = use;
            holding.Letting = false;
            holding.Let = use == 0 ? 0 : UnitsIn(KindOf(holding)!, holding);
        }

        /// <summary>The company that sold the building stays as its tenant.</summary>
        public void BeginLease(Holding holding, Leaseback deal)
        {
            holding.Tenant = deal.Tenant;
            holding.TenantName = deal.Name;
            holding.LeaseRent = deal.Rent;
            holding.LeaseUntil = _today.AddDays(deal.Years * 365 + deal.Years / 4);
            holding.Letting = false;
            holding.Let = UnitsIn(KindOf(holding)!, holding);
            _leasebacks.Remove(deal);
        }

        /// <summary>A company is gone: its buildings stand empty, or another company takes them over.</summary>
        public void MoveTenant(int from, int to, string name)
        {
            _leasebacks.RemoveAll(item => item.Tenant == from);
            foreach (Holding holding in _holdings)
            {
                if (holding.Tenant != from) continue;
                if (to >= 0)
                {
                    holding.Tenant = to;
                    holding.TenantName = name;
                    continue;
                }
                ClearUse(holding);
                holding.Let = 0;
            }
        }

        /// <summary>Kilograms that fit in a person's own halls in a region.</summary>
        public long HallRoom(ActorId owner, int region)
        {
            long total = 0;
            foreach (Holding holding in _holdings)
            {
                if (holding.UsedBy == ForStorage && holding.Owner == owner && _map.Cities[_map.Neighborhoods[LotMaker.PlaceOf(holding.Lot)].City].Region == region) total += (long)holding.Area * KilogramsPerFoot;
            }
            return total;
        }

        /// <summary>A company looks for a buyer for a building at home. Weak companies offer more rent for the same money.</summary>
        /// <param name="extra">What buyers want above the usual yield for the risk that this company fails.</param>
        public Leaseback? OfferLeaseback(int tenant, string name, Fix extra, Money most, Func<int, bool> isTaken)
        {
            _leasebacks.RemoveAll(item => _today >= item.Until);
            if (_leasebacks.Count >= MostLeasebacks) return null;
            for (int left = SiteTries; left > 0; left--)
            {
                IReadOnlyList<Lot> lots = Lots.In((int)_rng.NextBelow(_map.HomeNeighborhoods));
                Holding holding = Of(lots[(int)_rng.NextBelow(lots.Count)]);
                BuildingKind? kind = KindOf(holding);
                if (kind == null || holding.Owner != null || kind.Use == 0 || !(kind.Units == 1 || kind.Area >= 50_000) || isTaken(holding.Lot) || AuctionOf(holding.Lot) != null || LeasebackOf(holding.Lot) != null) continue;
                Money value = ValueOf(holding);
                if (value > most) continue;
                Money price = Rounded(value * Fix.Ratio(96 + _rng.NextBelow(9), 100));
                Fix yield = Market.WantedYield(kind.Use, CityOf(holding.Lot)) + Fix.Ratio(5, 1_000) + extra + Fix.Ratio(_rng.NextBelow(9), 1_000);
                var deal = new Leaseback { Lot = holding.Lot, Tenant = tenant, Name = name, Price = price, Rent = Rounded(price * yield), Years = 8 + (int)_rng.NextBelow(9), Until = _today.AddDays(LeasebackDays) };
                _leasebacks.Add(deal);
                return deal;
            }
            return null;
        }
    }
}
