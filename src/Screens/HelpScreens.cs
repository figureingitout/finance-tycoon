using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Content;
using Tycoon.Service;

namespace Tycoon.Screens
{
    /// <summary>Help, the glossary, questions before risky actions, and settings.</summary>
    internal sealed class HelpScreens
    {
        public const string HelpLink = "https://figureingitout.github.io/finance-tycoon/";
        public const string PrivacyLink = HelpLink + "privacy.html";

        private readonly ScreenKit _kit;
        /// <summary>Milliseconds of play before the game asks about reports.</summary>
        private const long AsksAfter = 20 * 60_000;

        private readonly AppTools _tools;
        private string _search = "";
        private bool _neverAgain;

        // A note that is being written. It stays while the player looks something up.
        private string _note = "", _noteFrom = "", _noteScreen = "";
        private FeedbackKind _noteKind;

        public HelpScreens(ScreenKit kit, AppTools tools)
        {
            _kit = kit;
            _tools = tools;
        }

        // ---- Help -------------------------------------------------------------------------------------------

        public async Task AddHelpAsync(Page page)
        {
            page.Title = "Help";
            page.Add("glossary", new RowItem { Icon = "book", Title = "What words mean", Detail = Words.Count(_kit.Guide.Terms.Count, "word") + " in plain language", Tap = _kit.Sheet("Open", "Open the glossary", "glossary") });
            page.Text("question-mark", "On any screen, the question mark at the top right explains what you are looking at.");

            page.Add("lessons", new RowItem { Icon = "study", Title = "Lessons", Detail = "Learn by doing, a minute or two at a time", Value = LessonsDone(), Tap = _kit.Go("Open", "Open the lessons", "lessons") });

            page.Heading("First steps");
            page.Text("steps-about", "None of these is required, and none unlocks anything.");
            foreach (GuideStep step in _kit.Guide.Steps)
            {
                page.Add("step " + step.Id, new RowItem
                {
                    Title = step.Title, Detail = step.Text, Chosen = _kit.Settings.IsStepDone(step.Id), Tap = _kit.Go("Open", "Show me where: " + step.Title, step.Opens),
                });
            }

            page.Heading("Screens");
            foreach (GuideScreen screen in _kit.Guide.Screens)
                page.Row("screen " + screen.Id, screen.Title, "", "", _kit.Sheet("Open", "Explain: " + screen.Title, "explain:" + screen.Id));
            page.Text("note", Words.Disclaimer);
            await Task.CompletedTask;
        }

        private string LessonsDone() => _kit.Guide.Lessons.FindAll(lesson => _kit.Settings.IsLessonDone(lesson.Id)).Count + " of " + _kit.Guide.Lessons.Count;

        /// <summary>Every lesson, to take in any order and as often as the player likes.</summary>
        public void AddLessons(Page page)
        {
            page.Title = "Lessons";
            page.Subtitle = LessonsDone() + " finished";
            page.Text("about", "Each one leads you through something in your own game. You decide every step yourself, and nothing is bought unless you confirm it. You can leave at any time.");
            foreach (GuideLesson lesson in _kit.Guide.Lessons)
            {
                bool done = _kit.Settings.IsLessonDone(lesson.Id);
                page.Add("lesson " + lesson.Id, new RowItem
                {
                    Title = lesson.Title, Detail = lesson.Text + "\n" + LessonGuide.Length(lesson), Chosen = done, Tap = _kit.Lessons.StartButton(lesson, done ? "Again" : "Start", ButtonStyle.Second),
                });
            }
        }

        public void AddGlossary(Page page)
        {
            page.Title = "What words mean";
            page.Add("search", new FieldItem { Hint = "Find a word", Value = _search, Typed = text => _search = text, Refreshes = true });
            var found = _kit.Guide.Terms.FindAll(term => _search.Trim().Length == 0 || Has(term.Name) || Has(term.Text));
            found.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            foreach (GuideTerm term in found)
                page.Row("term " + term.Id, term.Name, term.Text.Split('\n')[0], "", _kit.Sheet("Open", "What " + term.Name + " means", "term:" + term.Id));
            if (found.Count == 0) page.Text("none", "Nothing matches that.");
        }

