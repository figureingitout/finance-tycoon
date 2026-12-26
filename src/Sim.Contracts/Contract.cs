using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Contracts
{
    /// <summary>One thing to trade: a currency, or the price of something on one end date.</summary>
    public sealed class Contract
    {
        internal Contract(ContractSettings settings, int slot)
        {
            Settings = settings;
            Slot = slot;
        }

        public ContractSettings Settings { get; }

        /// <summary>Which of the end dates that trade at once. Each end date keeps its slot until it is over.</summary>
        public int Slot { get; }

        /// <summary>The place on the exchange.</summary>
        public int Listing { get; internal set; }

        /// <summary>The day it is settled for the last time. Not used by currencies.</summary>
        public GameDate Ends { get; internal set; }
        public bool HasEnd => Settings.Months > 0;

        /// <summary>What it is worth in ten-thousandths of a dollar, for the quoted amount.</summary>
        public long Value { get; internal set; }

        /// <summary>The value with what players' own large positions do to it.</summary>
        public long Quoted { get; internal set; }

        /// <summary>What traders feel beyond the facts, as a part of the price. It passes.</summary>
        internal Fix Mood;

        /// <summary>For share indexes: the part of the price that companies pay out before the last day.</summary>
        internal Fix PaidOut;

        public string Id => HasEnd ? Settings.Id + "_" + (Slot + 1) : Settings.Id;

        internal void Sync(StateSync s)
        {
            Listing = s.Value("listing", Listing);
            Ends = s.Value("ends", Ends);
            Value = s.Value("value", Value);
            Quoted = s.Value("quoted", Quoted);
            Mood = s.Value("mood", Mood);
            PaidOut = s.Value("paid_out", PaidOut);
        }
    }

    /// <summary>The newest facts about one good's price, for the forecast.</summary>
    internal sealed class GoodPast
    {
        internal const int Kept = 21;

        /// <summary>Daily prices and stores as natural logarithms and shares, oldest first.</summary>
        internal readonly List<long> Prices = new List<long>();
        internal readonly List<long> Stores = new List<long>();

        /// <summary>How far today's news moved the price expected three months ahead.</summary>
        internal Fix Moved;
        internal Fix Expected;

        internal void Sync(StateSync s)
        {
            s.Packed("prices", Prices);
            s.Packed("stores", Stores);
            Moved = s.Value("moved", Moved);
            Expected = s.Value("expected", Expected);
        }
    }
}
