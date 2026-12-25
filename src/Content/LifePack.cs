using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;

namespace Tycoon.Content
{
    /// <summary>Reads and checks everyday life: jobs, side work, courses, living costs, events and backgrounds.</summary>
    internal static class LifePack
    {
        public static LifeSettings? Read(IPackFiles files, string name, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var life = new LifeSettings();

            FieldReader? rules = file.Section("rules");
            if (rules != null)
            {
                life.BrokerageMinimum = rules.Amount("brokerage_minimum", 1, 1_000_000);
                life.AccountantMonthlyCost = rules.Amount("accountant_monthly_cost", 0, 100_000);
                life.LateBillFee = rules.Rate("late_bill_fee", 0m, 0.25m);
                life.LayoffChance = rules.Rate("layoff_chance", 0m, 0.10m);
                rules.RejectUnknownFields();
            }

            var courseIds = new HashSet<string>();
            var credentials = new HashSet<string>();
            foreach (FieldReader item in file.Items("courses", 0, 200))
            {
                var course = new CourseInfo
                {
                    Id = item.NewId("id", courseIds), Name = item.Text("name"), Cost = item.Amount("cost", 0, 10_000_000),
                    Hours = item.WholeNumber("hours", 1, 20_000), Credential = item.Has("credential") ? item.Text("credential") : "",
                    Teaches = Skills(item, "teaches", 100),
                };
                if (course.Credential.Length > 0) credentials.Add(course.Credential);
                item.RejectUnknownFields();
                life.Courses.Add(course);
            }

            ReadJobs(file, life, credentials);
            ReadSideWork(file, life);
            ReadLiving(file, life);
            ReadEvents(file, life);
            ReadStarts(file, life, credentials);
            file.RejectUnknownFields();
            return life;
        }

        private static void ReadJobs(FieldReader file, LifeSettings life, HashSet<string> credentials)
        {
            var ids = new HashSet<string>();
            bool open = false;
            foreach (FieldReader item in file.Items("jobs", 1, 500))
            {
                var job = new JobInfo
                {
                    Id = item.NewId("id", ids), Title = item.Text("title"), Track = item.Text("track"), YearlyPay = item.Amount("yearly_pay", 1, 100_000_000),
                    WeeklyHours = item.WholeNumber("weekly_hours", 1, 60), Strain = Strain(item), Credential = item.Has("credential") ? item.Text("credential") : "",
                    ExperienceMonths = item.Has("experience_months") ? item.WholeNumber("experience_months", 0, 600) : 0,
                    Asks = Skills(item, "asks", 100), Teaches = Skills(item, "teaches", 10), AlwaysHires = item.Has("always_hires") && item.Flag("always_hires"),
                };
                if (job.Credential.Length > 0 && !credentials.Contains(job.Credential)) item.Problem("credential", "is not given by any course");
                open |= job.AlwaysHires;
                item.RejectUnknownFields();
                life.Jobs.Add(job);
            }
            if (!open) file.Problem("jobs", "needs at least one with \"always_hires\": true, so nobody can get stuck without work");
        }

