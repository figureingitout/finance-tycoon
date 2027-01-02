using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Life;
using Tycoon.Sim.Tax;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Builds what the life, job and tax screens show. Reads the world and never changes it.</summary>
    internal static class LifeReader
    {
        public static LifeView Life(GameWorld world)
        {
            Person person = world.PlayerPerson;
            LifeEngine life = world.Life;
            var view = new LifeView
            {
                Name = world.Actors.NameOf(world.Player),
                Age = person.AgeOn(world.Today),
                JobTitle = person.Job.Length == 0 ? "" : life.Settings.FindJob(person.Job)!.Title,
                YearlyPay = person.YearlyPay,
                Cash = world.GetAccount(person.Cash).Balance,
                TaxSavings = world.GetAccount(person.TaxSavings).Balance,
                Retirement = world.GetAccount(person.Retirement).Balance,
                HasBrokerage = person.HasBrokerage,
                Brokerage = !person.HasBrokerage ? Money.Zero
                    : world.PlayerBroker == null ? world.GetAccount(person.Brokerage).Balance : world.Broker.Equity(world.PlayerBroker),
                BrokerageMinimum = life.Settings.BrokerageMinimum,
                NetWorth = world.NetWorthOf(person),
                Businesses = world.BusinessWorth(person), Banks = world.BankWorth(person), Property = world.EstateWorth(person), Things = world.ThingsWorth(person), Giants = world.GiantsWorth(person), HedgeFund = world.FundOf(person.Actor) is OwnFund fund ? world.StakeIn(fund) : Money.Zero, AssetManager = world.ManagerWorth(person),
                Goods = world.GoodsWorth(person), Deposits = person.RentDeposit + person.Credit.Deposits(), TaxDue = life.TaxDue(person, world.Today),
                MonthlySpending = life.MonthlySpending(person),
                RetirementShare = person.RetirementShare,
                Energy = person.Energy,
                Reputation = person.Reputation,
                Finance = person.Skills.Finance,
                Negotiation = person.Skills.Negotiation,
                Management = person.Skills.Management,
                PlannedHours = life.PlannedHours(person) + person.ShiftHours,
                MostHours = LifeEngine.MostWeeklyHours,
                StudyHours = person.StudyHours,
                Accountant = person.Accountant,
            };
            if (person.Course.Length > 0)
            {
                CourseInfo course = life.Settings.FindCourse(person.Course)!;
                view.Course = course.Name;
                view.CourseProgress = Fix.Min(Fix.One, person.CourseHoursDone / Fix.FromInt(course.Hours));
            }
            foreach (OverdueBill bill in person.Overdue) view.OverdueBills += bill.Owed;
            foreach (CreditAccount account in person.Credit.Accounts)
            {
                if (account.Balance > Money.Zero)
                    view.Debts.Add(new DebtView { Number = account.Number, Name = account.Name, Balance = account.Balance, Rate = life.RateOf(account), MonthlyPayment = life.MonthlyPayment(account) });
            }
            return view;
        }

        public static List<JobView> Jobs(GameWorld world)
        {
            Person person = world.PlayerPerson;
            var views = new List<JobView>();
            foreach (JobInfo job in world.Life.Settings.Jobs)
            {
                var view = new JobView
                {
                    Id = job.Id, Title = job.Title, WeeklyHours = job.WeeklyHours, YearlyPay = world.Life.OfferedPay(person, job),
                    Chance = world.Life.OfferChance(person, job), Improve = WhatWouldHelp(world.Life.Settings, person, job),
                };
                foreach (Application item in person.Applications)
                {
                    if (item.Job == job.Id) SetStatus(view, JobStatus.Applied, item.Day);
                }
                foreach (Application item in person.TurnedDown)
                {
                    if (item.Job == job.Id) SetStatus(view, JobStatus.Waiting, item.Day);
                }
                if (person.Job == job.Id)
                {
                    view.Status = JobStatus.Current;
                    view.YearlyPay = person.YearlyPay;
                }
                views.Add(view);
            }
            return views;
        }

        private static void SetStatus(JobView view, JobStatus status, GameDate day)
        {
            view.Status = status;
            view.Day = day;
        }

        private static string WhatWouldHelp(LifeSettings settings, Person person, JobInfo job)
        {
            if (job.AlwaysHires) return "";
            var parts = new List<string>();
            if (job.Credential.Length > 0 && !person.Credentials.Contains(job.Credential))
            {
                CourseInfo? course = settings.Courses.Find(item => item.Credential == job.Credential);
                if (course != null) parts.Add(course.Name.ToLowerInvariant());
            }
            int months = person.WeeksIn(job.Track) * 12 / 52;
            if (months < job.ExperienceMonths) parts.Add(job.ExperienceMonths - months + " more months in " + job.Track);
            for (Skill skill = Skill.Finance; skill <= Skill.Management; skill++)
            {
                if (person.Skills.Of(skill) < job.Asks.Of(skill)) parts.Add(NameOf(skill) + " " + Whole(job.Asks.Of(skill)));
            }
            return parts.Count == 0 ? "" : "Helps: " + string.Join(", ", parts);
        }

        public static List<SideWorkView> SideWork(GameWorld world)
        {
            Person person = world.PlayerPerson;
            var views = new List<SideWorkView>();
            foreach (SideWorkInfo work in world.Life.Settings.SideWork)
            {
                int at = person.SideJobs.FindIndex(side => side.Id == work.Id);
                Money pay = world.Life.SideHourlyPay(person, work, at < 0 ? 0 : person.SideJobs[at].HoursWorked);
                views.Add(new SideWorkView
                {
                    Id = work.Id, Name = work.Name, StartCost = work.StartCost * world.Macro.PriceLevel, Started = at >= 0,
                    HourlyProfit = pay - pay * work.CostShare, WeeklyHours = at < 0 ? 0 : person.SideJobs[at].WeeklyHours,
                    MostWeeklyHours = work.MaxWeeklyHours,
                });
            }
            return views;
        }

        public static List<CourseView> Courses(GameWorld world)
        {
            Person person = world.PlayerPerson;
            var views = new List<CourseView>();
            foreach (CourseInfo course in world.Life.Settings.Courses)
            {
                var gives = new List<string>();
                if (course.Credential.Length > 0) gives.Add("a credential");
                for (Skill skill = Skill.Finance; skill <= Skill.Management; skill++)
                {
                    if (course.Teaches.Of(skill) > Fix.Zero) gives.Add(NameOf(skill));
                }
                views.Add(new CourseView
                {
                    Id = course.Id, Name = course.Name, Cost = course.Cost * world.Macro.PriceLevel, Hours = course.Hours, Gives = string.Join(", ", gives),
                    Finished = person.FinishedCourses.Contains(course.Id) || (course.Credential.Length > 0 && person.Credentials.Contains(course.Credential)),
                });
            }
            return views;
        }

        public static List<LivingView> Living(GameWorld world)
        {
            Person person = world.PlayerPerson;
            var views = new List<LivingView>();
            for (int i = 0; i < world.Life.Settings.Living.Count; i++)
            {
                LivingKind kind = world.Life.Settings.Living[i];
                var view = new LivingView { Id = kind.Id, Name = kind.Name };
                LivingOption now = world.Life.LivingChoice(person, i);
                bool owns = kind.Options.IndexOf(now) < 0;
                if (owns) view.Options.Add(new LivingOptionView { Id = now.Id, Name = now.Name, WeeklyHours = now.WeeklyHours, Comfort = now.Comfort, Chosen = true, IsOwn = true });
                foreach (LivingOption option in kind.Options)
                {
                    view.Options.Add(new LivingOptionView
                    {
                        Id = option.Id, Name = option.Name, MonthlyCost = world.Life.MonthlyCost(person, kind, option), MoveCost = option.MoveCost * world.Macro.PriceLevel,
                        WeeklyHours = option.WeeklyHours, Comfort = option.Comfort, Chosen = option == now,
                        Landlord = world.Life.AskLandlord(person, option, world.Today), LowestScore = option.LowestScore, Deposit = world.Life.DepositFor(person, option),
                    });
                }
                views.Add(view);
            }
            return views;
        }

        private static Money Sum(Money[] parts)
        {
            Money all = Money.Zero;
            foreach (Money part in parts) all += part;
            return all;
        }

        public static TaxView Taxes(GameWorld world)
        {
            TaxFile file = world.Taxes.FileOf(world.Player);
            GameDate today = world.Today;
            var view = new TaxView
            {
                Year = file.Year.Year,
                Income = TaxMath.Work(world.Taxes.Rules, file.Year).Income,
                Withheld = file.Year.Withheld,
                SalesTax = file.Year.SalesTax,
                BuildingUp = Money.Max(Money.Zero, world.Taxes.OwedSoFar(file, today)),
                SetAside = world.GetAccount(file.Savings).Balance,
                SettingAside = file.SetAside,
                RefundComing = file.Refund,
                NextDeadline = NextDeadline(today),
                Gifts = file.Year.Gifts, GiftsWaiting = Sum(file.Year.GiftsCarriedIn),
                RetirementRoom = Money.Max(Money.Zero, world.Taxes.Rules.RetirementLimit - file.Year.RetirementPaidIn),
            };
            foreach (TaxBill bill in file.Bills)
            {
                view.Bills.Add(new TaxBillView
                {
                    Quarterly = bill.Kind == TaxBillKind.Quarterly, Year = bill.Year, Due = bill.Due, Owed = bill.Owed, LateCharges = bill.Late, Late = today > bill.Due,
                });
            }
            for (int i = file.Reports.Count - 1; i >= 0; i--) view.Reports.Add(file.Reports[i]);
            return view;
        }

        private static GameDate NextDeadline(GameDate today)
        {
            foreach (int month in new[] { 1, 4, 6, 9 })
            {
                GameDate day = GameDate.Of(today.Year, month, TaxOffice.DueDay);
                if (day >= today) return day;
            }
            return GameDate.Of(today.Year + 1, 1, TaxOffice.DueDay);
        }

        public static RunView Run(GameWorld world, string eraName, long playMilliseconds)
        {
            RunRules rules = world.Rules;
            string mode = rules.Mode == GameMode.TimeBased ? "Time-based" : rules.Mode == GameMode.WealthTarget ? "Wealth target" : rules.Mode == GameMode.Challenge ? "Challenge" : "Sandbox";
            string goal = world.Challenge != null ? world.Challenge.Name :  rules.Mode == GameMode.TimeBased ? "Highest net worth after " + rules.Years + " years"
                : rules.Mode == GameMode.Sandbox ? "No goal"
                : rules.Target > Money.Zero ? "Reach " + rules.Target : "Become the richest person in the world";
            return new RunView { Mode = mode, Goal = goal, EraName = eraName, PlayMilliseconds = playMilliseconds, OwnerActed = world.Reserve.OwnerActed };
        }

        private static string NameOf(Skill skill) => skill == Skill.Finance ? "finance" : skill == Skill.Negotiation ? "negotiation" : "management";
        private static string Whole(Fix value) => (value.Raw / Fix.Scale).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
