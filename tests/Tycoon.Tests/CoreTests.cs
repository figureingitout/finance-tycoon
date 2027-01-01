using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Tycoon.Sim.Core;
using Xunit;

namespace Tycoon.Tests;

public class CoreTests
{
    [Theory]
    [InlineData(5, 1, 2, 2)]     // 2.5 goes to the even 2
    [InlineData(7, 1, 2, 4)]     // 3.5 goes to the even 4
    [InlineData(-5, 1, 2, -2)]
    [InlineData(-7, 1, 2, -4)]
    [InlineData(8, 1, 3, 3)]
    [InlineData(0, 5, 7, 0)]
    [InlineData(long.MaxValue, long.MaxValue, long.MaxValue, long.MaxValue)]
    [InlineData(long.MinValue, 1, 1, long.MinValue)]
    [InlineData(long.MinValue, long.MinValue, long.MinValue, long.MinValue)]
    public void MulDiv_rounds_half_to_even(long a, long b, long c, long expected) => Assert.Equal(expected, WideMath.MulDiv(a, b, c));

    [Fact]
    public void MulDiv_matches_big_integer_math()
    {
        var random = new Random(7);
        int checkedCount = 0;
        for (int i = 0; i < 200_000; i++)
        {
            long a = random.NextInt64(long.MinValue, long.MaxValue) >> random.Next(63);
            long b = random.NextInt64(long.MinValue, long.MaxValue) >> random.Next(63);
            long c = random.NextInt64(long.MinValue, long.MaxValue) >> random.Next(63);
            if (c == 0) continue;
            BigInteger expected = RoundedDivision((BigInteger)a * b, c);
            if (expected > long.MaxValue || expected < long.MinValue)
            {
                Assert.Throws<OverflowException>(() => WideMath.MulDiv(a, b, c));
                continue;
            }
            Assert.Equal((long)expected, WideMath.MulDiv(a, b, c));
            checkedCount++;
        }
        Assert.True(checkedCount > 50_000);
    }

    private static BigInteger RoundedDivision(BigInteger top, BigInteger bottom)
    {
        if (bottom < 0) (top, bottom) = (-top, -bottom);
        BigInteger floor = BigInteger.Divide(top - ((top % bottom) + bottom) % bottom, bottom);
        BigInteger twice = (top - floor * bottom) * 2;
        return twice > bottom || (twice == bottom && !floor.IsEven) ? floor + 1 : floor;
    }

    [Fact]
    public void Products_divided_by_a_billion_and_square_roots_are_exact()
    {
        var random = new Random(5);
        for (int i = 0; i < 100_000; i++)
        {
            long a = random.NextInt64() >> random.Next(1, 62), b = random.NextInt64() >> random.Next(34, 62);
            Assert.Equal((long)RoundedDivision(new BigInteger(a) * b, Fix.Scale), WideMath.MulDiv(a, b, Fix.Scale));
            Assert.Equal((long)RoundedDivision(new BigInteger(-a) * b, Fix.Scale), WideMath.MulDiv(-a, b, Fix.Scale));

            // Small numbers have a short way of their own. Halves must still go to the even side.
            long c = random.Next(-9, 10), left = random.Next(-50, 50), right = random.Next(-50, 50);
            if (c != 0) Assert.Equal((long)RoundedDivision(new BigInteger(left) * right, c), WideMath.MulDiv(left, right, c));
            long d = random.NextInt64() >> random.Next(1, 62), e = random.NextInt64() >> random.Next(28, 62);
            BigInteger other = RoundedDivision(new BigInteger(e) * -b, d + 1);
            if (BigInteger.Abs(other) < long.MaxValue) Assert.Equal((long)other, WideMath.MulDiv(e, -b, d + 1));

            long root = FixMath.Sqrt(Fix.FromRaw(a)).Raw;
            Assert.True(BigInteger.Pow(Math.Max(0, root - 1), 2) <= new BigInteger(a) * Fix.Scale && BigInteger.Pow(root + 1, 2) >= new BigInteger(a) * Fix.Scale, $"The root of {a} came out as {root}.");
        }
    }

    [Fact]
    public void The_check_on_the_phone_finds_answers_that_were_cut_short()
    {
        Assert.Equal("", Tycoon.Service.NumberCheck.Problem());

        // What Unity made of it: the answer of a short division kept only its last 32 bits.
        Assert.StartsWith("Wrong arithmetic", Tycoon.Service.NumberCheck.Problem((a, b, c) =>
        {
            long right = WideMath.MulDiv(a, b, c);
            return Math.Abs(a) >> 32 == 0 && Math.Abs(b) >> 32 == 0 && unchecked((int)right) >= 0 ? unchecked((int)right) : right;
        }));
    }

