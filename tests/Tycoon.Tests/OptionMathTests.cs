using System;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Xunit;

namespace Tycoon.Tests;

/// <summary>What the right to buy or sell a share is worth.</summary>
public class OptionMathTests
{
    private static Fix F(double x) => Fix.FromRaw((long)Math.Round(x * Fix.Scale));
    private static double D(Fix x) => (double)x.Raw / Fix.Scale;

    /// <summary>The same formula with ordinary numbers, slow and exact.</summary>
    private static double Exact(bool call, double price, double strike, double swing, double interest)
    {
        double d1 = (Math.Log(price / strike) + interest) / swing + swing / 2, d2 = d1 - swing;
        double worth = price * Below(d1) - strike * Math.Exp(-interest) * Below(d2);
        return call ? worth : worth - price + strike * Math.Exp(-interest);
    }

    private static double Below(double x)
    {
        // The area under the curve in thin slices.
        if (x < -9) return 0;
        const int slices = 4_000;
        double from = -9, step = (Math.Min(x, 9) - from) / slices, sum = 0;
        for (int i = 0; i <= slices; i++) sum += (i == 0 || i == slices ? 1 : i % 2 == 1 ? 4 : 2) * Math.Exp(-(from + i * step) * (from + i * step) / 2);
        return sum * step / 3 / Math.Sqrt(2 * Math.PI);
    }

