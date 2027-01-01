using System;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Property
{
    /// <summary>The ranch land outside the cities: what it is worth, and how many animals it feeds.</summary>
    public sealed partial class Estate
    {
        /// <summary>A small piece of land costs more for each acre than a large one: this much at 50 acres, and the usual price from 5,000 on.</summary>
        private static readonly Fix SmallLand = Fix.Ratio(160, 100);
        private static readonly Fix FewAcres = Fix.FromInt(50), ManyAcres = Fix.FromInt(5_000);

        /// <summary>How far land prices follow those of homes in the city nearby.</summary>
        private static readonly Fix CityShare = Fix.Ratio(40, 100);

        public bool IsRange(Lot lot) => _map.IsRange(lot.Neighborhood);

        /// <summary>
        /// What a building costs and brings there, compared with the streets where the city ends. Nobody pays more for a house far
        /// out than it costs to build one.
        /// </summary>
        private Fix PartOfCity(int place, BuildingKind kind)
        {
            if (!_map.IsRange(place)) return Fix.One;
            Fix price = Market.Of(place, kind.Use).Price * kind.Luxury, build = Market.BuildCostOf(kind, _map.Neighborhoods[place].City);
            return price > build ? build / price : Fix.One;
        }

        /// <summary>What a square foot of this kind of building sells for.</summary>
        private Fix FootPrice(int place, BuildingKind kind)
        {
            Fix price = Market.Of(place, kind.Use).Price * kind.Luxury;
            return _map.IsRange(place) ? Fix.Min(price, Market.BuildCostOf(kind, _map.Neighborhoods[place].City)) : price;
        }

        /// <summary>An acre of ranch land, which moves with the prices of homes nearby.</summary>
        public Money AcrePrice(Lot lot)
        {
            int city = _map.Neighborhoods[lot.Neighborhood].City;
            Fix moved = Market.Of(lot.Neighborhood, 0).Price / Market.FirstPriceOf(lot.Neighborhood, 0), near = Fix.One - CityShare + _map.Cities[city].Level * CityShare;
            Fix acres = Fix.Clamp(Fix.FromInt(lot.Acres), FewAcres, ManyAcres), large = FixMath.Ln(acres / FewAcres) / FixMath.Ln(ManyAcres / FewAcres);
            return _map.LandOf(city).Acre * (near * moved * lot.Grass * (SmallLand + (Fix.One - SmallLand) * large));
        }

        private Money RangeValue(Lot lot) => Rounded(AcrePrice(lot) * Fix.FromInt(lot.Acres));

        private Money RangeWorth(Holding holding, Lot lot)
        {
            Money land = RangeValue(lot);
            BuildingKind? kind = KindOf(holding);
            return kind == null ? land + holding.Works * Fix.Ratio(9, 10) : land + Total(FootPrice(lot.Neighborhood, kind), holding.Area) * GradeOf(holding) * WorthOfExtras(holding);
        }

        /// <summary>How many cows the land feeds all year. Other animals count as more or less than one. Zero where no animals may graze.</summary>
        public Fix RoomFor(Lot lot)
        {
            Neighborhood place = _map.Neighborhoods[lot.Neighborhood];

            // Animals are kept at home only.
            if (_map.Country == null || _map.IsAbroad(place.City)) return Fix.Zero;
            Fix acres = Fix.FromInt(lot.Acres);
            if (!IsRange(lot))
            {
                // The ranches on the country roads of the cities have room for a few.
                if (!lot.IsGrand || !_map.Characters[place.Character].IsCountry) return Fix.Zero;
                acres = Fix.Ratio(SquareFeetOf(lot), SquareFeetInAcre);
            }
            Fix room = acres * lot.Grass / _map.LandOf(place.City).AcresPerCow;
            return room < Fix.One ? Fix.Zero : Fix.FromInt(room.Raw / Fix.Scale);
        }

        /// <summary>How much of that the animals on a lot need. Young ones stay with their mothers and count for nothing.</summary>
        public Fix RoomTaken(Holding holding)
        {
            Fix taken = Fix.Zero;
            foreach (Herd herd in holding.Herds) taken += Livestock(herd).Room * Fix.FromInt(herd.Grown);
            return taken;
        }

        public LivestockKind Livestock(Herd herd) => _map.Country!.Livestock[Math.Max(0, _map.Country.Find(herd.Kind))];
    }
}
