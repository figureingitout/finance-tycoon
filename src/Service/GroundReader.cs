using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Casinos, stadiums, and the buildings that the player gave, on the map. They look like lots, but nobody can buy one there.</summary>
    internal static class GroundReader
    {
        /// <summary>The start of the ID of a building whose owner is somebody else now.</summary>
        public const string Old = "old-";

        internal static readonly Fix AlmostDone = Fix.Ratio(99, 100);

        private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

        /// <summary>A park has no lots, so the numbers of its block are free.</summary>
        internal static int NumberOf(int town, int block) => town * LotMaker.NumbersPerPlace + block * 4;

        /// <summary>What stands in one neighborhood: first the houses of others, then those that players built, then stadiums.</summary>
        public static void AddTo(GameWorld world, int town, List<LotQuote> casinos)
        {
            if (!world.HasEstate) return;
            if (world.HasCasinos) AddCasinos(world, town, casinos);
            if (world.HasGiving) AddGifts(world, town, casinos);
            if (!world.HasGiants) return;
            foreach (StadiumGround ground in world.Stadiums)
            {
                if (ground.Neighborhood != town || !(world.Settings.Giants!.League.Find(ground.Sport) is Sport sport)) continue;
                Giant? team = Find(world, ground.Giant);
                LotQuote lot = Put(world, town, ground.Block, "", ground.Name, (ground.IsOpen ? "S" : "Building site of a s") + "tadium for " + sport.Name.ToLowerInvariant());
                lot.Building = "stadium_" + PictureOf(sport);
                lot.Stadium = sport.Id;
                lot.Mine = team?.Owner == world.Player;
                lot.Giant = lot.Mine ? ground.Giant : 0;
                lot.HasGame = ground.IsOpen && world.Today.Weekday >= 5 && (team?.Team != null ? team.Team.Week >= 0 : IsSeason(sport, world.Today));
                if (!ground.IsOpen) lot.Works = team == null ? Fix.Zero : Fix.Min(AlmostDone, team.Done);
                casinos.Add(lot);
            }
        }

        private static bool IsSeason(Sport sport, GameDate today) => (today.Month - sport.StartMonth + 12) % 12 * 52 / 12 < sport.Weeks;

        private static string PictureOf(Sport sport) => sport.Ground == "an arena" ? "arena" : sport.Ground == "a ballpark" ? "ballpark" : "bowl";

        private static Giant? Find(GameWorld world, int number)
        {
            foreach (Giant giant in world.Giants) if (giant.Number == number) return giant;
            return null;
        }

        private static void AddCasinos(GameWorld world, int town, List<LotQuote> casinos)
        {
            foreach (CasinoPlace place in world.Settings.Casinos!.Places)
            {
                if (!(world.GroundOf(place) is (int Neighborhood, int Block) at) || at.Neighborhood != town) continue;
                LotQuote lot = Put(world, town, at.Block, place.Id, place.Name, place.Kind);
                lot.Casino = place.Id;
                casinos.Add(lot);
            }
            foreach (CasinoGround ground in world.Grounds)
            {
                if (ground.Neighborhood != town || !(world.Firms.Settings.Find(ground.Kind) is FirmKind kind)) continue;
                LotQuote lot = Put(world, town, ground.Block, ground.Kind, ground.Name, kind.Name);
                lot.Mine = ground.Firm > 0 && world.Firms.Find(ground.Firm)?.Owner == world.Player;
                lot.Casino = lot.Mine ? CasinoReader.Own + Text(ground.Firm) : Old + Text(lot.Number);
                lot.Ready = ground.Opens;
                long left = Math.Max(0, ground.Opens.DayNumber - world.Today.DayNumber);
                bool isOpen = left == 0 && (ground.Firm == 0 || world.Firms.Find(ground.Firm) is Firm firm && world.GroundsOf(ground.Firm).IndexOf(ground) < firm.Sites);
                if (!isOpen) lot.Works = Fix.Clamp(Fix.One - Fix.Ratio(left, Math.Max(1, kind.DaysToOpen)), Fix.Zero, AlmostDone);
                casinos.Add(lot);
            }
        }

        /// <summary>A hospital, school or library that carries a name the player chose.</summary>
        private static void AddGifts(GameWorld world, int town, List<LotQuote> found)
        {
            foreach (NamedGift gift in world.NamedGifts)
            {
                if (gift.Neighborhood != town || !gift.IsOnMap) continue;
                LotQuote lot = Put(world, town, gift.Block, gift.Cause, world.SignOf(gift), world.CauseOf(gift).Name, "giving_");
                lot.Sign = RunRecord.Letters(gift.Name);
                lot.Mine = gift.Giver == world.Player;
                lot.Casino = GivingReader.Gift + Text(gift.Number);
                lot.Ready = gift.Opens;
                if (!gift.IsOpen) lot.Works = GivingReader.DoneOf(world, gift);
                found.Add(lot);
            }
        }

        /// <summary>Where each dealer stands in the block: the corner, and how many lots wide.</summary>
        private static readonly (string Id, int Corner, int Size)[] Dealers = { ("bikedealer", 0, 1), ("jeweler", 1, 1), ("cardealer", 2, 2) };

        /// <summary>The dealers of a city, if they are in this neighborhood. Nobody can buy these buildings.</summary>
        public static void AddDealers(GameWorld world, int town, List<LotQuote> dealers)
        {
            if (!world.HasThings || !world.HasEstate || DealersIn(world, world.Estate.Map.Neighborhoods[town].City) is not (int Neighborhood, int Block) at || at.Neighborhood != town) return;
            foreach ((string id, int corner, int size) in Dealers)
            {
                if (!(world.Settings.Things!.Dealers.Find(one => one.Id == id) is DealerKind dealer)) continue;
                LotQuote lot = Put(world, town, at.Block, "", dealer.Name, dealer.Sells);
                (lot.Number, lot.Corner, lot.Size, lot.Building, lot.Dealer) = (lot.Number + corner, corner, size, "dealer_" + id, id);
                dealers.Add(lot);
            }
        }

        /// <summary>The number of the lot where a dealer stands in a city, or -1.</summary>
        public static int DealerIn(GameWorld world, int city, string dealer)
        {
            if (!world.HasEstate || city < 0 || !(DealersIn(world, city) is (int Neighborhood, int Block) at)) return -1;
            foreach ((string id, int corner, _) in Dealers) if (id == dealer) return NumberOf(at.Neighborhood, at.Block) + corner;
            return -1;
        }

        /// <summary>The park farthest from the middle, in the first neighborhood of the city that has one left. Casinos take those near the middle first.</summary>
        public static (int Neighborhood, int Block)? DealersIn(GameWorld world, int city)
        {
            MapSettings map = world.Estate.Map;
            int first = map.Cities[city].First;
            for (int town = first; town < first + MapSettings.PerCity; town++)
            {
                var casinos = new List<LotQuote>();
                AddTo(world, town, casinos);
                int found = -1, farthest = -1;
                for (int block = 0; block < LotMaker.Blocks; block++)
                {
                    int x = block % LotMaker.Side - LotMaker.Side / 2, y = block / LotMaker.Side - LotMaker.Side / 2, far = x * x + y * y;
                    if (far <= farthest || casinos.Exists(casino => casino.Block == block) || !world.Estate.Lots.IsPark(town, block)) continue;
                    (found, farthest) = (block, far);
                }
                if (found >= 0) return (town, found);
            }
            return null;
        }

        private static LotQuote Put(GameWorld world, int town, int block, string picture, string name, string kind, string sort = "casino_")
        {
            MapSettings map = world.Estate.Map;
            int city = map.Neighborhoods[town].City;
            string sign = name.StartsWith("The ", StringComparison.Ordinal) ? name.Substring(4) : name;
            return new LotQuote
            {
                Number = NumberOf(town, block), Address = name, Kind = kind, Sign = RunRecord.Letters(sign), Town = map.Neighborhoods[town].Name, City = map.PlaceName(city), CityIndex = city, State = map.Cities[city].State,
                Block = block, Size = 4, Building = sort + picture,
            };
        }

        /// <summary>Tells where a casino stands that can be visited.</summary>
        public static void Place(GameWorld world, CasinoView view, CasinoPlace? place)
        {
            (int Neighborhood, int Block)? at = place != null ? world.GroundOf(place) : null;
            if (place == null && world.GroundsOf(view.Firm) is List<CasinoGround> all && all.Count > 0) at = (all[0].Neighborhood, all[0].Block);
            if (!(at is (int Neighborhood, int Block) ground)) return;
            MapSettings map = world.Estate.Map;
            view.Lot = NumberOf(ground.Neighborhood, ground.Block);
            view.Town = map.Neighborhoods[ground.Neighborhood].Name;
            view.City = map.PlaceName(map.Neighborhoods[ground.Neighborhood].City);
        }

        /// <summary>Every place of one business that is on the map.</summary>
        public static List<LotQuote> Of(GameWorld world, int firm)
        {
            var found = new List<LotQuote>();
            foreach (CasinoGround ground in world.GroundsOf(firm))
            {
                var there = new List<LotQuote>();
                AddTo(world, ground.Neighborhood, there);
                found.Add(there.Find(lot => lot.Block == ground.Block)!);
            }
            return found;
        }
    }
}
