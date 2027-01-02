using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Tax;

namespace Tycoon.Sim.Life
{
    /// <summary>
    /// Everyday life: work, side work, study, energy, bills and small surprises. Everything routine runs by
    /// itself, and nothing here can lock a person out of anything or leave them with no way back.
    /// </summary>
    public sealed partial class LifeEngine
    {
        public const int PaysPerYear = 26;
        public const int ShiftLength = 4;

        /// <summary>Hours a week left after sleep.</summary>
        public const int WakingHours = 112;

        /// <summary>The most work, travel, chores and study that fit in one week.</summary>
        public const int MostWeeklyHours = 84;

        /// <summary>Points in each skill from 100 hours of running a business.</summary>
        private static readonly SkillSet OwnerLearns = new SkillSet { Finance = Fix.Ratio(15, 100), Negotiation = Fix.Ratio(15, 100), Management = Fix.Ratio(5, 10) };

        /// <summary>An unpaid living cost this old means moving to the free option.</summary>
        public const int DaysUntilDowngrade = 60;
        public const int StepHour = 6;
        private const string SurpriseBill = "Surprise bill";
        private const int PayPeriod = 14;
        private const int AccountantDay = 5;
        private const int EventDay = 12;
        private const int SafeStartDays = 60;

        private static readonly Fix Hundred = Fix.FromInt(100);
        private static readonly Fix Twelfth = Fix.Ratio(1, 12);
        private static readonly Fix WeekOfMonth = Fix.Ratio(12, 52);
        private static readonly Fix LowestChance = Fix.Ratio(2, 1_000);
        private static readonly Fix HighestChance = Fix.Ratio(95, 100);
        private static readonly Fix EnergyPerFreeHour = Fix.Ratio(3, 2);
        private static readonly Fix EnergySpeed = Fix.Ratio(35, 100);
        private static readonly Fix ShiftEnergy = Fix.FromInt(2);
        private static readonly Fix HighestRaise = Fix.Ratio(2, 100);
        private static readonly Fix HighestPayOverMarket = Fix.Ratio(120, 100);

        /// <summary>Time with the family tires less than half as much as an hour of ordinary work.</summary>
        private static readonly Fix FamilyStrain = Fix.Ratio(4, 10);

        private readonly LifeSettings _settings;
        private readonly Rng _rng;
        private readonly LedgerBook _ledger;
        private readonly TaxOffice _taxes;
        private readonly MacroEngine _macro;
        private readonly Fix _normalUnemployment;
        private readonly AccountId _outside;
        private readonly bool _surprises;
        private readonly LifeEase _ease;
        private readonly List<Person> _people = new List<Person>();

        /// <param name="outside">The account of everyone not simulated yet: employers, shops and lenders.</param>
        /// <param name="surprises">False turns off life events and layoffs.</param>
        public LifeEngine(LifeSettings settings, Rng rng, LedgerBook ledger, TaxOffice taxes, MacroEngine macro, Fix normalUnemployment,
            AccountId outside, bool surprises, LifeEase? ease = null)
        {
            _settings = settings;
            _rng = rng;
            _ledger = ledger;
            _taxes = taxes;
            _macro = macro;
            _normalUnemployment = normalUnemployment;
            _outside = outside;
            _surprises = surprises;
            _ease = ease ?? LifeEase.Normal;
        }

        /// <summary>Pay compared with the start of the run, which is 1.</summary>
        public Fix WageLevel { get; private set; } = Fix.One;
        public LifeSettings Settings => _settings;

        public Person Add(ActorId actor, StartInfo start, GameDate today, AccountId cash, AccountId taxSavings, AccountId retirement, int city = -1)
        {
            var person = new Person
            {
                Actor = actor,
                Birthday = GameDate.Of(today.Year - start.Age, today.Month, 1).AddDays(-_rng.NextBelow(365)),
                Arrived = today,
                Cash = cash,
                TaxSavings = taxSavings,
                Retirement = retirement,
                Energy = Fix.FromInt(80),
                Reputation = Fix.FromInt(50),
                Skills = start.Skills,
                City = city,
            };
            if (start.Credential.Length > 0) person.Credentials.Add(start.Credential);
            if (start.Debt > Money.Zero)
                AddStartingLoan(person, start, today);
            person.Living.AddRange(start.Living);
            _people.Add(person);
            return person;
        }

