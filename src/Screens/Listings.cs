using System.Collections.Generic;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>What a home or building for sale looks like, and the short words about it.</summary>
    internal static class Listings
    {
        /// <summary>A building below this needs work before it is let for a good price.</summary>
        private static readonly Fix NeedsRepairs = Fix.Ratio(62, 100);

        private static string Above(LotQuote lot) => "city/" + CityMap.PictureOf(lot);

        /// <summary>
        /// The photo from the street, or the picture from above for what no photo shows: a building site, and floors or a pool that were added.
        /// </summary>
        /// <param name="side">0 for the front, 1 for the corner.</param>
        public static string PhotoOf(LotQuote lot, int side = 0)
        {
            string name = CityMap.PictureOf(lot);
            if (IsPasture(lot, name)) return "photo/pasture-" + lot.Pasture;
            return HasPhoto(name) ? "photo/" + HomeColors.Change(name, picture => picture + (side == 0 ? "-a" : "-b")) : "city/" + name;
        }

        /// <summary>Empty land among ranches, where nothing is being built. The photos of other empty land show a city around it.</summary>
        private static bool IsPasture(LotQuote lot, string picture) => lot.Pasture.Length > 0 && picture.StartsWith("land-", System.StringComparison.Ordinal);

        internal static bool HasPhoto(string name) => !name.StartsWith("site", System.StringComparison.Ordinal) && !name.Contains("_tall") && !name.Contains("_wide") && !name.Contains("_pool");

        /// <summary>Every photo of a lot, with where it was taken.</summary>
        public static List<(string Name, string Where)> PhotosOf(LotQuote lot)
        {
            if (IsPasture(lot, CityMap.PictureOf(lot))) return new List<(string, string)> { (PhotoOf(lot), "From above") };
            var all = new List<(string, string)> { (PhotoOf(lot), HasPhoto(CityMap.PictureOf(lot)) ? IsOnSand(lot) ? "From the beach" : "From the street" : "From above") };
            if (HasPhoto(CityMap.PictureOf(lot)))
            {
                // Homes in a style were photographed only from the front.
                if (HomeColors.HasStyle(CityMap.PictureOf(lot))) all.Add(("city/" + CityMap.PictureOf(lot), "From above"));
                else all.Add((PhotoOf(lot, 1), IsOnSand(lot) ? "The view of the sea" : "From the corner"));
            }
            string room = lot.Worn || lot.Works >= Fix.Zero ? "" : RoomOf(lot.Building);
            if (room.Length > 0) all.Add((room, "Inside"));
            return all;
        }

        /// <summary>These two are made for the beach, and so are their photos.</summary>
        private static bool IsOnSand(LotQuote lot) => lot.Building == "beach_cottage" || lot.Building == "beach_shop";

        private static string RoomOf(string building)
        {
            switch (building)
            {
                case "apartments": return "home-studio";
                case "cottage": case "beach_cottage": case "walkup": return "home-one_bedroom";
                case "house": case "ranch_house": case "home_tower": return "home-two_bedroom";
                case "townhouse": return "home-townhouse";
                default: return "";
            }
        }

        /// <summary>One home stands on it, so people count its bedrooms.</summary>
        public static bool IsHouse(LotQuote lot) => lot.Space == "homes" && lot.Units == 1;

        /// <summary>The usual number for a home of this size.</summary>
        public static int BedroomsOf(LotQuote lot) => lot.Area <= 3_000 ? System.Math.Max(1, (lot.Area + 300) / 600) : System.Math.Min(16, 5 + (lot.Area - 3_000) / 2_700);

        /// <summary>What is let one by one in it.</summary>
        public static string UnitOf(string space) => space == "homes" ? "home" : space == "shops" ? "shop" : space == "offices" ? "office" : space == "hotels" ? "room" : "unit";

        public static string FactsOf(LotQuote lot)
        {
            if (lot.Building.Length == 0) return "Empty land, " + Words.Acres(lot.Ground) + Beach(lot);
            string size = Words.Number(lot.Area) + " sq ft";
            if (IsHouse(lot)) return (lot.StyleName.Length > 0 ? lot.StyleName + ", " : "") + Words.Count(BedroomsOf(lot), "bed") + ", " + size + ", " + Words.Acres(lot.Ground) + Beach(lot);
            return lot.Kind + (lot.Units > 1 ? ", " + Words.Count(lot.Units, UnitOf(lot.Space)) : "") + ", " + size + Beach(lot);
        }

        private static string Beach(LotQuote lot) => lot.IsOceanfront ? ", right on the beach" : lot.IsShore ? ", one lot from the beach" : "";

        /// <summary>The one thing to know about it first, or empty.</summary>
        public static string TagOf(LotQuote lot)
        {
            if (lot.Mine) return lot.IsHome ? "Your home" : "Yours";
            if (lot.HasAuction) return "Auction on " + lot.AuctionDay.Words;
            if (lot.Leaseback.Length > 0) return "The company stays";
            if (!lot.ForSale) return "Not for sale now";
            if (lot.Hurries) return "Has to sell";
            if (lot.DaysForSale == 0) return "New today";
            if (lot.PriceCut > Money.Zero) return "Price cut " + Words.Money(lot.PriceCut);
            if (lot.Building.Length > 0 && lot.Condition < NeedsRepairs) return "Needs repairs";
            return lot.DaysForSale <= 7 ? "New this week" : "";
        }

        /// <summary>How people speak of a neighborhood, by what homes in it cost against an ordinary one in the same city.</summary>
        public static string LevelWords(Fix level) =>
            level < Fix.Ratio(68, 100) ? "Rough" : level < Fix.Ratio(85, 100) ? "Modest" : level < Fix.Ratio(110, 100) ? "Average" : level < Fix.Ratio(140, 100) ? "Good" : level < Fix.Ratio(180, 100) ? "Very good" : "The best";
    }
}
