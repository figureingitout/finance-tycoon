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

        /// <summary>The same candle once its period is over. Three digits of volume are plenty for a chart, and keep saves small.</summary>
        internal Candle Finished()
        {
            long unit = 1;
            while (Volume / unit >= 1_000) unit *= 10;
            return new Candle(Date, Hour, Open, High, Low, Close, Volume / unit * unit);
        }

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

    /// <summary>
    /// The newest candles of one kind, oldest first. Dropping the oldest one only moves the start, because copying all the
    /// others every time would take longer than all the trading.
    /// </summary>
    internal sealed class CandleStrip : IReadOnlyList<Candle>
    {
        private readonly int _kept;
        private Candle[] _items = new Candle[8];
        private int _first;

        public CandleStrip(int kept) { _kept = kept; }

        public int Count { get; private set; }
        public Candle this[int index]
        {
            get => index >= 0 && index < Count ? _items[_first + index] : throw new ArgumentOutOfRangeException(nameof(index));
            set => _items[_first + index] = value;
        }

        public Candle Last => _items[_first + Count - 1];

        public void Add(Candle candle)
        {
            if (Count == _kept) DropFirst(1);
            if (_first + Count == _items.Length)
            {
                Candle[] from = _items;
                if (Count > _items.Length * 3 / 4) _items = new Candle[Math.Min(_items.Length * 2, _kept + _kept / 2 + 8)];
                Array.Copy(from, _first, _items, 0, Count);
                _first = 0;
            }
            _items[_first + Count++] = candle;
        }

        public void DropLast() => Count--;

        public void DropFirst(int count)
        {
            _first += count;
            Count -= count;
        }

        /// <summary>Keeps only the newest ones.</summary>
        public void Shorten(int count)
        {
            if (Count > count) DropFirst(Count - count);
        }

        public void Clear() => _first = Count = 0;

        /// <summary>Room for this many, and an eighth more so that the next ones fit too. Only for an empty strip.</summary>
        public void MakeRoom(int count)
        {
            count = Math.Min(count, _kept);
            if (_items.Length < count) _items = new Candle[Math.Min(count + count / 8 + 8, _kept + _kept / 2 + 8)];
        }

        public List<Candle> GetRange(int start, int count)
        {
            var part = new List<Candle>(count);
            for (int i = start; i < start + count; i++) part.Add(this[i]);
            return part;
        }

        public IEnumerator<Candle> GetEnumerator()
        {
            for (int i = 0; i < Count; i++) yield return this[i];
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public enum ChartRange
    {
        Day = 1,
        Week = 2,

        /// <summary>Ten days of trading between the bells, half an hour at a time.</summary>
        TenDays = 3,
        Month = 4,
        Quarter = 5,
        Year = 6,

        /// <summary>Everything that is kept: up to 50 years.</summary>
        All = 7,
    }

    /// <summary>
    /// Turns trades into candles for the 1D, 1W, 10D, 1M, 3M, 1Y and all-time charts. Old detail is dropped, so a 50-year run
    /// keeps the same small footprint per stock: a day of five-minute candles, 168 hourly, 195 half-hour, 504 daily and 2,600 weekly ones at most.
    /// </summary>
    public sealed class CandleSeries
    {
        public const int MinutesInSlot = 5;
        public const int SlotsPerHour = 60 / MinutesInSlot;
        public const int SlotsPerDay = SlotsPerHour * GameClock.TicksPerDay;
        public const int FineKept = SlotsPerDay;
        public const int HourlyKept = 168;
        public const int HalvesPerDay = 2 * GameClock.TicksPerDay;

        /// <summary>From the opening bell to the closing bell.</summary>
        public const int HalvesInSession = (MarketHours.CloseHour - MarketHours.OpenHour) * 2 - 1;
        public const int DaysOfHalves = 10;

        /// <summary>Five days more than the chart shows, for the averages.</summary>
        public const int HalvesKept = (DaysOfHalves + 5) * HalvesInSession;
        public const int DailyKept = 504;
        public const int WeeklyKept = 2600;

        /// <summary>How much of a future's chart is kept when the next month takes its place.</summary>
        public const int RolledDaysKept = 130;
        private const int RolledWeeksKept = 104;

        /// <summary>
        /// Four days of half hours for things that trade day and night, about as many candles as ten days between the bells,
        /// and two days more for the averages.
        /// </summary>
        public const int DaysAroundTheClock = 4;
        private const int HalvesKeptAroundTheClock = (DaysAroundTheClock + 2) * HalvesPerDay;
        private bool _aroundTheClock;

        /// <summary>True for things that trade day and night, every day. Days then are those of the calendar. Set before the first trade.</summary>
        public bool AroundTheClock
        {
            get => _aroundTheClock;
            internal set
            {
                if (value == _aroundTheClock) return;
                _aroundTheClock = value;
                _halves = new CandleStrip(value ? HalvesKeptAroundTheClock : HalvesKept);
            }
        }

        /// <summary>For pages only: what a price is for, as a power of ten. See the coins.</summary>
        public int Power { get; set; }

        private readonly CandleStrip _fine = new CandleStrip(FineKept);
        private readonly CandleStrip _hourly = new CandleStrip(HourlyKept);
        private CandleStrip _halves = new CandleStrip(HalvesKept);
        private readonly CandleStrip _daily = new CandleStrip(DailyKept);
        private readonly CandleStrip _weekly = new CandleStrip(WeeklyKept);

        /// <summary>Five minutes each. <see cref="Candle.Hour"/> counts five-minute slots since midnight here.</summary>
        public IReadOnlyList<Candle> Fine => _fine;
        public IReadOnlyList<Candle> Hourly => _hourly;

        /// <summary>
        /// Half an hour each, between the bells only for things that have an opening bell. <see cref="Candle.Hour"/> counts half hours since midnight here. While
        /// the main hours are over, the newest candle is everything since the closing bell, as half hour 0 of the next workday.
        /// </summary>
        public IReadOnlyList<Candle> Halves => _halves;

        /// <summary>By trading day: what trades after the closing bell counts for the next workday.</summary>
        public IReadOnlyList<Candle> Daily => _daily;
        public IReadOnlyList<Candle> Weekly => _weekly;

        /// <summary>Records a trade. Trades must arrive in time order.</summary>
        public void Add(GameDate date, int hour, int minute, long price, long volume)
        {
            if (price <= 0) throw new ArgumentOutOfRangeException(nameof(price), "A trade needs a price above zero.");
            if (volume < 0) throw new ArgumentOutOfRangeException(nameof(volume));
            if (hour < 0 || hour >= GameClock.TicksPerDay) throw new ArgumentOutOfRangeException(nameof(hour));
            if (minute < 0 || minute >= 60) throw new ArgumentOutOfRangeException(nameof(minute));
            if (_hourly.Count > 0)
            {
                Candle last = _hourly[_hourly.Count - 1];
                if (date < last.Date || (date == last.Date && hour < last.Hour))
                    throw new ArgumentException("Trades must arrive in time order.", nameof(date));
            }
            int slot = hour * SlotsPerHour + minute / MinutesInSlot;
            if (_fine.Count > 0 && _fine[_fine.Count - 1].Date == date) slot = Math.Max(slot, _fine[_fine.Count - 1].Hour);
            Put(_fine, date, slot, price, volume);
            Put(_hourly, date, hour, price, volume);
            if (AroundTheClock)
            {
                PutHalf(date, hour * 2 + minute / 30, price, volume);
                Put(_daily, date, 0, price, volume);
                Put(_weekly, date.AddDays(1 - date.Weekday), 0, price, volume);
                return;
            }
            GameDate day = MarketHours.TradingDay(date, hour);

            // Games from before the market traded around the clock may already have a candle for a later day.
            if (_daily.Count > 0 && day < _daily[_daily.Count - 1].Date) day = _daily[_daily.Count - 1].Date;
            PutHalf(day, MarketHours.SessionAt(date.IsWeekend, hour, minute) == MarketSession.Main ? hour * 2 + minute / 30 : 0, price, volume);
            Put(_daily, day, 0, price, volume);
            Put(_weekly, day.AddDays(1 - day.Weekday), 0, price, volume);
        }

        /// <summary>The candles to draw. 1D has five-minute candles, 1W is hourly, 10D has half hours between the bells, 1M and 3M are daily and 1Y is weekly. All time is grouped to about 130 candles at most.</summary>
        public IReadOnlyList<Candle> For(ChartRange range)
        {
            switch (range)
            {
                case ChartRange.Day: return LastDay();
                case ChartRange.Week: return Since(_hourly, LastHour().AddDays(-6));
                case ChartRange.TenDays: return LastTenDays();
                case ChartRange.Month: return Since(_daily, LastDate().AddDays(-30));
                case ChartRange.Quarter: return Since(_daily, LastDate().AddDays(-90));
                case ChartRange.Year: return Since(_weekly, LastDate().AddDays(-364));
                case ChartRange.All: return Grouped(_weekly);
                default: throw new ArgumentOutOfRangeException(nameof(range));
            }
        }

        /// <summary>Joins weeks into months, quarters or half years, so that 50 years still fit across a phone.</summary>
        private static IReadOnlyList<Candle> Grouped(CandleStrip weeks)
        {
            const int WeeksPerYear = 52;
            if (weeks.Count <= WeeksPerYear * 5 / 2) return weeks.GetRange(0, weeks.Count);
            int months = weeks.Count <= WeeksPerYear * 10 ? 1 : weeks.Count <= WeeksPerYear * 30 ? 3 : 6;
            var groups = new List<Candle>();
            int current = -1;
            foreach (Candle week in weeks)
            {
                int group = (week.Date.Year * 12 + week.Date.Month - 1) / months;
                if (group != current)
                {
                    groups.Add(week);
                    current = group;
                    continue;
                }
                Candle sum = groups[groups.Count - 1];
                groups[groups.Count - 1] = new Candle(sum.Date, 0, sum.Open, Math.Max(sum.High, week.High), Math.Min(sum.Low, week.Low), week.Close,
                    checked(sum.Volume + week.Volume));
            }
            return groups;
        }

        /// <summary>The last 24 hours.</summary>
        private IReadOnlyList<Candle> LastDay()
        {
            if (_fine.Count == 0) return _fine.GetRange(0, 0);
            Candle last = _fine[_fine.Count - 1];
            long after = SlotOf(last) - SlotsPerDay;
            int start = _fine.Count;
            while (start > 0 && SlotOf(_fine[start - 1]) > after) start--;
            return _fine.GetRange(start, _fine.Count - start);
        }

        /// <summary>Ten days between the bells, and what has happened since the last closing bell.</summary>
        private IReadOnlyList<Candle> LastTenDays()
        {
            if (AroundTheClock) return _halves.GetRange(Math.Max(0, _halves.Count - DaysAroundTheClock * HalvesPerDay), Math.Min(_halves.Count, DaysAroundTheClock * HalvesPerDay));
            int start = _halves.Count, days = 0;
            while (start > 0)
            {
                Candle candle = _halves[start - 1];
                bool newDay = start == _halves.Count || candle.Date != _halves[start].Date;
                if (newDay && candle.Hour > 0 && ++days > DaysOfHalves) break;
                start--;
            }
            return _halves.GetRange(start, _halves.Count - start);
        }

        private static long SlotOf(Candle candle) => candle.Date.DayNumber * SlotsPerDay + candle.Hour;
        private GameDate LastHour() => _hourly.Count == 0 ? GameDate.FromDayNumber(0) : _hourly[_hourly.Count - 1].Date;
        private GameDate LastDate() => _daily.Count == 0 ? GameDate.FromDayNumber(0) : _daily[_daily.Count - 1].Date;

        private static IReadOnlyList<Candle> Since(CandleStrip candles, GameDate first)
        {
            int start = candles.Count;
            while (start > 0 && candles[start - 1].Date.DayNumber >= first.DayNumber) start--;
            return candles.GetRange(start, candles.Count - start);
        }

        /// <param name="half">0 outside the main hours.</param>
        private void PutHalf(GameDate day, int half, long price, long volume)
        {
            if (_halves.Count > 0 && (half > 0 || AroundTheClock))
            {
                Candle last = _halves.Last;
                if (AroundTheClock)
                {
                    bool same = last.Date == day && last.Hour == half;
                    _halves[_halves.Count - 1] = same ? last.With(price, volume) : last.Finished();
                    if (!same) _halves.Add(new Candle(day, half, last.Close, Math.Max(last.Close, price), Math.Min(last.Close, price), price, volume));
                    return;
                }

                // The candle of the evening and the night ends with the opening bell.
                if (last.Hour == 0) _halves.DropLast();

                // Something that nobody watches trades a few times an hour. Between two trades its price was on the way.
                else if (last.Date == day && last.Hour < half)
                {
                    _halves[_halves.Count - 1] = last.Finished();
                    _halves.Add(new Candle(day, half, last.Close, Math.Max(last.Close, price), Math.Min(last.Close, price), price, volume));
                    return;
                }
            }
            Put(_halves, day, half, price, volume);
        }

        /// <summary>For games saved before there were half hours: the hours of the past week stand in for them.</summary>
        private void HalvesFromHours()
        {
            foreach (Candle hour in _hourly)
            {
                if (hour.Date.IsWeekend || hour.Hour < MarketHours.OpenHour || hour.Hour >= MarketHours.CloseHour) continue;
                _halves.Add(new Candle(hour.Date, hour.Hour == MarketHours.OpenHour ? hour.Hour * 2 + 1 : hour.Hour * 2, hour.Open, hour.High, hour.Low, hour.Close, hour.Volume));
            }
        }

        private static void Put(CandleStrip candles, GameDate date, int hour, long price, long volume)
        {
            int last = candles.Count - 1;
            if (last >= 0 && candles[last].Date == date && candles[last].Hour == hour)
            {
                candles[last] = candles[last].With(price, volume);
                return;
            }
            if (last >= 0) candles[last] = candles[last].Finished();
            candles.Add(new Candle(date, hour, price, price, price, price, volume));
        }

        /// <summary>For shares that ended: keeps the last year in little room.</summary>
        internal void Shorten()
        {
            foreach ((CandleStrip candles, int kept) in new[] { (_fine, 10), (_hourly, 10), (_halves, 10), (_daily, 31), (_weekly, 53) })
                candles.Shorten(kept);
        }

        /// <summary>Restates all prices after each share became several.</summary>
        internal void Split(int parts)
        {
            foreach (CandleStrip candles in new[] { _fine, _hourly, _halves, _daily, _weekly })
            {
                for (int i = 0; i < candles.Count; i++)
                {
                    Candle c = candles[i];
                    candles[i] = new Candle(c.Date, c.Hour, Rounded(c.Open / parts), Rounded(c.High / parts), Rounded(c.Low / parts), Rounded(c.Close / parts), checked(c.Volume * parts));
                }
            }
        }

        private long Rounded(long price) => AroundTheClock ? Math.Max(1, price) : Exchange.RoundPrice(price);

        /// <summary>Restates all prices after several cheap units became one.</summary>
        internal void Merge(int parts)
        {
            foreach (CandleStrip candles in new[] { _fine, _hourly, _halves, _daily, _weekly })
            {
                for (int i = 0; i < candles.Count; i++)
                {
                    Candle c = candles[i];
                    candles[i] = new Candle(c.Date, c.Hour, checked(c.Open * parts), checked(c.High * parts), checked(c.Low * parts), checked(c.Close * parts), c.Volume / parts);
                }
            }
        }

        /// <summary>
        /// One future ended and the next takes over its chart. The old prices are moved by the difference, so that the
        /// change of contract does not look like a gain or a loss.
        /// </summary>
        internal void Roll(long before, long now)
        {
            foreach ((CandleStrip candles, int kept) in new[] { (_fine, FineKept), (_hourly, HourlyKept), (_halves, HalvesKept), (_daily, RolledDaysKept), (_weekly, RolledWeeksKept) })
            {
                candles.Shorten(kept);
                for (int i = 0; i < candles.Count; i++)
                {
                    Candle c = candles[i];
                    candles[i] = new Candle(c.Date, c.Hour, Rolled(c.Open, before, now), Rolled(c.High, before, now), Rolled(c.Low, before, now), Rolled(c.Close, before, now), c.Volume);
                }
            }
        }

        private static long Rolled(long price, long before, long now) => Exchange.RoundPrice(WideMath.MulDiv(price, now, before));

        internal void Clear()
        {
            _fine.Clear();
            _hourly.Clear();
            _halves.Clear();
            _daily.Clear();
            _weekly.Clear();
        }

        public void Sync(StateSync s)
        {
            Sync(s, "fine", _fine, SlotsPerDay);
            Sync(s, "hourly", _hourly, GameClock.TicksPerDay);
            if (!Sync(s, "halves", _halves, HalvesPerDay)) HalvesFromHours();
            Sync(s, "daily", _daily, GameClock.TicksPerDay);
            Sync(s, "weekly", _weekly, GameClock.TicksPerDay);
        }

        /// <summary>
        /// Each candle is stored as differences from the one before, first all the times, then all the opening prices and so on,
        /// which keeps saves small. Saves up to format 22 have the numbers candle by candle.
        /// </summary>
        /// <returns>False if this chart did not exist when the game was saved.</returns>
        private static bool Sync(StateSync s, string name, CandleStrip candles, int perDay)
        {
            if (s.Loading)
            {
                int read = s.UnpackRow(name);
                candles.Clear();
                if (read == 0) return false;
                if (read % Fields != 1) throw new ArgumentException("Price history is damaged.");
                candles.MakeRoom(read / Fields);
                Read(s.Row(read), candles, perDay, read / Fields);
                return true;
            }

            // Share prices are mostly whole cents, so counting in cents makes them shorter. An index is finer than that. A minus means that the numbers are in columns.
            int count = candles.Count;
            long unit = Exchange.Tick;
            for (int i = 0; i < count && unit != 1; i++)
            {
                Candle c = candles[i];
                if (c.Open % Exchange.Tick != 0 || c.High % Exchange.Tick != 0 || c.Low % Exchange.Tick != 0 || c.Close % Exchange.Tick != 0) unit = 1;
            }
            long[] all = s.Row(count * Fields + 1);
            all[0] = -unit;
            long time = 0, price = 0;
            for (int i = 0; i < count; i++)
            {
                Candle c = candles[i];
                long now = c.Date.DayNumber * perDay + c.Hour;
                int zeros = Zeros(c.Volume, out long digits);
                all[1 + i] = now - time;
                all[1 + count + i] = (c.Open - price) / unit;
                all[1 + count * 2 + i] = (c.High - c.Open) / unit;
                all[1 + count * 3 + i] = (c.Open - c.Low) / unit;
                all[1 + count * 4 + i] = (c.Close - c.Open) / unit;
                all[1 + count * 5 + i] = digits * MostZeros + zeros;
                time = now;
                price = c.Close;
            }
            s.PackRow(name, count * Fields + 1);
            return true;
        }

        private static void Read(long[] numbers, CandleStrip candles, int perDay, int count)
        {
            // Saves up to format 22 have the numbers candle by candle.
            bool columns = numbers[0] < 0;
            int step = columns ? 1 : Fields, next = columns ? count : 1;
            long unit = Math.Abs(numbers[0]), time = 0, price = 0;
            for (int i = 0; i < count; i++)
            {
                int at = 1 + i * step;
                time = checked(time + numbers[at]);
                long open = checked(price + numbers[at + next] * unit);
                price = checked(open + numbers[at + next * 4] * unit);
                candles.Add(new Candle(GameDate.FromDayNumber(time / perDay), (int)(time % perDay), open,
                    checked(open + numbers[at + next * 2] * unit), checked(open - numbers[at + next * 3] * unit), price, WithZeros(numbers[at + next * 5])));
            }
        }

        private const int MostZeros = 20;
        private const int Fields = 6;

        /// <summary>Splits 4,830,000 into 483 and four zeros, which is shorter to store.</summary>
        private static int Zeros(long volume, out long digits)
        {
            int zeros = 0;
            digits = volume;
            while (digits != 0 && digits % 10 == 0)
            {
                digits /= 10;
                zeros++;
            }
            return zeros;
        }

        private static long WithZeros(long stored)
        {
            long volume = stored / MostZeros;
            for (long zeros = stored % MostZeros; zeros > 0; zeros--) volume = checked(volume * 10);
            return volume;
        }

        public void WriteTo(StateHasher hash)
        {
            foreach (CandleStrip candles in new[] { _fine, _hourly, _halves, _daily, _weekly })
            {
                hash.Write((long)candles.Count);
                foreach (Candle candle in candles) candle.WriteTo(hash);
            }
        }
    }
}
