using System;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Tax;

namespace Tycoon.Sim.Life
{
    public enum LifeOutcome
    {
        Done = 0,
        NotEnoughMoney = 1,
        NotEnoughTime = 2,
        NotAvailable = 3,
        OutOfRange = 4,
    }

    /// <summary>What a person can choose to do. Each action applies fully or not at all, and always explains itself.</summary>
    public sealed partial class LifeEngine
    {
        private const int MostApplications = 3;
        private static readonly Fix HighestRetirementShare = Fix.Ratio(1, 2);

        // Taken off when retirement money is withdrawn, then squared up in the yearly return.
        private static readonly Fix WithdrawalTax = Fix.Ratio(20, 100);

        public LifeOutcome Apply(Person person, string jobId, GameDate today, out string message)
        {
            JobInfo? job = _settings.FindJob(jobId);
            if (job == null) return Refuse("That job does not exist.", out message);
            if (person.Job == jobId) return Refuse("You already have this job.", out message);
            foreach (Application open in person.Applications)
            {
                if (open.Job == jobId) return Refuse("You already applied. They answer by " + open.Day.Words + ".", out message);
            }
            foreach (Application past in person.TurnedDown)
            {
                if (past.Job == jobId) return Refuse("You can apply here again on " + past.Day.Words + ".", out message);
            }
            if (person.Applications.Count >= MostApplications)
                return Refuse("You can wait on " + MostApplications + " applications at once.", out message);
            GameDate answer = today.AddDays(job.AlwaysHires ? 1 : 3 + _rng.NextBelow(5));
            person.Applications.Add(new Application(jobId, answer));
            return Accept("You applied to be " + WithArticle(job.Title) + ". They answer by " + answer + ".", out message);
        }

        public LifeOutcome Quit(Person person, GameDate today, out string message)
        {
            if (person.Job.Length == 0) return Refuse("You do not have a job to leave.", out message);
            string title = _settings.FindJob(person.Job)!.Title;
            LeaveJob(person, today, Money.Zero);
            return Accept("You left your job as " + WithArticle(title) + ".", out message);
        }

        /// <summary>Works one shift now and is paid at once.</summary>
        public LifeOutcome WorkShift(Person person, string workId, out string message)
        {
            SideWorkInfo? work = _settings.FindSideWork(workId);
            if (work == null) return Refuse("That side work does not exist.", out message);
            if (PlannedHours(person) + person.ShiftHours + ShiftLength > MostWeeklyHours) return TooBusy(person, out message);
            if (!StartSideWork(person, work, out int index, out message)) return LifeOutcome.NotEnoughMoney;
            Money earned = DoSideWork(person, index, ShiftLength, Fix.One);
            person.ShiftHours += ShiftLength;
            person.Energy = Fix.Max(Fix.Zero, person.Energy - ShiftEnergy * work.Strain);
            return Accept("You earned " + earned + " in " + ShiftLength + " hours of " + work.Name.ToLowerInvariant() + ".", out message);
        }

        /// <summary>Plans side work for every week from now on.</summary>
        public LifeOutcome PlanSideWork(Person person, string workId, int weeklyHours, out string message)
        {
            SideWorkInfo? work = _settings.FindSideWork(workId);
            if (work == null) return Refuse("That side work does not exist.", out message);
            if (weeklyHours < 0 || weeklyHours > work.MaxWeeklyHours)
            {
                message = "Choose from 0 to " + work.MaxWeeklyHours + " hours a week.";
                return LifeOutcome.OutOfRange;
            }
            int now = 0;
            foreach (SideJob side in person.SideJobs)
            {
                if (side.Id == workId) now = side.WeeklyHours;
            }
            if (weeklyHours > now && PlannedHours(person) - now + weeklyHours > MostWeeklyHours) return TooBusy(person, out message);
            if (weeklyHours == 0 && now == 0) return Refuse("You have no weekly hours planned for this.", out message);
            if (!StartSideWork(person, work, out int index, out message)) return LifeOutcome.NotEnoughMoney;
            person.SideJobs[index] = new SideJob(workId, weeklyHours, person.SideJobs[index].HoursWorked);
            return Accept(weeklyHours == 0 ? "You stopped weekly " + work.Name.ToLowerInvariant() + "."
                : "You will spend " + weeklyHours + " hours a week on " + work.Name.ToLowerInvariant() + ".", out message);
        }

        public LifeOutcome StartCourse(Person person, string courseId, int weeklyHours, out string message)
        {
            CourseInfo? course = _settings.FindCourse(courseId);
            if (course == null) return Refuse("That course does not exist.", out message);
            if (person.Course.Length > 0) return Refuse("Finish or drop your current course first.", out message);
            if (person.FinishedCourses.Contains(courseId)) return Refuse("You already finished this course.", out message);
            if (course.Credential.Length > 0 && person.Credentials.Contains(course.Credential)) return Refuse("You already have what this course gives.", out message);
            if (!StudyFits(person, weeklyHours, out LifeOutcome problem, out message)) return problem;
            Money cost = course.Cost * _macro.PriceLevel;
            if (!Spend(person, cost, Money.Zero)) return TooPoor(person, cost, out message);
            person.Course = courseId;
            person.CourseHoursDone = Fix.Zero;
            person.StudyHours = weeklyHours;
            return Accept("You started " + course.Name + ".", out message);
        }

