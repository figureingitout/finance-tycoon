using System;
using System.Globalization;

namespace Tycoon.Sim.Core
{
    /// <summary>A fixed-point number with nine decimals, used for rates and indexes. 4% is 0.04.</summary>
    public readonly struct Fix : IEquatable<Fix>, IComparable<Fix>
    {
        public const long Scale = 1_000_000_000;

        public readonly long Raw;

        private Fix(long raw) { Raw = raw; }

        public static readonly Fix Zero = new Fix(0);
        public static readonly Fix One = new Fix(Scale);

        public static Fix FromRaw(long raw) => new Fix(raw);
        public static Fix FromInt(long value) => new Fix(checked(value * Scale));
        public static Fix Ratio(long numerator, long denominator) => new Fix(WideMath.MulDiv(numerator, Scale, denominator));

        /// <summary>One basis point is 0.01%.</summary>
        public static Fix BasisPoints(long basisPoints) => new Fix(checked(basisPoints * (Scale / 10_000)));

        /// <summary>Converts exactly. Fails if the value has more than nine decimals or is out of range.</summary>
        public static bool TryFromDecimal(decimal value, out Fix result)
        {
            result = Zero;
            if (value > 9_000_000_000m || value < -9_000_000_000m) return false;
            decimal scaled = value * Scale;
            if (decimal.Truncate(scaled) != scaled) return false;
            result = new Fix((long)scaled);
            return true;
        }

        public static Fix operator +(Fix a, Fix b) => new Fix(checked(a.Raw + b.Raw));
        public static Fix operator -(Fix a, Fix b) => new Fix(checked(a.Raw - b.Raw));
        public static Fix operator -(Fix a) => new Fix(checked(-a.Raw));
        public static Fix operator *(Fix a, Fix b) => new Fix(WideMath.MulDiv(a.Raw, b.Raw, Scale));
        public static Fix operator /(Fix a, Fix b) => new Fix(WideMath.MulDiv(a.Raw, Scale, b.Raw));
        public static bool operator <(Fix a, Fix b) => a.Raw < b.Raw;
        public static bool operator >(Fix a, Fix b) => a.Raw > b.Raw;
        public static bool operator <=(Fix a, Fix b) => a.Raw <= b.Raw;
        public static bool operator >=(Fix a, Fix b) => a.Raw >= b.Raw;
        public static bool operator ==(Fix a, Fix b) => a.Raw == b.Raw;
        public static bool operator !=(Fix a, Fix b) => a.Raw != b.Raw;

        public static Fix Min(Fix a, Fix b) => a.Raw <= b.Raw ? a : b;
        public static Fix Max(Fix a, Fix b) => a.Raw >= b.Raw ? a : b;
        public static Fix Clamp(Fix value, Fix low, Fix high) => Max(low, Min(high, value));

        /// <summary>Rounds to the nearest multiple of <paramref name="step"/>, half to even.</summary>
        public Fix RoundTo(Fix step)
        {
            if (step.Raw <= 0) throw new ArgumentOutOfRangeException(nameof(step));
            return new Fix(checked(WideMath.MulDiv(Raw, 1, step.Raw) * step.Raw));
        }

        public bool Equals(Fix other) => Raw == other.Raw;
        public override bool Equals(object? obj) => obj is Fix other && Equals(other);
        public override int GetHashCode() => Raw.GetHashCode();
        public int CompareTo(Fix other) => Raw.CompareTo(other.Raw);

        public decimal ToDecimal() => (decimal)Raw / Scale;
        public override string ToString() => ToDecimal().ToString("0.#########", CultureInfo.InvariantCulture);
    }
}
