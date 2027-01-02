using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>
    /// Matches each sale with the purchases it closed, oldest first, the same way the broker does for tax. Reads the
    /// world and never changes it.
    /// </summary>
    internal static class JournalReader
    {
        private sealed class Opening
        {
            public TradeRecord Trade = null!;
            public TradeNote? Note;
            public long Left;
        }

        public static JournalView Read(GameWorld world, RunRecord record)
        {
            var view = new JournalView();
            BrokerAccount? account = world.PlayerBroker;
            if (account == null) return view;
            var open = new List<Opening>();
            foreach (TradeRecord trade in account.History)
            {
                TradeNote? note = record.Find(trade);
                bool same = ContractReader.IsSameNow(world, trade.Listing, trade.Date);
                long price = world.Broker.PriceOf(trade), now = same ? world.Exchange.Listings[trade.Listing].Last : price;
                var entry = new JournalEntry
                {
                    Id = IdOf(trade), Date = trade.Date, CompanyId = world.IdOf(trade.Listing),
                    Company = ContractReader.NameOn(world, trade.Listing, trade.Date), HasEnded = !same, Kind = MarketReader.KindOf(world, trade.Listing), Full = ContractReader.FullOf(world, trade.Listing), Power = CoinReader.PowerOf(world, trade.Listing), Side = trade.Side, Shares = trade.Shares, Price = price, Value = trade.Value, Gain = trade.Gain,
                    Reason = note?.Reason ?? TradeReason.None, Note = note?.Text ?? "", PriceSince = Change(price, now),
                };
                if (entry.IsClosing) Match(entry, trade, note, open);
                else open.Add(new Opening { Trade = trade, Note = note, Left = trade.Shares });
                view.Entries.Add(entry);
            }
            view.Entries.Reverse();
            return view;
        }

        private static void Match(JournalEntry entry, TradeRecord trade, TradeNote? note, List<Opening> open)
        {
            TradeSide opener = trade.Side == TradeSide.Sell ? TradeSide.Buy : TradeSide.Short;
            long left = trade.Shares, days = 0;
            Opening? first = null;
            for (int i = 0; i < open.Count && left > 0;)
            {
                Opening item = open[i];
                if (item.Trade.Listing != trade.Listing || item.Trade.Side != opener)
                {
                    i++;
                    continue;
                }
                first ??= item;
                long closed = Math.Min(left, item.Left);
                days = Math.Max(days, trade.Date.DayNumber - item.Trade.Date.DayNumber);
                item.Left -= closed;
                left -= closed;
                if (item.Left == 0) open.RemoveAt(i);
            }

            // Older purchases may have dropped off the end of the history. A half-known result would mislead.
            if (first == null || left > 0) return;
            Money cost = opener == TradeSide.Buy ? trade.Value - trade.Gain : trade.Value + trade.Gain;
            if (cost <= Money.Zero) return;
            entry.HasResult = true;
            entry.Return = Fix.Ratio(trade.Gain.Cents, cost.Cents);
            entry.DaysHeld = (int)days;
            entry.OpenedFor = first.Note?.Reason ?? TradeReason.None;
            entry.OpenedNote = first.Note?.Text ?? "";
            if (note == null || first.Note == null || note.Index <= 0 || first.Note.Index <= 0) return;
            entry.HasMarket = true;
            entry.Market = Change(first.Note.Index, note.Index);
        }

        private static Fix Change(long from, long to) => from <= 0 ? Fix.Zero : Fix.Ratio(to - from, from);

        private static string IdOf(TradeRecord trade) =>
            string.Format(CultureInfo.InvariantCulture, "{0}-{1}-{2}-{3}", trade.Date.DayNumber, trade.Hour, trade.Order, trade.Listing);

        /// <summary>Returns null if there is no such trade.</summary>
        public static TradeNote? NoteOf(GameWorld world, RunRecord record, string id)
        {
            if (world.PlayerBroker == null) return null;
            foreach (TradeRecord trade in world.PlayerBroker.History)
            {
                if (IdOf(trade) == id) return record.Find(trade);
            }
            return null;
        }
    }
}
