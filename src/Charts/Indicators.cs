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

        /// <summary>Relative strength index with Wilder's smoothing, from 0 to 100. A flat market reads 50.</summary>
        public static double?[] Rsi(IReadOnlyList<double> values, int period)
        {
            RequirePeriod(period);
            var result = new double?[values.Count];
            if (values.Count <= period) return result;
            double gain = 0, loss = 0;
            for (int i = 1; i <= period; i++)
            {
                double change = values[i] - values[i - 1];
                gain += Math.Max(change, 0) / period;
                loss += Math.Max(-change, 0) / period;
            }
            result[period] = Strength(gain, loss);
            for (int i = period + 1; i < values.Count; i++)
            {
                double change = values[i] - values[i - 1];
                gain = (gain * (period - 1) + Math.Max(change, 0)) / period;
                loss = (loss * (period - 1) + Math.Max(-change, 0)) / period;
                result[i] = Strength(gain, loss);
            }
            return result;
        }

        private static double Strength(double gain, double loss)
        {
            if (gain + loss <= 0) return 50;
            return 100 * gain / (gain + loss);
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
