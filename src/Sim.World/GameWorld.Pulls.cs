using System;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// What everybody expects of the events that go on, for bonds, gold, currencies and futures. Never saved, because it
    /// follows from the events.
    /// </summary>
    public sealed partial class GameWorld
    {
        private readonly PublicPulls _pulls = new PublicPulls();

        /// <summary>The table for an event and how strongly it counts, or null if the event leaves rates alone.</summary>
        private PullTable? PullsOf(WorldEvent item, out Fix size)
        {
            EventSettings kind = EventKind(item.Kind)!;
            size = item.Size;
            if (kind.Pulls != null || kind.Spending >= Fix.Zero) return kind.Pulls;

            // Any other drop in spending works like a small recession.
            EventSettings recession = Settings.Events!.Kinds.Find(found => found.IsRecession)!;
            size *= kind.Spending / recession.Spending;
            return recession.Pulls;
        }

        private long DaysSince(WorldEvent item) => Today.DayNumber - item.Struck.DayNumber;

        /// <summary>How long until it happens, if it does, as far as anyone can tell from outside.</summary>
        private long WaitFor(WorldEvent item)
        {
            EventStageSettings signs = EventKind(item.Kind)!.Signs!;
            long usual = (signs.FewestBeats + signs.MostBeats + 2) * (signs.FewestDays + signs.MostDays) / 4;
            return Math.Max(usual / 4, usual - (Today.DayNumber - item.Began.DayNumber));
        }

        private Fix PushOf(WorldEvent item, Func<PullTable, PullTable.Series> of)
        {
            PullTable? table = PullsOf(item, out Fix size);
            if (table == null) return Fix.Zero;
            if (item.HasStruck) return size * of(table).Push(DaysSince(item));
            return item.IsOver ? Fix.Zero : size * item.Chance * of(table).Held;
        }

        private Fix SumOf(Func<PullTable, PullTable.Series> of)
        {
            Fix sum = Fix.Zero;
            foreach (WorldEvent item in _worldEvents) sum += PushOf(item, of);
            return sum;
        }

        private void UpdatePulls()
        {
            _pulls.TwoYears = SumOf(table => table.TwoYears);
            _pulls.TenYears = SumOf(table => table.TenYears);
            _pulls.ThirtyYears = SumOf(table => table.ThirtyYears);
            _pulls.Spread = SumOf(table => table.Spread);
            _pulls.Gold = SumOf(table => table.Gold);
            if (Settings.Contracts == null) return;
            if (_pulls.Currencies.Length == 0)
            {
                _pulls.Currencies = new Fix[Settings.Contracts.Countries.Count];
                _pulls.BaseRate = ahead => Ahead(ahead, table => table.BaseRate, table => table.BaseRateMissed);
                _pulls.LongRate = LongRateAhead;
                _pulls.Good = (good, ahead) => Ahead(ahead, table => table.Goods[good], table => table.GoodsMissed[good]);
            }
            for (int i = 0; i < _pulls.Currencies.Length; i++)
            {
                int country = i;
                _pulls.Currencies[i] = SumOf(table => table.Currencies[country]);
            }
        }

        private Fix Ahead(long ahead, Func<PullTable, PullTable.Series?> all, Func<PullTable, System.Collections.Generic.List<System.Collections.Generic.List<Fix>>?> missed)
        {
            Fix sum = Fix.Zero;
            foreach (WorldEvent item in _worldEvents)
            {
                PullTable? table = PullsOf(item, out Fix size);
                if (table == null) continue;
                if (item.HasStruck) sum += size * PullTable.Missed(missed(table), DaysSince(item), ahead);
                else if (!item.IsOver) sum += size * item.Chance * (all(table)?.At(ahead - WaitFor(item)) ?? Fix.Zero);
            }
            return sum;
        }

        /// <summary>What the government pays already holds most of it. The rest is what the figures get wrong, and the slow fading.</summary>
        private Fix LongRateAhead(long ahead)
        {
            Fix sum = Fix.Zero;
            foreach (WorldEvent item in _worldEvents)
            {
                PullTable? table = PullsOf(item, out Fix size);
                if (table == null || !item.HasStruck) continue;
                long day = DaysSince(item);
                sum += size * (PullTable.Missed(table.LongRateMissed, day, ahead) + table.TenYears.Push(day + Math.Max(0, ahead)) - table.TenYears.Push(day));
            }
            return sum;
        }
    }
}
