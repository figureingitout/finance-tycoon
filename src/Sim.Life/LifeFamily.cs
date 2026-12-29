using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;

namespace Tycoon.Sim.Life
{
    /// <summary>What somebody brings along when they take over a life: their own past, not their parent's.</summary>
    public sealed class Heir
    {
        public GameDate Birthday;
        public SkillSet Skills;

        /// <summary>Empty when out of work.</summary>
        public string Job = "";
        public Money YearlyPay;
        public int MonthsWorked;
        public string Credential = "";
        public Money Savings;
    }

    /// <summary>Where a person's daily life meets their family.</summary>
    public sealed partial class LifeEngine
    {
        public const int GrownUp = 18;
        private const int EstatePlanMonths = 120;

        public LifeOutcome SetFamilyHours(Person person, int weeklyHours, out string message)
        {
            if (weeklyHours < 0 || weeklyHours > MostWeeklyHours)
            {
                message = "Choose from 0 to " + MostWeeklyHours + " hours a week.";
                return LifeOutcome.OutOfRange;
            }
            if (PlannedHours(person) - person.FamilyHours + weeklyHours > MostWeeklyHours && weeklyHours > person.FamilyHours) return TooBusy(person, out message);
            person.FamilyHours = weeklyHours;
            return Accept(weeklyHours == 0 ? "You keep no time free for your family." : "You keep " + weeklyHours + " hours a week free for your family.", out message);
        }

        /// <summary>Hours a week that nothing is planned for yet.</summary>
        public int FreeHours(Person person) => Math.Max(0, MostWeeklyHours - PlannedHours(person));

        /// <summary>Pays for something at once, or does nothing. For anything a person decides to buy for their family.</summary>
        public LifeOutcome BuyForFamily(Person person, Money cost, out string message)
        {
            message = "";
            return cost <= Money.Zero || Spend(person, cost, Money.Zero) ? LifeOutcome.Done : TooPoor(person, cost, out message);
        }

        /// <summary>Pay a job offers to somebody with ordinary bargaining skill.</summary>
        public Money UsualPay(JobInfo job, SkillSet skills, int city) => OfferedPay(new Person { Skills = skills, City = city }, job);

        /// <summary>
        /// Settles what a person owes when they die. If they owed more than they had, debts with nothing behind them are cleared.
        /// Student loans always end. Returns what was cleared.
        /// </summary>
        /// <param name="worth">Everything owned less everything owed.</param>
        public Money ClearDebts(Person person, Money worth, GameDate today)
        {
            Money cleared = Money.Zero;
            foreach (CreditAccount account in person.Credit.Accounts)
            {
                bool secured = account.Kind == CreditKind.Mortgage || account.Kind == CreditKind.BankLoan;
                if (account.IsClosed || (account.Kind != CreditKind.StudentLoan && (worth >= Money.Zero || secured))) continue;
                cleared += account.Balance;
                account.Balance = Money.Zero;
                account.Carries = false;
                if (!account.IsCard) Close(person, account, today);
            }
            if (worth < Money.Zero)
            {
                foreach (OverdueBill bill in person.Overdue) cleared += bill.Owed;
                person.Overdue.Clear();
            }
            return cleared;
        }

        /// <summary>Pays tax and court costs of an estate. What cash cannot carry is paid off over ten years. Returns that part.</summary>
        public Money PayEstate(Person person, Money tax, Money costs, GameDate today)
        {
            Money due = tax + costs;
            if (due <= Money.Zero) return Money.Zero;
            Money cash = _ledger.Get(person.Cash).Balance, spare = MonthlySpending(person) * Fix.FromInt(3);
            Money now = cash - due >= spare ? due : Money.Min(due, cash * Fix.Ratio(1, 2)), later = due - now;
            Fix rate = _macro.BaseRate + Fix.Ratio(1, 100);
            _ledger.Transfer(person.Cash, _outside, now);
            _ledger.Transfer(_outside, _taxes.Government, tax);
            if (later > Money.Zero)
            {
                person.Credit.Add(new CreditAccount
                {
                    Kind = CreditKind.EstatePlan, Name = "Estate payment plan", Opened = today, Balance = later, Borrowed = later, Rate = rate, Payment = PaymentFor(later, rate, EstatePlanMonths),
                });
            }
            return later;
        }

        /// <summary>The same accounts, home and businesses, with somebody else behind them.</summary>
        public void TakeOver(Person person, Heir heir, GameDate today)
        {
            LeaveJob(person, today, Money.Zero);
            person.Birthday = heir.Birthday;
            person.Skills = heir.Skills;
            person.Energy = Fix.FromInt(80);
            person.Reputation = Fix.FromInt(50) + (person.Reputation - Fix.FromInt(50)) * Fix.Ratio(1, 2);
            person.Course = "";
            person.CourseHoursDone = Fix.Zero;
            person.StudyHours = person.ShiftHours = person.FamilyHours = 0;
            person.FamilyComfort = Fix.Zero;
            person.FamilyCosts = Money.Zero;
            person.RetirementShare = Fix.Zero;
            person.Experience.Clear();
            person.Credentials.Clear();
            person.FinishedCourses.Clear();
            person.Applications.Clear();
            person.TurnedDown.Clear();
            person.SideJobs.Clear();
            person.IsMinor = person.AgeOn(today) < GrownUp;
            person.Trip.End();
            person.DaysAway = 0;
            if (heir.Credential.Length > 0)
            {
                person.Credentials.Add(heir.Credential);
                foreach (CourseInfo course in _settings.Courses)
                {
                    if (course.Credential == heir.Credential) person.FinishedCourses.Add(course.Id);
                }
            }
            JobInfo? job = person.IsMinor ? null : _settings.FindJob(heir.Job);
            if (job != null)
            {
                person.Job = job.Id;
                person.YearlyPay = heir.YearlyPay;
                person.JobStarted = person.PaidThrough = today;
                person.MissedDays = 0;
                if (heir.MonthsWorked > 0) person.Experience.Add(new Experience(job.Track, heir.MonthsWorked * 52 / 12));
            }
            if (heir.Savings > Money.Zero) _ledger.Transfer(_outside, person.Cash, heir.Savings);
            person.Credit.PassOn(today);
            ShrinkPlans(person);
        }
    }
}