    [Fact]
    public void MulDiv_refuses_division_by_zero() => Assert.Throws<DivideByZeroException>(() => WideMath.MulDiv(1, 1, 0));

    [Fact]
    public void Money_multiplies_by_a_rate_and_prints_cents()
    {
        Assert.Equal(Money.FromCents(4_125), Money.FromUnits(1_000) * Fix.BasisPoints(412) + Money.FromCents(5));
        Assert.Equal("-$1,234.05", Money.FromCents(-123_405).ToString());
        Assert.Throws<OverflowException>(() => Money.FromCents(long.MaxValue) + Money.FromCents(1));
    }

    [Fact]
    public void Fix_reads_decimals_exactly_or_not_at_all()
    {
        Assert.True(Fix.TryFromDecimal(0.04125m, out Fix rate));
        Assert.Equal(41_250_000, rate.Raw);
        Assert.False(Fix.TryFromDecimal(0.0000000001m, out _));
        Assert.False(Fix.TryFromDecimal(decimal.MaxValue, out _));
        Assert.Equal(Fix.BasisPoints(425), Fix.BasisPoints(430).RoundTo(Fix.BasisPoints(25)));
        Assert.Equal(Fix.BasisPoints(-25), Fix.BasisPoints(-20).RoundTo(Fix.BasisPoints(25)));
    }

    // Worked out by a separate Python version that was first checked against the published xoshiro256** numbers.
    [Fact]
    public void Random_numbers_match_an_independent_implementation()
    {
        Rng rng = Rng.ForStream(42, "macro");
        ulong[] expected = { 0xaf7205f5016e9be3, 0x0299d512388caeb7, 0x93ae4035e2fcfbbe, 0x5c843d18fb2132e3 };
        Assert.Equal(expected, Enumerable.Range(0, 4).Select(_ => rng.NextUInt64()));
    }

    [Fact]
    public void Random_streams_do_not_affect_each_other()
    {
        Assert.NotEqual(Rng.ForStream(1, "a").NextUInt64(), Rng.ForStream(1, "b").NextUInt64());
        Assert.NotEqual(Rng.ForStream(1, "a").NextUInt64(), Rng.ForStream(2, "a").NextUInt64());
    }

    [Fact]
    public void Normal_draws_have_the_right_center_and_spread()
    {
        Rng rng = Rng.ForStream(5, "test");
        double[] draws = Enumerable.Range(0, 100_000).Select(_ => (double)rng.NextNormal().ToDecimal()).ToArray();
        double mean = draws.Average();
        Assert.InRange(mean, -0.02, 0.02);
        Assert.InRange(Math.Sqrt(draws.Average(d => (d - mean) * (d - mean))), 0.98, 1.02);
    }

    [Fact]
    public void Calendar_matches_dotnet_for_two_thousand_years()
    {
        var day = new DateTime(1000, 1, 1);
        long number = (long)(day - new DateTime(1970, 1, 1)).TotalDays;
        for (; day.Year < 3000; day = day.AddDays(1), number++)
        {
            GameDate date = GameDate.FromDayNumber(number);
            if (date.Year != day.Year || date.Month != day.Month || date.Day != day.Day || date.Weekday % 7 != (int)day.DayOfWeek
                || GameDate.Of(day.Year, day.Month, day.Day).DayNumber != number)
                Assert.Fail($"Wrong on {day:yyyy-MM-dd}: got {date}");
        }
    }

    [Fact]
    public void Clock_finds_the_next_quarter_and_market_hours()
    {
        var clock = new GameClock(GameDate.Of(2027, 11, 1));
        Assert.Equal(61 * 24, clock.NextQuarterStart());
        var open = new List<int>();
        for (int i = 0; i < 7 * 24; i++)
        {
            clock.Advance();
            if (clock.IsStockMarketOpen) open.Add(clock.Hour);
        }
        Assert.Equal(5 * 6, open.Count);
        Assert.Equal((10, 15), (open.Min(), open.Max()));

        clock = new GameClock(GameDate.Of(2027, 11, 1));
        for (int i = 0; i < 9; i++) clock.Advance();
        clock.SetMinute(29);
        Assert.False(clock.IsStockMarketOpen);
        clock.SetMinute(30);
        Assert.True(clock.IsStockMarketOpen);
    }
}
