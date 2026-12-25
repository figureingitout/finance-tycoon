using System;
using System.Collections.Generic;
using System.Diagnostics;
using Tycoon.Sim.Core;

namespace Tycoon.SpeedTest
{
    /// <summary>
    /// Throwaway code. It does about as much work as the planned economy: 40 goods priced daily in 4 regions,
    /// thousands of tracked shipments and 62 stocks traded by AI. It is not the real economy and never will be.
    /// </summary>
    public static class GoodsSpeedTest
    {
        private const int Goods = 40, Regions = 4, FirmsPerMarket = 15, Books = 62, OrdersPerHour = 60, Days = 91;

        public readonly struct Result
        {
            public readonly long GoodsMs, ShipmentsMs, StocksMs;
            public readonly ulong Hash;
            public Result(long goods, long shipments, long stocks, ulong hash) { GoodsMs = goods; ShipmentsMs = shipments; StocksMs = stocks; Hash = hash; }
            public long TotalMs => GoodsMs + ShipmentsMs + StocksMs;
        }

        public static Result Quarter(ulong seed, int shipments)
        {
            var economy = new Economy(seed, shipments);
            var market = new Market(seed);
            var goods = new Stopwatch();
            var moving = new Stopwatch();
            var stocks = new Stopwatch();
            for (int day = 0; day < Days; day++)
            {
                goods.Start();
                economy.ClearMarkets();
                goods.Stop();
                moving.Start();
                economy.MoveShipments();
                moving.Stop();
                if (day % 7 >= 5) continue;
                stocks.Start();
                for (int hour = 0; hour < 8; hour++) market.Hour();
                stocks.Stop();
            }
            var hash = new StateHasher();
            economy.WriteTo(hash);
            market.WriteTo(hash);
            return new Result(goods.ElapsedMilliseconds, moving.ElapsedMilliseconds, stocks.ElapsedMilliseconds, hash.Value);
        }

        private struct Shipment
        {
            public int Good, From, To, Owner, Carrier, Legs;
            public long Units;
            public int DaysLeft, Delay;
        }

        private sealed class Economy
        {
            private readonly Rng _rng;
            private readonly long[] _price = new long[Goods * Regions];
            private readonly long[] _sellerCost, _sellerSize, _sellerStock, _buyerValue, _buyerNeed, _buyerStock;
            private readonly Shipment[] _shipments;
            private readonly long[] _routeLoad = new long[Regions * Regions * 3];
            private readonly long[] _arrived = new long[Goods * Regions];

            public Economy(ulong seed, int shipments)
            {
                _rng = Rng.ForStream(seed, "goods");
                int firms = Goods * Regions * FirmsPerMarket;
                _sellerCost = Fill(firms, 600_000, 900_000);
                _sellerSize = Fill(firms, 50, 500);
                _sellerStock = Fill(firms, 500, 5_000);
                _buyerValue = Fill(firms, 1_000_000, 1_600_000);
                _buyerNeed = Fill(firms, 50, 500);
                _buyerStock = Fill(firms, 100, 1_000);
                for (int i = 0; i < _price.Length; i++) _price[i] = 1_000_000;
                _shipments = new Shipment[shipments];
                for (int i = 0; i < shipments; i++) _shipments[i] = NewShipment();
            }

            private long[] Fill(int count, long low, long high)
            {
                var values = new long[count];
                for (int i = 0; i < count; i++) values[i] = low + _rng.NextBelow(high - low);
                return values;
            }

            private Shipment NewShipment()
            {
                int from = (int)_rng.NextBelow(Regions);
                int to = (from + 1 + (int)_rng.NextBelow(Regions - 1)) % Regions;
                return new Shipment
                {
                    Good = (int)_rng.NextBelow(Goods), From = from, To = to, Owner = (int)_rng.NextBelow(FirmsPerMarket), Carrier = (int)_rng.NextBelow(12),
                    Legs = 1 + (int)_rng.NextBelow(3), Units = 10 + _rng.NextBelow(200), DaysLeft = 2 + (int)_rng.NextBelow(20),
                };
            }

            /// <summary>Finds each good's price in each region from every seller and buyer, as the plan describes.</summary>
            public void ClearMarkets()
            {
                for (int market = 0; market < _price.Length; market++)
                {
                    int first = market * FirmsPerMarket;
                    long low = _price[market] * 9 / 10, high = _price[market] * 11 / 10;
                    for (int step = 0; step < 14; step++)
                    {
                        long middle = (low + high) / 2;
                        if (Supply(first, middle) >= Demand(first, middle)) high = middle; else low = middle;
                    }
                    long price = Math.Max(100_000, high);
                    _price[market] = price;
                    for (int i = first; i < first + FirmsPerMarket; i++)
                    {
                        long sold = Offer(i, price), bought = Want(i, price);
                        _sellerStock[i] = Math.Min(10_000, _sellerStock[i] - sold + _sellerSize[i]);
                        _buyerStock[i] = Math.Max(0, _buyerStock[i] + bought - _buyerNeed[i] + _arrived[market] / FirmsPerMarket);
                        _sellerCost[i] = Math.Max(100_000, _sellerCost[i] + _rng.NextBelow(2_001) - 1_000);
                    }
                    _arrived[market] = 0;
                }
            }

