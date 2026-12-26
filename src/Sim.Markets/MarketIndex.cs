using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Markets
{
    /// <summary>
    /// The value of all listed companies together, starting at 1,000. New shares, buybacks and splits do not move it,
    /// only prices do.
    /// </summary>
    public sealed class MarketIndex
    {
        /// <summary>1,000 points, in the same ten-thousandths as prices.</summary>
        public const long StartValue = 10_000_000;

        private readonly List<long> _shares = new List<long>();
        private readonly List<long> _prices = new List<long>();

        /// <summary>The value at the last close, in ten-thousandths of a point.</summary>
        public long AtClose { get; private set; } = StartValue;
        public long Value { get; private set; } = StartValue;

        /// <summary>The highest closing value so far.</summary>
        public long Highest { get; private set; } = StartValue;
        public CandleSeries Candles { get; } = new CandleSeries();

        /// <summary>Remembers today's shares and prices as the base for the next moves.</summary>
        /// <param name="counts">Says which listings are companies. Funds and bonds would count them twice.</param>
        public void Rebase(IReadOnlyList<Listing> listings, Func<int, bool> counts)
        {
            AtClose = Value;
            Highest = Math.Max(Highest, Value);
            _shares.Clear();
            _prices.Clear();
            for (int i = 0; i < listings.Count; i++)
            {
                _shares.Add(counts(i) ? listings[i].Shares : 0);
                _prices.Add(listings[i].Last);
            }
        }

        /// <summary>One share became several, so the remembered base has to match.</summary>
        public void Split(int listing, int parts)
        {
            _shares[listing] *= parts;
            _prices[listing] /= parts;
        }

        /// <summary>Several shares became one.</summary>
        public void Merge(int listing, int parts)
        {
            _shares[listing] /= parts;
            _prices[listing] *= parts;
        }

        /// <summary>A dividend left the price. The index counts prices only, as real ones do.</summary>
        public void Update(IReadOnlyList<Listing> listings, GameDate today, int hour, long volume)
        {
            Value = ValueNow(listings);
            Candles.Add(today, hour, Value, volume);
        }

        /// <summary>Counts trades made since the last update.</summary>
        public void Refresh(IReadOnlyList<Listing> listings) => Value = ValueNow(listings);

        /// <summary>The value at the very last trades, which may be newer than the last update.</summary>
        public long ValueNow(IReadOnlyList<Listing> listings)
        {
            decimal before = 0, now = 0;
            for (int i = 0; i < _shares.Count; i++)
            {
                before += (decimal)_shares[i] * _prices[i];
                now += (decimal)_shares[i] * listings[i].Last;
            }
            return before > 0 ? Math.Max(1, (long)(AtClose * (now / before))) : Value;
        }

        public void Sync(StateSync s)
        {
            AtClose = s.Value("at_close", AtClose);
            Value = s.Value("value", Value);
            Highest = s.Value("highest", Highest);
            s.Packed("shares", _shares);
            s.Packed("prices", _prices);
            s.Group("candles", Candles.Sync);
        }
    }
}
