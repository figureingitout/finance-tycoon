using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>What the run is for, how it ended, the richest people in the world, achievements and the best runs on this phone.</summary>
    internal sealed class GoalScreens
    {
        private const int BestShown = 10;

        private readonly ScreenKit _kit;
        private GameMode _mode = GameMode.WealthTarget;
        private RecordKind _record;
        private bool _onlyMissing;

        /// <summary>Best runs: those in which people grow old, or the others.</summary>
        private bool _aging = true;

        public GoalScreens(ScreenKit kit) { _kit = kit; }

        public async Task ResetAsync()
        {
            _onlyMissing = false;
            _record = RecordKind.Result;
            if (_kit.Session.Game == null) return;
            GoalView goal = await _kit.Game.GetGoalAsync();
            _mode = goal.Mode;
            _aging = goal.Aging;
        }

        // ---- The goal ---------------------------------------------------------------------------------------

        /// <summary>One line for other screens, with a bar that fills.</summary>
        public static RowItem? Row(ScreenKit kit, GoalView goal)
        {
            if (goal.Mode == GameMode.Sandbox) return null;
            PageButton tap = kit.Go("Open", "Open your goal", "goal");
            if (goal.IsDone) return new RowItem { Icon = "medal", Title = Ended(goal), Note = goal.Challenge == null ? "" : ChallengeScreens.MedalName(goal.Challenge.Medal), NoteTone = Tone.Accent, Detail = goal.DoneOn.Words + ", with " + Words.Money(goal.DoneWorth), Tap = tap };
            bool years = goal.Mode == GameMode.TimeBased;
            return new RowItem
            {
                Icon = "goal", Title = TitleOf(goal), Meter = (double)goal.Progress.ToDecimal(), Tap = tap,
                Detail = goal.Challenge != null ? ChallengeScreens.Where(goal.Challenge) : years ? "Get as rich as you can by then" : goal.HeldDays > 0 ? "Held for " + goal.HeldDays + " of " + goal.HoldDays + " days" : "", Value = Whole(goal.Progress),
            };
        }

        /// <summary>The goal in a few words and how far along it is, or null if there is none or it is over.</summary>
        public static (string Title, Fix Part)? Short(GoalView goal) => goal.Mode == GameMode.Sandbox || goal.IsDone ? ((string, Fix)?)null : (TitleOf(goal), goal.Progress);

        private static string TitleOf(GoalView goal) => goal.Challenge != null ? goal.Challenge.Name : goal.Mode == GameMode.TimeBased ? "Until " + goal.Ends.Words : "Goal: " + TargetName(goal);

        private static string Ended(GoalView goal) => goal.Challenge != null ? ChallengeScreens.Ended(goal.Challenge) : goal.EndedEarly ? "Your family's story" : goal.Mode == GameMode.TimeBased ? "Your time is up" : "You reached your goal";

        private static string TargetName(GoalView goal) => goal.Target > Money.Zero ? goal.Target.Said : "richest in the world";

        /// <summary>Never says 100% before it is.</summary>
        private static string Whole(Fix progress) => Words.Whole(progress * Fix.FromInt(100)) + "%";

        public async Task AddGoalAsync(Page page)
        {
            GoalView goal = await _kit.Game.GetGoalAsync();
            page.Title = goal.Mode == GameMode.Sandbox ? "Your run" : goal.Challenge != null ? "Your challenge" : "Your goal";
            if (goal.IsDone)
            {
                page.Add("result", new CardItem { Kind = CardKind.Step, Title = Ended(goal) + (goal.Challenge is ChallengeView won && won.Medal != Medal.None ? ": " + ChallengeScreens.MedalName(won.Medal).ToLowerInvariant() : ""), Detail = "On " + goal.DoneOn.Words + " you had " + Words.Money(goal.DoneWorth) + PlaceWords(goal.DonePlace) + (goal.IsOver ? ". This run is over." : ". That result stays, whatever happens now.") })
                    .Actions.Add(_kit.Sheet("See the result", "See how the run ended", "result"));
            }
            else if (goal.Challenge != null) ChallengeScreens.AddProgress(page, _kit, goal);
            else if (goal.Mode == GameMode.TimeBased)
            {
                page.Add("goal", new CardItem { Kind = CardKind.Step, Title = "Get as rich as you can by " + goal.Ends.Words, Detail = Words.Count(goal.Ends.DayNumber - (await _kit.Game.GetClockAsync()).Date.DayNumber, "day") + " left of " + Words.Count(goal.Years, "year") + ". If you go bankrupt, you play on with what is left.", Meter = (double)goal.Progress.ToDecimal() });
            }
            else if (goal.Mode == GameMode.WealthTarget)
            {
                string hold = goal.HoldDays == 0 ? "Reaching it is enough." : goal.HeldDays > 0 ? "Held for " + goal.HeldDays + " of " + goal.HoldDays + " days." : "Then hold it for " + goal.HoldDays + " days in a row.";
                page.Add("goal", new CardItem { Kind = CardKind.Step, Title = goal.Target > Money.Zero ? "Reach a net worth of " + goal.Target.Said : "Become the richest person in the world", Detail = Whole(goal.Progress) + (goal.Target > Money.Zero ? " of the way there. " : " of what the richest has now, " + Words.Money(goal.RichestWorth) + ". ") + hold, Meter = (double)goal.Progress.ToDecimal() });
            }
            else page.Text("goal", (goal.Aging ? "This is a sandbox run. It has no goal, and goes on as long as your family does." : "This is a sandbox run. It has no goal and never ends.") + (goal.Difficulty == Difficulty.Normal ? "" : " Everyday life is set to " + goal.Difficulty.ToString().ToLowerInvariant() + "."));

            page.Heading("Your title");
            page.Add("title", new RowItem
            {
                Icon = "medal", Title = goal.Title, Detail = goal.NextTitle.Length == 0 ? "The highest there is" : goal.NextTitle + " from " + goal.NextTitleAt.Said, Value = Words.Money(goal.Worth),
                Meter = goal.NextTitle.Length == 0 || goal.Worth <= Money.Zero ? -1 : (double)Fix.Ratio(goal.Worth.Cents, goal.NextTitleAt.Cents).ToDecimal(),
            });
            if (goal.Place > 0) page.Add("place", new RowItem { Icon = "economy", Title = "Number " + Words.Number(goal.Place) + " in the world", Detail = "See who is ahead", Tap = _kit.Go("Open", "Open the rich list", "richlist") });

            page.Heading("Best in this run");
            page.Add("best", Bests(goal.BestWorth, goal.BestYear, goal.BestProfit, goal.BestProperty, goal.BestBank));
            page.Add("achievements", new RowItem { Icon = "medal", Title = "Achievements", Detail = goal.Earned + " of " + goal.AllAchievements, Tap = _kit.Go("Open", "Open achievements", "achievements") });
            page.Add("records", new RowItem { Icon = "list", Title = "Best runs", Detail = "Your records on this iPhone", Tap = _kit.Go("Open", "Open your best runs", "records") });
            if (goal.OwnerActed) page.Text("owner-acted", "The owner's menu was used in this run, so it is left out of the best runs.");
        }

        private static string PlaceWords(long place) => place <= 0 ? "" : place == 1 ? " and were the richest person in the world" : " and were number " + Words.Number(place) + " in the world";

        private FiguresItem Bests(Money worth, Fix year, Money profit, Money property, Fix bank)
        {
            var figures = new FiguresItem().Add("Highest net worth", Words.Money(worth), _kit.Term("net_worth"));
            if (year > Fix.Zero) figures.Add("Best investing year", Words.Percent(year), _kit.Term("best_year"));
            if (profit > Money.Zero) figures.Add("Best business year", Words.Money(profit), _kit.Term("best_profit"));
            if (property > Money.Zero) figures.Add("Most property", Words.Money(property), _kit.Term("best_property"));
            if (bank > Fix.Zero) figures.Add("Healthiest bank", Words.Percent(bank), _kit.Term("best_bank"));
            return figures;
        }

        // ---- The end ----------------------------------------------------------------------------------------

        /// <summary>Shown once when the time is up or the goal is reached. Time waits meanwhile.</summary>
        public async Task AddResultAsync(Page page)
        {
            GoalView goal = await _kit.Game.GetGoalAsync();
            page.Title = Ended(goal);
            if (!goal.IsDone)
            {
                page.Text("none", "This run is not over yet.");
                return;
            }
            ChallengeView? challenge = goal.Challenge;
            bool lost = challenge != null && challenge.Medal == Medal.None;
            string group = goal.Mode == GameMode.TimeBased ? Words.Count(goal.Years, "year") : TargetName(goal);
            page.Subtitle = goal.DoneOn.Words;
            WorthView worth = await _kit.Game.GetWorthAsync();
            List<WorthPoint> line = worth.Months.FindAll(point => point.Date <= goal.DoneOn);
            page.Add("worth", new HeroItem
            {
                Label = goal.EndedEarly || lost ? "After " + Lasted(goal.DoneOn.DayNumber - goal.Started.DayNumber) : goal.Mode == GameMode.TimeBased ? "After " + group : "Reached in " + Lasted(goal.DoneOn.DayNumber - goal.Started.DayNumber), Value = Words.Money(goal.DoneWorth), Note = Honors.TitleOf(goal.DoneWorth) + (goal.DonePlace > 0 ? ", number " + Words.Number(goal.DonePlace) + " in the world" : ""),
                Line = line.Count > 2 ? ChartScreens.Worth(line, null) : null, LineWords = "Line of your net worth over the whole run",
            });
            if (challenge != null)
                page.Add("medal", new CardItem { Kind = CardKind.Step, Title = lost ? challenge.Name : challenge.Name + ": " + ChallengeScreens.MedalName(challenge.Medal).ToLowerInvariant(), Detail = lost ? ChallengeScreens.Why(challenge.Loss) : "Won in " + Lasted(challenge.Days) + "." });
            if (goal.OwnerActed) page.Text("owner-acted", "The owner's menu was used in this run, so it is left out of the best runs.");
            else
            {
                RecordBook book = _kit.Session.Records();
                string wanted = book.Groups(goal.Mode, goal.Aging).Find(name => book.PlaceOf(_kit.Session.RunId, goal.Mode, name, goal.Aging) > 0) ?? "";
                int place = wanted.Length == 0 ? 0 : book.PlaceOf(_kit.Session.RunId, goal.Mode, wanted, goal.Aging), runs = wanted.Length == 0 ? 0 : book.Best(goal.Mode, RecordKind.Result, wanted, int.MaxValue, goal.Aging).Count;
                if (runs > 1) page.Text("rank", place == 1 ? "This is your best run of this kind so far." : "This is number " + place + " of your " + runs + " runs of this kind.", Tone.Normal);
            }
            page.Heading("Best in this run");
            page.Add("best", Bests(goal.BestWorth, goal.BestYear, goal.BestProfit, goal.BestProperty, goal.BestBank));
            page.Row("achievements", "Achievements", goal.Earned + " of " + goal.AllAchievements);
            if (goal.EndedEarly && goal.Mode == GameMode.WealthTarget) page.Text("missed", "The goal was not reached, so this run is not among the best ones.");
            if (lost) page.Text("missed", "It is not among the best runs. You can try again in a new run.");
            if (challenge != null && challenge.NotAllowed.Length > 0 && !goal.IsOver) page.Text("open", "Everything in the game is open now.");
            page.Text("on", goal.IsOver ? "This run is over. You can still look around." : "You can keep playing. This result stays as it is.");
            page.Footer.Add(new PageButton("Best runs", "See your best runs", async () => { await LeaveAsync(); _kit.Nav.Go("records"); return ""; }));
            page.Footer.Add(new PageButton(goal.IsOver ? "Look around" : "Keep playing", goal.IsOver ? "Close the result and look around" : "Close the result and keep playing", LeaveAsync, ButtonStyle.Main));
        }

        public async Task<string> LeaveAsync()
        {
            GoalView goal = await _kit.Game.GetGoalAsync();
            if (goal.IsDone && !goal.ResultSeen) await _kit.Game.SeeResultAsync();
            if (_kit.Nav.Sheet == "result") _kit.Nav.CloseSheet();
            return "";
        }

        /// <summary>Such as "3 years and 40 days".</summary>
        private static string Lasted(long days)
        {
            long years = days * 100 / 36_525, rest = days - years * 36_525 / 100;
            return (years == 0 ? "" : Words.Count(years, "year") + (rest == 0 ? "" : " and ")) + (rest > 0 || years == 0 ? Words.Count(rest, "day") : "");
        }

        // ---- The rich list ----------------------------------------------------------------------------------

        public async Task AddRichListAsync(Page page)
        {
            page.Title = "Rich list";
            RichListView list = await _kit.Game.GetRichListAsync();
            if (list.Rows.Count == 0)
            {
                page.Text("none", "This world has no rich list.");
                return;
            }
            bool listed = list.MyPlace <= list.Rows.Count;
            page.Add("mine", new HeroItem
            {
                Label = "Your place in the world", Value = (listed ? "" : "About ") + Words.Number(listed ? list.MyPlace : Rounded(list.MyPlace)), Note = "With " + Words.Money(list.Mine),
            });
            page.Text("next", list.Ahead == null ? "Nobody has more than you." : listed ? list.Ahead.Name + " is just ahead, with " + Words.Money(list.Ahead.Worth - list.Mine) + " more than you."
                : "The list starts at " + Words.Money(list.Entry) + ". You need " + Words.Money(list.Entry - list.Mine) + " more to get on it.");
            page.Heading("The " + list.Rows.Count + " richest people");
            foreach (RichRow row in list.Rows) AddPerson(page, row, "person " + (row.Number == 0 ? "me" : row.Number.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            page.Text("note", "Worked out every day from share prices. All people and companies are fictional.");
        }

        /// <summary>Two figures are enough for an estimate.</summary>
        private static long Rounded(long place)
        {
            long step = 1;
            while (place / step >= 100) step *= 10;
            return place / step * step;
        }

        private void AddPerson(Page page, RichRow row, string key)
        {
            bool me = row.Number == 0;
            page.Add(key, new RowItem
            {
                Title = row.Place + ". " + (me ? "You" : row.Name), Detail = me ? row.Name : row.Source, Value = Words.Money(row.Worth), Chosen = me,
                Note = me || row.Change == Money.Zero ? "" : Words.Money(Words.Size(row.Change)) + " this month", NoteTone = Words.ToneOf(row.Change),
                Tap = me ? _kit.Go("Open", "Open your net worth", "worth") : _kit.Go("Open", "Open " + row.Name, "rich:" + row.Number),
            });
        }

        public async Task AddRichPersonAsync(Page page, string about)
        {
            RichPersonView? person = int.TryParse(about, out int number) ? await _kit.Game.GetRichPersonAsync(number) : null;
            if (person == null)
            {
                page.Title = "Rich list";
                page.Text("gone", "This person is no longer on the list.");
                page.Actions("list", _kit.Go("Rich list", "Open the rich list", "richlist"));
                return;
            }
            RichRow row = person.Row;
            page.Title = row.Name;
            page.Subtitle = "Number " + row.Place + " in the world, " + row.Age + " years old";
            page.Add("worth", new HeroItem
            {
                Label = "Net worth", Value = Words.Money(row.Worth), Change = row.Change == Money.Zero ? "No change this month" : Words.Money(Words.Size(row.Change)) + " this month", ChangeTone = Words.ToneOf(row.Change), Note = "Fortune from " + row.Source,
            });
            page.Heading("What it is made of");
            foreach (RichStakeView stake in person.Stakes)
                page.Add("stake " + stake.CompanyId, new RowItem { Icon = "companies", Title = stake.Company, Detail = Words.Percent(stake.Part) + " of the shares", Value = Words.Money(stake.Worth), Tap = _kit.Go("Open", "Open " + stake.Company, "company:" + stake.CompanyId) });
            page.Add("other", new RowItem { Icon = "savings", Title = "Private wealth", Detail = "Other businesses, property and cash", Value = Words.Money(person.Other) });
            if (person.Stakes.Count > 0) page.Text("stakes-note", "These shares count among those that everyone else holds. Families sell a little of them every month.");
            if (person.Family.Count == 0) return;
            page.Heading("Family on the list");
            foreach (RichRow other in person.Family) AddPerson(page, other, "family " + other.Number);
        }

        // ---- Achievements -----------------------------------------------------------------------------------

        public async Task AddAchievementsAsync(Page page)
        {
            page.Title = "Achievements";
            IReadOnlyList<AchievementView> all = await _kit.Game.GetAchievementsAsync();
            int earned = 0;
            foreach (AchievementView item in all) if (item.IsEarned) earned++;
            page.Add("count", new CardItem { Kind = CardKind.Step, Title = earned + " of " + all.Count + " in this run", Detail = "They are only for fun. None of them unlocks anything.", Meter = (double)earned / all.Count });
            page.Add("missing", new ToggleItem { Title = "Hide what I have", On = _onlyMissing, Tap = PageButton.Do("Hide what I have", _onlyMissing ? "Show all achievements" : "Show only what is missing", () => { _onlyMissing = !_onlyMissing; return ""; }) });
            string group = "";
            foreach (AchievementView item in all)
            {
                if (_onlyMissing && item.IsEarned) continue;
                if (item.Group != group) page.Heading(group = item.Group);
                page.Add("one " + item.Id, new RowItem { Icon = item.IsEarned ? "check" : "medal", Title = item.Title, Detail = item.Text, Note = item.IsEarned ? item.On.Words : "", NoteTone = Tone.Accent });
            }
            if (group.Length == 0) page.Text("all", "You have every one of them.");
        }

        // ---- Best runs --------------------------------------------------------------------------------------

        /// <summary>Works without an open run too.</summary>
        public void AddRecords(Page page)
        {
            page.Title = "Best runs";
            RecordBook book = _kit.Session.Records();
            var modes = page.Add("mode", new ChipsItem());
            foreach ((GameMode mode, string label) in new[] { (GameMode.WealthTarget, "Money goal"), (GameMode.TimeBased, "Years"), (GameMode.Challenge, "Challenges"), (GameMode.Sandbox, "Sandbox") })
            {
                GameMode choice = mode;
                Pick(modes, label, "Runs with: " + label, _mode == mode, () => _mode = choice);
            }
            var ages = page.Add("aging", new ChipsItem());
            Pick(ages, "Growing old", "Runs in which people grow old", _aging, () => _aging = true);
            Pick(ages, "Without growing old", "Runs in which nobody grows old", !_aging, () => _aging = false);
            var kinds = page.Add("kind", new ChipsItem());
            foreach (RecordKind kind in Enum.GetValues(typeof(RecordKind)))
            {
                RecordKind choice = kind;
                Pick(kinds, KindName(kind), "Compare " + KindName(kind).ToLowerInvariant(), _record == kind, () => _record = choice);
            }
            page.Text("about", About());

            var groups = _record != RecordKind.Result ? new List<string> { "" } : book.Groups(_mode, _aging);
            bool any = false;
            foreach (string group in groups)
            {
                List<RunResult> best = book.Best(_mode, _record, group, BestShown, _aging);
                if (best.Count == 0) continue;
                any = true;
                if (group.Length > 0) page.Heading(group);
                for (int i = 0; i < best.Count; i++) AddRun(page, group + " " + i, i + 1, best[i]);
            }
            if (!any) page.Text("none", _record == RecordKind.Result && _mode != GameMode.Sandbox ? _mode == GameMode.Challenge ? "No challenge won yet." : "No finished run yet. A run comes here when it reaches its goal or its time is up." : "Nothing here yet.");
            page.Heading("Achievements in these runs");
            page.Add("earned", new CardItem { Kind = CardKind.Step, Title = book.Earned(_mode).Count + " of " + Honors.All.Count, Detail = "All runs of this kind on this iPhone together", Meter = (double)book.Earned(_mode).Count / Honors.All.Count });
            page.Text("note", "Kept on this iPhone, also after you delete a run.");
        }

        private string About()
        {
            switch (_record)
            {
                case RecordKind.BestYear: return "What a brokerage account earned in one calendar year, against its average value that year.";
                case RecordKind.Profit: return "The most that the businesses and companies you ran earned in a year, together.";
                case RecordKind.Property: return "The most that land and buildings were worth at once, before mortgages.";
                case RecordKind.Bank: return "The highest share of its own capital in a bank that you owned for a year and that lent at least half of its deposits.";
                default: return _mode == GameMode.Challenge ? "Fewest days to win. Only challenges that were won count." : _mode == GameMode.WealthTarget ? "Fewest days to the goal." : _mode == GameMode.TimeBased ? "Net worth when the time was up." : "Highest net worth. Runs that began with extra cash say so.";
            }
        }

        private static string KindName(RecordKind kind) => kind == RecordKind.BestYear ? "Investing" : kind == RecordKind.Profit ? "Business" : kind == RecordKind.Property ? "Property" : kind == RecordKind.Bank ? "Bank" : "Result";

        private void AddRun(Page page, string key, int place, RunResult run)
        {
            string value = _record == RecordKind.BestYear ? Words.Percent(run.BestYear) : _record == RecordKind.Bank ? Words.Percent(run.BestBank) : _record == RecordKind.Profit ? Words.Money(run.BestProfit) : _record == RecordKind.Property ? Words.Money(run.BestProperty)
                : run.Mode == GameMode.Sandbox ? Words.Money(run.BestWorth) : run.Mode == GameMode.TimeBased ? Words.Money(run.DoneWorth) : Lasted(run.DaysToGoal);
            string detail = _record != RecordKind.Result ? run.Group : run.Mode == GameMode.TimeBased ? run.DonePlace > 0 ? "Number " + Words.Number(run.DonePlace) + " in the world" : "" : run.Mode == GameMode.WealthTarget ? "With " + Words.Money(run.DoneWorth) : "";
            if (run.Mode == GameMode.Sandbox)
            {
                detail = "Until " + run.Today.Words + (run.StartingCash >= Money.Zero ? ", began with " + Words.Money(run.StartingCash) : "") + (run.Difficulty == Difficulty.Normal ? "" : ", " + run.Difficulty.ToString().ToLowerInvariant()) + (run.Surprises ? "" : ", no surprises") + (run.WorldEvents ? "" : ", no world events");
            }
            if (run.Mode == GameMode.Challenge && _record == RecordKind.Result) detail = ChallengeScreens.MedalName(run.Medal) + ", with " + Words.Money(run.DoneWorth);
            if (run.Generation > 1) detail += (detail.Length == 0 ? "Generation " : ", generation ") + run.Generation;
            if (run.EndedEarly) detail += (detail.Length == 0 ? "" : ", ") + "ended " + run.DoneOn.Words;
            bool now = run.RunId == _kit.Session.RunId;
            page.Add("run " + key, new RowItem { Title = place + ". " + run.Player, Detail = detail, Value = value, Note = now ? "This run" : "", NoteTone = Tone.Accent, Chosen = now });
        }

        private static void Pick(ChipsItem chips, string label, string spoken, bool selected, Action pick)
        {
            PageButton button = PageButton.Do(label, spoken, () => { pick(); return ""; });
            button.Selected = selected;
            chips.Choices.Add(button);
        }
    }
}