        public Person PersonOf(ActorId actor)
        {
            foreach (Person person in _people)
            {
                if (person.Actor == actor) return person;
            }
            throw new ArgumentOutOfRangeException(nameof(actor), "That actor is not a person.");
        }

        public IReadOnlyList<Person> People => _people;
        public bool IsPerson(ActorId actor) => _people.Exists(person => person.Actor == actor);

        /// <summary>Runs one game hour. All of a day's events happen at six in the morning.</summary>
        public void Step(GameClock clock, List<Notice> notices)
        {
            if (clock.Hour != StepHour) return;
            GameDate today = clock.Today;
            if (today.Day == 1) WageLevel = Fix.Clamp(WageLevel * (Fix.One + _macro.WageGrowth * Twelfth), Fix.Ratio(1, 10_000), Fix.FromInt(10_000));
            foreach (Person person in _people)
            {
                if (!person.IsGone) StepPerson(person, today, notices);
            }
        }

        private void StepPerson(Person person, GameDate today, List<Notice> notices)
        {
            if (today.Day == 1) person.Credit.StepMonth(today, person.Overdue.Count == 0, ScoreOf(person, today).Value);
            if (IsPayday(today)) PayWages(person, today, notices);
            AnswerApplications(person, today, notices);
            CountAway(person, today);
            if (today.Weekday == 1) StepWeek(person, today, notices);
            CollectOverdue(person, today, notices);
            if (today > person.Arrived) PayMonthlyCosts(person, today, notices);
            if (today.Day == 1) StepMonth(person, today, notices);
            if (today.Day == EventDay && _surprises) DrawEvents(person, today, notices);
        }

        // ---- Work -------------------------------------------------------------------------------------------

        /// <summary>Every second Friday.</summary>
        public static bool IsPayday(GameDate today) => (today.DayNumber - 1) % PayPeriod == 0; // Day 1 was a Friday.

        /// <summary>How well someone matches what a job asks for, from just above 0 to 1.</summary>
        public Fix FitFor(Person person, JobInfo job)
        {
            // Everyone gets some credit for turning up, so no job is ever out of reach.
            Fix sum = Fix.One;
            int count = 1;
            if (job.Credential.Length > 0)
            {
                count++;
                if (person.Credentials.Contains(job.Credential)) sum += Fix.One;
            }
            if (job.ExperienceMonths > 0)
            {
                count++;
                sum += Fix.Min(Fix.One, Fix.Ratio(person.WeeksIn(job.Track) * 12L, job.ExperienceMonths * 52L));
            }
            for (Skill skill = Skill.Finance; skill <= Skill.Management; skill++)
            {
                Fix asked = job.Asks.Of(skill);
                if (asked <= Fix.Zero) continue;
                count++;
                sum += Fix.Min(Fix.One, person.Skills.Of(skill) / asked);
            }
            return sum * Fix.Ratio(1, count);
        }

        /// <summary>The odds an application succeeds today. Uses the published jobless rate, so it gives nothing away.</summary>
        public Fix OfferChance(Person person, JobInfo job)
        {
            if (job.AlwaysHires) return Fix.One;
            Fix fit = FitFor(person, job);
            Fix market = Fix.Clamp(_normalUnemployment / _macro.LastPublished(MacroNewsKind.Jobs), Fix.Ratio(4, 10), Fix.Ratio(12, 10));
            Fix standing = Fix.Ratio(8, 10) + person.Reputation * Fix.Ratio(4, 1_000);
            Fix cubed = fit * fit * fit;
            return Fix.Clamp(cubed * cubed * Fix.Ratio(9, 10) * market * standing * _ease.Hiring, LowestChance, HighestChance);
        }

        /// <summary>How long to wait after being turned down. Senior jobs open up less often.</summary>
        public static int DaysUntilReapply(JobInfo job) => 30 + 3 * job.ExperienceMonths;