        public LifeOutcome SetStudyHours(Person person, int weeklyHours, out string message)
        {
            if (person.Course.Length == 0) return Refuse("Choose a course first.", out message);
            if (!StudyFits(person, weeklyHours, out LifeOutcome problem, out message)) return problem;
            person.StudyHours = weeklyHours;
            return Accept("You will study " + weeklyHours + " hours a week.", out message);
        }

        public LifeOutcome DropCourse(Person person, out string message)
        {
            if (person.Course.Length == 0) return Refuse("You are not taking a course.", out message);
            string name = _settings.FindCourse(person.Course)!.Name;
            person.Course = "";
            person.CourseHoursDone = Fix.Zero;
            person.StudyHours = 0;
            return Accept("You dropped " + name + ". The fee is not returned.", out message);
        }

        public LifeOutcome ChooseLiving(Person person, string kindId, string optionId, GameDate today, out string message)
        {
            int index = _settings.Living.FindIndex(kind => kind.Id == kindId);
            LivingOption? option = index < 0 ? null : _settings.Living[index].Find(optionId);
            if (option == null) return Refuse("That choice does not exist.", out message);
            if (person.Living[index] == optionId && !(index == HousingIndex && person.OwnsHome)) return Refuse("You already have this.", out message);
            LivingKind kind = _settings.Living[index];
            int hours = option.WeeklyHours - LivingChoice(person, index).WeeklyHours;
            if (hours > 0 && PlannedHours(person) + person.ShiftHours + hours > MostWeeklyHours && option != kind.Options[0]) return TooBusy(person, out message);

            Money cost = option.MoveCost * _macro.PriceLevel;
            if (!kind.Weekly)
            {
                // Pay for the rest of this billing month, so moving out just before the bill saves nothing.
                int monthDays = GameDate.DaysInMonth(today.Year, today.Month);
                int left = kind.Day > today.Day ? kind.Day - today.Day : kind.Day + monthDays - today.Day;
                cost += MonthlyCost(person, kind, option) * Fix.Ratio(Math.Min(left, monthDays), monthDays);
            }
            Money tax = SalesTaxOn(kind, cost), deposit = Money.Zero;
            if (option.LowestScore > 0)
            {
                LandlordAnswer answer = AskLandlord(person, option, today);
                if (answer == LandlordAnswer.No)
                    return Refuse("The landlord said no. They look for a credit score of " + option.LowestScore + ", and yours is " + ScoreOf(person, today).Value + ". A rented room needs no score.", out message);
                if (answer == LandlordAnswer.Deposit) deposit = DepositFor(person, option);
            }

            // The old landlord's deposit comes back first and can go toward the new one.
            Money returned = index == HousingIndex ? person.RentDeposit : Money.Zero;
            Money total = cost + tax + deposit;
            if (_ledger.Get(person.Cash).Balance + returned < total) return TooPoor(person, total - returned, out message);
            if (index == HousingIndex) ReturnRentDeposit(person);
            Spend(person, cost, tax);
            _ledger.Transfer(person.Cash, _outside, deposit);
            if (index == HousingIndex) person.RentDeposit = deposit;
            person.Living[index] = optionId;
            if (index == HousingIndex) person.HomeLot = -1;
            ShrinkPlans(person);
            return Accept(kind.Name + ": " + option.Name + (cost > Money.Zero ? ". You paid " + (cost + tax) + " now" + (deposit > Money.Zero ? ", and a deposit of " + deposit + " that you get back when you move out." : ".") : "."), out message);
        }

        public LifeOutcome SetRetirementShare(Person person, Fix share, out string message)
        {
            if (share < Fix.Zero || share > HighestRetirementShare)
            {
                message = "Choose from 0% to 50% of your pay.";
                return LifeOutcome.OutOfRange;
            }
            person.RetirementShare = share;
            return Accept((share * Hundred) + "% of your pay goes to retirement, before income tax.", out message);
        }

        public LifeOutcome WithdrawRetirement(Person person, Money amount, out string message)
        {
            Money balance = _ledger.Get(person.Retirement).Balance;
            if (amount <= Money.Zero)
            {
                message = "Enter an amount above $0.00.";
                return LifeOutcome.OutOfRange;
            }
            if (amount > balance)
            {
                message = "You have " + balance + " in retirement savings.";
                return LifeOutcome.NotEnoughMoney;
            }
            Money tax = amount * WithdrawalTax;
            TaxYear year = _taxes.FileOf(person.Actor).Year;
            _ledger.Transfer(person.Retirement, _taxes.Government, tax);
            _ledger.Transfer(person.Retirement, person.Cash, amount - tax);
            year.RetirementTakenOut += amount;
            year.Withheld += tax;
            return Accept("You took out " + amount + ". " + tax + " went toward tax, because withdrawals count as income.", out message);
        }

