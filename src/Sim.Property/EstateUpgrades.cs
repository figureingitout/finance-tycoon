using System;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Property
{
    /// <summary>Making a building nicer, taller or bigger without tearing it down.</summary>
    public sealed partial class Estate
    {
        public const int Finishes = 5;

        /// <summary>The quality of each finish, from basic to the finest, and what the way up to it costs compared with the way up to the second.</summary>
        private static readonly Fix[] FinishQuality = { Fix.Ratio(85, 100), Fix.One, Fix.Ratio(112, 100), Fix.Ratio(125, 100), Fix.Ratio(140, 100) };
        private static readonly Fix[] FinishStep = { Fix.Ratio(80, 100), Fix.Ratio(85, 100), Fix.One, Fix.Ratio(120, 100), Fix.Ratio(150, 100) };

        /// <summary>A building this close below a finish counts as having it.</summary>
        private static readonly Fix NearFinish = Fix.Ratio(2, 100);

        /// <summary>Fittings cost a part of a new building, and more where space is dear, because people there expect dearer ones.</summary>
        private static readonly Fix FittingsOfBuilding = Fix.Ratio(35, 100), FittingsOfPrice = Fix.Ratio(50, 100);

        /// <summary>
        /// While floors go up, tenants pay three quarters of their rent, and twice as many as usual look for another place.
        /// </summary>
        private static readonly Fix RentUnderCrane = Fix.Ratio(75, 100), LeaveUnderCrane = Fix.FromInt(2);

        /// <summary>Whether builders put floors on top of the building on a lot right now. The world knows, because it knows the jobs.</summary>
        public Func<int, bool> GetsTaller { get; set; } = lot => false;

        /// <summary>A floor on top of an old building needs cranes, new supports and a new roof.</summary>
        private static readonly Fix FloorCosts = Fix.Ratio(115, 100);

        /// <summary>The city sells the right to build higher for this part of what it brings above its cost.</summary>
        private static readonly Fix CityPart = Fix.Ratio(75, 100), CityPartAbroad = Fix.Ratio(90, 100);

        /// <summary>The same for a garage or a gym, compared with what it adds to the value.</summary>
        private static readonly Fix ExtraOfBuilding = Fix.Ratio(45, 100), ExtraOfPrice = Fix.Ratio(60, 100);

        /// <summary>How nice a building is, from 0 for basic to 4 for the finest.</summary>
        public static int FinishOf(Holding holding)
        {
            int level = 0;
            while (level + 1 < Finishes && holding.Quality + NearFinish >= FinishQuality[level + 1]) level++;
            return level;
        }

        /// <summary>What bringing a building to a finish costs at today's prices, before a builder's own margin. It mends the building too.</summary>
        public Money FinishCost(Holding holding, int finish)
        {
            BuildingKind? kind = KindOf(holding);
            if (kind == null) return Money.Zero;
            Fix from = holding.Quality, steps = Fix.Zero;
            for (int i = 0; i <= finish; i++)
            {
                if (FinishQuality[i] <= from) continue;
                steps += (FinishQuality[i] - from) * FinishStep[i];
                from = FinishQuality[i];
            }
            Fix price = PriceOn(holding.Lot, kind);
            return Total(steps * (Market.BuildCostOf(kind, CityOf(holding.Lot)) * FittingsOfBuilding + price * FittingsOfPrice), holding.Area) + RepairCost(holding);
        }

        /// <summary>A small step takes a month or two, and going from basic to the finest over half a year.</summary>
        public static int FinishDays(Holding holding, int finish) => 10 + (int)((Fix.Max(Fix.Zero, FinishQuality[finish] - holding.Quality) * Fix.FromInt(100)).Raw / Fix.Scale);

        /// <summary>The building gets a part of the way to a finish.</summary>
        /// <param name="standing">How well the builder works. 1 is usual.</param>
        public void Improve(Holding site, int finish, Fix part, Fix standing)
        {
            Fix aim = FinishQuality[finish] + Fix.Clamp((standing - Fix.One) * Fix.Ratio(1, 10), -NearFinish, NearFinish);
            site.Quality += Fix.Max(Fix.Zero, aim - site.Quality) * part;
            site.Condition += Fix.Max(Fix.Zero, AfterRepair - site.Condition) * part;
            site.Renovating = false;
            site.Works = Money.Zero;
        }

        /// <summary>Homes, shops, offices or rooms in the building as it stands now.</summary>
        public static int UnitsIn(BuildingKind kind, Holding holding) => kind.Units == 1 ? 1 : kind.Units * (kind.Floors + holding.ExtraFloors) / kind.Floors;

        /// <summary>The floors the city still allows on top. Altogether it allows a third more than the building had, and none on halls and factories.</summary>
        public int FloorsLeft(Holding holding) =>
            KindOf(holding) is BuildingKind kind && _map.Uses[kind.Use].Id != "industry" ? Math.Max(0, (kind.Floors + 2) / 3 - holding.ExtraFloors) : 0;

        /// <summary>Square feet that a number of floors adds.</summary>
        public int FloorArea(Holding holding, int floors) => KindOf(holding) is BuildingKind kind ? (int)((long)holding.Area * floors / (kind.Floors + holding.ExtraFloors)) : 0;

        /// <summary>What floors on top cost at today's prices, before a builder's own margin.</summary>
        public Money FloorCost(Holding holding, int floors) =>
            KindOf(holding) is BuildingKind kind ? Total(Market.BuildCostOf(kind, CityOf(holding.Lot)) * FloorCosts, FloorArea(holding, floors)) : Money.Zero;

        /// <summary>What the city asks for the right to build higher.</summary>
        /// <param name="area">The new floor space.</param>
        /// <param name="cost">What builders ask for it.</param>
        public Money SpaceFee(Holding holding, int area, Money cost)
        {
            BuildingKind? kind = KindOf(holding);
            if (kind == null) return Money.Zero;
            Money worth = Total(PriceOn(holding.Lot, kind) * holding.Quality, area);
            return Money.Max(cost * Fix.Ratio(2, 100), (worth - cost) * (_map.IsAbroad(CityOf(holding.Lot)) ? CityPartAbroad : CityPart));
        }

        public int FloorDays(Holding holding, int floors) =>
            KindOf(holding) is BuildingKind kind ? kind.BuildDays * 4 / 10 + kind.BuildDays * 8 * floors / (10 * kind.Floors) : 0;

        /// <summary>The new floors are as good as the ones below, and new. Tenants who are there pay what they paid, and for more space only as their leases are renewed.</summary>
        /// <param name="planned">The floor space that was ordered. Other work may have made the building wider since. 0 works it out from the building.</param>
        public void RaiseHigher(Holding site, int floors, int planned = 0)
        {
            if (!(KindOf(site) is BuildingKind kind)) return;
            int area = site.Area, units = UnitsIn(kind, site);
            Widen(site, planned > 0 ? planned : FloorArea(site, floors));
            site.ExtraFloors += floors;
            site.Works = Money.Zero;
            site.LetRent = site.Let > 0 ? site.LetRent * Fix.Ratio(area, site.Area) * Fix.Ratio(UnitsIn(kind, site), units) : MarketRent(site) / RateAt(site);
            if (site.Let == 0 && site.UsedBy == 0 && !site.IsHome) site.Letting = kind.Units > 1;
        }

        private static void Widen(Holding site, int added)
        {
            site.Condition = (site.Condition * Fix.FromInt(site.Area) + Fix.FromInt(added)) * Fix.Ratio(1, site.Area + added);
            site.Area += added;
        }

        // ---- Things that are added once ----------------------------------------------------------------------

        public static bool HasExtra(Holding holding, int extra) => (holding.Extras >> extra & 1) != 0;

        public const string PoolId = "pool";

        /// <summary>True if this building can have it and does not yet. Some styles come with a pool.</summary>
        public bool CanAdd(Holding holding, int extra) => extra >= 0 && extra < _map.Extras.Count && !HasExtra(holding, extra) && _map.Extras[extra].Suits(holding.Building) && !(_map.Extras[extra].Id == PoolId && KindOf(holding)?.StyleAt(holding.Style)?.HasPool == true);

        private Fix Sum(Holding holding, Func<Extra, Fix> part)
        {
            Fix sum = Fix.One;
            for (int i = 0; holding.Extras >> i != 0; i++) if (HasExtra(holding, i)) sum += part(_map.Extras[i]);
            return sum;
        }

        private Fix WorthOfExtras(Holding holding) => holding.Extras == 0 ? Fix.One : Sum(holding, extra => extra.Worth);
        private Fix RentOfExtras(Holding holding) => holding.Extras == 0 ? Fix.One : Sum(holding, extra => extra.Rent);
        private Fix KeepOfExtras(Holding holding) => holding.Extras == 0 ? Fix.One : Fix.Max(Half, Sum(holding, extra => extra.Keep));

        /// <summary>The part of the building's worth that it had before anything was added.</summary>
        private Fix PlainPart(Holding holding, BuildingKind kind)
        {
            Fix whole = Fix.Ratio(kind.Floors + holding.ExtraFloors, kind.Floors) * WorthOfExtras(holding);
            for (int i = 0; holding.Extras >> i != 0; i++) if (HasExtra(holding, i)) whole *= Fix.One + _map.Extras[i].Area;
            return whole == Fix.One ? Fix.One : Fix.One / whole;
        }

        public int ComfortOfExtras(Holding holding)
        {
            int sum = 0;
            for (int i = 0; holding.Extras >> i != 0; i++) if (HasExtra(holding, i)) sum += _map.Extras[i].Comfort;
            return sum;
        }

        /// <summary>Square feet that it adds.</summary>
        public int ExtraArea(Holding holding, int extra) => (int)WideMath.MulDiv(holding.Area, _map.Extras[extra].Area.Raw, Fix.Scale);

        /// <summary>What it costs at today's prices, before a builder's own margin.</summary>
        public Money ExtraCost(Holding holding, int extra)
        {
            BuildingKind? kind = KindOf(holding);
            if (kind == null) return Money.Zero;
            Extra plan = _map.Extras[extra];
            Fix price = PriceOn(holding.Lot, kind), build = Market.BuildCostOf(kind, CityOf(holding.Lot));
            return Total(build * plan.Cost, ExtraArea(holding, extra)) + Total((build * ExtraOfBuilding + price * ExtraOfPrice) * plan.Worth * plan.Cost, holding.Area);
        }

        /// <summary>It is there now. Tenants pay for new space only as their leases are renewed.</summary>
        /// <param name="planned">The size of the building when it was ordered. Other work may have added floors since. 0 takes the size now.</param>
        public void Attach(Holding site, int extra, int planned = 0)
        {
            int before = site.Area;
            Widen(site, planned > 0 ? (int)WideMath.MulDiv(planned, _map.Extras[extra].Area.Raw, Fix.Scale) : ExtraArea(site, extra));
            site.Extras |= 1 << extra;
            site.Works = Money.Zero;
            site.LetRent = site.Let > 0 ? site.LetRent * Fix.Ratio(before, site.Area) : MarketRent(site) / RateAt(site);
        }

        /// <summary>The same building without tenants, use or offers, to see what work on it would be worth.</summary>
        public static Holding Plain(Holding holding) =>
            new Holding { Lot = holding.Lot, Building = holding.Building, Area = holding.Area, ExtraFloors = holding.ExtraFloors, Extras = holding.Extras, Style = holding.Style, Quality = holding.Quality, Condition = holding.Condition };
    }
}