        /// <summary>What the job would pay this person if they started today.</summary>
        public Money OfferedPay(Person person, JobInfo job)
        {
            Fix talks = Fix.Ratio(97, 100) + person.Skills.Negotiation * Fix.Ratio(1, 1_000);
            return WholeTen(job.YearlyPay * WageLevel * talks * LifeIn(person.City).Pay);
        }

        private void AnswerApplications(Person person, GameDate today, List<Notice> notices)
        {
            person.TurnedDown.RemoveAll(item => item.Day <= today);
            for (int i = 0; i < person.Applications.Count; i++)
            {
                Application application = person.Applications[i];
                if (application.Day > today) continue;
                person.Applications.RemoveAt(i--);
                JobInfo job = _settings.FindJob(application.Job)!;
                if (!_rng.Chance(OfferChance(person, job)))
                {
                    person.TurnedDown.Add(new Application(job.Id, today.AddDays(DaysUntilReapply(job))));
                    notices.Add(new Notice(person.Actor, NoticeKind.Info, job.Title + ": they chose someone else. You can apply again in " + DaysUntilReapply(job) + " days.", NoticeTopic.Work));
                    continue;
                }
                LeaveJob(person, today, Money.Zero);
                person.Job = job.Id;
                person.YearlyPay = OfferedPay(person, job);
                person.JobStarted = person.PaidThrough = today;
                person.MissedDays = 0;
                person.Applications.Clear();
                ShrinkPlans(person);
                notices.Add(new Notice(person.Actor, NoticeKind.Info, "You got the job: " + job.Title + ", " + person.YearlyPay + " a year. You start today.", NoticeTopic.Work));
                return;
            }
        }

        private void PayWages(Person person, GameDate today, List<Notice> notices)
        {
            if (person.Job.Length == 0) return;
            Money received = PayGross(person, EarnedPay(person, today));
            if (received > Money.Zero) notices.Add(new Notice(person.Actor, NoticeKind.Income, "Payday: " + received + " after tax.", NoticeTopic.Work, received));
        }

        /// <summary>Pay for the days since the last paycheck, which this counts as paid.</summary>
        private static Money EarnedPay(Person person, GameDate today)
        {
            // Seven days hold five workdays, and those spent away are not paid.
            long fifths = Math.Max(0, (today.DayNumber - person.PaidThrough.DayNumber) * 5 - person.MissedDays * 7L);
            person.PaidThrough = today;
            person.MissedDays = 0;
            return person.YearlyPay * Fix.Ratio(fifths, PayPeriod * PaysPerYear * 5);
        }

        /// <summary>Pays wages less tax and retirement saving. Returns what reached the person's cash.</summary>
        private Money PayGross(Person person, Money gross)
        {
            if (gross <= Money.Zero) return Money.Zero;
            TaxFile file = _taxes.FileOf(person.Actor);
            Money room = Money.Max(Money.Zero, _taxes.Rules.RetirementLimit - file.Year.RetirementPaidIn);
            Money retirement = Money.Min(room, gross * person.RetirementShare);
            Money tax = _taxes.Withhold(file, gross, retirement, PaysPerYear);
            Money net = gross - tax - retirement;
            _ledger.Transfer(_outside, _taxes.Government, tax);
            _ledger.Transfer(_outside, person.Retirement, retirement);
            _ledger.Transfer(_outside, person.Cash, net);
            return net;
        }

        /// <summary>Ends the current job and pays for the days worked since the last payday.</summary>
        private void LeaveJob(Person person, GameDate today, Money severance)
        {
            if (person.Job.Length == 0) return;
            Money gross = EarnedPay(person, today) + severance;
            person.Job = "";
            person.YearlyPay = Money.Zero;
            PayGross(person, gross);
        }

