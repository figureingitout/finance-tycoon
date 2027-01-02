namespace Tycoon.Sim.Core
{
    /// <summary>The four parts of a trading day. Weekends trade like the night.</summary>
    public enum MarketSession
    {
        /// <summary>8 PM to 4 AM, and all weekend. Hardly anyone trades.</summary>
        Night = 0,

        /// <summary>4 AM to 9:30 AM.</summary>
        Early = 1,

        /// <summary>9:30 AM to 4 PM, from the opening bell to the closing bell. Nearly everything trades here.</summary>
        Main = 2,

        /// <summary>4 PM to 8 PM. Many companies report their results now.</summary>
        Late = 3,
    }

    /// <summary>A stretch of trading of up to an hour, and how busy it usually is.</summary>
    public readonly struct TradingStretch
    {
        public readonly MarketSession Session;

        /// <summary>The first minute of the hour, and the one after the last.</summary>
        public readonly int From;
        public readonly int To;

        /// <summary>How much trades, compared with an average hour between the bells.</summary>
        public readonly Fix Pace;

        /// <summary>How far prices usually move, as a part of a whole day's move.</summary>
        public readonly Fix Motion;

        /// <summary>The part of a craze's daily climb that happens now.</summary>
        public readonly Fix Climb;

        internal TradingStretch(MarketSession session, int from, int to, Fix pace, Fix motion, Fix climb)
        {
            Session = session;
            From = from;
            To = to;
            Pace = pace;
            Motion = motion;
            Climb = climb;
        }

        /// <summary>The same stretch when so many times as many shares change hands.</summary>
        public TradingStretch Busier(Fix times) => new TradingStretch(Session, From, To, Pace * times, Motion, Climb);

        public bool IsMain => Session == MarketSession.Main;
        public int Minutes => To - From;

        /// <summary>The usual move in only some of its minutes. Moves add up like the steps of a random walk.</summary>
        public Fix MotionIn(int minutes) => minutes >= Minutes ? Motion : minutes <= 0 ? Fix.Zero : Motion * FixMath.Sqrt(Fix.Ratio(minutes, Minutes));
    }

    /// <summary>
    /// The market never closes, but it is not always busy. As on real exchanges, about 94 of 100 shares change hands
    /// between the bells, most of them early and late in the day, and about one in a hundred at night.
    /// </summary>
    public static class MarketHours
    {
        public const int OpenHour = GameClock.MarketOpenHour;
        public const int OpenMinute = 30;
        public const int CloseHour = GameClock.MarketCloseHour;
        public const int EarlyHour = 4;
        public const int NightHour = 20;

        /// <summary>The part of a day's move that comes at once with the news early in the morning.</summary>
        public static readonly Fix MorningMotion = Root(1_200);

        /// <summary>True in the first hour after the opening bell, when the shares that everybody talks about swing the most.</summary>
        /// <param name="minute">The last minute of the stretch, up to 60.</param>
        public static bool IsFirstHour(bool weekend, int hour, int minute) => !weekend && (hour == OpenHour ? minute > OpenMinute : hour == OpenHour + 1 && minute <= OpenMinute);

        /// <summary>How busy trading is right after big news outside the main hours.</summary>
        public static readonly Fix NewsPace = Fix.Ratio(1, 4);

        // Parts of a day's squared move, in ten-thousandths. A weekday adds up to 10,000 with the 1,200 of the morning news.
        private static readonly int[] Swings = { 50, 50, 50, 50, 120, 120, 120, 120, 120, 0, 1_500, 800, 600, 600, 700, 1_000, 150, 150, 150, 150, 50, 50, 50, 50 };
        private const int SwingBefore30 = 0, SwingAtOpen = 2_000, SwingOnWeekends = 66;

        // How much trades in hundredths of an average hour between the bells.
        private static readonly int[] Paces = { 1, 1, 1, 1, 2, 2, 3, 5, 6, 0, 130, 100, 80, 80, 100, 150, 14, 6, 4, 3, 1, 1, 1, 1 };
        private const int PaceBefore = 4, PaceAtOpen = 130, PaceOnWeekends = 1;

        private const int MainSwing = 7_200;
        private static readonly Fix ClimbInMain = Fix.Ratio(6, 10);

        /// <summary>How many of the owners who might sell, and people who might buy, are around to hear of a large order.</summary>
        public static Fix CrowdIn(MarketSession session) => session == MarketSession.Main ? Fix.One : session == MarketSession.Night ? Fix.Ratio(1, 2) : Fix.Ratio(7, 10);

        /// <summary>
        /// The same for what the whole world trades, such as futures and currencies. At night the same order moves a price one and
        /// a half times as far as between the bells, and early and late 1.2 times.
        /// </summary>
        public static Fix DepthIn(MarketSession session) => session == MarketSession.Main ? Fix.One : session == MarketSession.Night ? Fix.Ratio(4, 9) : Fix.Ratio(7, 10);

        private static readonly TradingStretch[] Weekday = Make();
        private static readonly TradingStretch BeforeBell = new TradingStretch(MarketSession.Early, 0, OpenMinute, Fix.Ratio(PaceBefore, 100), Root(SwingBefore30), Fix.Zero);
        private static readonly TradingStretch AfterBell = Main(OpenMinute, PaceAtOpen, SwingAtOpen);
        private static readonly TradingStretch Weekend = new TradingStretch(MarketSession.Night, 0, 60, Fix.Ratio(PaceOnWeekends, 100), Root(SwingOnWeekends), Fix.Zero);

        private const int MorningSwing = 1_200, MorningHour = 7;

        /// <summary>
        /// How much of a workday's squared move is over at some minute, counted from midnight. A workday has 1 in all, and a
        /// day of a weekend about a sixth of that.
        /// </summary>
        public static Fix SwingBefore(bool weekend, int hour, int minute)
        {
            if (weekend) return Fix.Ratio(SwingOnWeekends * (hour * 60 + minute), 600_000);
            long sum = hour >= MorningHour ? MorningSwing : 0;
            for (int past = 0; past < hour; past++) sum += past == OpenHour ? SwingBefore30 + SwingAtOpen : Swings[past];
            sum *= 60;
            if (hour != OpenHour) sum += Swings[hour] * minute;
            else if (minute > OpenMinute) sum += SwingAtOpen * 2 * (minute - OpenMinute);
            return Fix.Ratio(sum, 600_000);
        }

        private static Fix Root(int swing) => FixMath.Sqrt(Fix.Ratio(swing, 10_000));
        private static TradingStretch Main(int from, int pace, int swing) => new TradingStretch(MarketSession.Main, from, 60, Fix.Ratio(pace, 100), Root(swing), ClimbInMain * Fix.Ratio(swing, MainSwing));

        private static TradingStretch[] Make()
        {
            var all = new TradingStretch[GameClock.TicksPerDay];
            for (int hour = 0; hour < all.Length; hour++)
            {
                MarketSession session = SessionAt(false, hour, 0);
                all[hour] = session == MarketSession.Main ? Main(0, Paces[hour], Swings[hour]) : new TradingStretch(session, 0, 60, Fix.Ratio(Paces[hour], 100), Root(Swings[hour]), Fix.Zero);
            }
            return all;
        }

        /// <summary>The first minute of the day at which it is worth sitting down: a little before the opening bell.</summary>
        public const int SitDownMinute = OpenHour * 60 + OpenMinute - 5;

        /// <summary>True from just before the opening bell to the closing bell, when there is something to trade on.</summary>
        public static bool IsBusy(bool weekend, int hour, int minute) => !weekend && hour * 60 + minute >= SitDownMinute && hour < CloseHour;

        public static MarketSession SessionAt(bool weekend, int hour, int minute)
        {
            if (weekend || hour < EarlyHour || hour >= NightHour) return MarketSession.Night;
            if (hour < OpenHour || (hour == OpenHour && minute < OpenMinute)) return MarketSession.Early;
            return hour < CloseHour ? MarketSession.Main : MarketSession.Late;
        }

        /// <summary>The stretch of trading that a minute belongs to. The hour of the opening bell has two.</summary>
        public static TradingStretch At(bool weekend, int hour, int minute) =>
            weekend ? Weekend : hour != OpenHour ? Weekday[hour] : minute < OpenMinute ? BeforeBell : AfterBell;

        /// <summary>
        /// The same for things that nobody watches closely. Outside the main hours they only trade every few hours, for as many
        /// shares and moves as those hours have together. Returns false for an hour in between.
        /// </summary>
        public static bool Unwatched(bool weekend, int hour, int minute, out TradingStretch stretch)
        {
            stretch = At(weekend, hour, minute);
            if (stretch.IsMain) return true;
            stretch = weekend ? hour % HoursTogether == 1 ? WeekendTogether : default : hour == OpenHour ? default : Together[hour];
            return stretch.To > 0;
        }

        private const int HoursTogether = 4;
        private static readonly TradingStretch WeekendTogether = new TradingStretch(MarketSession.Night, 0, 60, Fix.Ratio(PaceOnWeekends * HoursTogether, 100), Root(SwingOnWeekends * HoursTogether), Fix.Zero);
        private static readonly TradingStretch[] Together = Join((1, 0, 4), (5, 4, 7), (8, 7, 9), (17, 16, 19), (21, 19, 24));

        private static TradingStretch[] Join(params (int At, int First, int End)[] parts)
        {
            var all = new TradingStretch[GameClock.TicksPerDay];
            foreach ((int at, int first, int end) in parts)
            {
                int pace = 0, swing = 0;
                for (int hour = first; hour < end; hour++)
                {
                    pace += Paces[hour];
                    swing += Swings[hour];
                }
                all[at] = new TradingStretch(SessionAt(false, at, 0), 0, 60, Fix.Ratio(pace, 100), Root(swing), Fix.Zero);
            }
            return all;
        }

        /// <summary>The day a trade counts for on daily charts. After the closing bell that is the next workday.</summary>
        public static GameDate TradingDay(GameDate date, int hour) => (hour >= CloseHour ? date.AddDays(1) : date).NextWorkday();
    }
}
