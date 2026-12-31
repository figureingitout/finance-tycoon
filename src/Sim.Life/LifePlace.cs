using System;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Life
{
    public enum TripWay
    {
        Drive = 1,
        Fly = 2,

        /// <summary>A small jet, for this trip only.</summary>
        Charter = 3,

        /// <summary>The traveler's own jet or helicopter.</summary>
        Own = 4,
    }

    /// <summary>A journey to another city and back. All moments are in game hours since the start of the run.</summary>
    public sealed class Trip
    {
        /// <summary>The city they go to, or -1 when they are not on a trip.</summary>
        public int City = -1;
        public TripWay Way;
        public long Left;
        public long Arrives;

        /// <summary>When they start back, and when they are home.</summary>
        public long TurnsBack;
        public long Home;

        public bool IsOn => City >= 0;
        public bool IsThere(long now) => IsOn && now >= Arrives && now < TurnsBack;
        public bool IsBound(long now) => IsOn && now < Arrives;

        public void End()
        {
            City = -1;
            Way = 0;
            Left = Arrives = TurnsBack = Home = 0;
        }

        internal void Sync(StateSync s)
        {
            City = s.Value("city", City);
            Way = (TripWay)s.Value("way", (int)Way);
            Left = s.Value("left", Left);
            Arrives = s.Value("arrives", Arrives);
            TurnsBack = s.Value("turns_back", TurnsBack);
            Home = s.Value("home", Home);
        }
    }

    /// <summary>What life costs and pays in one city, compared with the country.</summary>
    public readonly struct CityLife
    {
        public readonly Fix Rent;
        public readonly Fix Prices;
        public readonly Fix Pay;

        public CityLife(Fix rent, Fix prices, Fix pay)
        {
            Rent = rent;
            Prices = prices;
            Pay = pay;
        }

        public static CityLife Usual => new CityLife(Fix.One, Fix.One, Fix.One);
    }

    /// <summary>Where people live, and what that changes.</summary>
    public sealed partial class LifeEngine
    {
        /// <summary>What a city is like today. The world sets this.</summary>
        public Func<int, CityLife>? LifeOf { get; set; }

        public CityLife LifeIn(int city) => city < 0 || LifeOf == null ? CityLife.Usual : LifeOf(city);

        /// <summary>What a living option costs a month where this person lives, before sales tax.</summary>
        public Money MonthlyCost(Person person, LivingKind kind, LivingOption option) => MonthlyCost(LifeIn(person.City), kind, option);

        public Money MonthlyCost(CityLife there, LivingKind kind, LivingOption option) =>
            option.MonthlyCost * _macro.PriceLevel * _ease.Costs * (kind == _settings.Living[HousingIndex] ? there.Rent : there.Prices);

        /// <summary>A person's life goes on in another city: the job comes along at that city's pay. The caller has taken the costs.</summary>
        public void LiveIn(Person person, int city)
        {
            Fix before = LifeIn(person.City).Pay, after = LifeIn(city).Pay;
            person.City = city;
            if (person.Job.Length > 0) person.YearlyPay = WholeTen(person.YearlyPay * (after / before));
        }

        private static Money WholeTen(Money pay) => Money.FromCents(WideMath.MulDiv(pay.Cents, 1, 1_000) * 1_000);

        /// <summary>Days away are not paid by an employer, and side work waits.</summary>
        private static void CountAway(Person person, GameDate today)
        {
            if (!person.Trip.IsOn) return;
            person.DaysAway++;
            if (person.Job.Length > 0 && today.Weekday >= 1 && today.Weekday <= 5) person.MissedDays++;
        }
    }
}