        private void ReviewPay(Person person, GameDate today, List<Notice> notices)
        {
            JobInfo job = _settings.FindJob(person.Job)!;
            Money before = person.YearlyPay;
            Money most = job.YearlyPay * WageLevel * LifeIn(person.City).Pay * HighestPayOverMarket;
            Fix raise = Fix.Max(Fix.Zero, _macro.WageGrowth) + HighestRaise * FitFor(person, job) * Efficiency(person);
            person.YearlyPay = Money.Max(before, Money.Min(most, before * (Fix.One + raise)));
            if (person.YearlyPay > before) notices.Add(new Notice(person.Actor, NoticeKind.Info, "You got a raise. You now earn " + person.YearlyPay + " a year.", NoticeTopic.Work));
        }

        private void RollLayoff(Person person, GameDate today, List<Notice> notices)
        {
            JobInfo job = _settings.FindJob(person.Job)!;
            if (job.AlwaysHires || today.DayNumber - person.JobStarted.DayNumber < SafeStartDays) return;
            Fix risk = _settings.LayoffChance * (_macro.Unemployment / _normalUnemployment) * (Fix.One + (Fix.One - FitFor(person, job)) * Fix.FromInt(3)) * _ease.Trouble;
            if (!_rng.Chance(Fix.Min(Fix.Ratio(1, 4), risk))) return;
            LeaveJob(person, today, person.YearlyPay * Fix.Ratio(1, PaysPerYear));
            notices.Add(new Notice(person.Actor, NoticeKind.Urgent, "You were laid off as " + job.Title + ". You got two weeks of extra pay. Other jobs are open now.", NoticeTopic.Work));
        }

        /// <summary>How much gets done in an hour, from about half when worn out to 1 when rested.</summary>
        public static Fix Efficiency(Person person) => Fix.Clamp(Fix.Ratio(4, 10) + person.Energy / Hundred, Fix.Ratio(5, 10), Fix.One);

        /// <summary>What an hour of side work brings in now, before costs.</summary>
        public Money SideHourlyPay(Person person, SideWorkInfo work, int hoursWorked)
        {
            Fix regulars = Fix.Ratio(8, 10) + Fix.Ratio(Math.Min(hoursWorked, 1_000), 2_000);
            Fix skill = Fix.One + person.Skills.Of(work.Skill) * Fix.Ratio(1, 200);
            return work.HourlyPay * _macro.PriceLevel * LifeIn(person.City).Pay * regulars * skill * Efficiency(person);
        }

        /// <summary>Pays for side work and records it for tax. Returns what the person keeps before tax.</summary>
        private Money DoSideWork(Person person, int index, int hours, Fix luck)
        {
            SideJob side = person.SideJobs[index];
            SideWorkInfo work = _settings.FindSideWork(side.Id)!;
            Money takings = SideHourlyPay(person, work, side.HoursWorked) * Fix.FromInt(hours) * luck;
            Money costs = takings * work.CostShare;
            TaxYear year = _taxes.FileOf(person.Actor).Year;

            // Finding every allowable cost takes some skill, or an accountant.
            Fix found = person.Accountant ? Fix.One : Fix.Ratio(1, 2) + person.Skills.Finance * Fix.Ratio(1, 200);
            year.BusinessIncome += takings;
            year.BusinessCosts += costs * found;
            _ledger.Transfer(_outside, person.Cash, takings - costs);
            Learn(person, work.Teaches, Fix.FromInt(hours));
            person.SideJobs[index] = new SideJob(side.Id, side.WeeklyHours, Math.Min(1_000_000, side.HoursWorked + hours));
            return takings - costs;
        }

        private static void Learn(Person person, SkillSet per100Hours, Fix hours)
        {
            Fix share = hours * Efficiency(person) / Hundred;
            person.Skills.Finance = Grow(person.Skills.Finance, per100Hours.Finance * share);
            person.Skills.Negotiation = Grow(person.Skills.Negotiation, per100Hours.Negotiation * share);
            person.Skills.Management = Grow(person.Skills.Management, per100Hours.Management * share);
        }

        /// <summary>The better you are, the slower you improve.</summary>
        public static Fix Grow(Fix level, Fix points) => Fix.Clamp(level + points * (Fix.One - level / Hundred), Fix.Zero, Hundred);

        // ---- Weeks and months -------------------------------------------------------------------------------

