using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Tycoon.Sim.Core;

namespace Tycoon.Service
{
    /// <summary>Writes state as named JSON fields, so that later versions can still make sense of old saves.</summary>
    internal sealed class JsonStateWriter : StateSync
    {
        private readonly Stack<JContainer> _open = new Stack<JContainer>();

        private readonly List<PackLater>? _later;

        /// <param name="later">If given, long rows of numbers are only copied into it, and turned into text by <see cref="PackLater.Pack"/>.</param>
        public JsonStateWriter(JObject target, List<PackLater>? later = null)
        {
            _open.Push(target);
            _later = later;
        }

        public override bool Loading => false;

        public override long Value(string name, long value)
        {
            ((JObject)_open.Peek()).Add(name, value);
            return value;
        }

        public override string Value(string name, string value)
        {
            ((JObject)_open.Peek()).Add(name, value);
            return value;
        }

        public override void Packed(string name, List<long> values)
        {
            if (_later == null) base.Packed(name, values);
            else PackLater(name, values.ToArray());
        }

        public override void PackRow(string name, int count)
        {
            if (_later == null)
            {
                base.PackRow(name, count);
                return;
            }
            var values = new long[count];
            Array.Copy(Row(count), values, count);
            PackLater(name, values);
        }

        private void PackLater(string name, long[] values)
        {
            var place = new JValue("");
            ((JObject)_open.Peek()).Add(name, place);
            _later!.Add(new PackLater(place, values));
        }

        protected override void Open(string name) => Push(name, new JObject());
        protected override void Close() => _open.Pop();

        protected override int OpenList(string name, int count)
        {
            Push(name, new JArray());
            return count;
        }

        protected override void CloseList() => _open.Pop();

        private void Push(string name, JContainer child)
        {
            JContainer parent = _open.Peek();
            if (parent is JObject group) group.Add(name, child);
            else parent.Add(child);
            _open.Push(child);
        }
    }

    /// <summary>
    /// A row of numbers on its way into a save. Copying it takes no time, so the game can go on at once while another
    /// thread turns it into text.
    /// </summary>
    internal readonly struct PackLater
    {
        private readonly JValue _place;
        private readonly long[] _values;

        public PackLater(JValue place, long[] values)
        {
            _place = place;
            _values = values;
        }

        public void Pack() => _place.Value = PackedNumbers.Pack(_values);
    }

    /// <summary>Reads what <see cref="JsonStateWriter"/> wrote. Throws <see cref="InvalidDataException"/> if a field is missing.</summary>
    internal sealed class JsonStateReader : StateSync
    {
        private readonly Stack<JToken> _open = new Stack<JToken>();
        private readonly Stack<int> _position = new Stack<int>();

        public JsonStateReader(JObject source) { _open.Push(source); }

        public override bool Loading => true;

        public override long Value(string name, long value)
        {
            JToken found = Need(name);
            return found.Type == JTokenType.Integer ? found.Value<long>() : throw Damaged(name);
        }

        public override string Value(string name, string value)
        {
            JToken found = Need(name);
            return found.Type == JTokenType.String ? found.Value<string>()! : throw Damaged(name);
        }

        protected override void Open(string name)
        {
            JToken child;
            if (_open.Peek() is JArray list)
            {
                int at = _position.Pop();
                child = list[at];
                _position.Push(at + 1);
            }
            else child = Need(name);
            _open.Push(child is JObject ? child : throw Damaged(name));
        }

        protected override void Close() => _open.Pop();

        protected override int OpenList(string name, int count)
        {
            if (!(Need(name) is JArray list)) throw Damaged(name);
            _open.Push(list);
            _position.Push(0);
            return list.Count;
        }

        protected override void CloseList()
        {
            _open.Pop();
            _position.Pop();
        }

        private JToken Need(string name) => ((JObject)_open.Peek())[name] ?? throw Damaged(name);

        private static InvalidDataException Damaged(string name) => new InvalidDataException("\"" + name + "\" is missing or wrong.");
    }
}
