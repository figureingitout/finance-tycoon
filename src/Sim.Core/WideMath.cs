using System;

namespace Tycoon.Sim.Core
{
    /// <summary>128-bit intermediate math with the project's single rounding rule: half to even.</summary>
    public static class WideMath
    {
        /// <summary>Returns a * b / c, rounded half to even. Throws if the result does not fit in 64 bits.</summary>
        public static long MulDiv(long a, long b, long c)
        {
            // Most numbers are small enough for the product to fit in 64 bits. This is half of all the work of a game, so it is kept short.
            unchecked
            {
                long signA = a >> 63, signB = b >> 63;
                ulong first = (ulong)((a ^ signA) - signA), second = (ulong)((b ^ signB) - signB);
                if ((first | second) >> 32 == 0 && c > 0)
                {
                    ulong product = first * second, by = (ulong)c, whole;

                    // Never write this as one line with a question mark. What turns the game into an iPhone app then keeps only
                    // the last 32 bits of the answer, and large amounts of money come out far too small.
                    if (by == Billion) whole = product / Billion;
                    else whole = product / by;
                    ulong rest = product - whole * by, missing = by - rest;
                    if (whole >> 62 == 0)
                    {
                        if (rest > missing || (rest == missing && (whole & 1) == 1)) whole++;
                        long sign = signA ^ signB;
                        return ((long)whole ^ sign) - sign;
                    }
                }
            }
            return MulDivWide(a, b, c);
        }

        private static long MulDivWide(long a, long b, long c)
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

        private const ulong Billion = 1_000_000_000;

        private static ulong Divide(ulong high, ulong low, ulong divisor, out ulong remainder)
        {
            unchecked
            {
                if (divisor == Billion)
                {
                    // The same as below. A compiler divides much faster by a number that it knows.
                    if (high == 0)
                    {
                        ulong whole = low / Billion;
                        remainder = low - whole * Billion;
                        return whole;
                    }
                    ulong top32 = (high << 32) | (low >> 32), one = top32 / Billion;
                    ulong rest32 = ((top32 - one * Billion) << 32) | (uint)low, two = rest32 / Billion;
                    remainder = rest32 - two * Billion;
                    return (one << 32) | two;
                }
                if (high == 0)
                {
                    ulong whole = low / divisor;
                    remainder = low - whole * divisor;
                    return whole;
                }
                if (divisor >> 32 == 0)
                {
                    // A divisor of one digit. Two steps of short division do it.
                    ulong upper = (high << 32) | (low >> 32), lower = ((upper % divisor) << 32) | (uint)low;
                    ulong digit = lower / divisor;
                    remainder = lower - digit * divisor;
                    return (upper / divisor << 32) | digit;
                }

                // Long division with 32-bit digits, as on paper. The divisor is shifted so that its top bit is set,
                // which keeps each guessed digit at most two too high. The caller makes sure that high < divisor.
                int shift = 0;
                for (int step = 16; step > 0; step >>= 1)
                {
                    if ((divisor << shift) >> (64 - step) == 0) shift += step;
                }
                ulong d = divisor << shift, dHigh = d >> 32, dLow = (uint)d;
                ulong top = shift == 0 ? high : (high << shift) | (low >> (64 - shift)), rest = low << shift;
                ulong first = Digit(ref top, rest >> 32, d, dHigh, dLow);
                ulong second = Digit(ref top, (uint)rest, d, dHigh, dLow);
                remainder = top >> shift;
                return (first << 32) | second;
            }
        }

        /// <summary>One digit of the answer. Leaves what remains in <paramref name="top"/>.</summary>
        private static ulong Digit(ref ulong top, ulong next, ulong d, ulong dHigh, ulong dLow)
        {
            unchecked
            {
                ulong digit = top / dHigh, left = top - digit * dHigh;
                while (digit >> 32 != 0 || digit * dLow > ((left << 32) | next))
                {
                    digit--;
                    left += dHigh;
                    if (left >> 32 != 0) break;
                }
                top = ((top << 32) | next) - digit * d;
                return digit;
            }
        }
    }
}
