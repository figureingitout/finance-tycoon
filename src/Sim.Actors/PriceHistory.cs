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
        internal const int DetailedDays = CandleSeries.HalvesKept / CandleSeries.HalvesInSession;

        /// <summary>How many prices of a day are made up, and when each was. The last weeks have one for every half hour between the bells.</summary>
        internal static int StepsOn(int daysBack, int before) => daysBack <= DetailedDays ? CandleSeries.HalvesInSession : before;
        internal static int HourOf(int step, int steps) => steps == CandleSeries.HalvesInSession ? (GameClock.MarketOpenHour * 2 + 1 + step) / 2 : GameClock.MarketOpenHour + step * 6 / (steps - 1);
        internal static int MinuteOf(int step, int steps) => steps == CandleSeries.HalvesInSession && step % 2 == 1 ? 0 : 30;

        public static void Fill(Exchange exchange, CompanyEngine companies, MarketIndex index, Rng rng, GameDate today)
        {
            GameDate[] dates = Workdays(today);

            // The whole market's own ups and downs, shared by every company in proportion to its beta.
            var market = new Fix[Days];
            for (int i = 0; i < Days; i++) market[i] = rng.NextNormal() * Fix.BasisPoints(85) + Fix.BasisPoints(3);

            var closes = new long[companies.Companies.Count][];
            for (int c = 0; c < closes.Length; c++) closes[c] = Closes(exchange.Listings[c], companies.Companies[c].Settings, market, rng);
            for (int c = 0; c < closes.Length; c++) Draw(exchange, c, companies.Companies[c].Settings, closes[c], dates, rng);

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
                int steps = StepsOn(Days - i, 2);
                for (int step = 0; step < steps; step++)
                    index.Candles.Add(dates[i], HourOf(step, steps), MinuteOf(step, steps), before + (value - before) * step / (steps - 1), 0);
                before = value;
            }
            index.Rebase(exchange.Listings, listing => listing < closes.Length);
        }

        /// <summary>The chart of one company that joins a game saved before it existed. The market's index does not change.</summary>
        public static void Fill(Exchange exchange, Company company, Rng rng, GameDate today) =>
            Draw(exchange, company.Listing, company.Settings, Closes(exchange.Listings[company.Listing], company.Settings, new Fix[Days], rng), Workdays(today), rng);

        private static GameDate[] Workdays(GameDate today)
        {
            var dates = new GameDate[Days];
            GameDate day = today;
            for (int i = Days - 1; i >= 0; i--)
            {
                do { day = day.AddDays(-1); } while (day.IsWeekend);
                dates[i] = day;
            }
            return dates;
        }

        private static long[] Closes(Listing listing, CompanySettings company, Fix[] market, Rng rng)
        {
            var closes = new long[Days + 1];
            closes[Days] = listing.Last;
            for (int i = Days - 1; i >= 0; i--)
            {
                Fix move = market[i] * company.Beta + rng.NextNormal() * Fix.BasisPoints(110) * company.Risk;
                closes[i] = Exchange.RoundPrice(WideMath.MulDiv(closes[i + 1], Fix.Scale, (Fix.One + Fix.Max(move, -Fix.Ratio(1, 2))).Raw));
            }
            return closes;
        }

        private static void Draw(Exchange exchange, int at, CompanySettings company, long[] closes, GameDate[] dates, Rng rng)
        {
            Listing listing = exchange.Listings[at];
            long total = 0;
            for (int i = 0; i < Days; i++)
            {
                long open = closes[i], close = closes[i + 1];
                int steps = StepsOn(Days - i, 4);
                for (int step = 0; step < steps; step++)
                {
                    long price = open + (close - open) * step / (steps - 1);
                    if (step > 0 && step < steps - 1)
                        price = WideMath.MulDiv(price, (Fix.One + rng.NextNormal() * Fix.BasisPoints(45) * company.Risk).Raw, Fix.Scale);
                    long volume = WideMath.MulDiv(listing.NormalVolume / steps, 60 + rng.NextBelow(81), 100);
                    listing.Candles.Add(dates[i], HourOf(step, steps), MinuteOf(step, steps), Math.Max(1, price), volume);
                }
                if (i >= Days - 100) total += close;
            }
            exchange.SetAverage(at, total / 100);
        }
    }
}
