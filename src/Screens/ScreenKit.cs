using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    public enum AppTab
    {
        Market = 0,
        Portfolio = 1,
        Property = 2,
        Companies = 3,
        News = 4,
        Profile = 5,
    }

    /// <summary>
    /// Where the player is. Every tab keeps its own trail, and sheets open on top of it. A place is a short text such
    /// as "company:peach": the name of a screen, and what it is about.
    /// </summary>
    internal sealed class Navigator
    {
        private readonly List<string>[] _trails = new List<string>[Enum.GetValues(typeof(AppTab)).Length];
        private readonly List<string> _sheets = new List<string>();

        public Navigator() { Reset(); }

        public AppTab Tab { get; private set; }
        public string Here => _trails[(int)Tab][_trails[(int)Tab].Count - 1];
        public bool CanGoBack => _trails[(int)Tab].Count > 1;
        public string Sheet => _sheets.Count == 0 ? "" : _sheets[_sheets.Count - 1];
        /// <summary>True if the last step led back to a screen that was open before.</summary>
        public bool Returned { get; private set; }
        public bool HasSheetBelow => _sheets.Count > 1;

        public void Reset()
        {
            for (int i = 0; i < _trails.Length; i++) _trails[i] = new List<string> { ((AppTab)i).ToString().ToLowerInvariant() };
            _sheets.Clear();
            Tab = AppTab.Portfolio;
        }

        /// <summary>Tapping the tab that is already open goes back to its first screen.</summary>
        public void Pick(AppTab tab)
        {
            _sheets.Clear();
            Returned = tab != Tab;
            if (tab == Tab) _trails[(int)tab].RemoveRange(1, _trails[(int)tab].Count - 1);
            Tab = tab;
        }

        public void Go(string place)
        {
            Returned = false;
            _sheets.Clear();
            foreach (AppTab tab in Enum.GetValues(typeof(AppTab)))
            {
                if (_trails[(int)tab][0] != place) continue;
                Tab = tab;
                _trails[(int)tab].RemoveRange(1, _trails[(int)tab].Count - 1);
                return;
            }
            List<string> trail = _trails[(int)Tab];
            int at = trail.IndexOf(place); // So that going round in circles does not make an endless trail.
            if (at >= 0) trail.RemoveRange(at + 1, trail.Count - at - 1);
            else trail.Add(place);
        }

        /// <summary>Shows another place where this one was, so that going back does not lead through both.</summary>
        public void Swap(string place)
        {
            Returned = false;
            _sheets.Clear();
            List<string> trail = _trails[(int)Tab];
            if (trail.Count > 1) trail.RemoveAt(trail.Count - 1);
            trail.Remove(place);
            trail.Add(place);
        }

        public void Back()
        {
            List<string> trail = _trails[(int)Tab];
            Returned = true;
            if (trail.Count > 1) trail.RemoveAt(trail.Count - 1);
        }

        public void Open(string sheet)
        {
            if (Sheet != sheet) _sheets.Add(sheet);
        }

        public void CloseSheet()
        {
            if (_sheets.Count > 0) _sheets.RemoveAt(_sheets.Count - 1);
        }

        public void CloseAllSheets() => _sheets.Clear();
    }

    /// <summary>What every screen needs: the game, the player's settings, help, and ready-made buttons.</summary>
    internal sealed class ScreenKit
    {
        public ScreenKit(GameSession session, DeviceSettings settings, GuideBook guide, ReportBook? reports = null)
        {
            Session = session;
            Settings = settings;
            Guide = guide;
            Lessons = new LessonGuide(this);
            Usage = new UsageLog(reports);
            if (reports != null) settings.Counted = reports.Use;
        }

        public GameSession Session { get; }
        public DeviceSettings Settings { get; }
        public GuideBook Guide { get; }
        public LessonGuide Lessons { get; }
        public UsageLog Usage { get; }
        public Navigator Nav { get; } = new Navigator();
        public LocalGameService Game => Session.Game!;
        public EraLook Look => Session.Pack.Look;

        /// <summary>The question on the open warning sheet, and what happens on yes.</summary>
        public string WarningId { get; private set; } = "";
        public Func<Task<string>>? WarningGo { get; private set; }

        public PageButton Go(string label, string spoken, string place, ButtonStyle style = ButtonStyle.Second) =>
            PageButton.Do(label, spoken, () => { Nav.Go(place); return ""; }, style);

        public PageButton Sheet(string label, string spoken, string sheet, ButtonStyle style = ButtonStyle.Second) =>
            PageButton.Do(label, spoken, () => { Nav.Open(sheet); return ""; }, style);

        /// <summary>Opens what a word means.</summary>
        public PageButton Term(string id) => Sheet("What it means", "What " + Guide.Term(id)!.Name + " means", "term:" + id);

        public PageButton Act(string label, string spoken, Command command, ButtonStyle style = ButtonStyle.Second) =>
            new PageButton(label, spoken, async () => (await SubmitAsync(command)).Message, style);

        /// <summary>A button for something risky. It asks first, unless the player turned that question off.</summary>
        public PageButton Risky(string warning, string label, string spoken, Command command, ButtonStyle style = ButtonStyle.Second) =>
            new PageButton(label, spoken, () => AskAsync(warning, async () => (await SubmitAsync(command)).Message), style);

        public async Task<CommandResult> SubmitAsync(Command command)
        {
            CommandResult result = await Game.SubmitAsync(command);
            if (result.Accepted) Settings.Count("action " + command.GetType().Name);
            Usage.Did(result, command.GetType().Name);
            return result;
        }

        public Task<string> AskAsync(string warning, Func<Task<string>> go)
        {
            if (Settings.IsWarningOff(warning)) return go();
            WarningId = warning;
            WarningGo = go;
            Nav.Open("warning");
            return Task.FromResult("");
        }
    }
}
