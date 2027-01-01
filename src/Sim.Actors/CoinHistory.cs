using System;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.Actors
{
    /// <summary>
    /// Fills in charts for the time before coins were listed, back to two years or to the day a coin was made. Nothing here
    /// was traded, and nothing here affects any price later.
    /// </summary>
    public static class CoinHistory
    {
        private const int Days = 730, StepsADay = 6;

        /// <summary>The last days have a price for every half hour.</summary>
        private const int DetailedDays = CandleSeries.DaysAroundTheClock + 2;
        private static readonly Fix Half = Fix.Ratio(1, 2);

        public static void Fill(Exchange exchange, CoinEngine coins, GameDate today, Rng rng)
        {
            int steps = (Days - DetailedDays) * StepsADay + DetailedDays * CandleSeries.HalvesPerDay;
            var market = new Fix[steps];
            for (int i = 0; i < steps; i++) market[i] = rng.NextNormal() * coins.MarketSwingIn(PartOfDay(i));
            foreach (Coin coin in coins.Coins) Draw(exchange, coins, coin, market, today, rng);
        }

        /// <summary>Steps are counted from the newest one back.</summary>
        private static Fix PartOfDay(int back) => back < DetailedDays * CandleSeries.HalvesPerDay ? Fix.Ratio(1, CandleSeries.HalvesPerDay) : Fix.Ratio(1, StepsADay);

        private static void Draw(Exchange exchange, CoinEngine coins, Coin coin, Fix[] market, GameDate today, Rng rng)
        {
            Listing listing = exchange.Listings[coin.Listing];
            int days = (int)Math.Min(Days, today.DayNumber - coin.Born.DayNumber);
            int count = days <= DetailedDays ? days * CandleSeries.HalvesPerDay : DetailedDays * CandleSeries.HalvesPerDay + (days - DetailedDays) * StepsADay;
            var prices = new long[count];
            long price = listing.Last;
            for (int back = 0; back < count; back++)
            {
                prices[count - 1 - back] = price;
                Fix part = PartOfDay(back), move = market[back] * coin.Settings.Follows + rng.NextNormal() * coins.OwnSwingIn(coin, part);
                price = Math.Max(Exchange.Tick, Math.Min(Exchange.HighestPrice / 100, WideMath.MulDiv(price, FixMath.Exp(-Fix.Clamp(move, -Half, Half)).Raw, Fix.Scale)));
            }

            int at = 0;
            long total = 0;
            int averaged = 0;
            for (int left = days; left > 0; left--)
            {
                GameDate day = today.AddDays(-left);
                int steps = left <= DetailedDays ? CandleSeries.HalvesPerDay : StepsADay;
                for (int step = 0; step < steps; step++)
                {
                    int half = step * CandleSeries.HalvesPerDay / steps;
                    long volume = WideMath.MulDiv(WideMath.MulDiv(listing.NormalVolume / steps, CoinEngine.Bustle(half / 2, day.IsWeekend).Raw, Fix.Scale), 60 + rng.NextBelow(81), 100);
                    listing.Candles.Add(day, half / 2, half % 2 * 30, prices[at++], volume);
                }
                if (left > 100) continue;
                total += prices[at - 1];
                averaged++;
            }
            if (averaged > 0) exchange.SetAverage(coin.Listing, total / averaged);
        }
    }
}
