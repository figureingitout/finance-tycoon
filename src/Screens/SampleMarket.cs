using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;

namespace Tycoon.Screens
{
    /// <summary>
    /// Made-up prices for testing the chart until real order books arrive in milestone (c). It is not part of
    /// the simulation, and screens must label it as sample data.
    /// </summary>
    public static class SampleMarket
    {
        public static CandleSeries Create(ulong seed, GameDate lastDay, int days)
        {
            Rng rng = Rng.ForStream(seed, "sample-market");
            var series = new CandleSeries();
            long price = 1_200_000;
            for (GameDate day = lastDay.AddDays(-days); day.DayNumber <= lastDay.DayNumber; day = day.AddDays(1))
            {
                if (day.IsWeekend) continue;
                for (int hour = GameClock.MarketOpenHour; hour < GameClock.MarketCloseHour; hour++)
                {
                    for (int trade = 0; trade < 6; trade++)
                    {
                        price += WideMath.MulDiv(price, rng.NextNormal().Raw, 500 * Fix.Scale) + price / 60_000;
                        if (price < 10_000) price = 10_000;
                        series.Add(day, hour, price, 100 + rng.NextBelow(900));
                    }
                }
            }
            return series;
        }
    }
}
