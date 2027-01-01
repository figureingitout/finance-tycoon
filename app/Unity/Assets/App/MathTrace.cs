using System;
using System.Numerics;
using Tycoon.Sim.Core;

namespace Tycoon.App
{
    /// <summary>Checks the wide arithmetic of the simulation against slow exact arithmetic, on the computer it runs on.</summary>
    public static class MathTrace
    {
        private static long Exact(long a, long b, long c)
        {
            BigInteger whole = BigInteger.DivRem(BigInteger.Abs(new BigInteger(a) * b), c, out BigInteger rest);
            int side = (rest * 2).CompareTo(new BigInteger(c));
            if (side > 0 || (side == 0 && !whole.IsEven)) whole += 1;
            return (long)((a < 0) ^ (b < 0) ? -whole : whole);
        }

        public static void Run(Action<string> log)
        {
            log("sizes " + IntPtr.Size);
            (long, long, long)[] known = { (72_150, 22_730_737_779, 1_000_000_000), (778_000, 5_784_983_725, 1_000_000_000), (5_784_983_725, 778_000, 1_000_000_000), (4_500_000, 1_000_000_000, 777_875), (1_000_000_000, 4_500_000, 777_875), (5_000_000_000, 5_000_000_000, 1_000_000_000), (12_345_678_901, 1_100_000_000, 1_000_000_000) };
            foreach ((long a, long b, long c) in known) log("  " + a + " * " + b + " / " + c + " = " + WideMath.MulDiv(a, b, c) + ", exactly " + Exact(a, b, c));
            log("  ratio " + Fix.Ratio(4_500_000, 777_875).Raw + ", times " + (Fix.FromRaw(778_000) * Fix.FromRaw(5_784_983_725)).Raw + ", money " + (Money.FromCents(778_000) * Fix.FromRaw(5_784_983_725)).Cents);
            ulong state = 88172645463325252;
            var wrong = new int[64];
            int all = 0, bad = 0;
            for (int i = 0; i < 300_000; i++)
            {
                long a = Next(ref state), b = Next(ref state), c = i % 2 == 0 ? 1_000_000_000 : Math.Max(1, Math.Abs(Next(ref state)));
                if (BigInteger.Abs(new BigInteger(a) * b) / c > long.MaxValue / 2) continue;
                all++;
                long got = WideMath.MulDiv(a, b, c);
                if (got == Exact(a, b, c)) continue;
                if (bad++ < 12) log("  WRONG " + a + " * " + b + " / " + c + " = " + got + ", exactly " + Exact(a, b, c));
            }
            log("  " + bad + " wrong of " + all);
        }

        private static long Next(ref ulong state)
        {
            state ^= state << 13;
            state ^= state >> 7;
            state ^= state << 17;
            int bits = (int)(state % 62);
            long value = (long)((state >> 2) >> bits);
            return (state & 64) == 0 ? value : -value;
        }
    }
}
