using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Builds what screens show about ranch land and animals. Never changes the world.</summary>
    internal static class RanchReader
    {
        private const int Spring = 4, Fall = 10;

        public static RangeView? Range(GameWorld world, int place)
        {
            Estate estate = world.Estate;
            if (!estate.Map.IsRange(place)) return null;
            StateLand land = estate.Map.LandOf(estate.Map.Neighborhoods[place].City);
            var view = new RangeView { Look = land.Look, AcresPerCow = land.AcresPerCow };
            long acres = 0;
            Money worth = Money.Zero;
            foreach (Lot lot in estate.Lots.In(place))
            {
                Holding holding = estate.Of(lot);
                view.Ranches++;
                acres += lot.Acres;
                worth += estate.AcrePrice(lot) * Fix.FromInt(lot.Acres);
                if (holding.Owner == null && !world.IsWorkedOn(lot.Number) && (estate.AuctionOf(lot.Number) != null || estate.ListingOf(holding).ForSale)) view.ForSale++;
            }
            if (acres > 0) view.Acre = Money.FromCents(worth.Cents / acres);
            return view;
        }

        /// <summary>What grazes on a lot. The player's animals are real. Those of other owners are only there to be seen.</summary>
        public static void AddGrazing(GameWorld world, Lot lot, Holding holding, List<GrazingView> found)
        {
            if (!world.HasAnimals) return;
            Estate estate = world.Estate;
            foreach (Herd herd in holding.Herds) found.Add(Grazing(estate.Livestock(herd), herd.Grown, herd.Young));
            if (holding.Owner != null || holding.Building < 0 || !estate.IsRange(lot) || world.IsWorkedOn(lot.Number)) return;
            Fix room = estate.RoomFor(lot);
            if (room < Fix.One) return;
            Rng rng = Rng.ForStream(world.Seed, "grazing:" + lot.Number);
            CountrySettings country = estate.Map.Country!;
            LandLook look = estate.Map.LandOf(estate.Map.Neighborhoods[lot.Neighborhood].City).Look;
            int kinds = rng.NextBelow(4) == 0 ? 2 : 1, last = -1;
            for (int i = 0; i < kinds; i++)
            {
                int kind = PickKind(country, look, (int)rng.NextBelow(100));
                int grown = (int)((room / country.Livestock[kind].Room * Fix.Ratio(40 + rng.NextBelow(50), 100 * kinds)).Raw / Fix.Scale);
                if (kind == last || grown < 1) continue;
                last = kind;
                bool hasYoung = world.Today.Month >= Spring && world.Today.Month < Fall;
                int young = 0;
                if (hasYoung) young = (int)((country.Livestock[kind].Born * Fix.FromInt(grown)).Raw / Fix.Scale);
                found.Add(Grazing(country.Livestock[kind], grown, young));
            }
        }

        /// <summary>Mostly cattle, and bison only where there are open plains.</summary>
        private static int PickKind(CountrySettings country, LandLook look, int roll)
        {
            string id = roll < 56 ? "cattle" : roll < 70 ? "horses" : roll < 82 ? "sheep" : roll < 90 ? "goats" : look == LandLook.Green ? "cattle" : "bison";
            return Math.Max(0, country.Find(id));
        }

        private static GrazingView Grazing(LivestockKind kind, int grown, int young)
        {
            var view = new GrazingView { Kind = kind.Id, Grown = grown, Young = young };
            view.Looks.AddRange(kind.Looks);
            return view;
        }

        /// <summary>The animals of a lot with everything one can do there, or null where nothing may graze.</summary>
        public static RanchView? One(GameWorld world, Lot lot, Holding holding)
        {
            if (!world.HasAnimals) return null;
            Estate estate = world.Estate;
            Fix room = estate.RoomFor(lot);
            if (room <= Fix.Zero) return null;
            CountrySettings country = estate.Map.Country!;
            var view = new RanchView { Room = room, Taken = estate.RoomTaken(holding), Care = world.MonthlyCare(holding), Hay = world.MonthlyHay(holding), HayEach = world.HayNow, Earned = holding.HerdEarned, Costs = holding.HerdCosts, Worth = world.AnimalsWorth(holding) };
            foreach (LivestockKind kind in country.Livestock)
            {
                Herd? herd = holding.Herds.Find(item => item.Kind == kind.Id);
                Money youngSale = world.YoungPriceOf(kind) * (Fix.One - country.MarketFee), keep = world.KeepOf(kind);
                Fix left = Fix.Max(Fix.Zero, room - view.Taken) / kind.Room;
                int fits = world.RoomLeft(holding, kind);
                view.Animals.Add(new AnimalView
                {
                    Id = kind.Id, Name = kind.Name, One = kind.One, Many = kind.Many, Youngs = kind.Youngs, About = kind.About, Look = kind.Looks[0], Cost = world.CostOfAnimals(kind, 1), Sale = world.SaleOfAnimals(kind, 1), Away = world.AnimalPriceNow(kind) - Fix.One,
                    YoungSale = youngSale, Born = kind.Born, Keep = keep, Profit = youngSale * kind.Born - keep, Room = kind.Room, Fits = fits, Fed = (int)Math.Min(fits, left.Raw / Fix.Scale),
                    Grown = herd?.Grown ?? 0, Young = herd?.Young ?? 0, Paid = herd?.Paid ?? Money.Zero, Worth = herd == null ? Money.Zero : world.WorthOf(herd), Grow = herd?.Grow ?? false,
                });
            }
            return view;
        }
    }
}
