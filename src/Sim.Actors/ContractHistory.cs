using System;
using System.Collections.Generic;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.Actors
{
    /// <summary>
    /// Fills in charts for the time before futures and currencies were listed. Contracts on shares and gold follow what
    /// those did. Nothing here was traded, and nothing here affects any price later.
    /// </summary>
    public static class ContractHistory
    {
        private static readonly Fix Half = Fix.Ratio(1, 2);

        /// <param name="added">What was listed today.</param>
        /// <param name="pastOf">The past prices of what a contract is about, or null if there are none.</param>
        public static void Fill(Exchange exchange, IReadOnlyList<Contract> added, Func<ContractSettings, IReadOnlyList<Candle>?> pastOf, Rng rng, GameDate today)
        {
            // What joins a saved game in the middle of a day trades from the next hour on, so its past ends the day before.
            IReadOnlyList<Candle> traded = exchange.Listings[0].Candles.Daily;
            var days = new List<Candle>();
            for (int i = 0; i < traded.Count; i++) if (traded[i].Date < today) days.Add(traded[i]);
            ContractSettings? before = null;
            var moves = new Fix[days.Count];
            foreach (Contract contract in added)
            {
                // Contracts on the same thing moved together, whatever month they end in.
                if (contract.Settings != before)
                {
                    before = contract.Settings;
                    IReadOnlyList<Candle>? past = pastOf(before);
                    for (int back = 0; back < moves.Length; back++)
                    {
                        int at = past == null ? 0 : past.Count - 1 - back;
                        moves[moves.Length - 1 - back] = past == null ? rng.NextNormal() * ContractEngine.DailySwing(before) : at < 1 ? Fix.Zero : Fix.Ratio(past[at].Close - past[at - 1].Close, past[at - 1].Close);
                    }
                }
                int count = contract.HasEnd ? Math.Min(days.Count, CandleSeries.RolledDaysKept) : days.Count;
                var closes = new long[count];
                closes[count - 1] = contract.Value;
                for (int i = count - 1; i > 0; i--)
                    closes[i - 1] = Exchange.RoundPrice(WideMath.MulDiv(closes[i], Fix.Scale, (Fix.One + Fix.Clamp(moves[days.Count - count + i], -Half, Half)).Raw));
                AssetHistory.Draw(exchange, contract.Listing, days, days.Count - count, closes, rng);
            }
        }
    }
}