        private static void ReadSideWork(FieldReader file, LifeSettings life)
        {
            var ids = new HashSet<string>();
            bool free = false;
            foreach (FieldReader item in file.Items("side_work", 1, 200))
            {
                var work = new SideWorkInfo
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), StartCost = item.Amount("start_cost", 0, 1_000_000),
                    HourlyPay = item.Amount("hourly_pay", 0.01m, 10_000), CostShare = item.Rate("cost_share", 0m, 0.90m), Strain = Strain(item),
                    Teaches = Skills(item, "teaches", 10), MaxWeeklyHours = item.WholeNumber("max_weekly_hours", 1, 60), Swing = item.Rate("swing", 0m, 1m),
                };
                if (item.Has("skill"))
                {
                    string skill = item.Text("skill");
                    if (skill == "finance") work.Skill = Skill.Finance;
                    else if (skill == "negotiation") work.Skill = Skill.Negotiation;
                    else if (skill == "management") work.Skill = Skill.Management;
                    else item.Problem("skill", "must be finance, negotiation or management");
                }
                free |= work.StartCost == Money.Zero;
                item.RejectUnknownFields();
                life.SideWork.Add(work);
            }
            if (!free) file.Problem("side_work", "needs at least one with no start cost, so nobody can get stuck without money");
        }

        private static void ReadLiving(FieldReader file, LifeSettings life)
        {
            var ids = new HashSet<string>();
            foreach (FieldReader item in file.Items("living", 1, 20))
            {
                var kind = new LivingKind { Id = item.NewId("id", ids), Name = item.Text("name"), Weekly = item.Has("weekly") && item.Flag("weekly") };
                if (!kind.Weekly) kind.Day = item.WholeNumber("due_day", 1, 28);
                kind.BuildsCredit = item.Has("builds_credit") && item.Flag("builds_credit");
                kind.SalesTaxed = item.Has("sales_taxed") && item.Flag("sales_taxed");
                var optionIds = new HashSet<string>();
                foreach (FieldReader choice in item.Items("options", 1, 50))
                {
                    var option = new LivingOption
                    {
                        Id = choice.NewId("id", optionIds), Name = choice.Text("name"), MonthlyCost = choice.Amount("monthly_cost", 0, 100_000_000),
                        MoveCost = choice.Amount("move_cost", 0, 100_000_000), Comfort = choice.Rate("comfort", -50m, 50m),
                        WeeklyHours = choice.WholeNumber("weekly_hours", 0, 30),
                        LowestScore = choice.Has("lowest_score") ? choice.WholeNumber("lowest_score", 300, 850) : 0,
                    };
                    if (kind.Options.Count == 0 && (option.MonthlyCost > Money.Zero || option.MoveCost > Money.Zero || option.LowestScore > 0))
                        choice.Problem("monthly_cost", "and move_cost must be 0 for the first option, with no lowest_score, because people who cannot pay fall back to it");
                    choice.RejectUnknownFields();
                    kind.Options.Add(option);
                }
                item.RejectUnknownFields();
                life.Living.Add(kind);
            }
        }

        private static void ReadEvents(FieldReader file, LifeSettings life)
        {
            var ids = new HashSet<string>();
            foreach (FieldReader item in file.Items("events", 0, 500))
            {
                var found = new LifeEventInfo { Id = item.NewId("id", ids), Text = item.Text("text"), MonthlyChance = item.Rate("monthly_chance", 0m, 0.50m) };
                string kind = item.Text("kind");
                if (kind == "bill" || kind == "gift")
                {
                    found.Kind = kind == "bill" ? LifeEventKind.Bill : LifeEventKind.Gift;
                    found.LowCost = item.Amount("low", 1, 10_000_000);
                    found.HighCost = item.Amount("high", 1, 10_000_000);
                    if (found.HighCost < found.LowCost) item.Problem("high", "is below low");
                }
                else if (kind == "energy")
                {
                    found.Kind = LifeEventKind.Energy;
                    found.EnergyChange = item.WholeNumber("energy", -50, 50);
                }
                else if (kind.Length > 0) item.Problem("kind", "must be bill, gift or energy");

                if (item.Has("needs_living") || item.Has("needs_option"))
                {
                    found.NeedsKind = item.Text("needs_living");
                    found.NeedsOption = item.Text("needs_option");
                    if (life.FindLiving(found.NeedsKind)?.Find(found.NeedsOption) == null)
                        item.Problem("needs_option", "and needs_living must name a living choice from this file");
                }
                item.RejectUnknownFields();
                life.Events.Add(found);
            }
        }

        private static void ReadStarts(FieldReader file, LifeSettings life, HashSet<string> credentials)
        {
            var ids = new HashSet<string>();
            foreach (FieldReader item in file.Items("starts", 1, 50))
            {
                var start = new StartInfo
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), About = item.Text("about"), Age = item.WholeNumber("age", 18, 80),
                    Cash = item.Amount("cash", 0, 1_000_000_000), Credential = item.Has("credential") ? item.Text("credential") : "", Skills = Skills(item, "skills", 100),
                };
                if (start.Credential.Length > 0 && !credentials.Contains(start.Credential)) item.Problem("credential", "is not given by any course");
                if (item.Has("debt"))
                {
                    FieldReader? debt = item.Section("debt");
                    if (debt != null)
                    {
                        start.DebtName = debt.Text("name");
                        start.Debt = debt.Amount("amount", 1, 10_000_000);
                        start.DebtRate = debt.Rate("rate", 0m, 0.40m);
                        start.DebtPayment = debt.Amount("monthly_payment", 1, 1_000_000);
                        start.DebtYearsOpen = debt.WholeNumber("years_open", 0, 30);
                        if (start.DebtPayment <= start.Debt * (start.DebtRate * Fix.Ratio(1, 12)))
                            debt.Problem("monthly_payment", "does not cover the interest, so the debt would grow forever");
                        debt.RejectUnknownFields();
                    }
                }
                FieldReader? living = item.Section("living");
                if (living != null)
                {
                    foreach (LivingKind kind in life.Living)
                    {
                        string option = living.Text(kind.Id);
                        if (option.Length > 0 && kind.Find(option) == null) living.Problem(kind.Id, "is \"" + option + "\", which is not one of the options");
                        start.Living.Add(option);
                    }
                    living.RejectUnknownFields();
                }
                item.RejectUnknownFields();
                life.Starts.Add(start);
            }
        }

        private static Fix Strain(FieldReader item) => item.Has("strain") ? item.Rate("strain", 0.5m, 3m) : Fix.One;

        private static SkillSet Skills(FieldReader item, string field, decimal most)
        {
            var skills = new SkillSet();
            if (!item.Has(field)) return skills;
            FieldReader? found = item.Section(field);
            if (found == null) return skills;
            if (found.Has("finance")) skills.Finance = found.Rate("finance", 0m, most);
            if (found.Has("negotiation")) skills.Negotiation = found.Rate("negotiation", 0m, most);
            if (found.Has("management")) skills.Management = found.Rate("management", 0m, most);
            found.RejectUnknownFields();
            return skills;
        }
    }
}
