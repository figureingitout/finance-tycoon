using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Property
{
    /// <summary>One piece of ground and what stood on it on the first day. It never changes; what happens to it later is in <see cref="Holding"/>.</summary>
    public sealed class Lot
    {
        public int Number;
        public int Neighborhood;

        /// <summary>Its block, counted row by row, and the first quarter of the block that it covers.</summary>
        public int Block;
        public int Corner;

        /// <summary>How many quarters of the block it covers: 1, 2 or 4.</summary>
        public int Size;

        /// <summary>The kind of building, or -1 for empty land.</summary>
        public int Building;

        /// <summary>For empty land: what others will build here, once the neighborhood has grown this much.</summary>
        public int Grows = -1;
        public Fix GrowsAt;

        /// <summary>Square feet of floor of the building that stands or will stand here.</summary>
        public int Area;

        /// <summary>How well it is built and placed, around 1.</summary>
        public Fix Quality;
        public Fix Condition;
        public int YearBuilt;

        /// <summary>True on the street behind the others: a grand street, the only place for luxury and landmark buildings, or a country road with ranches.</summary>
        public bool IsGrand => Block >= LotMaker.Blocks && Block < LotMaker.AllBlocks;

        /// <summary>True in the row of blocks between the last street and the beach.</summary>
        public bool IsShore => Block >= LotMaker.AllBlocks;

        /// <summary>True if the lot touches the sand. The others of the row lie one lot back.</summary>
        public bool IsOceanfront => IsShore && Corner + Size > 2;

        /// <summary>For ranch land outside a city: how many fields it covers across and down, its acres, and how good the grass is, around 1. Otherwise 0.</summary>
        public int Wide, Deep;
        public int Acres;
        public Fix Grass = Fix.One;

        /// <summary>What the city planned here: the kind that stands or will stand on the lot, or -1.</summary>
        public int Planned => Building >= 0 ? Building : Grows;
        public string Owner = "";
        public string Address = "";
    }

    /// <summary>
    /// Works out every lot of a neighborhood from the run's seed. The same seed always gives the same lots, so
    /// they take no room in a save.
    /// </summary>
    public sealed class LotMaker
    {
        /// <summary>A neighborhood is a square of this many blocks on each side.</summary>
        public const int Side = 7;
        public const int Blocks = Side * Side;

        /// <summary>Good neighborhoods have one more row of blocks behind the others: the grand street. Where the city ends it is a country road. Its blocks are counted after all others.</summary>
        public const int AllBlocks = Blocks + Side;

        /// <summary>Neighborhoods at the sea have a row in front of all others, along the beach. Its blocks are counted last. The numbers of a neighborhood have room for one block more.</summary>
        public const int ShoreBlocks = AllBlocks + Side;

        /// <summary>Lot numbers of the next neighborhood start this much higher.</summary>
        public const int NumbersPerPlace = 256;
        private const int Tries = 12, Homes = 0;
        private static readonly string[] CompanyWords = { " Properties", " and Sons", " Holdings", " Land Company", " Estates", " Partners" };

        private readonly MapSettings _map;
        private readonly ulong _seed;
        private readonly int _year;
        private readonly Lot[]?[] _made;

        public LotMaker(MapSettings map, ulong seed, int year)
        {
            _map = map;
            _seed = seed;
            _year = year;
            _made = new Lot[map.Neighborhoods.Count][];
        }

        /// <summary>The year the game began.</summary>
        public int FirstYear => _year;

        public static int PlaceOf(int number) => number / NumbersPerPlace;

        /// <summary>All lots of a neighborhood, by block and corner.</summary>
        public IReadOnlyList<Lot> In(int neighborhood) => _made[neighborhood] ??= Make(_map.Neighborhoods[neighborhood]);

        public Lot? Find(int number)
        {
            int place = PlaceOf(number);
            if (number < 0 || place >= _map.Neighborhoods.Count) return null;
            foreach (Lot lot in In(place))
            {
                if (lot.Number == number) return lot;
            }
            return null;
        }

        /// <summary>True if the block is a park.</summary>
        public bool IsPark(int neighborhood, int block)
        {
            foreach (Lot lot in In(neighborhood))
            {
                if (lot.Block == block) return false;
            }
            return true;
        }

        private Lot[] Make(Neighborhood place)
        {
            if (_map.IsRange(place.Index)) return MakeRange(place);
            Rng rng = Rng.ForStream(_seed, "lots:" + place.Index);
            Character character = _map.Characters[place.Character];
            List<string> names = StreetsIn(place);
            int land = _map.Buildings.Count, total = 0;
            foreach (int weight in character.Mix) total += weight;

            var streets = new string[Side + 1];
            int street = (int)rng.NextBelow(names.Count);
            for (int i = 0; i < streets.Length; i++)
            {
                // Short lists of names run out before the streets do, so one that is taken gives way to the next.
                while (System.Array.IndexOf(streets, names[street]) >= 0) street = (street + 1) % names.Count;
                streets[i] = names[street];
                street = (street + 1 + (int)rng.NextBelow(5)) % names.Count;
            }

            var parks = new List<int>();
            for (int i = 1 + (int)rng.NextBelow(3); i > 0; i--) parks.Add((int)rng.NextBelow(Blocks));
            var lots = new List<Lot>();
            for (int block = 0; block < Blocks; block++)
            {
                if (parks.Contains(block)) continue;
                for (int corner = 0; corner < 4;)
                {
                    int kind = Pick(rng, character.Mix, total, corner);
                    int size = kind == land ? LandSize(rng, corner) : _map.Buildings[kind].Size;
                    lots.Add(Describe(rng, place, character.Mix, kind, block, corner, size, streets));
                    corner += size;
                }
            }
            if (character.Grand.Count > 0) AddGrandStreet(place, character, streets, lots);
            if (place.Shore >= 0) AddShore(place, _map.Shores[place.Shore], streets, lots);
            return lots.ToArray();
        }

        private List<string> StreetsIn(Neighborhood place) => _map.NationOf(place.City)?.Streets ?? _map.Streets;
        // ---- Ranch land ------------------------------------------------------------------------------------

        /// <summary>Ranch land is a square of this many fields on each side.</summary>
        public const int Fields = 4;
        private const int LargeFields = 4, MediumFields = 2, Mediums = 3;
        private static readonly Fix ElevenTimes = Fix.Ratio(24, 10);

        /// <summary>
        /// One ranch of two by two fields, three of two fields, and six of one field. How many acres that is depends on how
        /// much land a cow needs there: where it rains a ranch is small and dear, and in the desert it is huge and cheap.
        /// </summary>
        private Lot[] MakeRange(Neighborhood place)
        {
            Rng rng = Rng.ForStream(_seed, "country:" + place.Index);
            Character character = _map.Characters[place.Character];
            Fix scale = Fix.Clamp(_map.LandOf(place.City).AcresPerCow * Fix.Ratio(1, 10), Fix.Ratio(20, 100), Fix.FromInt(3));
            int total = 0, road = 10 + (int)rng.NextBelow(80);
            foreach (int weight in character.Mix) total += weight;
            var taken = new bool[Fields * Fields];
            var lots = new List<Lot>();
            Settle((int)rng.NextBelow(Fields - 1), (int)rng.NextBelow(Fields - 1), 2, 2);
            for (int left = Mediums; left > 0;)
            {
                bool across = rng.NextBelow(2) == 0;
                int wide = across ? 2 : 1, deep = across ? 1 : 2, column = (int)rng.NextBelow(Fields - wide + 1), row = (int)rng.NextBelow(Fields - deep + 1);
                if (taken[row * Fields + column] || taken[(row + deep - 1) * Fields + column + wide - 1]) continue;
                Settle(row, column, wide, deep);
                left--;
            }
            for (int i = 0; i < taken.Length; i++) if (!taken[i]) Settle(i / Fields, i % Fields, 1, 1);
            lots.Sort((a, b) => a.Number.CompareTo(b.Number));
            return lots.ToArray();

            void Settle(int row, int column, int wide, int deep)
            {
                for (int y = row; y < row + deep; y++) for (int x = column; x < column + wide; x++) taken[y * Fields + x] = true;
                int kind = Pick(rng, character.Mix, total, 0), age = (int)(rng.NextBelow(60) + rng.NextBelow(40)), fields = wide * deep, block = row * Fields + column;
                bool isLand = kind == _map.Buildings.Count;
                int acres = AcresOf(rng, fields, scale);
                var lot = new Lot
                {
                    Number = place.Index * NumbersPerPlace + block * 4, Neighborhood = place.Index, Block = block, Size = 4, Building = isLand ? -1 : kind, Wide = wide, Deep = deep, Acres = acres,
                    Grass = Fix.Clamp(Fix.One + rng.NextNormal() * Fix.Ratio(12, 100), Fix.Ratio(75, 100), Fix.Ratio(130, 100)).RoundTo(Fix.Ratio(1, 100)),
                    Quality = QualityOf(rng.NextNormal() * Fix.Ratio(1, 10)), Condition = ConditionOf(age, rng.NextNormal() * Fix.Ratio(1, 10)), YearBuilt = _year - 1 - age,
                };
                long floor = 85 + rng.NextBelow(31);
                if (!isLand) lot.Area = (int)(_map.Buildings[kind].Area * floor / 100);
                lot.Address = (row * 2 + 1) * 1_000 + column * 200 + rng.NextBelow(90) * 2 + " County Road " + (road + row);
                string name = _map.Owners[(int)rng.NextBelow(_map.Owners.Count)];
                bool family = !isLand && rng.NextBelow(3) > 0;
                lot.Owner = family ? "The " + name + " family" : name + CompanyWords[(int)rng.NextBelow(CompanyWords.Length)];
                lots.Add(lot);
            }
        }

        /// <summary>Up to eleven times as large as the smallest with as many fields.</summary>
        private static int AcresOf(Rng rng, int fields, Fix scale)
        {
            long least = 160, spread = 85;
            if (fields == MediumFields) (least, spread) = (1_200, 75);
            if (fields == LargeFields) (least, spread) = (6_000, 75);
            Fix times = FixMath.Exp(Fix.Ratio(rng.NextBelow(1_000), 1_000) * ElevenTimes * Fix.Ratio(spread, 100));
            Fix acres = Fix.FromInt(least) * times * scale;
            long whole = acres.Raw / Fix.Scale, step = 50;
            if (whole < 1_000) step = 5;
            return (int)(whole - whole % step);
        }

        /// <summary>The grand street has its own random numbers, so the lots that were there before it stay as they were.</summary>
        private void AddGrandStreet(Neighborhood place, Character character, string[] old, List<Lot> lots)
        {
            Rng rng = Rng.ForStream(_seed, "grand street:" + place.Index), plain = Rng.ForStream(_seed, "plain street:" + place.Index);
            int chance = ChanceOfPlain(_map.LevelOf(place, Homes));
            List<string> names = StreetsIn(place);
            int street = (int)rng.NextBelow(names.Count);
            while (System.Array.IndexOf(old, names[street]) >= 0) street = (street + 1) % names.Count;
            var streets = new[] { names[street], old[0] };
            List<int> weights = WeightsIn(place, character.Grand, out int total);
            for (int block = Blocks; block < AllBlocks; block++)
            {
                for (int corner = 0; corner < 4;)
                {
                    int kind = Pick(rng, weights, total, corner);
                    int size = kind < _map.Buildings.Count ? _map.Buildings[kind].Size : Fits(4, corner) && rng.NextBelow(2) == 0 && HasSize(weights, 4) ? 4 : 2;
                    Lot lot = Describe(rng, place, weights, kind, block, corner, size, streets);
                    if (!character.IsCountry) MakePlain(plain, lot, chance);
                    lots.Add(lot);
                    corner += size;
                }
            }
        }

        /// <summary>The row along the beach has its own random numbers too, so it changes nothing in games from before there were beaches.</summary>
        private void AddShore(Neighborhood place, Shore shore, string[] old, List<Lot> lots)
        {
            Rng rng = Rng.ForStream(_seed, "shore:" + place.Index);
            var streets = new[] { old[Side], shore.Street };
            List<int> weights = WeightsIn(place, shore.Mix, out int total);
            for (int block = AllBlocks; block < ShoreBlocks; block++)
            {
                for (int corner = 0; corner < 4;)
                {
                    int kind = Pick(rng, weights, total, corner);
                    int size = kind < _map.Buildings.Count ? _map.Buildings[kind].Size : Fits(2, corner) && rng.NextBelow(2) == 0 && HasSize(weights, 2) ? 2 : 1;
                    Lot lot = Describe(rng, place, weights, kind, block, corner, size, streets);

                    // Salt and storms wear a house down, so nobody leaves one at the sea alone for long.
                    lot.Condition = Fix.Max(lot.Condition, Fix.Ratio(55, 100));
                    lots.Add(lot);
                    corner += size;
                }
            }
        }

        /// <summary>How common each kind is on a special street of a city, without those that the city is too small for.</summary>
        private List<int> WeightsIn(Neighborhood place, List<int> mix, out int total)
        {
            var weights = new List<int>();
            total = 0;
            for (int i = 0; i <= _map.Buildings.Count; i++)
            {
                bool fits = i == _map.Buildings.Count || _map.Cities[place.City].Size >= _map.Buildings[i].LeastCity;
                weights.Add(fits ? mix[i] : 0);
                total += weights[i];
            }
            return weights;
        }

        /// <summary>In percent: hardly anybody builds a mansion where homes are cheap, and in the dearest places everybody does.</summary>
        private static int ChanceOfPlain(Fix level) => (int)(Fix.Clamp((Fix.Ratio(21, 10) - level) * Fix.FromInt(58), Fix.Zero, Fix.FromInt(75)).Raw / Fix.Scale);

        /// <summary>
        /// Puts an ordinary building of the same size and use on a lot of the grand street. It draws from random numbers
        /// of its own, so all other lots stay as they were in runs from before version 0.21.1.
        /// </summary>
        private void MakePlain(Rng rng, Lot lot, int chance)
        {
            bool isPlain = rng.NextBelow(100) < chance;
            Fix better = rng.NextNormal() * Fix.Ratio(1, 10), care = rng.NextNormal() * Fix.Ratio(1, 10);
            int old = lot.Planned, plain = old < 0 ? -1 : _map.Buildings[old].Plain;
            if (!isPlain || plain < 0) return;
            if (lot.Building >= 0) lot.Building = plain;
            else lot.Grows = plain;
            lot.Area = (int)((long)lot.Area * _map.Buildings[plain].Area / _map.Buildings[old].Area);
            lot.Quality = QualityOf(better);
            lot.Condition = ConditionOf(_year - 1 - lot.YearBuilt, care);
        }

        private static Fix QualityOf(Fix better) => Fix.Clamp(Fix.One + better, Fix.Ratio(75, 100), Fix.Ratio(130, 100));

        private static Fix ConditionOf(int age, Fix care) => Fix.Clamp(Fix.Ratio(95, 100) - Fix.Ratio(age, 250) + care, Fix.Ratio(35, 100), Fix.One);

        private bool HasSize(List<int> weights, int size)
        {
            for (int i = 0; i < _map.Buildings.Count; i++)
            {
                if (weights[i] > 0 && _map.Buildings[i].Size == size) return true;
            }
            return false;
        }

        private static bool Fits(int size, int corner) => corner % size == 0;

        private int Pick(Rng rng, List<int> weights, int total, int corner)
        {
            for (int i = 0; i < Tries; i++)
            {
                long at = rng.NextBelow(total);
                int kind = 0;
                while (at >= weights[kind]) at -= weights[kind++];
                if (kind == _map.Buildings.Count || Fits(_map.Buildings[kind].Size, corner)) return kind;
            }
            return _map.Buildings.Count;
        }

        private static int LandSize(Rng rng, int corner)
        {
            long draw = rng.NextBelow(10);
            return draw < 2 && Fits(4, corner) ? 4 : draw < 5 && Fits(2, corner) ? 2 : 1;
        }

        private Lot Describe(Rng rng, Neighborhood place, List<int> weights, int kind, int block, int corner, int size, string[] streets)
        {
            bool isLand = kind == _map.Buildings.Count;
            int age = (int)(rng.NextBelow(60) + rng.NextBelow(40));
            var lot = new Lot
            {
                Number = place.Index * NumbersPerPlace + block * 4 + corner, Neighborhood = place.Index, Block = block, Corner = corner, Size = size, Building = isLand ? -1 : kind,
                Quality = QualityOf(rng.NextNormal() * Fix.Ratio(1, 10)),
                Condition = ConditionOf(age, rng.NextNormal() * Fix.Ratio(1, 10)), YearBuilt = _year - 1 - age,
            };
            if (isLand)
            {
                lot.Grows = KindFor(rng, weights, size);
                lot.GrowsAt = Fix.Ratio(103 + rng.NextBelow(150), 100);
                kind = lot.Grows;
            }
            if (kind >= 0) lot.Area = (int)(_map.Buildings[kind].Area * (85 + rng.NextBelow(31)) / 100);

            if (lot.Planned >= 0 && _map.Buildings[lot.Planned].IsGrand)
            {
                // Nobody lets a building like this go to ruin.
                lot.Quality = Fix.Max(lot.Quality, Fix.Ratio(95, 100));
                lot.Condition = Fix.Max(lot.Condition, Fix.Ratio(75, 100));
            }

            // Front lots stand on the street above the block and back lots on the one below, on the other side of it.
            int row = block >= Blocks ? 0 : block / Side, column = block % Side;
            bool front = corner < 2;
            long number = (column + 1) * 100 + corner % 2 * 50 + rng.NextBelow(20) * 2 + (front ? 2 : 1);
            string name = streets[front ? row : row + 1];
            Nation? nation = _map.NationOf(place.City);
            lot.Address = nation != null && nation.NumberAfter ? name + " " + number : number + " " + name;
            List<string> owners = nation?.Owners ?? _map.Owners;
            name = owners[(int)rng.NextBelow(owners.Count)];
            bool family = !isLand && _map.Buildings[lot.Building].Units == 1 && (block >= Blocks || _map.Buildings[lot.Building].Area < 5_000);
            lot.Owner = family ? "The " + name + " family" : name + CompanyWords[(int)rng.NextBelow(CompanyWords.Length)];
            return lot;
        }

        /// <summary>A building of exactly this size that belongs in the neighborhood, or -1.</summary>
        private int KindFor(Rng rng, List<int> weights, int size)
        {
            int total = 0;
            for (int i = 0; i < _map.Buildings.Count; i++) total += _map.Buildings[i].Size == size ? weights[i] : 0;
            if (total == 0) return -1;
            long at = rng.NextBelow(total);
            for (int i = 0; i < _map.Buildings.Count; i++)
            {
                if (_map.Buildings[i].Size != size) continue;
                if (at < weights[i]) return i;
                at -= weights[i];
            }
            return -1;
        }
    }
}
