using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>A whole block of a city on which a casino stands or goes up. It was a park before.</summary>
    public sealed class CasinoGround
    {
        /// <summary>The number of the business, or 0 once its owner sold it or took it public. The building stays.</summary>
        public int Firm { get; internal set; }

        /// <summary>The kind of business, and its name.</summary>
        public string Kind { get; internal set; } = "";
        public string Name { get; internal set; } = "";
        public int Neighborhood { get; internal set; }
        public int Block { get; internal set; }

        /// <summary>Until this day it is being built.</summary>
        public GameDate Opens { get; internal set; }

        internal static CasinoGround Sync(StateSync s, CasinoGround ground)
        {
            ground ??= new CasinoGround();
            ground.Firm = s.Value("firm", ground.Firm);
            ground.Kind = s.Value("kind", ground.Kind);
            ground.Name = s.Value("name", ground.Name);
            ground.Neighborhood = s.Value("neighborhood", ground.Neighborhood);
            ground.Block = s.Value("block", ground.Block);
            ground.Opens = s.Value("opens", ground.Opens);
            return ground;
        }
    }

    /// <summary>Where casinos stand. They take blocks that were parks, so no lot of a city and no building ever gives way to one.</summary>
    public sealed partial class GameWorld
    {
        /// <summary>A business with more places than this keeps the others off the map.</summary>
        public const int MostGrounds = 60;

        private const int Middle = LotMaker.Side / 2;
        private readonly List<CasinoGround> _grounds = new List<CasinoGround>();
        private List<(int Neighborhood, int Block)>? _houses;

        /// <summary>In the order in which they were begun.</summary>
        public IReadOnlyList<CasinoGround> Grounds => _grounds;

        /// <summary>The grounds of one business, the first place of it first.</summary>
        public List<CasinoGround> GroundsOf(int firm) => _grounds.FindAll(ground => ground.Firm == firm);

        /// <summary>Where a casino of somebody else stands, or null where the world has no map.</summary>
        public (int Neighborhood, int Block)? GroundOf(CasinoPlace place)
        {
            int at = HasCasinos && HasEstate ? Settings.Casinos!.Places.IndexOf(place) : -1;
            return at < 0 || Houses()[at].Neighborhood < 0 ? ((int, int)?)null : Houses()[at];
        }

        /// <summary>They follow from the seed, so a save does not keep them.</summary>
        private List<(int Neighborhood, int Block)> Houses()
        {
            if (_houses != null) return _houses;
            var found = new List<(int Neighborhood, int Block)>();
            foreach (CasinoPlace place in Settings.Casinos!.Places) found.Add(place.City < 0 || !FreeIn(place.City, found, false, out int town, out int block) ? (-1, -1) : (town, block));
            return _houses = found;
        }

        /// <summary>The free block nearest to the middle, in the first neighborhood of the city that has one. Neighborhoods begin with the busiest.</summary>
        /// <param name="others">False for the houses of others. They were there first, so they give way to nothing.</param>
        /// <param name="near">The kind of neighborhood to look in first, or empty. After those it looks from the quietest on, so that a gift is not lost between towers.</param>
        private bool FreeIn(int city, List<(int Neighborhood, int Block)> houses, bool others, out int town, out int block, string near = "")
        {
            int first = Map.Cities[city].First;
            for (int turn = near.Length > 0 ? -MapSettings.PerCity : 0; turn < MapSettings.PerCity; turn++)
            {
                town = turn < 0 ? first + MapSettings.PerCity + turn : near.Length > 0 ? first + MapSettings.PerCity - 1 - turn : first + turn;
                if (turn < 0 && Map.Characters[Map.Neighborhoods[town].Character].Id != near) continue;
                block = -1;
                int here = town, nearest = int.MaxValue;
                var taken = new bool[LotMaker.Blocks];
                foreach (Lot lot in Estate.Lots.In(town)) if (lot.Block < taken.Length) taken[lot.Block] = true;
                foreach ((int at, int house) in houses) if (at == here) taken[house] = true;
                if (others) foreach (CasinoGround ground in _grounds) if (ground.Neighborhood == here) taken[ground.Block] = true;
                if (others) foreach (StadiumGround ground in _stadiums) if (ground.Neighborhood == here) taken[ground.Block] = true;
                if (others) foreach (NamedGift gift in _gifts) if (gift.Neighborhood == here && gift.IsOnMap) taken[gift.Block] = true;
                for (int i = 0; i < taken.Length; i++)
                {
                    int far = Math.Abs(i / LotMaker.Side - Middle) + Math.Abs(i % LotMaker.Side - Middle);
                    if (taken[i] || far >= nearest) continue;
                    nearest = far;
                    block = i;
                }
                if (block >= 0) return true;
            }
            town = block = -1;
            return false;
        }

        /// <summary>Gives every casino that somebody owns its blocks, and keeps what stands on them up to date.</summary>
        private void PlaceCasinos()
        {
            if (!HasCasinos || !HasEstate || _firms == null) return;
            foreach (CasinoGround ground in _grounds) if (ground.Firm > 0 && _firms.Find(ground.Firm) == null) ground.Firm = 0;
            foreach (Firm firm in _firms.Firms)
            {
                if (!firm.Kind.IsCasino || firm.Owner == null) continue;
                List<CasinoGround> own = GroundsOf(firm.Number);
                while (own.Count > firm.Sites + firm.Opening.Count)
                {
                    int last = own.FindLastIndex(ground => ground.Opens <= Today);
                    if (last < 0) last = own.Count - 1;
                    _grounds.Remove(own[last]);
                    own.RemoveAt(last);
                }
                while (own.Count < Math.Min(MostGrounds, firm.Sites + firm.Opening.Count) && Break(firm, own, -1)) { }
                for (int i = 0; i < own.Count; i++)
                {
                    own[i].Name = firm.Name;
                    if (i >= firm.Sites) own[i].Opens = firm.Opening[i - firm.Sites];
                }
            }
        }

        /// <summary>Takes a block for one more casino. Each next one goes to another city of the region, the largest first, as long as there is one.</summary>
        /// <param name="city">The city that the owner chose, or -1.</param>
        private bool Break(Firm firm, List<CasinoGround> own, int city)
        {
            var cities = new List<int>();
            for (int i = 0; i < Map.Cities.Count; i++) if (i != city && !Map.IsAbroad(i) && Map.Cities[i].Region == firm.Region) cities.Add(i);
            cities.Sort((a, b) => Map.Cities[a].Size != Map.Cities[b].Size ? Map.Cities[b].Size.CompareTo(Map.Cities[a].Size) : a.CompareTo(b));
            if (city >= 0) cities.Insert(0, city);
            for (int round = 0; round < 2; round++)
            {
                foreach (int i in cities)
                {
                    bool has = own.Exists(ground => Map.Neighborhoods[ground.Neighborhood].City == i);
                    if (has != (round == 1) || !FreeIn(i, Houses(), true, out int town, out int block)) continue;
                    var made = new CasinoGround { Firm = firm.Number, Kind = firm.Kind.Id, Name = firm.Name, Neighborhood = town, Block = block, Opens = firm.OwnedSince };
                    _grounds.Add(made);
                    own.Add(made);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Nothing is left of a casino that had to close, and people get their park back.</summary>
        private void ClearGrounds(Firm firm) => _grounds.RemoveAll(ground => ground.Firm == firm.Number);

        private void SyncGrounds(StateSync s)
        {
            // A save from before casinos stood anywhere gives them their places now.
            bool placed = s.Value("placed", true);
            s.List("grounds", _grounds, CasinoGround.Sync);
            if (!s.Loading) return;
            foreach (CasinoGround ground in _grounds)
            {
                if (!HasEstate || ground.Neighborhood < 0 || ground.Neighborhood >= Map.Neighborhoods.Count || Map.IsRange(ground.Neighborhood) || ground.Neighborhood >= Map.FirstAbroad || ground.Block < 0 || ground.Block >= LotMaker.Blocks || _firms?.Settings.Find(ground.Kind) == null)
                    throw new ArgumentException("This save has a casino in a place that does not exist.");
            }
            if (!placed) PlaceCasinos();
        }
    }
}
