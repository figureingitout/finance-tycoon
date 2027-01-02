using System;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Markets
{
    /// <summary>
    /// How far a price may move until some later day. Most of the time it moves as usual, and now and then something happens
    /// that throws it much further. That is why strikes far away from the price cost more than one swing alone would say.
    /// </summary>
    public readonly struct SwingAhead
    {
        /// <summary>The usual move over the whole time, as a part of the price. Not a yearly rate.</summary>
        public readonly Fix Usual;

        /// <summary>The move if something big happens, never below <see cref="Usual"/>.</summary>
        public readonly Fix Wild;

        /// <summary>How likely it is that something big happens in that time, from 0 to 1.</summary>
        public readonly Fix WildChance;

        /// <summary>
        /// Which way something big usually goes, as a part of the price, such as a fall by 0.4 when a craze ends. Without the
        /// event the price then does a little better, so that today's price stays a fair bet.
        /// </summary>
        public readonly Fix WildMove;

        /// <summary>What becomes of the price on average without the event, as a part of today's.</summary>
        internal readonly Fix UsualTimes;

        /// <summary>A price that is a fair bet: it stays where it is on average.</summary>
        public SwingAhead(Fix usual, Fix wild, Fix wildChance, Fix wildMove = default)
        {
            Usual = Fix.Clamp(usual, Fix.Zero, OptionMath.WidestSwing);
            Wild = Fix.Clamp(wild, Usual, OptionMath.WidestSwing);
            WildMove = Fix.Clamp(wildMove, -Fix.Ratio(9, 10), Fix.One);
            WildChance = Fix.Clamp(wildChance, Fix.Zero, WildMove == Fix.Zero ? Fix.One : Fix.Ratio(WildMove > Fix.Zero ? 45 : 95, 100));
            UsualTimes = WildMove == Fix.Zero ? Fix.One : (Fix.One - WildChance * (Fix.One + WildMove)) / (Fix.One - WildChance);
        }

        /// <summary>A price that most likely loses, such as one that a craze has driven up.</summary>
        /// <param name="usualMove">Where it goes on average while nothing big happens, as a part of the price.</param>
        /// <param name="left">What is left of today's price on average, with everything that may happen.</param>
        public static SwingAhead Losing(Fix usual, Fix wild, Fix wildChance, Fix usualMove, Fix left)
        {
            Fix chance = Fix.Clamp(wildChance, Fix.Ratio(1, 1000), Fix.One), without = Fix.One + usualMove;
            Fix times = Fix.Clamp((left - (Fix.One - chance) * without) / chance, Fix.Ratio(1, 20), Fix.FromInt(20));
            return new SwingAhead(usual, wild, chance, times - Fix.One, without);
        }

        private SwingAhead(Fix usual, Fix wild, Fix wildChance, Fix wildMove, Fix usualTimes)
        {
            Usual = Fix.Clamp(usual, Fix.Zero, OptionMath.WidestSwing);
            Wild = Fix.Clamp(wild, Usual, OptionMath.WidestSwing);
            WildMove = wildMove;
            WildChance = wildChance;
            UsualTimes = usualTimes;
        }

        public SwingAhead(Fix usual) : this(usual, usual, Fix.Zero, Fix.Zero, Fix.One) { }

        /// <summary>What is left of today's price on average. One for a fair bet.</summary>
        public Fix Left => WildChance == Fix.Zero ? UsualTimes : UsualTimes + (Fix.One + WildMove - UsualTimes) * WildChance;

        /// <summary>One number for both together.</summary>
        public Fix Typical => FixMath.Sqrt(Usual * Usual * (Fix.One - WildChance) + (Wild * Wild + WildMove * WildMove) * WildChance);
    }

    /// <summary>What lies ahead for a share until an option's last day.</summary>
    public readonly struct OptionLife
    {
        public readonly SwingAhead Swing;

        /// <summary>Interest over the whole time, as a part of the money. Not a yearly rate.</summary>
        public readonly Fix Interest;

        /// <summary>Dividends paid before the last day, for one share, in ten-thousandths of a dollar.</summary>
        public readonly long Dividends;

        /// <summary>The same up to the evening before the last of those dividends. Only used if there is one.</summary>
        public readonly SwingAhead SwingBefore;
        public readonly Fix InterestBefore;
        public readonly long LastDividend;

        public OptionLife(SwingAhead swing, Fix interest)
        {
            Swing = SwingBefore = swing;
            Interest = InterestBefore = interest;
            Dividends = LastDividend = 0;
        }

        public OptionLife(SwingAhead swing, Fix interest, long dividends, SwingAhead swingBefore, Fix interestBefore, long lastDividend)
        {
            Swing = swing;
            Interest = interest;
            Dividends = dividends;
            SwingBefore = swingBefore;
            InterestBefore = interestBefore;
            LastDividend = lastDividend;
        }
    }

    /// <summary>What an option on one share is worth.</summary>
    public readonly struct OptionValue
    {
        /// <summary>In ten-thousandths of a dollar.</summary>
        public readonly long Price;

        /// <summary>How far it moves when the share moves by a dollar. Below zero for puts.</summary>
        public readonly Fix Delta;

        public OptionValue(long price, Fix delta)
        {
            Price = price;
            Delta = delta;
        }
    }

    /// <summary>
    /// What the right to buy (a call) or to sell (a put) a share at a fixed price is worth, worked out with whole numbers only.
    /// Prices are in ten-thousandths of a dollar.
    /// </summary>
    public static class OptionMath
    {
        /// <summary>Beyond this a price could be anywhere, and more swing no longer matters to an option.</summary>
        public static readonly Fix WidestSwing = Fix.FromInt(6);

        private static readonly Fix NearlyAll = Fix.One - Fix.Ratio(1, 1_000_000);
        private static readonly Fix Half = Fix.Ratio(1, 2), Surest = Fix.FromInt(6);
        private static readonly Fix Bend = Fix.FromRaw(231_641_900);
        private static readonly long[] Curve = { Fine / 1_000_000_000 * 319_381_530, Fine / 1_000_000_000 * -356_563_782, Fine / 1_000_000_000 * 1_781_477_937, Fine / 1_000_000_000 * -1_821_255_978, Fine / 1_000_000_000 * 1_330_274_429 };

        /// <summary>
        /// Eighteen decimals instead of nine. A share can cost $690,000, and then the last of nine decimals is already money.
        /// </summary>
        private const long Fine = 1_000_000_000_000_000_000, Peak = 398_942_280_401_432_678;

        /// <summary>One divided by e as often as said, with eighteen decimals.</summary>
        private static long Shrunk(Fix times)
        {
            // Shrink the input so that a short series is exact enough, then square the answer back up.
            long small = checked(times.Raw * (Fine / Fix.Scale / 256));
            long term = Fine, sum = Fine;
            for (int i = 1; i <= 8; i++)
            {
                term = -WideMath.MulDiv(term, small, Fine) / i;
                sum += term;
            }
            for (int i = 0; i < 8; i++) sum = WideMath.MulDiv(sum, sum, Fine);
            return sum;
        }

        /// <summary>The chance that a normal random number is below x. Exact to seven digits.</summary>
        public static Fix Normal(Fix x)
        {
            if (x < Fix.Zero) return Fix.One - Normal(-x);
            if (x >= Surest) return Fix.One;

            long height = WideMath.MulDiv(Peak, Shrunk(x * x * Half), Fine), sum = 0;
            long t = WideMath.MulDiv(Fine, Fix.Scale, (Fix.One + Bend * x).Raw);
            for (int i = Curve.Length - 1; i >= 0; i--) sum = WideMath.MulDiv(sum + Curve[i], t, Fine);
            return Fix.Clamp(Fix.One - Fix.FromRaw(WideMath.MulDiv(height, sum, Fine) / (Fine / Fix.Scale)), Half, Fix.One);
        }

        /// <summary>The chance that a price ends above a level.</summary>
        public static Fix ChanceAbove(long price, long level, SwingAhead swing, Fix interest)
        {
            if (level <= 0) return Fix.One;
            if (price <= 0) return Fix.Zero;
            Fix usual = Above(Times(price, swing.UsualTimes), level, swing.Usual, interest);
            return swing.WildChance == Fix.Zero ? usual : usual + (Above(Times(price, Fix.One + swing.WildMove), level, swing.Wild, interest) - usual) * swing.WildChance;
        }

        private static long Times(long price, Fix times) => times == Fix.One ? price : Math.Max(1, WideMath.MulDiv(price, times.Raw, Fix.Scale));

        private const long Farthest = 1_000_000;

        /// <summary>How far a price is above a level, on the scale that random moves add up on.</summary>
        private static Fix Distance(long price, long level) =>
            price / Farthest >= level ? FixMath.Ln(Fix.FromInt(Farthest)) : level / Farthest >= price ? -FixMath.Ln(Fix.FromInt(Farthest)) :
            price >= level ? FixMath.Ln(Fix.Ratio(price, level)) : -FixMath.Ln(Fix.Ratio(level, price));

        private static Fix Above(long price, long level, Fix swing, Fix interest)
        {
            Fix distance = Distance(price, level) + interest;
            return swing <= Fix.Zero ? (distance > Fix.Zero ? Fix.One : Fix.Zero) : Normal(Steps(distance, swing) - swing * Half);
        }

        private static Fix Steps(Fix distance, Fix swing) => Fix.Clamp(distance, -Surest * swing * Fix.FromInt(2), Surest * swing * Fix.FromInt(2)) / swing;

        /// <summary>An option that can only be used on its last day.</summary>
        public static OptionValue AtTheEnd(bool call, long price, long strike, SwingAhead swing, Fix interest)
        {
            if (price <= 0 || strike <= 0) return new OptionValue(call ? 0 : Math.Max(0, strike - price), call ? Fix.Zero : -Fix.One);
            long later = WideMath.MulDiv(strike, Shrunk(Fix.Clamp(interest, -Fix.One, Fix.FromInt(8))), Fine);
            Fix times = swing.UsualTimes, left = Fix.Clamp(swing.Left, Fix.Zero, Fix.FromInt(2));
            if (left > NearlyAll) left = Fix.One;
            OptionValue usual = Call(Times(price, times), strike, later, swing.Usual, interest);
            long worth = usual.Price;
            Fix delta = usual.Delta * times;
            if (swing.WildChance > Fix.Zero)
            {
                times = Fix.One + swing.WildMove;
                OptionValue wild = Call(Times(price, times), strike, later, swing.Wild, interest);
                worth += WideMath.MulDiv(wild.Price - worth, swing.WildChance.Raw, Fix.Scale);
                delta += (wild.Delta * times - delta) * swing.WildChance;
            }
            delta = Fix.Clamp(delta, Fix.Zero, Fix.One);
            long average = Times(price, left);
            worth = Math.Max(worth, average - later);

            // A put is a call without the share: whoever owns the share and a put has the same as with money and a call.
            return call ? new OptionValue(worth, delta) : new OptionValue(Math.Max(0, worth - average + later), Fix.Clamp(delta - left, -Fix.One, Fix.Zero));
        }

        private static OptionValue Call(long price, long strike, long strikeNow, Fix swing, Fix interest)
        {
            long least = Math.Max(0, price - strikeNow);
            if (swing <= Fix.Zero) return new OptionValue(least, price > strikeNow ? Fix.One : Fix.Zero);
            Fix steps = Steps(Distance(price, strike) + interest, swing);
            Fix held = Normal(steps + swing * Half), used = Normal(steps - swing * Half);
            long worth = WideMath.MulDiv(price, held.Raw, Fix.Scale) - WideMath.MulDiv(strikeNow, used.Raw, Fix.Scale);
            return new OptionValue(Math.Min(price, Math.Max(least, worth)), held);
        }

        /// <summary>What using it now brings, in ten-thousandths of a dollar for one share.</summary>
        public static long UsedNow(bool call, long price, long strike) => Math.Max(0, call ? price - strike : strike - price);

        /// <summary>
        /// An option that can be used on any day. It is worth the most of: waiting for the last day, using it on the evening
        /// before the last dividend, and using it now.
        /// </summary>
        public static OptionValue Value(bool call, long price, long strike, OptionLife life)
        {
            OptionValue best = AtTheEnd(call, Math.Max(1, price - life.Dividends), strike, life.Swing, life.Interest);
            if (call && life.LastDividend > 0)
            {
                OptionValue before = AtTheEnd(true, Math.Max(1, price - (life.Dividends - life.LastDividend)), strike, life.SwingBefore, life.InterestBefore);
                if (before.Price > best.Price) best = before;
            }
            long now = UsedNow(call, price, strike);
            return now > best.Price ? new OptionValue(now, call ? Fix.One : -Fix.One) : best;
        }
    }
}
