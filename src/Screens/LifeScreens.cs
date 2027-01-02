using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Tax;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>The profile tab: work, study, daily life, savings, debts and taxes.</summary>
    internal sealed class LifeScreens
    {
        private const string Housing = "housing";

        /// <summary>With at least this chance a job counts as one the player can get now.</summary>
        private static readonly Fix GoodChance = Fix.Ratio(20, 100);
        private const int LaterShown = 4;

        private readonly ScreenKit _kit;
        private bool _allJobs;

        public LifeScreens(ScreenKit kit) { _kit = kit; }

        public async Task AddProfileAsync(Page page)
        {
            LifeView life = await _kit.Game.GetLifeAsync();
            TaxView tax = await _kit.Game.GetTaxSummaryAsync();
            GoalView goal = await _kit.Game.GetGoalAsync();
            page.Title = life.Name;
            page.Subtitle = goal.Title + ", " + life.Age + " years old, " + (life.JobTitle.Length == 0 ? "out of work" : life.JobTitle);
            page.Add("body", new FiguresItem()
                .Add("Energy", Words.Whole(life.Energy), _kit.Term("energy")).Add("Reputation", Words.Whole(life.Reputation), _kit.Term("reputation"))
                .Add("Finance", Words.Whole(life.Finance), _kit.Term("skills")).Add("Negotiation", Words.Whole(life.Negotiation), _kit.Term("skills"))
                .Add("Management", Words.Whole(life.Management), _kit.Term("skills")).Add("Free hours a week", Words.Number(life.MostHours - life.PlannedHours)));

            page.Heading("Your life");
            FamilyView family = await _kit.Game.GetFamilyAsync();
            if (family.HasFamilies) Link(page, "family", "Family", FamilyScreens.Summary(family));
            Link(page, "work", "Work", life.JobTitle.Length == 0 ? "Find a job or do side work" : life.JobTitle + ", " + Words.Money(life.YearlyPay) + " a year");
            Link(page, "study", "Study", life.Course.Length == 0 ? "Courses that open better jobs" : life.Course + ", " + Words.Percent(life.CourseProgress, "0") + " done");
            Link(page, "living", "Daily life", "Spending about " + Words.Money(life.MonthlySpending) + " a month");
            OwnFundView fund = await _kit.Game.GetOwnFundAsync();
            if (fund.CanExist) Link(page, "hedgefund", fund.Exists ? fund.Name : "Your own hedge fund", InvestorScreens.Summary(fund), "myfund");
            ManagerView house = await _kit.Game.GetManagerAsync();
            if (house.CanExist) Link(page, "etf", house.Exists ? house.Name : "Your own asset manager", ManagerScreens.Summary(house), "assetmanager");
            ThingsView things = await _kit.Game.GetThingsAsync();
            if (things.Exist) Link(page, "things", "Boats, cars and art", ThingScreens.Summary(things));
            GiantsView giants = await _kit.Game.GetGiantsAsync();
            if (giants.Exist) Link(page, "giants", "Giant projects", GiantScreens.Summary(giants));
            CasinosView casinos = await _kit.Game.GetCasinosAsync();
            if (casinos.Exist) Link(page, "casino", "Casinos", CasinoScreens.Summary(casinos), "casinos");
            GivingView giving = await _kit.Game.GetGivingAsync();
            if (giving.Exist)
            {
                Link(page, "giving", "Giving", GivingScreens.Summary(giving));
                Link(page, "handshake", "How people see you", GivingScreens.InShort(giving), "reputation");
            }
            Link(page, "savings", "Savings and debts", life.Debts.Count == 0 ? "No debts" : Words.Count(life.Debts.Count, "debt"), "debts");
            CreditView credit = await _kit.Game.GetCreditAsync();
            Link(page, "score", "Credit report", "Your score is " + credit.Score + ", " + Words.BandName(credit.Band).ToLowerInvariant(), "credit");
            Link(page, "taxes", "Taxes", tax.Bills.Count == 0 ? "Nothing to pay now" : Words.Count(tax.Bills.Count, "bill") + " to pay");

            page.Heading("Your run");
            RowItem? target = GoalScreens.Row(_kit, goal);
            if (target != null) page.Add("to goal", target);
            else Link(page, "goal", "This run", "A sandbox run, without a goal");
            Link(page, "economy", "Rich list", goal.Place <= 0 ? "The richest people in the world" : "You are number " + Words.Number(goal.Place) + " in the world", "richlist");
            Link(page, "weekly", "Weekly goals", WeeklyScreens.Summary(await _kit.Game.GetWeeklyAsync()));
            ChoicesView choices = await _kit.Game.GetChoicesAsync();
            if (choices.Exist) Link(page, "choice", "Your choices", ChoiceScreens.Summary(choices), "choices");
            RivalsView rivals = await _kit.Game.GetRivalsAsync();
            if (rivals.Exist) Link(page, "rivals", "Rivals", RivalScreens.Summary(rivals));
            Link(page, "medal", "Achievements", goal.Earned + " of " + goal.AllAchievements, "achievements");
            IReadOnlyList<YearView> years = await _kit.Game.GetYearsAsync();
            Link(page, "journal", "Your years", years.Count == 0 ? "The first one comes on January 1" : "Look back at " + years[0].Year.ToString(System.Globalization.CultureInfo.InvariantCulture) + (years.Count == 1 ? "" : " and before"), "years");
            Link(page, "list", "Best runs", "Your records on this iPhone", "records");

            page.Heading("The app");
            Link(page, "help", "Help", "Lessons, first steps and what words mean");
            Link(page, "settings", "Settings", "Colors, time, tips and warnings");
            page.Add("runs", new RowItem
            {
                Icon = "runs", Title = "All runs", Detail = "Saves this one first", Tap = PageButton.Do("Open", "Save and go to the list of runs", () => { _kit.Session.Close(); return ""; }),
            });
            page.Text("note", Words.Disclaimer);
        }

        private void Link(Page page, string icon, string title, string detail, string place = "") =>
            page.Add("to " + icon, new RowItem { Icon = icon, Title = title, Detail = detail, Tap = _kit.Go("Open", "Open " + title, place.Length == 0 ? icon : place) });

        // ---- Work and study ---------------------------------------------------------------------------------

        public async Task AddWorkAsync(Page page)
        {
            page.Title = "Work";
            LifeView life = await _kit.Game.GetLifeAsync();
            page.Text("hours", life.MostHours - life.PlannedHours + " of " + life.MostHours + " hours are free each week.");

            IReadOnlyList<JobView> jobs = await _kit.Game.GetJobsAsync();
            foreach (JobView job in jobs)
            {
                if (job.Status != JobStatus.Current) continue;
                var card = page.Add("job-now", new CardItem { Kind = CardKind.Step, Title = job.Title, Detail = "Your job. " + Words.Money(job.YearlyPay) + " a year before tax, " + job.WeeklyHours + " hours a week. Paid every second Friday." });
                card.Actions.Add(_kit.Risky("quit", "Quit", "Quit your job", new QuitJob()));
            }

            var open = new List<JobView>();
            var later = new List<JobView>();
            foreach (JobView job in jobs) if (job.Status != JobStatus.Current) (job.Status == JobStatus.Open && job.Chance < GoodChance ? later : open).Add(job);
            if (life.JobTitle.Length == 0) AddOpenJobs(page, open, "Jobs you can get");
            await AddSideWorkAsync(page);
            if (life.JobTitle.Length > 0) AddOpenJobs(page, open, "Other jobs you can get");
            if (later.Count == 0) return;
            page.Heading("Jobs for later");
            page.Text("later", "Study and months of work raise your chance. You can apply for these now, but they will most likely say no.");
            // The ones within reach come first.
            later.Sort((a, b) => a.Chance != b.Chance ? b.Chance.CompareTo(a.Chance) : a.YearlyPay.CompareTo(b.YearlyPay));
            int shown = _allJobs ? later.Count : Math.Min(LaterShown, later.Count);
            for (int i = 0; i < shown; i++) AddJob(page, later[i]);
            if (shown < later.Count) page.Add("more-jobs", new ButtonsItem()).All.Add(PageButton.Do("Show all " + later.Count, "Show all " + later.Count + " jobs for later", () => { _allJobs = true; return ""; }));
        }

        private void AddOpenJobs(Page page, List<JobView> open, string title)
        {
            page.Heading(title);
            page.Text("apply", open.Count == 0 ? "None right now." : "Tap a job to apply. Applying is free.");
            foreach (JobView job in open) AddJob(page, job);
        }

        private void AddJob(Page page, JobView job)
        {
            string state = job.Status == JobStatus.Applied ? "Applied. They answer by " + job.Day.Words
                : job.Status == JobStatus.Waiting ? "They chose someone else. Open again on " + job.Day.Words : job.Improve;
            page.Add("job " + job.Id, new RowItem
            {
                Title = job.Title, Detail = job.WeeklyHours + " hours a week" + (state.Length == 0 ? "" : "\n" + state), Value = Words.Money(job.YearlyPay),
                Note = job.Status == JobStatus.Open ? Words.Chance(job.Chance) + " chance" : "", NoteTone = Tone.Quiet,
                Tap = job.Status == JobStatus.Open ? _kit.Act("Apply", "Apply to be " + job.Title, new ApplyForJob(job.Id)) : null,
            });
        }

        private async Task AddSideWorkAsync(Page page)
        {
            page.Heading("Side work");
            var shifts = new ChipsItem();
            foreach (SideWorkView work in await _kit.Game.GetSideWorkAsync())
            {
                shifts.Choices.Add(_kit.Act(work.Name, "Work a 4 hour shift of " + work.Name, new WorkShift(work.Id)));
                page.Add("side " + work.Id, new StepperItem
                {
                    Holds = false, Title = work.Name, Value = work.WeeklyHours + " h", Detail = "About " + Words.Money(work.HourlyProfit) + " an hour after costs" + (work.Started || work.StartCost <= Money.Zero ? "" : ". " + Words.Money(work.StartCost) + " to start"),
                    Less = _kit.Act("4 fewer hours", "4 fewer weekly hours of " + work.Name, new PlanSideWork(work.Id, Math.Max(0, work.WeeklyHours - 4))),
                    More = _kit.Act("4 more hours", "4 more weekly hours of " + work.Name, new PlanSideWork(work.Id, Math.Min(work.MostWeeklyHours, work.WeeklyHours + 4))),
                });
            }
            page.Text("shift", "Or work one 4 hour shift now:");
            page.Add("shifts", shifts);
        }

        public async Task AddStudyAsync(Page page)
        {
            page.Title = "Study";
            LifeView life = await _kit.Game.GetLifeAsync();
            if (life.Course.Length > 0)
            {
                var now = page.Add("course-now", new CardItem { Kind = CardKind.Step, Title = life.Course, Detail = Words.Percent(life.CourseProgress, "0") + " done", Meter = (double)life.CourseProgress.ToDecimal() });
                now.Actions.Add(_kit.Act("Drop course", "Drop this course", new DropCourse()));
                page.Add("hours", new StepperItem
                {
                    Holds = false, Title = "Hours a week", Detail = life.MostHours - life.PlannedHours + " more are free", Value = life.StudyHours + " h",
                    Less = _kit.Act("5 fewer hours", "Study 5 fewer hours a week", new SetStudyHours(life.StudyHours - 5)), More = _kit.Act("5 more hours", "Study 5 more hours a week", new SetStudyHours(life.StudyHours + 5)),
                });
            }
            page.Heading(life.Course.Length > 0 ? "Other courses" : "Courses");
            foreach (CourseView course in await _kit.Game.GetCoursesAsync())
            {
                page.Add("course " + course.Id, new RowItem
                {
                    Title = course.Name, Detail = course.Finished ? "Finished" : Words.Number(course.Hours) + " hours\nGives " + course.Gives, Value = course.Finished ? "" : Words.Money(course.Cost), Chosen = course.Finished,
                    Tap = course.Finished || life.Course.Length > 0 ? null : _kit.Act("Start", "Start " + course.Name + " at 10 hours a week", new StartCourse(course.Id, 10)),
                });
            }
            page.Text("one", life.Course.Length > 0 ? "You can take one course at a time." : "Tap a course to pay for it and start, at 10 hours a week.");
        }

        // ---- Daily life -------------------------------------------------------------------------------------

        public async Task AddLivingAsync(Page page)
        {
            page.Title = "Daily life";
            LifeView life = await _kit.Game.GetLifeAsync();
            IReadOnlyList<LivingView> living = await _kit.Game.GetLivingAsync();
            Fix comfort = Fix.Zero;
            foreach (LivingView kind in living) foreach (LivingOptionView option in kind.Options) if (option.Chosen) comfort += option.Comfort;
            page.Add("spending", new FiguresItem().Add("Spending a month", Words.Money(life.MonthlySpending)).Add("Comfort of it all", Words.Whole(comfort), _kit.Term("comfort")).Add("Energy", Words.Whole(life.Energy), _kit.Term("energy")));
            foreach (LivingView kind in living)
            {
                page.Heading(kind.Name);
                if (kind.Id == Housing)
                {
                    LivingOptionView home = kind.Options.Find(option => option.Chosen)!;
                    page.Add("home", new RowItem { Icon = "property", Title = home.Name, Detail = "Rent another one, or buy your own", Value = home.IsOwn ? "Yours" : Cost(home), Tap = _kit.Go("Open", "Open where you live", "home") });
                }
                else AddOptions(page, _kit, kind, false);
            }
        }

        /// <param name="othersOnly">Leaves out the one the player has now.</param>
        public static void AddOptions(Page page, ScreenKit kit, LivingView kind, bool othersOnly)
        {
            foreach (LivingOptionView option in kind.Options)
            {
                if (othersOnly && option.Chosen) continue;
                page.Add("living " + kind.Id + " " + option.Id, new RowItem
                {
                    Title = option.Name, Value = Cost(option), Chosen = option.Chosen,
                    Detail = Comfort(option.Comfort) + (option.WeeklyHours > 0 ? ", takes " + option.WeeklyHours + " hours a week" : "")
                        + (option.MoveCost > Money.Zero && !option.Chosen ? ", " + Words.Money(option.MoveCost) + " to switch" : "") + Landlord(option),
                    Tap = option.Chosen || option.Landlord == LandlordAnswer.No ? null : kit.Act("Choose", "Choose " + option.Name, new ChooseLiving(kind.Id, option.Id)),
                });
            }
        }

        /// <summary>How pleasant a choice is, in words that say what the number is about.</summary>
        public static string Comfort(Fix comfort) => comfort >= Fix.One ? "Adds " + Words.Whole(comfort) + " comfort" : "Adds no comfort";

        /// <summary>What the landlord says to the player's credit score.</summary>
        private static string Landlord(LivingOptionView option) => option.Chosen || option.Landlord == LandlordAnswer.Yes ? ""
            : option.Landlord == LandlordAnswer.Deposit ? "\nAsks for a deposit of " + Words.Money(option.Deposit) + ", which you get back. No deposit from a score of " + option.LowestScore + "."
            : "\nThis landlord wants a higher credit score. No deposit from a score of " + option.LowestScore + ".";

        private static string Cost(LivingOptionView option) => option.MonthlyCost <= Money.Zero ? "Free" : Words.Money(option.MonthlyCost) + " a month";

        // ---- Savings and debts ------------------------------------------------------------------------------

        public async Task AddDebtsAsync(Page page)
        {
            page.Title = "Savings and debts";
            LifeView life = await _kit.Game.GetLifeAsync();
            page.Add("cash", new FiguresItem().Add("Bank account", Words.Money(life.Cash)).Add("Spending a month", Words.Money(life.MonthlySpending)));
            page.Heading("Retirement");
            Fix step = Fix.Ratio(5, 100);
            page.Add("retirement", new FiguresItem().Add("Saved", Words.Money(life.Retirement), _kit.Term("retirement")));
            page.Add("share", new StepperItem
            {
                Holds = false, Title = "From each paycheck", Value = Words.Percent(life.RetirementShare, "0"),
                Less = _kit.Act("5% less", "Save 5% less for retirement", new SetRetirementShare(life.RetirementShare - step)), More = _kit.Act("5% more", "Save 5% more for retirement", new SetRetirementShare(life.RetirementShare + step)),
            });
            if (life.Retirement > Money.Zero)
                page.Actions("take-out", _kit.Risky("retirement", "Take out all", "Take out all retirement savings", new WithdrawRetirement(life.Retirement)));

            CreditView credit = await _kit.Game.GetCreditAsync();
            page.Heading("Debts", _kit.Go("Borrow", "See loans and cards", "borrow"));
            for (int i = 0; i < life.Debts.Count; i++)
            {
                DebtView debt = life.Debts[i];
                var card = page.Add("debt " + i, new CardItem
                {
                    Kind = CardKind.Step, Title = debt.Name + ": " + Words.Money(debt.Balance), Detail = Words.Percent(debt.Rate, "0.0#") + " interest, " + Words.Money(debt.MonthlyPayment) + " a month",
                });
                Money some = Money.FromUnits(500);
                if (debt.Balance > some) card.Actions.Add(_kit.Act("Pay $500 extra", "Pay $500 extra on " + debt.Name, new PayDebt(debt.Number, some)));
                if (credit.Accounts.Exists(account => account.Number == debt.Number && account.IsCard)) card.Actions.Add(_kit.Go("Card", "Open " + debt.Name, "card:" + debt.Number));
                card.Actions.Add(_kit.Act("Pay it off", "Pay off " + debt.Name, new PayDebt(debt.Number, debt.Balance)));
            }
            if (life.Debts.Count == 0) page.Text("no-debts", "You owe nothing.");
            page.Add("credit", new RowItem { Icon = "score", Title = "Credit report", Detail = "Your score is " + credit.Score + ", " + Words.BandName(credit.Band).ToLowerInvariant(), Tap = _kit.Go("Open", "Open your credit report", "credit") });
        }

        // ---- Taxes ------------------------------------------------------------------------------------------

        public async Task AddTaxesAsync(Page page)
        {
            page.Title = "Taxes";
            TaxView tax = await _kit.Game.GetTaxSummaryAsync();
            LifeView life = await _kit.Game.GetLifeAsync();
            page.Heading("To pay");
            for (int i = 0; i < tax.Bills.Count; i++)
            {
                TaxBillView bill = tax.Bills[i];
                page.Add("bill " + i, new RowItem
                {
                    Title = bill.Quarterly ? "Quarterly payment" : "Tax for " + bill.Year, Value = Words.Money(bill.Owed), Note = bill.Late ? "Late" : "", NoteTone = Tone.Warning,
                    Detail = (bill.Late ? "It was due " : "Due ") + bill.Due.Words + (bill.LateCharges > Money.Zero ? ", with " + Words.Money(bill.LateCharges) + " of late fees and interest" : ""),
                });
            }
            if (tax.Bills.Count > 0) page.Actions("pay", _kit.Act("Pay now", "Pay all tax now", new PayTaxes(), ButtonStyle.Main));
            else page.Text("nothing", "Nothing to pay now. The next deadline is " + tax.NextDeadline.Words + ".");
            if (tax.RefundComing > Money.Zero) page.Row("refund", "Refund coming", "", Words.Money(tax.RefundComing));

            page.Heading(tax.Year + " so far");
            page.Add("year", new FiguresItem().Add("Income", Words.Money(tax.Income)).Add("Withheld from pay", Words.Money(tax.Withheld), _kit.Term("withheld"))
                .Add("Building up", Words.Money(tax.BuildingUp), _kit.Term("estimated_tax")).Add("Set aside", Words.Money(tax.SetAside)).Add("Sales tax paid", Words.Money(tax.SalesTax))
                .Add("Retirement room", Words.Money(tax.RetirementRoom), _kit.Term("retirement")));

            if (tax.Gifts > Money.Zero || tax.GiftsWaiting > Money.Zero)
                page.Add("gifts", new FiguresItem().Add("Given to good causes", Words.Money(tax.Gifts), _kit.Term("gift_deduction")).Add("From earlier years", Words.Money(tax.GiftsWaiting), _kit.Term("gift_deduction")));

            page.Heading("Let it run by itself");
            page.Add("saving", new ToggleItem
            {
                Title = "Set tax money aside", On = tax.SettingAside, Detail = tax.SettingAside ? "Money is set aside each week and bills are paid on time." : "Nothing is set aside automatically.",
                Tap = _kit.Act("Set tax money aside", tax.SettingAside ? "Stop setting money aside for tax" : "Set money aside for tax", new SetTaxSaving(!tax.SettingAside)),
            });
            page.Add("accountant", new ToggleItem
            {
                Title = "Accountant", On = life.Accountant, Detail = "Pays tax on time and finds every cost you can deduct, for a monthly fee.",
                Tap = _kit.Act("Accountant", life.Accountant ? "Let your accountant go" : "Hire an accountant", new SetAccountant(!life.Accountant)),
            });

            if (tax.Reports.Count > 0) page.Heading("Past years");
            foreach (TaxReport report in tax.Reports)
                page.Row("report " + report.Year, report.Year.ToString(System.Globalization.CultureInfo.InvariantCulture), "Income " + Words.Money(report.Income) + "\nFederal " + Words.Money(report.Federal) + ", local " + Words.Money(report.Local) + ", payroll " + Words.Money(report.Payroll)
                    + ", sales tax " + Words.Money(report.SalesTax), Words.Money(report.Total));
            page.Text("tax-note", "Simplified for the game. Not tax advice.");
        }
    }
}
