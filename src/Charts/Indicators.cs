using System;
using System.Collections.Generic;

namespace Tycoon.Charts
{
    /// <summary>
    /// Chart overlays. Display only: nothing here feeds back into the simulation, so ordinary decimals are fine.
    /// A result is null until there is enough history.
    /// </summary>
    public static class Indicators
    {
        /// <summary>Simple moving average.</summary>
        public static double?[] Sma(IReadOnlyList<double> values, int period)
        {
            RequirePeriod(period);
            var result = new double?[values.Count];
            double sum = 0;
            for (int i = 0; i < values.Count; i++)
            {
                sum += values[i];
                if (i >= period) sum -= values[i - period];
                if (i >= period - 1) result[i] = sum / period;
            }
            return result;
        }

        /// <summary>Exponential moving average, started from the first simple average.</summary>
        public static double?[] Ema(IReadOnlyList<double> values, int period)
        {
            RequirePeriod(period);
            var result = new double?[values.Count];
            if (values.Count < period) return result;
            double average = 0;
            for (int i = 0; i < period; i++) average += values[i] / period;
            result[period - 1] = average;
            double weight = 2.0 / (period + 1);
            for (int i = period; i < values.Count; i++)
            {
                average += (values[i] - average) * weight;
                result[i] = average;
            }
            return result;
        }

        /// <summary>Bollinger Bands: the simple average, less and plus some standard deviations of the same prices.</summary>
        public static (double?[] Lower, double?[] Upper) Bands(IReadOnlyList<double> values, int period, double width)
        {
            double?[] middle = Sma(values, period);
            var lower = new double?[values.Count];
            var upper = new double?[values.Count];
            for (int i = period - 1; i < values.Count; i++)
            {
                double average = middle[i]!.Value, sum = 0;
                for (int j = i - period + 1; j <= i; j++) sum += (values[j] - average) * (values[j] - average);
                double half = Math.Sqrt(sum / period) * width;
                lower[i] = average - half;
                upper[i] = average + half;
            }
            return (lower, upper);
        }

        /// <summary>The average price of everything traded, weighted by volume. It starts again with each day on charts that show hours, or else where the chart starts.</summary>
        public static double?[] Vwap(IReadOnlyList<ChartCandle> candles, int first)
        {
            var result = new double?[candles.Count];
            double paid = 0, volume = 0;
            for (int i = 0; i < candles.Count; i++)
            {
                ChartCandle candle = candles[i];
                if (candle.StartsDay || (i == first && !candle.IsWithinDay)) paid = volume = 0;
                paid += (candle.High + candle.Low + candle.Close) / 3 * candle.Volume;
                volume += candle.Volume;
                if (volume > 0) result[i] = paid / volume;
            }
            return result;
        }

        /// <summary>The straight line that fits the newest prices best, with an edge on each side some standard deviations away. Null with too few prices.</summary>
        public static PriceChannel? Channel(IReadOnlyList<double> values, int period, double width)
        {
            RequirePeriod(period);
            int count = Math.Min(period, values.Count), first = values.Count - count;
            if (count < 3) return null;
            double middle = (count - 1) / 2.0, average = 0, along = 0, spread = 0, off = 0;
            for (int i = 0; i < count; i++) average += values[first + i] / count;
            for (int i = 0; i < count; i++)
            {
                along += (i - middle) * (values[first + i] - average);
                spread += (i - middle) * (i - middle);
            }
            double slope = along / spread, start = average - slope * middle;
            for (int i = 0; i < count; i++)
            {
                double away = values[first + i] - start - slope * i;
                off += away * away;
            }
            return new PriceChannel(first, start, slope, Math.Sqrt(off / count) * width);
        }

        /// <summary>
        /// The nearest price floor below, and ceiling above, the last close. A floor is a low that no candle
        /// within <paramref name="reach"/> places on either side went under; a ceiling is the reverse.
        /// </summary>
        public static (double? Support, double? Resistance) Levels(IReadOnlyList<double> highs, IReadOnlyList<double> lows,
            double lastClose, int reach)
        {
            RequirePeriod(reach);
            double? support = null, resistance = null;
            for (int i = reach; i < highs.Count - reach; i++)
            {
                bool isLow = true, isHigh = true;
                for (int j = i - reach; j <= i + reach; j++)
                {
                    if (lows[j] < lows[i]) isLow = false;
                    if (highs[j] > highs[i]) isHigh = false;
                }
                if (isLow && lows[i] <= lastClose && (support == null || lows[i] > support)) support = lows[i];
                if (isHigh && highs[i] >= lastClose && (resistance == null || highs[i] < resistance)) resistance = highs[i];
            }
            return (support, resistance);
        }

        private static void RequirePeriod(int period)
        {
            if (period < 1) throw new ArgumentOutOfRangeException(nameof(period), "A period must be at least 1.");
        }
    }
}
