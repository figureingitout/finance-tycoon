using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Content
{
    /// <summary>One word explained.</summary>
    public sealed class GuideTerm
    {
        public string Id = "";
        public string Name = "";
        public string Text = "";
    }

    /// <summary>What one screen is for.</summary>
    public sealed class GuideScreen
    {
        public string Id = "";
        public string Title = "";
        public string Text = "";
        public List<string> Terms { get; } = new List<string>();
    }

    /// <summary>A short hint that shows once on one screen.</summary>
    public sealed class GuideTip
    {
        public string Id = "";
        public string Screen = "";
        public string Title = "";
        public string Text = "";
    }

    /// <summary>One of the first steps. The player can skip any of them, and none of them unlocks anything.</summary>
    public sealed class GuideStep
    {
        public string Id = "";

        /// <summary>What the game looks at to see that it is done, from <see cref="GuideBook.Checks"/>.</summary>
        public string Check = "";

        /// <summary>The screen where it is done.</summary>
        public string Opens = "";
        public string Title = "";
        public string Text = "";

        /// <summary>The lesson that shows how, or empty.</summary>
        public string Lesson = "";
    }

    /// <summary>One part of a lesson: a sentence or two, and what the player does with it.</summary>
    public sealed class GuideLessonStep
    {
        /// <summary>The screen it is about, or empty for any.</summary>
        public string At = "";

        /// <summary>What to outline: the beginning of a block's name, or one of <see cref="GuideBook.Marks"/>.</summary>
        public string Points = "";
        public string Text = "";

        /// <summary>
        /// What finishes it: "open:order" when that screen opens, "did:PlaceOrder" when the player does that, "chosen:Funds" when
        /// that choice is on, or "is:has_job" for one of <see cref="GuideBook.Checks"/>. Empty for a step that is only read.
        /// </summary>
        public string Until = "";

        /// <summary>A check that makes this step needless, or empty.</summary>
        public string Skip = "";

        /// <summary>True if game time has to pass for it.</summary>
        public bool Runs;
    }

    /// <summary>A minute or two of doing something in the player's own game. No lesson unlocks anything.</summary>
    public sealed class GuideLesson
    {
        public string Id = "";
        public string Title = "";
        public string Text = "";
        public int Minutes;

        /// <summary>Where it is offered: a screen, or a screen and a choice on it, such as "market:Futures".</summary>
        public List<string> Offer { get; } = new List<string>();

        /// <summary>It is offered only while all of these are true.</summary>
        public List<string> When { get; } = new List<string>();

        /// <summary>It is not offered once one of these is true.</summary>
        public List<string> Unless { get; } = new List<string>();

        /// <summary>What it cannot do without, or empty, and how to say that.</summary>
        public string Needs = "", NeedsText = "";

        /// <summary>Tips that say the same.</summary>
        public List<string> Tips { get; } = new List<string>();
        public List<GuideLessonStep> Steps { get; } = new List<GuideLessonStep>();
    }

    /// <summary>A question before a risky action. The player can turn each one off.</summary>
    public sealed class GuideWarning
    {
        public string Id = "";
        public string Title = "";
        public string Text = "";
        public string Confirm = "";
    }

    /// <summary>One version of the game and what it changed.</summary>
    public sealed class GuideVersion
    {
        public string Number = "";
        public GameDate Date;
        public List<string> Changes { get; } = new List<string>();

        /// <summary>What it changed in test builds only, or empty.</summary>
        public string InTests = "";
    }

    /// <summary>All help text, checked and ready to show. It lives in content/guide, so it can change without a new build.</summary>
    public sealed class GuideBook
    {
        /// <summary>What a first step or a lesson can look at.</summary>
        public static readonly IReadOnlyList<string> Checks = new[]
        {
            "has_job", "has_brokerage", "has_traded", "has_note", "has_cushion", "holds_five", "has_review", "has_seen_score", "has_firm",
            "is_new", "time_runs", "has_position", "has_building", "has_child", "is_older",
        };

        /// <summary>What a lesson can point at besides the blocks of a page.</summary>
        public static readonly IReadOnlyList<string> Marks = new[] { "@clock", "@money", "@tabs", "@help", "@footer" };

        /// <summary>What can finish a step of a lesson, before the colon.</summary>
        private static readonly IReadOnlyList<string> Ends = new[] { "open", "did", "chosen", "is" };

        /// <summary>Nobody reads more than this in one go.</summary>
        public const int LongestStep = 190;

        private const int Most = 500;

        private GuideBook() { }

        public List<GuideTerm> Terms { get; } = new List<GuideTerm>();
        public List<GuideScreen> Screens { get; } = new List<GuideScreen>();
        public List<GuideTip> Tips { get; } = new List<GuideTip>();
        public List<GuideStep> Steps { get; } = new List<GuideStep>();
        public List<GuideLesson> Lessons { get; } = new List<GuideLesson>();
        public List<GuideWarning> Warnings { get; } = new List<GuideWarning>();

        /// <summary>Every version, the newest first.</summary>
        public List<GuideVersion> Versions { get; } = new List<GuideVersion>();

        public GuideTerm? Term(string id) => Terms.Find(item => item.Id == id);
        public GuideScreen? Screen(string id) => Screens.Find(item => item.Id == id);
        public GuideLesson? Lesson(string id) => Lessons.Find(item => item.Id == id);
        public GuideWarning? Warning(string id) => Warnings.Find(item => item.Id == id);

        /// <summary>Loads the guide, or throws <see cref="PackException"/> listing everything wrong with it.</summary>
        public static GuideBook Load(IPackFiles files)
        {
            var problems = new List<PackProblem>();
            GuideBook book = Read(files, problems);
            if (problems.Count > 0) throw new PackException(problems);
            return book;
        }

        /// <summary>Lists every problem, or nothing if the guide is good.</summary>
        public static IReadOnlyList<PackProblem> Validate(IPackFiles files)
        {
            var problems = new List<PackProblem>();
            Read(files, problems);
            return problems;
        }

        private static GuideBook Read(IPackFiles files, List<PackProblem> problems)
        {
            var book = new GuideBook();
            var terms = new HashSet<string>();
            foreach (FieldReader item in Items(files, "glossary.json", "terms", problems))
            {
                book.Terms.Add(new GuideTerm { Id = item.NewId("id", terms), Name = item.Text("name"), Text = item.Text("text") });
                item.RejectUnknownFields();
            }
            var screens = new HashSet<string>();
            foreach (FieldReader item in Items(files, "screens.json", "screens", problems))
            {
                var screen = new GuideScreen { Id = item.NewId("id", screens), Title = item.Text("title"), Text = item.Text("text") };
                foreach (FieldReader term in item.Items("terms", 0, 20))
                {
                    string id = term.Text("id");
                    if (id.Length > 0 && !terms.Contains(id)) term.Problem("id", "is not a term in glossary.json");
                    term.RejectUnknownFields();
                    screen.Terms.Add(id);
                }
                item.RejectUnknownFields();
                book.Screens.Add(screen);
            }
            var tips = new HashSet<string>();
            foreach (FieldReader item in Items(files, "tips.json", "tips", problems))
            {
                book.Tips.Add(new GuideTip { Id = item.NewId("id", tips), Screen = Known(item, "screen", screens), Title = item.Text("title"), Text = item.Text("text") });
                item.RejectUnknownFields();
            }
            var lessons = new HashSet<string>();
            foreach (FieldReader item in Items(files, "lessons.json", "lessons", problems)) book.Lessons.Add(Lesson(item, lessons, screens, tips));
            var steps = new HashSet<string>();
            foreach (FieldReader item in Items(files, "steps.json", "steps", problems))
            {
                var step = new GuideStep
                {
                    Id = item.NewId("id", steps), Check = item.Text("check"), Opens = Known(item, "opens", screens), Title = item.Text("title"), Text = item.Text("text"),
                    Lesson = item.Has("lesson") ? item.Text("lesson") : "",
                };
                if (step.Lesson.Length > 0 && !lessons.Contains(step.Lesson)) item.Problem("lesson", "is not a lesson in lessons.json");
                if (step.Check.Length > 0 && !Contains(Checks, step.Check)) item.Problem("check", "must be one of: " + string.Join(", ", Checks));
                item.RejectUnknownFields();
                book.Steps.Add(step);
            }
            var warnings = new HashSet<string>();
            foreach (FieldReader item in Items(files, "warnings.json", "warnings", problems))
            {
                book.Warnings.Add(new GuideWarning { Id = item.NewId("id", warnings), Title = item.Text("title"), Text = item.Text("text"), Confirm = item.Text("confirm") });
                item.RejectUnknownFields();
            }
            var versions = new HashSet<string>();
            foreach (FieldReader item in Items(files, "versions.json", "versions", problems))
            {
                var version = new GuideVersion { Number = item.Text("number"), Date = item.Date("date"), InTests = item.Has("tests") ? item.Text("tests") : "" };
                if (!versions.Add(version.Number)) item.Problem("number", "is there twice");
                version.Changes.AddRange(item.Texts("changes"));
                if (version.Changes.Count == 0) item.Problem("changes", "needs at least one line");
                if (book.Versions.Count > 0 && version.Date > book.Versions[book.Versions.Count - 1].Date) item.Problem("date", "must not be later than the version above it");
                item.RejectUnknownFields();
                book.Versions.Add(version);
            }
            return book;
        }

        private static GuideLesson Lesson(FieldReader item, HashSet<string> seen, HashSet<string> screens, HashSet<string> tips)
        {
            var lesson = new GuideLesson { Id = item.NewId("id", seen), Title = item.Text("title"), Text = item.Text("text"), Minutes = item.WholeNumber("minutes", 1, 5) };
            void Fill(string field, List<string> list, Func<string, bool> good, string problem)
            {
                if (!item.Has(field)) return;
                foreach (string value in item.Texts(field))
                {
                    if (!good(value)) item.Problem(field, problem + ": " + value);
                    list.Add(value);
                }
            }
            Fill("offer", lesson.Offer, value => screens.Contains(value.Split(':')[0]), "names a screen that is not in screens.json");
            Fill("when", lesson.When, value => Contains(Checks, value), "names a check that does not exist");
            Fill("unless", lesson.Unless, value => Contains(Checks, value), "names a check that does not exist");
            Fill("tips", lesson.Tips, tips.Contains, "names a tip that is not in tips.json");
            if (item.Has("needs"))
            {
                (lesson.Needs, lesson.NeedsText) = (item.Text("needs"), item.Text("needs_text"));
                if (!Contains(Checks, lesson.Needs)) item.Problem("needs", "must be one of: " + string.Join(", ", Checks));
            }
            foreach (FieldReader part in item.Items("steps", 2, 9))
            {
                var step = new GuideLessonStep
                {
                    At = part.Has("at") ? Known(part, "at", screens) : "", Points = part.Has("points") ? part.Text("points") : "", Text = part.Text("text"),
                    Until = part.Has("until") ? part.Text("until") : "", Skip = part.Has("skip") ? part.Text("skip") : "", Runs = part.Has("runs") && part.Flag("runs"),
                };
                int colon = step.Until.IndexOf(':');
                string end = colon < 0 ? "" : step.Until.Substring(0, colon), what = step.Until.Substring(colon + 1);
                if (step.Until.Length > 0 && (!Contains(Ends, end) || what.Length == 0 || (end == "open" && !screens.Contains(what)) || (end == "is" && !Contains(Checks, what))))
                    part.Problem("until", "must be open: and a screen, is: and a check, did: and an action, or chosen: and a choice");
                if (step.Skip.Length > 0 && !Contains(Checks, step.Skip)) part.Problem("skip", "must be one of: " + string.Join(", ", Checks));
                if (step.Points.StartsWith("@", StringComparison.Ordinal) && !Contains(Marks, step.Points)) part.Problem("points", "must be a block of the page or one of: " + string.Join(", ", Marks));
                if (step.Text.Length > LongestStep) part.Problem("text", "is longer than " + LongestStep + " letters");
                part.RejectUnknownFields();
                lesson.Steps.Add(step);
            }
            if (lesson.Steps.Count > 0 && lesson.Steps[lesson.Steps.Count - 1].Until.Length > 0) item.Problem("steps", "must end with a step that is only read");
            item.RejectUnknownFields();
            return lesson;
        }

        private static List<FieldReader> Items(IPackFiles files, string name, string list, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return new List<FieldReader>();
            List<FieldReader> items = file.Items(list, 1, Most);
            file.RejectUnknownFields();
            return items;
        }

        private static string Known(FieldReader item, string field, HashSet<string> screens)
        {
            string id = item.Text(field);
            if (id.Length > 0 && !screens.Contains(id)) item.Problem(field, "is not a screen in screens.json");
            return id;
        }

        private static bool Contains(IReadOnlyList<string> all, string wanted)
        {
            foreach (string item in all)
            {
                if (item == wanted) return true;
            }
            return false;
        }
    }
}
