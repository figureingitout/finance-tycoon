using System;
using Tycoon.Sim.Core;

namespace Tycoon.Service
{
    /// <summary>
    /// Asks the game's own arithmetic a few thousand questions on the phone it runs on. What turns the game into an iPhone app
    /// once cut large answers short, which no test on another computer can see.
    /// </summary>
    public static class NumberCheck
    {
        private const int Questions = 4_000;

        /// <returns>What is wrong, or an empty text when everything is right.</returns>
        public static string Problem() => Problem(WideMath.MulDiv);

        /// <param name="multiplyAndDivide">What to ask. Only a test asks anything else than the game's own arithmetic.</param>
        public static string Problem(Func<long, long, long, long> multiplyAndDivide)
        {
            ulong state = 88172645463325252;
            for (int i = 0; i < Questions; i++)
            {
                // Products stay below what a decimal holds exactly, and every second answer is too large for 32 bits.
                long a = Next(ref state, i % 2 == 0 ? 32 : 45), b = Next(ref state, 32), c = i % 3 == 0 ? Fix.Scale : 1 + Math.Abs(Next(ref state, 30));
                decimal exact = decimal.Round((decimal)a * b / c, MidpointRounding.ToEven);
                if (Math.Abs(exact) > long.MaxValue / 4) continue;
                long got = multiplyAndDivide(a, b, c);
                if (got != (long)exact) return "Wrong arithmetic: " + a + " times " + b + " divided by " + c + " came out as " + got + ", not " + (long)exact;
            }
            return "";
        }

        private static long Next(ref ulong state, int bits)
        {
            unchecked
            {
                state ^= state << 13;
                state ^= state >> 7;
                state ^= state << 17;
            }
            long value = (long)(state >> (64 - bits + (int)(state % 7)));
            return (state & 1024) == 0 ? value : -value;
        }
    }
}
