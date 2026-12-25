using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.Life
{
    /// <summary>Weeks worked in one line of work.</summary>
    public readonly struct Experience
    {
        public readonly string Track;
        public readonly int Weeks;

        public Experience(string track, int weeks)
        {
            Track = track;
            Weeks = weeks;
        }
    }

    /// <summary>A job application, or one that was turned down and can be repeated after <see cref="Day"/>.</summary>
    public readonly struct Application
    {
        public readonly string Job;
        public readonly GameDate Day;

        public Application(string job, GameDate day)
        {
            Job = job;
            Day = day;
        }
    }

    public readonly struct SideJob
    {
        public readonly string Id;

        /// <summary>Planned hours every week. Zero means single shifts only.</summary>
        public readonly int WeeklyHours;

        /// <summary>Hours worked so far. Regular customers raise pay over time.</summary>
        public readonly int HoursWorked;

        public SideJob(string id, int weeklyHours, int hoursWorked)
        {
            Id = id;
            WeeklyHours = weeklyHours;
            HoursWorked = hoursWorked;
        }
    }

    /// <summary>A fixed monthly payment. Loans with credit checks arrive in a later milestone.</summary>
    public sealed class Debt
    {
        public string Name = "";
        public Money Balance;
        public Fix Rate;
        public Money Payment;
    }

    /// <summary>A bill that could not be paid in full. It is paid as soon as there is money.</summary>
    public sealed class OverdueBill
    {
        public string Name = "";

        /// <summary>The living kind it came from, or empty.</summary>
        public string LivingKind = "";
        public Money Owed;

        /// <summary>The part of the bill that is sales tax. It goes to the government when the bill is paid.</summary>
        public Money SalesTax;
        public GameDate Since;
    }

    /// <summary>One simulated person. The player is one, and AI people will use the same rules.</summary>
    public sealed class Person
    {
        public ActorId Actor;
        public GameDate Birthday;

        /// <summary>The first day simulated. Costs due that day were paid before the story begins.</summary>
        public GameDate Arrived;
        public AccountId Cash;
        public AccountId TaxSavings;
        public AccountId Retirement;

        /// <summary>-1 until a brokerage account is opened.</summary>
        public AccountId Brokerage = new AccountId(-1);

        public Fix Energy;
        public Fix Reputation;
        public SkillSet Skills;

        /// <summary>Empty when out of work.</summary>
        public string Job = "";
        public Money YearlyPay;
        public GameDate JobStarted;

        /// <summary>The last day whose work has been paid for.</summary>
        public GameDate PaidThrough;
        public int StudyHours;

        /// <summary>Empty when not studying.</summary>
        public string Course = "";
        public Fix CourseHoursDone;

        /// <summary>Hours of single shifts already worked this week.</summary>
        public int ShiftHours;
        public Fix RetirementShare;
        public bool Accountant;

        public List<Experience> Experience { get; } = new List<Experience>();
        public List<string> Credentials { get; } = new List<string>();
        public List<string> FinishedCourses { get; } = new List<string>();
        public List<Application> Applications { get; } = new List<Application>();
        public List<Application> TurnedDown { get; } = new List<Application>();
        public List<SideJob> SideJobs { get; } = new List<SideJob>();

        /// <summary>One option for each living kind, in the era's order.</summary>
        public List<string> Living { get; } = new List<string>();
        public List<Debt> Debts { get; } = new List<Debt>();
        public List<OverdueBill> Overdue { get; } = new List<OverdueBill>();

        public bool HasBrokerage => Brokerage.Value >= 0;

        public int WeeksIn(string track)
        {
            foreach (Experience item in Experience)
            {
                if (item.Track == track) return item.Weeks;
            }
            return 0;
        }

        /// <summary>Whole years, counted on each birthday.</summary>
        public int AgeOn(GameDate today)
        {
            int years = today.Year - Birthday.Year;
            bool before = today.Month < Birthday.Month || (today.Month == Birthday.Month && today.Day < Birthday.Day);
            return before ? years - 1 : years;
        }

        public void Sync(StateSync s)
        {
            Actor = new ActorId(s.Value("actor", Actor.Value));
            Birthday = s.Value("birthday", Birthday);
            Arrived = s.Value("arrived", Arrived);
            Cash = new AccountId(s.Value("cash", Cash.Value));
            TaxSavings = new AccountId(s.Value("tax_savings", TaxSavings.Value));
            Retirement = new AccountId(s.Value("retirement", Retirement.Value));
            Brokerage = new AccountId(s.Value("brokerage", Brokerage.Value));
            Energy = s.Value("energy", Energy);
            Reputation = s.Value("reputation", Reputation);
            Skills.Finance = s.Value("finance", Skills.Finance);
            Skills.Negotiation = s.Value("negotiation", Skills.Negotiation);
            Skills.Management = s.Value("management", Skills.Management);
            Job = s.Value("job", Job);
            YearlyPay = s.Value("yearly_pay", YearlyPay);
            JobStarted = s.Value("job_started", JobStarted);
            PaidThrough = s.Value("paid_through", PaidThrough);
            StudyHours = s.Value("study_hours", StudyHours);
            Course = s.Value("course", Course);
            CourseHoursDone = s.Value("course_hours_done", CourseHoursDone);
            ShiftHours = s.Value("shift_hours", ShiftHours);
            RetirementShare = s.Value("retirement_share", RetirementShare);
            Accountant = s.Value("accountant", Accountant);
            s.List("experience", Experience, (x, e) => new Experience(x.Value("track", e.Track ?? ""), x.Value("weeks", e.Weeks)));
            s.List("credentials", Credentials, SyncId);
            s.List("finished_courses", FinishedCourses, SyncId);
            s.List("applications", Applications, SyncApplication);
            s.List("turned_down", TurnedDown, SyncApplication);
            s.List("side_jobs", SideJobs, (x, j) =>
                new SideJob(x.Value("id", j.Id ?? ""), x.Value("weekly_hours", j.WeeklyHours), x.Value("hours_worked", j.HoursWorked)));
            s.List("living", Living, SyncId);
            s.List("debts", Debts, (x, d) =>
            {
                d ??= new Debt();
                d.Name = x.Value("name", d.Name);
                d.Balance = x.Value("balance", d.Balance);
                d.Rate = x.Value("rate", d.Rate);
                d.Payment = x.Value("payment", d.Payment);
                return d;
            });
            s.List("overdue", Overdue, (x, b) =>
            {
                b ??= new OverdueBill();
                b.Name = x.Value("name", b.Name);
                b.LivingKind = x.Value("living_kind", b.LivingKind);
                b.Owed = x.Value("owed", b.Owed);
                b.SalesTax = x.Value("sales_tax", b.SalesTax);
                b.Since = x.Value("since", b.Since);
                return b;
            });
        }

        private static string SyncId(StateSync s, string id) => s.Value("id", id ?? "");

        private static Application SyncApplication(StateSync s, Application a) => new Application(s.Value("job", a.Job ?? ""), s.Value("day", a.Day));
    }
}