        /// <summary>Hours a week already spoken for.</summary>
        public int PlannedHours(Person person)
        {
            int hours = LivingHours(person) + person.StudyHours + person.BusinessHours + person.FamilyHours;
            if (person.Job.Length > 0) hours += _settings.FindJob(person.Job)!.WeeklyHours;
            foreach (SideJob side in person.SideJobs) hours += side.WeeklyHours;
            return hours;
        }

        private int LivingHours(Person person)
        {
            int hours = 0;
            for (int i = 0; i < person.Living.Count; i++) hours += LivingChoice(person, i).WeeklyHours;
            return hours;
        }

        /// <summary>How this person lives. For someone in their own home the first one is that home.</summary>
        public LivingOption LivingChoice(Person person, int index) => index == HousingIndex && person.OwnsHome ? OwnHome(person) : _settings.Living[index].Find(person.Living[index])!;

        /// <summary>A new job or longer trip can leave too little time. Study and side work give way.</summary>
        private void ShrinkPlans(Person person)
        {
            int over = PlannedHours(person) - MostWeeklyHours;
            for (int i = person.SideJobs.Count - 1; i >= 0 && over > 0; i--)
            {
                SideJob side = person.SideJobs[i];
                int cut = Math.Min(over, side.WeeklyHours);
                person.SideJobs[i] = new SideJob(side.Id, side.WeeklyHours - cut, side.HoursWorked);
                over -= cut;
            }
            if (over <= 0) return;
            int less = Math.Min(over, person.StudyHours);
            person.StudyHours -= less;
            person.FamilyHours = Math.Max(0, person.FamilyHours - (over - less));
        }

        private void StepWeek(Person person, GameDate today, List<Notice> notices)
        {
            Fix load = Fix.FromInt(LivingHours(person) + person.StudyHours + person.ShiftHours) + Fix.FromInt(person.FamilyHours) * FamilyStrain, comfort = person.FamilyComfort;
            for (int i = 0; i < person.Living.Count; i++) comfort += LivingChoice(person, i).Comfort;

            if (person.Job.Length > 0)
            {
                JobInfo job = _settings.FindJob(person.Job)!;
                load += Fix.FromInt(job.WeeklyHours) * job.Strain;
                Learn(person, job.Teaches, Fix.FromInt(job.WeeklyHours));
                AddExperience(person, job.Track);
            }

            if (person.BusinessHours > 0)
            {
                load += Fix.FromInt(person.BusinessHours);
                Learn(person, OwnerLearns, Fix.FromInt(person.BusinessHours));
            }

            Money earned = Money.Zero;
            for (int i = 0; i < person.SideJobs.Count; i++)
            {
                SideJob side = person.SideJobs[i];
                int hours = side.WeeklyHours * (7 - Math.Min(7, person.DaysAway)) / 7;
                if (hours == 0) continue;
                SideWorkInfo work = _settings.FindSideWork(side.Id)!;
                Fix luck = Fix.Clamp(Fix.One + _rng.NextNormal() * work.Swing, Fix.Ratio(3, 10), Fix.Ratio(17, 10));
                earned += DoSideWork(person, i, hours, luck);
                load += Fix.FromInt(hours) * work.Strain;
            }
            if (earned > Money.Zero) notices.Add(new Notice(person.Actor, NoticeKind.Income, "Side work brought in " + earned + " this week.", NoticeTopic.Work, earned));

            Study(person, notices);
            Fix rested = Fix.Clamp((Fix.FromInt(WakingHours) - load) * EnergyPerFreeHour + comfort, Fix.FromInt(5), Hundred);
            person.Energy += (rested - person.Energy) * EnergySpeed;
            person.ShiftHours = person.DaysAway = 0;

            Fix standing = person.Overdue.Count > 0 ? Fix.Zero : person.Job.Length > 0 || person.BusinessHours >= 20 ? Fix.FromInt(85) : Fix.FromInt(50);
            if (TownAdds != null) standing = Fix.Clamp(standing + TownAdds(person), Fix.Zero, Hundred);
            person.Reputation += (standing - person.Reputation) * Fix.Ratio(1, 200);

            for (int i = 0; i < _settings.Living.Count; i++)
            {
                if (_settings.Living[i].Weekly) ChargeLiving(person, i, WeekOfMonth, today, notices);
            }
        }

