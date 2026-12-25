using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Markets
{
    /// <summary>Trading over one period. Prices are in ten-thousandths of a dollar, so $12.34 is 123400.</summary>
    public readonly struct Candle
    {
        public readonly GameDate Date;
        public readonly int Hour;
        public readonly long Open;
        public readonly long High;
        public readonly long Low;
        public readonly long Close;
        public readonly long Volume;

        public Candle(GameDate date, int hour, long open, long high, long low, long close, long volume)
        {
            Date = date;
            Hour = hour;
            Open = open;
            High = high;
            Low = low;
            Close = close;
            Volume = volume;
        }

        internal Candle With(long price, long volume) => new Candle(Date, Hour, Open, Math.Max(High, price), Math.Min(Low, price),
            price, checked(Volume + volume));

        public void WriteTo(StateHasher hash)
        {
            hash.Write(Date.DayNumber);
            hash.Write((long)Hour);
            hash.Write(Open);
            hash.Write(High);
            hash.Write(Low);
            hash.Write(Close);
            hash.Write(Volume);
        }
    }

    public enum ChartRange
    {
        Day = 1,
        Week = 2,
        Month = 3,
        Year = 4,
    }

    /// <summary>
    /// Turns trades into candles for the 1D, 1W, 1M and 1Y charts. Old detail is dropped, so a 50-year run
    /// keeps the same small footprint per stock: 60 hourly, 504 daily and 2,600 weekly candles at most.
    /// </summary>
    public sealed class CandleSeries
    {
        public const int HourlyKept = 60;
        public const int DailyKept = 504;
        public const int WeeklyKept = 2600;

        private readonly List<Candle> _hourly = new List<Candle>();
        private readonly List<Candle> _daily = new List<Candle>();
        private readonly List<Candle> _weekly = new List<Candle>();

        public IReadOnlyList<Candle> Hourly => _hourly;
        public IReadOnlyList<Candle> Daily => _daily;
        public IReadOnlyList<Candle> Weekly => _weekly;

        /// <summary>Records a trade. Trades must arrive in time order.</summary>
        public void Add(GameDate date, int hour, long price, long volume)
        {
            if (price <= 0) throw new ArgumentOutOfRangeException(nameof(price), "A trade needs a price above zero.");
            if (volume < 0) throw new ArgumentOutOfRangeException(nameof(volume));
            if (hour < 0 || hour >= GameClock.TicksPerDay) throw new ArgumentOutOfRangeException(nameof(hour));
            if (_hourly.Count > 0)
            {
                Candle last = _hourly[_hourly.Count - 1];
                if (date < last.Date || (date == last.Date && hour < last.Hour))
                    throw new ArgumentException("Trades must arrive in time order.", nameof(date));
            }
            Put(_hourly, HourlyKept, date, hour, price, volume);
            Put(_daily, DailyKept, date, 0, price, volume);
            Put(_weekly, WeeklyKept, date.AddDays(1 - date.Weekday), 0, price, volume);
        }

        /// <summary>The candles to draw. 1D and 1W are hourly, 1M is daily and 1Y is weekly.</summary>
        public IReadOnlyList<Candle> For(ChartRange range)
        {
            switch (range)
            {
                case ChartRange.Day: return Since(_hourly, LastDate());
                case ChartRange.Week: return Since(_hourly, LastDate().AddDays(-6));
                case ChartRange.Month: return Since(_daily, LastDate().AddDays(-30));
                case ChartRange.Year: return Since(_weekly, LastDate().AddDays(-364));
                default: throw new ArgumentOutOfRangeException(nameof(range));
            }
        }

        private GameDate LastDate() => _daily.Count == 0 ? GameDate.FromDayNumber(0) : _daily[_daily.Count - 1].Date;

        private static IReadOnlyList<Candle> Since(List<Candle> candles, GameDate first)
        {
            int start = candles.Count;
            while (start > 0 && candles[start - 1].Date.DayNumber >= first.DayNumber) start--;
            return candles.GetRange(start, candles.Count - start);
        }

        private static void Put(List<Candle> candles, int kept, GameDate date, int hour, long price, long volume)
        {
            int last = candles.Count - 1;
            if (last >= 0 && candles[last].Date == date && candles[last].Hour == hour)
            {
                candles[last] = candles[last].With(price, volume);
                return;
            }
            if (candles.Count == kept) candles.RemoveAt(0);
            candles.Add(new Candle(date, hour, price, price, price, price, volume));
        }

        /// <summary>Restates all prices after each share became several.</summary>
        internal void Split(int parts)
        {
            foreach (List<Candle> candles in new[] { _hourly, _daily, _weekly })
            {
                for (int i = 0; i < candles.Count; i++)
                {
                    Candle c = candles[i];
                    candles[i] = new Candle(c.Date, c.Hour, Math.Max(1, c.Open / parts), Math.Max(1, c.High / parts), Math.Max(1, c.Low / parts),
                        Math.Max(1, c.Close / parts), checked(c.Volume * parts));
                }
            }
        }

        public void Sync(StateSync s)
        {
            Sync(s, "hourly", _hourly);
            Sync(s, "daily", _daily);
            Sync(s, "weekly", _weekly);
        }

        /// <summary>Each candle is stored as differences from the one before, which keeps saves small.</summary>
        private static void Sync(StateSync s, string name, List<Candle> candles)
        {
            const int Fields = 6;
            var numbers = new List<long>(candles.Count * Fields);
            long time = 0, price = 0;
            foreach (Candle c in candles)
            {
                long now = c.Date.DayNumber * GameClock.TicksPerDay + c.Hour;
                numbers.Add(now - time);
                numbers.Add(c.Open - price);
                numbers.Add(c.High - c.Open);
                numbers.Add(c.Low - c.Open);
                numbers.Add(c.Close - c.Open);
                numbers.Add(c.Volume);
                time = now;
                price = c.Close;
            }
            s.Packed(name, numbers);
            if (!s.Loading) return;
            if (numbers.Count % Fields != 0) throw new ArgumentException("Price history is damaged.");
            candles.Clear();
            time = price = 0;
            for (int i = 0; i < numbers.Count; i += Fields)
            {
                time = checked(time + numbers[i]);
                long open = checked(price + numbers[i + 1]);
                price = checked(open + numbers[i + 4]);
                candles.Add(new Candle(GameDate.FromDayNumber(time / GameClock.TicksPerDay), (int)(time % GameClock.TicksPerDay), open,
                    checked(open + numbers[i + 2]), checked(open + numbers[i + 3]), price, numbers[i + 5]));
            }
        }

        public void WriteTo(StateHasher hash)
        {
            foreach (List<Candle> candles in new[] { _hourly, _daily, _weekly })
            {
                hash.Write((long)candles.Count);
                foreach (Candle candle in candles) candle.WriteTo(hash);
            }
        }
    }
}
