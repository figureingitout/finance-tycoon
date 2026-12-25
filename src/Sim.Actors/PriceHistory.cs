using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.Actors
{
    /// <summary>
    /// Fills in charts for the two years before a market opens, so that nobody starts with blank ones. It works back
    /// from the opening price. Nothing here was traded, and nothing here affects any price later.
    /// </summary>
    public static class PriceHistory
    {
        private const int Days = 520;
        private const int HourlyDays = 8;

        public static void Fill(Exchange exchange, CompanyEngine companies, MarketIndex index, Rng rng, GameDate today)
        {
            var dates = new GameDate[Days];
            GameDate day = today;
            for (int i = Days - 1; i >= 0; i--)
            {
                do { day = day.AddDays(-1); } while (day.IsWeekend);
                dates[i] = day;
            }

            // The whole market's own ups and downs, shared by every company in proportion to its beta.
            var market = new Fix[Days];
            for (int i = 0; i < Days; i++) market[i] = rng.NextNormal() * Fix.BasisPoints(85) + Fix.BasisPoints(3);

            var closes = new long[companies.Companies.Count][];
            for (int c = 0; c < closes.Length; c++)
            {
                CompanySettings company = companies.Companies[c].Settings;
                closes[c] = new long[Days + 1];
                closes[c][Days] = exchange.Listings[c].Last;
                for (int i = Days - 1; i >= 0; i--)
                {
                    Fix move = market[i] * company.Beta + rng.NextNormal() * Fix.BasisPoints(110) * company.Risk;
                    closes[c][i] = Exchange.RoundPrice(WideMath.MulDiv(closes[c][i + 1], Fix.Scale, (Fix.One + Fix.Max(move, -Fix.Ratio(1, 2))).Raw));
                }
            }

            for (int c = 0; c < closes.Length; c++)
            {
                Listing listing = exchange.Listings[c];
                long total = 0;
                for (int i = 0; i < Days; i++)
                {
                    long open = closes[c][i], close = closes[c][i + 1];
                    int steps = i >= Days - HourlyDays ? 8 : 4;
                    for (int step = 0; step < steps; step++)
                    {
                        long price = open + (close - open) * step / (steps - 1);
                        if (step > 0 && step < steps - 1)
                            price = WideMath.MulDiv(price, (Fix.One + rng.NextNormal() * Fix.BasisPoints(45) * companies.Companies[c].Settings.Risk).Raw, Fix.Scale);
                        int hour = GameClock.MarketOpenHour + step * 7 / (steps - 1);
                        long volume = WideMath.MulDiv(listing.NormalVolume / steps, 60 + rng.NextBelow(81), 100);
                        listing.Candles.Add(dates[i], hour, Math.Max(1, price), volume);
                    }
                    if (i >= Days - 100) total += close;
                }
                exchange.SetAverage(c, total / 100);
            }

            // The index, from the same closes.
            decimal now = 0;
            for (int c = 0; c < closes.Length; c++) now += (decimal)closes[c][Days] * exchange.Listings[c].Shares;
            long before = MarketIndex.StartValue;
            for (int i = 0; i < Days; i++)
            {
                decimal then = 0;
                for (int c = 0; c < closes.Length; c++) then += (decimal)closes[c][i + 1] * exchange.Listings[c].Shares;
                long value = Math.Max(1, (long)(MarketIndex.StartValue * (then / now)));
                if (i == 0) before = value;
                int steps = i >= Days - HourlyDays ? 8 : 2;
                for (int step = 0; step < steps; step++)
                    index.Candles.Add(dates[i], GameClock.MarketOpenHour + step * 7 / (steps - 1), before + (value - before) * step / (steps - 1), 0);
                before = value;
            }
            index.Rebase(exchange.Listings, closes.Length);
        }
    }
}
