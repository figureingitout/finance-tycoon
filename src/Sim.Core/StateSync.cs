using System;
using System.Collections.Generic;
using System.Text;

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

        /// <summary>Handles many whole numbers as one short piece of text, for price history and holdings.</summary>
        public virtual void Packed(string name, List<long> values)
        {
            if (!Loading)
            {
                Value(name, PackedNumbers.Pack(values));
                return;
            }
            values.Clear();
            PackedNumbers.Unpack(Value(name, ""), values);
        }

        private long[] _row = new long[64];

        /// <summary>Room for a long row of numbers, used again for every row. Price history is most of a save, so that copying it once less counts.</summary>
        public long[] Row(int count)
        {
            if (_row.Length < count) _row = new long[Math.Max(count, _row.Length * 2)];
            return _row;
        }

        /// <summary>The same as <see cref="Packed"/> for the first numbers in <see cref="Row"/>. Not for loading.</summary>
        public virtual void PackRow(string name, int count) => Value(name, PackedNumbers.Pack(new ArraySegment<long>(_row, 0, count)));

        /// <summary>Puts a saved row of numbers into <see cref="Row"/>.</summary>
        /// <returns>How many there are.</returns>
        public int UnpackRow(string name)
        {
            string text = Value(name, "");
            return PackedNumbers.Unpack(text, Row(PackedNumbers.CountIn(text)));
        }
    }

    /// <summary>
    /// Whole numbers as text, five bits to a letter and as few letters as each number needs. Numbers start at a letter of
    /// their own, so that compression finds what repeats. Saves up to format 22 have them in bytes, written as Base64.
    /// </summary>
    public static class PackedNumbers
    {
        private const char Mark = '~';
        private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
        private const int Bits = 5, More = 1 << Bits;
        private static readonly int[] Meaning = Meanings();

        private static int[] Meanings()
        {
            var meaning = new int[128];
            for (int i = 0; i < meaning.Length; i++) meaning[i] = Letters.IndexOf((char)i);
            return meaning;
        }

        public static string Pack(IReadOnlyList<long> values)
        {
            var text = new StringBuilder(values.Count * 2 + 1);
            text.Append(Mark);
            for (int i = 0; i < values.Count; i++)
            {
                ulong left = unchecked((ulong)((values[i] << 1) ^ (values[i] >> 63)));
                while (left >= More)
                {
                    text.Append(Letters[(int)(left & (More - 1)) | More]);
                    left >>= Bits;
                }
                text.Append(Letters[(int)left]);
            }
            return text.ToString();
        }

        /// <summary>How many numbers a text holds.</summary>
        internal static int CountIn(string text)
        {
            int count = 0;
            if (text.Length > 0 && text[0] == Mark)
            {
                for (int i = 1; i < text.Length; i++) if (text[i] < Meaning.Length && Meaning[text[i]] < More) count++;
                return count;
            }
            foreach (byte part in Convert.FromBase64String(text)) if (part < 0x80) count++;
            return count;
        }

        public static void Unpack(string text, List<long> values)
        {
            var row = new long[CountIn(text)];
            Unpack(text, row);
            if (values.Capacity < values.Count + row.Length) values.Capacity = values.Count + row.Length;
            values.AddRange(row);
        }

        /// <returns>How many numbers there were.</returns>
        internal static int Unpack(string text, long[] into)
        {
            int count = 0, shift = 0;
            ulong value = 0;
            if (text.Length == 0 || text[0] != Mark)
            {
                foreach (byte part in Convert.FromBase64String(text)) Take(into, (ulong)(part & 0x7F), 7, (part & 0x80) != 0, ref count, ref value, ref shift);
            }
            else
            {
                for (int i = 1; i < text.Length; i++)
                {
                    int part = text[i] < Meaning.Length ? Meaning[text[i]] : -1;
                    if (part < 0) throw new FormatException("A packed number has a letter that means nothing.");
                    Take(into, (ulong)(part & (More - 1)), Bits, (part & More) != 0, ref count, ref value, ref shift);
                }
            }
            if (shift != 0) throw new FormatException("A packed number is cut off.");
            return count;
        }

        private static void Take(long[] into, ulong part, int bits, bool more, ref int count, ref ulong value, ref int shift)
        {
            if (shift > 63) throw new FormatException("A packed number is too long.");
            value |= part << shift;
            shift += bits;
            if (more) return;
            into[count++] = unchecked((long)(value >> 1) ^ -(long)(value & 1));
            value = 0;
            shift = 0;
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

        public override void Packed(string name, List<long> values)
        {
            _hash.Write((long)values.Count);
            foreach (long value in values) _hash.Write(value);
        }

        public override void PackRow(string name, int count)
        {
            _hash.Write((long)count);
            _hash.Write(Row(count), count);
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