        public LifeOutcome SetAccountant(Person person, bool hired, out string message)
        {
            if (person.Accountant == hired) return Refuse(hired ? "You already have an accountant." : "You do not have an accountant.", out message);
            if (hired)
            {
                Money fee = _settings.AccountantMonthlyCost * _macro.PriceLevel;
                if (!Spend(person, fee, Money.Zero)) return TooPoor(person, fee, out message);
                _taxes.FileOf(person.Actor).SetAside = true;
            }
            person.Accountant = hired;
            return Accept(hired ? "Your accountant now sets money aside, pays tax on time and finds every business cost you can deduct."
                : "You let your accountant go. Setting money aside for taxes stays on.", out message);
        }

        public LifeOutcome SetTaxSaving(Person person, bool on, out string message)
        {
            TaxFile file = _taxes.FileOf(person.Actor);
            if (file.SetAside == on) return Refuse(on ? "Setting aside for taxes is already on." : "Setting aside for taxes is already off.", out message);
            if (!on && person.Accountant) return Refuse("Your accountant looks after this. Let them go first.", out message);
            file.SetAside = on;
            return Accept(on ? "Each week, money for taxes moves to its own account, and tax is paid on time."
                : "Money for taxes is no longer set aside. You will need to pay tax bills yourself.", out message);
        }

        public LifeOutcome PayTaxes(Person person, out string message)
        {
            TaxFile file = _taxes.FileOf(person.Actor);
            if (file.Owed() <= Money.Zero) return Refuse("You have no tax to pay right now.", out message);
            Money paid = _taxes.PayAll(file);
            if (paid <= Money.Zero)
            {
                message = "You owe " + file.Owed() + " and have no cash to pay it with.";
                return LifeOutcome.NotEnoughMoney;
            }
            Money left = file.Owed();
            return Accept("You paid " + paid + " of tax." + (left > Money.Zero ? " " + left + " is left." : ""), out message);
        }

        public LifeOutcome OpenBrokerage(Person person, Money deposit, out string message)
        {
            if (person.HasBrokerage) return Refuse("You already have a brokerage account.", out message);
            if (deposit < _settings.BrokerageMinimum)
            {
                message = "The first deposit must be at least " + _settings.BrokerageMinimum + ".";
                return LifeOutcome.OutOfRange;
            }
            if (_ledger.Get(person.Cash).Balance < deposit) return TooPoor(person, deposit, out message);
            person.Brokerage = _ledger.Open(person.Actor, AccountKind.Brokerage);
            _ledger.Transfer(person.Cash, person.Brokerage, deposit);
            return Accept("Your brokerage account is open with " + deposit + " in it.", out message);
        }

        private bool StartSideWork(Person person, SideWorkInfo work, out int index, out string message)
        {
            message = "";
            index = person.SideJobs.FindIndex(side => side.Id == work.Id);
            if (index >= 0) return true;
            Money cost = work.StartCost * _macro.PriceLevel;
            if (!Spend(person, cost, Money.Zero))
            {
                TooPoor(person, cost, out message);
                return false;
            }
            _taxes.FileOf(person.Actor).Year.BusinessCosts += cost;
            person.SideJobs.Add(new SideJob(work.Id, 0, 0));
            index = person.SideJobs.Count - 1;
            return true;
        }

        private bool StudyFits(Person person, int weeklyHours, out LifeOutcome problem, out string message)
        {
            message = "";
            problem = LifeOutcome.Done;
            if (weeklyHours < 1 || weeklyHours > 40)
            {
                message = "Choose from 1 to 40 hours a week.";
                problem = LifeOutcome.OutOfRange;
            }
            else if (weeklyHours > person.StudyHours && PlannedHours(person) - person.StudyHours + weeklyHours > MostWeeklyHours)
            {
                problem = TooBusy(person, out message);
            }
            return problem == LifeOutcome.Done;
        }

        private LifeOutcome TooBusy(Person person, out string message)
        {
            int free = Math.Max(0, MostWeeklyHours - PlannedHours(person) - person.ShiftHours);
            message = "Your week has " + free + " free hours left. Cut something back first.";
            return LifeOutcome.NotEnoughTime;
        }

        private LifeOutcome TooPoor(Person person, Money cost, out string message)
        {
            message = "It costs " + cost + ". You need " + (cost - _ledger.Get(person.Cash).Balance) + " more.";
            return LifeOutcome.NotEnoughMoney;
        }

        private static LifeOutcome Accept(string text, out string message)
        {
            message = text;
            return LifeOutcome.Done;
        }

        private static LifeOutcome Refuse(string text, out string message)
        {
            message = text;
            return LifeOutcome.NotAvailable;
        }

        public static string WithArticle(string title)
        {
            string lower = title.ToLowerInvariant();
            return ("aeiou".IndexOf(lower[0]) >= 0 ? "an " : "a ") + lower;
        }
    }
}