        private static void AddExperience(Person person, string track)
        {
            for (int i = 0; i < person.Experience.Count; i++)
            {
                if (person.Experience[i].Track != track) continue;
                person.Experience[i] = new Experience(track, person.Experience[i].Weeks + 1);
                return;
            }
            person.Experience.Add(new Experience(track, 1));
        }

        private void Study(Person person, List<Notice> notices)
        {
            if (person.Course.Length == 0) return;
            CourseInfo course = _settings.FindCourse(person.Course)!;
            person.CourseHoursDone += Fix.FromInt(person.StudyHours) * Efficiency(person);
            if (person.CourseHoursDone < Fix.FromInt(course.Hours)) return;
            person.Skills.Finance = Grow(person.Skills.Finance, course.Teaches.Finance);
            person.Skills.Negotiation = Grow(person.Skills.Negotiation, course.Teaches.Negotiation);
            person.Skills.Management = Grow(person.Skills.Management, course.Teaches.Management);
            if (course.Credential.Length > 0 && !person.Credentials.Contains(course.Credential)) person.Credentials.Add(course.Credential);
            person.FinishedCourses.Add(course.Id);
            person.Course = "";
            person.CourseHoursDone = Fix.Zero;
            person.StudyHours = 0;
            notices.Add(new Notice(person.Actor, NoticeKind.Info, "You finished " + course.Name + ".", NoticeTopic.Study));
        }

        private void StepMonth(Person person, GameDate today, List<Notice> notices)
        {
            if (person.Job.Length == 0) return;
            if (_surprises) RollLayoff(person, today, notices);
            if (person.Job.Length > 0 && today.Year > person.JobStarted.Year && IsAnniversaryMonth(person.JobStarted, today)) ReviewPay(person, today, notices);
        }

        // The first of the month after each full year in the job.
        private static bool IsAnniversaryMonth(GameDate started, GameDate today)
        {
            int months = (today.Year - started.Year) * 12 + today.Month - started.Month - (started.Day > 1 ? 1 : 0);
            return months > 0 && months % 12 == 0;
        }

        private void DrawEvents(Person person, GameDate today, List<Notice> notices)
        {
            foreach (LifeEventInfo item in _settings.Events)
            {
                if (!_rng.Chance(item.MonthlyChance)) continue;
                if (item.NeedsKind.Length > 0 && person.Living[_settings.Living.FindIndex(kind => kind.Id == item.NeedsKind)] != item.NeedsOption) continue;
                if (item.Kind == LifeEventKind.Energy)
                {
                    person.Energy = Fix.Clamp(person.Energy + Fix.FromInt(item.EnergyChange), Fix.Zero, Hundred);
                    notices.Add(new Notice(person.Actor, NoticeKind.Info, item.Text, NoticeTopic.Other));
                    return;
                }
                long whole = item.LowCost.Cents / 100 + _rng.NextBelow((item.HighCost - item.LowCost).Cents / 100 + 1);
                Money amount = Money.FromUnits(whole) * _macro.PriceLevel;
                if (item.Kind == LifeEventKind.Gift)
                {
                    _ledger.Transfer(_outside, person.Cash, amount);
                    notices.Add(new Notice(person.Actor, NoticeKind.Income, item.Text + " You received " + amount + ".", NoticeTopic.Other, amount));
                }
                else
                {
                    amount *= _ease.Trouble;
                    notices.Add(new Notice(person.Actor, NoticeKind.Payment, item.Text + " It cost " + amount + ".", NoticeTopic.Living, amount));
                    Charge(person, SurpriseBill, "", amount, Money.Zero, today, notices);
                }
                return;
            }
        }

        // ---- Bills ------------------------------------------------------------------------------------------

        private Money SalesTaxOn(LivingKind kind, Money cost) => kind.SalesTaxed ? cost * _taxes.Rules.Sales : Money.Zero;

