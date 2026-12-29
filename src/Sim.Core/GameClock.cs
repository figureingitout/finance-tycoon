using System;

namespace Tycoon.Sim.Core
{
    /// <summary>Counts game hours, and the minutes in them while someone watches. Tick 0 is midnight on the era's start date.</summary>
    public sealed class GameClock
    {
        public const int TicksPerDay = 24;
        public const int MarketOpenHour = 9;
        public const int MarketCloseHour = 16;

        public GameClock(GameDate start)
        {
            Start = start;
            Today = start;
        }

        public GameDate Start { get; private set; }
        public GameDate Today { get; private set; }
        public long Tick { get; private set; }
        public int Hour => (int)(Tick % TicksPerDay);

        /// <summary>Minutes since the hour began, from 0 to 59.</summary>
        public int Minute { get; private set; }

        /// <summary>The market never closes. This is true between the opening bell and the closing bell.</summary>
        public bool IsStockMarketOpen => MarketHours.SessionAt(Today.IsWeekend, Hour, Minute) == MarketSession.Main;

        /// <summary>Moves on within the hour.</summary>
        public void SetMinute(int minute)
        {
            if (minute < Minute || minute > 59) throw new ArgumentOutOfRangeException(nameof(minute));
            Minute = minute;
        }

        /// <summary>Moves to the start of the next hour. Returns true when a new day has begun.</summary>
        public bool Advance()
        {
            Tick = checked(Tick + 1);
            Minute = 0;
            if (Hour != 0) return false;
            Today = Today.AddDays(1);
            return true;
        }

        /// <summary>The first tick of the next calendar quarter.</summary>
        public long NextQuarterStart()
        {
            int month = Today.Quarter * 3 + 1;
            GameDate next = month > 12 ? GameDate.Of(Today.Year + 1, 1, 1) : GameDate.Of(Today.Year, month, 1);
            return checked((next.DayNumber - Start.DayNumber) * TicksPerDay);
        }

        public void Sync(StateSync s)
        {
            Start = s.Value("start", Start);
            Tick = s.Value("tick", Tick);
            Minute = s.Value("minute", Minute);
            Today = Start.AddDays(Tick / TicksPerDay);
        }
    }
}
