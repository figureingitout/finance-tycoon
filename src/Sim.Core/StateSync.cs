using System;
using System.Collections.Generic;

namespace Tycoon.Sim.Core
{
    /// <summary>
    /// Walks over state for one of three jobs: fingerprinting it, saving it or loading it. Each class lists its
    /// fields once, so a field can never be saved but not loaded, or left out of the fingerprint.
    /// </summary>
    public abstract class StateSync
    {
        /// <summary>True when loading. Each call then returns the saved value instead of the one passed in.</summary>
        public abstract bool Loading { get; }

        public abstract long Value(string name, long value);
        public abstract string Value(string name, string value);

        /// <summary>Starts a named group, or the next item when inside a list.</summary>
        protected abstract void Open(string name);
        protected abstract void Close();
        protected abstract int OpenList(string name, int count);
        protected abstract void CloseList();

        public ulong Value(string name, ulong value) => unchecked((ulong)Value(name, (long)value));
        public int Value(string name, int value) => checked((int)Value(name, (long)value));
        public bool Value(string name, bool value)
        {
            long stored = Value(name, value ? 1L : 0L);
            if (stored != 0 && stored != 1) throw new System.FormatException(name + " must be 0 or 1.");
            return stored == 1;
        }
        public Fix Value(string name, Fix value) => Fix.FromRaw(Value(name, value.Raw));
        public Money Value(string name, Money value) => Money.FromCents(Value(name, value.Cents));
        public GameDate Value(string name, GameDate value) => GameDate.FromDayNumber(Value(name, value.DayNumber));

        public void Group(string name, Action<StateSync> body)
        {
            Open(name);
            body(this);
            Close();
        }

        /// <summary>Handles a list whose items may be replaced. When loading, items are passed in as default.</summary>
        public void List<T>(string name, List<T> list, Func<StateSync, T, T> item)
        {
            int count = OpenList(name, list.Count);
            if (Loading) list.Clear();
            for (int i = 0; i < count; i++)
            {
                Open("");
                T value = item(this, Loading ? default! : list[i]);
                if (Loading) list.Add(value);
                Close();
            }
            CloseList();
        }
    }

    /// <summary>Feeds state into a fingerprint. Names are left out, so renaming a field changes nothing.</summary>
    public sealed class HashSync : StateSync
    {
        private readonly StateHasher _hash;

        public HashSync(StateHasher hash) { _hash = hash; }

        public override bool Loading => false;

        public override long Value(string name, long value)
        {
            _hash.Write(value);
            return value;
        }

        public override string Value(string name, string value)
        {
            _hash.Write(value);
            return value;
        }

        protected override void Open(string name) { }
        protected override void Close() { }

        protected override int OpenList(string name, int count)
        {
            _hash.Write((long)count);
            return count;
        }

        protected override void CloseList() { }
    }
}
