using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Tax;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    public enum PageTab
    {
        Life = 0,
        Work = 1,
        Study = 2,
        Living = 3,
        Taxes = 4,
        Economy = 5,
        News = 6,
        More = 7,
        Market = 8,
        Portfolio = 9,
    }

    /// <summary>
    /// The plain test screens for everyday life. The finished look comes in a later milestone; these exist so
    /// that every action can be tried on a phone.
    /// </summary>
    public sealed class GamePages
    {
        private const int NewsKept = 40;

        private readonly GameSession _session;
        private readonly Func<ulong> _newSeed;
        private readonly List<string> _news = new List<string>();
        private readonly List<string> _companyNews = new List<string>();
        private readonly MarketPages _market = new MarketPages();
        private string _name = "";
        private int _deleting;

        /// <param name="newSeed">Gives a different number for each new run.</param>
        public GamePages(GameSession session, Func<ulong> newSeed)
        {
            _session = session;
            _newSeed = newSeed;
        }

        public void AddNews(string headline, GameEventKind kind)
        {
            // Sixty companies would crowd out everything else, so they get a list of their own.
            List<string> list = kind == GameEventKind.CompanyNews ? _companyNews : _news;
            list.Insert(0, headline);
            if (list.Count > NewsKept) list.RemoveAt(NewsKept);
        }

        /// <summary>Call when another run opens.</summary>
        public void Reset()
        {
            _news.Clear();
            _companyNews.Clear();
            _market.Reset();
        }

        /// <summary>The page for a tab. The economy tab is a chart, so its page is empty. Without an open run it is always the start page.</summary>
        public async Task<Page> BuildAsync(PageTab tab)
        {
            var page = new Page();
            LocalGameService? game = _session.Game;
            if (game == null)
            {
                AddStart(page);
                return page;
            }
            if (_session.SaveProblem.Length > 0) page.Text("save-problem", _session.SaveProblem, "Free up space on this device. The game keeps trying.");
            if (_session.Away != null) AddAway(page, _session.Away);
            if (_session.OpenRun == OpenRunState.NewerInCloud)
                page.Text("newer", "This run is further along on another device", "Playing on here starts a second version of it.")
                    .Buttons.Add(Button("Use the newer one", "Switch to the newer copy from iCloud", _session.OpenNewer));
            else if (_session.OpenRun == OpenRunState.Diverged)
                page.Text("diverged", "This run was also played on another device", "Go to More, then All runs, to choose which to keep.");
            switch (tab)
            {
                case PageTab.Life: await AddLifeAsync(page, game); break;
                case PageTab.Work: await AddWorkAsync(page, game); break;
                case PageTab.Study: await AddStudyAsync(page, game); break;
                case PageTab.Living: await AddLivingAsync(page, game); break;
                case PageTab.Taxes: await AddTaxesAsync(page, game); break;
                case PageTab.Market: await _market.AddMarketAsync(page, game); break;
                case PageTab.Portfolio: await _market.AddPortfolioAsync(page, game); break;
                case PageTab.News: AddNewsPage(page); break;
                case PageTab.More: await AddMoreAsync(page, game); break;
            }
            return page;
        }

        // ---- Starting ---------------------------------------------------------------------------------------

        private void AddStart(Page page)
        {
            IReadOnlyList<SlotInfo> slots = _session.Slots();
            foreach (CloudConflict conflict in _session.Conflicts) AddConflict(page, conflict);
            page.Heading("Your runs");
            bool any = false;
            foreach (SlotInfo slot in slots)
            {
                if (slot.State == SlotState.Empty) continue;
                any = true;
                int number = slot.Slot;
                if (slot.Header == null)
                {
                    PageItem damaged = page.Text("slot " + number, "Slot " + number + " is damaged", "Neither the save nor its backup can be opened.");
                    AddDelete(damaged, number, "slot " + number);
                    continue;
                }
                SaveHeader header = slot.Header;
                PageItem item = page.Text("slot " + number, header.PlayerName + ", " + header.GameDate,
                    ModeName(header.Mode) + ", " + header.EraName + ", net worth " + header.NetWorth + "\n" + PlayTime(header.PlayMilliseconds) + ", seed " + header.Seed
                    + (slot.State == SlotState.BackupOnly ? "\nThe newest save is damaged. The one before it is fine." : ""));
                item.Buttons.Add(Button("Open", "Open " + header.PlayerName + "'s run", () => _session.Open(number)));
                AddDelete(item, number, header.PlayerName + "'s run");
            }
            if (!any) page.Text("no-runs", "No saved runs yet.");

            if (_session.HasCloud)
                page.Text("cloud", "iCloud sync: " + (_session.CloudProblem.Length > 0 ? "problem" : _session.CloudReady ? "on" : "waiting"),
                    _session.CloudProblem.Length > 0 ? _session.CloudProblem : _session.CloudReady ? "Runs stay the same on all your devices."
                        : "It needs iCloud Drive to be on in Settings, and can take a minute to connect. Runs are always saved on this device.");

            page.Heading("New run");
            page.Text("name", "Your name", _name).Typed = text => _name = text;
            foreach (StartInfo start in _session.Pack.Settings.Life.Starts)
            {
                page.Text("start " + start.Id, start.Name, start.About).Buttons.Add(Button("Start", "Start a new run: " + start.Name, () =>
                {
                    string name = _name.Trim();
                    return _session.Start(_newSeed(), new RunRules { Start = start.Id, PlayerName = name.Length == 0 ? "Player" : name });
                }));
            }

            page.Heading("Add a copy");
            IReadOnlyList<string> copies = _session.Copies();
            foreach (string copy in copies)
                page.Text("copy " + copy, copy).Buttons.Add(Button("Add", "Add the run in " + copy, () => _session.Import(copy)));
            if (copies.Count == 0) page.Text("no-copies", "No copies found.", "In the Files app, put a " + GameSession.FileEnding + " file in this game's folder under On My iPhone.");
        }

        /// <summary>Two versions of one run, side by side. Neither is touched until the player chooses.</summary>
        private void AddConflict(Page page, CloudConflict conflict)
        {
            string key = "conflict " + conflict.Slot + " ";
            page.Heading(conflict.Here.PlayerName + "'s run was played on two devices");
            page.Text(key + "here", "On this device", Describe(conflict.Here)).Buttons.Add(Button("Keep this one", "Keep the copy on this device",
                () => _session.Resolve(conflict, CloudChoice.KeepHere)));
            page.Text(key + "cloud", "In iCloud", Describe(conflict.Cloud)).Buttons.Add(Button("Keep this one", "Keep the copy in iCloud",
                () => _session.Resolve(conflict, CloudChoice.KeepCloud)));
            page.Text(key + "both", "Not sure?", "Keeping both makes two separate runs.").Buttons.Add(Button("Keep both", "Keep both copies",
                () => _session.Resolve(conflict, CloudChoice.KeepBoth)));
        }

        private static string Describe(SaveHeader header) => "Saved " + DateTimeOffset.FromUnixTimeMilliseconds(header.SavedAt).ToLocalTime()
            .ToString("MMM d, yyyy, h:mm tt", CultureInfo.InvariantCulture) + "\nGame date " + header.GameDate + ", net worth " + header.NetWorth + "\n" + PlayTime(header.PlayMilliseconds);

        private void AddDelete(PageItem item, int slot, string name)
        {
            if (_deleting != slot)
            {
                item.Buttons.Add(Button("Delete", "Delete " + name, () => { _deleting = slot; return "Tap Delete for good to confirm. This cannot be undone."; }));
                return;
            }
            item.Buttons.Add(Button("Keep", "Keep " + name, () => { _deleting = 0; return "Nothing was deleted."; }));
            item.Buttons.Add(Button("Delete for good", "Delete " + name + " for good", () => { _deleting = 0; return _session.Delete(slot); }));
        }

        private void AddAway(Page page, AwayReport away)
        {
            string change = away.NetWorthAfter - away.NetWorthBefore >= Money.Zero ? "up " + (away.NetWorthAfter - away.NetWorthBefore) : "down " + (away.NetWorthBefore - away.NetWorthAfter);
            page.Text("away", "While you were away: " + Count(away.Days, "day"), "Net worth " + change + "."
                    + (away.StoppedEarly ? " Time stopped because something needs you." : "") + (away.Events.Count == 0 ? "" : "\n" + string.Join("\n", away.Events)))
                .Buttons.Add(Button("OK", "Close the summary", () => { _session.Away = null; return ""; }));
        }

        // ---- Life -------------------------------------------------------------------------------------------

        private static async Task AddLifeAsync(Page page, IGameService game)
        {
            LifeView life = await game.GetLifeAsync();
            page.Heading(life.Name + ", " + life.Age);
            page.Text("worth", "Net worth " + life.NetWorth, "Cash " + life.Cash + "\nSpending about " + life.MonthlySpending + " a month");
            page.Text("job", life.JobTitle.Length == 0 ? "Out of work" : life.JobTitle, life.JobTitle.Length == 0 ? "Find a job on the Work tab." : life.YearlyPay + " a year before tax");
            page.Text("body", "Energy " + Whole(life.Energy) + ", reputation " + Whole(life.Reputation),
                "Finance " + Whole(life.Finance) + ", negotiation " + Whole(life.Negotiation) + ", management " + Whole(life.Management)
                + "\n" + life.PlannedHours + " of " + life.MostHours + " hours used this week");
            if (life.OverdueBills > Money.Zero) page.Text("overdue", "Unpaid bills " + life.OverdueBills, "They are paid as soon as you have cash.");

            page.Heading("Savings");
            if (life.HasBrokerage)
            {
                page.Text("brokerage", "Brokerage account " + life.Brokerage, "Buy shares on the Market tab.");
            }
            else
            {
                page.Text("brokerage", "First goal: a brokerage account", "It takes " + life.BrokerageMinimum + ". You have " + life.Cash + ".")
                    .Buttons.Add(Act(game, "Open account", "Open a brokerage account with " + life.BrokerageMinimum, new OpenBrokerage(life.BrokerageMinimum)));
            }
            PageItem retirement = page.Text("retirement", "Retirement " + life.Retirement, Percent(life.RetirementShare) + " of each paycheck");
            Fix step = Fix.Ratio(5, 100);
            retirement.Buttons.Add(Act(game, "-5%", "Save 5% less for retirement", new SetRetirementShare(life.RetirementShare - step)));
            retirement.Buttons.Add(Act(game, "+5%", "Save 5% more for retirement", new SetRetirementShare(life.RetirementShare + step)));
            if (life.Retirement > Money.Zero)
                retirement.Buttons.Add(Act(game, "Take out all", "Take out all retirement savings", new WithdrawRetirement(life.Retirement)));

            for (int i = 0; i < life.Debts.Count; i++)
            {
                DebtView debt = life.Debts[i];
                PageItem item = page.Text("debt " + i, debt.Name + " " + debt.Balance, Percent(debt.Rate) + " interest, " + debt.MonthlyPayment + " a month");
                item.Buttons.Add(Act(game, "Pay $500 extra", "Pay $500 extra on " + debt.Name, new PayDebt(i, Money.FromUnits(500))));
                item.Buttons.Add(Act(game, "Pay it off", "Pay off " + debt.Name, new PayDebt(i, debt.Balance)));
            }
        }

        private static async Task AddWorkAsync(Page page, IGameService game)
        {
            LifeView life = await game.GetLifeAsync();
            page.Heading("Side work");
            page.Text("hours", life.MostHours - life.PlannedHours + " free hours this week");
            foreach (SideWorkView work in await game.GetSideWorkAsync())
            {
                PageItem item = page.Text("side " + work.Id, work.Name, "About " + work.HourlyProfit + " an hour after costs"
                    + (work.Started || work.StartCost <= Money.Zero ? "" : ", " + work.StartCost + " to start") + (work.WeeklyHours > 0 ? "\n" + work.WeeklyHours + " hours every week" : ""));
                item.Buttons.Add(Act(game, "Work a shift", "Work a 4 hour shift of " + work.Name, new WorkShift(work.Id)));
                item.Buttons.Add(Act(game, "-4 h", "4 fewer weekly hours of " + work.Name, new PlanSideWork(work.Id, Math.Max(0, work.WeeklyHours - 4))));
                item.Buttons.Add(Act(game, "+4 h a week", "4 more weekly hours of " + work.Name, new PlanSideWork(work.Id, Math.Min(work.MostWeeklyHours, work.WeeklyHours + 4))));
            }

            page.Heading("Jobs");
            foreach (JobView job in await game.GetJobsAsync())
            {
                string state = job.Status == JobStatus.Applied ? "Applied. They answer by " + job.Day
                    : job.Status == JobStatus.Waiting ? "They chose someone else. Open again on " + job.Day
                    : Chance(job.Chance) + " chance" + (job.Improve.Length > 0 ? "\n" + job.Improve : "");
                PageItem item = page.Text("job " + job.Id, job.Title + (job.Status == JobStatus.Current ? " (your job)" : ""),
                    job.YearlyPay + " a year, " + job.WeeklyHours + " hours a week" + (job.Status == JobStatus.Current ? "" : "\n" + state));
                if (job.Status == JobStatus.Open) item.Buttons.Add(Act(game, "Apply", "Apply to be " + job.Title, new ApplyForJob(job.Id)));
                if (job.Status == JobStatus.Current) item.Buttons.Add(Act(game, "Quit", "Quit your job", new QuitJob()));
            }
        }

        private static async Task AddStudyAsync(Page page, IGameService game)
        {
            LifeView life = await game.GetLifeAsync();
            page.Heading("Study");
            if (life.Course.Length > 0)
            {
                PageItem now = page.Text("course-now", life.Course + ": " + Percent(life.CourseProgress) + " done", life.StudyHours + " hours a week");
                now.Buttons.Add(Act(game, "-5 h", "Study 5 fewer hours a week", new SetStudyHours(life.StudyHours - 5)));
                now.Buttons.Add(Act(game, "+5 h", "Study 5 more hours a week", new SetStudyHours(life.StudyHours + 5)));
                now.Buttons.Add(Act(game, "Drop", "Drop this course", new DropCourse()));
            }
            foreach (CourseView course in await game.GetCoursesAsync())
            {
                PageItem item = page.Text("course " + course.Id, course.Name + (course.Finished ? " (done)" : ""),
                    course.Finished ? "" : course.Cost + ", " + course.Hours + " hours. Gives " + course.Gives);
                if (!course.Finished && life.Course.Length == 0)
                    item.Buttons.Add(Act(game, "Start", "Start " + course.Name + " at 10 hours a week", new StartCourse(course.Id, 10)));
            }
        }

        private static async Task AddLivingAsync(Page page, IGameService game)
        {
            foreach (LivingView kind in await game.GetLivingAsync())
            {
                page.Heading(kind.Name);
                foreach (LivingOptionView option in kind.Options)
                {
                    PageItem item = page.Text("living " + kind.Id + " " + option.Id, option.Name + (option.Chosen ? " (yours)" : ""),
                        (option.MonthlyCost <= Money.Zero ? "Free" : option.MonthlyCost + " a month") + (option.MoveCost > Money.Zero ? ", " + option.MoveCost + " to switch" : "")
                        + ", " + option.WeeklyHours + " hours a week, comfort " + Whole(option.Comfort));
                    if (!option.Chosen) item.Buttons.Add(Act(game, "Choose", "Choose " + option.Name, new ChooseLiving(kind.Id, option.Id)));
                }
            }
        }

        private static async Task AddTaxesAsync(Page page, IGameService game)
        {
            TaxView tax = await game.GetTaxSummaryAsync();
            LifeView life = await game.GetLifeAsync();
            page.Heading("Taxes in " + tax.Year);
            page.Text("tax-year", "Income " + tax.Income, "Withheld from pay " + tax.Withheld + "\nBuilding up, not yet billed " + tax.BuildingUp + "\nSales tax paid " + tax.SalesTax);
            page.Text("tax-saving", "Set aside " + tax.SetAside, tax.SettingAside ? "Money is set aside each week and bills are paid on time." : "Nothing is set aside automatically.")
                .Buttons.Add(Act(game, tax.SettingAside ? "Turn off" : "Turn on", tax.SettingAside ? "Stop setting money aside for tax" : "Set money aside for tax", new SetTaxSaving(!tax.SettingAside)));
            page.Text("accountant", life.Accountant ? "You have an accountant" : "No accountant", "Pays tax on time and finds every cost you can deduct.")
                .Buttons.Add(Act(game, life.Accountant ? "Let go" : "Hire", life.Accountant ? "Let your accountant go" : "Hire an accountant", new SetAccountant(!life.Accountant)));
            if (tax.RefundComing > Money.Zero) page.Text("refund", "Refund coming " + tax.RefundComing);

            page.Heading("To pay");
            for (int i = 0; i < tax.Bills.Count; i++)
            {
                TaxBillView bill = tax.Bills[i];
                page.Text("bill " + i, (bill.Quarterly ? "Quarterly payment " : "Tax for " + bill.Year + " ") + bill.Owed, (bill.Late ? "Late. It was due " : "Due ") + bill.Due
                    + (bill.LateCharges > Money.Zero ? ", with " + bill.LateCharges + " of late fees and interest" : ""));
            }
            PageItem pay = page.Text("pay", tax.Bills.Count == 0 ? "Nothing to pay now." : Count(tax.Bills.Count, "bill"), "Next deadline " + tax.NextDeadline);
            if (tax.Bills.Count > 0) pay.Buttons.Add(Act(game, "Pay now", "Pay all tax now", new PayTaxes()));

            if (tax.Reports.Count > 0) page.Heading("Past years");
            foreach (TaxReport report in tax.Reports)
            {
                page.Text("report " + report.Year, report.Year + ": " + report.Total + " on " + report.Income, "Federal " + report.Federal + ", local " + report.Local
                    + ", payroll " + report.Payroll + ", sales tax " + report.SalesTax);
            }
            page.Text("tax-note", "", "Simplified for the game. Not tax advice.");
        }

        private void AddNewsPage(Page page)
        {
            page.Heading("News");
            if (_news.Count == 0) page.Text("no-news", "Nothing yet. Start the clock.");
            for (int i = 0; i < _news.Count; i++) page.Text("news " + i, "", _news[i]);
            if (_companyNews.Count == 0) return;
            page.Heading("Companies");
            for (int i = 0; i < _companyNews.Count; i++) page.Text("company-news " + i, "", _companyNews[i]);
        }

        private async Task AddMoreAsync(Page page, LocalGameService game)
        {
            RunView run = await game.GetRunAsync();
            page.Heading("This run");
            PageItem item = page.Text("run", run.Mode + ", " + run.EraName, run.Goal + ". " + PlayTime(run.PlayMilliseconds)
                + ".\nIt saves by itself every game week, after each action and when you leave the app.");
            item.Buttons.Add(Button("Save a copy", "Save a copy to the Files app", _session.SaveCopy));
            item.Buttons.Add(Button("All runs", "Save and go to the list of runs", () => { _session.Close(); return ""; }));
            page.Text("catch-up", "Time while you are away: " + (game.CatchUpAllowed ? "on" : "off"),
                game.CatchUpAllowed ? "Up to " + LocalGameService.LongestCatchUpDays + " game days pass while the app is closed. They stop if something needs you."
                    : "The game waits exactly where you left it.").Buttons.Add(Button(game.CatchUpAllowed ? "Turn off" : "Turn on",
                game.CatchUpAllowed ? "Stop time while away" : "Let time pass while away", () =>
                {
                    game.CatchUpAllowed = !game.CatchUpAllowed;
                    _session.Save();
                    return "";
                }));
        }

        // ---- Words ------------------------------------------------------------------------------------------

        private static PageButton Act(IGameService game, string label, string spoken, Command command) =>
            new PageButton(label, spoken, async () => (await game.SubmitAsync(command)).Message);

        private static PageButton Button(string label, string spoken, Func<string> run) => new PageButton(label, spoken, () => Task.FromResult(run()));

        private static string ModeName(GameMode mode) => mode == GameMode.TimeBased ? "Time-based" : mode == GameMode.WealthTarget ? "Wealth target" : "Sandbox";

        private static string PlayTime(long milliseconds)
        {
            long minutes = milliseconds / 60_000;
            return minutes < 60 ? minutes + " min played" : minutes / 60 + " h " + minutes % 60 + " min played";
        }

        private static string Count(int number, string thing) => number + " " + thing + (number == 1 ? "" : "s");
        private static string Whole(Fix value) => decimal.Truncate(value.ToDecimal()).ToString(CultureInfo.InvariantCulture);
        private static string Percent(Fix share) => (share.ToDecimal() * 100).ToString("0.#", CultureInfo.InvariantCulture) + "%";
        private static string Chance(Fix share) => share < Fix.Ratio(1, 100) ? "Under 1%" : decimal.Truncate(share.ToDecimal() * 100).ToString(CultureInfo.InvariantCulture) + "%";
    }
}
