using System;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Markets
{
    /// <summary>An order waiting in a book.</summary>
    public struct BookOrder
    {
        public long Id;
        public int Trader;

        /// <summary>The worst price the trader accepts, in ten-thousandths of a dollar.</summary>
        public long Price;
        public long Shares;

        /// <summary>True if it stays after today's close.</summary>
        public bool Lasting;
    }

    /// <summary>
    /// One side of a book, best price first and oldest first within a price. Kept in one array, so that millions of
    /// AI orders create no garbage for the phone to clean up.
    /// </summary>
    public sealed class BookSide
    {
        private readonly bool _buying;
        private BookOrder[] _orders = new BookOrder[32];
        private int _first;
        private int _count;

        public BookSide(bool buying) { _buying = buying; }

        public int Count => _count;
        public ref BookOrder this[int index] => ref _orders[_first + index];

        /// <summary>True if <paramref name="price"/> is at least as good for the other side as <paramref name="limit"/> asks.</summary>
        private bool Better(long price, long than) => _buying ? price > than : price < than;

        public void Add(in BookOrder order)
        {
            if (_first + _count == _orders.Length) MakeRoom();
            int at = _first + _count;
            while (at > _first && Better(order.Price, _orders[at - 1].Price))
            {
                _orders[at] = _orders[at - 1];
                at--;
            }
            _orders[at] = order;
            _count++;
        }

        private void MakeRoom()
        {
            BookOrder[] target = _count * 2 > _orders.Length ? new BookOrder[_orders.Length * 2] : _orders;
            Array.Copy(_orders, _first, target, 0, _count);
            _orders = target;
            _first = 0;
        }

        public void RemoveFirst()
        {
            _first++;
            _count--;
            if (_count == 0) _first = 0;
        }

        public void RemoveAt(int index)
        {
            if (index == 0)
            {
                RemoveFirst();
                return;
            }
            _count--;
            if (index * 2 > _count)
            {
                for (int i = _first + index; i < _first + _count; i++) _orders[i] = _orders[i + 1];
                return;
            }

            // Most orders that go were near the best price, so the few before them move instead.
            for (int i = _first + index; i > _first; i--) _orders[i] = _orders[i - 1];
            _first++;
        }

        /// <summary>Removes every order of some traders, from the first one up to but not including the second.</summary>
        public void RemoveOf(int trader, int before)
        {
            int kept = _first + _count;
            for (int i = _first + _count - 1; i >= _first; i--)
            {
                int who = _orders[i].Trader;
                if (who >= trader && who < before) continue;
                kept--;
                if (kept != i) _orders[kept] = _orders[i];
            }
            _count -= kept - _first;
            _first = _count == 0 ? 0 : kept;
        }

        public int Find(long id)
        {
            for (int i = 0; i < _count; i++)
            {
                if (_orders[_first + i].Id == id) return i;
            }
            return -1;
        }

        internal void Sync(StateSync s, string name)
        {
            var numbers = new System.Collections.Generic.List<long>(_count * 5);
            for (int i = 0; i < _count; i++)
            {
                BookOrder order = this[i];
                numbers.Add(order.Id);
                numbers.Add(order.Trader);
                numbers.Add(order.Price);
                numbers.Add(order.Shares);
                numbers.Add(order.Lasting ? 1 : 0);
            }
            s.Packed(name, numbers);
            if (!s.Loading) return;
            if (numbers.Count % 5 != 0) throw new ArgumentException("An order book is damaged.");
            _first = _count = 0;
            for (int i = 0; i < numbers.Count; i += 5)
                Add(new BookOrder { Id = numbers[i], Trader = (int)numbers[i + 1], Price = numbers[i + 2], Shares = numbers[i + 3], Lasting = numbers[i + 4] == 1 });
        }
    }
}
