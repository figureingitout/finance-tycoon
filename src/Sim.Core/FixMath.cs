namespace Tycoon.Sim.Core
{
    /// <summary>Functions of fixed-point numbers, worked out with whole numbers only.</summary>
    public static class FixMath
    {
        private static readonly Fix Limit = Fix.FromInt(8);
        private static readonly Fix Shrink = Fix.Ratio(1, 256);
        private static readonly Fix LnOfTwo = Fix.FromRaw(693_147_181);
        private static readonly Fix Half = Fix.Ratio(1, 2);
        private static readonly Fix Two = Fix.FromInt(2);
        private static readonly Fix Three = Fix.FromInt(3);
        private static readonly Fix Third = Fix.Ratio(1, 3);

        /// <summary>The exponential function. Inputs beyond plus or minus 8 are treated as 8.</summary>
        public static Fix Exp(Fix x)
        {
            // Shrink the input so that a short series is exact enough, then square the answer back up.
            Fix small = Fix.Clamp(x, -Limit, Limit) * Shrink;
            Fix term = Fix.One, sum = Fix.One;
            for (int i = 1; i <= 5; i++)
            {
                term = term * small * Fix.Ratio(1, i);
                sum += term;
            }
            for (int i = 0; i < 8; i++) sum *= sum;
            return sum;
        }

        /// <summary>The natural logarithm of a number above zero.</summary>
        public static Fix Ln(Fix x)
        {
            if (x <= Fix.Zero) throw new System.ArgumentOutOfRangeException(nameof(x));
            Fix whole = Fix.Zero;
            while (x > Three) { x *= Half; whole += LnOfTwo; }
            while (x < Third) { x += x; whole -= LnOfTwo; }
            Fix guess = Fix.Zero;
            for (int i = 0; i < 4; i++)
            {
                Fix now = Exp(guess);
                guess += (x - now) / (x + now) * Two;
            }
            return whole + guess;
        }

        /// <summary>The square root of a number that is zero or more.</summary>
        public static Fix Sqrt(Fix x)
        {
            if (x <= Fix.Zero) return Fix.Zero;
            Fix guess = Fix.Max(x, Fix.One);
            for (int i = 0; i < 60; i++)
            {
                Fix next = (guess + x / guess) * Fix.Ratio(1, 2);
                if (next >= guess) break;
                guess = next;
            }
            return guess;
        }
    }
}
