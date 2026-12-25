using System;

namespace Tycoon.Sim.Core
{
    /// <summary>Counts game hours. Tick 0 is midnight on the era's start date.</summary>
    public sealed class GameClock
    {
        public const int TicksPerDay = 24;
        public const int MarketOpenHour = 9;
        public const int MarketCloseHour = 17;

        public GameClock(GameDate start)
        {
            Start = start;
            Today = start;
        }

        public GameDate Start { get; private set; }
        public GameDate Today { get; private set; }
        public long Tick { get; private set; }
        public int Hour => (int)(Tick % TicksPerDay);
        public bool IsStockMarketOpen => !Today.IsWeekend && Hour >= MarketOpenHour && Hour < MarketCloseHour;

        /// <summary>Moves one hour forward. Returns true when a new day has begun.</summary>
        public bool Advance()
        {
            Tick = checked(Tick + 1);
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
            Today = Start.AddDays(Tick / TicksPerDay);
        }
    }
}