    [Fact]
    public void The_bell_curve_is_exact_enough()
    {
        for (double x = -6.5; x <= 6.5; x += 0.137) Assert.InRange(D(OptionMath.Normal(F(x))) - Below(x), -1e-7, 1e-7);
        for (double x = -7; x < 7; x += 0.01) Assert.True(OptionMath.Normal(F(x + 0.01)) >= OptionMath.Normal(F(x)));
        Assert.Equal(Fix.One, OptionMath.Normal(F(1.3)) + OptionMath.Normal(F(-1.3)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Values_agree_with_the_well_known_formula(bool call)
    {
        // The example that every textbook has: price 100, strike 100, 20% a year, 5% interest, one year.
        Assert.InRange(OptionMath.AtTheEnd(call, 1_000_000, 1_000_000, new SwingAhead(F(0.2)), F(0.05)).Price, call ? 104_495 : 55_725, call ? 104_516 : 55_746);

        foreach (double price in new[] { 0.5, 7.25, 100, 4_321, 690_000 })
        foreach (double away in new[] { 0.5, 0.8, 0.95, 1, 1.05, 1.25, 2 })
        foreach (double swing in new[] { 0.01, 0.04, 0.12, 0.4, 1.1 })
        foreach (double interest in new[] { 0, 0.003, 0.08 })
        {
            double exact = Exact(call, price, price * away, swing, interest);
            double here = OptionMath.AtTheEnd(call, (long)(price * 10_000), (long)(price * away * 10_000), new SwingAhead(F(swing)), F(interest)).Price / 10_000.0;
            Assert.InRange(here - exact, -price * 1e-6 - 0.0003, price * 1e-6 + 0.0003);
        }
    }

    [Fact]
    public void Calls_puts_and_the_share_fit_together()
    {
        var random = new Random(5);
        for (int i = 0; i < 20_000; i++)
        {
            long price = (long)Math.Exp(random.NextDouble() * 20 + 5.3), strike = Math.Max(1, (long)(price * Math.Exp(random.NextDouble() * 4 - 2)));
            var swing = new SwingAhead(F(random.NextDouble() * 1.5), F(random.NextDouble() * 4), F(random.NextDouble()));
            Fix interest = F(random.NextDouble() * 0.2 - 0.02);
            OptionValue call = OptionMath.AtTheEnd(true, price, strike, swing, interest), put = OptionMath.AtTheEnd(false, price, strike, swing, interest);
            long later = (long)(strike * Math.Exp(-D(interest)));
            Assert.InRange(call.Price - put.Price - (price - later), -2 - price / 1_000_000, 2 + price / 1_000_000);
            Assert.InRange(call.Price, 0, price);
            Assert.InRange(put.Price, 0, later + 1 + later / 1_000_000);
            Assert.InRange(D(call.Delta), 0, 1);
            Assert.InRange(D(put.Delta), -1, 0);
        }
    }

    [Fact]
    public void Whoever_waits_longer_or_picks_a_better_strike_never_pays_less()
    {
        foreach (bool call in new[] { true, false })
        foreach (double usual in new[] { 0.0, 0.02, 0.1, 0.3, 0.9 })
        foreach (long price in new long[] { 200, 52_300, 1_234_500, 100_000_000_000 })
        {
            long slack = 1 + price / 2_000_000, last = -1, lastStep = 0;
            for (int i = 20; i <= 60; i++)
            {
                long strike = price * i / 40;
                OptionValue now = OptionMath.Value(call, price, strike, new OptionLife(new SwingAhead(F(usual), F(usual * 3), F(0.1)), F(0.01)));
                OptionValue wider = OptionMath.Value(call, price, strike, new OptionLife(new SwingAhead(F(usual * 1.2 + 0.001), F(usual * 3.6 + 0.001), F(0.1)), F(0.01)));
                Assert.True(wider.Price >= now.Price - slack);
                Assert.True(now.Price >= OptionMath.UsedNow(call, price, strike));
                if (last >= 0)
                {
                    Assert.True(call ? now.Price <= last + slack : now.Price >= last - slack);

                    // A strike in the middle never costs more than half of both neighbours, or three orders would make sure money.
                    long step = now.Price - last;
                    if (i > 21 && usual > 0) Assert.True(step >= lastStep - slack * 4, $"{call} {usual} {price} {i}: {lastStep} {step}");
                    lastStep = step;
                }
                last = now.Price;
            }
        }
    }

    [Fact]
    public void Big_events_make_far_strikes_dearer()
    {
        var calm = new SwingAhead(F(0.06));
        var jumpy = new SwingAhead(F(0.045), F(0.14), F(0.1));
        Assert.InRange(D(jumpy.Typical), 0.0605, 0.0625);
        long Far(SwingAhead swing) => OptionMath.AtTheEnd(true, 1_000_000, 1_200_000, swing, Fix.Zero).Price;
        long Near(SwingAhead swing) => OptionMath.AtTheEnd(true, 1_000_000, 1_000_000, swing, Fix.Zero).Price;
        Assert.True(Far(jumpy) > Far(calm) * 5);
        Assert.True(Near(jumpy) < Near(calm));
    }

    [Fact]
    public void A_dividend_makes_using_a_call_early_worth_it()
    {
        // Deep in the money, nearly no time value, and $2 leave the price tomorrow.
        var life = new OptionLife(new SwingAhead(F(0.03)), F(0.002), 20_000, new SwingAhead(F(0.005)), F(0.0001), 20_000);
        OptionValue call = OptionMath.Value(true, 1_000_000, 800_000, life);
        Assert.InRange(call.Price, 200_000, 200_200);
        Assert.True(OptionMath.AtTheEnd(true, 980_000, 800_000, life.Swing, life.Interest).Price < 182_000);
        Assert.True(OptionMath.Value(false, 1_000_000, 1_000_000, life).Price > OptionMath.Value(false, 1_000_000, 1_000_000, new OptionLife(life.Swing, life.Interest)).Price);
    }

    [Fact]
    public void Chances_add_up()
    {
        var swing = new SwingAhead(F(0.1), F(0.3), F(0.2));
        Assert.InRange(D(OptionMath.ChanceAbove(1_000_000, 1_000_000, swing, Fix.Zero)), 0.46, 0.5);
        Assert.InRange(D(OptionMath.ChanceAbove(1_000_000, 900_000, swing, Fix.Zero)), 0.75, 0.85);
        Assert.Equal(Fix.One, OptionMath.ChanceAbove(1_000_000, 0, swing, Fix.Zero));
        Assert.Equal(Fix.Zero, OptionMath.ChanceAbove(1_000_000, 1_000_001, new SwingAhead(Fix.Zero), Fix.Zero));
    }

    [Fact]
    public void Nothing_overflows_from_two_cents_to_ten_million_dollars()
    {
        foreach (bool call in new[] { true, false })
        foreach (long price in new long[] { 1, 200, 50_000, Exchange.HighestPrice })
        foreach (long strike in new long[] { 1, 200, 50_000, Exchange.HighestPrice })
        foreach (double swing in new[] { 0, 1e-9, 1e-6, 0.001, 1, 50 })
        {
            OptionValue value = OptionMath.Value(call, price, strike, new OptionLife(new SwingAhead(F(swing), F(swing * 2), Fix.Ratio(1, 2)), F(0.1), 1_000, new SwingAhead(F(swing)), F(0.05), 500));
            Assert.InRange(value.Price, 0, Math.Max(price, strike));
        }
    }
}
