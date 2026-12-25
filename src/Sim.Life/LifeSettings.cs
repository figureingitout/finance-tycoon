using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;

namespace Tycoon.Sim.Life
{
    public enum Skill
    {
        None = 0,
        Finance = 1,
        Negotiation = 2,
        Management = 3,
    }

    /// <summary>Points in each skill, from 0 to 100.</summary>
    public struct SkillSet
    {
        public Fix Finance;
        public Fix Negotiation;
        public Fix Management;

        public Fix Of(Skill skill) =>
            skill == Skill.Finance ? Finance : skill == Skill.Negotiation ? Negotiation : skill == Skill.Management ? Management : Fix.Zero;
    }

    /// <summary>
    /// A job anyone may apply for. What it asks for only changes the odds of an offer.
    /// </summary>
    public sealed class JobInfo
    {
        public string Id = "";
        public string Title = "";

        /// <summary>The line of work. Months worked in it count as experience for its other jobs.</summary>
        public string Track = "";
        public Money YearlyPay;
        public int WeeklyHours;

        /// <summary>How tiring an hour is, where 1 is ordinary.</summary>
        public Fix Strain = Fix.One;

        /// <summary>Empty if no credential helps.</summary>
        public string Credential = "";
        public int ExperienceMonths;
        public SkillSet Asks;

        /// <summary>Skill points a beginner gains in 100 hours of this work.</summary>
        public SkillSet Teaches;

        /// <summary>This employer takes everyone, so nobody is ever stuck without work.</summary>
        public bool AlwaysHires;
    }

    /// <summary>Side work: one shift at a time, or every week.</summary>
    public sealed class SideWorkInfo
    {
        public string Id = "";
        public string Name = "";
        public Money StartCost;
        public Money HourlyPay;

        /// <summary>Share of takings spent on supplies, fuel and fees.</summary>
        public Fix CostShare;
        public Fix Strain = Fix.One;

        /// <summary>Raises earnings by up to half.</summary>
        public Skill Skill;
        public SkillSet Teaches;
        public int MaxWeeklyHours;

        /// <summary>How much weekly takings vary.</summary>
        public Fix Swing;
    }

    public sealed class CourseInfo
    {
        public string Id = "";
        public string Name = "";
        public Money Cost;
        public int Hours;

        /// <summary>Empty if the course only teaches skills.</summary>
        public string Credential = "";
        public SkillSet Teaches;
    }

    public sealed class LivingOption
    {
        public string Id = "";
        public string Name = "";
        public Money MonthlyCost;
        public Money MoveCost;

        /// <summary>Changes how well the person recovers. Can be below zero.</summary>
        public Fix Comfort;

        /// <summary>Weekly hours spent on travel or chores.</summary>
        public int WeeklyHours;

        /// <summary>The credit score a landlord wants to see. Below it they ask for a deposit, and far below it they say no. Zero means nobody asks.</summary>
        public int LowestScore;
    }

    /// <summary>One kind of living cost. The first option is the fallback and costs nothing.</summary>
    public sealed class LivingKind
    {
        public string Id = "";
        public string Name = "";

        /// <summary>Paid every Monday instead of once a month.</summary>
        public bool Weekly;

        /// <summary>The day of the month it is due, when not weekly.</summary>
        public int Day = 1;
        public bool SalesTaxed;

        /// <summary>True if paying it on time builds a credit history, as rent does.</summary>
        public bool BuildsCredit;
        public List<LivingOption> Options { get; } = new List<LivingOption>();

        public LivingOption? Find(string id)
        {
            foreach (LivingOption option in Options)
            {
                if (option.Id == id) return option;
            }
            return null;
        }
    }

    public enum LifeEventKind
    {
        Bill = 1,
        Gift = 2,

        /// <summary>Changes energy by the drawn amount.</summary>
        Energy = 3,
    }

    public sealed class LifeEventInfo
    {
        public string Id = "";
        public string Text = "";
        public LifeEventKind Kind;

        /// <summary>For bills and gifts.</summary>
        public Money LowCost;
        public Money HighCost;

        /// <summary>For energy events. Below zero is tiring.</summary>
        public int EnergyChange;
        public Fix MonthlyChance;

        /// <summary>If set, it only happens to people who chose this living option.</summary>
        public string NeedsKind = "";
        public string NeedsOption = "";
    }

    /// <summary>Who the player begins as.</summary>
    public sealed class StartInfo
    {
        public string Id = "";
        public string Name = "";
        public string About = "";
        public int Age;
        public Money Cash;
        public string DebtName = "";
        public Money Debt;
        public Fix DebtRate;
        public Money DebtPayment;
        public int DebtYearsOpen;
        public string Credential = "";
        public SkillSet Skills;

        /// <summary>One option for each living kind, in the same order.</summary>
        public List<string> Living { get; } = new List<string>();
    }

    /// <summary>An era's everyday life. Dollar amounts are in the prices of the era's first year.</summary>
    public sealed class LifeSettings
    {
        public List<JobInfo> Jobs { get; } = new List<JobInfo>();
        public List<SideWorkInfo> SideWork { get; } = new List<SideWorkInfo>();
        public List<CourseInfo> Courses { get; } = new List<CourseInfo>();
        public List<LivingKind> Living { get; } = new List<LivingKind>();
        public List<LifeEventInfo> Events { get; } = new List<LifeEventInfo>();
        public List<StartInfo> Starts { get; } = new List<StartInfo>();

        /// <summary>The first goal: enough to open a brokerage account.</summary>
        public Money BrokerageMinimum;
        public CreditSettings Credit = new CreditSettings();
        public Money AccountantMonthlyCost;
        public Fix LateBillFee;

        /// <summary>Chance of losing a job in a normal month.</summary>
        public Fix LayoffChance;

        public JobInfo? FindJob(string id) => Jobs.Find(x => x.Id == id);
        public SideWorkInfo? FindSideWork(string id) => SideWork.Find(x => x.Id == id);
        public CourseInfo? FindCourse(string id) => Courses.Find(x => x.Id == id);
        public StartInfo? FindStart(string id) => Starts.Find(x => x.Id == id);
        public LivingKind? FindLiving(string id) => Living.Find(x => x.Id == id);
    }
}
