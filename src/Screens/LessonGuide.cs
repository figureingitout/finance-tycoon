using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Service;

namespace Tycoon.Screens
{
    /// <summary>The strip that leads through a lesson, above the page it is about.</summary>
    public sealed class LessonBar
    {
        /// <summary>Such as "Buy your first share, 3 of 7".</summary>
        public string Title = "";
        public string Text = "";

        /// <summary>The block it is about, by its key, or one of <see cref="GuideBook.Marks"/>. Empty for none.</summary>
        public string Points = "";

        /// <summary>Different for every step, so that the block is brought into view once.</summary>
        public string Step = "";
        public List<PageButton> Buttons { get; } = new List<PageButton>();
        public PageButton Close = null!;
    }

    /// <summary>
    /// Leads the player through one lesson at a time, in their own run. It watches what they open and do, never does
    /// anything for them, and can be left at any moment. A lesson belongs to the phone, so it is not part of a save.
    /// </summary>
    internal sealed class LessonGuide
    {
        /// <summary>Screens that are always about one thing, so nobody can be sent there without knowing which.</summary>
        internal static readonly string[] AboutOneThing = { "company", "order", "change", "options", "option", "optionown", "wallet", "city", "town", "lot", "firm", "firmplan", "bank", "trade" };

        private readonly ScreenKit _kit;

        /// <summary>Where the player last saw each screen, and whether it was a sheet.</summary>
        private readonly Dictionary<string, (string Place, bool Sheet)> _seen = new Dictionary<string, (string, bool)>();
        private GuideLesson? _lesson;
        private int _step;
        private string _front = "";
        private long _before;

        public LessonGuide(ScreenKit kit) { _kit = kit; }

        /// <summary>Answers one of <see cref="GuideBook.Checks"/>.</summary>
        public Func<string, Task<bool>> Check { get; set; } = _ => Task.FromResult(false);

        /// <summary>True while the player reads what the lesson says, so time should not run away.</summary>
        public bool Explains { get; private set; }
        public bool IsOn => _lesson != null;
        private GuideLessonStep Step => _lesson!.Steps[_step];

        public void Reset()
        {
            _lesson = null;
            _seen.Clear();
            _front = "";
            Explains = false;
        }

        /// <param name="from">The page where it was offered. Steps that only lead there are left out.</param>
        /// <returns>Why it cannot start, or nothing.</returns>
        public async Task<string> StartAsync(string id, Page? from = null)
        {
            GuideLesson lesson = _kit.Guide.Lesson(id)!;
            if (lesson.Needs.Length > 0 && !await Check(lesson.Needs)) return lesson.NeedsText;
            Reset();
            _lesson = lesson;
            _kit.Settings.Count("help lesson " + id);
            int first = from == null ? 0 : Math.Max(0, lesson.Steps.FindIndex(step => step.At == from.Screen));
            for (int i = first - 1; i >= 0; i--) if (!lesson.Steps[i].Until.StartsWith("open:", StringComparison.Ordinal)) first = 0;
            if (first > 0)
            {
                _front = from!.Screen;
                _seen[_front] = (from.Subject, false);
            }
            Enter(first);
            _kit.Nav.CloseAllSheets();
            Follow();
            return "";
        }

        public PageButton StartButton(GuideLesson lesson, string label, ButtonStyle style = ButtonStyle.Main, Page? from = null) =>
            new PageButton(label, "Start the lesson: " + lesson.Title, () => StartAsync(lesson.Id, from), style);

        public static string Length(GuideLesson lesson) => "About " + Words.Count(lesson.Minutes, "minute");

        // ---- Offering one -----------------------------------------------------------------------------------

        /// <summary>Offers a lesson at the top of a page where it is useful. Then other hints wait.</summary>
        public async Task OfferAsync(Page page)
        {
            GuideLesson? offered = _lesson == null && _kit.Settings.Lessons ? await FindAsync(page) : null;
            if (offered == null && _lesson == null) return;
            RemoveHints(page);
            if (offered == null) return;
            var card = new CardItem { Key = "lesson " + offered.Id, Kind = CardKind.Lesson, Title = offered.Title, Detail = offered.Text + "\nLesson, about " + Words.Count(offered.Minutes, "minute") };
            card.Actions.Add(StartButton(offered, "Start", from: page));
            card.Actions.Add(PageButton.Do("Not now", "Do not take this lesson now", () => { _kit.Settings.PutOffLesson(offered.Id); return "You find it under Lessons, on the Help page."; }));
            card.Actions.Add(PageButton.Do("No lessons", "Stop offering lessons", () => { _kit.Settings.Lessons = false; return "Lessons are no longer offered. You find them all on the Help page."; }, ButtonStyle.Quiet));
            int at = 0;
            while (at < page.Items.Count && page.Items[at] is CardItem { Kind: CardKind.Alert }) at++;
            page.Items.Insert(at, card);
        }

        private static void RemoveHints(Page page) =>
            page.Items.RemoveAll(item => item is CardItem && (item.Key == "step" || item.Key.StartsWith("tip ", StringComparison.Ordinal)));

        private async Task<GuideLesson?> FindAsync(Page page)
        {
            foreach (GuideLesson lesson in _kit.Guide.Lessons)
            {
                if (_kit.Settings.IsLessonDone(lesson.Id) || _kit.Settings.IsLessonPutOff(lesson.Id)) continue;
                if (!lesson.Offer.Exists(where => where == page.Screen || (where.StartsWith(page.Screen + ":", StringComparison.Ordinal) && IsChosen(page, where.Substring(page.Screen.Length + 1))))) continue;
                if (!await ChallengeScreens.IsOpenAsync(_kit, lesson.Offer[0])) continue;
                if ((lesson.Needs.Length == 0 || await Check(lesson.Needs)) && await AllAsync(lesson.When, true) && await AllAsync(lesson.Unless, false)) return lesson;
            }
            return null;
        }

