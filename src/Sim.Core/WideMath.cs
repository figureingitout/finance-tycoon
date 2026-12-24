using System;

namespace Tycoon.Sim.Core
{
    /// <summary>128-bit intermediate math with the project's single rounding rule: half to even.</summary>
    public static class WideMath
    {
        /// <summary>Returns a * b / c, rounded half to even. Throws if the result does not fit in 64 bits.</summary>
        public static long MulDiv(long a, long b, long c)
        {
            if (c == 0) throw new DivideByZeroException();
            bool negative = (a < 0) ^ (b < 0) ^ (c < 0);
            ulong divisor = Magnitude(c);
            Multiply(Magnitude(a), Magnitude(b), out ulong high, out ulong low);
            if (high >= divisor) throw new OverflowException("MulDiv result does not fit in 64 bits.");

            ulong quotient = Divide(high, low, divisor, out ulong remainder);
            ulong distanceToNext = divisor - remainder;
            if (remainder > distanceToNext || (remainder == distanceToNext && (quotient & 1) == 1))
                quotient = checked(quotient + 1);

            if (negative)
            {
                if (quotient == 1UL << 63) return long.MinValue;
                return -checked((long)quotient);
            }
            return checked((long)quotient);
        }

        private static ulong Magnitude(long value) => value >= 0 ? (ulong)value : unchecked((ulong)-value);

        private static void Multiply(ulong a, ulong b, out ulong high, out ulong low)
        {
            unchecked
            {
                ulong aLow = (uint)a, aHigh = a >> 32, bLow = (uint)b, bHigh = b >> 32;
                ulong lowLow = aLow * bLow, highLow = aHigh * bLow, lowHigh = aLow * bHigh, highHigh = aHigh * bHigh;
                ulong middle = (lowLow >> 32) + (uint)highLow + (uint)lowHigh;
                low = (middle << 32) | (uint)lowLow;
                high = highHigh + (highLow >> 32) + (lowHigh >> 32) + (middle >> 32);
            }
        }

        private static ulong Divide(ulong high, ulong low, ulong divisor, out ulong remainder)
        {
            if (high == 0)
            {
                remainder = low % divisor;
                return low / divisor;
            }
            unchecked
            {
                ulong quotient = 0;
                remainder = high;
                for (int bit = 63; bit >= 0; bit--)
                {
                    bool carry = (remainder >> 63) != 0;
                    remainder = (remainder << 1) | ((low >> bit) & 1);
                    if (carry || remainder >= divisor)
                    {
                        remainder -= divisor;
                        quotient |= 1UL << bit;
                    }
                }
                return quotient;
            }
        }
    }
}
