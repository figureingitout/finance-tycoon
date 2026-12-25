using System;
using System.Globalization;

namespace Tycoon.Sim.Core
{
    /// <summary>A calendar day in the game. Whole-number math only, with no link to the device clock.</summary>
    public readonly struct GameDate : IEquatable<GameDate>, IComparable<GameDate>
    {
        /// <summary>Days since January 1, 1970, which was a Thursday.</summary>
        public readonly long DayNumber;
        public readonly int Year;
        public readonly int Month;
        public readonly int Day;

        private GameDate(long dayNumber)
        {
            DayNumber = dayNumber;
            long shifted = dayNumber + 719468;
            long era = (shifted >= 0 ? shifted : shifted - 146096) / 146097;
            long dayOfEra = shifted - era * 146097;
            long yearOfEra = (dayOfEra - dayOfEra / 1460 + dayOfEra / 36524 - dayOfEra / 146096) / 365;
            long dayOfYear = dayOfEra - (365 * yearOfEra + yearOfEra / 4 - yearOfEra / 100);
            long monthIndex = (5 * dayOfYear + 2) / 153;
            Day = (int)(dayOfYear - (153 * monthIndex + 2) / 5 + 1);
            Month = (int)(monthIndex < 10 ? monthIndex + 3 : monthIndex - 9);
            Year = (int)(yearOfEra + era * 400 + (Month <= 2 ? 1 : 0));
        }

        public static GameDate FromDayNumber(long dayNumber) => new GameDate(dayNumber);

        public static GameDate Of(int year, int month, int day)
        {
            if (!IsValid(year, month, day)) throw new ArgumentOutOfRangeException(nameof(day), "That date does not exist.");
            long y = month <= 2 ? year - 1 : year;
            long era = (y >= 0 ? y : y - 399) / 400;
            long yearOfEra = y - era * 400;
            long dayOfYear = (153L * (month > 2 ? month - 3 : month + 9) + 2) / 5 + day - 1;
            long dayOfEra = yearOfEra * 365 + yearOfEra / 4 - yearOfEra / 100 + dayOfYear;
            return new GameDate(era * 146097 + dayOfEra - 719468);
        }

        public static bool IsValid(int year, int month, int day) =>
            year >= 1 && year <= 9999 && month >= 1 && month <= 12 && day >= 1 && day <= DaysInMonth(year, month);

        public static int DaysInMonth(int year, int month)
        {
            if (month == 2) return IsLeap(year) ? 29 : 28;
            return month == 4 || month == 6 || month == 9 || month == 11 ? 30 : 31;
        }

        private static bool IsLeap(int year) => (year % 4 == 0 && year % 100 != 0) || year % 400 == 0;

        /// <summary>1 is Monday and 7 is Sunday.</summary>
        public int Weekday => (int)(((DayNumber + 3) % 7 + 7) % 7) + 1;
        public bool IsWeekend => Weekday >= 6;
        public int Quarter => (Month - 1) / 3 + 1;

        public GameDate AddDays(long days) => new GameDate(checked(DayNumber + days));

        /// <summary>This day, or the next Monday when it falls on a weekend.</summary>
        public GameDate NextWorkday() => IsWeekend ? AddDays(8 - Weekday) : this;

        public bool Equals(GameDate other) => DayNumber == other.DayNumber;
        public override bool Equals(object? obj) => obj is GameDate other && Equals(other);
        public override int GetHashCode() => DayNumber.GetHashCode();
        public int CompareTo(GameDate other) => DayNumber.CompareTo(other.DayNumber);
        public static bool operator ==(GameDate a, GameDate b) => a.DayNumber == b.DayNumber;
        public static bool operator !=(GameDate a, GameDate b) => a.DayNumber != b.DayNumber;
        public static bool operator <(GameDate a, GameDate b) => a.DayNumber < b.DayNumber;
        public static bool operator >(GameDate a, GameDate b) => a.DayNumber > b.DayNumber;
        public static bool operator <=(GameDate a, GameDate b) => a.DayNumber <= b.DayNumber;
        public static bool operator >=(GameDate a, GameDate b) => a.DayNumber >= b.DayNumber;

        private static readonly string[] Months = { "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };

        /// <summary>For people to read, such as "Mar 14, 2028".</summary>
        public string Words => Months[Month - 1] + " " + Day.ToString(CultureInfo.InvariantCulture) + ", " + Year.ToString(CultureInfo.InvariantCulture);

        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "{0:0000}-{1:00}-{2:00}", Year, Month, Day);
    }
}
