using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Property
{
    /// <summary>What building does to a lot.</summary>
    public sealed partial class Estate
    {
        private const int SiteTries = 40;
        private static readonly Fix WornOut = Fix.Ratio(80, 100);

        /// <summary>How many buildings other clients ask one kind of builder for in a region this week.</summary>
        public int JobsThisWeek(Fix gap)
        {
            Fix chance = Fix.Clamp(Half + gap * Fix.FromInt(6), Fix.Ratio(10, 100), Fix.Ratio(90, 100));
            int count = 0;
            for (int i = 0; i < 3; i++) count += _rng.Chance(chance) ? 1 : 0;
            return count;
        }

        /// <summary>Looks for a lot where somebody outside the game would build now: empty land, or a worn building that makes room for a bigger one.</summary>
        public bool FindSite(int region, int smallest, int largest, Func<int, bool> isTaken, out Holding? site, out int building)
        {
            var cities = _map.Cities.FindAll(city => city.Region == region);
            site = null;
            building = -1;
            for (int left = cities.Count == 0 ? 0 : SiteTries; left > 0; left--)
            {
                int place = cities[(int)_rng.NextBelow(cities.Count)].First + (int)_rng.NextBelow(MapSettings.PerCity);
                IReadOnlyList<Lot> lots = Lots.In(place);
                Lot lot = lots[(int)_rng.NextBelow(lots.Count)];
                Holding holding = Of(lot);
                if (holding.Owner != null || (holding.Building >= 0 && holding.Condition > WornOut) || isTaken(lot.Number) || AuctionOf(lot.Number) != null || LeasebackOf(lot.Number) != null) continue;
                int kind = (int)_rng.NextBelow(_map.Buildings.Count);
                BuildingKind plan = _map.Buildings[kind];
                if (!MayBuild(lot, kind) || plan.Area < smallest || plan.Area > largest || plan.Area <= holding.Area) continue;
                if (Market.Of(place, plan.Use).Price * plan.Luxury < Market.BuildCostOf(plan, _map.Neighborhoods[place].City)) continue;
                site = holding;
                building = kind;
                return true;
            }
            return false;
        }

        /// <summary>The old building is gone and the work begins.</summary>
        public void ClearSite(Holding site)
        {
            if (site.Owner == null) return;
            site.Building = -1;
            site.Area = site.Let = site.ExtraFloors = site.Extras = 0;
            site.Letting = false;
            ScrapeOff(site);
        }

        /// <summary>The look and the colors go with the building.</summary>
        private static void ScrapeOff(Holding site)
        {
            site.Style = 0;
            site.Paint = site.NextPaint = default;
            site.Painting = false;
        }

        /// <summary>
        /// How a building looks that nobody in the game ordered. It follows from the lot's number and takes no random number, so that
        /// styles change nothing else. The first look stands twice as often as each of the others.
        /// </summary>
        private int StyleFor(int lot, int building)
        {
            int styles = _map.Buildings[building].Styles.Count;
            if (styles == 0) return 0;
            ulong mixed = unchecked((_seed ^ (ulong)lot) * 0x9E3779B97F4A7C15UL);
            mixed = unchecked((mixed ^ (mixed >> 29)) * 0xBF58476D1CE4E5B9UL);
            return Math.Max(0, (int)((mixed >> 33) % (ulong)(styles + 2)) - 1);
        }

        // ---- Paint -----------------------------------------------------------------------------------------

        /// <summary>What painters ask for these colors today. Only what changes is painted.</summary>
        public Money PaintPrice(Holding holding, HomePaint paint)
        {
            PaintShop shop = _map.Paints;
            Money foot = (paint.Walls == holding.Paint.Walls ? Money.Zero : shop.WallCost) + (paint.Roof == holding.Paint.Roof ? Money.Zero : shop.RoofCost) + (paint.Door == holding.Paint.Door ? Money.Zero : shop.DoorCost);
            return foot * Fix.FromInt(holding.Area) * Market.WorkLevelIn(CityOf(holding.Lot));
        }

        public void StartPainting(Holding holding, HomePaint paint, Money cost)
        {
            holding.Painting = true;
            holding.NextPaint = paint;
            holding.PaintedOn = _today.AddDays(_map.Paints.Days);
            holding.Paid += cost;
        }

        /// <summary>A client paid for a part of the work.</summary>
        /// <param name="isNew">True for a new building. Only then does something half built stand on the lot.</param>
        public void AddWorks(Holding site, Money paid, bool isNew)
        {
            if (isNew) site.Works += paid;
            site.Paid += paid;
        }

        /// <summary>A builder left. Half of what stands there is of no use to the next one.</summary>
        public void LoseWorks(Holding site) => site.Works = site.Works * Half;

        /// <summary>A new building stands on the lot.</summary>
        /// <param name="style">The look that was ordered, or -1 if the many owners outside the game choose one.</param>
        public void Raise(Holding site, int building, int area, Fix standing, int style = 0)
        {
            site = Keep(site);
            BuildingKind kind = _map.Buildings[building];
            site.Building = building;
            site.Area = area;
            site.ExtraFloors = site.Extras = 0;
            ScrapeOff(site);
            site.Style = style < 0 ? StyleFor(site.Lot, building) : style;
            site.Quality = Fix.Clamp(Fix.Ratio(102, 100) + (standing - Fix.One) * Half, Fix.Ratio(90, 100), Fix.Ratio(120, 100));
            site.Condition = Fix.One;
            site.YearBuilt = _today.Year;
            site.Works = Money.Zero;
            site.Let = 0;
            site.LetRent = MarketRent(site) / RateAt(site);
            if (site.Owner != null) site.Letting = kind.Units > 1;
        }
    }
}
