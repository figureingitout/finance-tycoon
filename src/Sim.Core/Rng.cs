using System;

namespace Tycoon.Sim.Core
{
    /// <summary>
    /// Seeded randomness (xoshiro256**, seeded with SplitMix64). Each system owns a named stream, so extra
    /// draws in one system never change the numbers another system sees.
    /// </summary>
    public sealed class Rng
    {
        private ulong _a, _b, _c, _d;

        private Rng(ulong seed)
        {
            _a = SplitMix(ref seed);
            _b = SplitMix(ref seed);
            _c = SplitMix(ref seed);
            _d = SplitMix(ref seed);
        }

        public static Rng ForStream(ulong worldSeed, string stream)
        {
            if (string.IsNullOrEmpty(stream)) throw new ArgumentException("A stream needs a name.", nameof(stream));
            var hash = new StateHasher();
            hash.Write(worldSeed);
            hash.Write(stream);
            return new Rng(hash.Value);
        }

        public ulong NextUInt64()
        {
            unchecked
            {
                ulong result = RotateLeft(_b * 5, 7) * 9;
                ulong t = _b << 17;
                _c ^= _a;
                _d ^= _b;
                _b ^= _c;
                _a ^= _d;
                _c ^= t;
                _d = RotateLeft(_d, 45);
                return result;
            }
        }

        /// <summary>A uniform whole number from 0 up to, but not including, <paramref name="bound"/>.</summary>
        public long NextBelow(long bound)
        {
            if (bound <= 0) throw new ArgumentOutOfRangeException(nameof(bound));
            ulong range = (ulong)bound;
            ulong limit = ulong.MaxValue - (ulong.MaxValue % range);
            ulong draw;
            do { draw = NextUInt64(); } while (draw >= limit);
            return (long)(draw % range);
        }

        /// <summary>True with the given probability, from 0 to 1.</summary>
        public bool Chance(Fix probability) => NextBelow(Fix.Scale) < probability.Raw;

        /// <summary>
        /// An approximately normal draw with mean 0 and standard deviation 1. Sums twelve uniform draws, so it
        /// needs only whole numbers and never exceeds 6 in size.
        /// </summary>
        public Fix NextNormal()
        {
            long sum = 0;
            for (int i = 0; i < 12; i++) sum += NextBelow(Fix.Scale + 1);
            return Fix.FromRaw(sum - 6 * Fix.Scale);
        }

        public void Sync(StateSync s)
        {
            _a = s.Value("a", _a);
            _b = s.Value("b", _b);
            _c = s.Value("c", _c);
            _d = s.Value("d", _d);
        }

        private static ulong RotateLeft(ulong value, int by) => (value << by) | (value >> (64 - by));

        private static ulong SplitMix(ref ulong state)
        {
            unchecked
            {
                state += 0x9E3779B97F4A7C15UL;
                ulong z = state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }
    }
}