        private void PayMonthlyCosts(Person person, GameDate today, List<Notice> notices)
        {
            for (int i = 0; i < _settings.Living.Count; i++)
            {
                if (!_settings.Living[i].Weekly && _settings.Living[i].Day == today.Day) ChargeLiving(person, i, Fix.One, today, notices);
            }
            if (today.Day == AccountantDay && person.Accountant)
            {
                if (!Spend(person, _settings.AccountantMonthlyCost * _macro.PriceLevel, Money.Zero))
                {
                    person.Accountant = false;
                    notices.Add(new Notice(person.Actor, NoticeKind.Urgent, "Your accountant stopped working for you because the monthly fee could not be paid.", NoticeTopic.Taxes));
                }
            }
            PayCredit(person, today, notices);
        }

        private void ChargeLiving(Person person, int index, Fix share, GameDate today, List<Notice> notices)
        {
            if (person.IsMinor) return;
            LivingKind kind = _settings.Living[index];
            Money cost = MonthlyCost(person, kind, LivingChoice(person, index)) * share;
            if (cost > Money.Zero) Charge(person, kind.Name, kind.Id, cost, SalesTaxOn(kind, cost), today, notices);
        }

        /// <summary>A bill for something the player was already told about.</summary>
        public void ChargeOnce(Person person, string name, Money cost, GameDate today, List<Notice> notices) => Charge(person, name, "", cost, Money.Zero, today, notices);

        /// <summary>Pays a bill, or adds it to the overdue list with one late fee. Returns true if it was paid.</summary>
        /// <param name="account">The loan or card it is a payment for, or 0.</param>
        private bool Charge(Person person, string name, string livingKind, Money cost, Money salesTax, GameDate today, List<Notice> notices, int account = 0)
        {
            if (cost <= Money.Zero) return true;
            bool byCard = account == 0 && PutOnCard(person, cost, salesTax);
            if (byCard || Spend(person, cost, salesTax))
            {
                if (byCard) name += " (by card)";
                if (livingKind.Length > 0 && _settings.FindLiving(livingKind)!.BuildsCredit) person.Credit.PaidThisMonth = true;

                // A surprise bill was already announced.
                if (livingKind.Length > 0) notices.Add(new Notice(person.Actor, NoticeKind.Quiet, name + " paid.", NoticeTopic.Living, cost + salesTax));
                else if (account != 0) notices.Add(new Notice(person.Actor, NoticeKind.Quiet, name + " paid.", NoticeTopic.Debts, cost));
                return true;
            }
            Money fee = cost * _settings.LateBillFee;
            person.Overdue.Add(new OverdueBill { Number = person.Credit.NextNumber(), Account = account, Name = name, LivingKind = livingKind, Owed = cost + salesTax + fee, SalesTax = salesTax, Since = today });
            notices.Add(new Notice(person.Actor, NoticeKind.Urgent, name + ": you could not pay " + (cost + salesTax) + ". A late fee of " + fee
                + " was added. It is paid as soon as you have the money.", livingKind.Length > 0 ? NoticeTopic.Living : NoticeTopic.Debts, cost + salesTax));
            return false;
        }

        /// <summary>Pays the whole amount or nothing.</summary>
        private bool Spend(Person person, Money cost, Money salesTax)
        {
            if (_ledger.Get(person.Cash).Balance < cost + salesTax) return false;
            _ledger.Transfer(person.Cash, _outside, cost);
            _ledger.Transfer(person.Cash, _taxes.Government, salesTax);
            _taxes.FileOf(person.Actor).Year.SalesTax += salesTax;
            return true;
        }