        private bool Has(string text) => text.IndexOf(_search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;

        public void AddTerm(Page page, string id)
        {
            GuideTerm term = _kit.Guide.Term(id)!;
            page.Title = term.Name;
            AddParagraphs(page, term.Text);
            page.Actions("all", _kit.Sheet("All words", "Open the glossary", "glossary", ButtonStyle.Quiet));
        }

        public void AddExplain(Page page, string id)
        {
            GuideScreen screen = _kit.Guide.Screen(id)!;
            page.Title = screen.Title;
            AddParagraphs(page, screen.Text);
            if (screen.Terms.Count > 0) page.Heading("Words on this screen");
            foreach (string term in screen.Terms) page.Row("term " + term, _kit.Guide.Term(term)!.Name, "", "", _kit.Term(term));
            if (Box != null && id != "feedback") page.Actions("feedback", _kit.Go("Suggest or report something", "Send an idea or a problem about this screen", "feedback:" + id, ButtonStyle.Quiet));
        }

        private static void AddParagraphs(Page page, string text)
        {
            string[] parts = text.Split('\n');
            for (int i = 0; i < parts.Length; i++) page.Text("text " + i, parts[i], Tone.Normal);
        }

        // ---- A question before something risky --------------------------------------------------------------

        public void AddWarning(Page page)
        {
            GuideWarning warning = _kit.Guide.Warning(_kit.WarningId)!;
            Func<Task<string>> go = _kit.WarningGo!;
            page.Subject = "warning:" + warning.Id;
            page.Title = warning.Title;
            page.Text("text", warning.Text, Tone.Normal);
            page.Add("never", new ToggleItem
            {
                Title = "Do not ask again", Detail = "You can bring every question back in Settings.", On = _neverAgain,
                Tap = PageButton.Do("Do not ask again", "Do not ask this again", () => { _neverAgain = !_neverAgain; return ""; }),
            });
            page.Footer.Add(PageButton.Do("Go back", "Go back without doing it", () => { _neverAgain = false; _kit.Nav.CloseSheet(); return ""; }));
            page.Footer.Add(new PageButton(warning.Confirm, warning.Confirm, () =>
            {
                if (_neverAgain) _kit.Settings.TurnWarningOff(warning.Id);
                _neverAgain = false;
                _kit.Nav.CloseSheet();
                return go();
            }, ButtonStyle.Main));
        }

        // ---- Settings ---------------------------------------------------------------------------------------

        public async Task AddSettingsAsync(Page page)
        {
            DeviceSettings settings = _kit.Settings;
            LocalGameService game = _kit.Game;
            page.Title = "Settings";
            page.Heading("Colors for up and down");
            var colors = page.Add("colors", new ChipsItem());
            foreach ((ColorChoice choice, string label) in new[] { (ColorChoice.BlueOrange, "Blue and orange"), (ColorChoice.GreenRed, "Green and red"), (ColorChoice.LightDark, "Light and dark") })
            {
                ColorChoice target = choice;
                PageButton chip = PageButton.Do(label, "Colors: " + label, () => { settings.Colors = target; return ""; });
                chip.Selected = settings.Colors == choice;
                colors.Choices.Add(chip);
            }
            page.Add("sample", new FiguresItem().Add("Up", "2.4%", null, Tone.Up).Add("Down", "1.8%", null, Tone.Down));
            page.Text("colors-about", "Blue and orange stay apart with every common kind of color blindness. An arrow always says the same thing as the color. Text size and bold text follow your iPhone's settings.");

            page.Heading("Feel");
            Toggle(page, "movement", "Smooth movement", "Pages fade in, sheets slide up, and cards and wheels move at the casino. It stays off while your iPhone is set to reduce motion.", settings.Movement, on => settings.Movement = on);
            Toggle(page, "taps", "Light knock when you tap", "The iPhone answers each button with a very small vibration.", settings.Taps, on => settings.Taps = on);

            Toggle(page, "sounds", "Sounds", "The bell when the market opens and closes, your orders, price alerts, big moments, the casino and the city on the map. The silent switch of your iPhone turns them off too.", settings.Sounds, on => settings.Sounds = on);
            Toggle(page, "sky", "Day, night and weather on the maps", "Cities follow the hour, the seasons and the weather. Off shows them in bright daylight all the time. It is only for the looks.", settings.LivingSky, on => settings.LivingSky = on);

            page.Heading("Time");
            page.Text("time-about", "A game day takes one minute. On the page of a share, or anything else on the exchange, a game hour takes a minute while the market is open, so you have time to trade. Nights and weekends pass quickly there.");
            Toggle(page, "away", "Let time pass while the app is closed", game.CatchUpAllowed
                    ? "A game day takes four hours then, for up to " + LocalGameService.LongestCatchUpDays + " game days. Time stops if something needs you, and you get a summary."
                    : "Off. The game waits exactly where you left it.", game.CatchUpAllowed, on =>
            {
                game.CatchUpAllowed = on;
                _kit.Session.Save();
            });

            page.Heading("Your iPhone");
            page.Add("notifications", new RowItem { Icon = "bell", Title = "Notifications", Detail = "Hear what happens while the app is closed", Value = NoteScreens.Summary(settings, _tools.Notes), Tap = _kit.Go("Open", "Open the notification settings", "notifications") });
            page.Add("widgets", new RowItem { Icon = "phone", Title = "Home screen widgets", Detail = "Your net worth without opening the game", Tap = _kit.Sheet("How", "How to add a widget", "widgets") });

            page.Heading("Help");
            page.Add("lessons", new RowItem { Title = "Lessons", Detail = "Take one now, or again", Value = LessonsDone(), Tap = _kit.Go("Open", "Open the lessons", "lessons") });
            Toggle(page, "offer-lessons", "Offer lessons", "Short ones, on the page where they help.", settings.Lessons, on => settings.Lessons = on);
            Toggle(page, "tips", "Tips", "Short hints, each shown once.", settings.Tips, on => settings.Tips = on);
            Toggle(page, "steps", "First steps", "Ideas for what to do next, on the Portfolio tab.", settings.FirstSteps, on => settings.FirstSteps = on);
            page.Actions("reset", PageButton.Do("Bring back all tips, lessons and questions", "Bring back every tip, lesson, first step and question", () => { settings.ResetHelp(); return "Every tip, lesson, first step and question is back."; }));

            page.Heading("This run");
            RunView run = await game.GetRunAsync();
            page.Text("run", run.Mode + ", " + run.EraName + ". " + run.Goal + ". " + Words.PlayTime(run.PlayMilliseconds) + ".\nIt saves by itself every two minutes, after each action and when you leave the app.");
            if (run.OwnerActed) page.Text("owner-acted", "The owner's menu was used in this run, so it is not a fair game.");
            page.Actions("copy", PageButton.Do("Save a copy to Files", "Save a copy to the Files app", _kit.Session.SaveCopy));

            if (_tools.Extra != null) page.Row("extra", _tools.Extra.Title, _tools.Extra.Detail, "", _kit.Go("Open", "Open " + _tools.Extra.Title, _tools.Extra.Name));

            if (Box != null)
            {
                page.Heading("Your ideas");
                int waiting = Box.Waiting.Count;
                page.Row("feedback", "Suggestions and problems", waiting == 0 ? "Tell the maker of the game what you think" : Words.Count(waiting, "note") + " waiting for the internet", "", _kit.Go("Open", "Send a suggestion or report a problem", "feedback"));
            }

            if (Box != null && _tools.Reports != null)
                page.Row("report", "Game reports", !_tools.Reports.MaySend(_kit.Settings) ? "Turned off" : _tools.Reports.ForPlayers ? "One goes out each week" : "This test version sends them by itself", "", _kit.Go("Open", "Open the game reports", "report"));

            page.Heading("About");
            page.Row("versions", "What's new", _tools.Version.Length == 0 ? "What changed in each version" : "You have version " + _tools.Version, "", _kit.Go("Open", "Open the list of versions and what changed", "versions"));
            page.Row("privacy", "Privacy", "What stays on this iPhone, and what does not", "", _kit.Sheet("Open", "Read about privacy", "privacy"));
            page.Row("statistics", "Play statistics", !Sends ? "Kept on this iPhone only" : "How long you played and what you opened", "", _kit.Sheet("Open", "Open play statistics", "statistics"));
            if (_tools.SelfTest != null)
                page.Row("self-test", "Check this iPhone", "Replays a recorded game and tests saving", "", PageButton.Do("Run", "Check that this iPhone calculates and saves correctly", _tools.SelfTest));
            page.Text("about", (_tools.Version.Length == 0 ? "" : "Version " + _tools.Version + ". ") + "All companies, people and events are fictional. Any likeness to real ones is parody or chance. This is a game, not financial, tax or legal advice.");
        }

        public void AddWidgets(Page page)
        {
            page.Title = "Home screen widgets";
            page.Text("what", "A widget shows your net worth, how this month goes and what is coming up, without opening the game. There are three sizes for the home screen and three for the lock screen.", Tone.Normal);
            page.Heading("Add it to your home screen");
            page.Text("home", "1. Touch and hold an empty spot on your home screen.\n2. Tap Edit at the top, then Add Widget.\n3. Look for Bricks & Tickers, pick a size and tap Add Widget.", Tone.Normal);
            page.Heading("Add it to your lock screen");
            page.Text("lock", "1. Touch and hold your lock screen, then tap Customize.\n2. Tap the area below the time.\n3. Look for Bricks & Tickers and pick one.", Tone.Normal);
            page.Text("shows", "It shows the run you played last, as it was when you left. Everything stays on this iPhone. Anyone who sees your screen can see it too.");
        }

        private static void Toggle(Page page, string key, string title, string detail, bool on, Action<bool> set) => page.Add(key, new ToggleItem
        {
            Title = title, Detail = detail, On = on, Tap = PageButton.Do(title, title, () => { set(!on); return ""; }),
        });

        public void AddPrivacy(Page page)
        {
            page.Title = "Privacy";
            page.Text("short", "The game needs no account and no internet. It has no ads and no tracking.", Tone.Normal);
            page.Heading("What stays with you");
            page.Text("stays", "Your games, settings and play statistics are kept on this iPhone. With iCloud Drive, your games are also copied to your own iCloud, where only you can see them.", Tone.Normal);
            page.Heading("What you can send");
            page.Text("sent", "Only the notes you write under Suggestions and problems, with the game's version and the kind of phone. They do not say who you are." + (_tools.Reports == null ? "" : _tools.Reports.ForPlayers ? " If you say yes to game reports, the game also sends a short report once a week, and when something breaks: how it runs, what you use and how your run is doing. You can read it and change your mind in Settings, under Game reports." : " This test version also sends reports about how the game runs and what you use. You can read them and turn them off in Settings, under Game reports."), Tone.Normal);
            page.Heading("Your age");
            page.Text("age", "In some places the law makes apps check how old a player is. Then your iPhone asks, and tells the game only an age range. The game forgets it when you close it, and turns off notes and reports for children under 13.", Tone.Normal);
            if (_tools.OpenLink == null) return;
            page.Actions("links", PageButton.Do("Read the full privacy policy", "Open the privacy policy in your browser", () => { _tools.OpenLink(PrivacyLink); return ""; }),
                PageButton.Do("Get help on our website", "Open the help page in your browser", () => { _tools.OpenLink(HelpLink); return ""; }));
        }

        // ---- Notes to the maker -----------------------------------------------------------------------------

        /// <summary>Where notes to the maker of the game go. Null if this player cannot send any.</summary>
        private FeedbackBox? Box => _tools.Feedback == null || _tools.Feedback.IsClosed ? null : _tools.Feedback;

        /// <param name="about">The screen the player came from, or empty.</param>
        public void AddFeedback(Page page, string about)
        {
            page.Title = "Suggestions and problems";
            FeedbackBox? box = Box;
            if (box == null)
            {
                page.Text("none", "Notes cannot be sent from here.");
                return;
            }
            if (about != _noteFrom)
            {
                _noteFrom = about;
                _noteScreen = about.Length == 0 ? "" : _kit.Guide.Screen(about)?.Title ?? "";
            }
            page.Text("about", "What would make the game better? What went wrong? Your note goes straight to the maker of the game.", Tone.Normal);
            var kinds = page.Add("kind", new ChipsItem());
            foreach ((FeedbackKind kind, string label) in new[] { (FeedbackKind.Idea, "An idea"), (FeedbackKind.Problem, "A problem") })
            {
                PageButton chip = PageButton.Do(label, "This note is: " + label, () => { _noteKind = kind; return ""; });
                chip.Selected = _noteKind == kind;
                kinds.Choices.Add(chip);
            }
            page.Add("note", new FieldItem { Label = "Your note", Value = _note, Hint = _noteKind == FeedbackKind.Idea ? "I would like to..." : "What did you do, and what happened?", Long = true, MostLetters = FeedbackBox.MostLetters, Typed = text => _note = text });
            if (_noteScreen.Length > 0)
                page.Add("screen", new RowItem { Title = "About: " + _noteScreen, Detail = "The screen you came from", Tap = PageButton.Do("Leave out", "Do not name the screen", () => { _noteScreen = ""; return ""; }) });
            page.Text("sent", "Sent with it: the game's version and the kind of phone (" + box.Device + "). Nothing from your game, no name and no email address. So nobody can write back to you. Please leave private details out.");
            page.Footer.Add(PageButton.Do("Send", "Send this note", () =>
            {
                if (box.Add(_noteKind, _note, _noteScreen, out string message)) _note = "";
                return message;
            }, ButtonStyle.Main));
            if (box.Waiting.Count == 0) return;
            page.Heading("Not sent yet");
            page.Text("waiting", "They wait on this iPhone and go out by themselves once there is internet.");
            foreach (FeedbackNote note in box.Waiting)
            {
                string id = note.Id;
                page.Add("waiting " + id, new RowItem { Title = note.Kind == FeedbackKind.Idea ? "Idea" : note.Kind == FeedbackKind.Report ? "Game report" : "Problem", Detail = note.Text.Length > 120 ? note.Text.Substring(0, 120) + "..." : note.Text, Tap = PageButton.Do("Delete", "Delete this note without sending it", () => { box.Delete(id); return "The note is deleted."; }) });
            }
        }

        /// <summary>What changed in every version, the newest first.</summary>
        public void AddVersions(Page page)
        {
            page.Title = "What's new";
            page.Subtitle = _tools.Version.Length == 0 ? "" : "You have version " + _tools.Version;
            foreach (GuideVersion version in _kit.Guide.Versions)
            {
                var lines = new List<string>(version.Changes);
                if (version.InTests.Length > 0 && _tools.Extra != null) lines.Add("Test builds only: " + version.InTests);
                page.Heading("Version " + version.Number);
                page.Text("version " + version.Number, version.Date.Words + "\n\u2022 " + string.Join("\n\u2022 ", lines), Tone.Normal);
            }
        }

        /// <summary>Whether reports leave this phone.</summary>
        private bool Sends => _tools.Reports != null && _tools.Reports.MaySend(_kit.Settings);

        /// <summary>
        /// Asks a player once if the game may send reports, after they have played for a while and know what it is about.
        /// Both answers look the same, and either one is final until the player changes it in Settings.
        /// </summary>
        public async Task AddQuestionAsync(Page page)
        {
            if (Box == null || _tools.Reports == null || !_tools.Reports.ForPlayers || _kit.Settings.Agreed != null) return;
            if ((await _kit.Game.GetRunAsync()).PlayMilliseconds < AsksAfter) return;
            int below = Math.Max(page.Items.FindIndex(item => item.Key == "worth"), page.Items.FindIndex(item => item.Key == "goal"));
            CardItem card = page.Add("reports", new CardItem { Kind = CardKind.Step, Title = "May the game send reports?", Detail = "Once a week, and when something breaks, the maker of the game would hear how it runs, what you use and how your run is doing. Without your name. This helps to make the game better, and you can change it in Settings." });
            card.Actions.Add(PageButton.Do("Yes", "Yes, the game may send reports", () => Answer(true), ButtonStyle.Second));
            card.Actions.Add(PageButton.Do("No", "No, the game may not send reports", () => Answer(false), ButtonStyle.Second));
            card.Actions.Add(_kit.Go("Read more", "Read what is in a report", "report", ButtonStyle.Quiet));
            page.Items.Remove(card);
            page.Items.Insert(below + 1, card);
        }

        private string Answer(bool yes)
        {
            _tools.Reports!.Answer(_kit.Settings, yes, _tools.Feedback);
            return yes ? "Thank you! You can read the reports in Settings." : "No reports are sent.";
        }

        /// <summary>What the game sends by itself, and what the next report says.</summary>
        public void AddReport(Page page)
        {
            page.Title = "Game reports";
            FeedbackBox? box = Box;
            if (box == null || _tools.Reports == null)
            {
                page.Text("none", "No reports are sent from here.");
                return;
            }
            page.Text("about", _tools.Reports.ForPlayers ? "If you turn this on, the game tells its maker how it runs on this iPhone, what you use, what you leave alone, what got in the way and how your run is doing. It sends a report after each week in which you played, and at most one a day when something breaks. There is no name and no email address in it, and nothing from before you said yes." : "This test version tells the maker of the game by itself how it runs on this iPhone, what you use, what you leave alone, what got in the way and how your run is doing. It sends a report after each day, week and month in which you played, one when something breaks, and one when the maker asks for it. There is no name and no email address in it.", Tone.Normal);
            Toggle(page, "on", "Send reports automatically", "When this is off, nothing is sent unless you tap Send now", Sends, on => Answer(on));
            string report = _tools.Reports.SoFar(_kit.Session.Game);
            page.Actions("do", PageButton.Do("Send now", "Send the report about this week until now", () => box.Add(FeedbackKind.Report, report, "", out string message) ? "The report is sent as soon as there is internet." : message, ButtonStyle.Main),
                PageButton.Do("Save to Files", "Save the report as a text file", () => _kit.Session.SaveText("Game report.txt", report)));
            page.Heading("This week until now");
            page.Text("text", report, Tone.Normal);
        }

        private string Statistics() => _kit.Settings.Statistics(!Sends);

        public void AddStatistics(Page page)
        {
            page.Title = "Play statistics";
            page.Text("about", "This helps you see how you play, and helps fix the game if you choose to share it. " + (!Sends ? "It never leaves this iPhone by itself." : "The game also counts it in its reports, which you can turn off under Game reports."));
            page.Text("text", Statistics(), Tone.Normal);
            page.Actions("do", PageButton.Do("Save to Files", "Save the statistics as a text file", () => _kit.Session.SaveText("Play statistics.txt", Statistics()), ButtonStyle.Main),
                PageButton.Do("Clear", "Clear the statistics", () => { _kit.Settings.ClearStatistics(); return "The statistics are cleared."; }));
        }
    }
}