            private long Offer(int i, long price) =>
                price <= _sellerCost[i] ? 0 : Math.Min(_sellerStock[i], WideMath.MulDiv(_sellerSize[i] * 4, price - _sellerCost[i], price));

            private long Want(int i, long price) =>
                price >= _buyerValue[i] ? 0 : WideMath.MulDiv(_buyerNeed[i] * 4, _buyerValue[i] - price, _buyerValue[i] + _buyerStock[i] * 100);

            private long Supply(int first, long price)
            {
                long sum = 0;
                for (int i = first; i < first + FirmsPerMarket; i++) sum += Offer(i, price);
                return sum;
            }

            private long Demand(int first, long price)
            {
                long sum = 0;
                for (int i = first; i < first + FirmsPerMarket; i++) sum += Want(i, price);
                return sum;
            }

            /// <summary>Every load moves each day, can be delayed, shares route space and is unloaded on arrival.</summary>
            public void MoveShipments()
            {
                Array.Clear(_routeLoad, 0, _routeLoad.Length);
                for (int i = 0; i < _shipments.Length; i++)
                {
                    Shipment load = _shipments[i];
                    int route = (load.From * Regions + load.To) * 3 + load.Legs - 1;
                    _routeLoad[route] += load.Units;
                    if (load.Delay > 0) load.Delay--;
                    else if (_routeLoad[route] > 200_000 || _rng.NextBelow(1_000) < 5) load.Delay = 1 + (int)_rng.NextBelow(4);
                    else if (--load.DaysLeft == 0)
                    {
                        _arrived[load.Good * Regions + load.To] += load.Units;
                        load = NewShipment();
                    }
                    _shipments[i] = load;
                }
            }

            public void WriteTo(StateHasher hash)
            {
                foreach (long price in _price) hash.Write(price);
                foreach (long stock in _buyerStock) hash.Write(stock);
                foreach (Shipment load in _shipments) hash.Write(load.Units * 100 + load.DaysLeft);
            }
        }

        private readonly struct Order
        {
            public readonly long Price, Size;
            public Order(long price, long size) { Price = price; Size = size; }
        }

        private sealed class Market
        {
            private readonly Rng _rng;
            private readonly List<Order>[] _bids = new List<Order>[Books], _asks = new List<Order>[Books];
            private readonly long[] _last = new long[Books], _value = new long[Books], _volume = new long[Books];

            public Market(ulong seed)
            {
                _rng = Rng.ForStream(seed, "stocks");
                for (int i = 0; i < Books; i++)
                {
                    _bids[i] = new List<Order>();
                    _asks[i] = new List<Order>();
                    _last[i] = _value[i] = 1_000_000;
                }
            }

            public void Hour()
            {
                for (int book = 0; book < Books; book++)
                {
                    _value[book] = Math.Max(10_000, _value[book] + (_value[book] / 500) * (_rng.NextBelow(3) - 1));
                    if (_bids[book].Count > 60) _bids[book].RemoveRange(0, 30);
                    if (_asks[book].Count > 60) _asks[book].RemoveRange(0, 30);
                    for (int i = 0; i < OrdersPerHour; i++)
                    {
                        long around = (_last[book] + _value[book]) / 2;
                        long price = Math.Max(100, around + WideMath.MulDiv(around, _rng.NextBelow(2_001) - 1_000, 200_000) / 100 * 100);
                        Place(book, _rng.NextBelow(2) == 0, price, 1 + _rng.NextBelow(500));
                    }
                }
            }

            private void Place(int book, bool buy, long price, long size)
            {
                List<Order> other = buy ? _asks[book] : _bids[book];
                while (size > 0 && other.Count > 0)
                {
                    Order best = other[other.Count - 1];
                    if (buy ? best.Price > price : best.Price < price) break;
                    long traded = Math.Min(size, best.Size);
                    size -= traded;
                    _volume[book] += traded;
                    _last[book] = best.Price;
                    if (traded == best.Size) other.RemoveAt(other.Count - 1);
                    else other[other.Count - 1] = new Order(best.Price, best.Size - traded);
                }
                if (size == 0) return;
                List<Order> own = buy ? _bids[book] : _asks[book];
                int at = own.Count;
                while (at > 0 && (buy ? own[at - 1].Price >= price : own[at - 1].Price <= price)) at--;
                own.Insert(at, new Order(price, size));
            }

            public void WriteTo(StateHasher hash)
            {
                for (int i = 0; i < Books; i++)
                {
                    hash.Write(_last[i]);
                    hash.Write(_volume[i]);
                }
            }
        }
    }
}