        private async Task<bool> AllAsync(List<string> checks, bool wanted)
        {
            foreach (string check in checks)
            {
                if (await Check(check) != wanted) return false;
            }
            return true;
        }

        private static bool IsChosen(Page page, string choice)
        {
            foreach (PageItem item in page.Items)
            {
                if (item is ChipsItem chips && chips.Choices.Exists(chip => chip.Selected && chip.Label == choice)) return true;
            }
            return false;
        }

        // ---- Leading through one ----------------------------------------------------------------------------

        /// <summary>Looks at what is on the screen, moves on if a step is finished, and says what comes now.</summary>
        /// <param name="ownSheet">False for a sheet the game opened by itself, such as a summary. A lesson waits behind it.</param>
        public async Task<LessonBar?> LeadAsync(AppFrame frame, bool ownSheet)
        {
            Explains = false;
            if (_lesson == null || (frame.Sheet != null && !ownSheet)) return null;
            Page front = frame.Sheet ?? frame.Page;
            RemoveHints(front);
            _front = front.Screen;
            _seen[front.Screen] = (front.Subject, frame.Sheet != null);
            while (await IsPastAsync(front)) Enter(_step + 1);

            bool here = Step.At.Length == 0 || Step.At == front.Screen;

            // Help or a question on top of the page is something else. The lesson comes back when it is closed.
            if (!here && frame.Sheet != null) return null;
            bool last = _step == _lesson.Steps.Count - 1;
            var bar = new LessonBar
            {
                Title = _lesson.Title + ", " + (_step + 1) + " of " + _lesson.Steps.Count, Step = _lesson.Id + " " + _step + " " + front.Subject,
                Text = here ? Step.Text : "The next part is on another page: " + _kit.Guide.Screen(Step.At)!.Title + ".",
                Points = here ? Find(front, Step.Points) : "",
                Close = PageButton.Do("Leave", "Leave this lesson", () =>
                {
                    _kit.Settings.PutOffLesson(_lesson!.Id);
                    Reset();
                    return "You left the lesson. You find it under Lessons, on the Help page.";
                }),
            };
            if (!here) bar.Buttons.Add(PageButton.Do("Take me there", "Go where the lesson goes on", () => { Return(); return ""; }, ButtonStyle.Main));
            else if (Step.Until.Length == 0) bar.Buttons.Add(PageButton.Do(last ? "Done" : "Next", last ? "Finish the lesson" : "Go on with the lesson", Next, ButtonStyle.Main));
            if ((!here || Step.Until.Length > 0) && !last) bar.Buttons.Add(PageButton.Do("Skip step", "Skip this step of the lesson", Next, ButtonStyle.Quiet));

            Explains = here && !Step.Runs;
            return bar;
        }

        private async Task<bool> IsPastAsync(Page front)
        {
            GuideLessonStep step = Step;
            if (step.Skip.Length > 0 && await Check(step.Skip)) return true;
            if (step.Until.Length == 0) return false;
            string what = step.Until.Substring(step.Until.IndexOf(':') + 1);
            switch (step.Until.Substring(0, step.Until.IndexOf(':')))
            {
                case "open": return front.Screen == what;
                case "did": return _kit.Settings.CountOf("action " + what) > _before;
                case "chosen": return IsChosen(front, what);
                default: return await Check(what);
            }
        }

        private void Enter(int step)
        {
            _step = step;
            string until = Step.Until;
            _before = until.StartsWith("did:", StringComparison.Ordinal) ? _kit.Settings.CountOf("action " + until.Substring(4)) : 0;
        }

        private string Next()
        {
            // Whoever skips opening something also skips what the lesson would have shown there.
            int next = _step + 1;
            while (next < _lesson!.Steps.Count && IsOutOfReach(_lesson.Steps[next].At)) next++;
            if (next >= _lesson.Steps.Count)
            {
                GuideLesson done = _lesson;
                _kit.Settings.FinishLesson(done.Id);
                foreach (string tip in done.Tips) _kit.Settings.SeeTip(tip);
                Reset();
                return "Lesson finished: " + done.Title + ".";
            }
            Enter(next);
            Follow();
            return "";
        }

        private bool IsOutOfReach(string screen) => Array.IndexOf(AboutOneThing, screen) >= 0 && !_seen.ContainsKey(screen);

        /// <summary>Goes along to the page of this step, if it needs no choice or was open before.</summary>
        private void Follow()
        {
            string at = Step.At;
            if (at.Length == 0 || at == _front) return;
            if (!_seen.TryGetValue(at, out (string Place, bool Sheet) seen))
            {
                if (Array.IndexOf(AboutOneThing, at) < 0) _kit.Nav.Go(at);
            }
            else if (seen.Sheet) _kit.Nav.Open(seen.Place);
            else _kit.Nav.Go(seen.Place);
        }

        /// <summary>Back to where the lesson goes on. If that page was never open, back to the step that leads to it.</summary>
        private void Return()
        {
            while (IsOutOfReach(Step.At) && _step > 0) Enter(_step - 1);
            Follow();
        }

        /// <summary>The first block whose name begins like that, or nothing.</summary>
        private static string Find(Page page, string points)
        {
            if (points.Length == 0 || points[0] == '@') return points;
            return page.Items.Find(item => item.Key.StartsWith(points, StringComparison.Ordinal))?.Key ?? "";
        }
    }
}
