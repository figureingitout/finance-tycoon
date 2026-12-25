using System;
using System.Globalization;

namespace Tycoon.Sim.Core
{
    /// <summary>An exact amount of money in whole cents.</summary>
    public readonly struct Money : IEquatable<Money>, IComparable<Money>
    {
        public readonly long Cents;

        private Money(long cents) { Cents = cents; }

        public static readonly Money Zero = new Money(0);

        public static Money FromCents(long cents) => new Money(cents);
        public static Money FromUnits(long units) => new Money(checked(units * 100));

        public static Money operator +(Money a, Money b) => new Money(checked(a.Cents + b.Cents));
        public static Money operator -(Money a, Money b) => new Money(checked(a.Cents - b.Cents));
        public static Money operator -(Money a) => new Money(checked(-a.Cents));
        public static Money operator *(Money a, Fix rate) => new Money(WideMath.MulDiv(a.Cents, rate.Raw, Fix.Scale));
        public static bool operator <(Money a, Money b) => a.Cents < b.Cents;
        public static bool operator >(Money a, Money b) => a.Cents > b.Cents;
        public static bool operator <=(Money a, Money b) => a.Cents <= b.Cents;
        public static bool operator >=(Money a, Money b) => a.Cents >= b.Cents;
        public static bool operator ==(Money a, Money b) => a.Cents == b.Cents;
        public static bool operator !=(Money a, Money b) => a.Cents != b.Cents;

        public static Money Min(Money a, Money b) => a.Cents <= b.Cents ? a : b;
        public static Money Max(Money a, Money b) => a.Cents >= b.Cents ? a : b;

        public bool Equals(Money other) => Cents == other.Cents;
        public override bool Equals(object? obj) => obj is Money other && Equals(other);
        public override int GetHashCode() => Cents.GetHashCode();
        public int CompareTo(Money other) => Cents.CompareTo(other.Cents);

        /// <summary>For news, where nobody needs the last cent of a large sum: $3.05 trillion.</summary>
        public string Said
        {
            get
            {
                decimal dollars = Math.Abs((decimal)Cents) / 100m;
                if (dollars < 1_000_000m) return ToString();
                (decimal size, string word) = dollars >= 999_995_000_000m ? (1_000_000_000_000m, " trillion") : dollars >= 999_995_000m ? (1_000_000_000m, " billion") : (1_000_000m, " million");
                return (Cents < 0 ? "-$" : "$") + (dollars / size).ToString("#,##0.##", CultureInfo.InvariantCulture) + word;
            }
        }

        public override string ToString()
        {
            decimal units = Math.Abs((decimal)Cents) / 100m;
            return (Cents < 0 ? "-$" : "$") + units.ToString("#,##0.00", CultureInfo.InvariantCulture);
        }
    }
}