        private void CollectOverdue(Person person, GameDate today, List<Notice> notices)
        {
            foreach (OverdueBill bill in person.Overdue)
            {
                Money pay = Money.Min(bill.Owed, _ledger.Get(person.Cash).Balance);
                if (pay <= Money.Zero) break;
                Money tax = Money.Min(pay, bill.SalesTax);
                Spend(person, pay - tax, tax);
                bill.SalesTax -= tax;
                bill.Owed -= pay;
            }
            person.Overdue.RemoveAll(bill => bill.Owed <= Money.Zero);

            MarkLateBills(person, today, notices);
            foreach (OverdueBill bill in person.Overdue)
            {
                if (bill.LivingKind.Length == 0 || today.DayNumber - bill.Since.DayNumber < DaysUntilDowngrade) continue;
                int index = _settings.Living.FindIndex(kind => kind.Id == bill.LivingKind);
                LivingOption free = _settings.Living[index].Options[0];
                if (person.Living[index] == free.Id) continue;
                person.Living[index] = free.Id;
                if (index == HousingIndex) ReturnRentDeposit(person);
                ShrinkPlans(person);
                notices.Add(new Notice(person.Actor, NoticeKind.Urgent, bill.Name + " went unpaid for " + DaysUntilDowngrade + " days. You now have: " + free.Name
                    + ". It is free, and you can change it whenever you like.", NoticeTopic.Living));
            }
        }

        // ---- Totals -----------------------------------------------------------------------------------------

        /// <summary>Everything owned less everything owed, including tax built up so far this year.</summary>
        public Money NetWorth(Person person, GameDate today)
        {
            Money total = _ledger.Get(person.Cash).Balance + _ledger.Get(person.TaxSavings).Balance + _ledger.Get(person.Retirement).Balance;
            if (person.HasBrokerage) total += _ledger.Get(person.Brokerage).Balance;
            total += person.RentDeposit + person.Credit.Deposits() - person.Credit.Owed();
            foreach (OverdueBill bill in person.Overdue) total -= bill.Owed;
            return total - TaxDue(person, today);
        }

        /// <summary>Tax that is still to be paid, with this year's so far. Below zero when more comes back.</summary>
        public Money TaxDue(Person person, GameDate today)
        {
            TaxFile file = _taxes.FileOf(person.Actor);
            return file.Owed() + Money.Max(Money.Zero, _taxes.OwedSoFar(file, today)) - file.Refund;
        }

        /// <summary>What this person's life costs in an average month, with sales tax and debt payments.</summary>
        public Money MonthlySpending(Person person)
        {
            Money total = (person.Accountant ? _settings.AccountantMonthlyCost * _macro.PriceLevel : Money.Zero) + person.FamilyCosts;
            for (int i = 0; i < _settings.Living.Count && !person.IsMinor; i++)
            {
                Money cost = MonthlyCost(person, _settings.Living[i], LivingChoice(person, i));
                total += cost + SalesTaxOn(_settings.Living[i], cost);
            }
            foreach (CreditAccount account in person.Credit.Accounts)
            {
                // A card that is paid in full only carries costs that are already counted above.
                if (!account.IsClosed && (!account.IsCard || account.Carries)) total += MonthlyPayment(account);
            }
            return total;
        }

        /// <summary>Returns the first ID a loaded person uses that the era pack does not have, or null if all is well.</summary>
        public string? MissingContent()
        {
            foreach (Person person in _people)
            {
                if (person.Job.Length > 0 && _settings.FindJob(person.Job) == null) return person.Job;
                if (person.Course.Length > 0 && _settings.FindCourse(person.Course) == null) return person.Course;
                foreach (CreditAccount account in person.Credit.Accounts)
                {
                    if (account.Kind != CreditKind.Mortgage && account.Product.Length > 0 && _settings.Credit.FindCard(account.Product) == null && _settings.Credit.FindLoan(account.Product) == null) return account.Product;
                }
                foreach (Application item in person.Applications)
                {
                    if (_settings.FindJob(item.Job) == null) return item.Job;
                }
                foreach (SideJob side in person.SideJobs)
                {
                    if (_settings.FindSideWork(side.Id) == null) return side.Id;
                }
                if (person.Living.Count != _settings.Living.Count) return "living costs";
                for (int i = 0; i < person.Living.Count; i++)
                {
                    if (_settings.Living[i].Find(person.Living[i]) == null) return person.Living[i];
                }
            }
            return null;
        }

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            WageLevel = s.Value("wage_level", WageLevel);
            s.List("people", _people, (x, person) =>
            {
                person ??= new Person();
                person.Sync(x);
                return person;
            });
        }
    }
}
