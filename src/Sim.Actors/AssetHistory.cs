using System;
using System.Collections.Generic;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.Actors
{
    /// <summary>
    /// Fills in charts for the time before funds and bonds were listed, so that nobody starts with blank ones. Funds of
    /// shares follow what those shares did. Nothing here was traded, and nothing here affects any price later.
    /// </summary>
    public static class AssetHistory
    {
        private const int HourlyDays = 8;
        private static readonly Fix Half = Fix.Ratio(1, 2);
        private static readonly Fix YieldMove = Fix.BasisPoints(5);
        private static readonly Fix GoldMove = Fix.BasisPoints(85);

        public static void Fill(Exchange exchange, AssetEngine assets, Rng rng)
        {
            IReadOnlyList<Candle> days = exchange.Listings[0].Candles.Daily;
            foreach (Fund fund in assets.Funds) Draw(exchange, fund.Listing, days, 0, Closes(exchange, assets, fund, days.Count, rng), rng);
            foreach (Bond bond in assets.Bonds)
            {
                int first = 0;
                while (first < days.Count - 1 && days[first].Date < bond.Issued) first++;
                int count = days.Count - first;
                var closes = new long[count];
                var yields = new Fix[count];
                for (int i = 1; i < count; i++) yields[i] = yields[i - 1] + rng.NextNormal() * YieldMove;
                for (int i = 0; i < count; i++)
                {
                    // The walk is bent so that it starts at the interest the bond was sold with and ends at today's.
                    Fix along = Fix.Ratio(i + 1, count);
                    Fix yield = bond.Coupon + (assets.YieldOf(bond) - bond.Coupon) * along + yields[i] - yields[count - 1] * along;
                    closes[i] = i == count - 1 ? bond.Value : assets.ValueOn(bond, days[first + i].Date, yield);
                }
                Draw(exchange, bond.Listing, days, first, closes, rng);
            }
        }

        /// <summary>Works back from today's value through the days for which there are share prices.</summary>
        private static long[] Closes(Exchange exchange, AssetEngine assets, Fund fund, int count, Rng rng)
        {
            var closes = new long[count];
            closes[count - 1] = fund.Value;
            Fix daily = Fix.FromRaw(assets.YieldOf(fund).Raw / 260);
            for (int i = count - 1; i > 0; i--)
            {
                Fix move;
                switch (fund.Settings.Kind)
                {
                    case FundKind.Shares: move = assets.PastMove(fund, count - 1 - i, count) * Fix.FromInt(fund.Settings.Multiple); break;
                    case FundKind.Gold: move = rng.NextNormal() * GoldMove + Fix.BasisPoints(2); break;
                    default: move = rng.NextNormal() * YieldMove * fund.Settings.Reach + daily * Half; break;
                }
                closes[i - 1] = Exchange.RoundPrice(WideMath.MulDiv(closes[i], Fix.Scale, (Fix.One + Fix.Max(move, -Half)).Raw));
            }
            return closes;
        }

        internal static void Draw(Exchange exchange, int index, IReadOnlyList<Candle> days, int first, long[] closes, Rng rng)
        {
            Listing listing = exchange.Listings[index];
            long total = 0;
            int averaged = 0;
            for (int i = 0; i < closes.Length; i++)
            {
                long close = Exchange.RoundPrice(closes[i]), open = i == 0 ? close : Exchange.RoundPrice(closes[i - 1]);
                int steps = i >= closes.Length - HourlyDays ? 7 : 3;
                for (int step = 0; step < steps; step++)
                {
                    long price = Exchange.RoundPrice(open + (close - open) * step / (steps - 1));
                    int hour = GameClock.MarketOpenHour + step * 6 / (steps - 1);
                    listing.Candles.Add(days[first + i].Date, hour, 30, price, WideMath.MulDiv(listing.NormalVolume / steps, 60 + rng.NextBelow(81), 100));
                }
                if (i < closes.Length - 100) continue;
                total += close;
                averaged++;
            }
            if (averaged > 0) exchange.SetAverage(index, total / averaged);
        }
    }
}
